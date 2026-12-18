using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

public class OutGameMgr_Temp : MonoBehaviour
{
	private const float UI_CHECK_UPDATE_INTERVAL = 1f;

	private const string UI_PREFAB_PROFILE = "prefab/out_ui/ui_profile";

	private const string UI_PREFAB_LEAGUE = "prefab/out_ui/ui_league";

	private const string UI_PREFAB_SETTING = "prefab/out_ui/ui_setting";

	private const string UI_PREFAB_CHARACTER = "prefab/out_ui/ui_character";

	private const string UI_PREFAB_SHOP = "prefab/out_ui/ui_shop";

	private const string UI_PREFAB_SOCIAL = "prefab/out_ui/ui_social";

	private const string UI_PREFAB_RANKING = "prefab/out_ui/ui_ranking";

	private const string UI_PREFAB_BATTLE_MODES = "prefab/out_ui/ui_battle_modes";

	private const string POPUP_CHEST_OPEN_COST_PATH = "prefab/out_ui/popup/pop_chest_cost_open";

	private const string POPUP_CHEST_OPEN_RESULT_PATH = "prefab/out_ui/popup/pop_chest_open_result";

	private const string POPUP_CHEST_OPEN_SEQ_PATH = "prefab/out_ui/popup/pop_chest_open_sequence";

	private const string POPUP_REVIEW_PATH = "prefab/out_ui/popup/popup_review";

	public CtrUi_Battle Ctr_BattleMatch;
	internal readonly PlayerProfilePopup playerProfile = new PlayerProfilePopup();
	internal PrivateRoomLobby roomInvites;

	internal void ReceiveRoomInvite(SocketIO.SocketIOEvent message)
	{
		if (roomInvites != null) roomInvites.ReceiveInvitation(message);
	}

	private List<CtrUiPan> ui_list_ = new List<CtrUiPan>();

	private PopupChestCostOpen popup_chest_cost_;

	private PopupChestOpenResult popup_chest_result_;

	private PopupChestOpenSequence popup_chest_sequence_;

	private PopupReview popup_review_;

	private string next_today_shop_refresh_time_ = string.Empty;

	private float next_ui_update_time_;

	private bool is_check_lobby_waiting_;

	[SerializeField]
	private Transform contents_parent_;

	[SerializeField]
	private Transform popup_parent_;

	[SerializeField]
	private UITopBar top_hud_;

	public static int game_play_cnt_ = -1;

	public static OutGameMgr_Temp inst_;

	public UIProfile ui_profile
	{
		get
		{
			return (UIProfile)ui_list_[0];
		}
	}

	public UILeague ui_league
	{
		get
		{
			return (UILeague)ui_list_[1];
		}
	}

	public UISetting ui_setting
	{
		get
		{
			return (UISetting)ui_list_[2];
		}
	}

	public UICharacter ui_character
	{
		get
		{
			return (UICharacter)ui_list_[3];
		}
	}

	public UIShop ui_shop
	{
		get
		{
			return (UIShop)ui_list_[4];
		}
	}

	public UISocial ui_social
	{
		get
		{
			return (UISocial)ui_list_[5];
		}
	}

	public UIRanking ui_ranking
	{
		get
		{
			return (UIRanking)ui_list_[6];
		}
	}

	public UIBattleModes ui_battle
	{
		get
		{
			return (UIBattleModes)ui_list_[7];
		}
	}

	public UITopBar ui_top_hud
	{
		get
		{
			return top_hud_;
		}
	}

	public PopupChestCostOpen popup_chest_cost
	{
		get
		{
			return popup_chest_cost_;
		}
	}

	public PopupChestOpenResult popup_chest_result
	{
		get
		{
			return popup_chest_result_;
		}
	}

	public PopupChestOpenSequence popup_chest_seq
	{
		get
		{
			return popup_chest_sequence_;
		}
	}

	public Transform popup_parent
	{
		get
		{
			return popup_parent_;
		}
	}

	private void Awake()
	{
		inst_ = this;
		SetSafeAreaUI();
		TableDataMgr instance = TableDataMgr.Instance;
		JsonTableMgr.create_instnace();
		JsonTableMgr.inst_.load_json_data();
		if (GamePrefs.GetInt("BGM", 1) != 1)
		{
			AudioMgr.Instance.SetBgmVolume(0f);
		}
		AudioMgr.Instance.MuteSFX = GamePrefs.GetInt("Sound", 1) != 1;
		load_ui_prefabs();
	}

