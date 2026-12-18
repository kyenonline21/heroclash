using System;
using System.Collections;
using System.Collections.Generic;
using SocketIO;
using UnityEngine;
using UnityEngine.UI;

public class InGameMgr_BR : RoomGameMgr
{
	private string previewStatus = "Loading / waiting";
	private bool roomFinished;
	private double[] poisonStarts;
	private int nextPoisonWave;
	// Retreat as clouds appear, before damage starts. Leave room for the body collider.
	public float BotSafeLimit => nextPoisonWave == List_Poison.Count ? 20f : 20f - 2f * nextPoisonWave;
	private bool exposedToPoison;
	private string poisonHit;
	private double poisonHitUntil;

	protected override void Awake()
	{
		base.Awake();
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
		if (!roomFinished) ExitPreview("Disconnected from Battle Royale.", false);
	}

	private void OnPreviewEvent(SocketIOEvent message)
	{
		if (leaving || roomFinished) return;
		var data = message.data;
		if (message.name == "HIPASS_ERROR" || message.name == "HISYNC_ERROR")
		{
			Debug.LogWarning("Dev Battle Royale action rejected: " + data?.GetField("message")?.str);
			return;
		}
		if (message.name == "MATCH_ERROR")
		{
			ExitPreview(data?.GetField("message")?.str ?? "Battle Royale join rejected.");
			return;
		}
		if (data?.GetField("roomid")?.str != devServer.NowRoomID) return;
		switch (message.name)
		{
		case "HIPASS":
			if (StartMutiGame && data.GetField("sender")?.str != devServer.UserGsn) SIO_HiPassCallback(message);
			break;
		case "HISYNC":
			if (!StartMutiGame) return;
			if (data["tag"].str is "BOT_TAKEOVER" or "MASTER_CHANGED")
			{
				if (!ApplyBotHandoff(data)) ExitPreview("Invalid Battle Royale bot handoff.");
			}
			else if (data["tag"].str == "POISON")
			{
				if (data.GetField("gsn")?.str != devServer.UserGsn) return;
				var exposed = data.GetField("exposed");
				if (exposed == null || !exposed.IsBool)
				{
					ExitPreview("Invalid poison state.");
					return;
				}
				exposedToPoison = exposed.b;
				if (GameEnvironment.IsDevelopment)
					Debug.Log($"Dev BR poison: exposed={exposedToPoison}, wave={nextPoisonWave}, position={Chr_Player.transform.position}");
			}
			else if (data["tag"].str == "ELIMINATED")
			{
				lbl_Score.text = string.Format(JsonTableMgr.inst_.get_localize_str(18030007), (int)data["remaining"].f);
			}
			else if (data["tag"].str is "DROP_POTION" or "POTION" or "BOX_HP" or "BOX_RESPAWN" or "BOX_HIDE")
			{
				if (!TryApplyDevPotion(message)) ExitPreview("Invalid Battle Royale box or potion update.");
			}
			else if (data["tag"].str == "LIFE" && data.GetField("cause")?.str == "poison"
				&& data.GetField("gsn")?.str == devServer.UserGsn)
			{
				float before = Chr_Player.leftHp;
				ApplyDevHealth(message);
				if (!GameEnvironment.IsDevelopment) break;
				poisonHit = $"POISON -{before - Chr_Player.leftHp:F0} HP";
				poisonHitUntil = Time.realtimeSinceStartupAsDouble + 2;
				Debug.Log($"Dev BR poison: HP {before} -> {Chr_Player.leftHp}, server HP {data["hp"].f}");
			}
			else if (data["tag"].str == "LIFE" || data["tag"].str == "SPEED") ApplyDevHealth(message);
			break;
		case "MATCH_CANCEL":
		case "LEAVE_ROOM":
			string reason = data.GetField("reason")?.str;
			if (reason is "eliminated" or "last_survivor" or "timeout")
			{
				var rank = data.GetField("rank");
				var kills = data.GetField("kills");
				if (rank == null || !rank.IsNumber || rank.f < 1 || rank.f > devServer.List_RoomUserGsn.Count
					|| rank.f != (int)rank.f || kills == null || !kills.IsNumber || kills.f < 0 || kills.f != (int)kills.f
					|| data.GetField("reward")?.GetField("result")?.str != "1")
				{
					ExitPreview("Invalid Battle Royale standings.", false);
					return;
				}
				roomFinished = true;
				foreach (var bot in List_MyBot) bot.StopDevBotPath();
				rank_result = (int)rank.f;
				Chr_Player.Cnt_Total_Kill = (int)kills.f;
				lbl_resultRank.text = string.Format("No. {0}", rank_result);
				Obj_ImgWarning.SetActive(false);
				Obj_ImgDamage.SetActive(false);
				base.GameTimeOver();
				Obj_ptc_Win.SetActive(rank_result == 1);
				ShowBattleResult(data.GetField("reward"));
				return;
			}
			ExitPreview(data.GetField("reason")?.str ?? "Room closed.", false);
			break;
		case "JOIN_ROOM":
			if (!ReadJoinClock(data)) ExitPreview("Invalid room clock.");
			break;
		case "START":
			if (!StartMutiGame && (data.GetField("channelno")?.f != (int)GameMode.BR || !ReadRoomStart(data)
				|| !ReadPoisonSchedule(data.GetField("poison_ms"))))
				ExitPreview("Invalid Battle Royale start.");
			break;
		}
	}

