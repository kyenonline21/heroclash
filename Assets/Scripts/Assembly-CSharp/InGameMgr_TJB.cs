using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using SocketIO;
using UnityEngine;
using UnityEngine.UI;

public class InGameMgr_TJB : TeamGameMgr
{
	public static InGameMgr_TJB Instance_;

	[SerializeField]
	private Text lbl_TeamHp_Blue;

	[SerializeField]
	private Text lbl_TeamHp_Red;

	[SerializeField]
	private Image img_TeamGuage_Blue;

	[SerializeField]
	private Image img_TeamGuage_Red;

	private int Cnt_LeftCountdown = 16;

	[SerializeField]
	private AudioClip snd_ticktok;

	private string roomStatus;
	private int receivedMoves;
	private int receivedAttacks;
	private double devCountdownEnd;
	private readonly Dictionary<int, Ctr_Chest> devGems = new Dictionary<int, Ctr_Chest>();

	protected override void Awake()
	{
		base.Awake();
		Instance_ = this;
		if (ServerConnectMgr.Instance.DevRoomActive)
		{
			devServer = ServerConnectMgr.Instance;
			roomSocket = devServer.DevSocket;
			if (roomSocket != null)
			{
				roomSocket.RoomEvent += OnRoomEvent;
				roomSocket.MatchEvent += OnRoomEvent;
				roomSocket.Disconnected += OnRoomDisconnected;
			}
			roomStatus = "Loading";
			StartCoroutine(DevRoomTimeout());
		}
	}

	private IEnumerator DevRoomTimeout()
	{
		yield return new WaitForSecondsRealtime(35f);
		if (!StartMutiGame) ExitDevRoom("Room readiness timed out.");
	}

	protected override void OnRoomDisconnected()
	{
		if (!devFinished) ExitDevRoom("Disconnected from the Dev room.", false);
	}

	private void OnRoomEvent(SocketIOEvent message)
	{
		if (leaving || devFinished) return;
		var data = message.data;
		if (message.name == "HIPASS_ERROR" || message.name == "HISYNC_ERROR")
		{
			Debug.LogWarning("Dev action rejected: " + data?.GetField("message")?.str);
			return;
		}
		if (message.name == "MATCH_ERROR")
		{
			ExitDevRoom(data?.GetField("message")?.str ?? "Room request rejected.");
			return;
		}
		if (data?.GetField("roomid")?.str != devServer.NowRoomID) return;
		switch (message.name)
		{
		case "HISYNC":
			if (StartMutiGame) ApplyDevState(message);
			break;
		case "HIPASS":
			if (!StartMutiGame || EndGame || data.GetField("sender")?.str == devServer.UserGsn) return;
			if (data["tag"].str == "MOVE") receivedMoves++;
			if (data["tag"].str == "MOVE_BATCH") receivedMoves += data["moves"].Count;
			if (data["tag"].str == "FIRE") receivedAttacks++;
			SIO_HiPassCallback(message);
			break;
		case "MATCH_CANCEL":
		case "LEAVE_ROOM":
			if (data.GetField("reason")?.str == "finished")
			{
				if (!TryShowDevResult(data)) ExitDevRoom("Invalid Dev Team Jam result.", false);
				else lbl_Notice.gameObject.SetActive(false);
				return;
			}
			if (data["reason"].str == "settlement_failed" || data["reason"].str == "registration_failed")
			{
				EndGame = true;
				devFinished = true;
				LeftgameTime = 0;
				SystemMsg.show_msg("Team Jam could not save this match. No rewards were granted.", MsgTy.kOK,
					() => ExitDevRoom("Dev battle storage failed.", false));
				return;
			}
			ExitDevRoom(data.GetField("reason")?.str ?? "Room closed.", false);
			break;
		case "JOIN_ROOM":
			if (!ReadJoinClock(data))
			{
				ExitDevRoom("Invalid room clock.");
				return;
			}
			roomStatus = "Waiting for opponent";
			break;
		case "START":
			if (StartMutiGame) return;
			if (!ReadRoomStart(data))
			{
				ExitDevRoom("Invalid Team Jam start information.");
				return;
			}
			roomStatus = "Starting";
			break;
		}
	}

