using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.WebSockets;
using DG.Tweening;
using SocketIO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public abstract class InGameMgr : MonoBehaviour
{
	public enum GameMode
	{
		TJB = 1,
		TDB = 2,
		BR = 3,
		BOSS = 4
	}

	[Serializable]
	public class InGameMOVE
	{
		public string tag;

		public string gsn;

		public Vector3 cPos = Vector3.zero;

		public void set_cPos(float _x, float _y, float _z)
		{
			cPos.x = _x;
			cPos.y = _y;
			cPos.z = _z;
		}
	}

	[Serializable]
	public class InGameFIRE
	{
		public string tag;

		public string gsn;

		public int wID;

		public int idx;

		public Vector3 cPos = Vector3.zero;

		public Vector3 dPos = Vector3.zero;

		public void set_cPos(float _x, float _y, float _z)
		{
			cPos.x = _x;
			cPos.y = _y;
			cPos.z = _z;
		}

		public void set_dPos(float _x, float _y, float _z = 0f)
		{
			dPos.x = _x;
			dPos.y = _y;
			dPos.z = _z;
		}
	}

	public static InGameMgr Instance;

	public GameMode NowGameMode = GameMode.BR;

	[SerializeField]
	protected RectTransform RectTrans_PanJoystick;

	[SerializeField]
	protected RectTransform RectTrans_Joystick;

	[SerializeField]
	protected RectTransform RectTrans_MoveTouchArea;

	[SerializeField]
	protected RectTransform RectTrans_TopUi;

	[SerializeField]
	protected Text lbl_leftTime;

	private int displayedTenths = -1;

	[SerializeField]
	protected Text lbl_Score;

	[SerializeField]
	protected Text lbl_Notice;

	[SerializeField]
	protected Text lbl_remainAlive;

	[SerializeField]
	protected Text lbl_comboKill;

	protected int Sec_RemainAlive = 5;

	[SerializeField]
	protected GameObject Obj_PanLoading;

	[SerializeField]
	protected GameObject Obj_PanRespawn;

	[SerializeField]
	protected GameObject Obj_ImgDamage;

	[SerializeField]
	protected GameObject Obj_ImgWarning;

	[SerializeField]
	protected GameObject Obj_PanDisconnected;

	[SerializeField]
	protected GameObject Pan_Reload;

	[SerializeField]
	protected GameObject Pan_ComboNoti;

	[SerializeField]
	protected Animator Ani_Result;

	public Ctr_Chr Chr_Player;

	public List<Ctr_Chr> List_Alliance = new List<Ctr_Chr>();

	public List<Ctr_Chr> List_Enemy = new List<Ctr_Chr>();

	public List<Ctr_Chr> List_MyBot = new List<Ctr_Chr>();

	protected List<string> List_MyBotGSN = new List<string>();

	public string NowBotMaster = string.Empty;

	public List<Ctr_Chest> List_Chest = new List<Ctr_Chest>();

	public List<Ctr_Chest> List_HitAbleChest = new List<Ctr_Chest>();

	public Transform Pool_PosionChest;

	public Transform Pool_Jam;

	public Transform Trans_ArrowPlayer;

	public int Cnt_DropPosion;

	public int Cnt_DropJam;

	[SerializeField]
	protected GameObject prf_dropPosion;

	[SerializeField]
	protected Transform Pool_Chr;

	[SerializeField]
	protected List<GameObject> List_MapRootObj = new List<GameObject>();

	[SerializeField]
	protected List<Transform> List_SpawnPoint = new List<Transform>();

	public Transform Trans_NodeWorld;

	public Transform Trans_NodeBullet;

	public Transform Trans_MovePoint;

	public Transform Trans_NodeChr;

	public List<BoxCollider2D> List_WallCollider2D = new List<BoxCollider2D>();

	public List<Ctr_Grass> List_CtrGrass = new List<Ctr_Grass>();

	[SerializeField]
	protected Image img_SkillTimeGauge;

	[SerializeField]
	protected GameObject Obj_SkillDisAble;

	[SerializeField]
	protected GameObject Obj_SkillEnable;

	[SerializeField]
	protected GameObject Obj_SkillBtn;

	[SerializeField]
	protected GameObject Obj_SkillGaugePan;

	protected float Radius_Joystick;

	protected bool isTouch;

	protected Vector3 PosTouchOn = Vector3.zero;

	protected bool isOneTouchShot;

	protected Vector2 VecJoystickDefault = Vector3.zero;

	protected float SetOrthSize = 6.4f;

	public Vector2 worldLeftBottom = new Vector2(-10f, -10f);

	public Vector2 worldRightTop = new Vector2(10f, 10f);

	public FollowCamera FollowCam;

	[SerializeField]
	protected float SetGameTime = 120f;

	public float LeftgameTime;
	protected double? DevRoomEndTime;

	public bool EndGame;

	public int Point_Alliance;

	public int Point_Enemy;

	protected bool isButtonClicked;

	protected bool isSkillClicked;

	[SerializeField]
	protected InGamePan_KillNoti PanKillNoti;

	[SerializeField]
	protected Ctr_Reward CtrReward;

	public int OurTeamResult;

	[SerializeField]
	private AudioClip Snd_BGM;

	public AudioClip Snd_hit;

	public AudioClip Snd_KillSuccess;

	public AudioClip snd_dead;

	public AudioClip Snd_Recovery;

	public AudioClip Snd_GetItem;

	public AudioClip snd_Reload;

	public AudioClip snd_EnableSkill;

	public AudioClip snd_Ready;

	public AudioClip snd_GameStart;

	public AudioClip snd_GameOver;

	public AudioClip snd_comboKill;

	public AudioClip snd_comboBigKill;

	[SerializeField]
	protected Ctr_Emoticon CtrEmo;

	public string FirstKill_GSN = string.Empty;

	public Ctr_Chr Chr_MVP;

	protected float GameEnd_LeftTime;

	public JSONObject GameResultJson;

	protected string[] OpenChrIDs = new string[14]
	{
		"C_001", "C_002", "C_003", "C_004", "C_006", "C_007", "C_008", "C_012", "C_013", "C_014",
		"C_015", "C_017", "C_018", "C_021"
	};

	protected List<string> List_BotAbleChrId = new List<string>();

	protected Dictionary<string, int> Dic_BotCheckLv = new Dictionary<string, int>();

	protected List<string> List_BotNickname = new List<string>();

	protected List<string> List_BotCountry = new List<string>();

	public bool MuteSFX;

	public InGameMOVE moveInstance = new InGameMOVE();

	public InGameFIRE fireInstance = new InGameFIRE();

	public InGameMOVE chrMoveServer;

	public InGameFIRE chrFireServer;

	private int DebugCountMoveSend_OneSec;

	private int DebugCountMoveSend_Max;

	private int DebugCountBotMoveSend_OneSec;

	private int DebugCountBotMoveSend_Max;

	[SerializeField]
	private Text lbl_debug;

	protected bool StartMutiGame;

	protected int idx_TouchMove = -1;

	protected int idx_TouchShot = -1;

	private readonly Dictionary<Texture2D, Sprite> gaugeSprites = new Dictionary<Texture2D, Sprite>();
	private readonly List<(Bounds bounds, bool hole)> walls = new List<(Bounds, bool)>();
	private int pathFrame = -1;
	private int pathsThisFrame;

	internal Sprite GaugeSprite(Texture2D texture)
	{
		if (!gaugeSprites.TryGetValue(texture, out var sprite))
		{
			sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
				new Vector2(0f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
			gaugeSprites.Add(texture, sprite);
		}
		return sprite;
	}

	internal bool TryBeginBotPath()
	{
		if (pathFrame != Time.frameCount)
		{
			pathFrame = Time.frameCount;
			pathsThisFrame = 0;
		}
		if (pathsThisFrame >= 3) return false;
		pathsThisFrame++;
		return true;
	}

	protected Transform Trans_SpawnPoint
	{
		get
		{
			return List_SpawnPoint[ServerConnectMgr.Instance.NowMapIdx];
		}
	}

	protected virtual void Awake()
	{
		Instance = this;
		if (TableDataMgr.Instance.isLoadComplete)
		{
		}
	}

	protected virtual void OnDestroy()
	{
		foreach (var sprite in gaugeSprites.Values) Destroy(sprite);
		gaugeSprites.Clear();
		RemoveSIO_Listener();
	}

	protected virtual void RemoveSIO_Listener()
	{
		if (!string.IsNullOrEmpty(ServerConnectMgr.Instance.UserGsn))
		{
			ServerConnectMgr.Instance.SIO_RemoveListener("JOIN_ROOM", SIO_JoinRoomCallback);
			ServerConnectMgr.Instance.SIO_RemoveListener("LEAVE_ROOM", SIO_LeaveRoomCallback);
			ServerConnectMgr.Instance.SIO_RemoveListener("START", SIO_StartGameCallback);
			ServerConnectMgr.Instance.SIO_RemoveListener("disconnect", SIO_DisConnectCallback);
			ServerConnectMgr.Instance.SIO_RemoveListener("HIPASS", SIO_HiPassCallback);
			ServerConnectMgr.Instance.SIO_RemoveListener("HISYNC", SIO_HiSyncCallback);
		}
	}

	protected virtual void Start()
	{
		Screen.sleepTimeout = -1;
		Application.targetFrameRate = 60;
		SetOrthSize = Camera.main.orthographicSize;
		Vector2 vector = new Vector2(Screen.width, Screen.height);
		float num = vector.x / vector.y;
		float num2 = 0.5625f;
		if ((double)num < 0.51)
		{
		}
		if (num < num2)
		{
			float num3 = num2 / num;
			SetOrthSize *= num3;
			Camera.main.orthographicSize = SetOrthSize;
		}
		else
		{
			Camera.main.orthographicSize = SetOrthSize;
		}
		if (Screen.safeArea.y > 0f)
		{
			RectTrans_TopUi.anchoredPosition = new Vector2(RectTrans_TopUi.anchoredPosition.x, 0f - Screen.safeArea.y / (float)Screen.height * 1280f);
		}
		Radius_Joystick = 70f;
		VecJoystickDefault = RectTrans_PanJoystick.position;
		FollowCam = UnityEngine.Object.FindObjectOfType<FollowCamera>();
		img_SkillTimeGauge.fillAmount = 0f;
		isButtonClicked = (isSkillClicked = false);
		Obj_SkillDisAble.SetActive(true);
		Obj_SkillEnable.SetActive(false);
		List_CtrGrass.Clear();
		List_WallCollider2D.Clear();
		walls.Clear();
		EndGame = false;
		ServerConnectMgr.Instance.LastGameResult = 0;
		if (List_MapRootObj.Count > 1)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate(List_MapRootObj[ServerConnectMgr.Instance.NowMapIdx]);
			gameObject.transform.SetParent(Trans_NodeWorld, false);
		}
		else
		{
			ServerConnectMgr.Instance.NowMapIdx = 0;
		}
		FirstKill_GSN = string.Empty;
		MuteSFX = GamePrefs.GetInt("Sound", 1) != 1;
		if (GamePrefs.GetInt("BGM", 1) != 1)
		{
			AudioMgr.Instance.SetBgmVolume(0f);
		}
		else if (NowGameMode != GameMode.BR)
		{
			AudioMgr.Instance.SetBgmVolume(0.5f);
		}
		if (MuteSFX)
		{
			AudioMgr.Instance.MuteSFX = true;
		}
		if (snd_Ready != null)
		{
			AudioMgr.Instance.PlaySFX(snd_Ready);
		}
		Obj_PanLoading.SetActive(true);
		if (string.IsNullOrEmpty(ServerConnectMgr.Instance.UserGsn))
		{
			StartSingleGame();
			return;
		}
		StartMutiGame = false;
		int num4 = ServerConnectMgr.Instance.List_RoomUserGsn.FindIndex((string x) => x.Equals(ServerConnectMgr.Instance.UserGsn));
		Cnt_DropJam = 1000 * num4 + 1000;
		if (ServerConnectMgr.Instance.DevRoomActive)
		{
			StartCoroutine(ConnectServer_Routine());
			return;
		}
		ServerConnectMgr.Instance.SIO_AddListener("JOIN_ROOM", SIO_JoinRoomCallback);
		ServerConnectMgr.Instance.SIO_AddListener("LEAVE_ROOM", SIO_LeaveRoomCallback);
		ServerConnectMgr.Instance.SIO_AddListener("START", SIO_StartGameCallback);
		ServerConnectMgr.Instance.SIO_AddListener("disconnect", SIO_DisConnectCallback);
		ServerConnectMgr.Instance.SIO_AddListener("HIPASS", SIO_HiPassCallback);
		ServerConnectMgr.Instance.SIO_AddListener("HISYNC", SIO_HiSyncCallback);
		StartCoroutine(ConnectServer_Routine());
	}

	protected virtual void CheckBotNameRandomList()
	{
		for (int i = 0; i < JsonTableMgr.inst_.random_nick_.tables_.Count; i++)
		{
			List_BotNickname.Add(JsonTableMgr.inst_.random_nick_.GetNickName(i));
			List_BotCountry.Add(JsonTableMgr.inst_.random_nick_.GetCountryCode(i));
		}
	}

	protected virtual void CheckAbleBot(string _chrID, int _hpLV, int _prLV, int _spLv)
	{
		CheckBotNameRandomList();
		CharacterTableData characterTableData = TableDataMgr.Instance.TD_CharacterInfo[_chrID];
		int num = _hpLV + _prLV + _spLv;
		int num2 = characterTableData.Tier_;
		if (NetDataMgr.Instance.MyUserInfo_.level_ < JsonTableMgr.inst_.common_.GetBeginner_Level(0))
		{
			num2 = 1;
		}
		else if (NetDataMgr.Instance.Dic_HeroInfo_[characterTableData.CharacterID_].trophy_ > JsonTableMgr.inst_.common_.GetBot_UpperTier_Trophy(0))
		{
			if (num2 < 4)
			{
				num2++;
			}
		}
		else if (num2 > 1 && NetDataMgr.Instance.Dic_HeroInfo_[characterTableData.CharacterID_].trophy_ < JsonTableMgr.inst_.common_.GetBot_LowerTier_Trophy(0))
		{
			num2 = ((num2 != 4) ? (num2 - 1) : 2);
		}
		else if (num2 == 4)
		{
			num2 = 3;
		}
		int num3 = 0;
		if (num > 3)
		{
			num3 = (int)((float)num / 3f / 3f);
		}
		Dic_BotCheckLv.Clear();
		List_BotAbleChrId.Clear();
		int num4 = 0;
		int num5 = 1;
		for (int i = 0; i < OpenChrIDs.Length; i++)
		{
			num5 = TableDataMgr.Instance.TD_CharacterInfo[OpenChrIDs[i]].Tier_;
			if (num5 <= num2)
			{
				List_BotAbleChrId.Add(OpenChrIDs[i]);
				num4 = ((NetDataMgr.Instance.MyUserInfo_.level_ >= JsonTableMgr.inst_.common_.GetBeginner_Level(0)) ? (num3 + (characterTableData.Tier_ - num5)) : 0);
				if (num4 < 0)
				{
					num4 = 0;
				}
				else if (num4 > 7)
				{
					num4 = 7;
				}
				Dic_BotCheckLv.Add(OpenChrIDs[i], num4);
			}
		}
	}

	protected virtual string GetAbleBotChrId(string _chrID)
	{
		if (NetDataMgr.Instance.MyUserInfo_.level_ < JsonTableMgr.inst_.common_.GetBeginner_Level(0))
		{
			return List_BotAbleChrId[UnityEngine.Random.Range(0, List_BotAbleChrId.Count)];
		}
		int tier_ = TableDataMgr.Instance.TD_CharacterInfo[_chrID].Tier_;
		int num = 500;
		switch (tier_)
		{
			case 2:
				num = 200;
				break;
			case 3:
				num = 50;
				break;
		}
		string text = List_BotAbleChrId[UnityEngine.Random.Range(0, List_BotAbleChrId.Count)];
		int tier_2 = TableDataMgr.Instance.TD_CharacterInfo[text].Tier_;
		while (tier_2 > tier_ && UnityEngine.Random.Range(0, 1000) > num)
		{
			text = List_BotAbleChrId[UnityEngine.Random.Range(0, List_BotAbleChrId.Count)];
			tier_2 = TableDataMgr.Instance.TD_CharacterInfo[text].Tier_;
		}
		return text;
	}

	protected virtual Ctr_Chr GetPoolChr(string _chrID)
	{
		Ctr_Chr ctr_Chr = null;
		if (Pool_Chr.childCount > 0)
		{
			for (int num = Pool_Chr.childCount - 1; num >= 0; num--)
			{
				if (Pool_Chr.GetChild(num).name.Equals(_chrID))
				{
					ctr_Chr = Pool_Chr.GetChild(num).GetComponent<Ctr_Chr>();
					break;
				}
			}
		}
		if (ctr_Chr == null)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate(Resources.Load(string.Format("prefab/chr/{0}", _chrID))) as GameObject;
			gameObject.transform.SetParent(Pool_Chr);
			ctr_Chr = gameObject.GetComponent<Ctr_Chr>();
		}
		return ctr_Chr;
	}

	protected virtual IEnumerator ConnectServer_Routine()
	{
		yield break;
	}

	protected void SIO_DisConnectCallback(SocketIOEvent _ev)
	{
		Debug.Log(string.Format("SIO DisConnected!! {0}", _ev.ToString()));
		Obj_PanDisconnected.SetActive(true);
	}

	protected void SIO_JoinRoomCallback(SocketIOEvent _ev)
	{
		Debug.Log(string.Format("SIO JOIN_ROOM!! {0}", _ev.ToString()));
	}

	private void SIO_LeaveRoomCallback(SocketIOEvent _ev)
	{
		Debug.Log(string.Format("SIO LEAVE_ROOM!! {0}", _ev.ToString()));
	}

	private void SIO_StartGameCallback(SocketIOEvent _ev)
	{
		Debug.Log(string.Format("SIO START!! {0}", _ev.ToString()));
		List<JSONObject> list = _ev.data.GetField("userlist").list;
		if (list.Count > 0)
		{
			NowBotMaster = list[0].str;
		}
		StartMutiGame = true;
		if (NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn))
		{
			SendHeatBeatToServer_Invoke();
			InvokeRepeating("SendHeatBeatToServer_Invoke", 1f, 1f);
			int entryMemberCount = JsonTableMgr.inst_.battle_mode_.GetEntryMemberCount((int)(NowGameMode - 1));
			if (ServerConnectMgr.Instance.List_RoomUserGsn.Count < entryMemberCount)
			{
				AddBot();
			}
		}
	}

	protected void AddBot()
	{
		int entryMemberCount = JsonTableMgr.inst_.battle_mode_.GetEntryMemberCount((int)(NowGameMode - 1));
		JSONObject jSONObject = new JSONObject();
		if (NowGameMode == GameMode.BR)
		{
			int num = entryMemberCount - ServerConnectMgr.Instance.List_RoomUserGsn.Count;
			for (int i = 0; i < num; i++)
			{
				string text = List_BotAbleChrId[UnityEngine.Random.Range(0, List_BotAbleChrId.Count)];
				JSONObject jSONObject2 = new JSONObject();
				jSONObject2.AddField("gsn", string.Format("MultiBot_{0}", i));
				if (List_BotNickname.Count > 0)
				{
					int index = UnityEngine.Random.Range(0, List_BotNickname.Count);
					jSONObject2.AddField("nick", List_BotNickname[index]);
					List_BotNickname.RemoveAt(index);
					jSONObject2.AddField("country", List_BotCountry[index]);
					List_BotCountry.RemoveAt(index);
				}
				else
				{
					jSONObject2.AddField("nick", string.Format("G_{0}", UnityEngine.Random.Range(100000, 1000000)));
					jSONObject2.AddField("country", "g9");
				}
				jSONObject2.AddField("chr", text);
				jSONObject2.AddField("lv", Dic_BotCheckLv[text]);
				jSONObject2.AddField("spwan_idx", ServerConnectMgr.Instance.List_RoomUserGsn.Count + 1 + i);
				jSONObject.Add(jSONObject2);
			}
		}
		else
		{
			for (int j = ServerConnectMgr.Instance.List_RoomUserGsn.Count; j < entryMemberCount; j++)
			{
				string text2 = List_BotAbleChrId[UnityEngine.Random.Range(0, List_BotAbleChrId.Count)];
				JSONObject jSONObject3 = new JSONObject();
				if (j % 2 == 0)
				{
					jSONObject3.AddField("gsn", string.Format("MultiBot_A{0}", j));
					jSONObject3.AddField("team", "A");
				}
				else
				{
					jSONObject3.AddField("gsn", string.Format("MultiBot_B{0}", j));
					jSONObject3.AddField("team", "B");
				}
				if (List_BotNickname.Count > 0)
				{
					int index2 = UnityEngine.Random.Range(0, List_BotNickname.Count);
					jSONObject3.AddField("nick", List_BotNickname[index2]);
					List_BotNickname.RemoveAt(index2);
					jSONObject3.AddField("country", List_BotCountry[index2]);
					List_BotCountry.RemoveAt(index2);
				}
				else
				{
					jSONObject3.AddField("nick", string.Format("G_{0}", UnityEngine.Random.Range(100000, 1000000)));
					jSONObject3.AddField("country", "g9");
				}
				jSONObject3.AddField("chr", text2);
				jSONObject3.AddField("lv", Dic_BotCheckLv[text2]);
				jSONObject3.AddField("spwan_idx", j);
				jSONObject.Add(jSONObject3);
			}
		}
		JSONObject jSONObject4 = new JSONObject();
		jSONObject4.AddField("tag", "BOTADD");
		jSONObject4.AddField("master_gsn", ServerConnectMgr.Instance.UserGsn);
		jSONObject4.AddField("bots", jSONObject);
		ServerConnectMgr.Instance.SIO_SendEvent("HISYNC", jSONObject4);
	}

	protected void SendHeatBeatToServer_Invoke()
	{
		ServerConnectMgr.Instance.SIO_SendEvent("HEARTBEAT");
	}

	protected virtual IEnumerator SendMovePosToServer()
	{
		float leftDebugTime = 1f;
		while (LeftgameTime > 0f || List_MyBot.Count > 0)
		{
			yield return null;
			leftDebugTime -= Time.deltaTime;
			if (leftDebugTime <= 0f)
			{
				if (DebugCountBotMoveSend_Max > 0)
				{
					lbl_debug.text = string.Format("MSC : {0}\nMax : {1}\nMSC_Bot : {2}\nMax_Bot : {3}", DebugCountMoveSend_OneSec, DebugCountMoveSend_Max, DebugCountBotMoveSend_OneSec, DebugCountBotMoveSend_Max);
				}
				else
				{
					lbl_debug.text = string.Format("MSC : {0}\nMax : {1}", DebugCountMoveSend_OneSec, DebugCountMoveSend_Max);
				}
				leftDebugTime = 1f;
				DebugCountMoveSend_OneSec = 0;
				DebugCountBotMoveSend_OneSec = 0;
			}
			if (Chr_Player.lastSendMoveDirection_Rotate != Chr_Player.MoveDirection_Rotate)
			{
				DebugCountMoveSend_OneSec++;
				if (DebugCountMoveSend_OneSec > DebugCountMoveSend_Max)
				{
					DebugCountMoveSend_Max = DebugCountMoveSend_OneSec;
				}
				Chr_Player.lastSendMoveDirection_Rotate = Chr_Player.MoveDirection_Rotate;
				moveInstance.tag = "MOVE";
				moveInstance.gsn = ServerConnectMgr.Instance.UserGsn;
				moveInstance.set_cPos(Chr_Player.transform.position.x, Chr_Player.transform.position.y, Chr_Player.MoveDirection_Rotate);
				ServerConnectMgr.Instance.SIO_SendInGameEvent("HIPASS", JSONObject.Create(JsonUtility.ToJson(moveInstance)));
			}
			for (int i = 0; i < List_MyBot.Count; i++)
			{
				if (List_MyBot[i].lastSendMoveDirection_Rotate != List_MyBot[i].MoveDirection_Rotate)
				{
					DebugCountBotMoveSend_OneSec++;
					if (DebugCountBotMoveSend_OneSec > DebugCountBotMoveSend_Max)
					{
						DebugCountBotMoveSend_Max = DebugCountBotMoveSend_OneSec;
					}
					List_MyBot[i].lastSendMoveDirection_Rotate = List_MyBot[i].MoveDirection_Rotate;
					moveInstance.tag = "MOVE";
					moveInstance.gsn = List_MyBot[i].UserGsn;
					moveInstance.set_cPos(List_MyBot[i].transform.position.x, List_MyBot[i].transform.position.y, List_MyBot[i].MoveDirection_Rotate);
					ServerConnectMgr.Instance.SIO_SendInGameEvent("HIPASS", JSONObject.Create(JsonUtility.ToJson(moveInstance)));
				}
			}
		}
	}

	protected static JSONObject RoomVector(Vector3 value)
	{
		var point = new JSONObject();
		point.AddField("x", value.x);
		point.AddField("y", value.y);
		point.AddField("z", value.z);
		return point;
	}

	public virtual void SIO_SendFire(string _gsn, Vector3 _curPos, Vector3 _destPos, int _shotIdx, bool _isSkill = false)
	{
		fireInstance.tag = "FIRE";
		fireInstance.gsn = _gsn;
		fireInstance.wID = (_isSkill ? 1 : 0);
		fireInstance.idx = _shotIdx + 1;
		fireInstance.cPos = _curPos;
		fireInstance.dPos = _destPos;
		var data = new JSONObject();
		data.AddField("tag", fireInstance.tag);
		data.AddField("gsn", fireInstance.gsn);
		data.AddField("wID", fireInstance.wID);
		data.AddField("idx", fireInstance.idx);
		data.AddField("cPos", RoomVector(fireInstance.cPos));
		data.AddField("dPos", RoomVector(fireInstance.dPos));
		SendFireEvent(data);
	}

	public virtual void SIO_SendFireDestroy(string _gsn, int _shotIdx, bool _isSkill = false)
	{
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("tag", "FIRE_END");
		jSONObject.AddField("gsn", _gsn);
		jSONObject.AddField("wID", _isSkill ? 1 : 0);
		jSONObject.AddField("idx", _shotIdx);
		SendFireEvent(jSONObject);
	}

	protected virtual void SendFireEvent(JSONObject data)
	{
		ServerConnectMgr.Instance.SIO_SendInGameEvent("HIPASS", data);
	}

	public virtual void SIO_HiPassCallback(SocketIOEvent _ev)
	{
		string str = _ev.data.GetField("tag").str;
		if (str.Equals("FIRE"))
		{
			string str2 = _ev.data.GetField("gsn").str;
			Ctr_Chr ctrChr = GetCtrChr(str2);
			if (ctrChr != null && ctrChr.NowState != Ctr_Chr.ChrState.dead && (string.IsNullOrEmpty(ctrChr.AiMasterGSN) || NowBotMaster.Equals(_ev.data.GetField("sender").str)))
			{
				if (chrFireServer == null) chrFireServer = new InGameFIRE();
				chrFireServer.tag = str;
				chrFireServer.gsn = str2;
				chrFireServer.idx = (int)_ev.data["idx"].f;
				chrFireServer.wID = (int)_ev.data["wID"].f;
				chrFireServer.cPos = JSONTemplates.ToVector3(_ev.data["cPos"]);
				chrFireServer.dPos = JSONTemplates.ToVector3(_ev.data["dPos"]);
				ctrChr.ShootBulletFromServer(chrFireServer.cPos, chrFireServer.dPos, chrFireServer.idx, chrFireServer.wID == 1);
			}
		}
		else if (str.Equals("FIRE_END"))
		{
			string str3 = _ev.data.GetField("gsn").str;
			if (str3 != Chr_Player.UserGsn && !str3.StartsWith(Chr_Player.UserGsn + "_", StringComparison.Ordinal)
				&& !List_MyBotGSN.Contains(str3))
			{
				Ctr_Chr ctrChr2 = GetCtrChr(str3);
				if (ctrChr2 != null && ctrChr2.NowState != Ctr_Chr.ChrState.dead && (string.IsNullOrEmpty(ctrChr2.AiMasterGSN) || NowBotMaster.Equals(_ev.data.GetField("sender").str)))
				{
					ctrChr2.ShootBulletDestroyFromServer((int)_ev.data.GetField("idx").f, (int)_ev.data.GetField("wID").f == 1);
				}
			}
		}
		else if (str.Equals("EMO"))
		{
			string str4 = _ev.data.GetField("gsn").str;
			if (!str4.StartsWith(Chr_Player.UserGsn))
			{
				CtrEmo.ShowEmoticon((int)_ev.data.GetField("idx").f, _ev.data.GetField("nick").str);
			}
		}
		else if (str == "MOVE")
		{
			ApplyRemoteMove(_ev.data, _ev.data.GetField("sender")?.str);
		}
		else if (str == "MOVE_BATCH")
		{
			string sender = _ev.data.GetField("sender")?.str;
			foreach (var move in _ev.data["moves"].list) ApplyRemoteMove(move, sender);
		}
	}

	private void ApplyRemoteMove(JSONObject move, string sender)
	{
		string id = move["gsn"].str;
		if (List_MyBotGSN.Contains(id) || id == Chr_Player.UserGsn) return;
		var actor = GetCtrChr(id);
		if (actor == null || actor.NowState == Ctr_Chr.ChrState.dead
			|| (!string.IsNullOrEmpty(actor.AiMasterGSN) && NowBotMaster != sender)) return;
		if (chrMoveServer == null) chrMoveServer = new InGameMOVE();
		chrMoveServer.tag = "MOVE";
		chrMoveServer.gsn = id;
		chrMoveServer.cPos = JSONTemplates.ToVector3(move["cPos"]);
		actor.SetPositionFromServer(chrMoveServer.cPos);
	}

	public virtual void SIO_HiSyncCallback(SocketIOEvent _ev)
	{
		string str = _ev.data.GetField("tag").str;
		if (str.Equals("LIFE"))
		{
			string str2 = _ev.data.GetField("gsn").str;
			float f = _ev.data.GetField("cLife").f;
			Ctr_Chr ctrChr = GetCtrChr(str2);
			if (!(ctrChr != null) || ctrChr.NowState == Ctr_Chr.ChrState.dead)
			{
				return;
			}
			ctrChr.UpdateChangeHp_FromServer(f);
			if (ctrChr.OwnerChr != null && ServerConnectMgr.Instance.DevRoomActive) return;
			if (!(ctrChr.leftHp <= 0f) || !(f < 0f))
			{
				return;
			}
			string killerNick = ".";
			if (_ev.data.HasField("sGsn"))
			{
				Ctr_Chr ctrChr2 = GetCtrChr(_ev.data.GetField("sGsn").str);
				killerNick = ctrChr2.nickName;
				if (ctrChr.NowChrType == Ctr_Chr.ChrType.Character)
				{
					ctrChr2.Cnt_Total_Kill++;
					ctrChr2.Cnt_ComboKill++;
					if (ctrChr2.Equals(Chr_Player) && ctrChr2.Cnt_ComboKill > 1)
					{
						ComboKillNoti(ctrChr2.Cnt_ComboKill);
					}
					if (ctrChr2.OwnerChr != null)
					{
						ctrChr2.OwnerChr.Cnt_Total_Kill++;
						ctrChr2.OwnerChr.Cnt_ComboKill++;
						if (ctrChr2.OwnerChr.Equals(Chr_Player) && ctrChr2.OwnerChr.Cnt_ComboKill > 1)
						{
							ComboKillNoti(ctrChr2.OwnerChr.Cnt_ComboKill);
						}
					}
				}
				else if (ctrChr.NowChrType == Ctr_Chr.ChrType.Turret && ctrChr.OwnerChr == null)
				{
					if (ctrChr2.NowChrType == Ctr_Chr.ChrType.Turret)
					{
						if (ctrChr2.OwnerChr != null)
						{
							ctrChr2.OwnerChr.Cnt_Total_KillTurret++;
						}
						ctrChr2.Cnt_Total_KillTurret++;
					}
					else
					{
						ctrChr2.Cnt_Total_KillTurret++;
					}
				}
			}
			DeadNoti(ctrChr, killerNick);
		}
		else if (str.Equals("OBJ_LIFE"))
		{
			int num = (int)_ev.data.GetField("objID").f;
			float f2 = _ev.data.GetField("cLife").f;
			for (int i = 0; i < List_Chest.Count; i++)
			{
				if (List_Chest[i].idx_Chest != num)
				{
					continue;
				}
				if (f2 < 0f && (List_Chest[i].NowChestType == Ctr_Chest.ChestType.alliance || List_Chest[i].NowChestType == Ctr_Chest.ChestType.enemy) && _ev.data.HasField("sGsn"))
				{
					Ctr_Chr ctrChr3 = GetCtrChr(_ev.data.GetField("sGsn").str);
					if (List_Chest[i].leftHp + f2 <= 0f)
					{
						ctrChr3.Dmg_Total_Tower += List_Chest[i].leftHp;
						if (ctrChr3.OwnerChr != null)
						{
							ctrChr3.OwnerChr.Dmg_Total_Tower += List_Chest[i].leftHp;
						}
					}
					else
					{
						ctrChr3.Dmg_Total_Tower += 0f - f2;
						if (ctrChr3.OwnerChr != null)
						{
							ctrChr3.OwnerChr.Dmg_Total_Tower += 0f - f2;
						}
					}
				}
				List_Chest[i].UpdateChangeHp_FromServer(f2);
				break;
			}
		}
		else if (str.Equals("POTION"))
		{
			string str3 = _ev.data.GetField("gsn").str;
			int cnt = (int)_ev.data.GetField("cCnt").f;
			Ctr_Chr ctrChr4 = GetCtrChr(str3);
			if (ctrChr4 != null && ctrChr4.NowState != Ctr_Chr.ChrState.dead)
			{
				if (!ServerConnectMgr.Instance.DevRoomActive && !string.IsNullOrEmpty(ctrChr4.AiMasterGSN)
					&& !NowBotMaster.Equals(_ev.data.GetField("sender").str))
				{
					return;
				}
				ctrChr4.UpdateHasPotion(cnt);
				ctrChr4.UpdateCureHp(200f);
			}
			int num2 = (int)_ev.data.GetField("objID").f;
			for (int j = 0; j < List_Chest.Count; j++)
			{
				if (List_Chest[j].idx_Chest == num2)
				{
					List_Chest[j].UpdateChangeHide();
					break;
				}
			}
		}
		else if (str.Equals("SPAWNJAM"))
		{
			if (NowBotMaster.Equals(_ev.data.GetField("sender").str))
			{
				int idx = (int)_ev.data.GetField("objID").f;
				string[] array = _ev.data.GetField("pos").str.Split(new string[1] { "," }, StringSplitOptions.None);
				InGameMgr_TJB.Instance_.UpdateSpawnJam(new Vector3(float.Parse(array[0]), float.Parse(array[1]), float.Parse(array[1]) * 0.01f), idx);
			}
		}
		else if (str.Equals("GETJAM"))
		{
			string str4 = _ev.data.GetField("gsn").str;
			int cnt2 = (int)_ev.data.GetField("cCnt").f;
			Ctr_Chr ctrChr5 = GetCtrChr(str4);
			if (ctrChr5 != null && ctrChr5.NowState != Ctr_Chr.ChrState.dead)
			{
				if (!string.IsNullOrEmpty(ctrChr5.AiMasterGSN) && !NowBotMaster.Equals(_ev.data.GetField("sender").str))
				{
					return;
				}
				ctrChr5.UpdateHasJam(cnt2);
			}
			int num3 = (int)_ev.data.GetField("objID").f;
			for (int k = 0; k < List_Chest.Count; k++)
			{
				if (List_Chest[k].idx_Chest == num3)
				{
					List_Chest[k].UpdateChangeHide();
					break;
				}
			}
		}
		else if (str.Equals("SPEED"))
		{
			string str5 = _ev.data.GetField("gsn").str;
			Ctr_Chr ctrChr6 = GetCtrChr(str5);
			if (ctrChr6 != null && ctrChr6.NowState != Ctr_Chr.ChrState.dead)
			{
				ctrChr6.Update_ChangeMoveSpeed(_ev.data.GetField("rate").f, _ev.data.GetField("time").f);
			}
		}
		else if (str.Equals("DEAD"))
		{
			string str6 = _ev.data.GetField("gsn").str;
			Ctr_Chr ctrChr7 = GetCtrChr(str6);
			if (!(ctrChr7 != null) || (!string.IsNullOrEmpty(ctrChr7.AiMasterGSN) && !NowBotMaster.Equals(_ev.data.GetField("sender").str)))
			{
				return;
			}
			if (ctrChr7.NowState != Ctr_Chr.ChrState.dead)
			{
				ctrChr7.leftHp = 0f;
				ctrChr7.transform.DOKill();
				ctrChr7.SetChrState(Ctr_Chr.ChrState.dead);
			}
			if (ctrChr7.completeDeadDrop || !_ev.data.GetField("drop").IsArray)
			{
				return;
			}
			List<JSONObject> list = _ev.data.GetField("drop").list;
			if (list.Count <= 0)
			{
				return;
			}
			if (NowGameMode == GameMode.BR || NowGameMode == GameMode.TDB)
			{
				string[] array2 = list[0].str.Split(new string[1] { "," }, StringSplitOptions.None);
				Cnt_DropPosion = int.Parse(array2[2]);
				ctrChr7.transform.position = new Vector3(float.Parse(array2[0]), float.Parse(array2[1]), float.Parse(array2[1]) * 0.01f);
				UpdateDropChrPosion(ctrChr7);
			}
			else if (NowGameMode == GameMode.TJB)
			{
				List<Vector3> list2 = new List<Vector3>();
				for (int l = 0; l < list.Count; l++)
				{
					string[] array3 = list[l].str.Split(new string[1] { "," }, StringSplitOptions.None);
					list2.Add(new Vector3(float.Parse(array3[0]), float.Parse(array3[1]), float.Parse(array3[2])));
				}
				UpdateDropChrJam(ctrChr7, list2);
			}
		}
		else if (str.Equals("USER_OUT"))
		{
			string str7 = _ev.data.GetField("gsn").str;
			Ctr_Chr ctrChr8 = GetCtrChr(str7);
			if (ctrChr8 != null)
			{
				ctrChr8.AiMasterGSN = NowBotMaster;
				if (NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn))
				{
					List_MyBot.Add(ctrChr8);
					List_MyBotGSN.Add(str7);
					ctrChr8.isPlayer = true;
					ctrChr8.AutoTargeting = true;
				}
				if (ctrChr8.NowState != Ctr_Chr.ChrState.dead)
				{
					ctrChr8.SetChrState(Ctr_Chr.ChrState.idle);
				}
			}
		}
		else if (str.Equals("RESPAWN"))
		{
			string str8 = _ev.data.GetField("gsn").str;
			Ctr_Chr ctrChr9 = GetCtrChr(str8);
			if (ctrChr9 != null && !ctrChr9.isPlayer && ctrChr9.NowState == Ctr_Chr.ChrState.dead && (string.IsNullOrEmpty(ctrChr9.AiMasterGSN) || NowBotMaster.Equals(_ev.data.GetField("sender").str)))
			{
				string[] array4 = _ev.data.GetField("cPos").str.Split(new string[1] { "," }, StringSplitOptions.None);
				ctrChr9.Init_Chr(new Vector2(float.Parse(array4[0]), float.Parse(array4[1])), ctrChr9.DataChrInfo.lv_hp, ctrChr9.DataChrInfo.lv_shot, ctrChr9.DataChrInfo.lv_skill);
			}
		}
		else if (str.Equals("BOTADD"))
		{
			string str9 = _ev.data.GetField("master_gsn").str;
			if (!NowBotMaster.Equals(str9))
			{
				return;
			}
			List<JSONObject> list3 = _ev.data.GetField("bots").list;
			for (int m = 0; m < list3.Count; m++)
			{
				JSONObject jSONObject = list3[m];
				string str10 = jSONObject.GetField("gsn").str;
				Ctr_Chr poolChr = GetPoolChr(jSONObject.GetField("chr").str);
				if (!(poolChr != null))
				{
					continue;
				}
				poolChr.UserGsn = str10;
				poolChr.AiMasterGSN = str9;
				poolChr.transform.SetParent(Trans_NodeChr);
				if (NowGameMode == GameMode.BR)
				{
					List_Enemy.Add(poolChr);
				}
				else if (ServerConnectMgr.Instance.isTeamA)
				{
					if (jSONObject.GetField("team").str.Equals("A"))
					{
						List_Alliance.Add(poolChr);
					}
					else
					{
						List_Enemy.Add(poolChr);
					}
				}
				else if (jSONObject.GetField("team").str.Equals("A"))
				{
					List_Enemy.Add(poolChr);
				}
				else
				{
					List_Alliance.Add(poolChr);
				}
				poolChr.SetNickName(jSONObject.GetField("nick").str, jSONObject.GetField("country").str);
				int num4 = (int)jSONObject.GetField("spwan_idx").f;
				if (num4 < Trans_SpawnPoint.childCount)
				{
					poolChr.Init_Chr(Trans_SpawnPoint.GetChild(num4).position, 0, 0, 0);
				}
				else
				{
					poolChr.Init_Chr(new Vector2(UnityEngine.Random.Range(worldLeftBottom.x, worldRightTop.x), UnityEngine.Random.Range(worldLeftBottom.y, worldRightTop.y)), 0, 0, 0);
				}
				if (str9.Equals(ServerConnectMgr.Instance.UserGsn))
				{
					List_MyBot.Add(poolChr);
					List_MyBotGSN.Add(str10);
					poolChr.isPlayer = true;
					poolChr.AutoTargeting = true;
				}
			}
		}
		else
		{
			if (!str.Equals("BOT_MATER"))
			{
				return;
			}
			string str11 = _ev.data.GetField("gsn").str;
			if (NowBotMaster.Equals(str11))
			{
				return;
			}
			Debug.Log(string.Format("SIO HISYNC!! BOT_MATER : {0} => {1}", NowBotMaster, str11));
			bool flag = NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn);
			NowBotMaster = str11;
			for (int n = 0; n < List_Alliance.Count; n++)
			{
				if (!string.IsNullOrEmpty(List_Alliance[n].AiMasterGSN))
				{
					List_Alliance[n].AiMasterGSN = str11;
					if (str11.Equals(ServerConnectMgr.Instance.UserGsn))
					{
						List_MyBot.Add(List_Alliance[n]);
						List_MyBotGSN.Add(List_Alliance[n].UserGsn);
						List_Alliance[n].isPlayer = true;
						List_Alliance[n].AutoTargeting = true;
					}
					else
					{
						List_Alliance[n].isPlayer = false;
						List_Alliance[n].AutoTargeting = false;
					}
					if (List_Alliance[n].NowState != Ctr_Chr.ChrState.dead)
					{
						List_Alliance[n].SetChrState(Ctr_Chr.ChrState.idle);
					}
				}
			}
			for (int num5 = 0; num5 < List_Enemy.Count; num5++)
			{
				if (!string.IsNullOrEmpty(List_Enemy[num5].AiMasterGSN))
				{
					List_Enemy[num5].AiMasterGSN = str11;
					if (str11.Equals(ServerConnectMgr.Instance.UserGsn))
					{
						List_MyBot.Add(List_Enemy[num5]);
						List_MyBotGSN.Add(List_Enemy[num5].UserGsn);
						List_Enemy[num5].isPlayer = true;
						List_Enemy[num5].AutoTargeting = true;
					}
					else
					{
						List_Enemy[num5].isPlayer = false;
						List_Enemy[num5].AutoTargeting = false;
					}
					if (List_Enemy[num5].NowState != Ctr_Chr.ChrState.dead)
					{
						List_Enemy[num5].SetChrState(Ctr_Chr.ChrState.idle);
					}
				}
			}
			if (flag)
			{
				List_MyBot.Clear();
				List_MyBotGSN.Clear();
				CancelInvoke("SendHeatBeatToServer_Invoke");
				if (NowGameMode == GameMode.TJB)
				{
					InGameMgr_TJB.Instance_.SpawnJamStop();
				}
			}
			else if (str11.Equals(ServerConnectMgr.Instance.UserGsn))
			{
				SendHeatBeatToServer_Invoke();
				InvokeRepeating("SendHeatBeatToServer_Invoke", 1f, 1f);
				if (NowGameMode == GameMode.TJB)
				{
					InGameMgr_TJB.Instance_.SpawnJamStart();
				}
			}
		}
	}

	public virtual Ctr_Chr GetCtrChr(string _gsn)
	{
		for (int i = 0; i < List_Enemy.Count; i++)
		{
			if (_gsn.Equals(List_Enemy[i].UserGsn))
			{
				return List_Enemy[i];
			}
		}
		for (int j = 0; j < List_Alliance.Count; j++)
		{
			if (_gsn.Equals(List_Alliance[j].UserGsn))
			{
				return List_Alliance[j];
			}
		}
		return null;
	}

	public virtual void SIO_SendLife(float _changeHp, string _hitGsn, string _shotGsn = "")
	{
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("tag", "LIFE");
		jSONObject.AddField("gsn", _hitGsn);
		if (!string.IsNullOrEmpty(_shotGsn))
		{
			jSONObject.AddField("sGsn", _shotGsn);
		}
		jSONObject.AddField("cLife", _changeHp);
		ServerConnectMgr.Instance.SIO_SendInGameEvent("HISYNC", jSONObject);
	}

	public virtual void SIO_SendObjLife(float _changeHp, int _hitIdx, string _shotGsn = "")
	{
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("tag", "OBJ_LIFE");
		jSONObject.AddField("objID", _hitIdx);
		if (!string.IsNullOrEmpty(_shotGsn))
		{
			jSONObject.AddField("sGsn", _shotGsn);
		}
		jSONObject.AddField("cLife", _changeHp);
		ServerConnectMgr.Instance.SIO_SendInGameEvent("HISYNC", jSONObject);
	}

	public virtual void SIO_SendHasPotion(int _cntPotion, string _gsn, int _objIdx)
	{
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("tag", "POTION");
		jSONObject.AddField("gsn", _gsn);
		jSONObject.AddField("cCnt", _cntPotion);
		jSONObject.AddField("objID", _objIdx);
		ServerConnectMgr.Instance.SIO_SendInGameEvent("HISYNC", jSONObject);
	}

	public virtual void SIO_SendGetJam(int _cntJam, string _gsn, int _objIdx)
	{
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("tag", "GETJAM");
		jSONObject.AddField("gsn", _gsn);
		jSONObject.AddField("cCnt", _cntJam);
		jSONObject.AddField("objID", _objIdx);
		ServerConnectMgr.Instance.SIO_SendInGameEvent("HISYNC", jSONObject);
	}

	public virtual void SIO_SendSpawnJam(Vector3 _pos, int _objIdx)
	{
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("tag", "SPAWNJAM");
		jSONObject.AddField("pos", string.Format("{0},{1}", _pos.x, _pos.y));
		jSONObject.AddField("objID", _objIdx);
		ServerConnectMgr.Instance.SIO_SendInGameEvent("HISYNC", jSONObject);
	}

	public virtual void SIO_SendChangeSpeed(float _rate, float _time, string _gsn)
	{
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("tag", "SPEED");
		jSONObject.AddField("gsn", _gsn);
		jSONObject.AddField("rate", _rate);
		jSONObject.AddField("time", _time);
		ServerConnectMgr.Instance.SIO_SendInGameEvent("HISYNC", jSONObject);
	}

	public virtual void SIO_SendDead(Ctr_Chr _chr)
	{
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("tag", "DEAD");
		jSONObject.AddField("gsn", _chr.UserGsn);
		JSONObject jSONObject2 = new JSONObject();
		if (NowGameMode == GameMode.BR || NowGameMode == GameMode.TDB)
		{
			jSONObject2.Add(string.Format("{0},{1},{2}", _chr.transform.position.x, _chr.transform.position.y, Cnt_DropPosion));
		}
		else if (NowGameMode == GameMode.TJB)
		{
			for (int i = 0; i < _chr.Cnt_HasJam; i++)
			{
				Vector2 vector = new Vector2(worldLeftBottom.x, worldLeftBottom.y);
				Vector2 vector2 = new Vector2(worldRightTop.x, worldRightTop.y);
				if (_chr.transform.position.x < worldLeftBottom.x + 4f)
				{
					vector2.x = _chr.transform.position.x + 6f;
				}
				else if (_chr.transform.position.x > worldRightTop.x - 4f)
				{
					vector.x = _chr.transform.position.x - 6f;
				}
				else
				{
					vector.x = _chr.transform.position.x - 4f;
					vector2.x = _chr.transform.position.x + 4f;
				}
				if (_chr.transform.position.y < worldLeftBottom.y + 4f)
				{
					vector2.y = _chr.transform.position.y + 6f;
				}
				else if (_chr.transform.position.y > worldRightTop.y - 4f)
				{
					vector.y = _chr.transform.position.y - 6f;
				}
				else
				{
					vector.y = _chr.transform.position.y - 4f;
					vector2.y = _chr.transform.position.y + 4f;
				}
				Bounds destBounds = new Bounds(new Vector3(UnityEngine.Random.Range(vector.x, vector2.x), UnityEngine.Random.Range(vector.y, vector2.y)), Vector3.one);
				while (OverlapBoundsInWall(destBounds))
				{
					destBounds = new Bounds(new Vector3(UnityEngine.Random.Range(vector.x, vector2.x), UnityEngine.Random.Range(vector.y, vector2.y)), Vector3.one);
				}
				Cnt_DropJam++;
				jSONObject2.Add(string.Format("{0},{1},{2}", destBounds.center.x, destBounds.center.y, Cnt_DropJam));
			}
		}
		jSONObject.AddField("drop", jSONObject2);
		ServerConnectMgr.Instance.SIO_SendInGameEvent("HISYNC", jSONObject);
	}

	public virtual void SIO_SendRespawn(string _gsn, Vector3 _curPos)
	{
		JSONObject jSONObject = new JSONObject();
		jSONObject.AddField("tag", "RESPAWN");
		jSONObject.AddField("gsn", _gsn);
		jSONObject.AddField("cPos", string.Format("{0},{1}", _curPos.x, _curPos.y));
		ServerConnectMgr.Instance.SIO_SendInGameEvent("HISYNC", jSONObject);
	}

	public virtual void SIO_SendChangeBotMaster()
	{
		string text = string.Empty;
		float num = 0f;
		for (int i = 0; i < List_Alliance.Count; i++)
		{
			if (!List_Alliance[i].UserGsn.Equals(Chr_Player.UserGsn) && string.IsNullOrEmpty(List_Alliance[i].AiMasterGSN) && List_Alliance[i].leftHp > num)
			{
				text = List_Alliance[i].UserGsn;
				num = List_Alliance[i].leftHp;
			}
		}
		for (int j = 0; j < List_Enemy.Count; j++)
		{
			if (string.IsNullOrEmpty(List_Enemy[j].AiMasterGSN) && List_Enemy[j].leftHp > num)
			{
				text = List_Enemy[j].UserGsn;
				num = List_Enemy[j].leftHp;
			}
		}
		if (!string.IsNullOrEmpty(text))
		{
			JSONObject jSONObject = new JSONObject();
			jSONObject.AddField("tag", "BOT_MATER");
			jSONObject.AddField("gsn", text);
			ServerConnectMgr.Instance.SIO_SendInGameEvent("HISYNC", jSONObject);
			for (int k = 0; k < List_MyBot.Count; k++)
			{
				List_MyBot[k].isPlayer = false;
				List_MyBot[k].AutoTargeting = false;
			}
			List_MyBot.Clear();
			List_MyBotGSN.Clear();
		}
	}

	protected virtual void StartSingleGame()
	{
		StartCoroutine(CheckFPS());
		StartCoroutine(SigleGameLoad_Routine());
	}

	protected virtual IEnumerator SigleGameLoad_Routine()
	{
		yield break;
	}

	protected virtual IEnumerator CheckFPS()
	{
		bool isCheckFps = true;
		WaitForSeconds waitOneSec = new WaitForSeconds(1f);
		float dt = 0f;
		float fps = 0f;
		while (isCheckFps)
		{
			yield return waitOneSec;
			dt = Time.realtimeSinceStartup;
			yield return null;
			dt = Time.realtimeSinceStartup - dt;
			fps = 1f / dt;
			lbl_debug.text = string.Format("FPS {0:F0}", fps);
		}
	}

	protected void SetPlayerCamera()
	{
		FollowCam.minMoveX = worldLeftBottom.x * 0.85f;
		FollowCam.maxMoveX = worldRightTop.x * 0.85f;
		FollowCam.lowMoveY = worldLeftBottom.y;
		FollowCam.highMoveY = worldRightTop.y;
		FollowCam.target = Chr_Player.transform;
		if (NowGameMode == GameMode.TDB || NowGameMode == GameMode.TJB)
		{
			if (ServerConnectMgr.Instance.isTeamA)
			{
				FollowCam.Offset.y++;
			}
			else
			{
				FollowCam.Offset.y--;
			}
		}
	}

	public virtual void StartGame()
	{
		SetPlayerCamera();
		Point_Alliance = (Point_Enemy = 0);
		if (SetGameTime <= 0f)
		{
			SetGameTime = JsonTableMgr.inst_.battle_mode_.GetPlayTime((int)(NowGameMode - 1));
		}
		LeftgameTime = SetGameTime;
		List_Chest.Clear();
		bool flag = string.IsNullOrEmpty(Chr_Player.UserGsn);
		Ctr_Chest[] componentsInChildren = Trans_NodeWorld.GetComponentsInChildren<Ctr_Chest>(true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			if (flag)
			{
				componentsInChildren[i].idx_Chest = -1;
			}
			List_Chest.Add(componentsInChildren[i]);
			if (componentsInChildren[i].NowChestType == Ctr_Chest.ChestType.neutral || componentsInChildren[i].NowChestType == Ctr_Chest.ChestType.alliance || componentsInChildren[i].NowChestType == Ctr_Chest.ChestType.enemy)
			{
				List_HitAbleChest.Add(componentsInChildren[i]);
			}
		}
		Collider2D[] componentsInChildren2 = Trans_NodeWorld.GetComponentsInChildren<Collider2D>();
		for (int j = 0; j < componentsInChildren2.Length; j++)
		{
			if (componentsInChildren2[j].name.StartsWith("Wall"))
			{
				List_WallCollider2D.Add((BoxCollider2D)componentsInChildren2[j]);
				walls.Add((componentsInChildren2[j].bounds, componentsInChildren2[j].name.Contains("Hole")));
			}
		}
		Ctr_Grass[] componentsInChildren3 = Trans_NodeWorld.GetComponentsInChildren<Ctr_Grass>();
		for (int k = 0; k < componentsInChildren3.Length; k++)
		{
			List_CtrGrass.Add(componentsInChildren3[k]);
		}
		if (!string.IsNullOrEmpty(Chr_Player.UserGsn) && !ServerConnectMgr.Instance.DevRoomActive)
		{
			StartCoroutine(SendMovePosToServer());
		}
		if (Trans_ArrowPlayer != null)
		{
			Trans_ArrowPlayer.gameObject.SetActive(true);
			Invoke("ArrowPlayerDiable_Invoke", 3.3f);
		}
		if (Snd_BGM != null && GamePrefs.GetInt("BGM", 1) == 1)
		{
			AudioMgr.Instance.PlayBGM(Snd_BGM);
		}
		if (snd_GameStart != null)
		{
			AudioMgr.Instance.PlaySFX(snd_GameStart);
		}
		if (ServerConnectMgr.Instance.SINgoon)
		{
			Chr_Player.AutoTargeting = true;
			Chr_Player.smartBot = true;
		}
		Resources.UnloadUnusedAssets();
		GC.Collect();
	}

	private void ArrowPlayerDiable_Invoke()
	{
		Trans_ArrowPlayer.gameObject.SetActive(false);
	}

	protected virtual void Update()
	{
		if (LeftgameTime <= 0f || EndGame)
		{
			isTouch = false;
			Obj_ImgDamage.SetActive(false);
			Obj_ImgWarning.SetActive(false);
			return;
		}
		if (!Obj_ImgWarning.activeSelf && Chr_Player.leftHp < Chr_Player.MaxHp * 0.3f && Chr_Player.NowState != Ctr_Chr.ChrState.dead)
		{
			Obj_ImgWarning.SetActive(true);
		}
		if (Trans_ArrowPlayer != null && Trans_ArrowPlayer.gameObject.activeSelf)
		{
			Trans_ArrowPlayer.position = new Vector3(Chr_Player.transform.position.x, Chr_Player.transform.position.y + 2.5f);
		}
		float deltaTime = Time.deltaTime;
		LeftgameTime = DevRoomEndTime.HasValue
			? (float)(DevRoomEndTime.Value - Time.realtimeSinceStartupAsDouble)
			: LeftgameTime - deltaTime;
		if (LeftgameTime <= 0f)
		{
			lbl_leftTime.text = "0.0<size=30>s</size>";
			GameTimeOver();
			return;
		}
		int tenths = Mathf.RoundToInt(LeftgameTime * 10f);
		if (tenths != displayedTenths)
		{
			displayedTenths = tenths;
			lbl_leftTime.text = string.Format("{0:F1}<size=30>s</size>", tenths / 10f);
		}
		if (Chr_Player.NowState == Ctr_Chr.ChrState.dead)
		{
			isTouch = false;
			RectTrans_PanJoystick.position = VecJoystickDefault;
			RectTrans_Joystick.anchoredPosition = Vector2.zero;
			return;
		}
		img_SkillTimeGauge.fillAmount = Chr_Player.NowTime_FullSkillBullet / Chr_Player.DataChrInfo.chrInfo.Super_ReloadTime_;
		bool skillReady = img_SkillTimeGauge.fillAmount >= 1f;
		if (Obj_SkillBtn.activeSelf != skillReady) Obj_SkillBtn.SetActive(skillReady);
		if (Obj_SkillGaugePan.activeSelf == skillReady) Obj_SkillGaugePan.SetActive(!skillReady);
		if (skillReady)
		{
			if (!Obj_SkillEnable.activeSelf && !isSkillClicked)
			{
				AudioMgr.Instance.PlaySFX(snd_EnableSkill);
				Obj_SkillEnable.SetActive(true);
			}
		}
		if (Application.isMobilePlatform)
		{
			CheckOnTouchMobile(deltaTime);
			return;
		}
		if (Input.GetAxis("Horizontal") != 0f || Input.GetAxis("Vertical") != 0f)
		{
			if (!isTouch)
			{
				isTouch = true;
			}
			else
			{
				float num = Mathf.Atan2(Input.GetAxis("Vertical"), Input.GetAxis("Horizontal")) * 57.29578f;
				Chr_Player.MoveChr_Joystick(Quaternion.Euler(0f, 0f, num - 90f), deltaTime);
			}
		}
		else if (isTouch)
		{
			isTouch = false;
			Chr_Player.MoveEndChr_Joystick();
		}
		if (Input.GetMouseButtonDown(0))
		{
			if (EventSystem.current.currentSelectedGameObject != null)
			{
				isButtonClicked = true;
			}
		}
		else
		{
			if (!Input.GetMouseButtonUp(0))
			{
				return;
			}
			if (isButtonClicked)
			{
				isButtonClicked = false;
				return;
			}
			Vector3 vector = Camera.main.ScreenToWorldPoint(Input.mousePosition);
			Chr_Player.SetLookAtFromVector(vector);
			Chr_Player.Vec_NowShotDestination = vector;
			if (isSkillClicked)
			{
				Chr_Player.SkillShot();
				isSkillClicked = false;
				Obj_SkillDisAble.SetActive(true);
				Obj_SkillEnable.SetActive(false);
			}
			else
			{
				Chr_Player.SetBattleState(Ctr_Chr.BattleState.atk);
			}
		}
	}

	protected virtual void CheckOnTouchMobile(float _dt)
	{
		if (Input.touchCount > 0)
		{
			for (int i = 0; i < Input.touchCount; i++)
			{
				if (Input.GetTouch(i).phase == TouchPhase.Began)
				{
					if (!(EventSystem.current.currentSelectedGameObject == null))
					{
						continue;
					}
					if (idx_TouchMove == -1 && RectTransformUtility.RectangleContainsScreenPoint(RectTrans_MoveTouchArea, Input.GetTouch(i).position))
					{
						idx_TouchMove = Input.GetTouch(i).fingerId;
						isTouch = true;
						PosTouchOn = RectTransformUtility.WorldToScreenPoint(Camera.main, Camera.main.ScreenToWorldPoint(Input.GetTouch(i).position));
						if (idx_TouchShot == -1)
						{
							isOneTouchShot = true;
							Invoke("OneTouchShot_Invoke", 0.2f);
						}
						else
						{
							isOneTouchShot = false;
							RectTrans_PanJoystick.position = PosTouchOn;
							RectTrans_Joystick.anchoredPosition = Vector2.zero;
						}
					}
					else if (idx_TouchShot == -1)
					{
						if (isOneTouchShot)
						{
							CancelInvoke("OneTouchShot_Invoke");
							isOneTouchShot = false;
							RectTrans_PanJoystick.position = PosTouchOn;
							RectTrans_Joystick.anchoredPosition = Vector2.zero;
						}
						idx_TouchShot = Input.GetTouch(i).fingerId;
					}
				}
				else if (idx_TouchMove != -1 && Input.GetTouch(i).fingerId == idx_TouchMove)
				{
					if (Input.GetTouch(i).phase == TouchPhase.Ended || Input.GetTouch(i).phase == TouchPhase.Canceled)
					{
						if (isTouch)
						{
							if (isOneTouchShot)
							{
								CancelInvoke("OneTouchShot_Invoke");
								Vector3 vector = Camera.main.ScreenToWorldPoint(Input.GetTouch(i).position);
								Chr_Player.SetLookAtFromVector(vector);
								Chr_Player.Vec_NowShotDestination = vector;
								if (isSkillClicked)
								{
									Chr_Player.SkillShot();
									isSkillClicked = false;
									Obj_SkillDisAble.SetActive(true);
									Obj_SkillEnable.SetActive(false);
								}
								else
								{
									Chr_Player.SetBattleState(Ctr_Chr.BattleState.atk);
								}
								isOneTouchShot = false;
							}
							else
							{
								Chr_Player.MoveEndChr_Joystick();
							}
						}
						idx_TouchMove = -1;
						isTouch = false;
						RectTrans_PanJoystick.position = VecJoystickDefault;
						RectTrans_Joystick.anchoredPosition = Vector2.zero;
					}
					else if (isTouch && !isOneTouchShot)
					{
						Vector2 vector2 = RectTransformUtility.WorldToScreenPoint(Camera.main, Camera.main.ScreenToWorldPoint(Input.GetTouch(i).position));
						Vector3 normalized = (new Vector3(vector2.x, vector2.y, 0f) - PosTouchOn).normalized;
						float num = Vector3.Distance(vector2, PosTouchOn);
						if (num < Radius_Joystick)
						{
							RectTrans_Joystick.position = PosTouchOn + normalized * num;
						}
						else
						{
							RectTrans_Joystick.position = PosTouchOn + normalized * Radius_Joystick;
						}
						Vector3 vector3 = RectTrans_Joystick.position - PosTouchOn;
						vector3.Normalize();
						float num2 = Mathf.Atan2(vector3.y, vector3.x) * 57.29578f;
						Chr_Player.MoveChr_Joystick(Quaternion.Euler(0f, 0f, num2 - 90f), _dt);
					}
				}
				else if (idx_TouchShot != -1 && Input.GetTouch(i).fingerId == idx_TouchShot && (Input.GetTouch(i).phase == TouchPhase.Ended || Input.GetTouch(i).phase == TouchPhase.Canceled))
				{
					Vector3 vector4 = Camera.main.ScreenToWorldPoint(Input.GetTouch(i).position);
					Chr_Player.SetLookAtFromVector(vector4);
					Chr_Player.Vec_NowShotDestination = vector4;
					if (isSkillClicked)
					{
						Chr_Player.SkillShot();
						isSkillClicked = false;
						Obj_SkillDisAble.SetActive(true);
						Obj_SkillEnable.SetActive(false);
					}
					else
					{
						Chr_Player.SetBattleState(Ctr_Chr.BattleState.atk);
					}
					idx_TouchShot = -1;
				}
			}
		}
		else
		{
			idx_TouchMove = (idx_TouchShot = -1);
		}
	}

	protected virtual void OneTouchShot_Invoke()
	{
		isOneTouchShot = false;
		RectTrans_PanJoystick.position = PosTouchOn;
		RectTrans_Joystick.anchoredPosition = Vector2.zero;
	}

	protected virtual void PlayerTargetingEnable_Invoke()
	{
		Vector3 zero = Vector3.zero;
		zero = ((!Application.isMobilePlatform) ? Camera.main.ScreenToWorldPoint(Input.mousePosition) : Camera.main.ScreenToWorldPoint(Input.GetTouch(1).position));
		Chr_Player.SetLookAtFromVector(zero);
		Chr_Player.SetPlayerTargetingVisible(true);
	}

	protected virtual void PlayerTargetingDisable_Invoke()
	{
		Chr_Player.SetPlayerTargetingVisible(false);
	}

	public virtual void ShowNoti_Reload()
	{
		AudioMgr.Instance.PlaySFX(snd_Reload);
		if (!Pan_Reload.activeSelf)
		{
			Pan_Reload.SetActive(true);
			Invoke("ReloadNoti_DisableInvoke", 1f);
		}
	}

	protected virtual void ReloadNoti_DisableInvoke()
	{
		Pan_Reload.SetActive(false);
	}

	protected virtual void GameTimeOver()
	{
		EndGame = true;
		AudioMgr.Instance.StopBGM();
		if (snd_GameOver != null)
		{
			AudioMgr.Instance.PlaySFX(snd_GameOver);
		}
		if (LeftgameTime > 0f)
		{
			GameEnd_LeftTime = LeftgameTime;
		}
		LeftgameTime = 0f;
		isTouch = false;
		RectTrans_PanJoystick.position = VecJoystickDefault;
		RectTrans_Joystick.anchoredPosition = Vector2.zero;
		Obj_PanRespawn.SetActive(false);
		Ani_Result.gameObject.SetActive(true);
	}

	public virtual void HitDamagePlayer()
	{
		Obj_ImgDamage.SetActive(true);
		Camera.main.DOKill();
		Camera.main.orthographicSize = SetOrthSize;
		if (Chr_Player.leftHp > 0f)
		{
			Camera.main.orthographicSize = SetOrthSize * 0.85f;
			Camera.main.DOOrthoSize(SetOrthSize, 0.2f).OnComplete(() =>
			{
				Camera.main.orthographicSize = SetOrthSize;
			});
		}
		else
		{
			Camera.main.orthographicSize = SetOrthSize * 0.7f;
			Camera.main.DOOrthoSize(SetOrthSize, 0.4f).OnComplete(() =>
			{
				Camera.main.orthographicSize = SetOrthSize;
			});
		}
	}

	public virtual void RespwanChr(Ctr_Chr _chr)
	{
		if (!(LeftgameTime <= 0f) && NowGameMode != GameMode.BR && (string.IsNullOrEmpty(_chr.UserGsn) || _chr.isPlayer))
		{
			Vector3 zero = Vector3.zero;
			zero = (ServerConnectMgr.Instance.isTeamA ? ((!List_Alliance.Contains(_chr)) ? Trans_SpawnPoint.GetChild(UnityEngine.Random.Range(0, 3) * 2 + 1).position : Trans_SpawnPoint.GetChild(UnityEngine.Random.Range(0, 3) * 2).position) : ((!List_Alliance.Contains(_chr)) ? Trans_SpawnPoint.GetChild(UnityEngine.Random.Range(0, 3) * 2).position : Trans_SpawnPoint.GetChild(UnityEngine.Random.Range(0, 3) * 2 + 1).position));
			_chr.Init_Chr(zero, _chr.DataChrInfo.lv_hp, _chr.DataChrInfo.lv_shot, _chr.DataChrInfo.lv_skill);
			if (!string.IsNullOrEmpty(_chr.UserGsn))
			{
				SIO_SendRespawn(_chr.UserGsn, zero);
			}
			if (string.IsNullOrEmpty(_chr.AiMasterGSN) && _chr.isPlayer)
			{
				Obj_PanRespawn.SetActive(false);
			}
		}
	}

	public virtual void DeadChr(Ctr_Chr _chr)
	{
		if (!(LeftgameTime <= 0f))
		{
			_chr.Cnt_Total_Death++;
			if (string.IsNullOrEmpty(_chr.AiMasterGSN) && _chr.isPlayer)
			{
				Sec_RemainAlive = 5;
				lbl_remainAlive.text = "5";
				InvokeRepeating("CountdownAlive_Invoke", 0.5f, 1f);
			}
		}
	}

	protected virtual void CountdownAlive_Invoke()
	{
		if (Obj_PanRespawn != null && Obj_PanRespawn.activeSelf && Sec_RemainAlive > 0)
		{
			Sec_RemainAlive--;
			lbl_remainAlive.text = string.Format("{0}", Sec_RemainAlive);
		}
		else
		{
			CancelInvoke("CountdownAlive_Invoke");
		}
	}

	public virtual void ComboKillNoti(int _cnt)
	{
		if (_cnt > 1)
		{
			CancelInvoke("ReActComboKillNoti_Invoke");
			CancelInvoke("DisableComboKillNoti_Invoke");
			AudioMgr.Instance.PlaySFX(snd_comboKill);
			if (_cnt == 2)
			{
				lbl_comboKill.text = "DOUBLE KILL !";
			}
			else if (_cnt == 3)
			{
				lbl_comboKill.text = "TRIPLE KILL !";
			}
			else if (_cnt == 4)
			{
				lbl_comboKill.text = "QUADRA KILL !";
			}
			else if (_cnt == 5)
			{
				lbl_comboKill.text = "PENTA KILL !";
				AudioMgr.Instance.PlaySFX(snd_comboBigKill);
			}
			else if (_cnt > 5)
			{
				lbl_comboKill.text = "LEGENDARY KILL !";
				AudioMgr.Instance.PlaySFX(snd_comboBigKill);
			}
			if (Pan_ComboNoti.activeSelf)
			{
				Pan_ComboNoti.SetActive(false);
				Invoke("ReActComboKillNoti_Invoke", 0.1f);
				Invoke("DisableComboKillNoti_Invoke", 3f);
			}
			else
			{
				Pan_ComboNoti.SetActive(true);
				Invoke("DisableComboKillNoti_Invoke", 3f);
			}
		}
	}

	protected void ReActComboKillNoti_Invoke()
	{
		Pan_ComboNoti.SetActive(true);
	}

	protected void DisableComboKillNoti_Invoke()
	{
		Pan_ComboNoti.SetActive(false);
	}

	public virtual void DeadNoti(Ctr_Chr _chr, string _killerNick = ".")
	{
		if (_chr.NowChrType != Ctr_Chr.ChrType.Character)
		{
			return;
		}
		if (string.IsNullOrEmpty(_killerNick))
		{
			_killerNick = ".";
		}
		else if (string.IsNullOrEmpty(FirstKill_GSN))
		{
			if (_killerNick.Equals(Chr_Player.nickName))
			{
				FirstKill_GSN = NetDataMgr.Instance.MyUserInfo_.gsn_;
			}
			else
			{
				for (int i = 0; i < List_Alliance.Count; i++)
				{
					if (!List_Alliance[i].nickName.Equals(_killerNick))
					{
						continue;
					}
					if (!string.IsNullOrEmpty(List_Alliance[i].UserGsn))
					{
						if (string.IsNullOrEmpty(List_Alliance[i].AiMasterGSN))
						{
							FirstKill_GSN = List_Alliance[i].UserGsn;
						}
						else
						{
							FirstKill_GSN = "0";
						}
					}
					else
					{
						FirstKill_GSN = "0";
					}
					break;
				}
				if (string.IsNullOrEmpty(FirstKill_GSN))
				{
					for (int j = 0; j < List_Enemy.Count; j++)
					{
						if (!List_Enemy[j].nickName.Equals(_killerNick))
						{
							continue;
						}
						if (!string.IsNullOrEmpty(List_Enemy[j].UserGsn))
						{
							if (string.IsNullOrEmpty(List_Enemy[j].AiMasterGSN))
							{
								FirstKill_GSN = List_Enemy[j].UserGsn;
							}
							else
							{
								FirstKill_GSN = "0";
							}
						}
						else
						{
							FirstKill_GSN = "0";
						}
						break;
					}
				}
			}
		}
		if (List_Alliance.Contains(_chr))
		{
			PanKillNoti.ShowKillNoti_Enemy(_killerNick, _chr.nickName);
		}
		else
		{
			PanKillNoti.ShowKillNoti_Allience(_killerNick, _chr.nickName);
		}
	}

	public virtual void DropChrDead(Ctr_Chr _chr, bool _sendSv = false)
	{
		if (NowGameMode == GameMode.BR || NowGameMode == GameMode.TDB)
		{
			if (_sendSv)
			{
				Cnt_DropPosion++;
				SIO_SendDead(_chr);
			}
			else
			{
				UpdateDropChrPosion(_chr);
			}
		}
		else
		{
			if (NowGameMode != GameMode.TJB)
			{
				return;
			}
			if (_sendSv)
			{
				SIO_SendDead(_chr);
			}
			else
			{
				if (_chr.Cnt_HasJam <= 0)
				{
					return;
				}
				List<Vector3> list = new List<Vector3>();
				for (int i = 0; i < _chr.Cnt_HasJam; i++)
				{
					Vector2 vector = new Vector2(worldLeftBottom.x, worldLeftBottom.y);
					Vector2 vector2 = new Vector2(worldRightTop.x, worldRightTop.y);
					if (_chr.transform.position.x < worldLeftBottom.x + 4f)
					{
						vector2.x = _chr.transform.position.x + 6f;
					}
					else if (_chr.transform.position.x > worldRightTop.x - 4f)
					{
						vector.x = _chr.transform.position.x - 6f;
					}
					else
					{
						vector.x = _chr.transform.position.x - 4f;
						vector2.x = _chr.transform.position.x + 4f;
					}
					if (_chr.transform.position.y < worldLeftBottom.y + 4f)
					{
						vector2.y = _chr.transform.position.y + 6f;
					}
					else if (_chr.transform.position.y > worldRightTop.y - 4f)
					{
						vector.y = _chr.transform.position.y - 6f;
					}
					else
					{
						vector.y = _chr.transform.position.y - 4f;
						vector2.y = _chr.transform.position.y + 4f;
					}
					Bounds destBounds = new Bounds(new Vector3(UnityEngine.Random.Range(vector.x, vector2.x), UnityEngine.Random.Range(vector.y, vector2.y)), Vector3.one);
					while (OverlapBoundsInWall(destBounds))
					{
						destBounds = new Bounds(new Vector3(UnityEngine.Random.Range(vector.x, vector2.x), UnityEngine.Random.Range(vector.y, vector2.y)), Vector3.one);
					}
					list.Add(destBounds.center);
				}
				UpdateDropChrJam(_chr, list);
			}
		}
	}

	public virtual void UpdateDropChrPosion(Ctr_Chr _chr)
	{
		if (_chr.NowChrType != Ctr_Chr.ChrType.Character && _chr.OwnerChr != null)
		{
			return;
		}
		_chr.completeDeadDrop = true;
		if (Pool_PosionChest != null) SpawnPotion(Cnt_DropPosion + 100, _chr.transform.position);
	}

	protected void SpawnPotion(int id, Vector2 position)
	{
		Ctr_Chest potion;
		if (Pool_PosionChest.childCount > 0)
		{
			potion = Pool_PosionChest.GetChild(0).GetComponent<Ctr_Chest>();
		}
		else
		{
			potion = UnityEngine.Object.Instantiate(prf_dropPosion).GetComponent<Ctr_Chest>();
		}
		if (!List_Chest.Contains(potion)) List_Chest.Add(potion);
		potion.NowChestType = Ctr_Chest.ChestType.posion_only;
		potion.idx_Chest = id;
		potion.transform.SetParent(Trans_NodeWorld);
		potion.InitChest(position);
	}

	public virtual void UpdateDropChrJam(Ctr_Chr _chr, List<Vector3> _listDrops)
	{
		_chr.UpdateHasJam(0);
		_chr.completeDeadDrop = true;
		if (_listDrops.Count == 0)
		{
			return;
		}
		for (int i = 0; i < _listDrops.Count; i++)
		{
			if (Pool_Jam.childCount == 0)
			{
				break;
			}
			Transform child = Pool_Jam.GetChild(0);
			child.SetParent(Trans_NodeWorld);
			child.position = _chr.transform.position;
			if (!string.IsNullOrEmpty(Chr_Player.UserGsn))
			{
				child.GetComponent<Ctr_Chest>().idx_Chest = (int)_listDrops[i].z;
			}
			child.GetComponent<Ctr_Chest>().InitChest();
			child.DOMove(new Vector3(_listDrops[i].x, _listDrops[i].y), 0.1f);
		}
	}

	public virtual void PoisonAddChr(Ctr_Chr _chr, Ctr_WaveBR _enterPoison)
	{
	}

	public virtual void PoisonRemoveChr(Ctr_Chr _chr, Ctr_WaveBR _enterPoison)
	{
	}

	public virtual bool OverlapPointInWall(Vector3 _destPos)
	{
		if (List_WallCollider2D.Count > 0)
		{
			for (int i = 0; i < List_WallCollider2D.Count; i++)
			{
				if (List_WallCollider2D[i].OverlapPoint(_destPos))
				{
					return true;
				}
			}
			return false;
		}
		return false;
	}

	public virtual bool OverlapBoundsInWall(Bounds _destBounds, bool _exceptHole = false)
	{
		var size = _destBounds.size;
		size.z = 10f;
		_destBounds.size = size;
		for (int i = walls.Count - 1; i >= 0; i--)
		{
			var wall = walls[i];
			if ((!_exceptHole || !wall.hole) && _destBounds.Intersects(wall.bounds)) return true;
		}
		return false;
	}

	public virtual void BtnClickSkill()
	{
		if (Chr_Player.NowState != Ctr_Chr.ChrState.dead && Chr_Player.NowTime_FullSkillBullet >= Chr_Player.DataChrInfo.chrInfo.Super_ReloadTime_)
		{
			if (Chr_Player.DataChrInfo.skill_shotInfo.ShotSpeed_ == 0f || Chr_Player.DataChrInfo.skill_shotInfo.ShotShape_ == 3)
			{
				Chr_Player.Vec_NowShotDestination = Chr_Player.transform.position;
				Chr_Player.SkillShot();
				isSkillClicked = false;
				Obj_SkillDisAble.SetActive(true);
				Obj_SkillEnable.SetActive(false);
			}
			else if (isSkillClicked)
			{
				isSkillClicked = false;
				Obj_SkillDisAble.SetActive(false);
				Obj_SkillEnable.SetActive(true);
			}
			else
			{
				isSkillClicked = true;
				Obj_SkillDisAble.SetActive(true);
				Obj_SkillEnable.SetActive(false);
			}
		}
		else
		{
			isSkillClicked = false;
			Obj_SkillDisAble.SetActive(true);
			Obj_SkillEnable.SetActive(false);
		}
	}

	public virtual void BtnClickReward()
	{
		CtrReward.ShowGameResult();
	}

	public virtual void BtnClickHome()
	{
		if (this is RoomGameMgr && GameResultJson != null && !PopupReview.Pending
			&& (NowGameMode == GameMode.BR || OurTeamResult == 1 || OurTeamResult == 2))
		{
			MaxGameAds.LeaveResult(() => SceneManager.LoadScene("OutGameTemp"));
			return;
		}
		SceneManager.LoadScene("OutGameTemp");
	}

	public virtual void PlaySFX_Hit(Ctr_Chr _chr)
	{
		if (Snd_hit != null && _chr.AudioPlayer != null && !MuteSFX)
		{
			_chr.AudioPlayer.PlayOneShot(Snd_hit);
		}
	}

	public virtual void PlaySFX_KillSuccess(Ctr_Chr _chr)
	{
		if (!(_chr.AudioPlayer == null))
		{
			if (_chr.isPlayer && string.IsNullOrEmpty(_chr.AiMasterGSN) && snd_dead != null)
			{
				AudioMgr.Instance.PlaySFX(snd_dead);
				GC.Collect();
			}
			else if (Snd_KillSuccess != null && !MuteSFX)
			{
				_chr.AudioPlayer.PlayOneShot(Snd_KillSuccess);
			}
		}
	}

	public virtual void PlaySFX_Recovery(Ctr_Chr _chr)
	{
		if (Snd_Recovery != null && _chr.AudioPlayer != null && !MuteSFX)
		{
			_chr.AudioPlayer.PlayOneShot(Snd_Recovery);
		}
	}

	public virtual void PlaySFX_GetItem(Ctr_Chr _chr)
	{
		if (Snd_GetItem != null && _chr.AudioPlayer != null && !MuteSFX)
		{
			_chr.AudioPlayer.PlayOneShot(Snd_GetItem);
		}
	}
}

