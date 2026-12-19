using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using SocketIO;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(SocketIOComponent))]
public class ServerConnectMgr : MonoBehaviour
{
	public class PacketSIO
	{
		public string ev;

		public JSONObject dataJson;

		public PacketSIO(string _ev, JSONObject _dataJson = null)
		{
			ev = _ev;
			dataJson = _dataJson;
		}
	}

	public class RoomUserInfo
	{
		public int spawnIndex = -1;

		public string gsn = string.Empty;

		public string nick = string.Empty;

		public string chr = string.Empty;

		public string country = string.Empty;

		public int lv_hp;

		public int lv_pr;

		public int lv_sp;
	}

	private class NetRequestUrlData
	{
		public string tag;

		public Dictionary<string, object> sendData;

		public Action<bool, JSONObject> callBack;

		public NetRequestUrlData(string _tag, Dictionary<string, object> _sendData, Action<bool, JSONObject> _callBack = null)
		{
			tag = _tag;
			sendData = _sendData;
			callBack = _callBack;
		}
	}

	public string WEB_API_URL = "http://onion-dev-game1.pmang.cloud:38500/mph";

	private static ServerConnectMgr _instance;

	private bool _isConnectedSIO;

	private SocketIOComponent socketIO;
	private bool socketInitialized;

	private List<PacketSIO> ReservePacketSIO = new List<PacketSIO>();

	private bool _isLoginSIO;

	private int Cnt_Connected;

	public string SocketServerIP = string.Empty;

	public string SocketServerPort = "38800";

	public string APIServerIP = string.Empty;

	public string UserGsn = string.Empty;

	public string SSID = string.Empty;
	public bool EmailRegistered { get; set; }

	public int Trophy_Single;

	public int Trophy_Multi;

	public int LastGameResult;

	public string CountryCode = "G9";

	[NonSerialized]
	public bool LoginDEV;

	[NonSerialized]
	public bool UseLocalServer;

	public bool MultiplayerEnabled { get; private set; }
	public bool DefensePreview { get; private set; }
	public bool BattleRoyalePreview { get; private set; }
	public int MatchTimeout { get; private set; }
	public int PrivateRoomLimit { get; private set; }
	public bool PlayerProfilesEnabled { get; private set; }
	public bool FriendRequestsEnabled { get; private set; }
	public bool FriendListEnabled { get; private set; }
	public bool FriendPresenceEnabled { get; private set; }
	public bool RoomInvitesEnabled { get; private set; }
	public bool AllowBotFill { get; private set; }

	private CancellationTokenSource presence;
	private string presenceStatus;
	public DevPresenceSocket DevSocket { get; private set; }
	public bool DevRoomActive => MultiplayerEnabled && !string.IsNullOrEmpty(UserGsn);

	public void StartMultiplayerPresence()
	{
		if (!MultiplayerEnabled || presence != null)
		{
			return;
		}
		string gsn = NetDataMgr.Instance.MyGsn_;
		if (string.IsNullOrEmpty(gsn) || string.IsNullOrEmpty(SSID))
		{
			Debug.LogWarning("Socket.IO: missing guest session. Sign in again.");
			return;
		}
		presence = new CancellationTokenSource();
		RunDevPresence(new Uri(SocketEndpoint), gsn, SSID, presence);
	}

	private string SocketEndpoint => !GameEnvironment.IsDevelopment ? GameEnvironment.ProductionSocket
		: GameEnvironment.IsStaging ? GameEnvironment.StagingSocket
		: string.Format("ws://{0}:{1}/socket.io/?EIO=4&transport=websocket", SocketServerIP, SocketServerPort);