	private void Start()
	{
		EventSystem eventSystem = Object.FindObjectOfType<EventSystem>();
		if (eventSystem != null)
		{
			eventSystem.pixelDragThreshold = (int)(0.5f * Screen.dpi / 2.54f);
		}
		if (string.IsNullOrEmpty(NetDataMgr.Instance.MyGsn_))
		{
			NetDataMgr.Instance.MyGsn_ = GamePrefs.GetString("USER_GSN");
			NetDataMgr.Instance.MyUserInfo_.gsn_ = NetDataMgr.Instance.MyGsn_;
			Debug.LogFormat("PlayerPrefs-Gsn : {0}", NetDataMgr.Instance.MyGsn_);
		}
		AppUtil.AppLog("Enter_Lobby", string.Empty, string.Empty);
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary.Add("pg", "check_lobby");
		dictionary.Add("gsn", NetDataMgr.Instance.MyGsn_);
		ServerConnectMgr.Instance.WebAPI(dictionary, on_check_lobby_response);
		SystemMsg.show_wait_msg(true);
	}

	private void Update()
	{
		if (roomInvites != null) roomInvites.UpdateInvitation();
		if (Input.GetKeyDown(KeyCode.Escape))
		{
			CheckBackButtonUi();
		}
		if (!(Time.realtimeSinceStartup > next_ui_update_time_))
		{
			return;
		}
		next_ui_update_time_ = Time.realtimeSinceStartup + 1f;
		if (ServerConnectMgr.Instance.UseLocalServer)
		{
			return;
		}
		if (string.IsNullOrEmpty(next_today_shop_refresh_time_))
		{
			next_today_shop_refresh_time_ = GamePrefs.GetString("TodayRefresh", string.Empty);
			if (string.IsNullOrEmpty(next_today_shop_refresh_time_))
			{
				next_today_shop_refresh_time_ = ui_shop.re_create_today_shop_list();
			}
		}
		if (0 > AppUtil.GetRemainTimeSpan(next_today_shop_refresh_time_, false).Ticks)
		{
			next_today_shop_refresh_time_ = ui_shop.re_create_today_shop_list();
			ui_shop.re_create_package();
		}
	}

	public void request_refresh_lobby_data()
	{
		if (!is_check_lobby_waiting_)
		{
			SystemMsg.show_wait_msg(true);
			Dictionary<string, object> dictionary = new Dictionary<string, object>();
			dictionary.Add("pg", "check_lobby");
			dictionary.Add("gsn", NetDataMgr.Instance.MyGsn_);
			ServerConnectMgr.Instance.WebAPI(dictionary, on_check_lobby_response_no_chararacter);
			is_check_lobby_waiting_ = true;
		}
	}

	public void open_ui(eUIIndex _ui)
	{
		bool flag = false;
		if (_ui == eUIIndex.kSetting)
		{
			ui_setting.open_ui(true);
			return;
		}
		for (int i = 0; ui_list_.Count > i; i++)
		{
			flag = ((_ui == (eUIIndex)i) ? true : false);
			switch ((eUIIndex)i)
			{
			case eUIIndex.kProfile:
				ui_profile.open_ui(flag);
				break;
			case eUIIndex.kLeague:
				ui_league.open_ui(flag);
				break;
			case eUIIndex.kSetting:
				ui_setting.open_ui(flag);
				break;
			case eUIIndex.kCharacter:
				ui_character.open_ui(flag);
				break;
			case eUIIndex.kShop:
				ui_shop.open_ui(flag);
				break;
			case eUIIndex.kSocial:
				ui_social.open_ui(flag);
				break;
			case eUIIndex.kRanking:
				ui_ranking.open_ui(flag);
				break;
			case eUIIndex.kBattleModes:
				ui_battle.open_ui(flag);
				break;
			}
		}
	}

	public void check_empty_menu_ui()
	{
		int num = 0;
		foreach (CtrUiPan item in ui_list_)
		{
			if (item.gameObject.activeSelf)
			{
				num++;
			}
		}
		if (0 >= num)
		{
			ui_battle.open_ui(true);
		}
	}

	public void set_show_contents_hud(bool _show)
	{
		contents_parent_.gameObject.SetActive(_show);
		top_hud_.gameObject.SetActive(_show);
	}

