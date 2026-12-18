using System;
using System.Collections;
using System.Collections.Generic;
using AppDefine;
using DG.Tweening;
using UnityEngine;

public class Ctr_Chr : MonoBehaviour
{
	public enum ChrState
	{
		idle = 0,
		move = 1,
		dead = 2
	}

	public enum BattleState
	{
		none = 0,
		targeting = 1,
		atk = 2
	}

	public enum ChrType
	{
		Character = 0,
		Turret = 1,
		OtherSelf = 2
	}

	[SerializeField]
	private string[] ChrStateAniName = new string[3] { "chr_idle", "chr_move", "chr_dead" };

	[SerializeField]
	private string[] ChrBattleAniName = new string[3] { "chr_idle", "chr_idle", "chr_atk" };

	[SerializeField]
	private Animator AnimatorChr;

	[SerializeField]
	private Collider2D Collider_Targeting;

	private Bounds Bounds_Targeting = default(Bounds);

	public Collider2D Collider_Body;

	public Transform TR_ChrSidePoint;

	public ChrType NowChrType;

	public ChrState NowState;

	public BattleState NowBattleState;

	[SerializeField]
	private GameObject Obj_ptcDeadAlliance;

	[SerializeField]
	private GameObject Obj_ptcDeadEnemy;

	[SerializeField]
	private GameObject Obj_ChrUi;

	[SerializeField]
	private GameObject Obj_TeamCircleAlliance;

	[SerializeField]
	private GameObject Obj_TeamCircleEnemy;

	[SerializeField]
	private GameObject Obj_effSpwan;

	[SerializeField]
	private Transform Trans_PoolBullet;

	[SerializeField]
	private Transform Trans_PoolSkillBullet;

	[SerializeField]
	private Transform Trans_leftHp;

	[SerializeField]
	private Transform Trans_leftBulletBar;

	[SerializeField]
	private Transform Trans_PoolDamageText;

	[SerializeField]
	private Transform Trans_PoolCureText;

	private List<Ctr_Bullet> List_ShotBullet = new List<Ctr_Bullet>();

	private List<Ctr_Bullet> List_SkillShotBullet = new List<Ctr_Bullet>();

	private List<Custom_TextMesh> List_DamageClbl = new List<Custom_TextMesh>();

	private List<Custom_TextMesh> List_CureClbl = new List<Custom_TextMesh>();

	public Transform Trans_Tageting;

	[SerializeField]
	private SpriteRenderer Renderer_HitRenderer;

	[SerializeField]
	private SpriteRenderer Renderer_HpBar;

	[SerializeField]
	private SpriteRenderer Renderer_leftBulletBar;

	private Sprite ammoSprite;
	private Vector2[] ammoVertices;
	private static readonly ushort[] AmmoTriangles = { 0, 1, 2, 0, 2, 3 };
	private bool showAmmo;

	public SpriteRenderer Renderer_flag;

	[SerializeField]
	private Texture2D texPlayerHp;

	[SerializeField]
	private Texture2D texAllienceHp;

	[SerializeField]
	private Texture2D texEnemyHp;

	[SerializeField]
	private Texture2D texBulletGauge;

	public Vector3 Vec_Destination = Vector3.zero;

	public Vector3 Vec_NowShotDestination = Vector3.zero;

	public Vector3 Vec_NowShotStartPos = Vector3.zero;

	public bool isPlayer;

	public bool isHide;

	public bool LockAtk;

	public bool AutoTargeting;

	public float NowTime_FullBullet = 2f;

	public float NowTime_FullSkillBullet;

	public float NowTime_RecoveryOnStart = 2f;

	private float SetTime_RecoveryOnStart = 6f;

	private float left_nextShot;

	private int left_AddAtk;

	private int left_AddSkillAtk;

	private float nowSetHp = 20f;

	[NonSerialized]
	public float leftHp = 20f;

	private float nowSpeedRate = 1f;
	private Coroutine aiPath;
	private bool escapingPoison;
	private Ctr_Chest soughtPotion;

	private Bounds BodyBounds = default(Bounds);

	[SerializeField]
	private Vector3 ChrBodyScale = Vector3.one;

	private bool isHitScaleAct;

	[SerializeField]
	private Custom_TextMesh lbl_Nick;

	[SerializeField]
	private Custom_TextMesh lbl_leftHp;

	[SerializeField]
	private Custom_TextMesh lbl_cntPotion;

	[SerializeField]
	private Custom_TextMesh lbl_cntJam;

	[SerializeField]
	private Sprite sprite_TrBottomA;

	[SerializeField]
	private Sprite sprite_TrTopA;

	[SerializeField]
	private Sprite sprite_TrBottomE;

	[SerializeField]
	private Sprite sprite_TrTopE;

	[SerializeField]
	private SpriteRenderer Render_TurretBottom;

	[SerializeField]
	private SpriteRenderer Render_TurretTop;

	public string ChrID = "C";

	public UserChrInfo DataChrInfo;

	public Quaternion MoveDirection = Quaternion.Euler(0f, 0f, 0f);

	public float MoveDirection_Rotate = 1000f;

	public float lastSendMoveDirection_Rotate = 1000f;

	private RemoteMotion remoteMotion;

	public Ctr_Chest TargetChest;

	public Ctr_Chr TargetChr;

	public Ctr_Chr OwnerChr;

	private int Cnt_TotalSummon;

	private int Cnt_TotalBulletShot;

	public string UserGsn = string.Empty;

	public string nickName = string.Empty;

	public string AiMasterGSN = string.Empty;

	public int Cnt_HasPotion;

	public int Cnt_HasJam;

	public int Cnt_Total_GetJam;

	public bool completeDeadDrop;

	private bool isLoadComplete;
	public bool IsLoadComplete => isLoadComplete;

	public AudioSource AudioPlayer;

	[SerializeField]
	private AudioClip snd_hit;

	[SerializeField]
	private AudioClip snd_dead;

	[SerializeField]
	private AudioClip snd_spawn;

	public int Cnt_Total_Kill;

	public int Cnt_Total_KillTurret;

	public int Cnt_Total_Death;

	public int Cnt_Total_GetPotion;

	public int Cnt_Total_FireShot;

	public int Cnt_Total_FireSkill;

	public int Cnt_ComboKill;

	public float Dmg_Total_Tower;

	public int Idx_Turret = -1;

	private float CustomAtkRate = 1f;

	private float CustomHpRate = 1f;

	private float CustomHpValue;

	private float CustomShotSpeedRate = 1f;

	public bool smartBot;

	private RaycastHit2D[] ai_hitWallRays = new RaycastHit2D[2];

	private ContactFilter2D ai_hitWallFilter = default(ContactFilter2D);

	private readonly List<Vector3> List_AiPath = new List<Vector3>(10);
	private readonly int[] pathDirections = new int[4];
	private float retryPathAt;

	private Bounds CheckFindPathBounds = default(Bounds);

	private Vector3[] ckOrder = new Vector3[4]
	{
		Vector3.up,
		Vector3.down,
		Vector3.right,
		Vector3.left
	};

	private List<Ctr_Grass> List_HidingGrass = new List<Ctr_Grass>();

	private List<Ctr_Grass> List_SawGrass = new List<Ctr_Grass>();

	private float Chest_noneTarget_Dist = 3f;

	private float BR_noneTarget_Dist = 4f;

	public Transform Trans_NodeSummon
	{
		get
		{
			return Trans_PoolSkillBullet;
		}
	}

	private Texture2D NowTexHp
	{
		get
		{
			if (NowChrType == ChrType.Turret && OwnerChr != null)
			{
				string local = ServerConnectMgr.Instance.UserGsn;
				if (string.IsNullOrEmpty(local) ? OwnerChr.isPlayer : OwnerChr.UserGsn == local) return texPlayerHp;
			}
			if (string.IsNullOrEmpty(AiMasterGSN) && isPlayer)
			{
				return texPlayerHp;
			}
			if (InGameMgr.Instance.List_Alliance.Contains(this))
			{
				return texAllienceHp;
			}
			return texEnemyHp;
		}
	}

	public float MaxHp
	{
		get
		{
			return nowSetHp + (float)Cnt_HasPotion * 200f;
		}
	}

	public float NowSpeed
	{
		get
		{
			return DataChrInfo.chrInfo.Speed_ * nowSpeedRate;
		}
	}

	private Color32 NowNickColor
	{
		get
		{
			if (string.IsNullOrEmpty(AiMasterGSN) && isPlayer)
			{
				return new Color32(69, 244, 0, byte.MaxValue);
			}
			if (InGameMgr.Instance.List_Alliance.Contains(this))
			{
				return new Color32(119, 211, byte.MaxValue, byte.MaxValue);
			}
			return new Color32(byte.MaxValue, 149, 170, byte.MaxValue);
		}
	}

	public float LookAngle
	{
		get
		{
			return Collider_Body.transform.rotation.eulerAngles.z;
		}
	}