public abstract partial class RoomGameMgr : InGameMgr
{
	protected DevPresenceSocket roomSocket;
	protected ServerConnectMgr devServer;
	protected double joinSent;
	protected double? clockOffset;
	protected double startAt;
	protected bool leaving;
	private bool reviewResultRecorded;

	protected void RecordReviewResult(bool won)
	{
		if (reviewResultRecorded) return;
		reviewResultRecorded = true;
		PopupReview.RecordMatch(won);
	}

	private readonly HashSet<string> sendingMoves = new HashSet<string>();
	private bool moveBatch;
	private bool sendingBatch;

	protected abstract void OnRoomDisconnected();

	protected bool ReadJoinClock(JSONObject data)
	{
		if (!long.TryParse(data.GetField("server_ms")?.str, out long serverMs)) return false;
		// Estimate the server clock at the midpoint of the JOIN round trip.
		clockOffset = serverMs / 1000d - (joinSent + Time.realtimeSinceStartupAsDouble) / 2;
		return true;
	}

	protected bool ReadRoomStart(JSONObject data)
	{
		var users = data.GetField("userlist");
		var duration = data.GetField("play_seconds");
		var map = data.GetField("map_idx");
		if (!clockOffset.HasValue || !long.TryParse(data.GetField("start_ms")?.str, out long startMs)
			|| map == null || !map.IsNumber || map.f != devServer.NowMapIdx
			|| users == null || !users.IsArray || users.Count != devServer.List_RoomUserGsn.Count
			|| data.GetField("master")?.str != NowBotMaster
			|| duration == null || !duration.IsNumber || duration.f <= 0) return false;
		for (int i = 0; i < users.Count; i++)
		{
			if (users[i].str != devServer.List_RoomUserGsn[i]) return false;
		}
		startAt = startMs / 1000d - clockOffset.Value;
		double now = Time.realtimeSinceStartupAsDouble;
		if (startAt > now + 5 || startAt + duration.f <= now) return false;
		SetGameTime = duration.f;
		moveBatch = data.GetField("move_batch")?.b == true;
		DevRoomEndTime = startAt + SetGameTime;
		StartMutiGame = true;
		Debug.Log($"Dev {NowGameMode} START: {devServer.NowRoomID}, map {devServer.NowMapIdx}, start {startMs}");
		return true;
	}

