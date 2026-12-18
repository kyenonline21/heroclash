using System;
using System.Collections;
using System.Collections.Generic;
using SocketIO;
using UnityEngine;
using UnityEngine.UI;

public class InGameMgr_TDB : TeamGameMgr
{
	public static InGameMgr_TDB Instance_;

	public Ctr_Chest TowerAlliance;

	public Ctr_Chest TowerEnemy;

	[SerializeField]
	private Text lbl_TeamHp_Blue;

	[SerializeField]
	private Text lbl_TeamHp_Red;

	[SerializeField]
	private Image img_TeamGuage_Blue;

	[SerializeField]
	private Image img_TeamGuage_Red;

	[SerializeField]
	private List<Transform> List_TurretTrans = new List<Transform>();

	[SerializeField]
	private List<Transform> List_TurretSpawnPoint = new List<Transform>();

	[SerializeField]
	private List<Transform> List_TowerTrans = new List<Transform>();

	[SerializeField]
	private List<Transform> List_TowerSpawnPoint = new List<Transform>();

	[SerializeField]
	private GameObject Pan_AlertAtk;

	protected override void Awake()
	{
		base.Awake();
		Instance_ = this;
		if (!ServerConnectMgr.Instance.DevRoomActive) return;
		devServer = ServerConnectMgr.Instance;
		roomSocket = devServer.DevSocket;
		if (roomSocket != null)
		{
			roomSocket.MatchEvent += OnPreviewEvent;
			roomSocket.RoomEvent += OnPreviewEvent;
			roomSocket.Disconnected += OnRoomDisconnected;
		}
		StartCoroutine(PreviewTimeout());
	}

	private IEnumerator PreviewTimeout()
	{
		yield return new WaitForSecondsRealtime(35f);
		if (!StartMutiGame) ExitPreview("Room readiness timed out.");
	}

	protected override void OnRoomDisconnected()
	{
		if (!devFinished) ExitPreview("Disconnected from Defense room.", false);
	}

	private void OnPreviewEvent(SocketIOEvent message)
	{
		if (leaving || devFinished) return;
		var data = message.data;
		if (message.name == "HIPASS_ERROR" || message.name == "HISYNC_ERROR")
		{
			Debug.LogWarning("Dev Defense action rejected: " + data?.GetField("message")?.str);
			return;
		}
		if (message.name == "MATCH_ERROR")
		{
			ExitPreview(data?.GetField("message")?.str ?? "Defense join rejected.");
			return;
		}
		if (data?.GetField("roomid")?.str != devServer.NowRoomID) return;
		switch (message.name)
		{
		case "MATCH_CANCEL":
		case "LEAVE_ROOM":
			if (data.GetField("reason")?.str == "finished")
			{
				if (!TryShowDevResult(data)) ExitPreview("Invalid Defense result.", false);
				else Pan_AlertAtk.SetActive(false);
				return;
			}
			if (data.GetField("reason")?.str == "settlement_failed" || data.GetField("reason")?.str == "registration_failed")
			{
				EndGame = true;
				devFinished = true;
				LeftgameTime = 0f;
				SystemMsg.show_msg("Defense could not save this match. No rewards were granted.", MsgTy.kOK,
					() => ExitPreview("Defense battle storage failed.", false));
				return;
			}
			ExitPreview(data.GetField("reason")?.str ?? "Defense room closed.", false);
			break;
		case "JOIN_ROOM":
			if (!ReadJoinClock(data)) ExitPreview("Invalid Defense room clock.");
			break;
		case "START":
			if (StartMutiGame) return;
			var towerHp = data.GetField("tower_hp");
			if (data.GetField("channelno")?.f != (int)GameMode.TDB || towerHp == null || !towerHp.IsNumber
				|| towerHp.f <= 0 || !ReadRoomStart(data))
			{
				ExitPreview("Invalid Defense start information.");
				return;
			}
			TowerAlliance.CustomHpSet(towerHp.f);
			TowerEnemy.CustomHpSet(towerHp.f);
			break;
		case "HIPASS":
			if (StartMutiGame && !EndGame && data.GetField("sender")?.str != devServer.UserGsn)
				SIO_HiPassCallback(message);
			break;
		case "HISYNC":
			if (!StartMutiGame) return;
			if (data.GetField("tag")?.str is "BOT_TAKEOVER" or "MASTER_CHANGED")
			{
				if (!ApplyBotHandoff(data)) ExitPreview("Invalid Defense bot handoff.");
			}
			else if (data.GetField("tag")?.str == "TOWER")
			{
				var side = data.GetField("side");
				var hp = data.GetField("hp");
				var actor = GetCtrChr(data.GetField("sGsn")?.str ?? string.Empty);
				if (side == null || !side.IsNumber || (side.f != 0 && side.f != 1) || hp == null || !hp.IsNumber
					|| hp.f < 0 || actor == null)
				{
					ExitPreview("Invalid Defense tower update.");
					return;
				}
				var tower = (side.f == 0) == devServer.isTeamA ? TowerAlliance : TowerEnemy;
				float damage = tower.leftHp - hp.f;
				if (damage <= 0) return;
				actor.Dmg_Total_Tower += damage;
				tower.UpdateHitDamage(damage);
			}
			else if (!EndGame && data["tag"].str is "DROP_POTION" or "POTION" or "BOX_HP" or "BOX_RESPAWN")
			{
				if (!TryApplyDevPotion(message)) ExitPreview("Invalid Defense box or potion update.");
			}
			else if (!EndGame) ApplyDevHealth(message);
			break;
		}
	}