	private bool ReadPoisonSchedule(JSONObject offsets)
	{
		if (offsets == null || !offsets.IsArray || offsets.Count == 0 || offsets.Count != List_Poison.Count) return false;
		poisonStarts = new double[offsets.Count];
		for (int i = 0; i < offsets.Count; i++)
		{
			var offset = offsets[i];
			if (List_Poison[i] == null || offset == null || !offset.IsNumber || offset.f <= 0
				|| offset.f >= SetGameTime * 1000 || (i > 0 && offset.f <= offsets[i - 1].f)) return false;
			poisonStarts[i] = startAt + offset.f / 1000d;
		}
		return true;
	}

	private void ExitPreview(string reason, bool notify = true)
	{
		if (leaving) return;
		leaving = true;
		StopAllCoroutines();
		Debug.Log("Dev Battle Royale exit: " + reason);
		if (notify && !roomFinished && roomSocket != null && roomSocket.Ready)
		{
			var data = new JSONObject();
			data.AddField("roomid", devServer.NowRoomID);
			SendRoomEvent("LEAVE_ROOM", data);
		}
		base.BtnClickHome();
	}

	public override void BtnClickHome()
	{
		if (devServer != null) ExitPreview("Left room.");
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
		if (!GameEnvironment.IsDevelopment || devServer == null || leaving || roomFinished) return;
		var area = Screen.safeArea;
		string status = previewStatus;
		if (Chr_Player != null && LeftgameTime > 0 && rank_result == 0)
		{
			status = $"{(exposedToPoison ? "POISON" : "SAFE")} | HP {Chr_Player.leftHp:F0}/{Chr_Player.MaxHp:F0} | Wave {nextPoisonWave}/{List_Poison.Count}";
		}
		if (GUI.Button(new Rect(area.x + 5, Screen.height - area.yMax + 34, Mathf.Min(420, area.width - 10), 52),
			$"BR | Map {devServer.NowMapIdx} | {DevRosterStatus} | Exit\n{status}")) BtnClickHome();
		if (Time.realtimeSinceStartupAsDouble < poisonHitUntil)
			GUI.Box(new Rect(area.center.x - 90, Screen.height - area.yMax + 92, 180, 36), poisonHit);
	}
#endif

	private class ContainChrInfo
	{
		public float containTime;

		public Ctr_Chr containChr;

		public List<Ctr_WaveBR> list_enterPoison = new List<Ctr_WaveBR>();

		public ContainChrInfo(Ctr_Chr _chr)
		{
			containTime = 0f;
			containChr = _chr;
		}
	}

	[SerializeField]
	private List<GameObject> List_Poison = new List<GameObject>();