	private void ApplyDevState(SocketIOEvent message)
	{
		var data = message.data;
		switch (data["tag"].str)
		{
		case "BOT_TAKEOVER":
		case "MASTER_CHANGED":
			if (!ApplyBotHandoff(data))
			{
				ExitDevRoom("Invalid bot handoff.");
				return;
			}
			roomStatus = DevRosterStatus;
			break;
		case "LIFE":
		case "SPEED":
		case "RESPAWN":
			ApplyDevHealth(message);
			break;
		case "SPAWNJAM":
			if (Pool_Jam.childCount == 0)
			{
				ExitDevRoom("Gem pool exhausted.");
				return;
			}
			int id = (int)data["objID"].f;
			var spawned = Pool_Jam.GetChild(0).GetComponent<Ctr_Chest>();
			devGems.Add(id, spawned);
			if (!List_Chest.Contains(spawned)) List_Chest.Add(spawned);
			UpdateSpawnJam(new Vector3(data["x"].f, data["y"].f), id);
			break;
		case "GETJAM":
			int picked = (int)data["objID"].f;
			if (!devGems.TryGetValue(picked, out var gem))
			{
				ExitDevRoom("Unknown gem in Dev room.");
				return;
			}
			devGems.Remove(picked);
			gem.CancelInvoke("UpdateOpenState_Invoke");
			gem.UpdateChangeHide();
			GetCtrChr(data["gsn"].str).UpdateHasJam((int)data["cCnt"].f);
			break;
		case "SCORE":
			Point_Alliance = (int)data[devServer.isTeamA ? "scoreA" : "scoreB"].f;
			Point_Enemy = (int)data[devServer.isTeamA ? "scoreB" : "scoreA"].f;
			DisplayScore();
			if (!long.TryParse(data["countdown_ms"].str, out long deadline))
			{
				ExitDevRoom("Invalid gem countdown.");
				return;
			}
			devCountdownEnd = deadline == 0 ? 0 : deadline / 1000d - clockOffset.Value;
			if (deadline == 0) Cnt_LeftCountdown = 16;
			lbl_Notice.gameObject.SetActive(deadline != 0);
			break;
		default:
			ExitDevRoom("Unknown Dev battle event.");
			break;
		}
	}

	private void ExitDevRoom(string reason, bool notify = true)
	{
		if (leaving) return;
		leaving = true;
		EndGame = true;
		StopAllCoroutines();
		Debug.Log("Dev Team Jam exit: " + reason);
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
		if (devServer != null) ExitDevRoom("Left room.", !devFinished);
		else base.BtnClickHome();
	}