	private IEnumerator WaitForPreviewResult()
	{
		yield return new WaitForSecondsRealtime(5f);
		if (!devFinished) ExitPreview("Defense result timed out.");
	}

	private void ExitPreview(string reason, bool notify = true)
	{
		if (leaving) return;
		leaving = true;
		EndGame = true;
		LeftgameTime = 0f;
		StopAllCoroutines();
		Debug.Log("Dev Defense exit: " + reason);
		if (notify && roomSocket != null && roomSocket.Ready)
		{
			var data = new JSONObject();
			data.AddField("roomid", devServer.NowRoomID);
			SendRoomEvent("LEAVE_ROOM", data);
		}
		base.BtnClickHome();
	}

	public override void BtnClickHome()
	{
		if (devServer != null) ExitPreview("Left room.", !devFinished);
		else base.BtnClickHome();
	}

	protected override void OnDestroy()
	{
		if (roomSocket != null)
		{
			roomSocket.MatchEvent -= OnPreviewEvent;
			roomSocket.RoomEvent -= OnPreviewEvent;
			roomSocket.Disconnected -= OnRoomDisconnected;
		}
		if (devServer != null)
		{
			devServer.UserGsn = string.Empty;
			devServer.NowRoomID = string.Empty;
			devServer.List_RoomUserGsn.Clear();
			devServer.List_AllinceUserGsn.Clear();
			devServer.Dic_RoomUserInfo.Clear();
		}
		base.OnDestroy();
	}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	private void OnGUI()
	{
		if (!GameEnvironment.IsDevelopment || devServer == null || leaving || devFinished) return;
		string status = LeftgameTime > 0 ? DevRosterStatus : "Loading / waiting";
		float y = Screen.height - Screen.safeArea.yMax + 34;
		if (GUI.Button(new Rect(Screen.safeArea.x + 5, y, 320, 40),
			$"Defense | Map {devServer.NowMapIdx} | {status} | Exit")) BtnClickHome();
	}
#endif

	private void TurretPositionSet()
	{
		for (int i = 0; i < List_TurretTrans.Count; i++)
		{
			List_TurretTrans[i].position = List_TurretSpawnPoint[ServerConnectMgr.Instance.NowMapIdx].GetChild(i).position;
		}
		for (int j = 0; j < List_TowerTrans.Count; j++)
		{
			List_TowerTrans[j].position = List_TowerSpawnPoint[ServerConnectMgr.Instance.NowMapIdx].GetChild(j).position;
		}
	}