	public void on_chest_open_sequence_complete(string _chest_icon, List<PopupChestOpenSequence.CardData> _cards, bool _enable_2x)
	{
		popup_chest_sequence_.open_ui(false);
		popup_chest_result_.open_ui(true, _chest_icon, _cards, _enable_2x);
	}

	public void update_character_notify(bool _enabled)
	{
		ui_shop.ui_buttom.update_character_new_notify(_enabled);
		ui_character.ui_buttom.update_character_new_notify(_enabled);
		ui_battle.ui_buttom.update_character_new_notify(_enabled);
		ui_social.ui_buttom.update_character_new_notify(_enabled);
		ui_ranking.ui_buttom.update_character_new_notify(_enabled);
	}

	public void update_shop_notify()
	{
		int num = GamePrefs.GetInt("TodayConfirm", 0);
		bool active = ((0 >= num) ? true : false);
		ui_shop.ui_buttom.update_shop_new_notify(active);
		ui_character.ui_buttom.update_shop_new_notify(active);
		ui_battle.ui_buttom.update_shop_new_notify(active);
		ui_social.ui_buttom.update_shop_new_notify(active);
		ui_ranking.ui_buttom.update_shop_new_notify(active);
	}

	internal void MailboxChanged()
	{
		if (ui_list_.Count == 0 || top_hud_ == null) return;
		update_post_notify();
		ui_profile.RefreshMailbox();
		playerProfile.RefreshRequests();
		if (ui_list_.Count > (int)eUIIndex.kSocial) ui_social.RefreshFriends();
	}

	internal void RefreshFriendPresence()
	{
		playerProfile.RefreshPresence();
		if (ui_list_.Count > (int)eUIIndex.kSocial) ui_social.RefreshPresence();
	}

	public void update_post_notify()
	{
		bool enable = ((0 < NetDataMgr.Instance.MyUserInfo_.post_cnt_) ? true : false);
		ui_profile.update_post_new_notify(enable);
		top_hud_.update_profile_new_noti(enable);
	}

	private void CheckBackButtonUi()
	{
		if (roomInvites != null && roomInvites.DeclineInvitation()) return;
		if (playerProfile.Back()) return;
		if (popup_review_ != null && popup_review_.gameObject.activeSelf)
		{
			popup_review_.on_btn_later_click();
			return;
		}
		if ((null != SystemMsg.inst_ && SystemMsg.inst_.CheckBackKey()) || ChestUITutorial.check_back_key() || popup_chest_cost_.CheckBackKey() || popup_chest_result_.CheckBackKey() || popup_chest_sequence_.CheckBackKey())
		{
			return;
		}
		bool flag = false;
		for (int i = 0; i < ui_list_.Count; i++)
		{
			if (ui_list_[i].CheckBackKey())
			{
				flag = true;
				break;
			}
		}
		if (flag)
		{
			check_empty_menu_ui();
			return;
		}
		SystemMsg.show_msg(21000006, MsgTy.kYesNo, () =>
		{
			if (ServerConnectMgr.Instance.LoginDEV)
			{
				Application.Quit();
			}
			else
			{
				AppUtil.HomeButtonClick();
			}
		});
	}

	private void load_ui_prefabs()
	{
		ui_list_.Add(load_ui("prefab/out_ui/ui_profile", popup_parent_));
		ui_list_.Add(load_ui("prefab/out_ui/ui_league", popup_parent_));
		ui_list_.Add(load_ui("prefab/out_ui/ui_setting", popup_parent_));
		ui_list_.Add(load_ui("prefab/out_ui/ui_character", contents_parent_));
		ui_list_.Add(load_ui("prefab/out_ui/ui_shop", contents_parent_));
		ui_list_.Add(load_ui("prefab/out_ui/ui_social", contents_parent_));
		ui_list_.Add(load_ui("prefab/out_ui/ui_ranking", contents_parent_));
		ui_list_.Add(load_ui("prefab/out_ui/ui_battle_modes", contents_parent_));
		popup_chest_cost_ = AppUtil.LoadUI<PopupChestCostOpen>(popup_parent_, "prefab/out_ui/popup/pop_chest_cost_open");
		popup_chest_result_ = AppUtil.LoadUI<PopupChestOpenResult>(popup_parent_, "prefab/out_ui/popup/pop_chest_open_result");
		popup_chest_sequence_ = AppUtil.LoadUI<PopupChestOpenSequence>(popup_parent_, "prefab/out_ui/popup/pop_chest_open_sequence");
		popup_review_ = AppUtil.LoadUI<PopupReview>(popup_parent_, POPUP_REVIEW_PATH);
	}