	private int rank_result;

	private List<ContainChrInfo> List_PoisonEnterChr = new List<ContainChrInfo>();

	[SerializeField]
	private Text lbl_resultRank;

	[SerializeField]
	private Text lbl_resultUserNick;

	[SerializeField]
	private Image img_resultUserFlag;

	[SerializeField]
	private Transform Trans_resultChrRoot;

	[SerializeField]
	private GameObject Obj_ptc_Win;

	[SerializeField]
	private AudioClip snd_topRank;

	[SerializeField]
	private AudioClip snd_lowRank;

	[SerializeField]
	private AudioClip snd_midRank;

	protected override IEnumerator SigleGameLoad_Routine()
	{
		Obj_PanLoading.SetActive(true);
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
		yield return new WaitForSeconds(0.5f);
		List<int> list_rndSpwanIdx = new List<int>();
		for (int i = 0; i < base.Trans_SpawnPoint.childCount; i++)
		{
			list_rndSpwanIdx.Add(i);
		}
		int maxChr = JsonTableMgr.inst_.battle_mode_.GetEntryMemberCount(2);
		int matAbleLv = JsonTableMgr.inst_.common_.GetBeginner_Level(0);
		for (int j = 0; j < maxChr; j++)
		{
			Ctr_Chr nowChr;
			if (j == 0)
			{
				nowChr = (Chr_Player = GetPoolChr(playerInfo.chr));
				Chr_Player.isPlayer = true;
				Chr_Player.AutoTargeting = false;
				Chr_Player.SetNickName(playerInfo.nick, playerInfo.country);
				List_Alliance.Add(nowChr);
			}
			else
			{
				nowChr = GetPoolChr(GetAbleBotChrId(playerInfo.chr));
				nowChr.AutoTargeting = true;
				if (List_BotNickname.Count > 0)
				{
					int index = UnityEngine.Random.Range(0, List_BotNickname.Count);
					nowChr.SetNickName(List_BotNickname[index], List_BotCountry[index]);
					List_BotNickname.RemoveAt(index);
					List_BotCountry.RemoveAt(index);
				}
				else
				{
					nowChr.SetNickName(string.Format("G_{0}", UnityEngine.Random.Range(100000, 1000000)));
				}
				List_Enemy.Add(nowChr);
				if (NetDataMgr.Instance.MyUserInfo_.level_ < matAbleLv)
				{
					nowChr.SetCustomAtkRate(0.7f);
				}
			}
			nowChr.transform.SetParent(Trans_NodeChr);
			nowChr.transform.position = Vector3.zero;
			int nowBotLv = 0;
			if (Dic_BotCheckLv.ContainsKey(nowChr.ChrID))
			{
				nowBotLv = Dic_BotCheckLv[nowChr.ChrID];
			}
			if (j < base.Trans_SpawnPoint.childCount)
			{
				int index2 = UnityEngine.Random.Range(0, list_rndSpwanIdx.Count);
				if (j == 0)
				{
					nowChr.Init_Chr(base.Trans_SpawnPoint.GetChild(list_rndSpwanIdx[index2]).position, playerInfo.lv_hp, playerInfo.lv_pr, playerInfo.lv_sp);
				}
				else
				{
					nowChr.Init_Chr(base.Trans_SpawnPoint.GetChild(list_rndSpwanIdx[index2]).position, nowBotLv, nowBotLv, nowBotLv);
				}
				list_rndSpwanIdx.RemoveAt(index2);
			}
			else if (j == 0)
			{
				nowChr.Init_Chr(new Vector2(UnityEngine.Random.Range(worldLeftBottom.x, worldRightTop.x), UnityEngine.Random.Range(worldLeftBottom.y, worldRightTop.y)), playerInfo.lv_hp, playerInfo.lv_pr, playerInfo.lv_sp);
			}
			else
			{
				nowChr.Init_Chr(new Vector2(UnityEngine.Random.Range(worldLeftBottom.x, worldRightTop.x), UnityEngine.Random.Range(worldLeftBottom.y, worldRightTop.y)), nowBotLv, nowBotLv, nowBotLv);
			}
			yield return null;
		}
		yield return new WaitForSeconds(1.5f);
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
		ServerConnectMgr.RoomUserInfo playerInfo = ServerConnectMgr.Instance.Dic_RoomUserInfo[ServerConnectMgr.Instance.UserGsn];
		if (devServer == null) CheckAbleBot(playerInfo.chr, playerInfo.lv_hp, playerInfo.lv_pr, playerInfo.lv_sp);
		else
		{
			if (roomSocket == null || !roomSocket.Ready)
			{
				OnRoomDisconnected();
				yield break;
			}
			NowBotMaster = devServer.List_RoomUserGsn[0];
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
			if (devServer != null)
			{
				if (nowUserInfo.spawnIndex < 0 || nowUserInfo.spawnIndex >= Trans_SpawnPoint.childCount)
				{
					ExitPreview("Invalid Battle Royale spawn.");
					yield break;
				}
				nowChr.Init_Chr(Trans_SpawnPoint.GetChild(nowUserInfo.spawnIndex).position, nowUserInfo.lv_hp, nowUserInfo.lv_pr, nowUserInfo.lv_sp);
			}
			else if (i + 1 < base.Trans_SpawnPoint.childCount)
			{
				nowChr.Init_Chr(base.Trans_SpawnPoint.GetChild(i + 1).position, nowUserInfo.lv_hp, nowUserInfo.lv_pr, nowUserInfo.lv_sp);
			}
			else
			{
				nowChr.Init_Chr(new Vector2(UnityEngine.Random.Range(worldLeftBottom.x, worldRightTop.x), UnityEngine.Random.Range(worldLeftBottom.y, worldRightTop.y)), nowUserInfo.lv_hp, nowUserInfo.lv_pr, nowUserInfo.lv_sp);
			}
		}
		JSONObject sendJson = new JSONObject();
		sendJson.AddField("gsn", ServerConnectMgr.Instance.UserGsn);
		sendJson.AddField("channelno", (int)NowGameMode);
		sendJson.AddField("roomid", ServerConnectMgr.Instance.NowRoomID);
		if (devServer != null)
		{
			while (List_Alliance.Exists(c => !c.IsLoadComplete) || List_Enemy.Exists(c => !c.IsLoadComplete)) yield return null;
			sendJson.AddField("map_idx", devServer.NowMapIdx);
			joinSent = Time.realtimeSinceStartupAsDouble;
			SendRoomEvent("JOIN_ROOM", sendJson);
			while (!StartMutiGame || Time.realtimeSinceStartupAsDouble < startAt) yield return null;
			previewStatus = $"Players: {devServer.List_RoomUserGsn.Count} | Spawn: {playerInfo.spawnIndex}";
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
		Obj_PanLoading.SetActive(false);
		StartGame();
	}

	public override void StartGame()
	{
		Chr_Player.SetTeam(true);
		base.StartGame();
		int entryMemberCount = devServer != null ? devServer.List_RoomUserGsn.Count
			: JsonTableMgr.inst_.battle_mode_.GetEntryMemberCount((int)(NowGameMode - 1));
		lbl_Score.text = string.Format(JsonTableMgr.inst_.get_localize_str(18030007), entryMemberCount);
		if (devServer != null) return;
		Invoke("PoisonEnable_Invoke", SetGameTime / (float)(List_Poison.Count + 6) + 3f);
	}

	protected override void Update()
	{
		if (devServer != null)
		{
			if (leaving) return;
			while (!roomFinished && poisonStarts != null && nextPoisonWave < poisonStarts.Length
				&& Time.realtimeSinceStartupAsDouble >= poisonStarts[nextPoisonWave])
			{
				List_Poison[nextPoisonWave++].SetActive(true);
			}
			base.Update();
			if (!roomFinished && DevRoomEndTime.HasValue && Time.realtimeSinceStartupAsDouble > DevRoomEndTime.Value + 3)
				ExitPreview("Room close timed out.");
			return;
		}
		if (List_PoisonEnterChr.Count > 0)
		{
			float deltaTime = Time.deltaTime;
			for (int i = 0; i < List_PoisonEnterChr.Count; i++)
			{
				List_PoisonEnterChr[i].containTime += deltaTime;
				if (List_PoisonEnterChr[i].containChr.NowState != Ctr_Chr.ChrState.dead && List_PoisonEnterChr[i].containTime > 2f)
				{
					List_PoisonEnterChr[i].containChr.HitDamage(800f, null, List_MyBotGSN.Count > 0);
					List_PoisonEnterChr[i].containTime = 0f;
				}
			}
		}
		base.Update();
	}

	public override void PoisonAddChr(Ctr_Chr _chr, Ctr_WaveBR _enterPoison)
	{
		ContainChrInfo containChrInfo = List_PoisonEnterChr.Find((ContainChrInfo x) => x.containChr.Equals(_chr));
		if (containChrInfo == null)
		{
			containChrInfo = new ContainChrInfo(_chr);
			containChrInfo.list_enterPoison.Add(_enterPoison);
			List_PoisonEnterChr.Add(containChrInfo);
		}
		else if (!containChrInfo.list_enterPoison.Contains(_enterPoison))
		{
			containChrInfo.list_enterPoison.Add(_enterPoison);
		}
	}

	public override void PoisonRemoveChr(Ctr_Chr _chr, Ctr_WaveBR _enterPoison)
	{
		ContainChrInfo containChrInfo = List_PoisonEnterChr.Find((ContainChrInfo x) => x.containChr.Equals(_chr));
		if (containChrInfo != null && containChrInfo.list_enterPoison.Contains(_enterPoison))
		{
			containChrInfo.list_enterPoison.Remove(_enterPoison);
			if (containChrInfo.list_enterPoison.Count == 0)
			{
				List_PoisonEnterChr.Remove(containChrInfo);
			}
		}
	}

	private void PoisonEnable_Invoke()
	{
		for (int i = 0; i < List_Poison.Count; i++)
		{
			if (!List_Poison[i].activeSelf)
			{
				List_Poison[i].SetActive(true);
				break;
			}
		}
		if (!List_Poison[List_Poison.Count - 1].activeSelf && !Ani_Result.gameObject.activeSelf)
		{
			Invoke("PoisonEnable_Invoke", SetGameTime / (float)(List_Poison.Count + 6));
		}
	}

	protected override void GameTimeOver()
	{
		if (devServer != null) return;
		if (ServerConnectMgr.Instance.UseLocalServer && rank_result == 0)
		{
			int survivingEnemies = 0;
			foreach (Ctr_Chr enemy in List_Enemy)
			{
				if (enemy.NowChrType == Ctr_Chr.ChrType.Character && enemy.NowState != Ctr_Chr.ChrState.dead)
				{
					survivingEnemies++;
				}
			}
			rank_result = survivingEnemies + 1;
			lbl_resultRank.text = string.Format("No. {0}", rank_result);
		}
		base.GameTimeOver();
		AppUtil.AppLog("Click_BotHUD_BattleMode_Mode_GameOver", string.Empty, string.Empty);
		Invoke("GameResultAct_Invoke", 1f);
	}

	private void GameResultAct_Invoke()
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary.Add("pg", "game_singleresult");
		dictionary.Add("gsn", NetDataMgr.Instance.MyUserInfo_.gsn_);
		dictionary.Add("mode", 3);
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
		dictionary.Add("win_side", 0);
		dictionary.Add("win_type", (int)GameEnd_LeftTime);
		dictionary.Add("battle_rank", rank_result);
		dictionary.Add("first_kill", FirstKill_GSN);
		dictionary.Add("boss", 0);
		dictionary.Add("boss_play_time", 0);
		dictionary.Add("boss_kill", "0");
		dictionary.Add("boss_hp", 0);
		dictionary.Add("mvp", "0");
		dictionary.Add("tower_hp", "0");
		dictionary.Add("turret_allience_hp", "0");
		dictionary.Add("turret_enemy_hp", "0");
		dictionary.Add("turret_kill", 0);
		dictionary.Add("tower_damage", "0");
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
		ShowBattleResult(_data.GetField("data"));
	}