	protected async void SendRoomEvent(string name, JSONObject data)
	{
		string mover = name == "HIPASS" && data["tag"].str == "MOVE" ? data["gsn"].str : null;
		bool batch = name == "HIPASS" && data["tag"].str == "MOVE_BATCH";
		if (batch) sendingBatch = true;
		if (mover != null) sendingMoves.Add(mover);
		try
		{
			await roomSocket.EmitAsync(name, data);
		}
		catch (Exception error) when (error is WebSocketException || error is SocketIOException || error is OperationCanceledException)
		{
			Debug.LogWarning($"Dev {name} failed: {error.Message}");
			if (!leaving) OnRoomDisconnected();
		}
		finally
		{
			if (batch) sendingBatch = false;
			if (mover != null) sendingMoves.Remove(mover);
		}
	}
}

public abstract class TeamGameMgr : RoomGameMgr
{
	protected bool devFinished;

	protected bool TryShowDevResult(JSONObject data)
	{
		if (devServer.NowRoomID.StartsWith("friendly-", StringComparison.Ordinal))
		{
			var result = data.GetField("win");
			if (data.GetField("friendly")?.b != true || result == null || !result.IsNumber
				|| (result.f != 1 && result.f != 2 && result.f != 3)) return false;
			devFinished = true;
			EndGame = true;
			LeftgameTime = 0f;
			Obj_PanRespawn.SetActive(false);
			RecordReviewResult(result.f == 1);
			if (result.f == 1)
				SystemMsg.show_msg("Congratulations!\nYou won the match!", "Victory", MsgTy.kOK, BtnClickHome);
			else if (result.f == 2)
				SystemMsg.show_msg("Good effort!\nBetter luck next time!", "Defeat", MsgTy.kOK, BtnClickHome);
			else
				SystemMsg.show_msg("DRAW\nFriendly match - no rewards", MsgTy.kOK, BtnClickHome);
			return true;
		}
		var reward = data.GetField("reward");
		var outcome = data.GetField("win");
		string mvp = data.GetField("mvp")?.str;
		var hero = string.IsNullOrEmpty(mvp) ? null : GetCtrChr(mvp);
		if (reward?.GetField("result")?.str != "1" || outcome == null || !outcome.IsNumber
			|| outcome.f < 1 || outcome.f > 3 || outcome.f != (int)outcome.f
			|| hero == null || hero.NowChrType != Ctr_Chr.ChrType.Character) return false;

		devFinished = true;
		OurTeamResult = (int)outcome.f;
		Chr_MVP = hero;
		GameResultJson = reward;
		devServer.LastGameResult = OurTeamResult;
		RecordReviewResult(OurTeamResult == 1);
		Obj_ImgWarning.SetActive(false);
		Obj_ImgDamage.SetActive(false);
		base.GameTimeOver();
		Ani_Result.Play("ingame_result");
		return true;
	}
}