	private async void RunDevPresence(Uri endpoint, string gsn, string sessionId, CancellationTokenSource lifetime)
	{
		try
		{
			int retries = 0;
			while (!lifetime.IsCancellationRequested)
			{
				presenceStatus = "Connecting...";
				var client = new DevPresenceSocket();
				DevSocket = client;
				client.MatchEvent += message => {
					if (!RoomInvitesEnabled || DevSocket != client || OutGameMgr_Temp.inst_ == null) return;
					if (message.name == "MATCH_PRIVATE_INVITE" || message.name == "MATCH_PRIVATE_INVITE_END")
						OutGameMgr_Temp.inst_.ReceiveRoomInvite(message);
				};
				client.FriendPresenceChanged += () => {
					if (DevSocket == client && NetDataMgr.Instance.MyGsn_ == gsn && OutGameMgr_Temp.inst_ != null)
						OutGameMgr_Temp.inst_.RefreshFriendPresence();
				};
				client.MailboxChanged += count => {
					if (DevSocket != client || NetDataMgr.Instance.MyGsn_ != gsn) return;
					NetDataMgr.Instance.MyUserInfo_.post_cnt_ = count;
					if (OutGameMgr_Temp.inst_ != null) OutGameMgr_Temp.inst_.MailboxChanged();
				};
				try
				{
					await client.RunAsync(endpoint, gsn, sessionId, count =>
					{
						retries = 0;
						presenceStatus = "Online: " + count;
						if (GameEnvironment.IsDevelopment) Debug.Log("Socket.IO " + presenceStatus);
					}, lifetime.Token);
				}
				catch (OperationCanceledException) when (!lifetime.IsCancellationRequested)
				{
					Debug.LogWarning("Socket.IO: login or heartbeat timed out.");
				}
				catch (WebSocketException error) when (!lifetime.IsCancellationRequested)
				{
					Debug.LogWarning("Socket.IO: " + error.WebSocketErrorCode);
				}
				catch (SocketIOException error)
				{
					Debug.LogWarning("Socket.IO: " + error.Message);
					if (error is DevPresenceSocket.LoginRejectedException) break;
				}
				finally
				{
					if (DevSocket == client)
					{
						DevSocket = null;
						if (OutGameMgr_Temp.inst_ != null) OutGameMgr_Temp.inst_.RefreshFriendPresence();
					}
				}
				if (retries == 3) break;
				presenceStatus = "Reconnecting...";
				await Task.Delay(2000 << retries, lifetime.Token);
				retries++;
			}
		}
		catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
		catch (WebSocketException) when (lifetime.IsCancellationRequested) { }
		finally
		{
			if (presence == lifetime)
			{
				presence = null;
				presenceStatus = "Offline";
			}
			lifetime.Dispose();
		}
	}

	private void StopDevPresence()
	{
		var active = presence;
		presence = null;
		DevSocket = null;
		presenceStatus = null;
		active?.Cancel();
	}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	private void OnGUI()
	{
		if (GameEnvironment.IsDevelopment && presenceStatus != null)
		{
			string label = (GameEnvironment.IsStaging ? "STAGING | " : "DEV | ") + presenceStatus;
#if UNITY_STANDALONE_OSX && DEVELOPMENT_BUILD && !UNITY_EDITOR
			label += " | " + GameEnvironment.MacProfile;
#endif
			float width = Mathf.Max(190f, GUI.skin.box.CalcSize(new GUIContent(label)).x + 16f);
			GUI.Box(new Rect(Screen.safeArea.x + 5, Screen.height - Screen.safeArea.yMax + 5, width, 26), label);
		}
	}
#endif