	private void ShowBattleResult(JSONObject reward)
	{
		GameResultJson = reward;
		RecordReviewResult(rank_result == 1);
		lbl_resultUserNick.text = Chr_Player.nickName;
		img_resultUserFlag.sprite = Chr_Player.Renderer_flag.sprite;
		GameObject gameObject = UnityEngine.Object.Instantiate(Resources.Load(string.Format("prefab/chr/result_ui/UI_{0}", Chr_Player.ChrID))) as GameObject;
		gameObject.transform.SetParent(Trans_resultChrRoot, false);
		AppUtil.AppLog("Click_BotHUD_BattleMode_Mode_Result", string.Empty, string.Empty);
		Ani_Result.Play("ingame_result");
		if (rank_result == 1)
		{
			AudioMgr.Instance.PlaySFX(snd_topRank);
			ServerConnectMgr.Instance.LastGameResult = 1;
		}
		else if (rank_result > 4)
		{
			AudioMgr.Instance.PlaySFX(snd_lowRank);
			if (rank_result == JsonTableMgr.inst_.battle_mode_.GetEntryMemberCount(2))
			{
				ServerConnectMgr.Instance.LastGameResult = 2;
			}
			else
			{
				ServerConnectMgr.Instance.LastGameResult = 3;
			}
		}
		else
		{
			AudioMgr.Instance.PlaySFX(snd_midRank);
			ServerConnectMgr.Instance.LastGameResult = 3;
		}
	}