public abstract partial class RoomGameMgr
{
	private int devBotCount;
	protected string DevRosterStatus => devServer.AllowBotFill
		? $"{devServer.List_RoomUserGsn.Count - devBotCount}P + {devBotCount} bots" : "1v1";

	protected void ConfigureDevHero(Ctr_Chr hero)
	{
		bool isBot = hero.UserGsn.StartsWith("bot-", StringComparison.Ordinal);
		if (isBot) devBotCount++;
		hero.AiMasterGSN = isBot ? NowBotMaster : string.Empty;
		hero.AutoTargeting = isBot && NowBotMaster == devServer.UserGsn;
		hero.isPlayer = hero.AutoTargeting;
		if (!hero.AutoTargeting) return;
		List_MyBot.Add(hero);
		List_MyBotGSN.Add(hero.UserGsn);
	}

	protected bool ApplyBotHandoff(JSONObject data)
	{
		string master = data.GetField("master")?.str;
		var actors = data.GetField("actors");
		bool masterOnly = (NowGameMode == GameMode.BR || devServer.NowRoomID.StartsWith("friendly-", StringComparison.Ordinal))
			&& data.GetField("tag")?.str == "MASTER_CHANGED";
		bool validMaster = NowGameMode == GameMode.TJB && devServer.JamServerBots
			? master == "server" : devServer.List_RoomUserGsn.Contains(master);
		if (!devServer.AllowBotFill || !validMaster || actors == null || !actors.IsArray
			|| actors.Count != devBotCount + (masterOnly ? 0 : 1) || actors.Count >= devServer.List_RoomUserGsn.Count) return false;
		NowBotMaster = master;
		if (!TransferDevActors(actors, Ctr_Chr.ChrType.Character)) return false;
		if (NowGameMode == GameMode.TDB && !TransferDevActors(data.GetField("turrets"), Ctr_Chr.ChrType.Turret))
			return false;
		devBotCount = actors.Count;
		return true;
	}