	protected override void OnDestroy()
	{
		if (roomSocket != null)
		{
			roomSocket.RoomEvent -= OnRoomEvent;
			roomSocket.MatchEvent -= OnRoomEvent;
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
		float y = Screen.height - Screen.safeArea.yMax + 34;
		string team = devServer.isTeamA ? "A" : "B";
		GUI.Box(new Rect(Screen.safeArea.x + 5, y, 300, 26),
			$"{devServer.NowRoomID.Substring(0, 8)} | Map {devServer.NowMapIdx} | Team {team} | {roomStatus}");
		if (GUI.Button(new Rect(Screen.safeArea.x + 5, y + 28, 110, 32), "Leave room")) BtnClickHome();
		GUI.Box(new Rect(Screen.safeArea.x + 120, y + 28, 185, 32), $"RX moves {receivedMoves} | attacks {receivedAttacks}");
	}
#endif

	protected override IEnumerator SigleGameLoad_Routine()
	{
		Obj_PanLoading.SetActive(true);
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
		int beUserLv = JsonTableMgr.inst_.common_.GetBeginner_Level(0);
		if (NetDataMgr.Instance.MyUserInfo_.level_ < beUserLv)
		{
			ServerConnectMgr.Instance.isTeamA = true;
		}
		else
		{
			ServerConnectMgr.Instance.isTeamA = UnityEngine.Random.Range(0, 1000) < 700;
		}
		yield return new WaitForSeconds(0.5f);
		string nowBotChrId = "C_001";
		List<string> list_AddEnemy = new List<string>();
		for (int i = 0; i < 6; i++)
		{
			Ctr_Chr ctr_Chr;
			if ((ServerConnectMgr.Instance.isTeamA && i == 0) || (!ServerConnectMgr.Instance.isTeamA && i == 1))
			{
				ctr_Chr = (Chr_Player = GetPoolChr(playerInfo.chr));
				Chr_Player.isPlayer = true;
				Chr_Player.AutoTargeting = false;
				Chr_Player.SetNickName(playerInfo.nick, playerInfo.country);
			}
			else
			{
				nowBotChrId = GetAbleBotChrId(playerInfo.chr);
				if ((ServerConnectMgr.Instance.isTeamA && i % 2 > 0) || (!ServerConnectMgr.Instance.isTeamA && i % 2 == 0))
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
			if ((ServerConnectMgr.Instance.isTeamA && i % 2 == 0) || (!ServerConnectMgr.Instance.isTeamA && i % 2 > 0))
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
			if ((ServerConnectMgr.Instance.isTeamA && i == 0) || (!ServerConnectMgr.Instance.isTeamA && i == 1))
			{
				ctr_Chr.Init_Chr(base.Trans_SpawnPoint.GetChild(i).position, playerInfo.lv_hp, playerInfo.lv_pr, playerInfo.lv_sp);
				continue;
			}
			int num = Dic_BotCheckLv[ctr_Chr.ChrID];
			ctr_Chr.Init_Chr(base.Trans_SpawnPoint.GetChild(i).position, num, num, num);
		}
		yield return new WaitForSeconds(0.5f);
		Cnt_LeftCountdown = 16;
		SpawnJamStart();
		yield return new WaitForSeconds(1f);
		Obj_PanLoading.SetActive(false);
		StartGame();
	}

	protected override IEnumerator ConnectServer_Routine()
	{
		yield return new WaitForSeconds(0.1f);
		while (!TableDataMgr.Instance.isLoadComplete)
		{
			yield return null;
		}
		if (devServer != null)
		{
			if (roomSocket == null || !roomSocket.Ready || Trans_SpawnPoint.childCount < 6)
			{
				ExitDevRoom("Socket or spawn points unavailable.");
				yield break;
			}
			NowBotMaster = devServer.JamServerBots ? "server" : devServer.List_RoomUserGsn[0];
		}
		else
		{
			ServerConnectMgr.RoomUserInfo playerInfo = ServerConnectMgr.Instance.Dic_RoomUserInfo[ServerConnectMgr.Instance.UserGsn];
			CheckAbleBot(playerInfo.chr, playerInfo.lv_hp, playerInfo.lv_pr, playerInfo.lv_sp);
		}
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
					ExitDevRoom("Cannot load selected hero.");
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
			// Init_Chr starts per-character loading that can span several frames.
			while (List_Alliance.Exists(c => !c.IsLoadComplete) || List_Enemy.Exists(c => !c.IsLoadComplete)) yield return null;
			sendJson.AddField("map_idx", devServer.NowMapIdx);
			joinSent = Time.realtimeSinceStartupAsDouble;
			SendRoomEvent("JOIN_ROOM", sendJson);
			while (!StartMutiGame || Time.realtimeSinceStartupAsDouble < startAt) yield return null;
			roomStatus = DevRosterStatus;
			Debug.Log($"Dev Team Jam: {roomStatus}, bot master {NowBotMaster}.");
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
		yield return new WaitForSeconds(0.1f);
		Cnt_LeftCountdown = 16;
		if (NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn))
		{
			SpawnJamStart();
		}
		yield return new WaitForSeconds(1f);
		Obj_PanLoading.SetActive(false);
		StartGame();
	}

	public override void StartGame()
	{
		FollowCam.smoothTime = 0.6f;
		base.StartGame();
		lbl_TeamHp_Blue.text = "0";
		lbl_TeamHp_Red.text = "0";
		Image image = img_TeamGuage_Blue;
		float fillAmount = 0f;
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
		if (devCountdownEnd > 0)
		{
			int remaining = Mathf.Max(0, Mathf.CeilToInt((float)(devCountdownEnd - Time.realtimeSinceStartupAsDouble)));
			if (remaining != Cnt_LeftCountdown)
			{
				Cnt_LeftCountdown = remaining;
				ShowJamCountdown();
			}
		}
		if (!Obj_ImgWarning.activeSelf && lbl_Notice.gameObject.activeSelf && Point_Enemy >= 10)
		{
			Obj_ImgWarning.SetActive(true);
		}
	}

	protected override void GameTimeOver()
	{
		if (devServer != null)
		{
			EndGame = true;
			roomStatus = "Waiting for result";
			StartCoroutine(DevResultTimeout());
			return;
		}
		base.GameTimeOver();
		CancelInvoke("CountdownJamBattleEnd_Invoke");
		CancelInvoke("SpawnJam_Invoke");
		if (Point_Alliance < Point_Enemy)
		{
			OurTeamResult = 2;
		}
		else if (Point_Alliance > Point_Enemy)
		{
			OurTeamResult = 1;
		}
		else
		{
			OurTeamResult = 3;
		}
		Ctr_Chr ctr_Chr = null;
		int num = -100000;
		for (int i = 0; i < List_Alliance.Count; i++)
		{
			if (List_Alliance[i].NowChrType != Ctr_Chr.ChrType.Character)
			{
				continue;
			}
			int num2 = List_Alliance[i].Cnt_Total_Kill * 3 - List_Alliance[i].Cnt_Total_Death * 2 + List_Alliance[i].Cnt_HasJam * 5;
			if (num2 > num)
			{
				num = num2;
				ctr_Chr = List_Alliance[i];
			}
			else if (num2 == num && ctr_Chr != null)
			{
				if (List_Alliance[i].Cnt_Total_Kill > ctr_Chr.Cnt_Total_Kill || (List_Alliance[i].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Alliance[i].Cnt_Total_Death < ctr_Chr.Cnt_Total_Death) || (List_Alliance[i].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Alliance[i].Cnt_Total_Death == ctr_Chr.Cnt_Total_Death && List_Alliance[i].Cnt_HasJam > ctr_Chr.Cnt_HasJam))
				{
					num = num2;
					ctr_Chr = List_Alliance[i];
				}
				else if (List_Alliance[i].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Alliance[i].Cnt_Total_Death == ctr_Chr.Cnt_Total_Death && List_Alliance[i].Cnt_HasJam == ctr_Chr.Cnt_HasJam && UnityEngine.Random.Range(0, 100) < 50)
				{
					num = num2;
					ctr_Chr = List_Alliance[i];
				}
			}
		}
		for (int j = 0; j < List_Enemy.Count; j++)
		{
			if (List_Enemy[j].NowChrType != Ctr_Chr.ChrType.Character)
			{
				continue;
			}
			int num3 = List_Enemy[j].Cnt_Total_Kill * 5 - List_Enemy[j].Cnt_Total_Death * 2 + List_Enemy[j].Cnt_HasJam * 3;
			if (num3 > num)
			{
				num = num3;
				ctr_Chr = List_Enemy[j];
			}
			else if (num3 == num && ctr_Chr != null)
			{
				if (List_Enemy[j].Cnt_Total_Kill > ctr_Chr.Cnt_Total_Kill || (List_Enemy[j].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Enemy[j].Cnt_Total_Death < ctr_Chr.Cnt_Total_Death) || (List_Enemy[j].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Enemy[j].Cnt_Total_Death == ctr_Chr.Cnt_Total_Death && List_Enemy[j].Cnt_HasJam > ctr_Chr.Cnt_HasJam))
				{
					num = num3;
					ctr_Chr = List_Enemy[j];
				}
				else if (List_Enemy[j].Cnt_Total_Kill == ctr_Chr.Cnt_Total_Kill && List_Enemy[j].Cnt_Total_Death == ctr_Chr.Cnt_Total_Death && List_Enemy[j].Cnt_HasJam == ctr_Chr.Cnt_HasJam && UnityEngine.Random.Range(0, 100) < 50)
				{
					num = num3;
					ctr_Chr = List_Enemy[j];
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
		dictionary.Add("mode", 1);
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
		dictionary.Add("tower_hp", "0");
		dictionary.Add("turret_allience_hp", "0");
		dictionary.Add("turret_enemy_hp", "0");
		dictionary.Add("turret_kill", 0);
		dictionary.Add("tower_damage", "0");
		dictionary.Add("play_char_id", TableDataMgr.Instance.TD_CharacterInfo[Chr_Player.ChrID].CharacterID_);
		dictionary.Add("total_kill", Chr_Player.Cnt_Total_Kill);
		dictionary.Add("total_death", Chr_Player.Cnt_Total_Death);
		dictionary.Add("get_potion", Chr_Player.Cnt_Total_GetPotion);
		dictionary.Add("get_jam", ServerConnectMgr.Instance.UseLocalServer
			? Chr_Player.Cnt_Total_GetJam : Chr_Player.Cnt_HasJam);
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

	public override void UpdateDropChrJam(Ctr_Chr _chr, List<Vector3> _listDrops)
	{
		base.UpdateDropChrJam(_chr, _listDrops);
		JamCountUpdate();
	}

	private IEnumerator DevResultTimeout()
	{
		yield return new WaitForSecondsRealtime(5f);
		if (!devFinished) ExitDevRoom("Dev result timed out.");
	}

	public void JamCountUpdate()
	{
		if (devServer != null) return;
		Point_Alliance = (Point_Enemy = 0);
		for (int i = 0; i < List_Alliance.Count; i++)
		{
			Point_Alliance += List_Alliance[i].Cnt_HasJam;
		}
		for (int j = 0; j < List_Enemy.Count; j++)
		{
			Point_Enemy += List_Enemy[j].Cnt_HasJam;
		}
		DisplayScore();
		if (Point_Alliance > 9 || Point_Enemy > 9)
		{
			if (Cnt_LeftCountdown > 15)
			{
				Cnt_LeftCountdown = 15;
				Invoke("CountdownJamBattleEnd_Invoke", 0.1f);
			}
		}
		else
		{
			lbl_Notice.gameObject.SetActive(false);
			Cnt_LeftCountdown = 16;
			CancelInvoke("CountdownJamBattleEnd_Invoke");
		}
	}

	private void DisplayScore()
	{
		lbl_TeamHp_Blue.text = Point_Alliance.ToString();
		lbl_TeamHp_Red.text = Point_Enemy.ToString();
		if (Point_Alliance > 10)
		{
			img_TeamGuage_Blue.fillAmount = 1f;
		}
		else
		{
			img_TeamGuage_Blue.fillAmount = (float)Point_Alliance / 10f;
		}
		if (Point_Enemy > 10)
		{
			img_TeamGuage_Red.fillAmount = 1f;
		}
		else
		{
			img_TeamGuage_Red.fillAmount = (float)Point_Enemy / 10f;
		}
	}

	public void SpawnJamStart()
	{
		InvokeRepeating("SpawnJam_Invoke", 0.1f, 10f);
	}

	public void SpawnJamStop()
	{
		CancelInvoke("SpawnJam_Invoke");
	}

	private void SpawnJam_Invoke()
	{
		if (string.IsNullOrEmpty(Chr_Player.UserGsn))
		{
			UpdateSpawnJam(new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), UnityEngine.Random.Range(-1.5f, 1.5f)));
		}
		else if (NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn))
		{
			Cnt_DropJam++;
			SIO_SendSpawnJam(new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), UnityEngine.Random.Range(-1.5f, 1.5f)), Cnt_DropJam);
		}
	}