	protected override IEnumerator SigleGameLoad_Routine()
	{
		TurretPositionSet();
		while (!TableDataMgr.Instance.isLoadComplete)
		{
			yield return null;
		}
		ServerConnectMgr.RoomUserInfo playerInfo = null;
		if (!ServerConnectMgr.Instance.Dic_RoomUserInfo.ContainsKey("Player"))
		{
			playerInfo = new ServerConnectMgr.RoomUserInfo
			{
				nick = "Player",
				chr = OpenChrIDs[UnityEngine.Random.Range(0, OpenChrIDs.Length)]
			};
			ServerConnectMgr.Instance.Dic_RoomUserInfo.Add("Player", playerInfo);
		}
		else
		{
			playerInfo = ServerConnectMgr.Instance.Dic_RoomUserInfo["Player"];
		}
		CheckAbleBot(playerInfo.chr, playerInfo.lv_hp, playerInfo.lv_pr, playerInfo.lv_sp);
		yield return null;
		int beUserLv = JsonTableMgr.inst_.common_.GetBeginner_Level(0);
		for (int i = 0; i < List_Alliance.Count; i++)
		{
			List_Alliance[i].UserGsn = string.Empty;
			if (NetDataMgr.Instance.MyUserInfo_.level_ < beUserLv)
			{
				List_Alliance[i].SetCustomHp(0.7f, true);
				List_Alliance[i].SetCustomAtkRate(0.5f);
				List_Alliance[i].SetCustomShotSpeedRate(1.3f);
			}
		}
		for (int j = 0; j < List_Enemy.Count; j++)
		{
			List_Enemy[j].UserGsn = string.Empty;
			if (NetDataMgr.Instance.MyUserInfo_.level_ < beUserLv)
			{
				List_Enemy[j].SetCustomHp(0.7f, true);
				List_Enemy[j].SetCustomAtkRate(0.5f);
				List_Enemy[j].SetCustomShotSpeedRate(1.3f);
			}
		}
		if (NetDataMgr.Instance.MyUserInfo_.level_ < beUserLv)
		{
			TowerAlliance.CustomHpSet(3000f);
			TowerEnemy.CustomHpSet(3000f);
		}
		else if (JsonTableMgr.inst_.config_.version_.Equals("1.0.4"))
		{
			TowerAlliance.CustomHpSet(5000f);
			TowerEnemy.CustomHpSet(5000f);
		}
		else if (TableDataMgr.Instance.TD_CharacterInfo.ContainsKey("T_002"))
		{
			TowerAlliance.CustomHpSet(TableDataMgr.Instance.TD_CharacterInfo["T_002"].Hp_);
			TowerEnemy.CustomHpSet(TableDataMgr.Instance.TD_CharacterInfo["T_002"].Hp_);
		}
		else
		{
			TowerAlliance.CustomHpSet(5000f);
			TowerEnemy.CustomHpSet(5000f);
		}
		if (NetDataMgr.Instance.MyUserInfo_.level_ < beUserLv)
		{
			ServerConnectMgr.Instance.isTeamA = true;
		}
		else
		{
			ServerConnectMgr.Instance.isTeamA = UnityEngine.Random.Range(0, 1000) < 700;
		}
		if (!ServerConnectMgr.Instance.isTeamA)
		{
			SetTeamB_Game();
		}
		yield return new WaitForSeconds(0.1f);
		string nowBotChrId = "C_001";
		List<string> list_AddEnemy = new List<string>();
		for (int k = 0; k < 6; k++)
		{
			Ctr_Chr ctr_Chr;
			if ((ServerConnectMgr.Instance.isTeamA && k == 0) || (!ServerConnectMgr.Instance.isTeamA && k == 1))
			{
				ctr_Chr = (Chr_Player = GetPoolChr(playerInfo.chr));
				Chr_Player.isPlayer = true;
				Chr_Player.AutoTargeting = false;
				Chr_Player.SetNickName(playerInfo.nick, playerInfo.country);
			}
			else
			{
				nowBotChrId = GetAbleBotChrId(playerInfo.chr);
				if ((ServerConnectMgr.Instance.isTeamA && k % 2 > 0) || (!ServerConnectMgr.Instance.isTeamA && k % 2 == 0))
				{
					while ((NetDataMgr.Instance.MyUserInfo_.level_ < beUserLv && nowBotChrId.Equals("C_006")) || list_AddEnemy.Contains(nowBotChrId))
					{
						nowBotChrId = GetAbleBotChrId(playerInfo.chr);
					}
					list_AddEnemy.Add(nowBotChrId);
				}
				ctr_Chr = GetPoolChr(nowBotChrId);
				ctr_Chr.AutoTargeting = true;
				if (List_BotNickname.Count > 0)
				{
					int index = UnityEngine.Random.Range(0, List_BotNickname.Count);
					ctr_Chr.SetNickName(List_BotNickname[index], List_BotCountry[index]);
					List_BotNickname.RemoveAt(index);
					List_BotCountry.RemoveAt(index);
				}
				else
				{
					ctr_Chr.SetNickName(string.Format("G_{0}", UnityEngine.Random.Range(100000, 1000000)));
				}
			}
			ctr_Chr.transform.SetParent(Trans_NodeChr);
			ctr_Chr.transform.position = Vector3.zero;
			if ((ServerConnectMgr.Instance.isTeamA && k % 2 == 0) || (!ServerConnectMgr.Instance.isTeamA && k % 2 > 0))
			{
				List_Alliance.Add(ctr_Chr);
			}
			else
			{
				List_Enemy.Add(ctr_Chr);
				if (NetDataMgr.Instance.MyUserInfo_.level_ < beUserLv)
				{
					ctr_Chr.SetCustomAtkRate(0.7f);
				}
			}
			if ((ServerConnectMgr.Instance.isTeamA && k == 0) || (!ServerConnectMgr.Instance.isTeamA && k == 1))
			{
				ctr_Chr.Init_Chr(base.Trans_SpawnPoint.GetChild(k).position, playerInfo.lv_hp, playerInfo.lv_pr, playerInfo.lv_sp);
				continue;
			}
			int num = Dic_BotCheckLv[ctr_Chr.ChrID];
			ctr_Chr.Init_Chr(base.Trans_SpawnPoint.GetChild(k).position, num, num, num);
		}
		yield return new WaitForSeconds(2f);
		Obj_PanLoading.SetActive(false);
		StartGame();
	}