	private void check_game_play_count()
	{
		game_play_cnt_++;
		popup_review_.ShowIfPending();
		if (0 < JsonTableMgr.inst_.config_.package_check_turn_ && game_play_cnt_ > JsonTableMgr.inst_.config_.package_check_turn_ && ServerConnectMgr.Instance.LastGameResult == 2 && JsonTableMgr.inst_.config_.package_ratio_ > Random.Range(0, 100) && 0 >= AppUtil.GetRemainTimeSpan(GamePrefs.GetString("PackageExire", string.Empty), false).Ticks && 0 >= AppUtil.GetRemainTimeSpan(GamePrefs.GetString("PackageCoolTimeEnd", string.Empty), false).Ticks)
		{
			ui_battle.generate_package_popup();
		}
	}

	private CtrUiPan load_ui(string _prefab_path, Transform _parent)
	{
		CtrUiPan ctrUiPan = AppUtil.LoadUI<CtrUiPan>(_parent, _prefab_path);
		if (null == ctrUiPan)
		{
			Debug.LogErrorFormat("Class CtrUiPan Must inherit! - Res:{0}", _prefab_path);
			return null;
		}
		ctrUiPan.load_popup_ui(popup_parent_);
		return ctrUiPan;
	}

	private void SetSafeAreaUI()
	{
		float num = Screen.height;
		Rect safeArea = Screen.safeArea;
		RectTransform component = contents_parent_.GetComponent<RectTransform>();
		RectTransform component2 = popup_parent_.GetComponent<RectTransform>();
		RectTransform component3 = top_hud_.GetComponent<RectTransform>();
		float num2 = 0f;
		float num3 = 0f;
		if (0f < safeArea.y)
		{
			num2 = safeArea.y / num * 1280f;
			component3.anchoredPosition = new Vector2(component3.anchoredPosition.x, component3.anchoredPosition.y - num2);
		}
		if (0f > safeArea.y + safeArea.height - num)
		{
			num3 = (num - (safeArea.y + safeArea.height)) / num * 1280f;
		}
		if (0f < num3 || 0f < num2)
		{
			float num4 = (num3 - num2) / 2f;
			float height = component.rect.height;
			component.anchoredPosition = new Vector2(component.anchoredPosition.x, component.anchoredPosition.y + num4);
			float num5 = height - num3 - num2;
			float num6 = num5 - height;
			component.sizeDelta = new Vector2(component.sizeDelta.x, component.sizeDelta.y + num6);
			float height2 = component2.rect.height;
			component2.anchoredPosition = new Vector2(component2.anchoredPosition.x, component2.anchoredPosition.y + num4);
			float num7 = height2 - num3 - num2;
			float num8 = num7 - height2;
			component2.sizeDelta = new Vector2(component2.sizeDelta.x, component2.sizeDelta.y + num8);
		}
	}

	private bool resume_pending_tutorial(JSONObject _data)
	{
		if (!ServerConnectMgr.Instance.UseLocalServer || !_data.HasField("tutorial_completed")
			|| _data["tutorial_completed"].str != "0")
		{
			return false;
		}
		SystemMsg.show_wait_msg(false);
		Debug.LogWarning("Server account has not completed the tutorial nickname step. Resuming tutorial.");
		GamePrefs.SetInt("TUTO", 0);
		GamePrefs.DeleteKey("Chest1Tutorial");
		GamePrefs.DeleteKey("PlayTotorial");
		GamePrefs.Save();
		SceneManager.LoadScene("InGameScene_TUTO");
		return true;
	}