	private bool TransferDevActors(JSONObject actors, Ctr_Chr.ChrType type)
	{
		if (actors == null || !actors.IsArray) return false;
		foreach (var entry in actors.list)
		{
			string id = entry?.GetField("gsn")?.str;
			var index = entry?.GetField("idx");
			if (string.IsNullOrEmpty(id) || index == null || !index.IsNumber || index.f < 0) return false;
			var bot = GetCtrChr(id);
			if (bot == null || bot == Chr_Player || id == NowBotMaster || bot.NowChrType != type) return false;
			bot.AiMasterGSN = NowBotMaster;
			if (NowBotMaster != devServer.UserGsn || List_MyBot.Contains(bot)) continue;
			if (NowGameMode == GameMode.BR)
			{
				if (bot.NowState == Ctr_Chr.ChrState.dead) continue;
				var x = entry.GetField("x");
				var y = entry.GetField("y");
				if (x == null || !x.IsNumber || y == null || !y.IsNumber) return false;
				bot.SetPositionFromServer(new Vector3(x.f, y.f, 1000f));
			}
			bot.TakeOverDevBot((int)index.f);
			List_MyBot.Add(bot);
			List_MyBotGSN.Add(id);
		}
		return true;
	}

	protected void StartDevMovement()
	{
		StartCoroutine(SendDevMovement());
	}