	public void ConfigureMultiplayer(JSONObject config)
	{
		StopDevPresence();
		MultiplayerEnabled = false;
		DefensePreview = false;
		BattleRoyalePreview = false;
		MatchTimeout = 0;
		PrivateRoomLimit = 0;
		PlayerProfilesEnabled = false;
		FriendRequestsEnabled = false;
		FriendListEnabled = false;
		FriendPresenceEnabled = false;
		RoomInvitesEnabled = false;
		AllowBotFill = false;
		JSONObject enabled = config.GetField("multiplayer_enabled");
		if (enabled == null || (enabled.IsBool && !enabled.b))
		{
			return;
		}
		JSONObject modes = config.GetField("multiplayer_modes");
		JSONObject timeout = config.GetField("match_timeout");
		JSONObject fill = config.GetField("allow_bot_fill");
		if (!enabled.IsBool || !GameEnvironment.AcceptsConfig(config)
			|| modes == null || !modes.IsArray || modes.Count < 1 || modes.Count > 3
			|| (modes.Count >= 2 && (!modes[1].IsNumber || (modes[1].f != 2 && modes[1].f != 3)))
			|| (modes.Count == 3 && (modes[1].f != 2 || !modes[2].IsNumber || modes[2].f != 3))
			|| !modes[0].IsNumber || modes[0].f != 1 || timeout == null || !timeout.IsNumber
			|| timeout.f < 1 || timeout.f > 120 || timeout.f != (int)timeout.f || fill == null || !fill.IsBool)
		{
			Debug.LogWarning("Unsupported multiplayer configuration. Keeping bot matchmaking.");
			return;
		}
		MatchTimeout = (int)timeout.f;
		PlayerProfilesEnabled = config.GetField("player_profiles")?.b == true;
		FriendRequestsEnabled = PlayerProfilesEnabled && config.GetField("friend_requests")?.b == true;
		FriendListEnabled = FriendRequestsEnabled && config.GetField("friend_list")?.b == true;
		FriendPresenceEnabled = FriendListEnabled && config.GetField("friend_presence")?.b == true;
		if (config.GetField("private_rooms")?.b == true && config.GetField("max_real_players")?.IsNumber == true)
			PrivateRoomLimit = (int)config["max_real_players"].f;
		RoomInvitesEnabled = PrivateRoomLimit >= 2 && FriendPresenceEnabled && config.GetField("room_invites")?.b == true;
		AllowBotFill = fill.b;
		DefensePreview = modes.Count >= 2 && modes[1].f == 2;
		BattleRoyalePreview = modes[modes.Count - 1].f == 3;
		MultiplayerEnabled = true;
	}

	[NonSerialized]
	public bool SINgoon;

	public bool isTeamA = true;

	public List<string> List_RoomUserGsn = new List<string>();

	public List<string> List_AllinceUserGsn = new List<string>();

	public Dictionary<string, RoomUserInfo> Dic_RoomUserInfo = new Dictionary<string, RoomUserInfo>();

	public string NowRoomID = string.Empty;
	public bool JamServerBots;

	public DateTime NowRoomTime = DateTime.MinValue;

	public int NowMapIdx;

	private DateTime PauseDateTime = DateTime.MinValue;

	private Action Callback_SIO_Disconnect;

	private List<NetRequestUrlData> NetRequestUrlList = new List<NetRequestUrlData>();

	private WWW netUrlHttp;

	private float netUrlTimeOut = 15f;

	public static ServerConnectMgr Instance
	{
		get
		{
			if (_instance == null)
			{
				GameObject gameObject = UnityEngine.Object.Instantiate(Resources.Load("ServerConnectMgr")) as GameObject;
				gameObject.name = "ServerConnectMgr";
				_instance = gameObject.GetComponent<ServerConnectMgr>();
			}
			return _instance;
		}
	}

	public bool isConnectSIO
	{
		get
		{
			return _isConnectedSIO;
		}
	}

	public bool isLoginSIO
	{
		get
		{
			if (!isConnectSIO)
			{
				_isLoginSIO = false;
			}
			return isConnectSIO && _isLoginSIO;
		}
	}

	private void Awake()
	{
		_instance = this;
		UnityEngine.Object.DontDestroyOnLoad(base.gameObject);
	}