	private void SetTeamB_Game()
	{
		Ctr_Chest towerAlliance = TowerAlliance;
		TowerAlliance = TowerEnemy;
		TowerEnemy = towerAlliance;
		TowerAlliance.NowChestType = Ctr_Chest.ChestType.alliance;
		TowerAlliance.InitChest();
		TowerEnemy.NowChestType = Ctr_Chest.ChestType.enemy;
		TowerEnemy.InitChest();
		List<Ctr_Chr> list = new List<Ctr_Chr>();
		for (int num = List_Alliance.Count - 1; num >= 0; num--)
		{
			if (List_Alliance[num].NowChrType == Ctr_Chr.ChrType.Turret && List_Alliance[num].OwnerChr == null)
			{
				list.Add(List_Alliance[num]);
				List_Alliance.RemoveAt(num);
			}
		}
		for (int num2 = List_Enemy.Count - 1; num2 >= 0; num2--)
		{
			if (List_Enemy[num2].NowChrType == Ctr_Chr.ChrType.Turret && List_Enemy[num2].OwnerChr == null)
			{
				List_Alliance.Add(List_Enemy[num2]);
				List_Enemy.RemoveAt(num2);
			}
		}
		for (int i = 0; i < list.Count; i++)
		{
			List_Enemy.Add(list[i]);
		}
		for (int num3 = List_Alliance.Count - 1; num3 >= 0; num3--)
		{
			if (List_Alliance[num3].NowChrType == Ctr_Chr.ChrType.Turret && List_Alliance[num3].OwnerChr == null)
			{
				List_Alliance[num3].SetTeam(true);
			}
		}
		for (int num4 = List_Enemy.Count - 1; num4 >= 0; num4--)
		{
			if (List_Enemy[num4].NowChrType == Ctr_Chr.ChrType.Turret && List_Enemy[num4].OwnerChr == null)
			{
				List_Enemy[num4].SetTeam(false);
			}
		}
		FollowCam.transform.position = new Vector3(TowerEnemy.transform.position.x, TowerEnemy.transform.position.y - 4f, FollowCam.transform.position.z);
	}