	public void ReportContact(Ctr_Chr actor, string target, int index, bool skill)
	{
		if (leaving || EndGame || !StartMutiGame) return;
		if (actor.NowState == Ctr_Chr.ChrState.dead
			&& (NowGameMode == GameMode.BR || !(skill && actor.DataChrInfo.skill_bulletInfo.BulletType_ == 5))) return;
		var data = new JSONObject();
		data.AddField("roomid", devServer.NowRoomID);
		data.AddField("tag", "HIT");
		data.AddField("actor", actor.UserGsn);
		data.AddField("gsn", target);
		data.AddField("idx", index);
		data.AddField("wID", skill ? 1 : 0);
		SendRoomEvent("HISYNC", data);
	}

	private IEnumerator SendDevMovement()
	{
		double nextSample = 0;
		var previous = new Dictionary<string, (bool moving, Vector3 position)>(8);
		while (!leaving && !EndGame)
		{
			yield return null;
			if (EndGame || leaving) yield break;
			if (sendingBatch) continue;
			double now = Time.realtimeSinceStartupAsDouble;
			bool sample = now >= nextSample;
			if (sample) nextSample = now + 0.05;
			JSONObject first = null;
			JSONObject moves = null;
			// Read the live roster so a bot handoff joins the next sample automatically.
			for (int i = -1; i < List_MyBot.Count; i++)
			{
				var actor = i < 0 ? Chr_Player : List_MyBot[i];
				if (actor == null || actor.NowChrType != Ctr_Chr.ChrType.Character) continue;
				string id = actor.UserGsn;
				if (actor.NowState == Ctr_Chr.ChrState.dead)
				{
					previous.Remove(id);
					continue;
				}
				if (sendingMoves.Contains(id)) continue;
				bool moving = actor.MoveDirection_Rotate != 1000f && actor.NowState == Ctr_Chr.ChrState.move;
				bool unchanged = previous.TryGetValue(id, out var last) && last.moving == moving;
				if (unchanged && !sample) continue;
				Vector3 position = actor.transform.position;
				if (unchanged && !moving && last.position == position) continue;
				previous[id] = (moving, position);
				position.z = moving ? actor.MoveDirection.eulerAngles.z : 1000f;
				var move = new JSONObject();
				move.AddField("gsn", id);
				move.AddField("cPos", RoomVector(position));
				if (!moveBatch) SendSingleMove(move);
				else if (first == null) first = move;
				else
				{
					if (moves == null)
					{
						moves = new JSONObject(JSONObject.Type.ARRAY);
						moves.Add(first);
					}
					moves.Add(move);
				}
			}
			if (moves == null)
			{
				if (first != null) SendSingleMove(first);
				continue;
			}
			var data = new JSONObject();
			data.AddField("tag", "MOVE_BATCH");
			data.AddField("moves", moves);
			data.AddField("roomid", devServer.NowRoomID);
			SendRoomEvent("HIPASS", data);
		}
	}

