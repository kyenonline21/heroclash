using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
// using Firebase.Messaging;
using GOSHelper.MiniJSON;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class LogoMgr : MonoBehaviour
{
	private enum eIntroSequence
	{
		kError = -1,
		kStart = 0,
		kConfigDownload = 1,
		kJsonPatchCheck = 2,
		kAgreePolicy = 3,
		kGameCenterLogon = 4,
		kAPILogon = 5,
		kComplete = 6
	}

	private const float GAME_CENTER_LOGON_TIME_OUT = 5f;
	private const string InternetRequiredMessage = "Please connect to the internet, then tap OK to try again.";
	private const string ServerUnavailableMessage = "Unable to connect to the game server. Tap OK to try again.";

	[SerializeField]
	private Transform loading_img_;

	[SerializeField]
	private RectTransform text_info_bg_;

	[SerializeField]
	private Text text_info_;

	[SerializeField]
	private Text temp_replace_logon_gsn_;

	private float game_center_logon_time_out_;

	private eIntroSequence intro_state_ = eIntroSequence.kError;

	[SerializeField]
	private GameObject Pan_AgreeGlobal;

	// [SerializeField]
	// private GameObject Pan_Logo;

	[SerializeField]
	private GameObject Pan_Intro;

	[SerializeField]
	private GameObject Obj_ClearGsn;

	// [SerializeField]
	// private Image img_logo;

	private bool isNRU;

	private bool devServer;

	[SerializeField]
	private bool EditorServerLive;

	[SerializeField]
	private bool SINgoon;

	[SerializeField]
	private string localBootstrapUrl = GameEnvironment.ProductionUrl;

	[Header("AppLovin MAX - Android Release")]
	[SerializeField] private string googlePlayRewardedId;
	[SerializeField] private string googlePlayInterstitialId;
	[SerializeField] private string amazonRewardedId;
	[SerializeField] private string amazonInterstitialId;

	private const float NETURL_TIME_OUT = 20f;

	private List<eTables> update_need_tables_ = new List<eTables>();

	private List<string> downloaded_jsons_ = new List<string>();

	private JSONObject inspect_state_data_;

	private bool is_download_complete_;

	private bool is_gsn_clear_event_;

	private static readonly bool UseLocalBootstrap = true;
	private string BootstrapUrl => GameEnvironment.IsDevelopment ? GameEnvironment.DevUrl : localBootstrapUrl.TrimEnd('/');

	private string CONFIG_PATH
	{
		get
		{
			if (UseLocalBootstrap)
			{
				return BootstrapUrl + "/mph_config.json";
			}
			return "https://onion-mdl.pmang.cloud/PocketHeroesArena/LIVE/mph_config.json";
		}
	}

	private string JSON_FILE_FORMAT
	{
		get
		{
			if (UseLocalBootstrap)
			{
				return BootstrapUrl + "/JSON{0}.json";
			}
			return "https://onion-mdl.pmang.cloud/PocketHeroesArena/LIVE/JSON{0}.json";
		}
	}

	private void Awake()
	{
		ServerConnectMgr.Instance.InitMgr();
		if (Screen.safeArea.y > 0f)
		{
			text_info_bg_.sizeDelta = new Vector2(text_info_bg_.sizeDelta.x, text_info_bg_.sizeDelta.y + 40f);
		}
		loading_img_.gameObject.SetActive(false);
	}

	private void Start()
	{

		GamePrefs.SetInt("QuitAppState", 0);
		if (!Application.isMobilePlatform)
		{
			if (EditorServerLive)
			{
				devServer = false;
			}
			else
			{
				devServer = true;
				GamePrefs.SetInt("LASTDEVLOGIN", 1);
				if (SINgoon)
				{
					ServerConnectMgr.Instance.SINgoon = true;
				}
			}
			Obj_ClearGsn.SetActive(true);
			GamePrefs.SetString("GPGSAGC_ID", "none");
		}
		else if (GameEnvironment.IsDevelopment)
		{
			GamePrefs.SetString("GPGSAGC_ID", "none");
		}
		else if (Application.platform == RuntimePlatform.Android)
		{
			Check_CustomLauncher();
		}
		GOS_AppHelper.Instance.InitHelper("688", () =>
		{
			StartCoroutine(IntroGame());
		});
	}

	private void Check_CustomLauncher()
	{
		if (Application.platform != RuntimePlatform.Android)
		{
			return;
		}
		AndroidJavaObject AOSUnityActivity = new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");
		AOSUnityActivity.Call("runOnUiThread", (AndroidJavaRunnable)(() =>
		{
			AndroidJavaObject androidJavaObject = AOSUnityActivity.Call<AndroidJavaObject>("getIntent", new object[0]);
			if (androidJavaObject.Call<bool>("hasExtra", new object[1] { "Server" }))
			{
				string text = androidJavaObject.Call<string>("getStringExtra", new object[1] { "Server" });
				if (text.ToLower().Equals("dev"))
				{
					devServer = true;
					GamePrefs.SetInt("LASTDEVLOGIN", 1);
					if (androidJavaObject.Call<bool>("hasExtra", new object[1] { "IP" }))
					{
						ServerConnectMgr.Instance.SocketServerIP = androidJavaObject.Call<string>("getStringExtra", new object[1] { "IP" });
					}
					if (androidJavaObject.Call<bool>("hasExtra", new object[1] { "Port" }))
					{
						ServerConnectMgr.Instance.SocketServerPort = androidJavaObject.Call<string>("getStringExtra", new object[1] { "Port" });
					}
				}
			}
		}));
	}

	private void Check_CustomSocketServer()
	{
		if (Application.platform != RuntimePlatform.Android)
		{
			return;
		}
		AndroidJavaObject AOSUnityActivity = new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");
		AOSUnityActivity.Call("runOnUiThread", (AndroidJavaRunnable)(() =>
		{
			AndroidJavaObject androidJavaObject = AOSUnityActivity.Call<AndroidJavaObject>("getIntent", new object[0]);
			if (androidJavaObject.Call<bool>("hasExtra", new object[1] { "Server" }))
			{
				string text = androidJavaObject.Call<string>("getStringExtra", new object[1] { "Server" });
				if (text.ToLower().Equals("dev"))
				{
					if (androidJavaObject.Call<bool>("hasExtra", new object[1] { "IP" }))
					{
						ServerConnectMgr.Instance.SocketServerIP = androidJavaObject.Call<string>("getStringExtra", new object[1] { "IP" });
					}
					if (androidJavaObject.Call<bool>("hasExtra", new object[1] { "Port" }))
					{
						ServerConnectMgr.Instance.SocketServerPort = androidJavaObject.Call<string>("getStringExtra", new object[1] { "Port" });
					}
					if (androidJavaObject.Call<bool>("hasExtra", new object[1] { "SuperDev" }))
					{
						string text2 = androidJavaObject.Call<string>("getStringExtra", new object[1] { "SuperDev" });
						if (text2.Equals("SINgoon"))
						{
							ServerConnectMgr.Instance.SINgoon = true;
						}
					}
				}
			}
		}));
	}

	private void Update()
	{
		eIntroSequence eIntroSequence2 = intro_state_;
		if (eIntroSequence2 == eIntroSequence.kComplete)
		{
			intro_state_ = eIntroSequence.kError;
			LoadOutGame();
		}
	}

	public void on_btn_gsn_clear()
	{
		Debug.LogWarningFormat("Clearing GSN : {0}", GamePrefs.GetString("USER_GSN", string.Empty));
		is_gsn_clear_event_ = true;
		GamePrefs.DeleteKey("USER_GSN");
		GamePrefs.DeleteKey("RNDGUID");
		GamePrefs.DeleteKey("Chest1Tutorial");
		GamePrefs.DeleteKey("PlayTotorial");
		GamePrefs.SetInt("TUTO", 0);
		GamePrefs.Save();
	}

	private void LoadOutGame()
	{
		if (UseLocalBootstrap && isNRU)
		{
			GamePrefs.SetInt("TUTO", 0);
			GamePrefs.DeleteKey("Chest1Tutorial");
			GamePrefs.DeleteKey("PlayTotorial");
			SceneManager.LoadScene("InGameScene_TUTO");
			return;
		}
		if (GamePrefs.GetInt("TUTO", 0) == 0)
		{
			if (isNRU)
			{
				SceneManager.LoadScene("InGameScene_TUTO");
				return;
			}
			GamePrefs.SetInt("TUTO", 1);
			SceneManager.LoadScene("OutGameTemp");
		}
		else
		{
			SceneManager.LoadScene("OutGameTemp");
		}
	}

	private IEnumerator IntroGame()
	{
		if (!devServer)
		{
			GOS_AppHelper.Instance.FB_Init();
			GOS_AppHelper.Instance.FA_Init();
		}
		yield return new WaitForSeconds(0.1f);
		if (!devServer)
		{
			GOS_AppHelper.Instance.FA_LogEvent("App_Open");
			GOS_AppHelper.Instance.FB_LogEvent("01_App_Open");
		}
		// yield return new WaitForSeconds(0.1f);
		// img_logo.DOFade(1f, 0.2f);
		// yield return new WaitForSeconds(0.5f);
		// img_logo.DOFade(0f, 0.4f);
		// yield return new WaitForSeconds(0.5f);
		if (!devServer)
		{
			GOS_AppHelper.Instance.FA_LogEvent("Logo");
			GOS_AppHelper.Instance.FB_LogEvent("02_Logo");
		}
		// Pan_Logo.SetActive(false);
		Pan_Intro.SetActive(true);
		intro_state_ = eIntroSequence.kStart;
		if (!devServer)
		{
			GOS_AppHelper.Instance.FA_LogEvent("Loading");
			GOS_AppHelper.Instance.FB_LogEvent("04_Loading");
		}
		loading_img_.gameObject.SetActive(true);
		if (!GamePrefs.HasKey("GPGSAGC_ID"))
		{
			GOS_AppHelper.Instance.Init_GPGS_AGC();
		}
		StartCoroutine(try_json_update_and_load());
		yield return null;
	}

	private IEnumerator agree_policy()
	{
		intro_state_ = eIntroSequence.kAgreePolicy;
		// InitFirbaseMSG();
		bool initTableData = TableDataMgr.Instance.isLoadComplete;
		if (!GameEnvironment.IsDevelopment)
		{
			GOS_AppHelper.Instance.Init_AdMobRewardAds("ca-app-pub-1499707913823264/5969017605", "ca-app-pub-1499707913823264/1543930700");
			GOS_AppHelper.Instance.Init_AdMobInterstitialAds("ca-app-pub-1499707913823264/9248837319", "ca-app-pub-1499707913823264/7744183950");
		}
		ServerConnectMgr.Instance.LoginDEV = devServer;
		ServerConnectMgr.Instance.UseLocalServer = UseLocalBootstrap;
		if (devServer && Application.platform == RuntimePlatform.Android)
		{
			Check_CustomSocketServer();
		}
		string dayLoginDate = GamePrefs.GetString("DAILYLOGIN", string.Empty);
		if (string.IsNullOrEmpty(dayLoginDate))
		{
			AppUtil.AppLog("DailyLogin", "Login", "Day1");
			GamePrefs.SetString("DAILYLOGIN", DateTime.UtcNow.Date.ToShortDateString());
			GamePrefs.SetInt("DAILYLOGINCOUNT", 1);
		}
		else
		{
			int num = (int)(DateTime.UtcNow.Date - DateTime.Parse(dayLoginDate).Date).TotalDays;
			if (num > 0)
			{
				int num2 = GamePrefs.GetInt("DAILYLOGINCOUNT", 0) + num;
				AppUtil.AppLog("DailyLogin", "Login", string.Format("Day{0}", num2));
				GamePrefs.SetString("DAILYLOGIN", DateTime.UtcNow.Date.ToShortDateString());
				GamePrefs.SetInt("DAILYLOGINCOUNT", num2);
			}
		}
		if (!Application.isMobilePlatform)
		{
			yield return new WaitForSeconds(0.3f);
			Obj_ClearGsn.SetActive(false);
			if (is_gsn_clear_event_)
			{
				text_info_.text = "Complete Account Clear! Please Restart!";
				yield break;
			}
		}
		StartCoroutine(GameCenterLogon());
	}

	// public void InitFirbaseMSG()
	// {
	// 	FirebaseMessaging.TokenReceived += OnTokenReceived;
	// 	FirebaseMessaging.MessageReceived += OnMessageReceived;
	// }

	// public void OnTokenReceived(object sender, TokenReceivedEventArgs token)
	// {
	// 	Debug.Log("Received Registration Token: " + token.Token);
	// }

	// public void OnMessageReceived(object sender, MessageReceivedEventArgs e)
	// {
	// 	Debug.Log("Received a new message from: " + e.Message.From);
	// }

	private IEnumerator GameCenterLogon()
	{
		intro_state_ = eIntroSequence.kGameCenterLogon;
		text_info_.text = "Check Account";
		yield return null;
		if (GamePrefs.HasKey("GPGSAGC_ID"))
		{
			if (!GamePrefs.GetString("GPGSAGC_ID", "none").Equals("none"))
			{
				GOS_AppHelper.Instance.Init_GPGS_AGC();
			}
			StartCoroutine(Login());
			yield break;
		}
		game_center_logon_time_out_ = 5f;
		while (!GOS_AppHelper.Instance.isLoginGPGS_AGC && game_center_logon_time_out_ > 0f)
		{
			yield return null;
			game_center_logon_time_out_ -= Time.deltaTime;
		}
		yield return null;
		if (!GOS_AppHelper.Instance.isLoginGPGS_AGC)
		{
			GamePrefs.SetString("GPGSAGC_ID", "none");
			StartCoroutine(Login());
		}
		else if (GamePrefs.HasKey("USER_GSN"))
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>();
			dictionary.Add("pg", "membership_switching");
			dictionary.Add("gsn", GamePrefs.GetString("USER_GSN", string.Empty));
			dictionary.Add("procType", "1");
			if (Application.platform == RuntimePlatform.Android)
			{
				dictionary.Add("memberType", "3");
			}
			else
			{
				dictionary.Add("memberType", "4");
			}
			dictionary.Add("memberId", GOS_AppHelper.Instance.GOS_UserID);
			Debug.Log(string.Format("membership_switching Send Data : {0}", Json.Serialize(dictionary)));
			ServerConnectMgr.Instance.WebAPI(dictionary, (bool _apiResult, JSONObject _getData) =>
			{
				Debug.Log(string.Format("membership_switching Get Data : {0}", _getData.ToString()));
				if (!_apiResult)
				{
					Debug.LogError("LOGO membership_switching - api failed!");
					GamePrefs.SetString("GPGSAGC_ID", "none");
					StartCoroutine(Login());
				}
				else
				{
					JSONObject jSONObject = _getData["data"];
					if ("success" != _getData["result"].str)
					{
						Debug.LogError(string.Format("LOGO membership_switching - result failed! {0}", jSONObject["code"].str));
						GamePrefs.SetString("GPGSAGC_ID", "none");
					}
					else if (!jSONObject["result"].str.Equals("1"))
					{
						Debug.LogWarning(string.Format("LOGO membership_switching - merge failed! {0}", jSONObject["result"].str));
						GamePrefs.SetString("GPGSAGC_ID", "none");
					}
					else
					{
						GamePrefs.SetString("GPGSAGC_ID", GOS_AppHelper.Instance.GOS_UserID);
					}
					StartCoroutine(Login());
				}
			});
		}
		else
		{
			GamePrefs.SetString("GPGSAGC_ID", GOS_AppHelper.Instance.GOS_UserID);
			StartCoroutine(Login());
		}
	}


	public void ClickedAgreeBtns(int _num)
	{
		if (_num == 1)
		{
			if (Application.systemLanguage == SystemLanguage.Korean)
			{
				Application.OpenURL("https://docs.google.com/document/d/e/2PACX-1vTeDjzHRmohLIJWqZOnicHNFaAWMcELngYK3SKAHaaUhmYmsNKlvKaX9JugQJmmYTNEwebHD-PhWTg8/pub");
			}
			else
			{
				Application.OpenURL("https://docs.google.com/document/d/e/2PACX-1vRZS2UeJTDQxVCtWg3veaOVEFuI8d5vqvjsyjclVl81qqovwkSO0WYJqkKebJ1HNoAl-jt5HoWHYvcp/pub");
			}
		}
		else if (Application.systemLanguage == SystemLanguage.Korean)
		{
			Application.OpenURL("https://docs.google.com/document/d/e/2PACX-1vTb8xC_Yc4QD2F8GVhSC_53VPVdtO9KFov8_bx0TokbcrWUl1fxFYzD5-r4JNzvjomKogko8kDEx36W/pub");
		}
		else
		{
			Application.OpenURL("https://docs.google.com/document/d/e/2PACX-1vQxcgS9HFVFgafklg8y0G9qM_sNA4rpzqlY_0FT2JOE6yQhKT7kfzUVkV6nhhb_dPvK7b27bM2xzdpe/pub");
		}
	}

	public void BtnClick_AgreeGlobal()
	{
		GamePrefs.SetInt("AGREEPOLICY", 1);
		if (!devServer)
		{
			GOS_AppHelper.Instance.FA_LogEvent("PrivacyPolicy_Agree");
			GOS_AppHelper.Instance.FB_LogEvent("03b_PrivacyPolicy_Agree");
		}
		Invoke("DisableAgreePan", 0.2f);
	}

	private void DisableAgreePan()
	{
		Pan_AgreeGlobal.SetActive(false);
	}

	private IEnumerator try_json_update_and_load()
	{
		if (Application.internetReachability == NetworkReachability.NotReachable)
		{
			intro_state_ = eIntroSequence.kError;
			show_connection_message(InternetRequiredMessage);
			yield break;
		}
		intro_state_ = eIntroSequence.kConfigDownload;
		JsonTableMgr.create_instnace();
		JsonTableMgr.inst_.load_config();
		text_info_.text = "5_Loading Config Data";
		ServerConnectMgr.Instance.NetRequestUrl(CONFIG_PATH, null, (bool _result, JSONObject _data) =>
		{
			if (_result && _data != null && GameEnvironment.AcceptsConfig(_data))
			{
				on_receive_config(_data);
				string empty = string.Empty;
				empty = AppUtil.RemoveCharacterFromString(_data.GetField("maintenance").str, '\\');
				inspect_state_data_ = JSONObject.Create(empty);
				intro_state_ = eIntroSequence.kJsonPatchCheck;
			}
			else
			{
				if (_result)
				{
					Debug.LogError("Bootstrap configuration does not match the selected environment. Login stopped.");
				}
				intro_state_ = eIntroSequence.kError;
			}
		});
		while (intro_state_ == eIntroSequence.kConfigDownload)
		{
			yield return new WaitForSeconds(0.2f);
		}
		if (intro_state_ != eIntroSequence.kJsonPatchCheck)
		{
			show_connection_message(Application.internetReachability != NetworkReachability.NotReachable
				? ServerUnavailableMessage
				: InternetRequiredMessage);
			yield break;
		}
		text_info_.text = "7_Checking Updated Table Data";
		if (intro_state_ == eIntroSequence.kJsonPatchCheck && 0 < update_need_tables_.Count)
		{
			StartCoroutine(download_tables());
			while (!is_download_complete_)
			{
				yield return new WaitForSeconds(0.2f);
			}
			if (update_need_tables_.Count != downloaded_jsons_.Count)
			{
				ServerConnectMgr.Instance.NetRequestRetry(false);
				try_create_local_json();
			}
			else
			{
				save_to_downloaded_jsons();
				AppUtil.SaveBinaryFile(JsonTableMgr.inst_.config_.loaded_string_, "ConfigData");
			}
		}
		on_json_update_completed();
	}

	private void on_json_update_completed()
	{
		JsonTableMgr.inst_.load_json_data();
		if (inspect_state_data_.GetField("onoff").str.Equals("1"))
		{
			string format = JsonTableMgr.inst_.get_localize_str(2000003);
			SystemMsg.show_msg(string.Format(format, inspect_state_data_.GetField("start_day").str, inspect_state_data_.GetField("end_day").str), MsgTy.kOK, () =>
			{
				AppUtil.RestartApplication();
			});
		}
		else if (!Version.TryParse(Application.version, out var current) || current.Build < 0
			|| !Version.TryParse(JsonTableMgr.inst_.config_.version_, out var minimum) || minimum.Build < 0)
		{
			Debug.LogError("Invalid application or minimum version in startup check.");
			intro_state_ = eIntroSequence.kError;
			show_connection_message(ServerUnavailableMessage);
		}
		else if (current < minimum)
		{
			StartCoroutine(RequireUpdate());
		}
		else
		{
			if (UseLocalBootstrap)
			{
				Debug.Log("Local bootstrap complete: config and JSON tables loaded. Continuing to account login (step 2).");
			}
			StartCoroutine(agree_policy());
		}
	}

	private static void show_connection_message(string message)
	{
		SystemMsg.show_msg(message, MsgTy.kOK, () => AppUtil.RestartApplication());
	}

	private void on_receive_config(JSONObject _data)
	{
		if (!devServer)
		{
			GOS_AppHelper.Instance.FA_LogEvent("Check_Config");
			GOS_AppHelper.Instance.FB_LogEvent("04b_Check_Config");
		}
		text_info_.text = "6_Parsing Config Data";
		ServerConnectMgr.Instance.WEB_API_URL = _data.GetField("api").str;
		ServerConnectMgr.Instance.SocketServerIP = _data.GetField("host").str;
		ServerConnectMgr.Instance.SocketServerPort = _data.GetField("port").str;
		ServerConnectMgr.Instance.ConfigureMultiplayer(_data);
		ConfigData configData = new ConfigData();
		configData.load_config(_data.ToString());
		JsonTableMgr.inst_.config_.get_update_require_tables(update_need_tables_, configData);
		if (!devServer && GamePrefs.GetInt("LASTDEVLOGIN", 0) > 0)
		{
			GamePrefs.DeleteKey("LASTDEVLOGIN");
			GamePrefs.Save();
		}
		JsonTableMgr.inst_.config_ = configData;
	}

	private void save_to_downloaded_jsons()
	{
		JsonTableMgr inst_ = JsonTableMgr.inst_;
		string empty = string.Empty;
		for (int i = 0; downloaded_jsons_.Count > i; i++)
		{
			empty = downloaded_jsons_[i];
			text_info_.text = string.Format("9_Saving Downloaded Table Data! ({0}/{1})", i + 1, downloaded_jsons_.Count);
			switch (update_need_tables_[i])
			{
				case eTables.kBattleMode:
					inst_.battle_mode_.save_to_binary(empty);
					break;
				case eTables.kBulletType:
					inst_.bullet_type_.save_to_binary(empty);
					break;
				case eTables.kChestCharacterRate:
					inst_.chest_char_rate_.save_to_binary(empty);
					break;
				case eTables.kCharacter:
					inst_.character_.save_to_binary(empty);
					break;
				case eTables.kCharacterUpgrade:
					inst_.char_upgrade_.save_to_binary(empty);
					break;
				case eTables.kCommon:
					inst_.common_.save_to_binary(empty);
					break;
				case eTables.kChest:
					inst_.chest_.save_to_binary(empty);
					break;
				case eTables.kClanAttendReward:
					inst_.clan_attend_reward_.save_to_binary(empty);
					break;
				case eTables.kClanLevel:
					inst_.clan_level_.save_to_binary(empty);
					break;
				case eTables.kEventReward:
					inst_.event_reward_.save_to_binary(empty);
					break;
				case eTables.kEvent:
					inst_.event_.save_to_binary(empty);
					break;
				case eTables.kIngameReward:
					inst_.ingame_reward_.save_to_binary(empty);
					break;
				case eTables.kLeagueReward:
					inst_.league_reward_.save_to_binary(empty);
					break;
				case eTables.kLeague:
					inst_.league_.save_to_binary(empty);
					break;
				case eTables.kPackageItem:
					inst_.package_item_.save_to_binary(empty);
					break;
				case eTables.kPackageList:
					inst_.package_list_.save_to_binary(empty);
					break;
				case eTables.kPostMessage:
					inst_.post_message_.save_to_binary(empty);
					break;
				case eTables.kQuest:
					inst_.quest_.save_to_binary(empty);
					break;
				case eTables.kQuestReward:
					inst_.quest_reward_.save_to_binary(empty);
					break;
				case eTables.kRandomNickname:
					inst_.random_nick_.save_to_binary(empty);
					break;
				case eTables.kShop:
					inst_.shop_.save_to_binary(empty);
					break;
				case eTables.kShotType:
					inst_.shot_type_.save_to_binary(empty);
					break;
				case eTables.kTipMessage:
					inst_.tip_message_.save_to_binary(empty);
					break;
				case eTables.kUserLevel:
					inst_.user_level_.save_to_binary(empty);
					break;
				case eTables.kResetTiming:
					inst_.reset_timing_.save_to_binary(empty);
					break;
				case eTables.kStringTable:
					inst_.string_local_.save_to_binary(empty);
					break;
			}
		}
	}

	private void try_create_local_json()
	{
		JsonTableMgr inst_ = JsonTableMgr.inst_;
		for (eTables eTables2 = eTables.kBattleMode; eTables.kMax > eTables2; eTables2++)
		{
			switch (eTables2)
			{
				case eTables.kBattleMode:
					inst_.battle_mode_.LoadAndCache();
					if (!inst_.battle_mode_.is_binary_load_)
					{
						inst_.battle_mode_.save_to_binary();
					}
					break;
				case eTables.kBulletType:
					inst_.bullet_type_.LoadAndCache();
					if (!inst_.bullet_type_.is_binary_load_)
					{
						inst_.bullet_type_.save_to_binary();
					}
					break;
				case eTables.kChestCharacterRate:
					inst_.chest_char_rate_.LoadAndCache();
					if (!inst_.chest_char_rate_.is_binary_load_)
					{
						inst_.chest_char_rate_.save_to_binary();
					}
					break;
				case eTables.kCharacter:
					inst_.character_.LoadAndCache();
					if (!inst_.character_.is_binary_load_)
					{
						inst_.character_.save_to_binary();
					}
					break;
				case eTables.kCharacterUpgrade:
					inst_.char_upgrade_.LoadAndCache();
					if (!inst_.char_upgrade_.is_binary_load_)
					{
						inst_.char_upgrade_.save_to_binary();
					}
					break;
				case eTables.kCommon:
					inst_.common_.LoadAndCache();
					if (!inst_.common_.is_binary_load_)
					{
						inst_.common_.save_to_binary();
					}
					break;
				case eTables.kChest:
					inst_.chest_.LoadAndCache();
					if (!inst_.chest_.is_binary_load_)
					{
						inst_.chest_.save_to_binary();
					}
					break;
				case eTables.kClanAttendReward:
					inst_.clan_attend_reward_.LoadAndCache();
					if (!inst_.clan_attend_reward_.is_binary_load_)
					{
						inst_.clan_attend_reward_.save_to_binary();
					}
					break;
				case eTables.kClanLevel:
					inst_.clan_level_.LoadAndCache();
					if (!inst_.clan_level_.is_binary_load_)
					{
						inst_.clan_level_.save_to_binary();
					}
					break;
				case eTables.kEventReward:
					inst_.event_reward_.LoadAndCache();
					if (!inst_.event_reward_.is_binary_load_)
					{
						inst_.event_reward_.save_to_binary();
					}
					break;
				case eTables.kEvent:
					inst_.event_.LoadAndCache();
					if (!inst_.event_.is_binary_load_)
					{
						inst_.event_.save_to_binary();
					}
					break;
				case eTables.kIngameReward:
					inst_.ingame_reward_.LoadAndCache();
					if (!inst_.ingame_reward_.is_binary_load_)
					{
						inst_.ingame_reward_.save_to_binary();
					}
					break;
				case eTables.kLeagueReward:
					inst_.league_reward_.LoadAndCache();
					if (!inst_.league_reward_.is_binary_load_)
					{
						inst_.league_reward_.save_to_binary();
					}
					break;
				case eTables.kLeague:
					inst_.league_.LoadAndCache();
					if (!inst_.league_.is_binary_load_)
					{
						inst_.league_.save_to_binary();
					}
					break;
				case eTables.kPackageItem:
					inst_.package_item_.LoadAndCache();
					if (!inst_.package_item_.is_binary_load_)
					{
						inst_.package_item_.save_to_binary();
					}
					break;
				case eTables.kPackageList:
					inst_.package_list_.LoadAndCache();
					if (!inst_.package_list_.is_binary_load_)
					{
						inst_.package_list_.save_to_binary();
					}
					break;
				case eTables.kPostMessage:
					inst_.post_message_.LoadAndCache();
					if (!inst_.post_message_.is_binary_load_)
					{
						inst_.post_message_.save_to_binary();
					}
					break;
				case eTables.kQuest:
					inst_.quest_.LoadAndCache();
					if (!inst_.quest_.is_binary_load_)
					{
						inst_.quest_.save_to_binary();
					}
					break;
				case eTables.kQuestReward:
					inst_.quest_reward_.LoadAndCache();
					if (!inst_.quest_reward_.is_binary_load_)
					{
						inst_.quest_reward_.save_to_binary();
					}
					break;
				case eTables.kRandomNickname:
					inst_.random_nick_.LoadAndCache();
					if (!inst_.random_nick_.is_binary_load_)
					{
						inst_.random_nick_.save_to_binary();
					}
					break;
				case eTables.kShop:
					inst_.shop_.LoadAndCache();
					if (!inst_.shop_.is_binary_load_)
					{
						inst_.shop_.save_to_binary();
					}
					break;
				case eTables.kShotType:
					inst_.shot_type_.LoadAndCache();
					if (!inst_.shot_type_.is_binary_load_)
					{
						inst_.shot_type_.save_to_binary();
					}
					break;
				case eTables.kTipMessage:
					inst_.tip_message_.LoadAndCache();
					if (!inst_.tip_message_.is_binary_load_)
					{
						inst_.tip_message_.save_to_binary();
					}
					break;
				case eTables.kUserLevel:
					inst_.user_level_.LoadAndCache();
					if (!inst_.user_level_.is_binary_load_)
					{
						inst_.user_level_.save_to_binary();
					}
					break;
				case eTables.kResetTiming:
					inst_.reset_timing_.LoadAndCache();
					if (!inst_.reset_timing_.is_binary_load_)
					{
						inst_.reset_timing_.save_to_binary();
					}
					break;
				case eTables.kStringTable:
					inst_.string_local_.LoadAndCache();
					if (!inst_.string_local_.is_binary_load_)
					{
						inst_.string_local_.save_to_binary();
					}
					break;
			}
		}
		ConfigData config_ = JsonTableMgr.inst_.config_;
		JsonTableMgr.release_instance();
		JsonTableMgr.create_instnace();
		JsonTableMgr.inst_.config_ = config_;
	}

	private IEnumerator download_tables()
	{
		int count = 0;
		WWW www_data = null;
		string url = string.Empty;
		is_download_complete_ = false;
		downloaded_jsons_.Clear();
		foreach (eTables table in update_need_tables_)
		{
			count++;
			text_info_.text = string.Format("8_DownLoading TableData ({0}/{1})", count, update_need_tables_.Count);
			url = string.Format(JSON_FILE_FORMAT, ConfigData.TABLE_NAMES[(int)table]);
			float time_out_check = 0f;
			www_data = new WWW(url);
			while (!www_data.isDone && string.IsNullOrEmpty(www_data.error) && time_out_check < 20f)
			{
				yield return null;
				time_out_check += Time.deltaTime;
			}
			if (time_out_check >= 20f || www_data.error != null)
			{
				Debug.LogErrorFormat("TABLE DOWNLOAD ERROR! {0} : {1}", ConfigData.TABLE_NAMES[(int)table], www_data.error);
				text_info_.text = string.Format("TABLE DOWNLOAD Check!\n {0}", url);
				www_data.Dispose();
				is_download_complete_ = true;
				yield break;
			}
			downloaded_jsons_.Add(www_data.text);
			www_data.Dispose();
			www_data = null;
		}
		is_download_complete_ = true;
		yield return null;
	}

	private IEnumerator RequireUpdate()
	{
		intro_state_ = eIntroSequence.kError;
		loading_img_.gameObject.SetActive(false);
		text_info_.text = JsonTableMgr.inst_.get_localize_str(2000002);
		while (true)
		{
			SystemMsg.show_msg(2000002, OpenUpdateStore);
			// The OK button closes the dialog even if the user returns without updating.
			yield return new WaitUntil(() => !SystemMsg.inst_.gameObject.activeSelf);
		}
	}

	private static void OpenUpdateStore()
	{
		if (Application.platform == RuntimePlatform.Android)
		{
#if AMAZON_STORE
			Application.OpenURL("https://www.amazon.com/gp/mas/dl/android?p=" + Application.identifier);
#else
			Application.OpenURL("https://play.google.com/store/apps/details?id=" + Application.identifier);
#endif
		}
		else if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			Application.OpenURL("itms-apps://itunes.apple.com/us/app/apple-store/id1440707873");
		}
	}

	private IEnumerator Login()
	{
		intro_state_ = eIntroSequence.kAPILogon;
		yield return new WaitForSeconds(0.5f);
		request_logon();
		while (intro_state_ == eIntroSequence.kAPILogon)
		{
			yield return new WaitForSeconds(0.1f);
		}
		yield return null;
	}

	private static string DeviceRegion()
	{
		try
		{
#if UNITY_ANDROID && !UNITY_EDITOR
			using var localeClass = new AndroidJavaClass("java.util.Locale");
			using var locale = localeClass.CallStatic<AndroidJavaObject>("getDefault");
			return locale.Call<string>("getCountry");
#else
			return System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName;
#endif
		}
		catch (Exception ex) when (ex is AndroidJavaException || ex is ArgumentException || ex is NotSupportedException)
		{
			Debug.LogWarning("Device region unavailable: " + ex.Message);
			return null;
		}
	}

	private void request_logon()
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary.Add("pg", "check_login");
		dictionary.Add("app_version", Application.version);
		string region = DeviceRegion();
		if (region?.Length == 2) dictionary.Add("country", region.ToUpperInvariant());
		string text = GamePrefs.GetString("USER_GSN", string.Empty);
		if (null != temp_replace_logon_gsn_ && !string.IsNullOrEmpty(temp_replace_logon_gsn_.text))
		{
			text = temp_replace_logon_gsn_.text;
		}
		if (string.Empty == text || "-1" == text || "0" == text || "\"-1\"" == text || "\"0\"" == text)
		{
			Debug.LogFormat("Gsn NotFound! - OldGsn:{0}", text);
			text = string.Empty;
		}
		dictionary.Add("gsn", text);
		string value = GamePrefs.GetString("RNDGUID", string.Empty);
		if (string.IsNullOrEmpty(value))
		{
			value = Guid.NewGuid().ToString();
			GamePrefs.SetString("RNDGUID", value);
		}
		dictionary.Add("udid", value);
		if (!GamePrefs.GetString("GPGSAGC_ID", "none").Equals("none"))
		{
			if (Application.platform == RuntimePlatform.Android)
			{
				dictionary.Add("memberType", "3");
			}
			else
			{
				dictionary.Add("memberType", "4");
			}
			dictionary.Add("memberId", GamePrefs.GetString("GPGSAGC_ID", string.Empty));
		}
		else
		{
			dictionary.Add("memberType", "1");
			dictionary.Add("memberId", value);
		}
		dictionary.Add("timezone_offset", DateTimeOffset.Now.Offset.TotalMinutes.ToString());
		ServerConnectMgr.Instance.WebAPI(dictionary, on_login_response);
	}

	private void on_member_register(bool _is_success, JSONObject _resp)
	{
		if (!_is_success)
		{
			Debug.LogError("check_login - connection error!");
			return;
		}
		if ("success" != _resp.GetField("result").str)
		{
			Debug.LogError("member_register - result failed!");
			SystemMsg.net_error(_resp["data"]["code"].str);
			return;
		}
		JSONObject jSONObject = _resp["data"];
		string str = jSONObject["gsn"].str;
		if (string.Empty == str || "-1" == str)
		{
			SystemMsg.show_msg(2000004, () =>
			{
				AppUtil.RestartApplication();
			});
		}
		else
		{
			GamePrefs.SetString("USER_GSN", str);
			request_logon();
		}
	}

	private void on_login_response(bool _is_success, JSONObject _resp)
	{
		if (!_is_success)
		{
			Debug.LogError("check_login - connection error!");
			intro_state_ = eIntroSequence.kError;
			loading_img_.gameObject.SetActive(false);
			string message = Application.internetReachability == NetworkReachability.NotReachable
				? "Login failed. Please connect to the internet."
				: "Login failed. Unable to connect to the game server.";
			text_info_.text = message;
			SystemMsg.show_msg(message + "\nRestart the game to try again?", MsgTy.kYesNo, AppUtil.RestartApplication);
			return;
		}
		JSONObject jSONObject = _resp["data"];
		if ("success" != _resp["result"].str)
		{
			if (jSONObject["code"].str == "4260")
			{
				StartCoroutine(RequireUpdate());
				return;
			}
			Debug.LogError("check_login - result failed!");
			SystemMsg.net_error(jSONObject["code"].str);
		}
		else
		{
			if (is_gsn_clear_event_)
			{
				return;
			}
			if (jSONObject["result"].str.Equals("2"))
			{
				isNRU = true;
			}
			ServerConnectMgr.Instance.CountryCode = jSONObject["country"].str;
			NetDataMgr.Instance.MyGsn_ = jSONObject["gsn"].str;
			NetDataMgr.Instance.MyUserInfo_.gsn_ = NetDataMgr.Instance.MyGsn_;
			ServerConnectMgr.Instance.SSID = jSONObject.GetField("sessionid")?.str ?? string.Empty;
			ServerConnectMgr.Instance.EmailRegistered = jSONObject.GetField("email_registered")?.str == "1";
#if UNITY_EDITOR
			bool editorRewards = GameEnvironment.IsDevelopment && jSONObject.GetField("editor_chest_ad_seconds")?.f == 3600f;
			MaxGameAds.Initialize(editorRewards ? "editor_rewarded" : null, "editor_interstitial");
			if (!editorRewards) Debug.LogWarning("MAX chest rewards require Local or Staging with the updated dev server.");
#elif UNITY_ANDROID && !DEVELOPMENT_BUILD
			bool chestAds = jSONObject.GetField("max_chest_ad_seconds")?.f == 3600f;
#if GOOGLE_PLAY
			MaxGameAds.Initialize(chestAds ? googlePlayRewardedId : null, googlePlayInterstitialId);
#elif AMAZON_STORE
			MaxGameAds.Initialize(chestAds ? amazonRewardedId : null, amazonInterstitialId);
#endif
#endif
#if GOOGLE_PLAY && UNITY_ANDROID && !UNITY_EDITOR
			GOS_AppHelper.SetGooglePlayMember(GamePrefs.GetString("RNDGUID", string.Empty), jSONObject.GetField("google_play_account")?.str);
#endif
			ServerConnectMgr.Instance.StartMultiplayerPresence();
			if (!devServer)
			{
				if (string.IsNullOrEmpty(GamePrefs.GetString("USER_GSN", string.Empty)) && isNRU)
				{
					GOS_AppHelper.Instance.FA_LogEvent("Account_Check", "Account", "NRU");
					GOS_AppHelper.Instance.FB_LogEvent("05_Account_Check", "Account", "NRU");
				}
				else
				{
					GOS_AppHelper.Instance.FA_LogEvent("Account_Check", "Account", "RU");
					GOS_AppHelper.Instance.FB_LogEvent("05_Account_Check", "Account", "RU");
				}
			}
			if (null == temp_replace_logon_gsn_ || string.IsNullOrEmpty(temp_replace_logon_gsn_.text))
			{
				GamePrefs.SetString("USER_GSN", NetDataMgr.Instance.MyGsn_);
			}
			IAPPurchase.initialize_iap_purchase();
			intro_state_ = eIntroSequence.kComplete;
		}
	}
}