	protected override IEnumerator ConnectServer_Routine()
	{
		yield return null;
		if (devServer != null && (roomSocket == null || !roomSocket.Ready || Trans_SpawnPoint.childCount < 6))
		{
			ExitPreview("Socket or spawn points unavailable.");
			yield break;
		}
		TurretPositionSet();
		while (!TableDataMgr.Instance.isLoadComplete)
		{
			yield return null;
		}
		if (devServer != null)
		{
			NowBotMaster = devServer.List_RoomUserGsn[0];
		}
		else
		{
			ServerConnectMgr.RoomUserInfo playerInfo = ServerConnectMgr.Instance.Dic_RoomUserInfo[ServerConnectMgr.Instance.UserGsn];
			CheckAbleBot(playerInfo.chr, playerInfo.lv_hp, playerInfo.lv_pr, playerInfo.lv_sp);
		}
		if (JsonTableMgr.inst_.config_.version_.Equals("1.0.4"))
		{
			TowerAlliance.CustomHpSet(6000f);
			TowerEnemy.CustomHpSet(6000f);
		}
		else if (TableDataMgr.Instance.TD_CharacterInfo.ContainsKey("T_002"))
		{
			TowerAlliance.CustomHpSet(TableDataMgr.Instance.TD_CharacterInfo["T_002"].Hp_);
			TowerEnemy.CustomHpSet(TableDataMgr.Instance.TD_CharacterInfo["T_002"].Hp_);
		}
		else
		{
			TowerAlliance.CustomHpSet(5000f);
			TowerEnemy.CustomHpSet(5000f);
		}
		if (!ServerConnectMgr.Instance.isTeamA)
		{
			SetTeamB_Game();
		}
		yield return new WaitForSeconds(0.1f);
		for (int i = 0; i < ServerConnectMgr.Instance.List_RoomUserGsn.Count; i++)
		{
			string nowGsn = ServerConnectMgr.Instance.List_RoomUserGsn[i];
			ServerConnectMgr.RoomUserInfo nowUserInfo = ServerConnectMgr.Instance.Dic_RoomUserInfo[nowGsn];
			Ctr_Chr nowChr = GetPoolChr(nowUserInfo.chr);
			yield return null;
			if (!(nowChr != null))
			{
				if (devServer != null)
				{
					ExitPreview("Cannot load selected hero.");
					yield break;
				}
				continue;
			}
			nowChr.UserGsn = nowGsn;
			if (devServer != null) ConfigureDevHero(nowChr);
			nowChr.transform.SetParent(Trans_NodeChr);
			if (ServerConnectMgr.Instance.List_AllinceUserGsn.Contains(nowGsn))
			{
				if (nowGsn.Equals(ServerConnectMgr.Instance.UserGsn))
				{
					nowChr.isPlayer = true;
					Chr_Player = nowChr;
				}
				List_Alliance.Add(nowChr);
			}
			else
			{
				List_Enemy.Add(nowChr);
			}
			nowChr.SetNickName(nowUserInfo.nick, nowUserInfo.country);
			nowChr.Init_Chr(base.Trans_SpawnPoint.GetChild(i).position, nowUserInfo.lv_hp, nowUserInfo.lv_pr, nowUserInfo.lv_sp);
		}
		JSONObject sendJson = new JSONObject();
		sendJson.AddField("gsn", ServerConnectMgr.Instance.UserGsn);
		sendJson.AddField("channelno", (int)NowGameMode);
		sendJson.AddField("roomid", ServerConnectMgr.Instance.NowRoomID);
		if (devServer != null)
		{
			while (List_Alliance.Exists(c => !c.IsLoadComplete) || List_Enemy.Exists(c => !c.IsLoadComplete)) yield return null;
			foreach (var actor in List_Alliance) ConfigurePreviewTurret(actor);
			foreach (var actor in List_Enemy) ConfigurePreviewTurret(actor);
			sendJson.AddField("map_idx", devServer.NowMapIdx);
			joinSent = Time.realtimeSinceStartupAsDouble;
			SendRoomEvent("JOIN_ROOM", sendJson);
			while (!StartMutiGame || Time.realtimeSinceStartupAsDouble < startAt) yield return null;
			Obj_PanLoading.SetActive(false);
			StartGame();
			StartDevMovement();
			yield break;
		}
		ServerConnectMgr.Instance.SIO_SendEvent("JOIN_ROOM", sendJson);
		yield return new WaitForSeconds(0.1f);
		while (!StartMutiGame)
		{
			yield return null;
		}
		for (int j = 0; j < List_Alliance.Count; j++)
		{
			if (List_Alliance[j].NowChrType == Ctr_Chr.ChrType.Turret)
			{
				List_Alliance[j].AiMasterGSN = NowBotMaster;
				if (NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn))
				{
					List_Alliance[j].isPlayer = true;
					List_MyBot.Add(List_Alliance[j]);
					List_MyBotGSN.Add(List_Alliance[j].UserGsn);
				}
				else
				{
					List_Alliance[j].AutoTargeting = false;
				}
			}
		}
		for (int k = 0; k < List_Enemy.Count; k++)
		{
			if (List_Enemy[k].NowChrType == Ctr_Chr.ChrType.Turret)
			{
				List_Enemy[k].AiMasterGSN = NowBotMaster;
				if (NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn))
				{
					List_Enemy[k].isPlayer = true;
					List_MyBot.Add(List_Enemy[k]);
					List_MyBotGSN.Add(List_Enemy[k].UserGsn);
				}
				else
				{
					List_Enemy[k].AutoTargeting = false;
				}
			}
		}
		yield return new WaitForSeconds(1.5f);
		Obj_PanLoading.SetActive(false);
		StartGame();
	}

	private void ConfigurePreviewTurret(Ctr_Chr actor)
	{
		if (actor.NowChrType != Ctr_Chr.ChrType.Turret || actor.OwnerChr != null) return;
		actor.AiMasterGSN = NowBotMaster;
		actor.isPlayer = NowBotMaster == devServer.UserGsn;
		actor.AutoTargeting = actor.isPlayer;
		if (!actor.isPlayer) return;
		List_MyBot.Add(actor);
		List_MyBotGSN.Add(actor.UserGsn);
	}

	public override void StartGame()
	{
		FollowCam.smoothTime = 0.6f;
		base.StartGame();
		lbl_TeamHp_Blue.text = string.Format("{0:F0}", TowerAlliance.leftHp);
		lbl_TeamHp_Red.text = string.Format("{0:F0}", TowerEnemy.leftHp);
		Image image = img_TeamGuage_Blue;
		float fillAmount = 1f;
		img_TeamGuage_Red.fillAmount = fillAmount;
		image.fillAmount = fillAmount;
		Invoke("CamFollowReturn_Invoke", 0.8f);
	}

	private void CamFollowReturn_Invoke()
	{
		FollowCam.smoothTime = 0.1f;
	}

	protected override void Update()
	{
		if (leaving || devFinished) return;
		base.Update();
		if (!Obj_ImgWarning.activeSelf && Pan_AlertAtk.activeSelf)
		{
			Obj_ImgWarning.SetActive(true);
		}
	}

	protected override void GameTimeOver()
	{
		if (devServer != null)
		{
			EndGame = true;
			StartCoroutine(WaitForPreviewResult());
			return;
		}
		base.GameTimeOver();
		if (TowerAlliance.leftHp < TowerEnemy.leftHp)
		{
			OurTeamResult = 2;
		}
		else if (TowerAlliance.leftHp > TowerEnemy.leftHp)
		{
			OurTeamResult = 1;
		}
		else
		{
			OurTeamResult = 3;
		}
		Ctr_Chr ctr_Chr = null;
		int num = -100000;
		int num2 = -100000;
		for (int i = 0; i < List_Alliance.Count; i++)
		{
			if (List_Alliance[i].NowChrType != Ctr_Chr.ChrType.Character)
			{
				continue;
			}
			int num3 = List_Alliance[i].Cnt_Total_Kill * 3 - List_Alliance[i].Cnt_Total_Death * 2;
			int num4 = 0;
			if (List_Alliance[i].Dmg_Total_Tower > 0f)
			{
				num4 = (int)(List_Alliance[i].Dmg_Total_Tower / TowerEnemy.SetHp * 10f) * 5;
				num3 += num4;
			}
			if (num3 > num)
			{
				num = num3;
				ctr_Chr = List_Alliance[i];
				num2 = num4;
			}
			else if (num3 == num && ctr_Chr != null)
			{
				if (List_Alliance[i].Cnt_Total_Kill > ctr_Chr.Cnt_Total_Kill || (List_Alliance[i].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Alliance[i].Cnt_Total_Death < ctr_Chr.Cnt_Total_Death) || (List_Alliance[i].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Alliance[i].Cnt_Total_Death == ctr_Chr.Cnt_Total_Death && num4 > num2))
				{
					num = num3;
					ctr_Chr = List_Alliance[i];
					num2 = num4;
				}
				else if (List_Alliance[i].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Alliance[i].Cnt_Total_Death == ctr_Chr.Cnt_Total_Death && num4 == num2 && UnityEngine.Random.Range(0, 100) < 50)
				{
					num = num3;
					ctr_Chr = List_Alliance[i];
					num2 = num4;
				}
			}
		}
		for (int j = 0; j < List_Enemy.Count; j++)
		{
			if (List_Enemy[j].NowChrType != Ctr_Chr.ChrType.Character)
			{
				continue;
			}
			int num5 = List_Enemy[j].Cnt_Total_Kill * 5 - List_Enemy[j].Cnt_Total_Death * 2;
			int num6 = 0;
			if (List_Enemy[j].Dmg_Total_Tower > 0f)
			{
				num6 = (int)(List_Enemy[j].Dmg_Total_Tower / TowerAlliance.SetHp * 10f) * 3;
			}
			if (num5 > num)
			{
				num = num5;
				ctr_Chr = List_Enemy[j];
				num2 = num6;
			}
			else if (num5 == num && ctr_Chr != null)
			{
				if (List_Enemy[j].Cnt_Total_Kill > ctr_Chr.Cnt_Total_Kill || (List_Enemy[j].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Enemy[j].Cnt_Total_Death < ctr_Chr.Cnt_Total_Death) || (List_Enemy[j].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Enemy[j].Cnt_Total_Death == ctr_Chr.Cnt_Total_Death && num6 > num2))
				{
					num = num5;
					ctr_Chr = List_Enemy[j];
					num2 = num6;
				}
				else if (List_Enemy[j].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Enemy[j].Cnt_Total_Death == ctr_Chr.Cnt_Total_Death && num6 == num2 && UnityEngine.Random.Range(0, 100) < 50)
				{
					num = num5;
					ctr_Chr = List_Enemy[j];
					num2 = num6;
				}
			}
		}
		Chr_MVP = ctr_Chr;
		AppUtil.AppLog("Click_BotHUD_BattleMode_Mode_GameOver", string.Empty, string.Empty);
		Invoke("GameResultAct_Invoke", 1f);
	}

	private void GameResultAct_Invoke()
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary.Add("pg", "game_singleresult");
		dictionary.Add("gsn", NetDataMgr.Instance.MyUserInfo_.gsn_);
		dictionary.Add("mode", 2);
		dictionary.Add("map_idx", ServerConnectMgr.Instance.NowMapIdx);
		if (ServerConnectMgr.Instance.List_RoomUserGsn.Count > 1)
		{
			dictionary.Add("entry_user_cnt", ServerConnectMgr.Instance.List_RoomUserGsn.Count);
		}
		else
		{
			dictionary.Add("entry_user_cnt", 1);
			if (!ServerConnectMgr.Instance.UseLocalServer)
			{
				ServerConnectMgr.Instance.NowRoomID = Guid.NewGuid().ToString();
			}
		}
		dictionary.Add("room_id", ServerConnectMgr.Instance.NowRoomID);
		dictionary.Add("win", OurTeamResult);
		dictionary.Add("win_side", (!ServerConnectMgr.Instance.isTeamA) ? 1 : 2);
		dictionary.Add("win_type", (int)GameEnd_LeftTime);
		dictionary.Add("battle_rank", 0);
		dictionary.Add("first_kill", FirstKill_GSN);
		dictionary.Add("boss", 0);
		dictionary.Add("boss_play_time", 0);
		dictionary.Add("boss_kill", "0");
		dictionary.Add("boss_hp", 0);
		if (Chr_MVP.Equals(Chr_Player))
		{
			dictionary.Add("mvp", NetDataMgr.Instance.MyUserInfo_.gsn_);
		}
		else if (!string.IsNullOrEmpty(Chr_MVP.UserGsn))
		{
			if (!string.IsNullOrEmpty(Chr_MVP.AiMasterGSN))
			{
				dictionary.Add("mvp", Chr_MVP.UserGsn);
			}
			else
			{
				dictionary.Add("mvp", "0");
			}
		}
		else
		{
			dictionary.Add("mvp", "0");
		}
		JSONObject jSONObject = new JSONObject();
		if (ServerConnectMgr.Instance.isTeamA)
		{
			jSONObject.AddField("1", TowerEnemy.leftHp);
			jSONObject.AddField("2", TowerAlliance.leftHp);
		}
		else
		{
			jSONObject.AddField("1", TowerAlliance.leftHp);
			jSONObject.AddField("2", TowerEnemy.leftHp);
		}
		dictionary.Add("tower_hp", jSONObject.ToString());
		JSONObject jSONObject2 = new JSONObject();
		for (int i = 0; i < List_Alliance.Count; i++)
		{
			if (List_Alliance[i].NowChrType == Ctr_Chr.ChrType.Turret && List_Alliance[i].OwnerChr == null && List_Alliance[i].Idx_Turret > -1)
			{
				jSONObject2.AddField(List_Alliance[i].Idx_Turret.ToString(), (int)List_Alliance[i].leftHp);
			}
		}
		dictionary.Add("turret_allience_hp", jSONObject2.ToString());
		JSONObject jSONObject3 = new JSONObject();
		for (int j = 0; j < List_Enemy.Count; j++)
		{
			if (List_Enemy[j].NowChrType == Ctr_Chr.ChrType.Turret && List_Enemy[j].OwnerChr == null && List_Enemy[j].Idx_Turret > -1)
			{
				jSONObject3.AddField(List_Enemy[j].Idx_Turret.ToString(), (int)List_Enemy[j].leftHp);
			}
		}
		dictionary.Add("turret_enemy_hp", jSONObject3);
		dictionary.Add("turret_kill", Chr_Player.Cnt_Total_KillTurret);
		dictionary.Add("tower_damage", Chr_Player.Dmg_Total_Tower);
		dictionary.Add("play_char_id", TableDataMgr.Instance.TD_CharacterInfo[Chr_Player.ChrID].CharacterID_);
		dictionary.Add("total_kill", Chr_Player.Cnt_Total_Kill);
		dictionary.Add("total_death", Chr_Player.Cnt_Total_Death);
		dictionary.Add("get_potion", Chr_Player.Cnt_Total_GetPotion);
		dictionary.Add("get_jam", 0);
		dictionary.Add("primary_shot", Chr_Player.Cnt_Total_FireShot);
		dictionary.Add("super_shot", Chr_Player.Cnt_Total_FireSkill);
		ServerConnectMgr.Instance.WebAPI(dictionary, GameResultApi_Callback);
	}

	private void GameResultApi_Callback(bool _result, JSONObject _data)
	{
		if (!_result || _data["result"].str != "success" || _data["data"]["result"].str != "1")
		{
			if (_result)
			{
				Debug.LogErrorFormat("game_singleresult failed: {0}", _data["data"].ToString());
			}
			SystemMsg.show_msg(2000004, () =>
			{
				AppUtil.RestartApplication();
			});
			return;
		}
		GameResultJson = _data.GetField("data");
		ServerConnectMgr.Instance.LastGameResult = OurTeamResult;
		RecordReviewResult(OurTeamResult == 1);
		AppUtil.AppLog("Click_BotHUD_BattleMode_Mode_Result", string.Empty, string.Empty);
		Ani_Result.Play("ingame_result");
	}

	public override void DeadChr(Ctr_Chr _chr)
	{
		base.DeadChr(_chr);
		if (string.IsNullOrEmpty(_chr.AiMasterGSN) && _chr.isPlayer)
		{
			Obj_PanRespawn.SetActive(true);
		}
	}

	public void DamageTower(bool _isAllience)
	{
		lbl_TeamHp_Blue.text = string.Format("{0:F0}", TowerAlliance.leftHp);
		lbl_TeamHp_Red.text = string.Format("{0:F0}", TowerEnemy.leftHp);
		img_TeamGuage_Blue.fillAmount = TowerAlliance.leftHp / TowerAlliance.SetHp;
		img_TeamGuage_Red.fillAmount = TowerEnemy.leftHp / TowerEnemy.SetHp;
		if (_isAllience && !Pan_AlertAtk.activeSelf)
		{
			Pan_AlertAtk.SetActive(true);
			Invoke("DamageTowerNotice_DisableInvoke", 3f);
		}
	}

	private void DamageTowerNotice_DisableInvoke()
	{
		Pan_AlertAtk.SetActive(false);
	}

	public void DeadTower()
	{
		lbl_TeamHp_Blue.text = string.Format("{0:F0}", TowerAlliance.leftHp);
		lbl_TeamHp_Red.text = string.Format("{0:F0}", TowerEnemy.leftHp);
		img_TeamGuage_Blue.fillAmount = TowerAlliance.leftHp / TowerAlliance.SetHp;
		img_TeamGuage_Red.fillAmount = TowerEnemy.leftHp / TowerEnemy.SetHp;
		EndGame = true;
		if (devServer != null)
		{
			LeftgameTime = 0f;
			FollowCam.target = TowerAlliance.leftHp <= 0f ? TowerAlliance.transform : TowerEnemy.transform;
			StartCoroutine(WaitForPreviewResult());
			return;
		}
		StartCoroutine(TowerBoomAct());
	}

	private IEnumerator TowerBoomAct()
	{
		if (TowerAlliance.leftHp <= 0f)
		{
			FollowCam.target = TowerAlliance.transform;
		}
		else
		{
			FollowCam.target = TowerEnemy.transform;
		}
		if (ServerConnectMgr.Instance.isTeamA)
		{
			FollowCam.Offset.y--;
		}
		else
		{
			FollowCam.Offset.y++;
		}
		yield return new WaitForSeconds(0.1f);
		Time.timeScale = 0.2f;
		while (Time.timeScale < 1f)
		{
			yield return new WaitForSeconds(0.1f);
			Time.timeScale += 0.1f;
		}
		Time.timeScale = 1f;
		GameTimeOver();
	}
}
