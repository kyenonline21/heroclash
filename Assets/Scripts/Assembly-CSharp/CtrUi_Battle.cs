using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.WebSockets;
using SocketIO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class CtrUi_Battle : CtrUiPan
{
	public enum GameMode
	{
		TeamJamBattle = 1,
		TeamDefense = 2,
		BattleRoyale = 3,
		Boss = 4
	}

	private readonly int[] ModeNameID = new int[3] { 18000001, 18000002, 18000003 };

	public GameMode NowGameMode = GameMode.BattleRoyale;

	[SerializeField]
	private GameObject Pan_LoadGame;

	[SerializeField]
	private GameObject Pan_WaitUser;

	[SerializeField]
	private Text lbl_waitUser;

	[SerializeField]
	private Text lbl_modeName;

	[SerializeField]
	private Text lbl_gameTip;

	[SerializeField]
	private Text lbl_maxWaitTime;

	[SerializeField]
	private Text lbl_subject;

	[SerializeField]
	private Text lbl_battleType;

	[SerializeField]
	private Button btn_MatchCancel;

	[SerializeField]
	private Image img_modeBg;

	[SerializeField]
	private Image img_modeFlag;

	[SerializeField]
	private Image img_modeIcon;

	[SerializeField]
	private List<Sprite> List_modeSprite = new List<Sprite>();

	[SerializeField]
	private List<Sprite> List_flagSprite = new List<Sprite>();

	[SerializeField]
	private List<Sprite> List_iconSprite = new List<Sprite>();

	private int SelectHeroID;

	private int waitTime;
	private DevPresenceSocket devMatch;
	private bool cancelling;

	public void StartMatch(int _selChr, GameMode _mode, bool _isTuto = false)
	{
		SelectHeroID = _selChr;
		NowGameMode = _mode;
		int num = (int)(_mode - 1);
		lbl_modeName.text = JsonTableMgr.inst_.get_localize_str(ModeNameID[num]);
		img_modeBg.sprite = List_modeSprite[num];
		img_modeFlag.sprite = List_flagSprite[num];
		img_modeIcon.sprite = List_iconSprite[num];
		switch (_mode)
		{
		case GameMode.TeamJamBattle:
			lbl_subject.text = JsonTableMgr.inst_.get_localize_str(18010001);
			lbl_battleType.text = "TEAM BATTLE";
			break;
		case GameMode.TeamDefense:
			lbl_subject.text = JsonTableMgr.inst_.get_localize_str(18010002);
			lbl_battleType.text = "TEAM BATTLE";
			break;
		case GameMode.BattleRoyale:
			lbl_subject.text = JsonTableMgr.inst_.get_localize_str(18010003);
			lbl_battleType.text = string.Empty;
			break;
		}
		lbl_gameTip.text = JsonTableMgr.inst_.get_localize_str(UnityEngine.Random.Range(4010001, 4010011));
		AppUtil.AppLog("Click_BotHUD_BattleMode_Mode_Matching", "Mode", NowGameMode.ToString());
		btn_MatchCancel.gameObject.SetActive(!_isTuto);
		base.gameObject.SetActive(true);
	}

	public void StartMatch(string _selChr, GameMode _mode)
	{
		SelectHeroID = TableDataMgr.Instance.TD_CharacterInfo[_selChr].CharacterID_;
		NowGameMode = _mode;
		AppUtil.AppLog("Click_BotHUD_BattleMode_Mode_Matching", "Mode", NowGameMode.ToString());
		base.gameObject.SetActive(true);
	}

	public override void InitView()
	{
		base.InitView();
		ServerConnectMgr.Instance.List_RoomUserGsn.Clear();
		ServerConnectMgr.Instance.List_AllinceUserGsn.Clear();
		ServerConnectMgr.Instance.Dic_RoomUserInfo.Clear();
		ServerConnectMgr.Instance.UserGsn = string.Empty;
		var server = ServerConnectMgr.Instance;
		bool devOnline = server.MultiplayerEnabled && btn_MatchCancel.gameObject.activeSelf
			&& (NowGameMode == GameMode.TeamJamBattle || (NowGameMode == GameMode.TeamDefense && server.DefensePreview)
				|| (NowGameMode == GameMode.BattleRoyale && server.BattleRoyalePreview));
		int num = devOnline ? server.MatchTimeout : UnityEngine.Random.Range(4, 7);
		lbl_maxWaitTime.text = string.Format(JsonTableMgr.inst_.get_localize_str(18020018), num);
		Pan_WaitUser.SetActive(true);
		waitTime = 0;
		lbl_waitUser.text = string.Format("{0:00}", waitTime);
		InvokeRepeating("RefreshWaitTime_Invoke", 1f, 1f);
		if (devOnline)
		{
			if (server.DevSocket == null || !server.DevSocket.Ready)
			{
				server.StartMultiplayerPresence();
				CloseDevMatch(JsonTableMgr.inst_.get_localize_str(2000001));
				return;
			}
			devMatch = server.DevSocket;
			devMatch.MatchEvent += OnDevMatch;
			devMatch.Disconnected += DevDisconnected;
			Invoke(nameof(DevMatchDeadline), num + 3f);
			SendDevMatch(devMatch, "MATCH_REQUEST", MatchRequest());
			return;
		}
		int multiMatch_Level = JsonTableMgr.inst_.common_.GetMultiMatch_Level(0);
		if (ServerConnectMgr.Instance.UseLocalServer || multiMatch_Level == 0 || NetDataMgr.Instance.MyUserInfo_.level_ < multiMatch_Level)
		{
			if (!btn_MatchCancel.gameObject.activeSelf)
			{
				Invoke("StartSingleGame", 3f);
			}
			else
			{
				Invoke("StartSingleGame", num - UnityEngine.Random.Range(0, 3));
			}
		}
		else if (JsonTableMgr.inst_.common_.GetisTimeZoneUse(0) && (DateTimeOffset.Now.Offset.TotalHours < 6.0 || DateTimeOffset.Now.Offset.TotalHours > 11.0))
		{
			Invoke("StartSingleGame", num - UnityEngine.Random.Range(0, 3));
		}
		else
		{
			ServerConnectMgr.Instance.SIO_AddListener("MATCH_INFO", SIO_MatchInfoCallback);
			ServerConnectMgr.Instance.SIO_AddListener("MATCH_TIMEOUT", SIO_MatchTimeoutCallback);
			ServerConnectMgr.Instance.SIO_AddListener("MATCH_CANCEL", SIO_MatchCancelCallback);
			StartCoroutine(ConnectServerBattle());
		}
	}

	private void OnDisable()
	{
		if (devMatch != null)
		{
			if (!cancelling && devMatch.Ready) SendDevMatch(devMatch, "MATCH_CANCEL", new JSONObject());
			DetachDevMatch();
		}
		RemoveSIO_Listener();
	}

	private void DetachDevMatch()
	{
		CancelInvoke(nameof(DevMatchDeadline));
		CancelInvoke(nameof(RefreshWaitTime_Invoke));
		if (devMatch != null)
		{
			devMatch.MatchEvent -= OnDevMatch;
			devMatch.Disconnected -= DevDisconnected;
			devMatch = null;
		}
		cancelling = false;
		btn_MatchCancel.interactable = true;
	}

	private void CloseDevMatch(string error = null)
	{
		DetachDevMatch();
		Pan_WaitUser.SetActive(false);
		gameObject.SetActive(false);
		if (!string.IsNullOrEmpty(error))
		{
			Debug.LogWarning(error);
			SystemMsg.show_msg(error, MsgTy.kOK);
		}
	}

	private void DevDisconnected()
	{
		CloseDevMatch(JsonTableMgr.inst_.get_localize_str(2000001));
	}

	private void DevMatchDeadline()
	{
		if (!cancelling && devMatch.Ready) SendDevMatch(devMatch, "MATCH_CANCEL", new JSONObject());
		CloseDevMatch(JsonTableMgr.inst_.get_localize_str(2000001));
	}

	private async void SendDevMatch(DevPresenceSocket socket, string name, JSONObject data)
	{
		try
		{
			await socket.EmitAsync(name, data);
		}
		catch (Exception error) when (error is WebSocketException || error is SocketIOException || error is OperationCanceledException)
		{
			Debug.LogWarning("Dev " + name + " failed: " + error.Message);
			if (devMatch == socket) DevDisconnected();
		}
	}

	private void OnDevMatch(SocketIOEvent message)
	{
		if (cancelling && message.name != "MATCH_CANCEL" && message.name != "MATCH_ERROR") return;
		switch (message.name)
		{
		case "MATCH_WAITING":
			var queue = message.data;
			string label = NowGameMode == GameMode.BattleRoyale ? "BATTLE ROYALE" : "TEAM BATTLE";
			lbl_battleType.text = $"{label}  {(int)queue["count"].f}/{(int)queue["capacity"].f}";
			waitTime = ServerConnectMgr.Instance.MatchTimeout - (int)queue["timeout"].f;
			lbl_waitUser.text = string.Format("{0:00}", waitTime);
			break;
		case "MATCH_SOLO":
			string soloId = message.data?.GetField("roomid")?.str;
			var soloMap = message.data?.GetField("map_idx");
			if (!ServerConnectMgr.Instance.AllowBotFill || string.IsNullOrEmpty(soloId)
				|| !soloId.StartsWith("solo-", StringComparison.Ordinal) || !Guid.TryParseExact(soloId.Substring(5), "D", out _)
				|| message.data.GetField("channelno")?.f != (int)NowGameMode
				|| soloMap == null || !soloMap.IsNumber || soloMap.f < 0 || soloMap.f > 2 || soloMap.f != (int)soloMap.f)
			{
				CloseDevMatch("Invalid solo match information.");
				return;
			}
			DetachDevMatch();
			BeginBotBattle(soloId, (int)soloMap.f);
			break;
		case "MATCH_INFO":
			var users = message.data?.GetField("userlist");
			var map = message.data?.GetField("map_idx");
			var channel = message.data?.GetField("channelno");
			string room = message.data?.GetField("roomid")?.str;
			string self = NetDataMgr.Instance.MyGsn_;
			if (!Guid.TryParseExact(room, "D", out _) || map == null || !map.IsNumber || map.f < 0 || map.f > 2 || map.f != (int)map.f
				|| (channel == null ? NowGameMode != GameMode.TeamJamBattle : !channel.IsNumber || channel.f != (int)NowGameMode)
				|| !ValidDevRoster(users, self))
			{
				SendDevMatch(devMatch, "MATCH_CANCEL", new JSONObject());
				CloseDevMatch("Invalid match information.");
				return;
			}
			DetachDevMatch();
			SIO_MatchInfoCallback(message);
			break;
		case "MATCH_TIMEOUT":
			if (!ServerConnectMgr.Instance.AllowBotFill || NowGameMode == GameMode.BattleRoyale)
			{
				CloseDevMatch("No opponent found.");
				return;
			}
			DetachDevMatch();
			StartSingleGame();
			break;
		case "MATCH_CANCEL":
			CloseDevMatch(message.data?.GetField("reason")?.str == "peer_disconnected" ? "Opponent disconnected." : null);
			break;
		case "MATCH_ERROR":
			CloseDevMatch(cancelling ? null : "Matchmaking failed: " + message.data?.GetField("message")?.str);
			break;
		}
	}

	public void StartFriendly(SocketIOEvent message, GameMode mode, string format)
	{
		NowGameMode = mode;
		var server = ServerConnectMgr.Instance;
		var data = message.data;
		string id = data["roomid"]?.str;
		var map = data["map_idx"];
		if (id == null || !id.StartsWith("friendly-", StringComparison.Ordinal) || !Guid.TryParseExact(id.Substring(9), "D", out _)
			|| data["format"]?.str != format || data["channelno"]?.f != (int)mode
			|| map == null || !map.IsNumber || map.f < 0 || map.f > 2 || map.f != (int)map.f
			|| !ValidDevRoster(data["userlist"], NetDataMgr.Instance.MyGsn_, format))
		{
			if (server.DevSocket?.Ready == true) SendDevMatch(server.DevSocket, "MATCH_CANCEL", new JSONObject());
			SystemMsg.show_msg("Invalid friendly match.", MsgTy.kOK);
			return;
		}
		server.List_AllinceUserGsn.Clear();
		server.Dic_RoomUserInfo.Clear();
		SIO_MatchInfoCallback(message);
	}

	private bool ValidDevRoster(JSONObject users, string self, string format = null)
	{
		bool allowBots = ServerConnectMgr.Instance.AllowBotFill;
		int slots = NowGameMode == GameMode.BattleRoyale ? 8 : 6;
		int expected = format == null ? (allowBots ? slots : 2) : format == "1v1" ? 2 : format == "2v2" ? 4 : 6;
		if (users == null || !users.IsArray || users.Count != expected) return false;
		var ids = new HashSet<string>();
		var spawns = new HashSet<int>();
		for (int i = 0; i < users.Count; i++)
		{
			var player = users[i];
			string id = player?.GetField("gsn")?.str;
			if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(player.GetField("nickname")?.str)
				|| !ValidDevHero(player)) return false;
			if (!ids.Add(id)) return false;
			if (NowGameMode == GameMode.BattleRoyale)
			{
				var spawn = player.GetField("spawn_idx");
				if (spawn == null || !spawn.IsNumber || spawn.f < 0 || spawn.f != (int)spawn.f
					|| !spawns.Add((int)spawn.f)) return false;
			}
			bool bot = id.StartsWith("bot-", StringComparison.Ordinal);
			if (format != null && bot != (format == "3vAI" && i % 2 == 1)) return false;
			if (bot && (!allowBots || i == 0 || id != $"bot-{i}")) return false;
		}
		return ids.Contains(self);
	}

	private static bool ValidDevHero(JSONObject player)
	{
		var id = player.GetField("char_id");
		return id != null && id.IsNumber && id.f == (int)id.f
			&& TableDataMgr.Instance.TD_CharacterInfoSvID.ContainsKey((int)id.f)
			&& player.GetField("country")?.IsString == true
			&& player.GetField("health_lv")?.IsNumber == true
			&& player.GetField("primary_lv")?.IsNumber == true
			&& player.GetField("super_lv")?.IsNumber == true;
	}

	public void ClickChangeTip()
	{
		lbl_gameTip.text = JsonTableMgr.inst_.get_localize_str(UnityEngine.Random.Range(4010001, 4010011));
	}

	private void RemoveSIO_Listener()
	{
		ServerConnectMgr.Instance.SIO_RemoveListener("MATCH_INFO", SIO_MatchInfoCallback);
		ServerConnectMgr.Instance.SIO_RemoveListener("MATCH_TIMEOUT", SIO_MatchTimeoutCallback);
		ServerConnectMgr.Instance.SIO_RemoveListener("MATCH_CANCEL", SIO_MatchCancelCallback);
	}

	private void RefreshWaitTime_Invoke()
	{
		waitTime++;
		lbl_waitUser.text = string.Format("{0:00}", waitTime);
	}

	public void BtnClickMatchCancel()
	{
		AppUtil.AppLog("Click_BotHUD_BattleMode_Mode_Match_X", "Mode", NowGameMode.ToString());
		AudioMgr.Instance.PlaySFX(UISoundList.inst_.btn_);
		btn_MatchCancel.interactable = false;
		if (devMatch != null)
		{
			cancelling = true;
			CancelInvoke(nameof(DevMatchDeadline));
			Invoke(nameof(DevMatchDeadline), 3f);
			SendDevMatch(devMatch, "MATCH_CANCEL", new JSONObject());
			return;
		}
		int multiMatch_Level = JsonTableMgr.inst_.common_.GetMultiMatch_Level(0);
		if (ServerConnectMgr.Instance.UseLocalServer || multiMatch_Level == 0 || NetDataMgr.Instance.MyUserInfo_.level_ < multiMatch_Level)
		{
			CancelInvoke("StartSingleGame");
			ServerConnectMgr.Instance.List_RoomUserGsn.Clear();
			ServerConnectMgr.Instance.List_AllinceUserGsn.Clear();
			ServerConnectMgr.Instance.Dic_RoomUserInfo.Clear();
			ServerConnectMgr.Instance.UserGsn = string.Empty;
			ServerConnectMgr.Instance.SIO_Close();
			SelectHeroID = 0;
			Pan_WaitUser.SetActive(false);
			btn_MatchCancel.interactable = true;
			CancelInvoke("RefreshWaitTime_Invoke");
			base.gameObject.SetActive(false);
		}
		else
		{
			StopCoroutine("ConnectServerBattle");
			CancelInvoke("RefreshWaitTime_Invoke");
			if (!ServerConnectMgr.Instance.isLoginSIO)
			{
				SIO_MatchCancelCallback(null);
				return;
			}
			JSONObject jSONObject = new JSONObject();
			jSONObject.AddField("gsn", ServerConnectMgr.Instance.UserGsn);
			ServerConnectMgr.Instance.SIO_SendEvent("MATCH_CANCEL", jSONObject);
		}
	}

	private IEnumerator ConnectServerBattle()
	{
		if (!TableDataMgr.Instance.isLoadComplete)
		{
			Debug.Log("TableDataMgr Data Load Check Start!");
			yield return null;
		}
		if (!ServerConnectMgr.Instance.isConnectSIO)
		{
			ServerConnectMgr.Instance.SIO_Connect();
		}
		while (!ServerConnectMgr.Instance.isLoginSIO)
		{
			yield return null;
		}
		yield return new WaitForSeconds(1f);
		ServerConnectMgr.Instance.SIO_SendEvent("MATCH_REQUEST", MatchRequest());
	}

	private JSONObject MatchRequest()
	{
		JSONObject sendJson = new JSONObject();
		sendJson.AddField("gsn", NetDataMgr.Instance.MyGsn_);
		sendJson.AddField("channelno", (int)NowGameMode);
		sendJson.AddField("char_selection", SelectHeroID);
		if (devMatch != null) sendJson.AddField("move_batch", true);
		if (devMatch != null && GameEnvironment.IsStaging && NowGameMode == GameMode.TeamJamBattle)
			sendJson.AddField("jam_server_bots", true);
		if (devMatch != null && ServerConnectMgr.Instance.UseLocalServer && ServerConnectMgr.Instance.AllowBotFill)
			sendJson.AddField("local_bots", true);
		return sendJson;
	}

	private void SIO_MatchInfoCallback(SocketIOEvent _ev)
	{
		Pan_WaitUser.SetActive(false);
		Pan_LoadGame.SetActive(true);
		ServerConnectMgr.Instance.List_RoomUserGsn.Clear();
		ServerConnectMgr.Instance.UserGsn = NetDataMgr.Instance.MyGsn_;
		ServerConnectMgr.Instance.NowRoomID = _ev.data.GetField("roomid").str;
		ServerConnectMgr.Instance.JamServerBots = GameEnvironment.IsStaging && NowGameMode == GameMode.TeamJamBattle
			&& _ev.data.GetField("jam_server_bots")?.b == true;
		ServerConnectMgr.Instance.NowMapIdx = (int)_ev.data.GetField("map_idx").f;
		List<JSONObject> list = _ev.data.GetField("userlist").list;
		int num = -1;
		for (int i = 0; i < list.Count; i++)
		{
			string str = list[i].GetField("gsn").str;
			if (str.Equals(ServerConnectMgr.Instance.UserGsn))
			{
				num = i;
			}
			ServerConnectMgr.Instance.List_RoomUserGsn.Add(str);
			ServerConnectMgr.RoomUserInfo roomUserInfo = new ServerConnectMgr.RoomUserInfo();
			roomUserInfo.gsn = str;
			if (NowGameMode == GameMode.BattleRoyale && ServerConnectMgr.Instance.DevRoomActive)
				roomUserInfo.spawnIndex = (int)list[i].GetField("spawn_idx").f;
			roomUserInfo.nick = list[i].GetField("nickname").str;
			roomUserInfo.country = list[i].GetField("country").str;
			int key = (int)list[i].GetField("char_id").f;
			roomUserInfo.chr = TableDataMgr.Instance.TD_CharacterInfoSvID[key].PrefabID_;
			roomUserInfo.lv_hp = (int)list[i].GetField("health_lv").f;
			roomUserInfo.lv_pr = (int)list[i].GetField("primary_lv").f;
			roomUserInfo.lv_sp = (int)list[i].GetField("super_lv").f;
			ServerConnectMgr.Instance.Dic_RoomUserInfo.Add(str, roomUserInfo);
		}
		if (NowGameMode == GameMode.BattleRoyale)
		{
			ServerConnectMgr.Instance.List_AllinceUserGsn.Add(ServerConnectMgr.Instance.UserGsn);
		}
		else
		{
			if (num % 2 == 0)
			{
				ServerConnectMgr.Instance.isTeamA = true;
			}
			else
			{
				ServerConnectMgr.Instance.isTeamA = false;
			}
			for (int j = 0; j < ServerConnectMgr.Instance.List_RoomUserGsn.Count; j++)
			{
				if (j % 2 == 0 && ServerConnectMgr.Instance.isTeamA)
				{
					ServerConnectMgr.Instance.List_AllinceUserGsn.Add(ServerConnectMgr.Instance.List_RoomUserGsn[j]);
				}
				else if (j % 2 == 1 && !ServerConnectMgr.Instance.isTeamA)
				{
					ServerConnectMgr.Instance.List_AllinceUserGsn.Add(ServerConnectMgr.Instance.List_RoomUserGsn[j]);
				}
			}
		}
		RemoveSIO_Listener();
		StartInGame();
	}

	private void SIO_MatchTimeoutCallback(SocketIOEvent _ev)
	{
		StartSingleGame();
	}

	private void SIO_MatchCancelCallback(SocketIOEvent _ev)
	{
		ServerConnectMgr.Instance.List_RoomUserGsn.Clear();
		ServerConnectMgr.Instance.List_AllinceUserGsn.Clear();
		ServerConnectMgr.Instance.Dic_RoomUserInfo.Clear();
		ServerConnectMgr.Instance.UserGsn = string.Empty;
		ServerConnectMgr.Instance.SIO_Close();
		SelectHeroID = 0;
		Pan_WaitUser.SetActive(false);
		btn_MatchCancel.interactable = true;
		CancelInvoke("RefreshWaitTime_Invoke");
		base.gameObject.SetActive(false);
	}

	private void StartSingleGame()
	{
		BeginBotBattle(ServerConnectMgr.Instance.UseLocalServer ? Guid.NewGuid().ToString() : string.Empty,
			UnityEngine.Random.Range(0, 3));
	}

	private void BeginBotBattle(string roomId, int mapIndex)
	{
		Pan_WaitUser.SetActive(false);
		Pan_LoadGame.SetActive(true);
		RemoveSIO_Listener();
		CancelInvoke("RefreshWaitTime_Invoke");
		ServerConnectMgr.Instance.List_RoomUserGsn.Clear();
		ServerConnectMgr.Instance.List_AllinceUserGsn.Clear();
		ServerConnectMgr.Instance.UserGsn = string.Empty;
		ServerConnectMgr.Instance.NowRoomID = roomId;
		ServerConnectMgr.RoomUserInfo roomUserInfo = new ServerConnectMgr.RoomUserInfo();
		roomUserInfo.gsn = "Player";
		roomUserInfo.nick = NetDataMgr.Instance.MyUserInfo_.nick_name_;
		roomUserInfo.country = ServerConnectMgr.Instance.CountryCode;
		if (!TableDataMgr.Instance.TD_CharacterInfoSvID.ContainsKey(SelectHeroID))
		{
			Debug.LogError("TableDataMgr.Instance.TD_CharacterInfoSvID Not Contain : " + SelectHeroID);
			roomUserInfo.chr = "C_001";
		}
		else
		{
			roomUserInfo.chr = TableDataMgr.Instance.TD_CharacterInfoSvID[SelectHeroID].PrefabID_;
			roomUserInfo.lv_hp = NetDataMgr.Instance.Dic_HeroInfo_[SelectHeroID].health_lv_;
			roomUserInfo.lv_pr = NetDataMgr.Instance.Dic_HeroInfo_[SelectHeroID].primary_lv_;
			roomUserInfo.lv_sp = NetDataMgr.Instance.Dic_HeroInfo_[SelectHeroID].super_lv_;
		}
		ServerConnectMgr.Instance.Dic_RoomUserInfo.Add("Player", roomUserInfo);
		ServerConnectMgr.Instance.NowMapIdx = mapIndex;
		StartInGame();
	}

	private void StartInGame()
	{
		AppUtil.AppLog("Click_BotHUD_BattleMode_Mode_GameStart", "Mode", NowGameMode.ToString());
		if (ServerConnectMgr.Instance.DevRoomActive)
		{
			SceneManager.LoadScene(NowGameMode == GameMode.BattleRoyale ? "InGameScene_BR"
				: NowGameMode == GameMode.TeamDefense ? "InGameScene_TDB" : "InGameScene_TJB");
		}
		else if (ServerConnectMgr.Instance.UseLocalServer || NowGameMode == GameMode.BattleRoyale)
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>();
			dictionary.Add("pg", "game_entryfee");
			dictionary.Add("gsn", NetDataMgr.Instance.MyGsn_);
			dictionary.Add("mode", ((int)NowGameMode).ToString());
			if (ServerConnectMgr.Instance.UseLocalServer)
			{
				dictionary.Add("room_id", ServerConnectMgr.Instance.NowRoomID);
				dictionary.Add("play_char_id", SelectHeroID.ToString());
				dictionary.Add("map_idx", ServerConnectMgr.Instance.NowMapIdx.ToString());
			}
			SystemMsg.show_wait_msg(true);
			ServerConnectMgr.Instance.WebAPI(dictionary, OnResponseEntryFee);
		}
		else if (NowGameMode == GameMode.TeamDefense)
		{
			SceneManager.LoadScene("InGameScene_TDB");
		}
		else if (NowGameMode == GameMode.TeamJamBattle)
		{
			SceneManager.LoadScene("InGameScene_TJB");
		}
	}

	private void OnResponseEntryFee(bool _IsSuccess, JSONObject _Resp)
	{
		SystemMsg.show_wait_msg(false);
		if (!_IsSuccess)
		{
			SystemMsg.show_msg(2000004, () =>
			{
				AppUtil.RestartApplication();
			});
			return;
		}
		JSONObject jSONObject = _Resp["data"];
		if ("success" != _Resp["result"].str)
		{
			SystemMsg.net_error(jSONObject["code"].str);
			base.gameObject.SetActive(false);
		}
		else
		{
			if (ServerConnectMgr.Instance.UseLocalServer)
			{
				int moneyType = int.Parse(jSONObject["curMoneyType"].str);
				if (moneyType == 5)
				{
					NetDataMgr.Instance.MyUserInfo_.gold_ = long.Parse(jSONObject["curMoney"].str);
				}
				else if (moneyType == 6)
				{
					NetDataMgr.Instance.MyUserInfo_.jewel_ = long.Parse(jSONObject["curMoney"].str);
				}
				OutGameMgr_Temp.inst_.ui_top_hud.update_title_info();
			}
			if (NowGameMode == GameMode.TeamJamBattle)
			{
				SceneManager.LoadScene("InGameScene_TJB");
			}
			else if (NowGameMode == GameMode.TeamDefense)
			{
				SceneManager.LoadScene("InGameScene_TDB");
			}
			else
			{
				SceneManager.LoadScene("InGameScene_BR");
			}
		}
	}
}