	private void Start()
	{
		socketIO = GetComponent<SocketIOComponent>();
		socketIO.autoConnect = false;
		_isLoginSIO = false;
		socketIO.On("connect", SIO_ConnectCallback);
		socketIO.On("disconnect", SIO_DisConnectCallback);
		socketIO.On("LOGIN", SIO_LoginCallback);
		socketInitialized = true;
	}

	private void OnDestroy()
	{
		StopDevPresence();
		if (socketIO != null)
		{
			socketIO.Off("connect", SIO_ConnectCallback);
			socketIO.Off("disconnect", SIO_DisConnectCallback);
			socketIO.Off("LOGIN", SIO_LoginCallback);
		}
		if (isConnectSIO)
		{
			SIO_Close();
		}
	}

	public void InitMgr()
	{
		Debug.Log("ServerConnectMgr Init");
	}

	public void SIO_AddListener(string _ev, Action<SocketIOEvent> _callBack)
	{
		if (socketInitialized)
		{
			socketIO.On(_ev, _callBack);
		}
	}

	public void SIO_RemoveListener(string _ev, Action<SocketIOEvent> _callBack)
	{
		if (socketInitialized)
		{
			socketIO.Off(_ev, _callBack);
		}
	}

	public void SIO_Connect()
	{
		if (!_isConnectedSIO)
		{
			Debug.Log(string.Format("{0}:{1} SIO Server Connecting...", SocketServerIP, SocketServerPort));
			socketIO.url = SocketEndpoint;
			socketIO.Connect();
		}
	}

	public void SIO_Close()
	{
		if (isConnectSIO)
		{
			socketIO.Close();
			_isConnectedSIO = false;
			_isLoginSIO = false;
		}
	}

	private void SIO_ConnectCallback(SocketIOEvent _sev)
	{
		Debug.Log(string.Format("SIO Connected!! {0}", _sev.ToString()));
		Cnt_Connected++;
		_isConnectedSIO = true;
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("gsn", NetDataMgr.Instance.MyGsn_);
		socketIO.Emit("LOGIN", jSONObject);
		Debug.Log("SIO_SendEvent LogIn~~");
	}

	public void SIO_SetDisconnectCallBack(Action _callBack)
	{
		Callback_SIO_Disconnect = _callBack;
	}

	private void SIO_DisConnectCallback(SocketIOEvent _sev)
	{
		Debug.Log(string.Format("SIO DisConnected!! {0}", _sev.ToString()));
		_isConnectedSIO = false;
		_isLoginSIO = false;
		if (Callback_SIO_Disconnect != null)
		{
			Callback_SIO_Disconnect();
		}
	}

	private void SIO_LoginCallback(SocketIOEvent _sev)
	{
		_isLoginSIO = true;
		Debug.Log(string.Format("LogIn CallBack data : {0}", _sev.data.ToString()));
		if (ReservePacketSIO.Count <= 0)
		{
			return;
		}
		int i = 0;
		for (int count = ReservePacketSIO.Count; i < count; i++)
		{
			Debug.Log(string.Format("SIO_LoginCallback SendEvent : {0}", ReservePacketSIO[i].ev));
			if (ReservePacketSIO[i].dataJson != null)
			{
				ReservePacketSIO[i].dataJson = new JSONObject();
			}
			ReservePacketSIO[i].dataJson.AddField("gsn", UserGsn);
			socketIO.Emit(ReservePacketSIO[i].ev, ReservePacketSIO[i].dataJson);
		}
		ReservePacketSIO.Clear();
	}

	public void SIO_SendInGameEvent(string _ev, JSONObject _dataJson = null)
	{
		_dataJson.AddField("sender", UserGsn);
		SIO_SendEvent(_ev, _dataJson);
	}

	public void SIO_SendEvent(string _ev, JSONObject _dataJson = null)
	{
		// Online rooms use the authenticated v4 socket, never the legacy gameplay connection.
		if (DevRoomActive) return;
		if (_isLoginSIO)
		{
			if (_dataJson == null)
			{
				_dataJson = new JSONObject();
			}
			socketIO.Emit(_ev, _dataJson);
		}
		else
		{
			ReservePacketSIO.Add(new PacketSIO(_ev, _dataJson));
			SIO_Connect();
		}
	}