	private IEnumerator Start()
	{
		AudioPlayer = GetComponent<AudioSource>();
		while (DataChrInfo == null)
		{
			yield return null;
			if (ChrID.Substring(0, 1).Equals("T"))
			{
				SpwanSummon(base.transform.position, 0, null);
				yield return null;
			}
		}
		if (Trans_PoolBullet.childCount > 0)
		{
			for (int i = 0; i < Trans_PoolBullet.childCount; i++)
			{
				Ctr_Bullet component = Trans_PoolBullet.GetChild(i).GetComponent<Ctr_Bullet>();
				if (component != null)
				{
					List_ShotBullet.Add(component);
					component.Trans_BulletPool = Trans_PoolBullet;
					component.Owner_Chr = this;
					component.DataShotInfo = DataChrInfo.shotInfo;
					component.DataBulletInfo = DataChrInfo.bulletInfo;
					component.isSkillBullet = false;
					component.NowCustomAtkRate = CustomAtkRate;
				}
			}
		}
		else
		{
			int maxCnt = 6;
			if (DataChrInfo.shotInfo.ShotType_ > 0)
			{
				maxCnt = 25;
			}
			for (int j = 0; j < maxCnt; j++)
			{
				GameObject nowBulletObj = UnityEngine.Object.Instantiate(Resources.Load(string.Format("prefab/bullet/bullet_{0}", ChrID))) as GameObject;
				nowBulletObj.transform.SetParent(Trans_PoolBullet, false);
				yield return null;
				Ctr_Bullet nowBullet = nowBulletObj.GetComponent<Ctr_Bullet>();
				if (nowBullet != null)
				{
					List_ShotBullet.Add(nowBullet);
					nowBullet.Trans_BulletPool = Trans_PoolBullet;
					nowBullet.Owner_Chr = this;
					nowBullet.DataShotInfo = DataChrInfo.shotInfo;
					nowBullet.DataBulletInfo = DataChrInfo.bulletInfo;
					nowBullet.isSkillBullet = false;
					nowBullet.NowCustomAtkRate = CustomAtkRate;
				}
			}
		}
		if (NowChrType == ChrType.Character && !DataChrInfo.skill_bulletInfo.IsSummon_)
		{
			if (Trans_PoolSkillBullet.childCount > 0)
			{
				for (int k = 0; k < Trans_PoolSkillBullet.childCount; k++)
				{
					Ctr_Bullet component2 = Trans_PoolSkillBullet.GetChild(k).GetComponent<Ctr_Bullet>();
					if (component2 != null)
					{
						List_SkillShotBullet.Add(component2);
						component2.Trans_BulletPool = Trans_PoolSkillBullet;
						component2.Owner_Chr = this;
						component2.DataShotInfo = DataChrInfo.skill_shotInfo;
						component2.DataBulletInfo = DataChrInfo.skill_bulletInfo;
						component2.isSkillBullet = true;
						component2.NowCustomAtkRate = CustomAtkRate;
					}
				}
			}
			else
			{
				int maxCnt2 = 3;
				if (DataChrInfo.skill_shotInfo.ShotType_ > 0)
				{
					maxCnt2 = 15;
				}
				for (int l = 0; l < maxCnt2; l++)
				{
					GameObject nowBulletObj2 = UnityEngine.Object.Instantiate(Resources.Load(string.Format("prefab/bullet/skillbullet_{0}", ChrID))) as GameObject;
					nowBulletObj2.transform.SetParent(Trans_PoolSkillBullet, false);
					yield return null;
					Ctr_Bullet nowBullet2 = nowBulletObj2.GetComponent<Ctr_Bullet>();
					if (nowBullet2 != null)
					{
						List_SkillShotBullet.Add(nowBullet2);
						nowBullet2.Trans_BulletPool = Trans_PoolSkillBullet;
						nowBullet2.Owner_Chr = this;
						nowBullet2.DataShotInfo = DataChrInfo.skill_shotInfo;
						nowBullet2.DataBulletInfo = DataChrInfo.skill_bulletInfo;
						nowBullet2.isSkillBullet = true;
						nowBullet2.NowCustomAtkRate = CustomAtkRate;
					}
				}
			}
		}
		for (int m = 0; m < Trans_PoolDamageText.childCount; m++)
		{
			Custom_TextMesh component3 = Trans_PoolDamageText.GetChild(m).GetComponent<Custom_TextMesh>();
			if (component3 != null)
			{
				component3.gameObject.SetActive(false);
				List_DamageClbl.Add(component3);
			}
		}
		for (int n = 0; n < Trans_PoolCureText.childCount; n++)
		{
			Custom_TextMesh component4 = Trans_PoolCureText.GetChild(n).GetComponent<Custom_TextMesh>();
			if (component4 != null)
			{
				component4.gameObject.SetActive(false);
				List_CureClbl.Add(component4);
			}
		}
		Trans_Tageting.localScale = new Vector3(1f, DataChrInfo.shotInfo.ShotRange_, 1f);
		if (Collider_Targeting == null)
		{
			Collider_Targeting = GetComponent<Collider2D>();
		}
		Bounds_Targeting.size = new Vector3(Collider_Targeting.bounds.size.x, Collider_Targeting.bounds.size.y, 10f);
		BodyBounds = new Bounds(Collider_Body.bounds.center, Collider_Body.bounds.size);
		NowTime_FullSkillBullet = 0f;
		NowTime_FullBullet = DataChrInfo.chrInfo.Primary_ReloadTime_;
		yield return null;
		if (AudioPlayer != null && snd_spawn != null && !InGameMgr.Instance.MuteSFX)
		{
			AudioPlayer.PlayOneShot(snd_spawn);
		}
		if (NowChrType == ChrType.Character && (NetDataMgr.Instance.MyUserInfo_.level_ > 4 || DataChrInfo.lv_hp > 3 || DataChrInfo.chrInfo.Tier_ > 1))
		{
			smartBot = true;
		}
		if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TJB)
		{
			Chest_noneTarget_Dist = 12f;
		}
		else if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TDB)
		{
			Chest_noneTarget_Dist = 6f;
		}
		else if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.BR)
		{
			Chest_noneTarget_Dist = 3f;
		}
		if (NetDataMgr.Instance.MyUserInfo_.level_ < JsonTableMgr.inst_.common_.GetBeginner_Level(0))
		{
			BR_noneTarget_Dist = 20f;
		}
		else
		{
			BR_noneTarget_Dist = 4f;
		}
		ai_hitWallFilter.useLayerMask = true;
		ai_hitWallFilter.SetLayerMask(LayerMask.GetMask("Ground"));
		ai_hitWallFilter.useTriggers = true;
		ai_hitWallFilter.useDepth = false;
		isLoadComplete = true;
	}

	private void OnEnable()
	{
		if (NowState == ChrState.idle)
		{
			SetAnimaton(ChrStateAniName[0]);
		}
	}

	public void SpwanSummon(Vector2 _StartPos, int _chrLv, Ctr_Chr _ownerChr)
	{
		OwnerChr = _ownerChr;
		if (OwnerChr != null && ServerConnectMgr.Instance.DevRoomActive)
		{
			CancelInvoke(nameof(RespwanChr_Invoke));
			RetireBullets(List_ShotBullet);
			DataChrInfo = TableDataMgr.Instance.GetChrInfo_By_ID_LV(ChrID, 0, _chrLv, 0);
			Cnt_TotalBulletShot = 0;
			left_nextShot = 0f;
		}
		Init_Chr(_StartPos, 0, _chrLv, 0);
		if (OwnerChr != null)
		{
			base.transform.localScale = OwnerChr.transform.localScale;
		}
		AutoTargeting = true;
		if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TDB && _ownerChr != null)
		{
			if (InGameMgr.Instance.List_Alliance.Contains(this))
			{
				TargetChest = InGameMgr_TDB.Instance_.TowerEnemy;
			}
			else
			{
				TargetChest = InGameMgr_TDB.Instance_.TowerAlliance;
			}
		}
	}

	private static void RetireBullets(List<Ctr_Bullet> bullets)
	{
		foreach (var bullet in bullets)
		{
			if (bullet.transform.parent == bullet.Trans_BulletPool) continue;
			bullet.transform.DOKill();
			bullet.EndHitBullet_Invoke();
		}
	}

	public void Init_Chr(Vector2 _StartPos, int _hpLv, int _prLv, int _skLv)
	{
		if (DataChrInfo == null)
		{
			DataChrInfo = TableDataMgr.Instance.GetChrInfo_By_ID_LV(ChrID, _hpLv, _prLv, _skLv);
		}
		Obj_ptcDeadAlliance.SetActive(false);
		Obj_ptcDeadEnemy.SetActive(false);
		remoteMotion?.Clear();
		retryPathAt = 0f;
		base.transform.position = new Vector3(_StartPos.x, _StartPos.y, _StartPos.y * 0.01f);
		Collider_Body.transform.localScale = ChrBodyScale;
		MoveDirection = Quaternion.Euler(0f, 0f, 0f);
		MoveDirection_Rotate = 1000f;
		nowSpeedRate = 1f;
		isHide = false;
		LockAtk = false;
		isHitScaleAct = false;
		TargetChr = null;
		NowTime_FullBullet = DataChrInfo.chrInfo.Primary_ReloadTime_;
		NowTime_RecoveryOnStart = SetTime_RecoveryOnStart;
		UpdateHasPotion(0);
		UpdateHasJam(0);
		completeDeadDrop = false;
		if (CustomHpRate != 1f)
		{
			nowSetHp = DataChrInfo.nowFullHP * CustomHpRate;
		}
		else if (CustomHpValue > 0f)
		{
			nowSetHp = CustomHpValue;
		}
		else
		{
			nowSetHp = DataChrInfo.nowFullHP;
		}
		leftHp = MaxHp;
		lbl_leftHp.text = string.Format("{0:F0}", leftHp);
		Trans_leftHp.localScale = Vector3.one;
		SetPlayerTargetingVisible(false);
		Cnt_ComboKill = 0;
		NowState = ChrState.idle;
		NowBattleState = BattleState.none;
		SetAnimaton(ChrStateAniName[0]);
		if (InGameMgr.Instance.List_Enemy.Contains(this))
		{
			Obj_TeamCircleAlliance.SetActive(false);
			Obj_TeamCircleEnemy.SetActive(true);
		}
		else
		{
			Obj_TeamCircleAlliance.SetActive(true);
			Obj_TeamCircleEnemy.SetActive(false);
		}
		Renderer_HpBar.sprite = InGameMgr.Instance.GaugeSprite(NowTexHp);
		showAmmo = string.IsNullOrEmpty(AiMasterGSN) && isPlayer;
		if (showAmmo)
		{
			if (ammoSprite == null)
			{
				ammoSprite = Sprite.Create(texBulletGauge, new Rect(0f, 0f, texBulletGauge.width, texBulletGauge.height),
					new Vector2(0f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
				ammoVertices = new[] { Vector2.zero, new Vector2(0f, texBulletGauge.height),
					new Vector2(texBulletGauge.width, texBulletGauge.height), new Vector2(texBulletGauge.width, 0f) };
			}
			Renderer_leftBulletBar.drawMode = SpriteDrawMode.Simple;
			Renderer_leftBulletBar.sprite = ammoSprite;
			SetAmmoFill(1f);
		}
		lbl_Nick.color = NowNickColor;
		Trans_leftBulletBar.parent.gameObject.SetActive(showAmmo);
		if (Obj_effSpwan != null)
		{
			Obj_effSpwan.SetActive(true);
			if (NowChrType == ChrType.Character)
			{
				Invoke("DisableShield", 5f);
			}
		}
		if (isLoadComplete && AudioPlayer != null && snd_spawn != null && !InGameMgr.Instance.MuteSFX)
		{
			AudioPlayer.PlayOneShot(snd_spawn);
		}
		List_SawGrass.Clear();
		List_HidingGrass.Clear();
	}

	public void SetCustomHp(float _setHp, bool _isRateValue = false)
	{
		if (_isRateValue)
		{
			CustomHpRate = _setHp;
			nowSetHp *= _setHp;
		}
		else
		{
			CustomHpValue = _setHp;
			nowSetHp = _setHp;
		}
		leftHp = MaxHp;
		lbl_leftHp.text = string.Format("{0:F0}", leftHp);
	}

	public void SetCustomAtkRate(float _atkRate)
	{
		CustomAtkRate = _atkRate;
		if (List_ShotBullet.Count > 0)
		{
			for (int i = 0; i < List_ShotBullet.Count; i++)
			{
				List_ShotBullet[i].NowCustomAtkRate = CustomAtkRate;
			}
		}
		if (List_SkillShotBullet.Count > 0)
		{
			for (int j = 0; j < List_SkillShotBullet.Count; j++)
			{
				List_SkillShotBullet[j].NowCustomAtkRate = CustomAtkRate;
			}
		}
	}

	public void SetCustomShotSpeedRate(float _speedRate)
	{
		if (_speedRate > 0f)
		{
			CustomShotSpeedRate = _speedRate;
		}
	}

	private void DisableShield()
	{
		Obj_effSpwan.SetActive(false);
	}

	public void ChangeLockAtk_N_Ani(bool _lock)
	{
		LockAtk = _lock;
		if (AnimatorChr.gameObject.activeSelf == _lock)
		{
			AnimatorChr.gameObject.SetActive(!_lock);
			if (AnimatorChr.gameObject.activeSelf && NowState != ChrState.dead)
			{
				SetAnimaton(ChrStateAniName[(int)NowState]);
			}
		}
	}

	public void SetTeam(bool _isAlliance)
	{
		if (!_isAlliance)
		{
			Obj_TeamCircleAlliance.SetActive(false);
			Obj_TeamCircleEnemy.SetActive(true);
			if (NowChrType == ChrType.Turret)
			{
				if (Render_TurretBottom != null && sprite_TrBottomE != null)
				{
					Render_TurretBottom.sprite = sprite_TrBottomE;
				}
				if (Render_TurretTop != null && sprite_TrTopE != null)
				{
					Render_TurretTop.sprite = sprite_TrTopE;
				}
			}
		}
		else
		{
			Obj_TeamCircleAlliance.SetActive(true);
			Obj_TeamCircleEnemy.SetActive(false);
			if (NowChrType == ChrType.Turret)
			{
				if (Render_TurretBottom != null && sprite_TrBottomA != null)
				{
					Render_TurretBottom.sprite = sprite_TrBottomA;
				}
				if (Render_TurretTop != null && sprite_TrTopA != null)
				{
					Render_TurretTop.sprite = sprite_TrTopA;
				}
			}
		}
		Renderer_HpBar.sprite = InGameMgr.Instance.GaugeSprite(NowTexHp);
		lbl_Nick.color = NowNickColor;
	}

	public void SetNickName(string _nick, string _country = "g9")
	{
		nickName = _nick;
		if (nickName.Length > 12)
		{
			lbl_Nick.text = nickName.Substring(0, 12);
		}
		else
		{
			lbl_Nick.text = nickName;
		}
		if (!(Renderer_flag != null))
		{
			return;
		}
		string flag = _country?.Length == 2 ? _country.ToLowerInvariant() : "g9";
		var sprite = Resources.Load<Sprite>("img_national_flag/" + flag);
		Renderer_flag.sprite = sprite != null ? sprite : Resources.Load<Sprite>("img_national_flag/g9");
		Renderer_flag.transform.localPosition = new Vector3(0f - (lbl_Nick.TextRender.bounds.extents.x * 10f + 3f), 0f, 0f);
	}

	private void OnDestroy()
	{
		if (ammoSprite != null) Destroy(ammoSprite);
	}

	private void SetAmmoFill(float fraction)
	{
		// Crop only the right edge in sprite pixels, preserving height and divider positions.
		float width = Mathf.Clamp01(fraction) * texBulletGauge.width;
		Renderer_leftBulletBar.enabled = width > 0f;
		if (width <= 0f || ammoVertices[2].x == width) return;
		ammoVertices[2].x = ammoVertices[3].x = width;
		ammoSprite.OverrideGeometry(ammoVertices, AmmoTriangles);
	}

	private void FixedUpdate()
	{
		if (InGameMgr.Instance == null || !isLoadComplete || NowState == ChrState.dead || InGameMgr.Instance.LeftgameTime <= 0f)
		{
			return;
		}
		float deltaTime = Time.deltaTime;
		if (!isHitScaleAct && !Collider_Body.transform.localScale.Equals(ChrBodyScale))
		{
			Collider_Body.transform.localScale = ChrBodyScale;
		}
		var actorTransform = transform;
		Vector3 current = actorTransform.position;
		Vector3 position = current;
		if (remoteMotion != null && remoteMotion.Active)
		{
			bool moving = MoveDirection_Rotate != 1000f && NowState == ChrState.move;
			position = remoteMotion.Sample(Time.realtimeSinceStartupAsDouble, deltaTime,
				current, NowSpeed, moving ? MoveDirection * Vector3.up : Vector3.zero);
		}
		else if (!string.IsNullOrEmpty(UserGsn) && MoveDirection_Rotate != 1000f && NowState == ChrState.move
			&& (string.IsNullOrEmpty(AiMasterGSN) || AiMasterGSN != ServerConnectMgr.Instance.UserGsn))
		{
			MoveChr_Direction(deltaTime);
			position = current = actorTransform.position;
		}
		position.x = Mathf.Clamp(position.x, InGameMgr.Instance.worldLeftBottom.x, InGameMgr.Instance.worldRightTop.x);
		position.y = Mathf.Clamp(position.y, InGameMgr.Instance.worldLeftBottom.y, InGameMgr.Instance.worldRightTop.y);
		position.z = position.y * 0.01f;
		if (!current.Equals(position)) actorTransform.position = position;
		isHide = CheckHidingState();
		if (InGameMgr.Instance.List_Enemy.Contains(this))
		{
			bool visible = !isHide;
			if (isHide && InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.BR)
			{
				if (InGameMgr.Instance.Chr_Player == null)
				{
					visible = Obj_ChrUi.activeSelf;
				}
				else
				{
					visible = FoundHideGrass(InGameMgr.Instance.Chr_Player.List_SawGrass);
				}
			}
			if (Obj_ChrUi.activeSelf != visible) Obj_ChrUi.SetActive(visible);
		}
		if (NowBattleState == BattleState.atk && AnimatorChr.gameObject.activeSelf && !AnimatorChr.GetCurrentAnimatorStateInfo(0).IsName(ChrBattleAniName[2]))
		{
			NowBattleState = BattleState.none;
			SetAnimaton(ChrStateAniName[(int)NowState]);
		}
		if (NowChrType == ChrType.Character || NowChrType == ChrType.OtherSelf)
		{
			if (NowTime_FullBullet < DataChrInfo.chrInfo.Primary_ReloadTime_)
			{
				NowTime_FullBullet += deltaTime;
				if (NowTime_FullBullet > DataChrInfo.chrInfo.Primary_ReloadTime_)
				{
					NowTime_FullBullet = DataChrInfo.chrInfo.Primary_ReloadTime_;
				}
				if (showAmmo) SetAmmoFill(NowTime_FullBullet / DataChrInfo.chrInfo.Primary_ReloadTime_);
			}
			if (NowTime_FullSkillBullet < DataChrInfo.chrInfo.Super_ReloadTime_)
			{
				NowTime_FullSkillBullet += deltaTime;
				if (NowTime_FullSkillBullet > DataChrInfo.chrInfo.Super_ReloadTime_)
				{
					NowTime_FullSkillBullet = DataChrInfo.chrInfo.Super_ReloadTime_;
				}
			}
			if ((isPlayer || AutoTargeting) && leftHp < MaxHp && NowTime_RecoveryOnStart < SetTime_RecoveryOnStart)
			{
				NowTime_RecoveryOnStart += deltaTime;
				if (NowTime_RecoveryOnStart > SetTime_RecoveryOnStart)
				{
					NowTime_RecoveryOnStart = SetTime_RecoveryOnStart;
					RecoveryFromTime();
				}
			}
		}
		if (left_nextShot > 0f)
		{
			left_nextShot -= deltaTime;
		}
		if (AutoTargeting)
		{
			if (string.IsNullOrEmpty(UserGsn))
			{
				AutoPlay(deltaTime);
			}
			else if (!string.IsNullOrEmpty(AiMasterGSN) && isPlayer)
			{
				AutoPlay(deltaTime);
			}
			else if (NowChrType != ChrType.Character && OwnerChr != null && OwnerChr.isPlayer)
			{
				AutoPlay(deltaTime);
			}
		}
	}

	public void SuccessHitBonus()
	{
		if (NowTime_FullSkillBullet < DataChrInfo.chrInfo.Super_ReloadTime_)
		{
			NowTime_FullSkillBullet += DataChrInfo.chrInfo.Super_ReloadTime_ * 0.2f;
			if (NowTime_FullSkillBullet > DataChrInfo.chrInfo.Super_ReloadTime_)
			{
				NowTime_FullSkillBullet = DataChrInfo.chrInfo.Super_ReloadTime_;
			}
		}
	}

	public void SetBattleState(BattleState _setState)
	{
		NowBattleState = _setState;
		if (NowBattleState == BattleState.atk)
		{
			NormalShot();
		}
	}

	public void SetPlayerTargetingVisible(bool _visible)
	{
		Trans_Tageting.gameObject.SetActive(_visible);
	}

	public void SetAnimaton(string _aniName)
	{
		if (AnimatorChr.gameObject.activeSelf)
		{
			AnimatorChr.Play(_aniName);
		}
	}

	public void SetChrState(ChrState _setState)
	{
		if (NowState == ChrState.dead || NowState == _setState)
		{
			return;
		}
		NowState = _setState;
		if (NowState == ChrState.dead)
		{
			remoteMotion?.Clear();
			CancelInvoke();
			base.transform.DOKill();
			if (ServerConnectMgr.Instance.DevRoomActive && InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.BR)
			{
				RetireBullets(List_ShotBullet);
				RetireBullets(List_SkillShotBullet);
			}
			if (!AnimatorChr.gameObject.activeSelf)
			{
				LockAtk = false;
				AnimatorChr.gameObject.SetActive(true);
				if (DataChrInfo.bulletInfo.BulletType_ == 3 || DataChrInfo.bulletInfo.BulletType_ == 4)
				{
					for (int i = 0; i < List_ShotBullet.Count; i++)
					{
						if (!List_ShotBullet[i].transform.parent.Equals(Trans_PoolBullet))
						{
							List_ShotBullet[i].EndHitBullet_Invoke();
						}
					}
				}
				if (DataChrInfo.skill_bulletInfo.BulletType_ == 3 || DataChrInfo.skill_bulletInfo.BulletType_ == 4)
				{
					for (int j = 0; j < List_SkillShotBullet.Count; j++)
					{
						if (!List_SkillShotBullet[j].transform.parent.Equals(Trans_PoolSkillBullet))
						{
							List_SkillShotBullet[j].EndHitBullet_Invoke();
						}
					}
				}
			}
			SetAnimaton(ChrStateAniName[(int)_setState]);
			if (InGameMgr.Instance.List_Alliance.Contains(this))
			{
				Obj_ptcDeadAlliance.SetActive(true);
			}
			else
			{
				Obj_ptcDeadEnemy.SetActive(true);
			}
			Trans_Tageting.gameObject.SetActive(false);
			TargetChr = null;
			TargetChest = null;
			NowBattleState = BattleState.none;
			Obj_TeamCircleAlliance.SetActive(false);
			Obj_TeamCircleEnemy.SetActive(false);
			List_SawGrass.Clear();
			List_HidingGrass.Clear();
			Cnt_ComboKill = 0;
			CancelInvoke("ReturnMoveSpeed_Invoke");
			if (aiPath != null) StopCoroutine(aiPath);
			InGameMgr.Instance.DeadChr(this);
			lbl_cntJam.text = string.Empty;
			lbl_cntJam.gameObject.SetActive(false);
			lbl_cntPotion.text = string.Empty;
			lbl_cntPotion.gameObject.SetActive(false);
			if (NowChrType != ChrType.Character || InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.BR)
			{
				Invoke("RespwanChr_Invoke", 2f);
			}
			else if (!ServerConnectMgr.Instance.DevRoomActive)
			{
				Invoke("RespwanChr_Invoke", 5f);
			}
		}
		else if (NowBattleState != BattleState.atk)
		{
			SetAnimaton(ChrStateAniName[(int)_setState]);
		}
	}

	public void HitDamage(float _atkPower, Ctr_Chr _shotChr, bool _isPlayerShot = false)
	{
		if (Obj_effSpwan.activeSelf && NowChrType == ChrType.Character)
		{
			return;
		}
		if (!string.IsNullOrEmpty(UserGsn))
		{
			if (!_isPlayerShot)
			{
				return;
			}
			if (_shotChr == null)
			{
				InGameMgr.Instance.SIO_SendLife(0f - _atkPower, UserGsn, string.Empty);
			}
			else if (_shotChr.NowChrType == ChrType.Turret)
			{
				if (_shotChr.OwnerChr != null)
				{
					InGameMgr.Instance.SIO_SendLife(0f - _atkPower, UserGsn, _shotChr.OwnerChr.UserGsn);
				}
				else
				{
					InGameMgr.Instance.SIO_SendLife(0f - _atkPower, UserGsn, string.Empty);
				}
			}
			else
			{
				InGameMgr.Instance.SIO_SendLife(0f - _atkPower, UserGsn, _shotChr.UserGsn);
			}
			return;
		}
		UpdateHitDamage(_atkPower);
		if (!(leftHp <= 0f))
		{
			return;
		}
		InGameMgr.Instance.DropChrDead(this);
		if (NowChrType == ChrType.Character)
		{
			if (_shotChr == null)
			{
				InGameMgr.Instance.DeadNoti(this);
			}
			else if (_shotChr.NowChrType == ChrType.Turret)
			{
				if (_shotChr.OwnerChr != null)
				{
					InGameMgr.Instance.DeadNoti(this, _shotChr.OwnerChr.nickName);
					_shotChr.OwnerChr.Cnt_Total_Kill++;
					_shotChr.OwnerChr.Cnt_ComboKill++;
					if (_shotChr.OwnerChr.Equals(InGameMgr.Instance.Chr_Player) && _shotChr.OwnerChr.Cnt_ComboKill > 1)
					{
						InGameMgr.Instance.ComboKillNoti(_shotChr.OwnerChr.Cnt_ComboKill);
					}
				}
				else
				{
					InGameMgr.Instance.DeadNoti(this);
				}
				_shotChr.Cnt_Total_Kill++;
			}
			else
			{
				InGameMgr.Instance.DeadNoti(this, _shotChr.nickName);
				_shotChr.Cnt_Total_Kill++;
				_shotChr.Cnt_ComboKill++;
				if (_shotChr.Equals(InGameMgr.Instance.Chr_Player) && _shotChr.Cnt_ComboKill > 1)
				{
					InGameMgr.Instance.ComboKillNoti(_shotChr.Cnt_ComboKill);
				}
			}
		}
		else
		{
			if (NowChrType != ChrType.Turret || !(OwnerChr == null) || !(_shotChr != null))
			{
				return;
			}
			if (_shotChr.NowChrType == ChrType.Turret)
			{
				if (_shotChr.OwnerChr != null)
				{
					_shotChr.OwnerChr.Cnt_Total_KillTurret++;
				}
				_shotChr.Cnt_Total_KillTurret++;
			}
			else
			{
				_shotChr.Cnt_Total_KillTurret++;
			}
		}
	}

	public void UpdateHitDamage(float _dmg)
	{
		NowTime_RecoveryOnStart = 0f;
		if (NowState == ChrState.dead)
		{
			return;
		}
		Renderer_HitRenderer.DOKill();
		Renderer_HitRenderer.color = new Color32(byte.MaxValue, 0, 0, 200);
		Renderer_HitRenderer.DOFade(0f, 0.2f);
		for (int i = 0; i < List_DamageClbl.Count; i++)
		{
			if (!List_DamageClbl[i].gameObject.activeSelf)
			{
				List_DamageClbl[i].text = string.Format("-{0:F0}", _dmg);
				List_DamageClbl[i].gameObject.SetActive(true);
				break;
			}
		}
		leftHp -= _dmg;
		if (leftHp <= 0f)
		{
			leftHp = 0f;
			Trans_leftHp.localScale = new Vector3(0f, 1f, 1f);
			SetChrState(ChrState.dead);
			if (isPlayer && !InGameMgr.Instance.List_MyBot.Contains(this))
			{
				InGameMgr.Instance.HitDamagePlayer();
			}
			if (AudioPlayer != null && snd_dead != null && !InGameMgr.Instance.MuteSFX)
			{
				AudioPlayer.PlayOneShot(snd_dead);
			}
			else
			{
				InGameMgr.Instance.PlaySFX_KillSuccess(this);
			}
		}
		else
		{
			if (!isHitScaleAct)
			{
				isHitScaleAct = true;
				Collider_Body.transform.localScale = ChrBodyScale;
				Collider_Body.transform.DOScale(ChrBodyScale * 1.1f, 0.1f);
				Invoke("EndHitScale_Invoke", 0.2f);
			}
			if (isPlayer && !InGameMgr.Instance.List_MyBot.Contains(this))
			{
				InGameMgr.Instance.HitDamagePlayer();
			}
			if (AudioPlayer != null && snd_hit != null && !InGameMgr.Instance.MuteSFX)
			{
				AudioPlayer.PlayOneShot(snd_hit);
			}
			else
			{
				InGameMgr.Instance.PlaySFX_Hit(this);
			}
			Trans_leftHp.localScale = new Vector3(leftHp / MaxHp, 1f, 1f);
		}
		lbl_leftHp.text = string.Format("{0:F0}", leftHp);
	}

	private void EndHitScale_Invoke()
	{
		isHitScaleAct = false;
	}

	private void RecoveryFromTime()
	{
		if (ServerConnectMgr.Instance.DevRoomActive) return;
		if (NowState == ChrState.dead || !(NowTime_RecoveryOnStart >= SetTime_RecoveryOnStart))
		{
			return;
		}
		float num = MaxHp * 0.2f;
		if (leftHp + num < MaxHp)
		{
			Invoke("RecoveryFromTime", 1.5f);
		}
		if (!string.IsNullOrEmpty(UserGsn))
		{
			if (isPlayer)
			{
				InGameMgr.Instance.SIO_SendLife(num, UserGsn, string.Empty);
			}
		}
		else
		{
			UpdateCureHp(num);
		}
	}

	public void UpdateCureHp(float _cureHp)
	{
		if (NowState == ChrState.dead)
		{
			return;
		}
		if (isPlayer || !isHide)
		{
			for (int i = 0; i < List_CureClbl.Count; i++)
			{
				if (!List_CureClbl[i].gameObject.activeSelf)
				{
					List_CureClbl[i].text = string.Format("+{0:F0}", _cureHp);
					List_CureClbl[i].gameObject.SetActive(true);
					break;
				}
			}
		}
		leftHp += _cureHp;
		if (leftHp >= MaxHp)
		{
			leftHp = MaxHp;
		}
		else
		{
			if (!ServerConnectMgr.Instance.DevRoomActive) Invoke("RecoveryFromTime", 1.5f);
		}
		Trans_leftHp.localScale = new Vector3(leftHp / MaxHp, 1f, 1f);
		lbl_leftHp.text = string.Format("{0:F0}", leftHp);
	}

	public void RecoveryByHealling(float _amount)
	{
		if (!string.IsNullOrEmpty(UserGsn))
		{
			if (isPlayer)
			{
				InGameMgr.Instance.SIO_SendLife(_amount, UserGsn, string.Empty);
			}
		}
		else
		{
			UpdateCureHp(_amount);
		}
	}

	public void RecoveryByPotion(int _objIdx)
	{
		if (!string.IsNullOrEmpty(UserGsn))
		{
			if (isPlayer)
			{
				InGameMgr.Instance.SIO_SendHasPotion(Cnt_HasPotion + 1, UserGsn, _objIdx);
			}
		}
		else
		{
			UpdateHasPotion(Cnt_HasPotion + 1);
			UpdateCureHp(200f);
		}
	}

	public void UpdateHasPotion(int _cnt)
	{
		Cnt_HasPotion = _cnt;
		if (Cnt_HasPotion == 0)
		{
			lbl_cntPotion.text = string.Empty;
			lbl_cntPotion.gameObject.SetActive(false);
			return;
		}
		InGameMgr.Instance.PlaySFX_Recovery(this);
		lbl_cntPotion.gameObject.SetActive(true);
		lbl_cntPotion.text = Cnt_HasPotion.ToString();
		Cnt_Total_GetPotion++;
	}

	public void UpdateChangeHp_FromServer(float _ckHp)
	{
		float num = Mathf.Abs(_ckHp);
		if (_ckHp > 0f)
		{
			UpdateCureHp(num);
		}
		else if (_ckHp < 0f)
		{
			UpdateHitDamage(num);
			if (leftHp <= 0f && !ServerConnectMgr.Instance.DevRoomActive
				&& InGameMgr.Instance.NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn))
			{
				InGameMgr.Instance.DropChrDead(this, true);
			}
		}
	}

	public void GetJam(int _objIdx)
	{
		if (!string.IsNullOrEmpty(UserGsn))
		{
			if (isPlayer)
			{
				InGameMgr.Instance.SIO_SendGetJam(Cnt_HasJam + 1, UserGsn, _objIdx);
			}
		}
		else
		{
			UpdateHasJam(Cnt_HasJam + 1);
		}
	}

	public void UpdateHasJam(int _cnt)
	{
		if (ServerConnectMgr.Instance.UseLocalServer && _cnt > Cnt_HasJam)
		{
			Cnt_Total_GetJam += _cnt - Cnt_HasJam;
		}
		Cnt_HasJam = _cnt;
		if (Cnt_HasJam == 0)
		{
			lbl_cntJam.text = string.Empty;
			lbl_cntJam.gameObject.SetActive(false);
			return;
		}
		InGameMgr.Instance.PlaySFX_GetItem(this);
		lbl_cntJam.gameObject.SetActive(true);
		lbl_cntJam.text = Cnt_HasJam.ToString();
		InGameMgr_TJB.Instance_.JamCountUpdate();
	}

	public void MoveChr_Joystick(Quaternion _joystickQut, float _dt)
	{
		SetDirectionRotate(_joystickQut);
		if (string.IsNullOrEmpty(ServerConnectMgr.Instance.UserGsn))
		{
			MoveChr_Direction(_dt);
		}
		if (NowState == ChrState.idle)
		{
			SetChrState(ChrState.move);
		}
	}

	private void MoveChr_Direction(float _dt)
	{
		base.transform.DOKill();
		Vector3 vector = MoveDirection * (Vector3.up * (_dt * NowSpeed));
		base.transform.Translate(new Vector3(vector.x, vector.y, 0f));
	}

	public void MoveEndChr_Joystick()
	{
		MoveDirection = Quaternion.Euler(0f, 0f, 0f);
		MoveDirection_Rotate = 1000f;
		if (NowState != ChrState.dead)
		{
			SetChrState(ChrState.idle);
		}
	}

	public void SetLookAtFromVector(Vector3 _lookVec)
	{
		Vector3 vector = _lookVec - base.transform.position;
		vector.Normalize();
		float num = Mathf.Atan2(vector.y, vector.x) * 57.29578f;
		Collider_Body.transform.rotation = Quaternion.Euler(0f, 0f, num - 90f);
	}

	public void SetDirectionRotate(Quaternion _joystickQut)
	{
		MoveDirection = _joystickQut;
		for (float num = 0f; num < 360f; num += 20f)
		{
			if (num == 0f)
			{
				if (_joystickQut.eulerAngles.z > 350f || _joystickQut.eulerAngles.z <= 10f)
				{
					MoveDirection_Rotate = num;
					break;
				}
			}
			else if (_joystickQut.eulerAngles.z > num - 10f && _joystickQut.eulerAngles.z <= num + 10f)
			{
				MoveDirection_Rotate = num;
				break;
			}
		}
		if (NowBattleState != BattleState.atk && !Trans_Tageting.gameObject.activeSelf)
		{
			Collider_Body.transform.DOKill();
			Collider_Body.transform.rotation = _joystickQut;
		}
	}

	private bool RemoteHero => !isPlayer && NowChrType == ChrType.Character && ServerConnectMgr.Instance.DevRoomActive
		&& (string.IsNullOrEmpty(AiMasterGSN) || AiMasterGSN != ServerConnectMgr.Instance.UserGsn);

	public void SetPositionFromServer(Vector3 _curPos)
	{
		float z = _curPos.z;
		_curPos.z = _curPos.y * 0.01f;
		if (RemoteHero)
		{
			if (remoteMotion == null) remoteMotion = new RemoteMotion();
			if (remoteMotion.Push(Time.realtimeSinceStartupAsDouble, transform.position, _curPos, NowSpeed))
				transform.position = _curPos;
		}
		else if (ServerConnectMgr.Instance.DevRoomActive || Vector3.Distance(_curPos, base.transform.position) > NowSpeed * 0.5f)
		{
			base.transform.position = _curPos;
		}
		MoveDirection_Rotate = z;
		if (MoveDirection_Rotate == 1000f)
		{
			MoveEndChr_Joystick();
			return;
		}
		MoveDirection = Quaternion.Euler(0f, 0f, z);
		if (!Trans_Tageting.gameObject.activeSelf && NowBattleState != BattleState.atk)
		{
			Collider_Body.transform.DOKill();
			Collider_Body.transform.rotation = Quaternion.Euler(0f, 0f, z);
		}
		if (NowState == ChrState.idle)
		{
			SetChrState(ChrState.move);
		}
	}

	private void RespwanChr_Invoke()
	{
		if (NowChrType != ChrType.Character)
		{
			if (OwnerChr != null)
			{
				base.transform.SetParent(OwnerChr.Trans_NodeSummon);
			}
			else
			{
				base.gameObject.SetActive(false);
			}
			if (InGameMgr.Instance.List_Alliance.Contains(this))
			{
				InGameMgr.Instance.List_Alliance.Remove(this);
			}
			else
			{
				InGameMgr.Instance.List_Enemy.Remove(this);
			}
		}
		else
		{
			InGameMgr.Instance.RespwanChr(this);
		}
	}

	public void DebuffMoveSpeed(float _rate, float _time, bool _isPlayerShot)
	{
		if (ServerConnectMgr.Instance.DevRoomActive) return;
		if (!string.IsNullOrEmpty(UserGsn))
		{
			if (_isPlayerShot)
			{
				InGameMgr.Instance.SIO_SendChangeSpeed(_rate, _time, UserGsn);
			}
		}
		else
		{
			Update_ChangeMoveSpeed(_rate, _time);
		}
	}

	public void Update_ChangeMoveSpeed(float _rate, float _time)
	{
		CancelInvoke("ReturnMoveSpeed_Invoke");
		nowSpeedRate = 1f * _rate;
		Invoke("ReturnMoveSpeed_Invoke", _time);
		if (AutoTargeting)
		{
			if (aiPath != null) StopCoroutine(aiPath);
			if (ServerConnectMgr.Instance.DevRoomActive)
			{
				transform.DOKill();
				MoveEndChr_Joystick();
			}
			if (_rate > 0f && NowState != ChrState.dead)
			{
				NowState = ChrState.idle;
			}
		}
	}

	private void ReturnMoveSpeed_Invoke()
	{
		if (AutoTargeting && ServerConnectMgr.Instance.DevRoomActive)
		{
			if (aiPath != null) StopCoroutine(aiPath);
			transform.DOKill();
			MoveEndChr_Joystick();
		}
		nowSpeedRate = 1f;
		if (AutoTargeting && NowState != ChrState.dead)
		{
			NowState = ChrState.idle;
		}
	}

	public void StopDevBotPath()
	{
		if (aiPath != null) StopCoroutine(aiPath);
		aiPath = null;
		transform.DOKill();
		MoveEndChr_Joystick();
	}

	private bool SteerRoyaleBot(InGameMgr_BR royale)
	{
		float limit = royale.BotSafeLimit;
		Vector3 position = transform.position;
		float reach = Mathf.Max(Mathf.Abs(position.x), Mathf.Abs(position.y));
		bool retreat = reach > limit || (escapingPoison && reach > limit - 1f);
		if (retreat != escapingPoison)
		{
			StopDevBotPath();
			escapingPoison = retreat;
			soughtPotion = null;
		}
		if (retreat)
		{
			TargetChest = null;
			if (NowState == ChrState.idle) FindPathAI(Vector3.zero);
			return true;
		}

		if (TargetChest != null && (Mathf.Abs(TargetChest.transform.position.x) > limit
			|| Mathf.Abs(TargetChest.transform.position.y) > limit)) TargetChest = null;
		Ctr_Chest nearest = null;
		float best = 6f;
		foreach (var chest in royale.List_Chest)
		{
			if (chest.NowState != Ctr_Chest.ChestState.open || !chest.gameObject.activeInHierarchy) continue;
			Vector3 point = chest.transform.position;
			if (Mathf.Abs(point.x) > limit || Mathf.Abs(point.y) > limit) continue;
			float distance = Vector2.Distance(position, point);
			if (distance >= best) continue;
			best = distance;
			nearest = chest;
		}
		if (nearest != soughtPotion)
		{
			StopDevBotPath();
			soughtPotion = nearest;
		}
		if (nearest == null) return false;
		TargetChest = nearest;
		if (NowState == ChrState.idle && best >= 1.2f) FindPathAI(nearest.transform.position);
		return true;
	}

	private void AutoPlay(float _dt)
	{
		CheckTargeting();
		bool steering = NowChrType == ChrType.Character && ServerConnectMgr.Instance.DevRoomActive
			&& InGameMgr.Instance is InGameMgr_BR royale && SteerRoyaleBot(royale);
		if (steering && TargetChr == null) return;
		if (TargetChr != null || TargetChest != null)
		{
			if (TargetChr != null)
			{
				if (TargetChr.NowState == ChrState.dead || NowState == ChrState.dead || !CheckOverlapBody(TargetChr.Collider_Body))
				{
					if ((InGameMgr.Instance.NowGameMode != InGameMgr.GameMode.BR || !string.IsNullOrEmpty(ServerConnectMgr.Instance.UserGsn) || !InGameMgr.Instance.Chr_Player.Equals(TargetChr)) && (InGameMgr.Instance.NowGameMode != InGameMgr.GameMode.TJB || Cnt_HasJam >= 3 || TargetChr.NowState == ChrState.dead || ((InGameMgr.Instance.Point_Enemy <= 9 || !InGameMgr.Instance.List_Alliance.Contains(this)) && (InGameMgr.Instance.Point_Alliance <= 9 || !InGameMgr.Instance.List_Enemy.Contains(this)))))
					{
						TargetChr = null;
						if (NowBattleState == BattleState.targeting)
						{
							SetBattleState(BattleState.none);
						}
						if (NowState == ChrState.dead)
						{
							return;
						}
						if (TargetChest == null)
						{
							SetChrState(ChrState.idle);
							return;
						}
					}
				}
				else if (TargetChr.isHide && (!smartBot || Vector2.Distance(base.transform.position, TargetChr.transform.position) > 6f))
				{
					if (InGameMgr.Instance.NowGameMode != InGameMgr.GameMode.BR)
					{
						TargetChr = null;
						if (NowBattleState == BattleState.targeting)
						{
							SetBattleState(BattleState.none);
						}
						if (TargetChest == null)
						{
							SetChrState(ChrState.idle);
							return;
						}
					}
					else if (TargetChr.isHide && !TargetChr.FoundHideGrass(List_SawGrass))
					{
						TargetChr = null;
						if (NowBattleState == BattleState.targeting)
						{
							SetBattleState(BattleState.none);
						}
						if (TargetChest == null)
						{
							SetChrState(ChrState.idle);
							return;
						}
					}
				}
			}
			if (TargetChest != null)
			{
				if (TargetChest.NowState == Ctr_Chest.ChestState.hide || !TargetChest.gameObject.activeInHierarchy)
				{
					TargetChest = null;
				}
				else if (Vector2.Distance(base.transform.position, TargetChest.transform.position) > 6f)
				{
					TargetChest = null;
				}
				if (TargetChr == null && TargetChest == null)
				{
					SetChrState(ChrState.idle);
					return;
				}
			}
			if (NowChrType == ChrType.Turret)
			{
				if (left_nextShot <= 0f)
				{
					TurretShot();
				}
				return;
			}
			Vector3 vector = Vector3.zero;
			int num = 0;
			if (TargetChr != null)
			{
				vector = TargetChr.transform.position;
			}
			else if (TargetChest != null)
			{
				num = ((TargetChest.NowState != Ctr_Chest.ChestState.open) ? 1 : 2);
				vector = TargetChest.transform.position;
			}
			if (num < 2)
			{
				if (!LockAtk && left_nextShot <= 0f && (NowTime_FullBullet >= DataChrInfo.chrInfo.Primary_ReloadTime_ * 0.33f || NowTime_FullSkillBullet >= DataChrInfo.chrInfo.Super_ReloadTime_))
				{
					if (num == 0 && NowTime_FullSkillBullet >= DataChrInfo.chrInfo.Super_ReloadTime_ && Vector3.Distance(vector, base.transform.position) < CheckShotRangeMin(DataChrInfo.skill_shotInfo.ShotRange_))
					{
						if (DataChrInfo.skill_shotInfo.ShotShape_ == 0 || DataChrInfo.skill_shotInfo.ShotShape_ == 4 || !ExistWallBetweenTarget(num, true))
						{
							Vec_NowShotDestination = vector;
							if (DataChrInfo.nowSkillCurePower > 0f && DataChrInfo.nowSkillPower == 0f
								&& (DataChrInfo.skill_shotInfo.ShotShape_ == 0 || DataChrInfo.skill_shotInfo.ShotShape_ == 4))
							{
								Vec_NowShotDestination = Collider_Body.transform.rotation * Vector3.up + base.transform.position;
							}
							else
							{
								Vector3 vector2 = vector - base.transform.position;
								vector2.Normalize();
								float num2 = Mathf.Atan2(vector2.y, vector2.x) * 57.29578f;
								Quaternion rotation = Quaternion.Euler(0f, 0f, num2 - 90f);
								Collider_Body.transform.DOKill();
								Collider_Body.transform.rotation = rotation;
							}
							SkillShot();
						}
					}
					else if (NowTime_FullBullet >= DataChrInfo.chrInfo.Primary_ReloadTime_ * 0.33f && Vector3.Distance(vector, base.transform.position) < CheckShotRangeMin(DataChrInfo.shotInfo.ShotRange_) && (DataChrInfo.shotInfo.ShotShape_ == 0 || DataChrInfo.shotInfo.ShotShape_ == 4 || !ExistWallBetweenTarget(num, true)))
					{
						Vec_NowShotDestination = vector;
						if (DataChrInfo.nowCurePower > 0f && (DataChrInfo.shotInfo.ShotShape_ == 0 || DataChrInfo.shotInfo.ShotShape_ == 4))
						{
							Vec_NowShotDestination = Collider_Body.transform.rotation * Vector3.up + base.transform.position;
						}
						else
						{
							Vector3 vector3 = vector - base.transform.position;
							vector3.Normalize();
							float num3 = Mathf.Atan2(vector3.y, vector3.x) * 57.29578f;
							Quaternion rotation2 = Quaternion.Euler(0f, 0f, num3 - 90f);
							Collider_Body.transform.DOKill();
							Collider_Body.transform.rotation = rotation2;
						}
						SetBattleState(BattleState.atk);
					}
				}
				else if (NowState == ChrState.idle && NowBattleState == BattleState.none)
				{
					SetBattleState(BattleState.targeting);
				}
			}
			if (steering || NowState != ChrState.idle)
			{
				return;
			}
			if (Vector3.Distance(vector, base.transform.position) > DataChrInfo.shotInfo.ShotRange_ * 0.5f)
			{
				if (TargetChr != null)
				{
					vector = ((!(TargetChest != null) || TargetChest.NowChestType != Ctr_Chest.ChestType.jam_only || !(Vector3.Distance(TargetChest.transform.position, base.transform.position) < Vector3.Distance(TargetChr.transform.position, base.transform.position))) ? TargetChr.transform.position : TargetChest.transform.position);
				}
				FindPathAI(vector);
			}
			else
			{
				FindPathAI();
			}
		}
		else if (NowChrType != ChrType.Turret && NowState != ChrState.dead && NowState == ChrState.idle)
		{
			FindPathAI();
		}
	}

	private float CheckShotRangeMin(float _shotRange, float _default = 2f)
	{
		if (_shotRange < _default)
		{
			return _default;
		}
		return _shotRange;
	}

	private bool ExistWallBetweenTarget(int _targetType, bool _exceptHole = false)
	{
		if (_targetType == 0)
		{
			if (TargetChr == null)
			{
				return true;
			}
			return ExistWallBetweenPos(TargetChr.transform.position, _exceptHole);
		}
		if (TargetChest == null || TargetChest.NowState != Ctr_Chest.ChestState.locked)
		{
			return true;
		}
		return ExistWallBetweenPos(TargetChest.transform.position, _exceptHole);
	}

	private bool ExistWallBetweenPos(Vector3 _targetPos, bool _exceptHole = false)
	{
		Vector3 vector = _targetPos - base.transform.position;
		vector.Normalize();
		float num = Mathf.Atan2(vector.y, vector.x) * 57.29578f;
		Quaternion quaternion = Quaternion.Euler(0f, 0f, num - 90f);
		Vector3 vector2 = quaternion * Vector3.up;
		int num2 = Physics2D.Raycast(base.transform.position, vector2, ai_hitWallFilter, ai_hitWallRays, Vector3.Distance(base.transform.position, _targetPos));
		if (num2 > 0)
		{
			bool result = false;
			for (int i = 0; i < num2; i++)
			{
				string wallName = ai_hitWallRays[i].transform.name;
				if (wallName.StartsWith("wall", StringComparison.OrdinalIgnoreCase) && (!_exceptHole || !wallName.Contains("Hole")))
				{
					result = true;
					break;
				}
			}
			return result;
		}
		return false;
	}

	private Vector3 GetRandomDestination()
	{
		Vector3 result = Vector3.zero;
		if (DataChrInfo.shotInfo.ShotRange_ > 4f)
		{
			result.x = UnityEngine.Random.Range((0f - DataChrInfo.shotInfo.ShotRange_) * 0.5f, DataChrInfo.shotInfo.ShotRange_ * 0.5f);
			result.y = UnityEngine.Random.Range((0f - DataChrInfo.shotInfo.ShotRange_) * 0.5f, DataChrInfo.shotInfo.ShotRange_ * 0.5f);
		}
		else
		{
			result.x = UnityEngine.Random.Range(-2f, 2f);
			result.y = UnityEngine.Random.Range(-2.5f, 2.5f);
		}
		if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TDB && base.transform.position.y > -3f && base.transform.position.y < 3f)
		{
			if (InGameMgr.Instance.List_Alliance.Contains(this))
			{
				result = InGameMgr_TDB.Instance_.TowerEnemy.transform.position;
			}
			else if (InGameMgr.Instance.List_Enemy.Contains(this))
			{
				result = InGameMgr_TDB.Instance_.TowerAlliance.transform.position;
			}
		}
		else if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TJB && Cnt_HasJam > 7 && (InGameMgr.Instance.List_Alliance.Contains(this) || (NetDataMgr.Instance.MyUserInfo_.level_ >= JsonTableMgr.inst_.common_.GetBeginner_Level(0) && Cnt_HasJam > 9)))
		{
			if (ServerConnectMgr.Instance.isTeamA)
			{
				if (InGameMgr.Instance.List_Alliance.Contains(this))
				{
					result.y = -18.5f;
				}
				else
				{
					result.y = 18.5f;
				}
			}
			else if (InGameMgr.Instance.List_Alliance.Contains(this))
			{
				result.y = 18.5f;
			}
			else
			{
				result.y = -18.5f;
			}
		}
		return result;
	}

	private void FindPathAI()
	{
		if (TargetChest != null)
		{
			if (TargetChest.NowState == Ctr_Chest.ChestState.locked && UnityEngine.Random.Range(0, 100) < 70 && !ExistWallBetweenPos(TargetChest.transform.position))
			{
				FindPathAI(new Vector3(UnityEngine.Random.Range(TargetChest.transform.position.x - 1f, TargetChest.transform.position.x + 1f), UnityEngine.Random.Range(TargetChest.transform.position.y - 1f, TargetChest.transform.position.y + 1f)));
			}
			else
			{
				FindPathAI(TargetChest.transform.position);
			}
		}
		else
		{
			FindPathAI(GetRandomDestination());
		}
	}

	private void FindPathAI(Vector3 _destVec)
	{
		if (NowSpeed <= 0f || Time.time < retryPathAt || !InGameMgr.Instance.TryBeginBotPath()) return;
		if (ServerConnectMgr.Instance.DevRoomActive && InGameMgr.Instance is InGameMgr_BR royale)
		{
			float limit = royale.BotSafeLimit;
			_destVec.x = Mathf.Clamp(_destVec.x, -limit, limit);
			_destVec.y = Mathf.Clamp(_destVec.y, -limit, limit);
		}
		if (aiPath != null) StopCoroutine(aiPath);
		MoveDirection_Rotate = 1000f;
		MoveDirection = Quaternion.Euler(0f, 0f, 0f);
		List_AiPath.Clear();
		Vector3 vector = base.transform.position;
		float num = BodyBounds.size.magnitude * 1.1f;
		CheckFindPathBounds.size = BodyBounds.size;
		bool flag = false;
		int num2 = 10;
		int num3 = 0;
		while (!flag && num3 < 10)
		{
			num3++;
			Vector3 vector2 = _destVec - vector;
			vector2.Normalize();
			float num4 = Mathf.Atan2(vector2.y, vector2.x) * 57.29578f;
			Quaternion quaternion = Quaternion.Euler(0f, 0f, num4 - 90f);
			CheckFindPathBounds.center = quaternion * (Vector3.up * num) + vector;
			if (!InGameMgr.Instance.OverlapBoundsInWall(CheckFindPathBounds))
			{
				vector = CheckFindPathBounds.center;
				List_AiPath.Add(vector);
				num2 = 10;
			}
			else if (num2 == 10)
			{
				int[] array = pathDirections;
				if (_destVec.x > vector.x)
				{
					if (_destVec.y > vector.y)
					{
						int num5 = UnityEngine.Random.Range(0, 100);
						array[0] = ((num5 >= 50) ? 2 : 0);
						if (array[0] == 0)
						{
							array[1] = 2;
						}
						else
						{
							array[1] = 0;
						}
						if (UnityEngine.Random.Range(0, 100) < 50)
						{
							array[2] = 1;
							array[3] = 3;
						}
						else
						{
							array[2] = 3;
							array[3] = 1;
						}
					}
					else
					{
						int num6 = UnityEngine.Random.Range(0, 100);
						array[0] = ((num6 < 50) ? 1 : 2);
						if (array[0] == 1)
						{
							array[1] = 2;
						}
						else
						{
							array[1] = 1;
						}
						if (UnityEngine.Random.Range(0, 100) < 50)
						{
							array[2] = 0;
							array[3] = 3;
						}
						else
						{
							array[2] = 3;
							array[3] = 0;
						}
					}
				}
				else if (_destVec.y > vector.y)
				{
					int num7 = UnityEngine.Random.Range(0, 100);
					array[0] = ((num7 >= 50) ? 3 : 0);
					if (array[0] == 0)
					{
						array[1] = 3;
					}
					else
					{
						array[1] = 0;
					}
					if (UnityEngine.Random.Range(0, 100) < 50)
					{
						array[2] = 1;
						array[3] = 2;
					}
					else
					{
						array[2] = 2;
						array[3] = 1;
					}
				}
				else
				{
					int num8 = UnityEngine.Random.Range(0, 100);
					array[0] = ((num8 < 50) ? 1 : 3);
					if (array[0] == 1)
					{
						array[1] = 3;
					}
					else
					{
						array[1] = 1;
					}
					if (UnityEngine.Random.Range(0, 100) < 50)
					{
						array[2] = 0;
						array[3] = 2;
					}
					else
					{
						array[2] = 2;
						array[3] = 0;
					}
				}
				for (int i = 0; i < array.Length; i++)
				{
					CheckFindPathBounds.center = ckOrder[array[i]] * num + vector;
					if (!InGameMgr.Instance.OverlapBoundsInWall(CheckFindPathBounds))
					{
						vector = CheckFindPathBounds.center;
						List_AiPath.Add(vector);
						num2 = array[i];
						break;
					}
				}
			}
			else
			{
				CheckFindPathBounds.center = ckOrder[num2] * num + vector;
				if (!InGameMgr.Instance.OverlapBoundsInWall(CheckFindPathBounds))
				{
					vector = CheckFindPathBounds.center;
					List_AiPath.Add(vector);
				}
				else
				{
					num2 = 10;
				}
			}
			CheckFindPathBounds.center = _destVec;
			if (Vector2.Distance(vector, _destVec) < 1f)
			{
				flag = true;
			}
		}
		if (List_AiPath.Count > 1)
		{
			aiPath = StartCoroutine(MovePathAi());
		}
		else if (List_AiPath.Count == 1)
		{
			SetMoveDestination(List_AiPath[0]);
		}
		else
		{
			// Give other bots a turn before retrying a blocked route.
			retryPathAt = Time.time + 0.1f;
		}
	}

	public void SetMoveDestination(Vector3 _dest)
	{
		if (NowState == ChrState.dead || NowSpeed <= 0f)
		{
			return;
		}
		Vec_Destination = new Vector3(_dest.x, _dest.y, _dest.y * 0.01f);
		float num = Vector2.Distance(base.transform.position, Vec_Destination);
		base.transform.DOKill();
		base.transform.DOMove(Vec_Destination, num / NowSpeed).SetEase(Ease.Linear).OnComplete(() =>
		{
			if (NowState != ChrState.dead)
			{
				SetChrState(ChrState.idle);
			}
			MoveDirection = Quaternion.Euler(0f, 0f, 0f);
			MoveDirection_Rotate = 1000f;
		});
		if (NowState == ChrState.idle)
		{
			SetChrState(ChrState.move);
		}
		Vector3 vector = Vec_Destination - base.transform.position;
		vector.Normalize();
		float num2 = Mathf.Atan2(vector.y, vector.x) * 57.29578f;
		MoveDirection = Quaternion.Euler(0f, 0f, num2 - 90f);
		MoveDirection_Rotate = MoveDirection.eulerAngles.z;
		if (NowBattleState != BattleState.atk)
		{
			Collider_Body.transform.DOKill();
			Collider_Body.transform.DORotate(new Vector3(0f, 0f, num2 - 90f), 0.2f).SetEase(Ease.Linear);
		}
	}

	private IEnumerator MovePathAi()
	{
		for (int moveCount = 0; List_AiPath.Count > moveCount; moveCount++)
		{
			if (NowState == ChrState.dead || NowSpeed <= 0f)
			{
				yield break;
			}
			Vec_Destination = new Vector3(List_AiPath[moveCount].x, List_AiPath[moveCount].y, List_AiPath[moveCount].y * 0.01f);
			float distance = Vector2.Distance(base.transform.position, Vec_Destination);
			float moveTime = distance / NowSpeed;
			base.transform.DOKill();
			base.transform.DOMove(Vec_Destination, moveTime).SetEase(Ease.Linear);
			if (NowState == ChrState.idle)
			{
				SetChrState(ChrState.move);
			}
			Vector3 diff = Vec_Destination - base.transform.position;
			diff.Normalize();
			float rot_z = Mathf.Atan2(diff.y, diff.x) * 57.29578f;
			MoveDirection = Quaternion.Euler(0f, 0f, rot_z - 90f);
			MoveDirection_Rotate = MoveDirection.eulerAngles.z;
			if (NowBattleState != BattleState.atk)
			{
				Collider_Body.transform.DOKill();
				Collider_Body.transform.DORotate(new Vector3(0f, 0f, rot_z - 90f), 0.2f).SetEase(Ease.Linear);
			}
			yield return new WaitForSeconds(moveTime);
		}
		if (NowState == ChrState.move)
		{
			SetChrState(ChrState.idle);
		}
		MoveDirection = Quaternion.Euler(0f, 0f, 0f);
		MoveDirection_Rotate = 1000f;
	}

	private Vector3 GetFixMovePos(Vector3 _destVec)
	{
		float num = Vector3.Distance(_destVec, base.transform.position);
		float num2 = BodyBounds.size.magnitude * 1.5f;
		float num3 = num / num2;
		if (num3 > 1f)
		{
			RaycastHit2D[] array = new RaycastHit2D[2];
			ContactFilter2D contactFilter = default(ContactFilter2D);
			contactFilter.useLayerMask = true;
			contactFilter.SetLayerMask(LayerMask.GetMask("Ground"));
			contactFilter.useTriggers = true;
			contactFilter.useDepth = false;
			Vector3 vector = _destVec - base.transform.position;
			vector.Normalize();
			float num4 = Mathf.Atan2(vector.y, vector.x) * 57.29578f;
			Quaternion quaternion = Quaternion.Euler(0f, 0f, num4 - 90f);
			Vector3 vector2 = quaternion * (Vector3.up * num2);
			Vector3 result = base.transform.position;
			for (float num5 = num2; num5 <= num; num5 += num2)
			{
				array = new RaycastHit2D[2];
				if (Physics2D.Raycast(base.transform.position, vector2, contactFilter, array, num5) > 0)
				{
					break;
				}
				result = (vector2 = quaternion * (Vector3.up * num5) + base.transform.position);
			}
			return result;
		}
		return _destVec;
	}

	private void TurretShot()
	{
		Transform transform = null;
		if (TargetChr != null && Vector3.Distance(TargetChr.transform.position, base.transform.position) < CheckShotRangeMin(DataChrInfo.shotInfo.ShotRange_) && !ExistWallBetweenTarget(0, true))
		{
			transform = TargetChr.transform;
		}
		else if (TargetChest != null && Vector3.Distance(TargetChest.transform.position, base.transform.position) < CheckShotRangeMin(DataChrInfo.shotInfo.ShotRange_) && !ExistWallBetweenTarget(1, true))
		{
			transform = TargetChest.transform;
		}
		if (!(transform != null))
		{
			return;
		}
		Vec_NowShotStartPos = base.transform.position;
		Collider_Body.transform.DOKill();
		Vector3 vector = transform.transform.position - base.transform.position;
		vector.Normalize();
		float num = Mathf.Atan2(vector.y, vector.x) * 57.29578f;
		Collider_Body.transform.rotation = Quaternion.Euler(0f, 0f, num - 90f);
		Vec_NowShotDestination = transform.transform.position;
		if (!string.IsNullOrEmpty(UserGsn))
		{
			if (isPlayer || (NowChrType != ChrType.Character && ((OwnerChr != null && OwnerChr.isPlayer) || (OwnerChr == null && InGameMgr.Instance.NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn)))))
			{
				left_nextShot = 10f;
				InGameMgr.Instance.SIO_SendFire(UserGsn, new Vector3(base.transform.position.x, base.transform.position.y, LookAngle), Vec_NowShotDestination, Cnt_TotalBulletShot);
			}
		}
		else
		{
			Do_NomalShot();
			NowTime_FullBullet = DataChrInfo.chrInfo.Primary_ReloadTime_;
		}
	}

	public void NormalShot()
	{
		if (LockAtk)
		{
			return;
		}
		if (NowTime_FullBullet >= DataChrInfo.chrInfo.Primary_ReloadTime_ * 0.3f && left_nextShot <= 0f)
		{
			Vec_NowShotStartPos = base.transform.position;
			NowTime_FullBullet -= DataChrInfo.chrInfo.Primary_ReloadTime_ * 0.33f;
			if (NowTime_FullBullet < 0f)
			{
				NowTime_FullBullet = 0f;
			}
			NowTime_RecoveryOnStart = 0f;
			if (!string.IsNullOrEmpty(UserGsn))
			{
				if (isPlayer || (NowChrType != ChrType.Character && ((OwnerChr != null && OwnerChr.isPlayer) || (OwnerChr == null && InGameMgr.Instance.NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn)))))
				{
					InGameMgr.Instance.SIO_SendFire(UserGsn, new Vector3(base.transform.position.x, base.transform.position.y, LookAngle), Vec_NowShotDestination, Cnt_TotalBulletShot);
				}
			}
			else
			{
				Do_NomalShot();
			}
		}
		else if (NowTime_FullBullet < DataChrInfo.chrInfo.Primary_ReloadTime_ * 0.3f && isPlayer && string.IsNullOrEmpty(AiMasterGSN))
		{
			InGameMgr.Instance.ShowNoti_Reload();
		}
	}

	private void Do_NomalShot()
	{
		NowBattleState = BattleState.atk;
		SetAnimaton(ChrBattleAniName[2]);
		left_AddAtk = DataChrInfo.shotInfo.ProjectileCount_ - 1;
		left_nextShot = DataChrInfo.shotInfo.ShotDelay_;
		Cnt_Total_FireShot++;
		ShootBullet();
	}

	public void SkillShot()
	{
		if (ServerConnectMgr.Instance.DevRoomActive && DataChrInfo.skill_bulletInfo.BulletType_ == 5
			&& Trans_PoolSkillBullet.childCount == 0) return;
		if (NowTime_FullSkillBullet < DataChrInfo.chrInfo.Super_ReloadTime_ || LockAtk)
		{
			return;
		}
		Vec_NowShotStartPos = base.transform.position;
		NowTime_RecoveryOnStart = 0f;
		NowTime_FullSkillBullet = 0f;
		if (!string.IsNullOrEmpty(UserGsn))
		{
			if (isPlayer || (NowChrType != ChrType.Character && ((OwnerChr != null && OwnerChr.isPlayer) || (OwnerChr == null && InGameMgr.Instance.NowBotMaster.Equals(ServerConnectMgr.Instance.UserGsn)))))
			{
				InGameMgr.Instance.SIO_SendFire(UserGsn, new Vector3(base.transform.position.x, base.transform.position.y, LookAngle), Vec_NowShotDestination, Cnt_TotalBulletShot, true);
			}
		}
		else
		{
			Do_SkillShot();
		}
	}

	private void Do_SkillShot()
	{
		NowBattleState = BattleState.atk;
		SetAnimaton(ChrBattleAniName[2]);
		left_nextShot = DataChrInfo.shotInfo.ShotDelay_;
		left_AddSkillAtk = DataChrInfo.skill_shotInfo.ProjectileCount_ - 1;
		Cnt_Total_FireSkill++;
		ShootBullet(true);
	}

	public void TakeOverDevBot(int lastShot)
	{
		remoteMotion?.Clear();
		Cnt_TotalBulletShot = Mathf.Max(Cnt_TotalBulletShot, lastShot);
		MoveEndChr_Joystick();
		isPlayer = true;
		AutoTargeting = true;
	}

	public void ShootBulletFromServer(Vector3 _chrPos, Vector3 _dest, int _idx, bool _isSkill = false)
	{
		Vec_NowShotStartPos = new Vector3(_chrPos.x, _chrPos.y, _chrPos.y * 0.01f);
		if (!isPlayer)
		{
			// The projectile uses its transmitted origin, not the interpolated hero position.
			if (!RemoteHero)
			{
				base.transform.DOKill();
				base.transform.position = Vec_NowShotStartPos;
			}
			if (ServerConnectMgr.Instance.DevRoomActive && InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.BR
				&& NowChrType == ChrType.Character)
			{
				// A remote hero may become locally controlled after a host change.
				if (_isSkill) NowTime_FullSkillBullet = 0f;
				else NowTime_FullBullet = Mathf.Max(0f, NowTime_FullBullet - DataChrInfo.chrInfo.Primary_ReloadTime_ * 0.33f);
			}
		}
		Collider_Body.transform.DOKill();
		Collider_Body.transform.rotation = Quaternion.Euler(new Vector3(0f, 0f, _chrPos.z));
		Vec_NowShotDestination = _dest;
		Cnt_TotalBulletShot = _idx - 1;
		if (_isSkill)
		{
			Do_SkillShot();
		}
		else if (NowChrType == ChrType.Turret)
		{
			Do_NomalShot();
			NowTime_FullBullet = DataChrInfo.chrInfo.Primary_ReloadTime_;
		}
		else
		{
			Do_NomalShot();
			NowBattleState = BattleState.atk;
		}
	}

	public void ShootBulletDestroyFromServer(int _shotIdx, bool _isSkill)
	{
		List<Ctr_Bullet> list = ((!_isSkill) ? List_ShotBullet : List_SkillShotBullet);
		for (int i = 0; i < list.Count; i++)
		{
			if (list[i].bullet_idx == _shotIdx)
			{
				if (!list[i].transform.parent.Equals(list[i].Trans_BulletPool))
				{
					list[i].EndHitBullet_Invoke();
				}
				break;
			}
		}
	}

	private void ShootBullet(bool _isSkill = false)
	{
		int num = 0;
		Transform transform = null;
		List<Ctr_Bullet> list = null;
		ShotTypeTableData shotTypeTableData;
		BulletTypeTableData bulletTypeTableData;
		if (_isSkill)
		{
			num = left_AddSkillAtk;
			shotTypeTableData = DataChrInfo.skill_shotInfo;
			bulletTypeTableData = DataChrInfo.skill_bulletInfo;
			transform = Trans_PoolSkillBullet;
			list = List_SkillShotBullet;
		}
		else
		{
			num = left_AddAtk;
			shotTypeTableData = DataChrInfo.shotInfo;
			bulletTypeTableData = DataChrInfo.bulletInfo;
			transform = Trans_PoolBullet;
			list = List_ShotBullet;
		}
		Vec_NowShotDestination.z = 0f;
		if (num > 0 && shotTypeTableData.ShotInterval_ > 0f)
		{
			if (_isSkill)
			{
				Invoke("SetSkillAtk_Invoke", shotTypeTableData.ShotInterval_);
			}
			else
			{
				Invoke("SetAtk_Invoke", shotTypeTableData.ShotInterval_);
			}
		}
		else if (shotTypeTableData.ShotShape_ == 2 || shotTypeTableData.ShotShape_ == 3)
		{
			MultiSectorShot(_isSkill);
			return;
		}
		Vector3 vector = Vec_NowShotStartPos + (transform.position - base.transform.position);
		if (_isSkill && DataChrInfo.skill_bulletInfo.IsSummon_)
		{
			if (ServerConnectMgr.Instance.DevRoomActive) Cnt_TotalBulletShot++;
			Ctr_Chr ctr_Chr = null;
			if (ServerConnectMgr.Instance.DevRoomActive && transform.childCount == 0)
			{
				// A dead summon can still be playing its death animation when the pool fills.
				var team = InGameMgr.Instance.List_Alliance.Contains(this) ? InGameMgr.Instance.List_Alliance : InGameMgr.Instance.List_Enemy;
				var dead = team.Find(unit => unit.OwnerChr == this && unit.NowState == ChrState.dead);
				if (dead != null) dead.RespwanChr_Invoke();
			}
			if (transform.childCount > 0)
			{
				for (int i = 0; i < transform.childCount; i++)
				{
					ctr_Chr = transform.GetChild(i).GetComponent<Ctr_Chr>();
					if (ctr_Chr != null)
					{
						ctr_Chr.transform.SetParent(InGameMgr.Instance.Trans_NodeChr);
						ctr_Chr.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
						if (InGameMgr.Instance.List_Alliance.Contains(this))
						{
							InGameMgr.Instance.List_Alliance.Add(ctr_Chr);
						}
						else
						{
							InGameMgr.Instance.List_Enemy.Add(ctr_Chr);
						}
						break;
					}
				}
			}
			else
			{
				if (InGameMgr.Instance.List_Alliance.Contains(this))
				{
					for (int j = 0; j < InGameMgr.Instance.List_Alliance.Count; j++)
					{
						if (InGameMgr.Instance.List_Alliance[j].OwnerChr != null && InGameMgr.Instance.List_Alliance[j].OwnerChr.Equals(this))
						{
							ctr_Chr = InGameMgr.Instance.List_Alliance[j];
							break;
						}
					}
					InGameMgr.Instance.List_Alliance.Remove(ctr_Chr);
					InGameMgr.Instance.List_Alliance.Add(ctr_Chr);
				}
				else
				{
					for (int k = 0; k < InGameMgr.Instance.List_Enemy.Count; k++)
					{
						if (InGameMgr.Instance.List_Enemy[k].OwnerChr != null && InGameMgr.Instance.List_Enemy[k].OwnerChr.Equals(this))
						{
							ctr_Chr = InGameMgr.Instance.List_Enemy[k];
							break;
						}
					}
					InGameMgr.Instance.List_Enemy.Remove(ctr_Chr);
					InGameMgr.Instance.List_Enemy.Add(ctr_Chr);
				}
				ctr_Chr.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
			}
			float num2 = Vector3.Distance(vector, new Vector3(Vec_NowShotDestination.x, Vec_NowShotDestination.y, transform.position.z));
			bool resolveSpawn = !ServerConnectMgr.Instance.DevRoomActive || isPlayer;
			if (resolveSpawn && num2 > shotTypeTableData.ShotRange_)
			{
				num2 = shotTypeTableData.ShotRange_;
				Vec_NowShotDestination = Collider_Body.transform.rotation * (Vector3.up * shotTypeTableData.ShotRange_) + vector;
			}
			ctr_Chr.transform.position = Vec_NowShotDestination;
			while (resolveSpawn && num2 > 0f && CheckAbleSummon(ctr_Chr.Collider_Body.bounds, ctr_Chr))
			{
				num2 -= ctr_Chr.Collider_Body.bounds.size.x;
				if (num2 <= 0f)
				{
					Vec_NowShotDestination = base.transform.position;
				}
				else
				{
					Vec_NowShotDestination = Collider_Body.transform.rotation * (Vector3.up * num2) + vector;
				}
				ctr_Chr.transform.position = Vec_NowShotDestination;
			}
			if (_isSkill)
			{
				ctr_Chr.SpwanSummon(Vec_NowShotDestination, DataChrInfo.lv_skill, this);
			}
			else
			{
				ctr_Chr.SpwanSummon(Vec_NowShotDestination, DataChrInfo.lv_shot, this);
			}
			Cnt_TotalSummon++;
			if (!string.IsNullOrEmpty(UserGsn))
			{
				int summonId = ServerConnectMgr.Instance.DevRoomActive ? Cnt_TotalBulletShot : Cnt_TotalSummon;
				ctr_Chr.UserGsn = string.Format("{0}_{1}", UserGsn, summonId);
			}
		}
		else
		{
			if (transform.childCount == 0)
			{
				return;
			}
			Ctr_Bullet nowBullet = null;
			for (int l = 0; l < list.Count; l++)
			{
				if (list[l].transform.Equals(transform.GetChild(0)))
				{
					nowBullet = list[l];
					break;
				}
			}
			Cnt_TotalBulletShot++;
			nowBullet.bullet_idx = Cnt_TotalBulletShot;
			Transform transform2 = nowBullet.transform;
			transform2.position = vector;
			transform2.SetParent(InGameMgr.Instance.Trans_NodeBullet);
			transform2.rotation = Collider_Body.transform.rotation;
			if (shotTypeTableData.ShotShape_ == 4 || bulletTypeTableData.BulletType_ == 5)
			{
				float num3 = Vector3.Distance(transform2.position, new Vector3(Vec_NowShotDestination.x, Vec_NowShotDestination.y, transform2.position.z));
				if (num3 > shotTypeTableData.ShotRange_)
				{
					Vec_NowShotDestination = transform2.rotation * (Vector3.up * shotTypeTableData.ShotRange_) + transform2.position;
				}
				if (shotTypeTableData.ShotSpeed_ * CustomShotSpeedRate > 0f)
				{
					nowBullet.ChangeAniSpeed_ParabolaShot(1f / (shotTypeTableData.ShotSpeed_ * CustomShotSpeedRate));
					transform2.DOMove(Vec_NowShotDestination, shotTypeTableData.ShotSpeed_ * CustomShotSpeedRate).SetEase(Ease.Linear).OnComplete(() =>
					{
						nowBullet.BoomBulletDestination();
					});
				}
				else
				{
					transform2.position = Vec_NowShotDestination;
					nowBullet.BoomBulletDestination();
				}
			}
			else
			{
				Vec_NowShotDestination = transform2.rotation * (Vector3.up * shotTypeTableData.ShotRange_) + transform2.position;
				transform2.DOMove(Vec_NowShotDestination, shotTypeTableData.ShotSpeed_ * CustomShotSpeedRate).SetEase(Ease.Linear).OnComplete(() =>
				{
					nowBullet.EndHitBullet_Invoke();
				});
			}
		}
	}

	private bool CheckAbleSummon(Bounds _bounds, Ctr_Chr _summonChr)
	{
		if (InGameMgr.Instance.OverlapBoundsInWall(_bounds))
		{
			Debug.Log("CheckAbleSummon OverlapWall!");
			return true;
		}
		Bounds bounds = new Bounds(_bounds.center, new Vector3(_bounds.size.x, _bounds.size.y, 10f));
		for (int num = InGameMgr.Instance.List_HitAbleChest.Count - 1; num >= 0; num--)
		{
			if (bounds.Intersects(InGameMgr.Instance.List_HitAbleChest[num].boxCollider.bounds))
			{
				Debug.Log("CheckAbleSummon Intersects Chest!");
				return true;
			}
		}
		for (int num2 = InGameMgr.Instance.List_Enemy.Count - 1; num2 >= 0; num2--)
		{
			if (InGameMgr.Instance.List_Enemy[num2].NowState != ChrState.dead && !InGameMgr.Instance.List_Enemy[num2].Equals(this) && !InGameMgr.Instance.List_Enemy[num2].Equals(_summonChr) && bounds.Intersects(InGameMgr.Instance.List_Enemy[num2].Collider_Body.bounds))
			{
				Debug.Log("CheckAbleSummon Intersects Enemy!");
				return true;
			}
		}
		for (int num3 = InGameMgr.Instance.List_Alliance.Count - 1; num3 >= 0; num3--)
		{
			if (InGameMgr.Instance.List_Alliance[num3].NowState != ChrState.dead && !InGameMgr.Instance.List_Alliance[num3].Equals(this) && !InGameMgr.Instance.List_Alliance[num3].Equals(_summonChr) && bounds.Intersects(InGameMgr.Instance.List_Alliance[num3].Collider_Body.bounds))
			{
				Debug.Log("CheckAbleSummon Intersects Allience!");
				return true;
			}
		}
		return false;
	}

	private void SetAtk_Invoke()
	{
		if (NowState != ChrState.dead)
		{
			left_AddAtk--;
			SetAnimaton(ChrBattleAniName[2]);
			ShootBullet();
		}
	}

	private void SetSkillAtk_Invoke()
	{
		if (NowState != ChrState.dead)
		{
			left_AddSkillAtk--;
			SetAnimaton(ChrBattleAniName[2]);
			ShootBullet(true);
		}
	}

	private void MultiSectorShot(bool _isSkill = false)
	{
		float lookAngle = LookAngle;
		int num = 0;
		Transform shotPoolTrans = null;
		List<Ctr_Bullet> list = null;
		ShotTypeTableData shotTypeTableData;
		if (_isSkill)
		{
			num = left_AddSkillAtk;
			shotTypeTableData = DataChrInfo.skill_shotInfo;
			shotPoolTrans = Trans_PoolSkillBullet;
			list = List_SkillShotBullet;
		}
		else
		{
			num = left_AddAtk;
			shotTypeTableData = DataChrInfo.shotInfo;
			shotPoolTrans = Trans_PoolBullet;
			list = List_ShotBullet;
		}
		List<Vector3> list2 = new List<Vector3>();
		List<Quaternion> list3 = new List<Quaternion>();
		float num2 = ((shotTypeTableData.ShotShape_ != 2) ? (360f / (float)(num + 1)) : shotTypeTableData.ShotAngle_);
		if (num % 2 == 0)
		{
			list3.Add(Collider_Body.transform.rotation);
			list2.Add(Collider_Body.transform.rotation * (Vector3.up * shotTypeTableData.ShotRange_) + shotPoolTrans.position);
			for (int i = 0; i < num / 2; i++)
			{
				Quaternion quaternion = Quaternion.Euler(0f, 0f, lookAngle + num2 + num2 * (float)i);
				list3.Add(quaternion);
				list2.Add(quaternion * (Vector3.up * shotTypeTableData.ShotRange_) + shotPoolTrans.position);
				Quaternion quaternion2 = Quaternion.Euler(0f, 0f, lookAngle - num2 - num2 * (float)i);
				list3.Add(quaternion2);
				list2.Add(quaternion2 * (Vector3.up * shotTypeTableData.ShotRange_) + shotPoolTrans.position);
			}
		}
		else
		{
			int num3 = (num + 1) / 2;
			for (int j = 0; j < num3; j++)
			{
				Quaternion quaternion3 = Quaternion.Euler(0f, 0f, lookAngle + num2 * 0.5f + num2 * (float)j);
				list3.Add(quaternion3);
				list2.Add(quaternion3 * (Vector3.up * shotTypeTableData.ShotRange_) + shotPoolTrans.position);
				Quaternion quaternion4 = Quaternion.Euler(0f, 0f, lookAngle - num2 * 0.5f - num2 * (float)j);
				list3.Add(quaternion4);
				list2.Add(quaternion4 * (Vector3.up * shotTypeTableData.ShotRange_) + shotPoolTrans.position);
			}
		}
		if (shotPoolTrans.childCount < list2.Count)
		{
			Debug.Log(string.Format("shotPoolTrans child not enough : {0}, isSkill = {1}", ChrID, _isSkill.ToString()));
			return;
		}
		for (int k = 0; k < list2.Count; k++)
		{
			Ctr_Bullet ctr_Bullet = null;
			for (int l = 0; l < list.Count; l++)
			{
				if (list[l].transform.Equals(shotPoolTrans.GetChild(0)))
				{
					ctr_Bullet = list[l];
					break;
				}
			}
			if (ServerConnectMgr.Instance.DevRoomActive)
			{
				ctr_Bullet.bullet_idx = ++Cnt_TotalBulletShot;
			}
			Transform nowBulletTrans = ctr_Bullet.transform;
			nowBulletTrans.position = shotPoolTrans.position;
			nowBulletTrans.SetParent(InGameMgr.Instance.Trans_NodeBullet);
			nowBulletTrans.rotation = list3[k];
			nowBulletTrans.DOMove(list2[k], shotTypeTableData.ShotSpeed_ * CustomShotSpeedRate).SetEase(Ease.Linear).OnComplete(() =>
			{
				nowBulletTrans.SetParent(shotPoolTrans);
			});
		}
	}

	public void FixPos_CollisionStatic(Bounds _staticBounds)
	{
		if (AutoTargeting)
		{
			return;
		}
		Vector2 vector = base.transform.position;
		bool flag = false;
		bool flag2 = false;
		for (float num = 1f; num > 0f; num -= 0.1f)
		{
			flag = _staticBounds.Intersects(new Bounds(new Vector3(vector.x, vector.y, _staticBounds.center.z), new Vector3(Collider_Body.bounds.size.x, Collider_Body.bounds.size.y * num, 0f)));
			flag2 = _staticBounds.Intersects(new Bounds(new Vector3(vector.x, vector.y, _staticBounds.center.z), new Vector3(Collider_Body.bounds.size.x * num, Collider_Body.bounds.size.y, 0f)));
			if (flag != flag2)
			{
				break;
			}
		}
		if (flag)
		{
			if (Collider_Body.bounds.center.x > _staticBounds.center.x && _staticBounds.center.x + _staticBounds.extents.x > Collider_Body.bounds.center.x - Collider_Body.bounds.extents.x)
			{
				vector.x = _staticBounds.center.x + _staticBounds.extents.x + Collider_Body.bounds.extents.x;
				if (AutoTargeting)
				{
					vector.x = _staticBounds.center.x + _staticBounds.extents.x + Collider_Body.bounds.size.x;
				}
			}
			else if (Collider_Body.bounds.center.x < _staticBounds.center.x && _staticBounds.center.x - _staticBounds.extents.x < Collider_Body.bounds.center.x + Collider_Body.bounds.extents.x)
			{
				vector.x = _staticBounds.center.x - _staticBounds.extents.x - Collider_Body.bounds.extents.x;
				if (AutoTargeting)
				{
					vector.x = _staticBounds.center.x - _staticBounds.extents.x - Collider_Body.bounds.size.x;
				}
			}
		}
		else if (flag2)
		{
			if (Collider_Body.bounds.center.y > _staticBounds.center.y && _staticBounds.center.y + _staticBounds.extents.y > Collider_Body.bounds.center.y - Collider_Body.bounds.extents.y)
			{
				vector.y = _staticBounds.center.y + _staticBounds.extents.y + Collider_Body.bounds.extents.y;
				if (AutoTargeting)
				{
					vector.y = _staticBounds.center.y + _staticBounds.extents.y + Collider_Body.bounds.size.y;
				}
			}
			else if (Collider_Body.bounds.center.y < _staticBounds.center.y && _staticBounds.center.y - _staticBounds.extents.y < Collider_Body.bounds.center.y + Collider_Body.bounds.extents.y)
			{
				vector.y = _staticBounds.center.y - _staticBounds.extents.y - Collider_Body.bounds.extents.y;
				if (AutoTargeting)
				{
					vector.y = _staticBounds.center.y - _staticBounds.extents.y - Collider_Body.bounds.size.y;
				}
			}
		}
		base.transform.position = vector;
	}

	public void FixPos_CollisionStatic(Collider2D _staticCol)
	{
		if (AutoTargeting)
		{
			return;
		}
		Vector2 vector = base.transform.position;
		RaycastHit2D[] array = new RaycastHit2D[2];
		ContactFilter2D contactFilter = default(ContactFilter2D);
		contactFilter.useLayerMask = true;
		contactFilter.SetLayerMask(LayerMask.GetMask("Ground"));
		contactFilter.useTriggers = true;
		contactFilter.useDepth = false;
		bool flag = false;
		bool flag2 = false;
		bool flag3 = false;
		bool flag4 = false;
		int num = 0;
		for (float num2 = 1f; num2 > 0f; num2 -= 0.1f)
		{
			flag = (flag2 = (flag3 = (flag4 = false)));
			int num3 = 0;
			array = new RaycastHit2D[2];
			num = Collider_Body.Raycast(new Vector2(-1f, 0f), contactFilter, array, Collider_Body.bounds.extents.x * num2);
			if (num > 0)
			{
				for (int i = 0; i < num; i++)
				{
					if (array[i].collider.Equals(_staticCol))
					{
						flag = true;
						num3++;
						break;
					}
				}
			}
			array = new RaycastHit2D[2];
			num = Collider_Body.Raycast(new Vector2(1f, 0f), contactFilter, array, Collider_Body.bounds.extents.x * num2);
			if (num > 0)
			{
				for (int j = 0; j < num; j++)
				{
					if (array[j].collider.Equals(_staticCol))
					{
						flag2 = true;
						num3++;
						break;
					}
				}
			}
			array = new RaycastHit2D[2];
			num = Collider_Body.Raycast(new Vector2(0f, -1f), contactFilter, array, Collider_Body.bounds.extents.y * num2);
			if (num > 0)
			{
				for (int k = 0; k < num; k++)
				{
					if (array[k].collider.Equals(_staticCol))
					{
						flag4 = true;
						num3++;
						break;
					}
				}
			}
			array = new RaycastHit2D[2];
			num = Collider_Body.Raycast(new Vector2(0f, 1f), contactFilter, array, Collider_Body.bounds.extents.y * num2);
			if (num > 0)
			{
				for (int l = 0; l < num; l++)
				{
					if (array[l].collider.Equals(_staticCol))
					{
						flag3 = true;
						num3++;
						break;
					}
				}
			}
			if (num3 == 1)
			{
				break;
			}
		}
		float num4 = _staticCol.Distance(Collider_Body).distance * 0.5f;
		if (AutoTargeting)
		{
			num4 = _staticCol.Distance(Collider_Body).distance * 5f;
			base.transform.DOKill();
			SetChrState(ChrState.idle);
		}
		if (flag)
		{
			vector.x += 0f - num4;
		}
		else if (flag2)
		{
			vector.x += num4;
		}
		else if (flag3)
		{
			vector.y += num4;
		}
		else if (flag4)
		{
			vector.y += 0f - num4;
		}
		if (AutoTargeting)
		{
			SetMoveDestination(vector);
		}
		else
		{
			base.transform.position = new Vector3(vector.x, vector.y, vector.y * 0.01f);
		}
	}

	private bool CheckHidingState()
	{
		if (List_SawGrass.Count == 0)
		{
			return false;
		}
		bool flag = true;
		int sideCount = TR_ChrSidePoint.childCount;
		for (int i = 0; i < sideCount; i++)
		{
			bool flag2 = false;
			Vector3 point = TR_ChrSidePoint.GetChild(i).position;
			for (int j = 0; j < List_SawGrass.Count; j++)
			{
				if (List_SawGrass[j].OverlapPointCheck(point))
				{
					flag2 = true;
					break;
				}
			}
			if (!flag2)
			{
				flag = false;
				break;
			}
		}
		if (flag && InGameMgr.Instance.NowGameMode != InGameMgr.GameMode.BR)
		{
			List<Ctr_Chr> list = null;
			list = ((!InGameMgr.Instance.List_Alliance.Contains(this)) ? InGameMgr.Instance.List_Alliance : InGameMgr.Instance.List_Enemy);
			for (int k = 0; k < list.Count; k++)
			{
				if (FoundHideGrass(list[k].List_SawGrass))
				{
					flag = false;
					break;
				}
			}
		}
		return flag;
	}

	public void AddHideGrass(Ctr_Grass _grass)
	{
		if (!List_HidingGrass.Contains(_grass))
		{
			List_HidingGrass.Add(_grass);
		}
	}

	public void RemoveHideGrass(Ctr_Grass _grass)
	{
		if (List_HidingGrass.Contains(_grass))
		{
			List_HidingGrass.Remove(_grass);
		}
	}

	public void AddSawGrass(Ctr_Grass _grass)
	{
		if (!List_SawGrass.Contains(_grass))
		{
			List_SawGrass.Add(_grass);
		}
		isHide = CheckHidingState();
	}

	public void RemoveSawGrass(Ctr_Grass _grass)
	{
		if (List_SawGrass.Contains(_grass))
		{
			List_SawGrass.Remove(_grass);
		}
		isHide = CheckHidingState();
	}

	public bool FoundHideGrass(List<Ctr_Grass> _sawGrass)
	{
		if (_sawGrass.Count == 0)
		{
			return false;
		}
		bool flag = false;
		for (int i = 0; i < TR_ChrSidePoint.childCount; i++)
		{
			for (int j = 0; j < _sawGrass.Count; j++)
			{
				if (_sawGrass[j].OverlapPointCheck(TR_ChrSidePoint.GetChild(i).position))
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				break;
			}
		}
		return flag;
	}

	private bool CheckOverlapBody(Collider2D _body)
	{
		if (_body == null)
		{
			return false;
		}
		if (Vector2.Distance(_body.bounds.center, base.transform.position) > Collider_Targeting.bounds.size.x)
		{
			return false;
		}
		Bounds_Targeting.center = Collider_Targeting.bounds.center;
		return Bounds_Targeting.Intersects(_body.bounds);
	}

	private void FindCloserChest()
	{
		var game = InGameMgr.Instance;
		Vector2 origin = transform.position;
		bool enemy = game.List_Enemy.Contains(this);
		bool ally = game.List_Alliance.Contains(this);
		float radius = 6f;
		if (game.NowGameMode == InGameMgr.GameMode.BR && enemy && TargetChr != null
			&& string.IsNullOrEmpty(ServerConnectMgr.Instance.UserGsn))
			radius = Mathf.Min(radius, Chest_noneTarget_Dist);
		float best = TargetChest == null ? float.PositiveInfinity
			: ((Vector2)TargetChest.transform.position - origin).sqrMagnitude;
		for (int i = game.List_Chest.Count - 1; i >= 0; i--)
		{
			var chest = game.List_Chest[i];
			if (chest == TargetChest || chest.NowState == Ctr_Chest.ChestState.hide || !chest.gameObject.activeInHierarchy) continue;
			var type = chest.NowChestType;
			if (type != Ctr_Chest.ChestType.neutral && type != Ctr_Chest.ChestType.posion_only
				&& type != Ctr_Chest.ChestType.jam_only && !(ally && type == Ctr_Chest.ChestType.enemy)
				&& !(enemy && type == Ctr_Chest.ChestType.alliance)) continue;
			float distance = ((Vector2)chest.transform.position - origin).sqrMagnitude;
			if (distance > radius * radius || distance >= best) continue;
			TargetChest = chest;
			best = distance;
		}
	}

	private void CheckTargeting()
	{
		if (!AutoTargeting || NowState == ChrState.dead || Collider_Targeting == null)
		{
			return;
		}
		if (NowChrType == ChrType.Character)
		{
			if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.BR && string.IsNullOrEmpty(ServerConnectMgr.Instance.UserGsn) && TargetChr != null && TargetChest != null && InGameMgr.Instance.List_Enemy.Contains(this) && Vector2.Distance(base.transform.position, TargetChest.transform.position) > Chest_noneTarget_Dist)
			{
				TargetChest = null;
			}
			else if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TJB && Cnt_HasJam > 7 && TargetChest != null && Vector2.Distance(base.transform.position, TargetChest.transform.position) > 2f && (InGameMgr.Instance.List_Alliance.Contains(this) || (NetDataMgr.Instance.MyUserInfo_.level_ >= JsonTableMgr.inst_.common_.GetBeginner_Level(0) && Cnt_HasJam > 9)))
			{
				TargetChest = null;
			}
			FindCloserChest();
		}
		Ctr_Chr targetChr = TargetChr;
		if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.BR)
		{
			if (InGameMgr.Instance.List_Enemy.Contains(this))
			{
				if (string.IsNullOrEmpty(ServerConnectMgr.Instance.UserGsn))
				{
					for (int i = 0; i < InGameMgr.Instance.List_Alliance.Count; i++)
					{
						if (InGameMgr.Instance.List_Alliance[i].NowState == ChrState.dead || (TargetChr != null && InGameMgr.Instance.List_Alliance[i].Equals(TargetChr)))
						{
							continue;
						}
						if (InGameMgr.Instance.List_Alliance[i].isHide)
						{
							if (InGameMgr.Instance.List_Alliance[i].FoundHideGrass(List_SawGrass) && (TargetChr == null || (TargetChr != null && Vector2.Distance(TargetChr.transform.position, base.transform.position) > BR_noneTarget_Dist)))
							{
								TargetChr = InGameMgr.Instance.List_Alliance[i];
							}
						}
						else if (TargetChr == null || (TargetChr != null && Vector2.Distance(TargetChr.transform.position, base.transform.position) > BR_noneTarget_Dist))
						{
							TargetChr = InGameMgr.Instance.List_Alliance[i];
						}
					}
				}
				else
				{
					for (int j = 0; j < InGameMgr.Instance.List_Alliance.Count; j++)
					{
						if (InGameMgr.Instance.List_Alliance[j].NowState == ChrState.dead || (TargetChr != null && InGameMgr.Instance.List_Alliance[j].Equals(TargetChr)) || !CheckOverlapBody(InGameMgr.Instance.List_Alliance[j].Collider_Body))
						{
							continue;
						}
						if (InGameMgr.Instance.List_Alliance[j].isHide)
						{
							if (InGameMgr.Instance.List_Alliance[j].FoundHideGrass(List_SawGrass) && (TargetChr == null || (TargetChr != null && Vector2.Distance(InGameMgr.Instance.List_Alliance[j].transform.position, base.transform.position) < Vector2.Distance(TargetChr.transform.position, base.transform.position))))
							{
								TargetChr = InGameMgr.Instance.List_Alliance[j];
							}
						}
						else if (TargetChr == null || (TargetChr != null && Vector2.Distance(InGameMgr.Instance.List_Alliance[j].transform.position, base.transform.position) < Vector2.Distance(TargetChr.transform.position, base.transform.position)))
						{
							TargetChr = InGameMgr.Instance.List_Alliance[j];
						}
					}
				}
			}
			for (int k = 0; k < InGameMgr.Instance.List_Enemy.Count; k++)
			{
				if (InGameMgr.Instance.List_Enemy[k].NowState == ChrState.dead || InGameMgr.Instance.List_Enemy[k].Equals(this) || (TargetChr != null && InGameMgr.Instance.List_Enemy[k].Equals(TargetChr)) || (NowChrType != ChrType.Character && OwnerChr != null && (OwnerChr == InGameMgr.Instance.List_Enemy[k] || (InGameMgr.Instance.List_Enemy[k].NowChrType != ChrType.Character && InGameMgr.Instance.List_Enemy[k].OwnerChr != null && InGameMgr.Instance.List_Enemy[k].OwnerChr == OwnerChr))) || (InGameMgr.Instance.List_Enemy[k].NowChrType != ChrType.Character && InGameMgr.Instance.List_Enemy[k].OwnerChr != null && InGameMgr.Instance.List_Enemy[k].OwnerChr == this) || (string.IsNullOrEmpty(ServerConnectMgr.Instance.UserGsn) && Vector2.Distance(InGameMgr.Instance.List_Enemy[k].transform.position, base.transform.position) > BR_noneTarget_Dist) || !CheckOverlapBody(InGameMgr.Instance.List_Enemy[k].Collider_Body))
				{
					continue;
				}
				if (InGameMgr.Instance.List_Enemy[k].isHide)
				{
					if (InGameMgr.Instance.List_Enemy[k].FoundHideGrass(List_SawGrass) && (TargetChr == null || (TargetChr != null && Vector2.Distance(InGameMgr.Instance.List_Enemy[k].transform.position, base.transform.position) < Vector2.Distance(TargetChr.transform.position, base.transform.position))))
					{
						TargetChr = InGameMgr.Instance.List_Enemy[k];
					}
				}
				else if (TargetChr == null || (TargetChr != null && Vector2.Distance(InGameMgr.Instance.List_Enemy[k].transform.position, base.transform.position) < Vector2.Distance(TargetChr.transform.position, base.transform.position)))
				{
					TargetChr = InGameMgr.Instance.List_Enemy[k];
				}
			}
		}
		else if ((InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TJB && base.transform.position.y > -15f && base.transform.position.y < 15f && InGameMgr.Instance.List_Alliance.Contains(this) && Cnt_HasJam > 7) || (NetDataMgr.Instance.MyUserInfo_.level_ >= JsonTableMgr.inst_.common_.GetBeginner_Level(0) && Cnt_HasJam > 9))
		{
			if (TargetChr != null)
			{
				if (ServerConnectMgr.Instance.isTeamA)
				{
					if (InGameMgr.Instance.List_Alliance.Contains(this) && base.transform.position.y > -15f)
					{
						TargetChr = null;
					}
					else if (!InGameMgr.Instance.List_Alliance.Contains(this) && base.transform.position.y < 15f)
					{
						TargetChr = null;
					}
				}
				else if (InGameMgr.Instance.List_Alliance.Contains(this) && base.transform.position.y < 15f)
				{
					TargetChr = null;
				}
				else if (!InGameMgr.Instance.List_Alliance.Contains(this) && base.transform.position.y > -15f)
				{
					TargetChr = null;
				}
				if (TargetChr == null && NowState == ChrState.move)
				{
					SetChrState(ChrState.idle);
				}
			}
		}
		else if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TJB && Cnt_HasJam < 3 && ((InGameMgr.Instance.Point_Enemy > 9 && InGameMgr.Instance.List_Alliance.Contains(this)) || (InGameMgr.Instance.Point_Alliance > 9 && InGameMgr.Instance.List_Enemy.Contains(this))))
		{
			if (InGameMgr.Instance.List_Alliance.Contains(this))
			{
				for (int l = 0; l < InGameMgr.Instance.List_Enemy.Count; l++)
				{
					if (InGameMgr.Instance.List_Enemy[l].NowState == ChrState.dead || InGameMgr.Instance.List_Enemy[l].isHide)
					{
						continue;
					}
					if (Vector2.Distance(InGameMgr.Instance.List_Enemy[l].transform.position, base.transform.position) < 4f)
					{
						TargetChr = InGameMgr.Instance.List_Enemy[l];
					}
					else
					{
						if (!(TargetChr == null) && (!(TargetChr != null) || InGameMgr.Instance.List_Enemy[l].Cnt_HasJam < TargetChr.Cnt_HasJam))
						{
							continue;
						}
						if (TargetChr != null && TargetChr.Cnt_HasJam == 0)
						{
							if (Vector2.Distance(InGameMgr.Instance.List_Enemy[l].transform.position, base.transform.position) > Vector2.Distance(TargetChr.transform.position, base.transform.position))
							{
								TargetChr = InGameMgr.Instance.List_Enemy[l];
							}
						}
						else
						{
							TargetChr = InGameMgr.Instance.List_Enemy[l];
						}
					}
				}
			}
			else
			{
				for (int m = 0; m < InGameMgr.Instance.List_Alliance.Count; m++)
				{
					if (InGameMgr.Instance.List_Alliance[m].NowState == ChrState.dead || InGameMgr.Instance.List_Alliance[m].isHide)
					{
						continue;
					}
					if (Vector2.Distance(InGameMgr.Instance.List_Alliance[m].transform.position, base.transform.position) < 4f)
					{
						TargetChr = InGameMgr.Instance.List_Alliance[m];
					}
					else
					{
						if (!(TargetChr == null) && (!(TargetChr != null) || InGameMgr.Instance.List_Alliance[m].Cnt_HasJam < TargetChr.Cnt_HasJam))
						{
							continue;
						}
						if (TargetChr != null && TargetChr.Cnt_HasJam == 0)
						{
							if (Vector2.Distance(InGameMgr.Instance.List_Alliance[m].transform.position, base.transform.position) > Vector2.Distance(TargetChr.transform.position, base.transform.position))
							{
								TargetChr = InGameMgr.Instance.List_Alliance[m];
							}
						}
						else
						{
							TargetChr = InGameMgr.Instance.List_Alliance[m];
						}
					}
				}
			}
		}
		else if (InGameMgr.Instance.List_Alliance.Contains(this))
		{
			for (int n = 0; n < InGameMgr.Instance.List_Enemy.Count; n++)
			{
				if (InGameMgr.Instance.List_Enemy[n].NowState != ChrState.dead && (!(TargetChr != null) || !InGameMgr.Instance.List_Enemy[n].Equals(TargetChr)) && !InGameMgr.Instance.List_Enemy[n].isHide)
				{
					if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TDB && Vector2.Distance(base.transform.position, InGameMgr_TDB.Instance_.TowerAlliance.transform.position) < 7f && Vector2.Distance(InGameMgr.Instance.List_Enemy[n].transform.position, InGameMgr_TDB.Instance_.TowerAlliance.transform.position) < 6f && (TargetChr == null || Vector2.Distance(TargetChr.transform.position, InGameMgr_TDB.Instance_.TowerAlliance.transform.position) > 6f))
					{
						TargetChr = InGameMgr.Instance.List_Enemy[n];
					}
					else if (CheckOverlapBody(InGameMgr.Instance.List_Enemy[n].Collider_Body) && (TargetChr == null || (TargetChr != null && Vector2.Distance(InGameMgr.Instance.List_Enemy[n].transform.position, base.transform.position) < Vector2.Distance(TargetChr.transform.position, base.transform.position))))
					{
						TargetChr = InGameMgr.Instance.List_Enemy[n];
					}
				}
			}
		}
		else
		{
			for (int num2 = 0; num2 < InGameMgr.Instance.List_Alliance.Count; num2++)
			{
				if (InGameMgr.Instance.List_Alliance[num2].NowState != ChrState.dead && (!(TargetChr != null) || !InGameMgr.Instance.List_Alliance[num2].Equals(TargetChr)) && !InGameMgr.Instance.List_Alliance[num2].isHide)
				{
					if (InGameMgr.Instance.NowGameMode == InGameMgr.GameMode.TDB && NetDataMgr.Instance.MyUserInfo_.level_ >= JsonTableMgr.inst_.common_.GetBeginner_Level(0) && Vector2.Distance(base.transform.position, InGameMgr_TDB.Instance_.TowerEnemy.transform.position) < 7f && Vector2.Distance(InGameMgr.Instance.List_Alliance[num2].transform.position, InGameMgr_TDB.Instance_.TowerEnemy.transform.position) < 6f && (TargetChr == null || Vector2.Distance(TargetChr.transform.position, InGameMgr_TDB.Instance_.TowerEnemy.transform.position) > 6f))
					{
						TargetChr = InGameMgr.Instance.List_Alliance[num2];
					}
					else if (CheckOverlapBody(InGameMgr.Instance.List_Alliance[num2].Collider_Body) && (TargetChr == null || (TargetChr != null && Vector2.Distance(InGameMgr.Instance.List_Alliance[num2].transform.position, base.transform.position) < Vector2.Distance(TargetChr.transform.position, base.transform.position))))
					{
						TargetChr = InGameMgr.Instance.List_Alliance[num2];
					}
				}
			}
		}
		if (((targetChr == null && TargetChr != null) || (targetChr != null && TargetChr != null && !targetChr.Equals(TargetChr))) && NowState == ChrState.move)
		{
			SetChrState(ChrState.idle);
		}
	}

	private bool CheckTargetAblePath(Bounds _targetBounds)
	{
		if (DataChrInfo.shotInfo.ShotShape_ == 4 || NowChrType != ChrType.Character)
		{
			return true;
		}
		if (!ExistWallBetweenPos(_targetBounds.center, true))
		{
			return true;
		}
		return false;
	}
}
