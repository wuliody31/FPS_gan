using System;
using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>
    /// 战斗数值的唯一来源（CLAUDE.md 铁律 6：敌人 / 队友 / Director 数值走 ScriptableObject）。
    /// 资产在 Assets/Data/CombatConfig.asset，Play 途中改它立即生效，重建场景也不会丢。
    /// 注意：下面的字段初始值只在"新建资产"时用一次；资产建好之后，以资产里的值为准。
    /// </summary>
    [CreateAssetMenu(menuName = "FPSGan/Combat Config", fileName = "CombatConfig")]
    public class CombatConfig : ScriptableObject
    {
        public PlayerTuning player = new PlayerTuning();
        public DogTuning dog = new DogTuning();
        public DroneTuning drone = new DroneTuning();
        public EliteTuning elite = new EliteTuning();
        public GunnerTuning gunner = new GunnerTuning();
        public MateTuning mate = new MateTuning();
        public SupportTuning support = new SupportTuning();
        public SquadTuning squad = new SquadTuning();
        public RelayTuning relay = new RelayTuning();
        public ExfilTuning exfil = new ExfilTuning();
        public AlarmTuning alarm = new AlarmTuning();
        public DirectorTuning director = new DirectorTuning();
        public FeelTuning feel = new FeelTuning();
        public AirdropTuning airdrop = new AirdropTuning();
    }

    /// <summary>玩家（SPEC §5.1、§7.5）。</summary>
    [Serializable]
    public class PlayerTuning
    {
        public static readonly PlayerTuning Default = new PlayerTuning();

        [Header("生命与移动")]
        public float maxHP = 100f;
        public float walkSpeed = 5f;
        public float sprintSpeed = 7f;
        public float crouchSpeed = 2.5f;
        [Tooltip("开镜时的移动速度")]
        public float aimMoveSpeed = 3f;
        [Tooltip("跳多高（米），空格键。0.7 是有意压在矮掩体（1.1 m）和箱子（1.2–1.3 m）以下的：跳不上掩体顶和箱顶，\n" +
                 "和瞬移信标「上不了箱顶」是同一条规矩——人站到狗够不着的地方，狗就废了。狗的扑咬、迫击炮红圈、震地都只看水平距离，跳起来躲不掉")]
        public float jumpHeight = 0.7f;
        [Tooltip("鼠标灵敏度的基准（度 / 鼠标计数）。玩家在游戏里选的是它的倍率，见下面三个数和 LookSettings")]
        public float mouseSensitivity = 0.12f;
        [Tooltip("玩家能选的灵敏度倍率下限（[ 键往下调）。0.3 = 基准的三成：高 DPI 鼠标、喜欢大臂甩的人用")]
        public float sensitivityMin = 0.3f;
        [Tooltip("倍率上限（] 键往上调）。3 = 基准的三倍：低 DPI 鼠标、小桌面用。再高转一圈只要挪两三厘米，瞄不住")]
        public float sensitivityMax = 3f;
        [Tooltip("每按一下改多少倍率。0.1：从下限到上限 27 格，相邻两格的差别刚好感觉得出来")]
        public float sensitivityStep = 0.1f;

        [Header("步枪")]
        public float rifleDamage = 20f;
        public float roundsPerMinute = 600f;
        public int magSize = 30;
        public int reserveAmmo = 90;
        public float reloadTime = 2f;
        public float range = 150f;

        [Header("散布（度）")]
        [Tooltip("腰射、站定、第一发的散布")]
        public float hipSpreadDeg = 1.2f;
        public float adsSpreadMultiplier = 0.5f;
        public float moveSpreadMultiplier = 1.4f;
        public float crouchSpreadMultiplier = 0.8f;
        [Tooltip("人在空中（跳起来 / 掉下去）时的散布倍率，盖过移动和蹲的倍率：跳着打不准")]
        public float airSpreadMultiplier = 2f;
        [Tooltip("连射时每发增加的散布。600 RPM 下每秒 10 发，要大于每秒恢复量才积累得起来")]
        public float bloomPerShot = 0.4f;
        public float bloomMax = 3f;
        [Tooltip("每秒恢复多少度（开火时也在恢复）")]
        public float bloomRecovery = 2.5f;

        [Header("开镜")]
        [Tooltip("开镜后的视野（度）。腰射是 60；33 约等于 2 倍放大。40 时试玩反馈「不明显」")]
        public float adsFov = 33f;
        [Tooltip("举枪到位需要的秒数")]
        public float adsTime = 0.15f;

        [Header("后坐力（度）")]
        [Tooltip("每发镜头上跳。0.7 配回正 9 时连射 8 发只累积 0.8°，试玩反馈「不明显」")]
        public float recoilPitch = 1.1f;
        public float recoilYaw = 0.45f;
        public float adsRecoilMultiplier = 0.65f;
        [Tooltip("镜头回正的速度，越大回得越快。小了才累积得起来")]
        public float recoilReturn = 4f;
        [Tooltip("每发上跳里不会自己回正的比例：这部分要玩家自己往下压枪")]
        [Range(0f, 1f)] public float recoilPermanentFraction = 0.2f;
        [Tooltip("会回正的那部分最多累积到多少度")]
        public float recoilMaxClimb = 10f;
        [Tooltip("每发镜头左右晃一下的幅度（度）")]
        public float recoilRoll = 0.5f;
        [Tooltip("每发视野瞬间放宽多少度，随即收回（枪口冲击感）。v0.9.2 试玩反馈「打击感再强一些」：1.2 → 1.8")]
        public float fovKick = 1.8f;

        [Header("猛击与处决（SPEC §7.5）")]
        [Tooltip("猛击距离。实际够得着约 1.1 倍 + 目标半径；要盖住狗前摇时站的位置（dog.windupCloseDistance）")]
        public float slamRange = 2.8f;
        public float slamWindup = 0.15f;
        public float slamDamage = 25f;
        public float slamCooldown = 2f;
        [Tooltip("弹反的判定距离（正面 ±70° 内）。比猛击本身远：狗在 3 m 多外蓄力，玩家往往还在后退")]
        public float parryRange = 5f;
        [Tooltip("完美猛击返还的弹药。SPEC 写的是掉落弹药包，这里直接入备弹")]
        public int perfectSlamAmmo = 10;
        public float executeHoldTime = 0.5f;
        public float executeRange = 1.6f;
        public int executeAmmoRefund = 15;
        [Tooltip("一局里处决最多返还多少发")]
        public int executeAmmoCap = 60;

        [Header("EMP 手雷（SPEC §7.6）")]
        [Tooltip("开局带几个。SPEC 没规定，先定 1 个：让玩家早点认识这个工具")]
        public int empStart = 1;
        public int empMax = 2;
        [Tooltip("抬手时间，期间不能开火")]
        public float empRaiseTime = 0.5f;
        public float empFuse = 1.2f;
        public float empRadius = 6f;
        [Tooltip("脉冲是一个竖着的圆柱：水平按半径算，上下各能打这么高。扔在地上也够得着头顶 6–9 m 的无人机")]
        public float empHeight = 10f;
        [Tooltip("出手速度（m/s）；另有一点向上的初速")]
        public float empThrowSpeed = 15f;
        [Tooltip("脉冲对范围内敌人的伤害（落点处），只伤敌人。40 小于狗和枪兵的 60 HP：炸不死满血的，「瘫痪 → 处决」这条链还在；打残了的直接带走")]
        public float empDamage = 40f;
        [Tooltip("半径边缘的伤害是落点处的这个比例，中间线性过渡")]
        [Range(0f, 1f)] public float empDamageEdge = 0.5f;

        [Header("瞬移信标（T）：扔出去，落地的那一刻把人传到落点")]
        [Tooltip("开局带几个。v0.9.1 试玩反馈\"瞬移增加至三个\"：1 → 3，开局就是满的")]
        public int blinkStart = 3;
        [Tooltip("最多带几个（精英战利品箱补到这个数为止）。v0.9.1：2 → 3")]
        public int blinkMax = 3;
        [Tooltip("抬手时间，期间不能开火。比 EMP 短：它是用来脱身的")]
        public float blinkRaiseTime = 0.25f;
        [Tooltip("出手速度（m/s）；另有一点向上的初速。16 时平着扔大约落在 15 m 外")]
        public float blinkThrowSpeed = 16f;
        [Tooltip("信标最多飞这么久；到点还没落地就按它正下方的地面算")]
        public float blinkMaxFlight = 1.5f;
        [Tooltip("落点周围这么远以内要有能站人的地方（NavMesh），否则这次不传送、信标返还。集装箱顶、围墙外都站不了人")]
        public float blinkSnapRadius = 3f;

        [Header("手电（L）")]
        [Tooltip("手电的亮度，坎德拉（= 1 m 处的 lux 数；月光是 8 lux）。玩家和两名队友的手电都用这个数。\n" +
                 "v0.9.1 试玩反馈\"主视角人物手电灯光太亮了\"：3600 → 900。900 = 3 m 处 100 lux、10 m 处 9 lux（和月光差不多）、15 m 以外基本看不出来")]
        public float flashlightIntensity = 900f;

        [Header("治疗针（SPEC §5.1）")]
        public int stimStart = 2;
        public int stimMax = 2;
        public float stimUseTime = 3f;
        public float stimHeal = 50f;
    }

    /// <summary>机器狗（SPEC §7.1、§7.4）。</summary>
    [Serializable]
    public class DogTuning
    {
        public static readonly DogTuning Default = new DogTuning();

        [Header("基础")]
        public float maxHP = 60f;
        [Tooltip("巡逻速度。要低于玩家的蹲行速度（2.5），否则蹲着永远追不上去处决")]
        public float patrolSpeed = 1.8f;
        [Tooltip("巡逻到路点后原地停多久再折返")]
        public float patrolPause = 2f;
        [Tooltip("追击速度。要高于玩家的冲刺速度（7），否则转身就跑就能甩掉，没有压迫感")]
        public float chaseSpeed = 9.5f;
        [Tooltip("起步 / 刹车的加速度。Unity 默认 8，狗要一秒才能跑起来，显得迟钝")]
        public float acceleration = 30f;
        public float angularSpeed = 540f;

        [Header("扑咬")]
        [Tooltip("多近开始前摇")]
        public float pounceRange = 4.2f;
        [Tooltip("前摇的前半段会继续贴近目标，贴到这个距离才站住。太近的话玩家来不及反应（试玩反馈），太远猛击够不着")]
        public float windupCloseDistance = 3.2f;
        [Tooltip("前摇总时长。0.4 时人来不及反应（试玩反馈）")]
        public float pounceWindup = 0.8f;
        [Tooltip("前摇的最后这段时间是弹反窗口（头部闪白）；扑咬方向也在窗口开始时锁定。要长于人的反应时间（约 0.25 s）")]
        public float parryWindowLast = 0.4f;
        [Tooltip("试玩反馈 20 偏高")]
        public float pounceDamage = 15f;
        public float pounceLungeSpeed = 13f;
        [Tooltip("扑咬的最短飞行时间；实际时间按拦截点的距离算")]
        public float pounceDuration = 0.35f;
        [Tooltip("一次扑咬最远扑多远。目标冲刺着直线跑开时会超出这个距离")]
        public float pounceMaxDistance = 7f;
        public float pounceHitRadius = 1.2f;
        [Tooltip("锁定扑咬方向时预判目标移动的程度：0 = 扑向目标当前位置（一直横移就躲得掉），1 = 完全预判（必须变向 / 急停才躲得掉）")]
        [Range(0f, 1f)] public float pounceLead = 1f;
        [Tooltip("扑完之后的收招时间。这段时间里狗会往后退到蓄力距离")]
        public float recoverTime = 0.5f;
        [Tooltip("收招 / 蓄力时离目标太近就以这个速度后退")]
        public float backOffSpeed = 6f;
        [Tooltip("两次扑咬之间的最短间隔。前摇加长了 0.4 s，这里相应缩短，一只狗的出手频率不变")]
        public float cooldown = 0.8f;

        [Header("受击")]
        [Tooltip("单次伤害达到这个值才会硬直。玩家步枪 20 能打出硬直，队友步枪 16 打不出")]
        public float staggerDamage = 18f;
        public float staggerTime = 0.3f;
        [Tooltip("一次硬直结束后，这段时间内不会再被打出硬直。太短的话连射能把狗定在原地，一只都跑不到跟前")]
        public float staggerImmunity = 2.5f;
        public float knockdownTime = 1.5f;
        [Tooltip("被 EMP 命中后瘫痪多久（SPEC §7.6）")]
        public float empParalysis = 3f;
        public float assassinMultiplier = 3f;
        public float knockdownMultiplier = 1.5f;

        [Header("侦测（SPEC §7.4）")]
        [Tooltip("视觉距离（灯亮）；枪声、爆炸也按这个半径传播")]
        public float detectionRadius = 25f;
        [Tooltip("断电且目标无光时的视觉距离")]
        public float blackoutVisionRadius = 10f;
        public float visionHalfAngle = 55f;
        [Tooltip("脚步声半径。蹲行的要小于处决距离 1.6 m，否则摸不到背后")]
        public float hearWalk = 5f;
        public float hearCrouch = 1.5f;
        public float hearSprint = 10f;
        [Tooltip("枪声 / 爆炸在多少秒内仍然能引来敌人")]
        public float loudMemory = 3f;

        [Header("警觉度：看见之后要盯这么久才确认")]
        [Tooltip("这个距离以内几乎立刻确认")]
        public float sightNearDistance = 6f;
        public float sightConfirmNear = 0.15f;
        [Tooltip("在视觉距离边缘需要盯的秒数")]
        public float sightConfirmFar = 1.5f;
        [Tooltip("目标蹲着时，确认所需时间乘以这个倍率")]
        public float crouchSightMultiplier = 1.6f;
        [Tooltip("警觉度到这个值时停下来盯着看")]
        public float stareThreshold = 0.5f;
        [Tooltip("看不见之后，警觉度从满降到 0 的秒数")]
        public float suspicionDecay = 2f;
        public float alertDelay = 0.3f;

        [Header("群体")]
        [Tooltip("自己发现目标的狗会嚎叫，叫来这个半径内还没察觉的同伴")]
        public float packCallRadius = 20f;
        public float packCallDelayMin = 0.3f;
        public float packCallDelayMax = 0.9f;
        [Tooltip("收到警报去搜索时，相对巡逻速度的倍率")]
        public float searchSpeedMultiplier = 1.8f;

        [Header("绕侧与穿插")]
        public float flankMinDist = 8f;
        public float flankMaxDist = 14f;
        public float flankAngle = 60f;
        [Tooltip("追击时左右穿插的幅度（米）；0 = 直线冲")]
        public float weaveAmplitude = 3.5f;
        [Tooltip("每秒穿插几个来回")]
        public float weaveFrequency = 1.1f;
        [Tooltip("离目标这么近之后不再穿插，直线扑上来")]
        public float weaveMinDist = 6f;
    }

    /// <summary>无人机（SPEC §7.2、§7.4）。</summary>
    [Serializable]
    public class DroneTuning
    {
        public static readonly DroneTuning Default = new DroneTuning();

        [Header("基础")]
        [Tooltip("步枪 3 发；未察觉时 ×3（60）仍然一枪一架。v0.9 试玩反馈「稍微强一些」：40 → 50")]
        public float maxHP = 50f;
        [Tooltip("速度变化的快慢（m/s²）。越小越飘")]
        public float acceleration = 14f;
        [Tooltip("任何时候都不低于这个高度：要高过最高的掩体（墙 3.2 m）")]
        public float minAltitude = 4f;

        [Header("巡逻 / 搜索（未察觉）")]
        public float patrolSpeed = 4f;
        public float patrolHeight = 8f;
        [Tooltip("到路点后悬停多久再折返")]
        public float patrolPause = 2f;
        [Tooltip("alert 之后离开固定路线，在这个半径里游荡")]
        public float searchRadius = 12f;
        public float searchSpeed = 6f;

        [Header("盘旋")]
        public float orbitRadiusMin = 12f;
        public float orbitRadiusMax = 18f;
        public float orbitHeightMin = 6f;
        public float orbitHeightMax = 9f;
        [Tooltip("绕目标飞的速度。太快的话人和 bot 都跟不上枪")]
        public float orbitSpeed = 6f;
        [Tooltip("发现目标 / 刷出来之后，至少盘旋这么久才第一次俯冲")]
        public float firstAttackDelay = 1.5f;

        [Header("俯冲点射")]
        [Tooltip("俯冲前的红光预警（SPEC §6.4）。这段时间它悬停不动，是最好打的时候")]
        public float warnTime = 0.6f;
        public int burstShots = 3;
        public float burstInterval = 0.15f;
        [Tooltip("v0.9：8 → 9（一轮 3 发从 24 到 27）")]
        public float bulletDamage = 9f;
        [Tooltip("弹道可见、可躲")]
        public float bulletSpeed = 60f;
        [Tooltip("对移动目标的预判程度。0.3 时自检实测：站着不动 3 发全中，从预警起横着走（5 m/s）3 发全空（按弹道算落在身后约 0.6 m，命中半径约 0.45 m）。0.5 时走路只差 0.45 m，正好等于命中半径，躲不躲得掉全看运气")]
        [Range(0f, 1f)] public float bulletLead = 0.3f;
        public float aimErrorDeg = 0.8f;
        public float diveSpeed = 14f;
        [Tooltip("俯冲到离目标这么远（水平）就不再靠近")]
        public float strafeStopDistance = 10f;
        public float strafeAltitude = 4.5f;
        [Tooltip("拉升之后多久才能再次俯冲。v0.9：3 → 2.5。预警时间（warnTime）和预判（bulletLead）没动：能不能躲掉的规则不变，只是来得勤一点、疼一点")]
        public float cooldown = 2.5f;

        [Header("侦测（SPEC §7.4）")]
        public float visionRadius = 35f;
        [Tooltip("断电且目标无光时的视觉距离")]
        public float blackoutVisionRadius = 15f;
        public float visionHalfAngle = 55f;
        public float hearWalk = 5f;
        public float hearCrouch = 1.5f;
        public float hearSprint = 10f;
        [Tooltip("枪声 / 爆炸的传播半径")]
        public float loudRadius = 35f;
        public float loudMemory = 3f;
        [Tooltip("这个距离以内几乎立刻确认")]
        public float sightNearDistance = 8f;
        public float sightConfirmNear = 0.3f;
        [Tooltip("在视觉距离边缘需要盯的秒数。比狗长：它看得远，要给潜行留余地")]
        public float sightConfirmFar = 2f;
        public float crouchSightMultiplier = 1.6f;
        public float suspicionDecay = 2f;
        public float assassinMultiplier = 3f;
        [Tooltip("自己发现目标后，叫醒这个半径内还没察觉的敌人")]
        public float callRadius = 25f;

        [Header("坠毁")]
        [Tooltip("坠落砸伤落点附近的敌人（SPEC §7.6）")]
        public float crashDamage = 20f;
        public float crashRadius = 3f;
    }

    /// <summary>精英「破城者」（SPEC §7.3、§4.1）。</summary>
    [Serializable]
    public class EliteTuning
    {
        public static readonly EliteTuning Default = new EliteTuning();

        [Header("基础")]
        [Tooltip("试玩反馈（2026-11-17）：精英强度不足。1200 -> 1400。v0.9.3 试玩反馈（2026-11-20）\"boss再增强一些，现在有点简单了\"：1400 -> 1800。\n" +
                 "到斩杀线（lastBulletBelow = 1/6，300 血）要打掉 1500：步枪打暴露的散热口每发 40，要 38 发")]
        public float maxHP = 2400f; // v0.9.7：1800 → 2400（用户："提高boss难度"）
        public float moveSpeed = 3f;
        [Tooltip("转身速度（度 / 秒）。很慢：贴到 5 m 内绕着跑就能绕到背后")]
        public float turnRate = 40f;
        [Tooltip("小队任何人进入守卫点（relay C）这个距离内，它就启动")]
        public float wakeRadius = 30f;
        [Tooltip("目标在这个距离以内就站住不追")]
        public float holdDistance = 18f;
        [Tooltip("最多离岗位这么远：它守的是 C 区，不会一路追出去")]
        public float leashRadius = 35f;

        [Header("护甲与散热口")]
        [Tooltip("散热口以外的部位（以及没暴露时的散热口）受到的伤害倍率。0.5 时队友一个人就能隔着护甲把它磨死（v0.6 的 bot 5 局都是这样）。0.3：玩家每发 6 点、队友每发 3.6 点，全部弹药打光也打不死，必须打散热口")]
        public float armorMultiplier = 0.3f;
        [Tooltip("暴露的散热口受到的伤害倍率")]
        public float ventMultiplier = 2f;
        [Tooltip("开炮时散热口暴露多久（从发射前 ventLead 秒算起）。这段时间它站住不动、不转身")]
        public float ventWindow = 1.5f;
        public float ventWindowEnraged = 2f;
        [Tooltip("散热口比炮弹出膛早打开这么久")]
        public float ventLead = 0.5f;
        [Tooltip("被 EMP 命中后瘫痪并暴露散热口多久（SPEC §7.6）")]
        public float empVentTime = 2.5f;

        [Header("迫击炮")]
        public float mortarDamage = 40f;
        public float mortarRadius = 4f;
        [Tooltip("预警圈出现到落地的秒数。走着的人 1.5 s 能走出 7.5 m，所以只有站着不动（读条）的人会挨炸")]
        public float mortarWarning = 1.5f;
        public float mortarInterval = 4.25f; // v0.9.7：5 → 4.25
        public float mortarIntervalEnraged = 3f; // v0.9.7：3.5 → 3
        [Tooltip("启动后多久打第一炮")]
        public float mortarFirstDelay = 2.5f;

        [Header("召唤")]
        public int summonCount = 3; // v0.9.7：2 → 3
        [Tooltip("狂暴之后一次召几只（v0.9.3：3）。第三只刷在它身后")]
        public int summonCountEnraged = 4; // v0.9.7：3 → 4
        public float summonCooldown = 20f;
        public float summonCooldownEnraged = 12f;
        [Tooltip("启动后多久第一次召唤")]
        public float summonFirstDelay = 8f;

        [Header("出招节奏（v0.7）")]
        [Tooltip("一次只做一个动作；两个动作之间至少隔这么久。太短的话招式连成一片，看不清、也没有还手的空档")]
        public float actionGap = 0.65f;
        public float actionGapEnraged = 0.4f;

        [Header("冲撞（v0.7）：横着闪开，它就冲到你身后、背对着你")]
        [Tooltip("目标在正前方这个距离范围内才会冲")]
        public float chargeMinRange = 7f;
        public float chargeMaxRange = 24f;
        [Tooltip("目标要在正前方这个半角以内。它转身慢，所以绕到侧后就不会被冲")]
        public float chargeArcDeg = 25f;
        [Tooltip("蓄力总时长：头灯白热，地上出现一条红色通道")]
        public float chargeWindup = 1.1f;
        [Tooltip("蓄力的最后这段时间锁死方向。之前通道还在跟着目标转")]
        public float chargeLockLast = 0.4f;
        [Tooltip("蓄力时对准目标的转身速度（度 / 秒），比平时快得多")]
        public float chargeTurnRate = 120f;
        [Tooltip("比玩家冲刺（7）快一倍多：通道里的人靠直线跑是跑不掉的，得横着出去")]
        public float chargeSpeed = 16f;
        public float chargeDistance = 20f;
        [Tooltip("离它中心这么近就算被撞到；通道画成两倍这么宽")]
        public float chargeHitRadius = 1.6f;
        public float chargeDamage = 35f;
        [Tooltip("冲完之后过热多久：站着不动、不转身，散热口暴露")]
        public float chargeOverheat = 1.6f;
        [Tooltip("撞上墙 / 掩体 / relay 的塔身 / 油桶之后眩晕多久，散热口暴露")]
        public float chargeCrashStun = 2.5f;
        public float chargeCooldown = 7.5f; // v0.9.7：9 → 7.5
        public float chargeCooldownEnraged = 5f; // v0.9.7：6 → 5
        [Tooltip("启动后多久才会第一次冲")]
        public float chargeFirstDelay = 6f;
        [Tooltip("蓄力途中目标躲到掩体后面，冲撞取消；过这么久再找机会")]
        public float chargeRetryDelay = 3f;

        [Header("机炮（v0.7）：走着就甩得掉，站着读条的人全吃；掩体挡得住")]
        public float cannonRange = 40f;
        [Tooltip("目标要在正面这个半角以内。绕到它侧后就不在机炮的扇区里")]
        public float cannonArcDeg = 75f;
        [Tooltip("激光瞄准多久才开火")]
        public float cannonAimTime = 0.7f;
        public int cannonShots = 8;
        public float cannonInterval = 0.12f;
        public float cannonDamage = 6f;
        public float cannonBulletSpeed = 55f;
        public float cannonErrorDeg = 0.6f;
        [Tooltip("瞄准点追人的速度（m/s）。要低于玩家走路的速度（5），否则横移躲不掉")]
        public float cannonTrackSpeed = 3.5f;
        public float cannonCooldown = 5.5f; // v0.9.7：6.5 → 5.5
        public float cannonCooldownEnraged = 3.8f; // v0.9.7：4.5 → 3.8
        [Tooltip("启动后多久才会第一次开机炮")]
        public float cannonFirstDelay = 4f;

        [Header("震地（v0.7）：不让人贴着它的后背一直打")]
        [Tooltip("有小队成员在它身边这个距离内……")]
        public float stompTriggerRadius = 5f;
        [Tooltip("……连续待了这么久，就震地")]
        public float stompLinger = 0.8f;
        [Tooltip("预警圈出现到落地的秒数。从 5 m 处要跑到 7 m 外：走着刚好，冲刺有余，贴着后背的来不及")]
        public float stompWarning = 0.7f;
        public float stompRadius = 7f;
        public float stompDamage = 30f;
        public float stompCooldown = 6f;

        [Header("狂暴三连炮（v0.7）")]
        [Tooltip("第二、第三发离第一发的落点多远。要大于迫击炮的半径，否则站着不动的人会连吃三发")]
        public float salvoSpread = 6f;
        [Tooltip("三发依次落地的间隔")]
        public float salvoStagger = 0.3f;

        [Header("狂暴与退场")]
        [Tooltip("血量低于这个比例进入狂暴：开炮和召唤更频繁，散热口暴露更久")]
        [Range(0f, 1f)] public float enrageBelow = 0.5f; // v0.9.7 试过 0.6（狂暴来得更早）：加上血量 +1/3、冷却缩短、多召一只狗，bot 3 局都没把它打到六成以下——拨回 0.5
        [Tooltip("relay C 切断后多久退场（SPEC §4.1）")]
        public float retreatDelay = 5f;

        [Header("最后一颗子弹（v0.9.2，试玩反馈：boss 血量见底时胜负由一颗子弹定；v0.9.3 斩杀线 1/4 → 1/6）")]
        [Tooltip("血量掉到上限的这个比例时停在那里，开始「最后一颗子弹」：玩家只剩一发，打中它 = 它当场停机，打空 = 任务失败；\n" +
                 "这期间别的伤害对它都不算数。0 = 关掉这段剧情，像以前一样把血打光")]
        [Range(0f, 0.9f)] public float lastBulletBelow = 1f / 6f;
        [Tooltip("触发时它踉跄多久：站着不动、散热口大开——这几秒是最好打的。缓过来之后它照常攻击，那一发还在，只是更难打了")]
        public float lastBulletStagger = 6f;

        [Header("感知（SPEC §4.1：黑暗里可以摸到背后）")]
        [Tooltip("灯亮时的感知距离，不看朝向。感知不到任何人就不开炮、不转身")]
        public float perceiveRadius = 45f;
        [Tooltip("断电时的感知距离")]
        public float blackoutPerceiveRadius = 14f;
        [Tooltip("断电时，这么多秒内听到过枪声 / 爆炸，感知距离恢复成灯亮的数值")]
        public float loudMemory = 3f;

        [Header("战利品（击杀才有；三选一留到 M2b）")]
        public int lootEmp = 2;
        public int lootBlink = 1;
        public int lootStims = 1;
    }

    /// <summary>枪兵：持枪的人形机器人（v0.7 按试玩反馈新增）。让掩体和走位有用：子弹可见、会被掩体挡住。</summary>
    [Serializable]
    public class GunnerTuning
    {
        public static readonly GunnerTuning Default = new GunnerTuning();

        [Header("基础")]
        [Tooltip("和狗一样 60：步枪 3 发；未察觉时 ×3 一枪暗杀")]
        public float maxHP = 60f;
        public float patrolSpeed = 1.6f;
        [Tooltip("到路点后原地站多久再折返")]
        public float patrolPause = 3f;
        [Tooltip("交战时的移动速度。比玩家走路（5）慢：它靠枪，不靠追")]
        public float moveSpeed = 4.2f;
        public float acceleration = 20f;
        public float angularSpeed = 360f;

        [Header("站位")]
        [Tooltip("离目标这个距离以内、而且看得见，就站住开火；更远或看不见就继续推进")]
        public float engageRange = 20f;
        [Tooltip("目标贴到这个距离以内就边打边退")]
        public float retreatDistance = 6f;
        [Tooltip("每打完一轮横向换位这么远")]
        public float sidestepDistance = 4f;
        [Tooltip("换位最多走这么久，然后进入下一轮瞄准")]
        public float repositionTime = 1.4f;

        [Header("点射")]
        [Tooltip("开火前的瞄准时间：面罩变亮 + 一条红色激光指着目标（SPEC §6.4：攻击都有预警）")]
        public float aimTime = 0.6f;
        public int burstShots = 4;
        public float burstInterval = 0.12f;
        [Tooltip("v0.9 试玩反馈「稍微强一些」：6 → 7（一轮 4 发从 24 到 28）。血量没动：60 是为了「未察觉时一枪暗杀」")]
        public float bulletDamage = 7f;
        [Tooltip("比无人机的 60 慢一点：从 20 m 外打来要飞 0.4 s，横移躲得掉")]
        public float bulletSpeed = 50f;
        [Tooltip("对移动目标的预判程度。比无人机（0.3）高：它是平射，站在地面上瞄得更准")]
        [Range(0f, 1f)] public float bulletLead = 0.4f;
        public float aimErrorDeg = 1.5f;
        [Tooltip("一轮点射打完到下一次开始瞄准的间隔（含换位）。v0.9：1.6 → 1.3")]
        public float burstCooldown = 1.3f;

        [Header("受击")]
        [Tooltip("单次伤害达到这个值会打断瞄准 / 点射。玩家步枪 20 能打断，队友步枪 12 不能")]
        public float staggerDamage = 18f;
        public float staggerTime = 0.35f;
        public float staggerImmunity = 2f;
        [Tooltip("被 EMP 命中后瘫痪多久，期间可处决")]
        public float empParalysis = 3f;
        public float assassinMultiplier = 3f;

        [Header("侦测（SPEC §7.4，规则和狗相同）")]
        public float visionRadius = 30f;
        [Tooltip("断电且目标无光时的视觉距离")]
        public float blackoutVisionRadius = 12f;
        public float visionHalfAngle = 55f;
        public float hearWalk = 5f;
        public float hearCrouch = 1.5f;
        public float hearSprint = 10f;
        public float loudRadius = 30f;
        public float loudMemory = 3f;
        public float sightNearDistance = 6f;
        public float sightConfirmNear = 0.2f;
        public float sightConfirmFar = 1.6f;
        public float crouchSightMultiplier = 1.6f;
        [Tooltip("警觉度到这个值时停下来盯着看")]
        public float stareThreshold = 0.5f;
        public float suspicionDecay = 2f;
        [Tooltip("自己发现目标后呼叫这个半径内还没察觉的同伴")]
        public float callRadius = 20f;
        public float callDelay = 0.6f;
        [Tooltip("收到警报去搜索时，相对巡逻速度的倍率")]
        public float searchSpeedMultiplier = 2f;
    }

    /// <summary>队友「突击位」（SPEC §5.2）。</summary>
    [Serializable]
    public class MateTuning
    {
        public static readonly MateTuning Default = new MateTuning();

        [Tooltip("试玩反馈（2026-11-17）：队友太强。120 → 100")]
        public float maxHP = 100f;
        [Tooltip("16 时队友一个人就能把精英隔着护甲磨死（bot 5 局都是这样）。16 → 12")]
        public float damage = 12f;
        public float roundsPerMinute = 500f;
        [Tooltip("点射：连开这么多枪就停一下。全自动泼水的话队友的输出会超过玩家，抢走击杀感（SPEC §5.2）")]
        public int burstLength = 4;
        [Tooltip("0.5 → 0.8：名义输出从约 74 降到约 41 伤害 / 秒（玩家步枪是 200）")]
        public float burstPause = 0.8f;
        public float aimErrorDeg = 4.5f;
        public float reactionDelay = 0.35f;
        public float engageRange = 25f;
        [Tooltip("目标比 射程 × 这个比例 还远就往前靠（不出当前指令的范围：跟随 / 保护的圈、坚守的追击距离；精英不往前凑）。" +
                 "突击位 0.7 = 会往前挪；1 = 不挪，只打射程内的（支援位）")]
        [Range(0.1f, 1f)] public float advanceBeyond = 0.7f;
        public float moveSpeed = 5.5f;
        [Tooltip("阵亡的队友在下一次切断 relay 时重新部署，血量为上限的这个比例（SPEC §5.4）")]
        [Range(0.1f, 1f)] public float redeployHealthFraction = 0.5f;
        [Tooltip("玩家打开补给箱时，活着的队友回这么多血（M2b 做出队友自己的治疗针之前的占位）")]
        public float supplyHeal = 50f;
    }

    /// <summary>
    /// 队友「支援位」（SPEC §5.2）：字段和突击位一样，初始值不同。半自动、打得远、不推进、血少。
    /// 原文是 伤害 28、约 3 发 / 秒、误差 1.5°（名义约 84 伤害 / 秒）。按 v0.7 削弱突击位的比例（×0.55）折下来约 46；
    /// 单发伤害压到 17，低于狗和枪兵的硬直阈值 18——"队友的子弹打不出硬直，控场靠玩家"这条对两名队友都成立。
    /// </summary>
    [Serializable]
    public class SupportTuning : MateTuning
    {
        public new static readonly SupportTuning Default = new SupportTuning();

        public SupportTuning()
        {
            maxHP = 80f;
            damage = 17f;
            roundsPerMinute = 160f;  // 17 × 2.67 发 / 秒 ≈ 45 伤害 / 秒（突击位约 41）
            burstLength = 1;         // 半自动：一发一发地打，没有点射间歇
            burstPause = 0f;
            aimErrorDeg = 2f;        // 原文 1.5°，按突击位 3.5 → 4.5 的比例放宽
            reactionDelay = 0.5f;
            engageRange = 30f;       // 比突击位远 5 m
            advanceBeyond = 1f;      // 不推进
        }
    }

    /// <summary>小队指令与掩护（SPEC §5.3）。</summary>
    [Serializable]
    public class SquadTuning
    {
        public static readonly SquadTuning Default = new SquadTuning();

        [Tooltip("集火持续多久，之后回到上一条指令（SPEC §5.3）")]
        public float focusSeconds = 8f;
        [Tooltip("坚守：追击时离坚守点不超过这么远（SPEC §5.3）")]
        public float holdLeash = 12f;
        [Tooltip("坚守 / 掩护时，在中心点周围这么远以内找掩护位（LevelConfig.coverPoints）；找不到就站在中心点旁边")]
        public float coverSearchRadius = 10f;
        [Tooltip("协助：队友走到离 relay 这么近才算在帮忙读条。比 relay 的交互半径（2.5）大一点，两个人站得开")]
        public float assistRadius = 3.5f;

        [Header("跟随 / 保护的范围，和精英保持的距离（v0.9.2，试玩反馈）")]
        [Tooltip("跟随：队友待在队长身边这么远以内，交战时也不出这个圈（够不着的目标只挪到圈边上打）。\n" +
                 "v0.9.2 之前交战时能离开队长 14 m，突击位还会往前压到目标 17 m 内——打精英时就成了「站在 boss 面前」")]
        public float followRadius = 7f;
        [Tooltip("保护：只清小怪（狗 / 无人机 / 枪兵），不打精英，优先打离队长最近的。为了截住冲向队长的敌人，活动范围比跟随大一圈")]
        public float protectRadius = 11f;
        [Tooltip("离已经启动的精英至少这么远（它的震地半径是 7）。比这近就往外退，退的方向不出当前指令允许的范围")]
        public float eliteKeepAway = 10f;
        [Tooltip("精英在场时，队友和队长、和另一名队友至少隔这么远。迫击炮的圈半径是 4 m：挤在一起一发炸一片（bot 一局里小队挨了 10 发）。要小于 followRadius")]
        public float eliteSpread = 5f;
        [Tooltip("正在打精英、又没有别的理由要走动时，每隔这么久横着挪一次位（3 m 左右）：不站桩，两个人慢慢分到它两侧")]
        public float eliteShuffleEvery = 1.6f;

        [Header("指令的反应（v0.9.1，试玩反馈：指令要更灵敏）")]
        [Tooltip("集火点名的目标，过这么久就开第一枪（自己发现的目标要等 mate.reactionDelay = 0.35 s），手里的点射间歇也不等")]
        public float orderReaction = 0.15f;
        [Tooltip("「不等点射间歇」多久才能再用一次。不设的话来回点名两个目标，队友就成了全自动")]
        public float orderReactionCooldown = 3f;
        [Tooltip("队友起步 / 刹车的加速度（m/s²）。NavMeshAgent 默认是 8：从站定到 5.5 m/s 要 0.7 s，下了指令人是慢慢动起来的")]
        public float mateAcceleration = 24f;
        [Tooltip("队友转身的速度（度 / 秒）。NavMeshAgent 默认是 120：掉头要 1.5 s")]
        public float mateTurnSpeed = 360f;

        [Header("倒地与扶起（SPEC §5.5）：玩家和队友共用。手枪还没做；拖拽已从设计里删掉")]
        [Tooltip("倒地后流血多久死亡。被扶的时候计时暂停")]
        public float bleedSeconds = 30f;
        [Tooltip("扶起要读多久")]
        public float reviveSeconds = 4f;
        [Tooltip("被扶起来之后的血量")]
        public float reviveHP = 30f;
        [Tooltip("离倒地的人这么近才能扶")]
        public float reviveRange = 2f;
        [Tooltip("没人在扶的时候，扶起进度每秒掉多少（0–1）。0 = 不掉：总共扶够 reviveSeconds 就行。原来是 0.5（松手 2 s 掉光）：精英每 4–6 s 一发迫击炮，躲一次要离开 2 s 多，一个周期里涨的没有掉的多——bot 的 3 局里去扶了 14 次，一次都没扶成")]
        public float reviveDecay = 0f;
        [Tooltip("倒地的人爬行的速度（m/s）")]
        public float crawlSpeed = 1f;
        [Tooltip("队友去扶人之前：倒地的人这个距离内有已察觉的敌人，就先打（SPEC §5.4）")]
        public float reviveHoldBackRadius = 6f;
        [Tooltip("……最多等这么久，之后硬着头皮去扶")]
        public float reviveMaxWait = 6f;
        [Tooltip("玩家倒地、而且没有一名队友能来救（都倒地 / 阵亡）：过这么久直接判负（SPEC §4.2）")]
        public float soloLoseSeconds = 3f;
    }

    /// <summary>撤离防守、终局登船与结算（SPEC §4.2、§4.3）。</summary>
    [Serializable]
    public class ExfilTuning
    {
        public static readonly ExfilTuning Default = new ExfilTuning();

        [Header("撤离防守")]
        [Tooltip("站在信标周围这么远以内才算「在守」。走出去计时暂停（脉冲也跟着停）")]
        public float holdRadius = 14f;
        [Tooltip("到了信标之后过这么久才开始计时：等于第一波的预警时间")]
        public float prepSeconds = 5f;
        public float holdSeconds = 60f;
        [Tooltip("防守开始后第几秒各来一次脉冲，每次主攻一个入口")]
        public float[] pulseTimes = { 0f, 20f, 40f };
        [Tooltip("每次脉冲提前这么久在 HUD 上预警是哪个入口")]
        public float pulseWarnSeconds = 5f;

        [Header("终局登船")]
        [Tooltip("防守结束前这么久，撤离船开始降落")]
        public float shipDescendSeconds = 5f;
        [Tooltip("船落地后的登船窗口。超时 = 船离开 = 失败")]
        public float boardWindowSeconds = 20f;
        [Tooltip("站在着陆台上按住 E 这么久登船")]
        public float boardHoldSeconds = 2f;
        public float boardRadius = 4f;
        [Tooltip("登船窗口打开后过这么久发终局卡")]
        public float finaleDelay = 2f;
        [Tooltip("终局卡 = 狗潮 + 双机俯冲。能放下多少放多少，只受硬上限约束")]
        public int finaleDogs = 5;
        public int finaleDrones = 2;

        [Header("结算评级（SPEC §4.3）：队友存活每人 2 分 + 玩家没倒地 2 分（倒 1 次 1 分）+ 击杀精英 2 分 + 用时 2 分，满分 10")]
        [Tooltip("全程用时不超过这个数得 2 分，不超过 1.5 倍得 1 分")]
        public float parSeconds = 300f;
        [Tooltip("S / A / B 各要多少分；不到 B 的是 C")]
        public int gradeS = 9;
        public int gradeA = 7;
        public int gradeB = 4;
    }

    /// <summary>relay 读条（SPEC §4.1）。</summary>
    [Serializable]
    public class RelayTuning
    {
        public static readonly RelayTuning Default = new RelayTuning();

        [Tooltip("基础读条时间。要比\"预兆 + 狗跑过来\"的时间长，警报波次才会在读条途中赶到")]
        public float baseTime = 8f;
        public float assistBonusPerTeammate = 1.5f;
        public float minTime = 2f;
        [Tooltip("松手 / 被打断后每秒掉多少进度（0.1 = 10%）")]
        public float decayRate = 0.10f;
        public float interactRadius = 2.5f;
        [Tooltip("读条时挨打，读条中断这么多秒")]
        public float interruptSeconds = 1f;
    }

    /// <summary>刷怪的公共规则：预兆、威胁点、硬上限、公平距离（SPEC §6.3、§6.4）。节奏和内容归 DirectorTuning。</summary>
    [Serializable]
    public class AlarmTuning
    {
        public static readonly AlarmTuning Default = new AlarmTuning();

        [Tooltip("预兆时长（SPEC §6.4：每次 peak 前 3 s）")]
        public float tellSeconds = 3f;
        [Tooltip("威胁点（SPEC §6.3）：一只狗占几点")]
        public int dogThreat = 2;
        [Tooltip("一架无人机占几点")]
        public int droneThreat = 3;
        [Tooltip("一名枪兵占几点。远程敌人和无人机同价")]
        public int gunnerThreat = 3;
        [Tooltip("已察觉的敌人合计威胁点的硬上限（SPEC §6.3）：散兵的 Cap 与它取小，遭遇卡要整张放得下才发。v0.6 是 14，试过 18，定在 16；v0.9.4 试玩反馈（\"怪物增加\"）：16 -> 20")]
        public int maxAwareThreat = 30; // v0.9.6：20 → 24（用户："怪物更多"）；v0.9.7：24 → 30（"增加怪物数量"）
        [Tooltip("精英在场（已启动、还没退场）时，上限乘以这个倍率（SPEC §6.2）：20 × 0.3 = 6 点，同时最多三只狗，或两个远程")]
        [Range(0f, 1f)] public float eliteCapMultiplier = 0.3f;
        [Tooltip("不在任何小队成员这个距离内刷怪（SPEC §6.4）")]
        public float spawnMinDistance = 15f;
        [Tooltip("只用离 relay 这么近的刷怪点")]
        public float spawnMaxDistanceFromRelay = 60f;
        [Tooltip("警报响起时，这个距离内还没察觉的巡逻单位赶往这个 relay 搜索。70 时在 A 读条会把 B、C 区的巡逻单位全部引过来（各区离 A 都在 70 m 内）：A 点一次要打全图的巡逻兵，B、C 反倒空了。40 = 只惊动本区的")]
        public float investigateRadius = 40f;
    }

    /// <summary>
    /// 一张遭遇卡（SPEC §6.6）：peak 开始时 Director 从牌组里抽一张，把上面的敌人一次刷出来。
    /// 牌组就是 CombatConfig.director.cards 这个列表：在 Inspector 里加一项就是加一张卡，不用改代码。
    /// </summary>
    [Serializable]
    public class EncounterCard
    {
        [Tooltip("日志里用的名字（英文，Console 里中文是乱码）")]
        public string id = "card";
        [Tooltip("HUD 上显示的名字")]
        public string title = "遭遇";
        public int dogs;
        public int drones;
        public int gunners;
        [Tooltip("只有断电之后才会抽到（暗伏）")]
        public bool blackoutOnly;
        [Tooltip("刷出来时还没察觉小队：原地潜伏，被看见 / 听见 / 打到才动（暗伏）。可以绕开，也可以摸过去暗杀")]
        public bool unaware;

        public EncounterCard() { }

        public EncounterCard(string id, string title, int dogs, int drones, int gunners)
        {
            this.id = id;
            this.title = title;
            this.dogs = dogs;
            this.drones = drones;
            this.gunners = gunners;
        }
    }

    /// <summary>AI Director（SPEC §6）：读小队有多狼狈（压力值 P），编排 build-up → peak → relax 的节奏。只调预算和节奏，不直接扣血、不传送敌人。</summary>
    [Serializable]
    public class DirectorTuning
    {
        public static readonly DirectorTuning Default = new DirectorTuning();

        [Header("压力值 P = 失血·a + 低弹药·b + 倒地·c + 断补给·d（SPEC §6.1）")]
        [Tooltip("每隔多久采样一次，同时往日志里写一行 [DIRECTOR]")]
        public float sampleInterval = 5f;
        [Tooltip("a 项只看最近这么多秒里掉的血")]
        public float window = 20f;
        public float weightLoss = 0.40f;
        public float weightLowAmmo = 0.25f;
        public float weightDowned = 0.20f;
        public float weightNoSupply = 0.15f;
        [Tooltip("窗口内掉的血达到小队满血总和的这个比例，a 项就是 1")]
        public float lossFullAt = 0.5f;
        [Tooltip("弹药低于满额的这个比例算低弹药")]
        public float lowAmmoBelow = 0.3f;
        [Tooltip("这么多秒没拿到任何补给，d 项就是 1")]
        public float noSupplySeconds = 120f;

        [Header("三态机（SPEC §6.2）")]
        [Tooltip("build-up 满这么久、而且 P 低于下面的值，就自己进 peak（没人碰 relay 也会有遭遇）")]
        public float buildUpMax = 60f;
        public float buildUpPeakBelowP = 0.65f;
        [Tooltip("relax 的头这么多秒里出现的触发点不算数：等喘息期再读条是一个可以利用的时机")]
        public float relaxMinBeforePeak = 10f;
        [Tooltip("peak 最长持续多久")]
        public float peakTimeout = 45f;
        [Tooltip("P 到这个值，peak 立刻结束（紧急退出）")]
        public float peakExitAtP = 0.8f;
        [Tooltip("relax 满这么久而且 P 低于下面的值，回到 build-up")]
        public float relaxMin = 20f;
        public float relaxExitBelowP = 0.5f;
        [Tooltip("relax 最长这么久，到点不管 P 多少都回到 build-up")]
        public float relaxMax = 40f;

        [Header("散兵预算（SPEC §6.3）：Cap = capBase[已切 relay 数] × 状态系数 × 压力系数，再和硬上限取小")]
        [Tooltip("SPEC v0.4 写的是 6 / 8 / 10 / 12（当时硬上限 14、没有枪兵）。按用户的「数量适中」取小一档：两次遭遇之间身边大约常驻 2 / 3 / 4 只狗的量。v0.9.4 试玩反馈（\"怪物增加\"）：4 / 6 / 8 / 10 -> 5 / 8 / 10 / 12")]
        public int[] capBase = { 8, 12, 15, 18 }; // v0.9.6：5 / 8 / 10 / 12 → 6 / 10 / 12 / 14（用户："怪物更多"）；v0.9.7：→ 8 / 12 / 15 / 18（"增加怪物数量"）
        [Tooltip("build-up 的状态系数从这个值线性涨到下一个值")]
        public float buildUpStart = 1.0f;
        public float buildUpEnd = 1.2f;
        [Tooltip("peak 期间散兵让位给遭遇卡")]
        public float peakFactor = 0.4f;
        public float relaxFactor = 0.2f;
        [Tooltip("P 到这个值就暂停新增刷怪（已经刷出来的不会消失）")]
        public float pauseSpawnsAtP = 0.8f;
        [Tooltip("每隔多久看一次要不要补散兵 / 有没有卡放得下")]
        public float checkInterval = 2f;
        [Tooltip("补了一组散兵之后，至少隔这么久才补下一组。SPEC 没有这一条：只按「每 2 s 低于 Cap 就补」的话，杀得越快刷得越快，弹药撑不住")]
        public float groupCooldown = 12f;
        [Tooltip("补散兵时选狗 / 枪兵 / 无人机的权重（无人机要 A 切断之后才有）。v0.9 试玩反馈「枪兵、无人机再多一些」：0.6 / 0.25 / 0.15 → 0.45 / 0.3 / 0.25")]
        public float trickleDogWeight = 0.45f;
        public float trickleGunnerWeight = 0.3f;
        public float trickleDroneWeight = 0.25f;

        [Header("遭遇卡（SPEC §6.6）")]
        [Tooltip("牌组。卡的威胁点 = 狗 × 2 + 无人机 × 3 + 枪兵 × 3；要整张放得进「硬上限 − 场上已察觉的威胁点」才会被抽到")]
        public EncounterCard[] cards =
        {
            new EncounterCard("dog_pack", "狗群", 3, 0, 0),
            new EncounterCard("dog_rush", "狗潮", 5, 0, 0),
            new EncounterCard("twin_dive", "双机俯冲", 0, 2, 0),
            new EncounterCard("pincer", "夹击", 3, 1, 0),
            new EncounterCard("suppress", "压制", 0, 1, 2),
            new EncounterCard("fire_team", "火力组", 2, 0, 2),
            // v0.9 试玩反馈「枪兵、无人机再多一些」：三张以它们为主的卡
            new EncounterCard("gun_line", "枪线", 0, 0, 3),
            new EncounterCard("air_raid", "空袭", 0, 3, 0),
            new EncounterCard("combined", "合围", 2, 1, 1),
            new EncounterCard("ambush", "暗伏", 4, 0, 0) { blackoutOnly = true, unaware = true },
            // v0.9.4（"怪物增加"）：两张大卡，12 / 13 点。硬上限 20，场上已察觉的敌人不超过 8 / 7 点时才放得下
            new EncounterCard("horde", "狗海", 6, 0, 0),
            new EncounterCard("strike_team", "突击队", 2, 1, 2),
        };
        [Tooltip("本局还没出现过的卡，权重乘这个数")]
        public float unseenBonus = 1.5f;
        [Tooltip("P 低于这个值时，大卡（威胁点 ≥ bigCardThreat）的权重乘 bigCardBonus")]
        public float lowPressureBelow = 0.35f;
        public int bigCardThreat = 9;
        public float bigCardBonus = 1.5f;
        [Tooltip("P 不低于这个值时，小卡（威胁点 ≤ smallCardThreat）的权重乘 smallCardBonus")]
        public float highPressureAt = 0.5f;
        public int smallCardThreat = 6;
        public float smallCardBonus = 1.5f;
    }

    /// <summary>打击感（v0.9.2，试玩反馈"镜头震动、枪口闪光，打击感再强一些"）。全是表现，不改任何战斗数值。用的地方：CombatFeedback、Weapon。</summary>
    [Serializable]
    public class FeelTuning
    {
        public static readonly FeelTuning Default = new FeelTuning();

        [Header("镜头震动：只滚转和挪位置，不改准星指的方向。震动量 0–1，画面上的幅度是它的平方")]
        [Tooltip("震到最厉害时镜头左右滚转多少度")]
        public float shakeRollDeg = 4f;
        [Tooltip("震到最厉害时镜头上下左右挪多少米")]
        public float shakeOffset = 0.06f;
        [Tooltip("抖得多快")]
        public float shakeFrequency = 22f;
        [Tooltip("震动量每秒掉多少")]
        public float shakeDecay = 2.2f;
        [Tooltip("自己每开一枪加多少震动量。要比两枪之间掉的量（600 RPM 下 0.1 s × shakeDecay = 0.22）大，连射才抖得起来：0.16 时量出来连射 10 发镜头几乎不动")]
        public float fireShake = 0.34f;
        [Tooltip("开枪最多把震动量抬到多少：连射是持续地抖，不是越抖越凶")]
        public float fireShakeCap = 0.6f;
        [Tooltip("挨打：基础震动量")]
        public float hurtShake = 0.35f;
        [Tooltip("挨打：每点伤害再加多少（狗的扑咬 15 点 → 共 0.53；迫击炮 40 点 → 0.83）")]
        public float hurtShakePerDamage = 0.012f;
        [Tooltip("爆炸（油桶 / 手雷 / 迫击炮 / 无人机坠毁 / 精英震地和撞墙）：贴脸时的震动量，随距离线性降到 0")]
        public float blastShake = 1f;
        public float blastShakeRange = 28f;
        [Tooltip("猛击打中了东西")]
        public float slamShake = 0.5f;
        [Tooltip("弹反成功")]
        public float parryShake = 0.8f;
        [Tooltip("自己的子弹打死一个敌人")]
        public float killShake = 0.22f;

        [Header("枪口闪光")]
        public float muzzleFlashLife = 0.05f;
        [Tooltip("闪光的大小（米，每发随机 ±25%）")]
        public float muzzleFlashSize = 0.3f;
        [Tooltip("开枪那一下照亮周围的灯，坎德拉（月光是 8 lux；180 = 2 m 处 45 lux、4 m 处 11 lux）。0 = 不要这盏灯")]
        public float muzzleLightIntensity = 180f;
        public float muzzleLightRange = 10f;

        [Header("开火时枪模的后坐（镜头上跳在 player.recoil*，视野冲击在 player.fovKick）")]
        [Tooltip("每发枪模往后坐多少米（v0.9.2 之前写死 0.045）")]
        public float viewKickPerShot = 0.06f;
        [Tooltip("连射时最多累积多少米（之前 0.09）")]
        public float viewKickMax = 0.12f;

        [Header("枪模的惯性（v0.9.7）：只挪枪模，不动相机和准星。都设成 0 = 关掉")]
        [Tooltip("转视角时枪落后多少：每 1°/s 的转速落后几米。0.00012 = 一秒转半圈（180°/s）时落后 2 cm 左右，看得出、不抢眼")]
        public float viewSwayPerDegPerSec = 0.00012f;
        [Tooltip("落后最多几米（甩鼠标、自检瞬间拨视角时的上限）。枪模离眼睛 0.55 m，2.5 cm 约等于 2.6° 的视角")]
        public float viewSwayMax = 0.025f;
        [Tooltip("跟上来有多快（越大越跟手）。12 = 大约 0.1 s 追上八成")]
        public float viewSwaySharpness = 12f;
        [Tooltip("走路时枪上下晃几米。6 mm：站着不动和走着的区别看得出来，但瞄的时候不碍事")]
        public float viewBobAmount = 0.006f;
        [Tooltip("走路每秒几步")]
        public float viewBobHz = 1.9f;
        [Tooltip("冲刺每秒几步")]
        public float viewBobSprintHz = 2.7f;
        [Tooltip("冲刺时晃动放大几倍")]
        public float viewBobSprintScale = 1.7f;
        [Tooltip("落地那一下枪往下沉几米（跳 0.7 m 落下来），之后约 0.25 s 回正")]
        public float viewLandDip = 0.035f;
        [Tooltip("开镜时上面这些留几成。0.15：瞄具框里面净宽 7.2 cm，晃动剩下不到 4 mm，准星不会出框")]
        [Range(0f, 1f)] public float viewInertiaWhenAiming = 0.15f;

        [Header("命中")]
        [Tooltip("子弹打在东西上溅出几颗火花（打在敌人身上多 2 颗、颜色更白）")]
        public int impactSparks = 5;
        [Tooltip("被打中的敌人身体闪白多久（之前 0.06）")]
        public float hitFlashTime = 0.09f;
    }

    /// <summary>空投送来的强力武器（v0.9.2）。没有弹匣、不用换弹，打完就没了；按 1 / 2 在步枪和它之间切换。</summary>
    [Serializable]
    public class PowerWeapon
    {
        public string id = "lmg";
        [Tooltip("HUD 上显示的名字")]
        public string title = "重机枪";
        public float damage = 26f;
        public float roundsPerMinute = 900f;
        [Tooltip("一共多少发。打完自动换回步枪")]
        public int ammo = 150;
        [Tooltip("腰射站定的散布（度）。开镜 / 移动 / 蹲 / 连射的倍率和步枪一样")]
        public float spreadDeg = 1.6f;
        [Tooltip("破甲：0 = 和步枪一样吃护甲的减伤，1 = 完全无视护甲（打精英正面也是全额）。只抬高小于 1 的倍率；暗杀、打翻、散热口这些加成不变")]
        [Range(0f, 1f)] public float armorPierce = 0.5f;
        [Tooltip("贯穿：一发打穿一条线上所有的敌人，打到墙为止")]
        public bool pierce;
        [Tooltip("后坐力和镜头震动相对步枪的倍数")]
        public float kick = 1f;
        [Tooltip("曳光的粗细（米）。步枪是 0.02")]
        public float tracerWidth = 0.03f;
        [Tooltip("拿着它的时候枪管粗细的倍数、枪身发什么颜色的微光（占位：靠这两样认出手里是哪把枪）")]
        public float barrelThickness = 1.8f;
        public Color glow = new Color(0.35f, 0.16f, 0.03f);
    }

    /// <summary>空投（SPEC §5.6；v0.9.2 按试玩反馈"增加空投提供更强力武器"实装）。</summary>
    [Serializable]
    public class AirdropTuning
    {
        public static readonly AirdropTuning Default = new AirdropTuning();

        [Tooltip("每切断一个 relay，过这么久空投一个箱子")]
        public float delayAfterCut = 6f;
        [Tooltip("箱子从天上落到地面用多久。这段时间光柱已经亮着，但还拿不了")]
        public float fallSeconds = 4f;
        [Tooltip("落点在刚切断的 relay 周围这个距离范围里找：露天、在能走的地面上、从玩家那里走得到；取离玩家最近的一个")]
        public float dropMinDistance = 6f;
        public float dropMaxDistance = 18f;
        [Tooltip("玩家走到这么近就自动拿走（队友不捡）")]
        public float pickupRadius = 2f;
        [Tooltip("按 1 / 2 切换武器之后过这么久才能开火")]
        public float switchTime = 0.35f;
        [Tooltip("空投里的武器：第一次空投给第一把，第二次给第二把，轮着来")]
        public PowerWeapon[] weapons =
        {
            // 重机枪 v0.9.3（试玩反馈"重机枪子弹数值调低"）：单发 26 → 22、弹药 150 → 100。打精英的护甲每发 14.3，一整条弹链 1430——
            // 比它到斩杀线要掉的血（1800 × 5/6 = 1500）少一点：光靠这一把站着扫打不完，得打散热口或者换枪
            new PowerWeapon { id = "lmg", title = "重机枪", damage = 22f, roundsPerMinute = 900f, ammo = 100, spreadDeg = 1.6f, armorPierce = 0.5f, pierce = false, kick = 0.9f, tracerWidth = 0.03f, barrelThickness = 2.2f, glow = new Color(0.35f, 0.16f, 0.03f) },
            new PowerWeapon { id = "rail", title = "磁轨炮", damage = 240f, roundsPerMinute = 50f, ammo = 8, spreadDeg = 0.15f, armorPierce = 1f, pierce = true, kick = 3f, tracerWidth = 0.09f, barrelThickness = 1.5f, glow = new Color(0.04f, 0.3f, 0.4f) },
        };
    }
}