	private bool paused_for_monetization_;

	private void OnApplicationPause(bool pause)
	{
		if (pause)
		{
			paused_for_monetization_ = MaxGameAds.Busy || (UwpMonetization.IsPlatform && (UwpStore.IsBusy || UwpRewardedAds.IsBusy));
			PauseDateTime = DateTime.Now;
			PushMgr.setup_all_local_push();
			return;
		}
		if (GamePrefs.GetInt("QuitAppState", 0) > 0)
		{
			Debug.Log("App Quit Resume Restart");
			return;
		}
		PushMgr.clear_all_push();
		if (paused_for_monetization_)
		{
			paused_for_monetization_ = false;
			PauseDateTime = DateTime.MinValue;
			return;
		}
		TimeSpan timeSpan = DateTime.Now - PauseDateTime;
		if (PauseDateTime.Equals(DateTime.MinValue))
		{
			return;
		}
		if (InGameMgr.Instance != null)
		{
			if (InGameMgr.Instance.LeftgameTime > 0f && !SceneManager.GetActiveScene().name.Equals("InGameScene_TUTO"))
			{
				if (timeSpan.TotalSeconds > 10.0 || InGameMgr.Instance.LeftgameTime - (float)timeSpan.TotalSeconds <= 0f)
				{
					Debug.Log("App Pause Resume Restart");
					AppUtil.RestartApplication();
				}
				else
				{
					InGameMgr.Instance.LeftgameTime -= (float)timeSpan.TotalSeconds;
				}
			}
		}
		else if (timeSpan.TotalSeconds > 600.0)
		{
			Debug.Log("App Pause Resume Restart");
			AppUtil.RestartApplication();
		}
	}

	public void WebAPI(Dictionary<string, object> _sendData, Action<bool, JSONObject> _callBack = null)
	{
		if (UseLocalServer && _sendData.TryGetValue("pg", out object operation))
		{
			string pg = operation.ToString();
			if (pg == "chest_open" || pg == "chest_unlock" || pg == "character_upgradeskill"
				|| pg == "shop_buyitem" || pg == "shop_freechest" || pg == "shop_nickupdate"
				|| pg == "quest_complete" || pg == "achievement_complete"
				|| pg == "league_rewardclaim" || pg == "league_ack"
				|| pg == "post_read" || pg == "post_receive" || pg == "post_postdelete")
			{
				if (!_sendData.ContainsKey("request_id"))
				{
					_sendData.Add("request_id", Guid.NewGuid().ToString());
				}
				if (pg == "shop_buyitem")
				{
					_sendData["shop_instance"] = OutGameMgr_Temp.inst_.ui_shop.shop_instance_;
				}
				else if (pg == "shop_freechest")
				{
					_sendData["shop_day"] = OutGameMgr_Temp.inst_.ui_shop.shop_day_;
				}
				else if ((pg == "chest_open" || pg == "chest_unlock") && !_sendData.ContainsKey("chest_instance"))
				{
					int slotId = int.Parse(_sendData["slot_id"].ToString());
					_sendData.Add("chest_instance", NetDataMgr.Instance.Dic_ChestInfo_[slotId].chest_instance_);
				}
			}
		}
		NetRequestUrl(WEB_API_URL, _sendData, _callBack);
	}

	public void NetRequestUrl(string _url, Dictionary<string, object> _sendData, Action<bool, JSONObject> _callBack = null)
	{
		int count = NetRequestUrlList.Count;
		NetRequestUrlList.Add(new NetRequestUrlData(_url, _sendData, _callBack));
		if (count == 0)
		{
			StartCoroutine(NetRequestUrlAccess());
		}
	}