	private void on_check_lobby_response(bool _is_success, JSONObject _resp)
	{
		if (!_is_success)
		{
			SystemMsg.show_wait_msg(false);
			Debug.LogError("check_lobby Connection Error!");
			SystemMsg.show_msg(2000004, () =>
			{
				AppUtil.RestartApplication();
			});
			return;
		}
		JSONObject jSONObject = _resp["data"];
		if ("success" != _resp["result"].str)
		{
			SystemMsg.show_wait_msg(false);
			SystemMsg.net_error(jSONObject["code"].str);
			return;
		}
		if (resume_pending_tutorial(jSONObject))
		{
			return;
		}
		NetDataMgr.Instance.MyUserInfo_.set_user_info(jSONObject.GetField("user_info"));
		NetDataMgr.Instance.SetChestList(jSONObject.GetField("chest_info"));
		NetDataMgr.Instance.SetBattleModeList(jSONObject.GetField("battle_mode"));
		UwpStore.Initialize();
		UwpRewardedAds.Initialize();
		NetDataMgr.Instance.bought_packs_.Clear();
		foreach (JSONObject item in jSONObject["purchase"].list)
		{
			NetDataMgr.Instance.bought_packs_.Add(int.Parse(item.str));
		}
		if (ui_battle.gameObject.activeSelf)
		{
			ui_battle.chest_group.update_chest_info();
			ui_battle.update_battle_gold_info();
		}
		PushMgr.clear_all_push();
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary.Add("pg", "character_getlist");
		dictionary.Add("gsn", NetDataMgr.Instance.MyGsn_);
		dictionary.Add("char_id", "0");
		ServerConnectMgr.Instance.WebAPI(dictionary, on_character_get_list_response);
	}

	private void on_check_lobby_response_no_chararacter(bool _is_success, JSONObject _resp)
	{
		SystemMsg.show_wait_msg(false);
		is_check_lobby_waiting_ = false;
		if (!_is_success)
		{
			SystemMsg.show_msg(2000004, () =>
			{
				AppUtil.RestartApplication();
			});
			return;
		}
		JSONObject jSONObject = _resp["data"];
		if ("success" != _resp["result"].str)
		{
			SystemMsg.net_error(jSONObject["code"].str);
			return;
		}
		if (resume_pending_tutorial(jSONObject))
		{
			return;
		}
		NetDataMgr.Instance.MyUserInfo_.set_user_info(jSONObject.GetField("user_info"));
		NetDataMgr.Instance.SetChestList(jSONObject.GetField("chest_info"));
		NetDataMgr.Instance.SetBattleModeList(jSONObject.GetField("battle_mode"));
		NetDataMgr.Instance.bought_packs_.Clear();
		foreach (JSONObject item in jSONObject["purchase"].list)
		{
			NetDataMgr.Instance.bought_packs_.Add(int.Parse(item.str));
		}
		if (ui_battle.gameObject.activeSelf)
		{
			ui_battle.chest_group.update_chest_info();
			ui_battle.update_battle_gold_info();
		}
		PushMgr.clear_all_push();
	}

	public void on_character_get_list_response(bool _is_success, JSONObject _resp)
	{
		if (!_is_success)
		{
			SystemMsg.show_msg(2000004, () =>
			{
				AppUtil.RestartApplication();
			});
			return;
		}
		JSONObject jSONObject = _resp["data"];
		if ("success" != _resp["result"].str)
		{
			SystemMsg.net_error(jSONObject["code"].str, MsgTy.kOK, () =>
			{
				AppUtil.RestartApplication();
			});
			return;
		}
		NetDataMgr.Instance.SetHeroList(jSONObject.GetField("characterList"));
		ui_character.init_hero_list();
		top_hud_.update_title_info();
		update_shop_notify();
		update_post_notify();
		open_ui(eUIIndex.kBattleModes);
		if (0 < NetDataMgr.Instance.MyUserInfo_.league_event_)
		{
			if (!ServerConnectMgr.Instance.UseLocalServer)
			{
				NetDataMgr.Instance.MyUserInfo_.league_event_ = 0;
			}
			ui_league.open_ui(true, true);
		}
		SystemMsg.show_wait_msg(false);
		check_game_play_count();
		ChestUITutorial.check_tutorial(popup_parent_);
		AudioMgr.Instance.PlayBGM(UISoundList.inst_.bgm_);
		Resources.UnloadUnusedAssets();
		if (!popup_review_.gameObject.activeSelf && ui_battle.gameObject.activeSelf && 0 < game_play_cnt_ && 0 < JsonTableMgr.inst_.config_.interad_turn_ && game_play_cnt_ % JsonTableMgr.inst_.config_.interad_turn_ == 0 && GOS_AppHelper.Instance.isViewInterAdsAble && JsonTableMgr.inst_.config_.interad_ratio_ > Random.Range(0, 100))
		{
			GOS_AppHelper.Instance.ShowInterAds();
		}
	}
}