	private void SendSingleMove(JSONObject move)
	{
		move.AddField("tag", "MOVE");
		move.AddField("roomid", devServer.NowRoomID);
		SendRoomEvent("HIPASS", move);
	}

	protected override void SendFireEvent(JSONObject data)
	{
		if (devServer == null)
		{
			base.SendFireEvent(data);
			return;
		}
		if (leaving || !StartMutiGame || LeftgameTime <= 0f) return;
		data.AddField("roomid", devServer.NowRoomID);
		if (data["tag"].str == "FIRE" && data["wID"].f == 1)
		{
			var hero = GetCtrChr(data["gsn"].str);
			if (hero != null && hero.DataChrInfo.skill_bulletInfo.IsSummon_)
			{
				// Only the owner resolves overlaps. Relay the final placement, not the aim point.
				data.AddField("sender", devServer.UserGsn);
				SIO_HiPassCallback(new SocketIOEvent("HIPASS", data));
				data.SetField("dPos", RoomVector(hero.Vec_NowShotDestination));
				SendRoomEvent("HIPASS", data);
				return;
			}
		}
		SendRoomEvent("HIPASS", data);
		// The Dev relay excludes the sender. Apply the attack exactly once locally.
		if (data["tag"].str == "FIRE" && !leaving)
		{
			data.AddField("sender", devServer.UserGsn);
			SIO_HiPassCallback(new SocketIOEvent("HIPASS", data));
		}
	}