	public void NetRequestRetry(bool _allow)
	{
		if (_allow)
		{
			StartCoroutine(NetRequestUrlAccess());
		}
		else
		{
			NetRequestUrlList.Clear();
		}
	}

	private IEnumerator NetRequestUrlAccess()
	{
		while (NetRequestUrlList.Count > 0)
		{
			string tagUrl = NetRequestUrlList[0].tag;
			if (string.IsNullOrEmpty(NetRequestUrlList[0].tag))
			{
				NetRequestUrlList.RemoveAt(0);
				continue;
			}
			if (!NetRequestUrlList[0].tag.StartsWith("http://") && !NetRequestUrlList[0].tag.StartsWith("https://"))
			{
				tagUrl = string.Format("http://{0}", NetRequestUrlList[0].tag);
			}
			if (NetRequestUrlList[0].sendData != null)
			{
				if (!string.IsNullOrEmpty(SSID))
				{
					NetRequestUrlList[0].sendData["sessionid"] = SSID;
				}
				WWWForm wWWForm = new WWWForm();
				foreach (KeyValuePair<string, object> sendDatum in NetRequestUrlList[0].sendData)
				{
					wWWForm.AddField(sendDatum.Key, sendDatum.Value.ToString());
				}
				netUrlHttp = new WWW(tagUrl, wWWForm);
			}
			else
			{
				netUrlHttp = new WWW(NetRequestUrlList[0].tag);
			}
			float timeoutCheck = 0f;
			while (!netUrlHttp.isDone && string.IsNullOrEmpty(netUrlHttp.error) && timeoutCheck < netUrlTimeOut)
			{
				yield return null;
				timeoutCheck += Time.deltaTime;
			}
			string operation = NetRequestUrlList[0].sendData != null
				&& NetRequestUrlList[0].sendData.TryGetValue("pg", out object pg) ? pg.ToString() : "";
			if (timeoutCheck >= netUrlTimeOut || netUrlHttp.error != null)
			{
				Debug.LogError(string.Format("NetRequestUrl Err {0} : {1}", NetRequestUrlList[0].tag, netUrlHttp.error));
				if (NetRequestUrlList[0].callBack != null)
				{
					if (netUrlHttp.error != null)
					{
						NetRequestUrlList[0].callBack(false, JSONObject.Create(netUrlHttp.error));
					}
					else
					{
						NetRequestUrlList[0].callBack(false, JSONObject.Create("NETWORK_TIMEOUT"));
					}
				}
				netUrlHttp.Dispose();
				netUrlHttp = null;
				// Optional social and Store requests must not stall the lobby request queue.
				if (operation == "player_profile" || operation == "friend_request" || operation == "friend_requests"
					|| operation == "friend_list" || operation == "friend_mail" || operation.StartsWith("store_", System.StringComparison.Ordinal))
				{
					NetRequestUrlList.RemoveAt(0);
					continue;
				}
				break;
			}
			string text = netUrlHttp.text;
			if (operation == "check_login" || operation == "store_identity" || operation == "store_redeem")
			{
				Debug.Log("API response received (credentials redacted).");
			}
			else
			{
				Debug.Log(string.Format("NetUrl Get Json Data \n{0}", text));
			}
			JSONObject response = JSONObject.Create(text);
			if (operation != "" && operation != "check_login" && response?.GetField("result")?.str == "error"
				&& response.GetField("data")?.GetField("code")?.str == "4260")
			{
				// A client already open at cutover must reload bootstrap and sign in again.
				NetRequestUrlList.Clear();
				netUrlHttp.Dispose();
				netUrlHttp = null;
				StopDevPresence();
				SystemMsg.show_msg(2000004, AppUtil.RestartApplication);
				yield break;
			}
			NetRequestUrlList[0].callBack?.Invoke(true, response);
			NetRequestUrlList.RemoveAt(0);
			netUrlHttp.Dispose();
			netUrlHttp = null;
		}
	}
}