	public void UpdateSpawnJam(Vector3 _destPos, int _idx = -1)
	{
		if (Pool_Jam.childCount > 0)
		{
			Transform child = Pool_Jam.GetChild(0);
			child.SetParent(Trans_NodeWorld);
			child.position = Vector3.zero;
			if (_idx > -1)
			{
				child.GetComponent<Ctr_Chest>().idx_Chest = _idx;
			}
			child.GetComponent<Ctr_Chest>().InitChest();
			child.DOMove(_destPos, 0.2f);
		}
	}

	private void ShowJamCountdown()
	{
		AudioMgr.Instance.PlaySFX(snd_ticktok);
		lbl_Notice.text = string.Format("<color=#7AF6FFFF>{0} :</color>\n<size=80>{1}</size>",
			JsonTableMgr.inst_.get_localize_str(Point_Alliance >= 10 ? 18030004 : 18030005), Cnt_LeftCountdown);
		lbl_Notice.gameObject.SetActive(true);
	}

	private void CountdownJamBattleEnd_Invoke()
	{
		if (Cnt_LeftCountdown >= 0)
		{
			ShowJamCountdown();
			Cnt_LeftCountdown--;
			Invoke("CountdownJamBattleEnd_Invoke", 1f);
		}
		else
		{
			lbl_Notice.gameObject.SetActive(false);
			GameTimeOver();
		}
	}
}