	protected bool TryApplyDevPotion(SocketIOEvent message)
	{
		var data = message.data;
		var id = data.GetField("objID");
		if (id == null || !id.IsNumber || id.f <= 0 || id.f != (int)id.f) return false;
		switch (data["tag"].str)
		{
			case "DROP_POTION":
				var x = data.GetField("x");
				var y = data.GetField("y");
				if (id.f <= 100 || x == null || !x.IsNumber || y == null || !y.IsNumber
					|| Pool_PosionChest == null || (Pool_PosionChest.childCount == 0 && prf_dropPosion == null)) return false;
				SpawnPotion((int)id.f, new Vector2(x.f, y.f));
				return true;
			case "POTION":
				var count = data.GetField("cCnt");
				var player = GetCtrChr(data.GetField("gsn")?.str ?? string.Empty);
				if (player == null || player.NowChrType != Ctr_Chr.ChrType.Character
					|| count == null || !count.IsNumber || count.f != player.Cnt_HasPotion + 1
					|| !List_Chest.Exists(c => c.idx_Chest == id.f)) return false;
				SIO_HiSyncCallback(message);
				return true;
			case "BOX_HP":
			case "BOX_RESPAWN":
			case "BOX_HIDE":
				var box = List_Chest.Find(c => c.NowChestType == Ctr_Chest.ChestType.neutral && c.idx_Chest == id.f);
				if (box == null) return false;
				if (data["tag"].str == "BOX_HIDE") box.UpdateChangeHide();
				else if (data["tag"].str == "BOX_RESPAWN") box.InitChest();
				else
				{
					var hp = data.GetField("hp");
					if (hp == null || !hp.IsNumber || hp.f < 0 || hp.f > box.SetHp) return false;
					box.UpdateChangeHp_FromServer(hp.f - box.leftHp);
				}
				return true;
			default:
				return false;
		}
	}

	protected void ApplyDevHealth(SocketIOEvent message)
	{
		var data = message.data;
		switch (data["tag"].str)
		{
			case "SPEED":
				SIO_HiSyncCallback(message);
				break;
			case "LIFE":
				var target = GetCtrChr(data["gsn"].str);
				if (target == null)
				{
					Debug.LogWarning("Dev health update for missing actor " + data["gsn"].str);
					return;
				}
				// Feed the existing damage, kill notification and HP bar logic an absolute correction.
				data.AddField("cLife", data["hp"].f - target.leftHp);
				SIO_HiSyncCallback(message);
				if (NowGameMode == GameMode.TJB && target.NowState == Ctr_Chr.ChrState.dead) target.UpdateHasJam(0);
				break;
			case "RESPAWN":
				var hero = GetCtrChr(data["gsn"].str);
				var info = hero.DataChrInfo;
				hero.Init_Chr(Trans_SpawnPoint.GetChild((int)data["spawn"].f).position, info.lv_hp, info.lv_shot, info.lv_skill);
				if (hero == Chr_Player)
				{
					CancelInvoke("CountdownAlive_Invoke");
					Obj_PanRespawn.SetActive(false);
				}
				break;
		}
	}
}