	public override void RespwanChr(Ctr_Chr _chr)
	{
		if (devServer != null)
		{
			_chr.gameObject.SetActive(false);
			return;
		}
		base.RespwanChr(_chr);
		if (_chr.isPlayer && string.IsNullOrEmpty(_chr.AiMasterGSN))
		{
			int num = 0;
			for (int i = 0; i < List_Enemy.Count; i++)
			{
				if (List_Enemy[i].NowChrType == Ctr_Chr.ChrType.Character)
				{
					num++;
				}
			}
			lbl_Score.text = string.Format(JsonTableMgr.inst_.get_localize_str(18030007), num);
			if (!EndGame)
			{
				GameTimeOver();
			}
			if (!string.IsNullOrEmpty(Chr_Player.UserGsn) && NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn))
			{
				SIO_SendChangeBotMaster();
			}
			return;
		}
		if (_chr.NowChrType == Ctr_Chr.ChrType.Character)
		{
			_chr.transform.SetParent(Pool_Chr);
		}
		List_Enemy.Remove(_chr);
		int num2 = 0;
		for (int j = 0; j < List_Enemy.Count; j++)
		{
			if (List_Enemy[j].NowChrType == Ctr_Chr.ChrType.Character)
			{
				num2++;
			}
		}
		lbl_Score.text = string.Format(JsonTableMgr.inst_.get_localize_str(18030007), num2 + 1);
		if (num2 == 0 || rank_result == 1)
		{
			if (rank_result == 0)
			{
				rank_result = 1;
			}
			Obj_ptc_Win.SetActive(true);
			if (!EndGame)
			{
				GameTimeOver();
			}
		}
	}

	public override void DeadChr(Ctr_Chr _chr)
	{
		if (devServer != null)
		{
			_chr.Cnt_Total_Death++;
			return;
		}
		base.DeadChr(_chr);
		if (!_chr.Equals(Chr_Player))
		{
			return;
		}
		int num = 0;
		for (int i = 0; i < List_Enemy.Count; i++)
		{
			if (List_Enemy[i].NowChrType == Ctr_Chr.ChrType.Character && List_Enemy[i].NowState != Ctr_Chr.ChrState.dead)
			{
				num++;
			}
		}
		rank_result = num + 1;
		lbl_resultRank.text = string.Format("No. {0}", rank_result);
	}
}
