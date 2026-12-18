using System.Collections.Generic;
using UnityEngine;

public class ConfigData
{
	public const string CONFIG_FILE_NAME = "ConfigData";

	public static readonly string[] TABLE_NAMES = new string[26]
	{
		"BattleModeTable", "BulletTypeTable", "ChestCharacterRateTable", "CharacterTable", "CharacterUpgradeTable", "CommonTable", "ChestTable", "ClanAttendRewardTable", "ClanLevelTable", "EventRewardTable",
		"EventTable", "IngameRewardTable", "LeagueRewardTable", "LeagueTable", "PackageItemTable", "PackageListTable", "PostMessageTable", "QuestTable", "QuestRewardTable", "RandomNicknameTable",
		"ShopTable", "ShotTypeTable", "TipMessageTable", "UserLevelTable", "ResetTimingTable", "StringTable"
	};

	public int more_game_trun_ = -1;

	public int interad_turn_ = -1;

	public int review_match_interval_ = 5;

	public string version_ = string.Empty;

	public int coupon_open_;

	public int package_check_turn_;

	public int package_ratio_;

	public int package_cool_time_;

	public int package_continue_time_;

	public int interad_ratio_;

	public List<int> table_num_list_;

	public Dictionary<string, string> config_;

	public string loaded_string_ = string.Empty;

	public ConfigData()
	{
		table_num_list_ = new List<int>();
		for (int i = 0; 26 > i; i++)
		{
			table_num_list_.Add(-1);
		}
	}

	public void load_config(string _loaded_data)
	{
		loaded_string_ = _loaded_data;
		config_ = JSONObject.Create(_loaded_data).ToDictionary();
		more_game_trun_ = int.Parse(config_["moregame_turn"]);
		interad_turn_ = int.Parse(config_["interad_turn"]);
		// Keep review_turn disabled for older clients that link to the previous app.
		review_match_interval_ = config_.TryGetValue("review_match_interval", out var interval) ? int.Parse(interval) : 5;
		version_ = config_["version"];
		coupon_open_ = int.Parse(config_["coupon"]);
		if (config_.ContainsKey("popup_turn"))
		{
			package_check_turn_ = int.Parse(config_["popup_turn"]);
		}
		if (config_.ContainsKey("popup_per_turn"))
		{
			package_ratio_ = int.Parse(config_["popup_per_turn"]);
		}
		if (config_.ContainsKey("popup_time_turn"))
		{
			package_cool_time_ = int.Parse(config_["popup_time_turn"]);
		}
		if (config_.ContainsKey("popup_time_icon_turn"))
		{
			package_continue_time_ = int.Parse(config_["popup_time_icon_turn"]);
		}
		if (config_.ContainsKey("interad_per_turn"))
		{
			interad_ratio_ = int.Parse(config_["interad_per_turn"]);
		}
		if (config_.ContainsKey("tabledata"))
		{
			string val = AppUtil.RemoveCharacterFromString(config_["tabledata"], '\\');
			Dictionary<string, string> config_data = JSONObject.Create(val).ToDictionary();
			for (int i = 0; 26 > i; i++)
			{
				table_num_list_[i] = get_table_number(config_data, (eTables)i);
			}
		}
	}

	public void load_config()
	{
		object obj = AppUtil.LoadBinaryData("ConfigData");
		if (obj != null)
		{
			load_config(obj.ToString());
		}
	}

	public void get_update_require_tables(List<eTables> _ret, ConfigData _check)
	{
		_ret.Clear();
		if (GamePrefs.GetInt("LASTDEVLOGIN", 0) > 0)
		{
			for (int i = 0; 26 > i; i++)
			{
				_ret.Add((eTables)i);
			}
			return;
		}
		for (int j = 0; 26 > j; j++)
		{
			if (_check.table_num_list_[j] != table_num_list_[j])
			{
				_ret.Add((eTables)j);
			}
		}
	}

	private int get_table_number(Dictionary<string, string> _config_data, eTables _enum_key)
	{
		string key = TABLE_NAMES[(int)_enum_key];
		if (_config_data.ContainsKey(key))
		{
			return (int)JSONObject.Create(_config_data[key]).f;
		}
		return -1;
	}
}
