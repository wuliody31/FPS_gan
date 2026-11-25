using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using FPSGan.Core;

/// <summary>
/// 关卡布局数据的"作者脚本"：LevelConfig.asset 里由 agent 维护的内容全部在这里生成。
///
///   LevelData.ApplyToAsset   用下面的数据覆盖 LevelConfig.asset（只改资产，不碰场景）。之后跑 BakeNav.Run 重建场景。
///                            注意：它会覆盖你在 Inspector 里对 LevelConfig 的手改——手改过的话先把改动搬进这个文件。
///   Scaffold.Create          从零新建 Bootstrap.unity。会覆盖现有场景，场景里有手摆内容后不要再跑。
///
/// 坐标系：地面 250 × 250 m，中心在原点；+z 是北。出生点在南（z = -80），A 在中（z = -10），
/// B 在东（x = 60），C 在北（z = 60），撤离点在最北（z = 90）。
///
/// 留空的区域（自检在这里现造狗和油桶，不要放障碍物）：
///   东南  x 70..125,  z -110..-30
///   西南  x -90..-50, z -105..-70
/// </summary>
public static class LevelData
{
    const string ConfigPath = "Assets/Data/LevelConfig.asset";

    public static string ApplyToAsset()
    {
        var cfg = AssetDatabase.LoadAssetAtPath<LevelConfig>(ConfigPath);
        if (cfg == null) return "FAIL: LevelConfig.asset not found";
        Apply(cfg);
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        return $"OK relays={cfg.relays.Length} obstacles={cfg.obstacles.Length} patrols={cfg.patrolRoutes.Length} dronePatrols={cfg.dronePatrols.Length} gunnerPatrols={cfg.gunnerPatrols.Length} elites={cfg.elitePosts.Length} " +
               $"cover={cfg.coverPoints.Length} defenseSpawns={cfg.defenseSpawns.Length} spawnPoints={cfg.enemySpawnPoints.Length} supplies={cfg.supplyPoints.Length} barrels={cfg.barrelPoints.Length} lights={cfg.lights.Length}";
    }

    public static void Apply(LevelConfig cfg)
    {
        cfg.groundSize = new Vector2(250f, 250f);
        cfg.playerSpawn = new Vector3(0, 0, -80);
        cfg.relays = new[]
        {
            new LevelConfig.RelayDef { id = "A", position = new Vector3(0, 0, -10), fixedFirst = true },
            new LevelConfig.RelayDef { id = "B", position = new Vector3(60, 0, -20) },
            new LevelConfig.RelayDef { id = "C", position = new Vector3(0, 0, 60) },
        };
        cfg.exfilBeacon = new Vector3(0, 0, 90);
        cfg.beaconLightRadius = 10f;
        cfg.landingPad = new Vector3(0, 0, 115);
        cfg.defenseEntrances = new[] { P("West", -18, 90), P("North", 0, 100), P("East", 18, 90) };
        // 撤离防守的刷怪点（SPEC §4.2）：每个入口外面两个，离院墙 20 m 左右（院墙挡着，从院子里看不到它们）。
        // label = 它属于哪个入口。北面那两个离着陆台 14 m：登船时人站在着陆台上，它们太近、不会用
        cfg.defenseSpawns = new[]
        {
            P("West", -40, 85), P("West", -40, 95),
            P("North", -13, 121), P("North", 13, 121),
            P("East", 40, 85), P("East", 40, 95),
        };

        // 刷怪点：每个 relay 周围 15–60 m 内至少三个方向各有一个，警报波次才会从多个方向来
        cfg.enemySpawnPoints = new[]
        {
            P("S1", -15, -50), P("S2", 15, -50),
            P("A1", -25, -5), P("A2", 25, -5), P("AN", 0, 20),
            P("B1", 50, -35), P("B2", 50, -5), P("B3", 62, 2), P("B4", 76, -36),
            P("C1", -20, 55), P("C2", 20, 55), P("D1", -20, 75), P("D2", 20, 75),
        };

        // 掩护位（SPEC §5.3）：队友"坚守"和读条时"掩护"站的位置。每个 relay 周围 10 m 内至少两个，贴着矮掩体 / 箱子、
        // 站在 relay 和来敌方向之间。离掩体中心 1.1 m 以上（掩体半厚 0.3 + NavMesh 的代理半径 0.5）
        cfg.coverPoints = new[]
        {
            P("A_LowS", -3.5f, -12.4f), P("A_LowN", 3.5f, -7.6f),                 // A 院内两块矮掩体的内侧：一个朝南门，一个朝北
            P("B_Crate", 57.7f, -18.5f), P("B_Low", 62.8f, -22f),                 // 配电室：箱子东侧（朝西门）、矮掩体西侧
            P("C_LowS", -4f, 56.7f), P("C_LowN", 4f, 63.8f), P("C_LowW", -4.3f, 63f), // 通信塔下：朝南入口、朝北（精英来的方向）、朝西
            P("X_LowW", -9.9f, 90f), P("X_LowE", 9.9f, 90f), P("X_LowN", 0f, 94.4f),   // 撤离点院内：三个入口各一个，在矮掩体靠里的一侧
        };

        cfg.supplyPoints = new[]
        {
            P("A", 7, -12), P("Corridor", 30, 20), P("B", 60, -35),
            P("C1", -8, 60), P("C2", 8, 60), P("Dock", 0, 85),
        };

        cfg.barrelPoints = new[]
        {
            P("A1", -5, -18), P("A2", 6, 2), P("A3", -8, 5),
            P("B1", 55, -15), P("C1", -10, 68), P("Yard", 16, -47),
            // v0.9：新建筑旁边各一个——守在那里的枪兵可以用它炸
            P("Ruin", 26, -27), P("Warehouse", -16.5f, 24), P("Pump", 48.5f, 23),
        };

        // EMP 固定拾取点（SPEC §7.6）：从 A 往 C 走的路上，进 C 区之前
        cfg.empPickups = new[] { P("CEntrance", 4, 44) };

        // 灯（v0.10 起强度的单位是坎德拉，见 LevelConfig.LightDef）。暖光 = 有人待过的地方，冷光 = 设备，红光 = 断电后还亮着的应急灯。
        // blackoutable = 切断 B 之后熄灭。屋里的灯最后一个参数是挂的高度
        cfg.lights = new[]
        {
            Light("SpawnWarm", 0, -80, true, 18, 320, new Color(1f, 0.75f, 0.5f)),
            // v0.9.6（美术样板角）：A 区和堆场的灯有了灯具。钠灯的琥珀色；位置挪到了墙头 / 路边（原来悬在门洞正中的半空）。
            // 灯怎么摆不影响玩法：敌人"看不看得见"不看场景里的灯（SquadLight）
            // 灯杆没有碰撞，所以都贴着墙头 / 集装箱立（人的身体半径 0.35 m，走不进离墙 0.2 m 的地方）
            Fixture(Light("YardWarm", 5.5f, -36, true, 28, 700, Sodium), LevelConfig.LightFixture.Pole, 270f),
            Fixture(Light("AWarm", -9.55f, -11.6f, true, 28, 800, Sodium), LevelConfig.LightFixture.Pole, 100f, shadows: true),
            // 应急灯：断电后还亮。原来是红色，和敌人的威胁信号撞色（ART_BIBLE §3），改成琥珀色的警示灯
            Fixture(Light("AEmergency", 9.72f, -8.6f, false, 9, 30, Amber), LevelConfig.LightFixture.Beacon, 270f),
            // 壁灯也投影（缓存的）：不投影的话它的光会穿过自己挂的那面墙，照到墙另一侧的地上
            Fixture(Light("AGate", -4.4f, -20.28f, true, 14, 160, Sodium), LevelConfig.LightFixture.Wall, 180f, shadows: true),
            Fixture(Light("ANorth", 3.2f, 0.28f, true, 14, 140, Sodium), LevelConfig.LightFixture.Wall, 0f, shadows: true),
            Light("BCool", 60, -20, true, 20, 240, Fluorescent), // 冷光是荧光灯的冷白偏绿，不是蓝（ART_BIBLE §3）
            Light("CCool", 0, 60, true, 20, 240, Fluorescent),
            Light("CEmergency", -8, 60, false, 12, 56, Amber), // 原来是红色，和敌人的威胁信号撞色
            Light("Exfil", 0, 90, false, 25, 400, new Color(1f, 0.95f, 0.85f)), // v0.10-1 想降到 260，画面工作停着，没生效：等 HANDOFF §3 第 17 条
            // v0.10：两条路上各一盏路灯，四处建筑各一盏
            Light("ABRoad", 40, -16, true, 18, 240, new Color(1f, 0.72f, 0.48f)),
            Light("ACRoad", 2, 32, true, 18, 240, new Color(1f, 0.72f, 0.48f)),
            Light("WarehouseIn", -24, 30, true, 12, 180, new Color(1f, 0.68f, 0.4f), 2.8f),
            Light("PumpIn", 52.5f, 19.5f, true, 10, 140, new Color(1f, 0.68f, 0.4f), 2.8f),
            Light("RuinIn", 31, -29.5f, true, 10, 120, new Color(1f, 0.6f, 0.35f), 2.6f),
            Light("Substation", 26, 45, true, 14, 200, Fluorescent),
        };

        // 开场巡逻（SPEC §4.1 步骤 0）：一条路线一只狗，出生在第一个点、面朝第二个点。
        // 每条路线离出生点最近的点都 ≥ 30 m（狗的视觉距离是 25 m），或者被集装箱挡住视线。
        cfg.patrolRoutes = new[]
        {
            Route("YardWest", V(-14, -52), V(-14, -32)),    // 西通道
            Route("YardEast", V(14, -30), V(14, -52)),      // 东通道
            Route("YardCenter", V(0, -36), V(0, -50)),      // 中通道；往南看的视线被 YardStub 挡住
            Route("AInside", V(6, -16), V(-6, -16)),        // A 区院内，南门后面
            Route("AWest", V(-16, -18), V(-16, 0)),         // A 区西墙外
            // 下面三条在 B、C 区：A 切断（alert）之后它们离开路线，在各自那一片游荡搜索
            Route("BWest", V(47, -27), V(47, -12)),         // 配电室西墙外，正对从 A 过来的方向
            Route("BNorth", V(56, -9), V(66, -9)),          // 配电室北墙外
            Route("CSouth", V(-8, 50), V(8, 50)),           // C 区南入口内侧
            // v0.7 试玩反馈"增加怪物数量"：加一条（第一版加了两条，连同别的一起太多，调回"适中"）
            Route("CEast", V(11, 52), V(11, 66)),           // C 区东侧，集装箱内侧
            // v0.9.4 试玩反馈"怪物增加"：新建筑各一只。都离出生点 70 m 以上，离开场的潜行路线（堆场、A 的西门）25 m 以上
            Route("WestYard", V(-44, 6), V(-32, 6)),        // 西区车间北门外，东西来回
            Route("TankFarm", V(-36, 44), V(-36, 60)),      // 西北油罐区东侧，南北来回
            Route("Factory", V(44.5f, 55), V(50.5f, 55)),   // 东北厂房里，北半边
        };

        // 枪兵（v0.7）：一条路线一名，每个 relay 一名。都不在开场的潜行路线上——离出生点最近的那名在 A 院内北侧（77 m 外）
        cfg.gunnerPatrols = new[]
        {
            Route("AYardNorth", V(-5, -3), V(6, -3)),       // A 院内北侧，背靠北墙来回走
            Route("BInside", V(66, -15.5f), V(66, -25.5f)), // 配电室里，贴着东墙
            Route("CWest", V(-11, 53), V(-11, 65)),         // C 区西侧，集装箱内侧
            // v0.9 试玩反馈"枪兵再多一些"：新建筑各有一名守卫。离出生点最近的那名在废墟里（56 m 外，枪兵的视觉距离是 30 m）
            Route("ABRuin", V(29.5f, -32), V(29.5f, -27)),  // A → B 之间的废墟里，南北来回；从北面的缺口看得到 A → B 的路
            Route("Warehouse", V(-15, 27), V(-15, 34)),     // 西仓库东门外，南北来回；往 C 走的人会进它的视野
            // v0.9.4：两座高台上各一名哨兵（路点的 y = 台面高度）。居高临下，会顺着坡道下来追人
            Route("WestPlatform", new Vector3(-49, 1.2f, -28), new Vector3(-49, 1.2f, -18)),   // 西高台，离 A 的西门 39 m（它的视觉距离 30 m）
            Route("EastPlatform", new Vector3(64.5f, 1.2f, 9), new Vector3(72, 1.2f, 9)),      // 东高台，看着 B ↔ C 通道和配电室北门
        };

        // 悬停巡逻的无人机：一条路线一架（高度取 CombatConfig.drone.patrolHeight）。
        // 开场那架在堆场东侧来回，离出生点最近也有 40 m（它的视觉距离是 35 m）；走西通道可以避开它
        cfg.dronePatrols = new[]
        {
            Route("YardEastAir", V(24, -48), V(24, -8)),
            Route("CAir", V(-14, 56), V(14, 56)),           // C 区上空，横着扫过 relay C
            // v0.9 试玩反馈"无人机再多一些"：两架都离 relay A 40 m 以上（A 的警报不会把它们引过去），离出生点 100 m 左右
            Route("BCAir", V(36, 12), V(50, 28)),           // B ↔ C 通道上空，飞过泵房
            Route("WestAir", V(-24, 24), V(-24, 48)),       // 西仓库上空，A → C 的西侧
            Route("WestZoneAir", V(-56, -26), V(-48, 10)),  // v0.9.4：西区（高台和车间）上空；离 A 的西门 42 m 以上
        };

        // 精英的岗位（SPEC §4.1）：relay C 北侧 12 m，面朝 relay。小队进入 relay C 30 m 内它就启动，
        // 之后 relay C 一直在它的迫击炮射程里；它站在去撤离点的路上
        cfg.elitePosts = new[] { P("C", 0, 72) };

        cfg.airWaypoints = new[] { new Vector3(0, 8, -60), new Vector3(-20, 8, -20), new Vector3(20, 8, 20), new Vector3(0, 8, 60) };

        cfg.obstacles = Obstacles();

        // v0.9.6（用户："场景增多符合主题的系列建筑……怪物更多建筑更密集"）：外圈空地上成套的建筑群（罐区、板房、设备场、集装箱堆、
        // 锅炉房、乱石），和守着它们的敌人。位置是 AgentScripts/art/infill_layout.py 按规矩算出来的（见文件末尾的 Infill 类），
        // 不压任何原有的功能点、不挡目标之间的直线通道，原有的路线一条没动
        cfg.obstacles = cfg.obstacles.Concat(Infill.Obstacles()).ToArray();
        cfg.patrolRoutes = cfg.patrolRoutes.Concat(Infill.Dogs()).ToArray();
        cfg.gunnerPatrols = cfg.gunnerPatrols.Concat(Infill.Gunners()).ToArray();
        cfg.dronePatrols = cfg.dronePatrols.Concat(Infill.Drones()).ToArray();
    }

    // 集装箱 2.5 宽 × 2.6 高 × 12（长）或 6（短）；yaw 0 = 长边沿 z，90 = 长边沿 x。
    static LevelConfig.ObstacleDef[] Obstacles()
    {
        var list = new List<LevelConfig.ObstacleDef>();
        const LevelConfig.ObstacleKind C = LevelConfig.ObstacleKind.Container;
        const LevelConfig.ObstacleKind W = LevelConfig.ObstacleKind.Wall;
        const LevelConfig.ObstacleKind L = LevelConfig.ObstacleKind.LowCover;
        const LevelConfig.ObstacleKind K = LevelConfig.ObstacleKind.Crate;
        const LevelConfig.ObstacleKind B = LevelConfig.ObstacleKind.Building; // 实心的设备 / 小屋 / 烟囱
        const LevelConfig.ObstacleKind R = LevelConfig.ObstacleKind.Roof;     // 屋顶板：底面抬到墙顶

        // ---- 堆场：出生点到 A 之间的三条通道，集装箱错开摆，留出换道的缺口 ----
        list.Add(Ob("YardStub", C, 0, -64, 2.5f, 2.6f, 6, 90));       // 挡住中通道的长视线：出生点看不到里面，里面也看不到出生点
        list.Add(Ob("YardW1", C, -7, -58, 2.5f, 2.6f, 12));           // 西 / 中通道的隔断
        list.Add(Ob("YardW2", C, -7, -40, 2.5f, 2.6f, 12));
        list.Add(Ob("YardE1", C, 7, -52, 2.5f, 2.6f, 12));            // 中 / 东通道的隔断
        list.Add(Ob("YardE2", C, 7, -34, 2.5f, 2.6f, 12));
        list.Add(Ob("YardCrossW", C, -14, -27.5f, 2.5f, 2.6f, 12, 90)); // 西通道尽头的横箱
        list.Add(Ob("YardCrossE", C, 15, -60, 2.5f, 2.6f, 12, 90));     // 东通道入口的横箱
        list.Add(Ob("YardOuterW", C, -22, -44, 2.5f, 2.6f, 12));
        list.Add(Ob("YardOuterE", C, 22, -42, 2.5f, 2.6f, 12));
        list.Add(Ob("YardLowW", L, -17.5f, -42, 3, 1.1f, 0.6f));
        list.Add(Ob("YardLowE", L, 17.5f, -40, 3, 1.1f, 0.6f));
        list.Add(Ob("YardLowC", L, 2.5f, -42, 0.6f, 1.1f, 3));
        list.Add(Ob("YardCrate1", K, -3, -30, 1.3f, 1.3f, 1.3f));
        list.Add(Ob("YardCrate2", K, 3.5f, -24, 1.3f, 1.3f, 1.3f));

        // ---- A 区：围着 relay A 的院子，四面各有一个口子（南门正对中通道）----
        list.Add(Ob("A_S1", W, -7, -20, 6, 3, 0.5f));
        list.Add(Ob("A_S2", W, 7, -20, 6, 3, 0.5f));
        list.Add(Ob("A_N1", W, -6.5f, 0, 7, 3, 0.5f));
        list.Add(Ob("A_N2", W, 6.5f, 0, 7, 3, 0.5f));
        list.Add(Ob("A_W1", W, -10, -15.5f, 0.5f, 3, 9));
        list.Add(Ob("A_W2", W, -10, -2.5f, 0.5f, 3, 5));
        list.Add(Ob("A_E1", W, 10, -4.5f, 0.5f, 3, 9));
        list.Add(Ob("A_E2", W, 10, -17.5f, 0.5f, 3, 5));
        list.Add(Ob("A_Low1", L, -3.5f, -13.5f, 3, 1.1f, 0.6f));
        list.Add(Ob("A_Low2", L, 3.5f, -6.5f, 3, 1.1f, 0.6f));
        list.Add(Ob("A_Crate", K, -6, -5, 1.3f, 1.3f, 1.3f));

        // ---- A → B：开阔地上的零散掩体 ----
        list.Add(Ob("AB_1", C, 24, -16, 2.5f, 2.6f, 12, 90));
        list.Add(Ob("AB_2", C, 38, -26, 2.5f, 2.6f, 12));
        list.Add(Ob("AB_3", C, 34, -6, 2.5f, 2.6f, 6, 60));
        list.Add(Ob("AB_Low", L, 45, -20, 0.6f, 1.1f, 3));

        // ---- B 区：配电室（没有屋顶的房间），西 / 北 / 南各一扇门，东墙是实的 ----
        list.Add(Ob("B_W1", W, 52, -24.5f, 0.5f, 3.2f, 5));
        list.Add(Ob("B_W2", W, 52, -15.5f, 0.5f, 3.2f, 5));
        list.Add(Ob("B_E", W, 68, -20, 0.5f, 3.2f, 14));
        list.Add(Ob("B_N1", W, 56, -13, 8, 3.2f, 0.5f));
        list.Add(Ob("B_N2", W, 66, -13, 4, 3.2f, 0.5f));
        list.Add(Ob("B_S1", W, 55, -27, 6, 3.2f, 0.5f));
        list.Add(Ob("B_S2", W, 65, -27, 6, 3.2f, 0.5f));
        list.Add(Ob("B_Crate", K, 56, -18.5f, 1.4f, 1.2f, 1.4f));
        list.Add(Ob("B_Low", L, 64, -22, 0.6f, 1.1f, 3));

        // ---- B ↔ C 连接通道 ----
        list.Add(Ob("BC_1", C, 44, 4, 2.5f, 2.6f, 12, 45));
        list.Add(Ob("BC_2", C, 24, 28, 2.5f, 2.6f, 12, 45));
        list.Add(Ob("BC_3", C, 40, 24, 2.5f, 2.6f, 6, -30));
        list.Add(Ob("BC_Low", L, 30, 15, 3, 1.1f, 0.6f));

        // ---- A → C ----
        list.Add(Ob("AC_1", C, -9, 20, 2.5f, 2.6f, 12, 90));
        list.Add(Ob("AC_2", C, 10, 33, 2.5f, 2.6f, 12));
        list.Add(Ob("AC_3", C, -7, 44, 2.5f, 2.6f, 6, 25));

        // ---- C 区：通信塔下的开阔地；两侧的集装箱挡住刷怪点，敌人会从箱子后面冒出来 ----
        list.Add(Ob("C_W", C, -15, 57, 2.5f, 2.6f, 12));
        list.Add(Ob("C_E", C, 15, 59, 2.5f, 2.6f, 12));
        list.Add(Ob("C_Mast", W, 2.4f, 62.4f, 1, 12, 1));             // 通信塔的占位：一根高柱子，远处就能看到 C 在哪
        list.Add(Ob("C_Low1", L, -4, 55.5f, 3, 1.1f, 0.6f));
        list.Add(Ob("C_Low2", L, 4, 65, 3, 1.1f, 0.6f));
        list.Add(Ob("C_Low3", L, -5.5f, 63, 0.6f, 1.1f, 3));
        list.Add(Ob("C_Crate", K, 5.5f, 56.5f, 1.3f, 1.3f, 1.3f));

        // ---- 撤离点：围着信标（0, 90）的院子，西 / 北 / 东各一个 5 m 的口子 = 防守的三个入口；南面 6 m 的口子是小队自己进来的路 ----
        list.Add(Ob("X_N1", W, -10.25f, 100, 15.5f, 3, 0.5f));
        list.Add(Ob("X_N2", W, 10.25f, 100, 15.5f, 3, 0.5f));
        list.Add(Ob("X_W1", W, -18, 83.75f, 0.5f, 3, 7.5f));
        list.Add(Ob("X_W2", W, -18, 96.25f, 0.5f, 3, 7.5f));
        list.Add(Ob("X_E1", W, 18, 83.75f, 0.5f, 3, 7.5f));
        list.Add(Ob("X_E2", W, 18, 96.25f, 0.5f, 3, 7.5f));
        list.Add(Ob("X_S1", W, -10.5f, 80, 15, 3, 0.5f));
        list.Add(Ob("X_S2", W, 10.5f, 80, 15, 3, 0.5f));
        list.Add(Ob("X_LowW", L, -11, 90, 0.6f, 1.1f, 3));           // 三块矮掩体，各对着一个入口
        list.Add(Ob("X_LowE", L, 11, 90, 0.6f, 1.1f, 3));
        list.Add(Ob("X_LowN", L, 0, 95.5f, 3, 1.1f, 0.6f));

        // ================= v0.9：建筑（试玩反馈"地图建筑物再多再丰富一些"）=================
        // 规矩：能进人的屋子墙高 3.2 m、屋顶顶面 3.5 m——低于无人机的最低飞行高度（4 m），它不会穿墙；
        // 屋顶挡得住无人机的子弹，所以屋里是躲无人机的地方。门洞至少 2.5 m 宽。高过 4 m 的只有几根细烟囱 / 铁塔（当地标用）。
        // 都不在主路正中：贴着 A → B、A → C、B ↔ C 三条路的侧面，给交火提供侧翼和室内。

        // ---- 西仓库（A → C 的西侧，带屋顶）：12 × 10 m，东门对着主路，南门对着 A 区 ----
        list.Add(Ob("WH_N", W, -24, 35, 12.5f, 3.2f, 0.5f));
        list.Add(Ob("WH_W", W, -30, 30, 0.5f, 3.2f, 10));
        list.Add(Ob("WH_S1", W, -27.75f, 25, 4.5f, 3.2f, 0.5f));
        list.Add(Ob("WH_S2", W, -20.25f, 25, 4.5f, 3.2f, 0.5f));      // 南门 x −25.5..−22.5
        list.Add(Ob("WH_E1", W, -18, 26.75f, 0.5f, 3.2f, 3.5f));
        list.Add(Ob("WH_E2", W, -18, 33.25f, 0.5f, 3.2f, 3.5f));      // 东门 z 28.5..31.5
        list.Add(ObY("WH_Roof", R, -24, 3.2f, 30, 13, 0.3f, 11));
        list.Add(Ob("WH_Low", L, -24, 30, 3, 1.1f, 0.6f));
        list.Add(Ob("WH_Crate1", K, -27, 32.5f, 1.4f, 1.3f, 1.4f));
        list.Add(Ob("WH_Crate2", K, -20.5f, 27.5f, 1.3f, 1.3f, 1.3f));
        list.Add(Ob("WH_Chimney", B, -31.5f, 36.5f, 1.6f, 14, 1.6f));

        // ---- A → B 之间的废墟（半边屋顶）：10 × 9 m，北墙塌了一个 4 m 的口子，西墙塌了一半，南面一个门 ----
        list.Add(Ob("ABR_N1", W, 25.5f, -25, 3, 3, 0.5f));
        list.Add(Ob("ABR_N2", W, 32.5f, -25, 3, 3, 0.5f));
        list.Add(Ob("ABR_S1", W, 26, -34, 4, 3, 0.5f));
        list.Add(Ob("ABR_S2", W, 32.25f, -34, 3.5f, 3, 0.5f));        // 南门 x 28..30.5
        list.Add(Ob("ABR_W", W, 24, -32, 0.5f, 3, 4));                // 西墙只剩南半截
        list.Add(Ob("ABR_E", W, 34, -29.5f, 0.5f, 3, 9.5f));
        list.Add(ObY("ABR_Roof", R, 31.25f, 3, -29.5f, 6, 0.3f, 9.5f)); // 只剩东半边
        list.Add(Ob("ABR_Low", L, 27.5f, -29.5f, 0.6f, 1.1f, 3));
        list.Add(Ob("ABR_Crate", K, 32, -32, 1.3f, 1.3f, 1.3f));
        list.Add(Ob("ABR_Pylon", B, 36, -38, 1.2f, 12, 1.2f));

        // ---- 泵房（B ↔ C 通道东侧，带屋顶）：8 × 8 m，南门、西门，屋里一台机器 ----
        list.Add(Ob("PH_N", W, 54, 24, 8.5f, 3.2f, 0.5f));
        list.Add(Ob("PH_E", W, 58, 20, 0.5f, 3.2f, 8));
        list.Add(Ob("PH_S1", W, 51.375f, 16, 2.75f, 3.2f, 0.5f));
        list.Add(Ob("PH_S2", W, 56.625f, 16, 2.75f, 3.2f, 0.5f));     // 南门 x 52.75..55.25
        list.Add(Ob("PH_W1", W, 50, 17.375f, 0.5f, 3.2f, 2.75f));
        list.Add(Ob("PH_W2", W, 50, 22.625f, 0.5f, 3.2f, 2.75f));     // 西门 z 18.75..21.25
        list.Add(ObY("PH_Roof", R, 54, 3.2f, 20, 9, 0.3f, 9));
        list.Add(Ob("PH_Machine", B, 55.5f, 21.5f, 2.5f, 2, 2.5f));
        list.Add(Ob("PH_Chimney", B, 59.5f, 25.5f, 1.4f, 11, 1.4f));
        list.Add(Ob("PH_Tank", B, 44, 14, 3.5f, 2.8f, 3.5f));         // 泵房西南的储罐：通道上的一块硬掩体

        // ---- 变电站废墟（C 区东南，没有屋顶）：北墙、东墙完整，南墙半截，西面只剩一段矮墙；里面两台变压器 ----
        list.Add(Ob("SUB_N", W, 27, 50, 10.5f, 3, 0.5f));
        list.Add(Ob("SUB_E", W, 32, 45, 0.5f, 3, 10));
        list.Add(Ob("SUB_S", W, 29.5f, 40, 5, 3, 0.5f));
        list.Add(Ob("SUB_WLow", L, 22, 46.5f, 0.6f, 1.1f, 3));
        list.Add(Ob("SUB_Block1", B, 29, 47, 2.5f, 2.2f, 2.5f));
        list.Add(Ob("SUB_Block2", B, 29, 43, 2.5f, 2.2f, 2.5f));
        list.Add(Ob("SUB_Pylon", B, 33.5f, 51.5f, 1.2f, 13, 1.2f));

        // ---- 出生点两侧的小屋：潜行开场多两块能躲的地方（离小队出生的位置 9 m 以上）----
        list.Add(Ob("SP_ShedW", B, -11, -73, 4, 3, 5));
        list.Add(Ob("SP_ShedE", B, 12, -71, 5, 3, 3.5f));

        // ---- 开阔地上的设备：三条路各一块，实心、齐胸以上 ----
        list.Add(Ob("AB_Tank", B, 43, -7, 3.5f, 2.6f, 3.5f));         // A → B，配电室西北
        list.Add(Ob("AC_Gen", B, 13, 13, 3, 2.4f, 4));                // A → C 主路东侧
        list.Add(Ob("AC_TankW", B, -14, 12, 3.2f, 2.6f, 3.2f));       // A → C 主路西侧

        // ================= v0.9.4：更多建筑 + 地形（试玩反馈"再增加游戏环境建筑，地形增加"）=================
        const LevelConfig.ObstacleKind PF = LevelConfig.ObstacleKind.Platform; // 高台：顶面能走，只能从坡道上去
        const LevelConfig.ObstacleKind RP = LevelConfig.ObstacleKind.Ramp;     // 坡道：size = (宽, 升高, 水平长度)，yaw 0 朝 +z 往上
        const LevelConfig.ObstacleKind RK = LevelConfig.ObstacleKind.Rock;     // 岩石：歪着的实心块，高度别低于 1.8 m
        // 地形的规矩（LevelConfig.ObstacleKind 的注释里也有）：高台 1.2 m 高；离精英的岗位 (0, 72) 60 m 以上；离 relay 20 m 以上；
        // 离开场的潜行路线 25 m 以上。所以两座高台都在地图的南半边，一西一东。

        // ---- 西区（A 的西面，原来是一片空地）：车间（带屋顶）+ 西高台 + 岩石 ----
        // 车间 12 × 10 m：东门对着 A 的西门，北门对着仓库方向
        list.Add(Ob("WS_W", W, -46, -5, 0.5f, 3.2f, 10));
        list.Add(Ob("WS_S", W, -40, -10, 12.5f, 3.2f, 0.5f));
        list.Add(Ob("WS_E1", W, -34, -8.5f, 0.5f, 3.2f, 3));
        list.Add(Ob("WS_E2", W, -34, -1.75f, 0.5f, 3.2f, 3.5f));      // 东门 z −7..−3.5
        list.Add(Ob("WS_N1", W, -44.25f, 0, 3.5f, 3.2f, 0.5f));
        list.Add(Ob("WS_N2", W, -36.75f, 0, 5.5f, 3.2f, 0.5f));       // 北门 x −42.5..−39.5
        list.Add(ObY("WS_Roof", R, -40, 3.2f, -5, 13, 0.3f, 11));
        list.Add(Ob("WS_Machine", B, -43, -7, 2.5f, 2, 2.5f));
        list.Add(Ob("WS_Low", L, -38.5f, -3, 0.6f, 1.1f, 3));
        list.Add(Ob("WS_Crate", K, -36.5f, -8, 1.3f, 1.3f, 1.3f));
        list.Add(Ob("WS_Chimney", B, -47.5f, 1.5f, 1.4f, 12, 1.4f));
        // 西高台 12 × 14 m：东面、北面各一条坡道；东沿有两段胸墙（中间的缺口是坡道），台上一个箱子
        list.Add(Ob("PL_West", PF, -52, -23, 12, 1.2f, 14));
        list.Add(Ob("PL_WestRampE", RP, -44, -23, 4, 1.2f, 4, -90));  // 从东边 (−42) 往西上到 (−46)
        list.Add(Ob("PL_WestRampN", RP, -52, -14, 4, 1.2f, 4, 180));  // 从北边 (−12) 往南上到 (−16)
        list.Add(ObY("PL_WestWallS", L, -46.4f, 1.2f, -27.75f, 0.6f, 1, 4.5f));
        list.Add(ObY("PL_WestWallN", L, -46.4f, 1.2f, -18.5f, 0.6f, 1, 5));
        list.Add(ObY("PL_WestCrate", K, -54, 1.2f, -26, 1.3f, 1.3f, 1.3f));
        list.Add(Ob("W_Rock1", RK, -30, -22, 4, 2.2f, 3, 25));
        list.Add(Ob("W_Rock2", RK, -60, -6, 5, 2.6f, 4, -15));
        list.Add(Ob("W_Rock3", RK, -33, 13, 3.5f, 2, 3, 40));
        list.Add(Ob("W_Rock4", RK, -62, 16, 6, 3, 4, 10));
        list.Add(Ob("W_Berm", L, -27, -14, 0.7f, 1.1f, 4));           // A 西门外的一段矮土堤

        // ---- 西北油罐区（A → C 的西侧，仓库再往北）：三个储罐 + 一段管架，都低于 4 m ----
        list.Add(Ob("TF_Tank1", B, -42, 46, 4, 3.2f, 4));
        list.Add(Ob("TF_Tank2", B, -42, 53, 4, 3.2f, 4));
        list.Add(Ob("TF_Tank3", B, -48, 49.5f, 4, 3.2f, 4));
        list.Add(Ob("TF_Pipes", L, -45, 57.5f, 8, 1.1f, 0.6f));
        list.Add(Ob("TF_Rock", RK, -52, 62, 5, 2.4f, 3.5f, -30));

        // ---- 东北厂房（C 区东面、泵房北面，带屋顶）：16 × 14 m，南门、西门；离精英的岗位 47 m（它的感知距离 45 m）----
        list.Add(Ob("FH_N", W, 50, 58, 16.5f, 3.2f, 0.5f));
        list.Add(Ob("FH_E", W, 58, 51, 0.5f, 3.2f, 14));
        list.Add(Ob("FH_S1", W, 44.5f, 44, 5, 3.2f, 0.5f));
        list.Add(Ob("FH_S2", W, 54, 44, 8, 3.2f, 0.5f));              // 南门 x 47..50
        list.Add(Ob("FH_W1", W, 42, 46.25f, 0.5f, 3.2f, 4.5f));
        list.Add(Ob("FH_W2", W, 42, 54.75f, 0.5f, 3.2f, 6.5f));       // 西门 z 48.5..51.5
        list.Add(ObY("FH_Roof", R, 50, 3.2f, 51, 17, 0.3f, 15));
        list.Add(Ob("FH_Press", B, 53.5f, 53.5f, 3, 2.2f, 3));
        list.Add(Ob("FH_Low1", L, 46, 51, 0.6f, 1.1f, 3));
        list.Add(Ob("FH_Low2", L, 51, 47.5f, 3, 1.1f, 0.6f));
        list.Add(Ob("FH_Crate1", K, 43.5f, 46.5f, 1.3f, 1.3f, 1.3f));
        list.Add(Ob("FH_Crate2", K, 56, 46, 1.3f, 1.3f, 1.3f));
        list.Add(Ob("FH_Stack", B, 59.5f, 59.5f, 1.5f, 15, 1.5f));

        // ---- 东高台（泵房南面、配电室北面）12 × 12 m：西面、北面各一条坡道，南沿一段胸墙 ----
        list.Add(Ob("PL_East", PF, 68, 12, 12, 1.2f, 12));
        list.Add(Ob("PL_EastRampW", RP, 60, 12, 4, 1.2f, 4, 90));     // 从西边 (58) 往东上到 (62)
        list.Add(Ob("PL_EastRampN", RP, 70, 20, 4, 1.2f, 4, 180));    // 从北边 (22) 往南上到 (18)
        list.Add(ObY("PL_EastWall", L, 68, 1.2f, 6.4f, 8, 1, 0.6f));

        // ---- 配电室东面：两个集装箱和一块岩石（原来是空的）----
        list.Add(Ob("EB_1", C, 80, -6, 2.5f, 2.6f, 12));
        list.Add(Ob("EB_2", C, 86, 4, 2.5f, 2.6f, 12, 90));
        list.Add(Ob("EB_Rock", RK, 90, -10, 5, 2.4f, 4, 20));

        // ---- 堆场东南（出生点东面的空地）：两块岩石 ----
        list.Add(Ob("S_Rock1", RK, 38, -52, 4, 2.2f, 3.5f, -20));
        list.Add(Ob("S_Rock2", RK, 55, -50, 5, 2.8f, 4, 35));

        // ---- 码头（撤离点两侧）：两台龙门吊（细腿 + 14 m 高的横梁，无人机从梁下面过）和两块岩石 ----
        list.Add(Ob("DockW_Leg1", B, -30, 108, 1.2f, 14, 1.2f));
        list.Add(Ob("DockW_Leg2", B, -30, 120, 1.2f, 14, 1.2f));
        list.Add(ObY("DockW_Beam", R, -30, 14, 114, 1.6f, 1.2f, 16));
        list.Add(Ob("DockE_Leg1", B, 30, 108, 1.2f, 14, 1.2f));
        list.Add(Ob("DockE_Leg2", B, 30, 120, 1.2f, 14, 1.2f));
        list.Add(ObY("DockE_Beam", R, 30, 14, 114, 1.6f, 1.2f, 16));
        list.Add(Ob("N_Rock1", RK, -52, 102, 5, 2.6f, 4, 15));
        list.Add(Ob("N_Rock2", RK, 50, 108, 4.5f, 2.4f, 3.5f, -25));

        return list.ToArray();
    }

    static Vector3 V(float x, float z) => new Vector3(x, 0f, z);

    static LevelConfig.PointDef P(string label, float x, float z) =>
        new LevelConfig.PointDef { label = label, position = new Vector3(x, 0f, z) };

    static LevelConfig.PatrolRoute Route(string label, params Vector3[] waypoints) =>
        new LevelConfig.PatrolRoute { label = label, waypoints = waypoints };

    // 三种光色（ART_BIBLE §3）：钠灯的琥珀色、荧光灯的冷白偏绿、警示灯的琥珀
    static readonly Color Sodium = new Color(1f, 0.62f, 0.3f);
    static readonly Color Fluorescent = new Color(0.78f, 0.92f, 0.86f);
    static readonly Color Amber = new Color(1f, 0.5f, 0.1f);

    static LevelConfig.LightDef Fixture(LevelConfig.LightDef def, LevelConfig.LightFixture fixture, float yaw, bool shadows = false)
    {
        def.fixture = fixture;
        def.yaw = yaw;
        def.shadows = shadows;
        return def;
    }

    static LevelConfig.LightDef Light(string label, float x, float z, bool blackoutable, float range, float intensity, Color color, float height = 0f) =>
        new LevelConfig.LightDef { label = label, position = new Vector3(x, 0f, z), blackoutable = blackoutable, range = range, intensity = intensity, color = color, height = height };

    static LevelConfig.ObstacleDef Ob(string label, LevelConfig.ObstacleKind kind, float x, float z,
        float width, float height, float length, float yaw = 0f) =>
        new LevelConfig.ObstacleDef { label = label, kind = kind, position = new Vector3(x, 0f, z), size = new Vector3(width, height, length), yaw = yaw };

    /// <summary>底面不在地上的盒子（屋顶板）：y = 底面的高度。</summary>
    static LevelConfig.ObstacleDef ObY(string label, LevelConfig.ObstacleKind kind, float x, float y, float z,
        float width, float height, float length) =>
        new LevelConfig.ObstacleDef { label = label, kind = kind, position = new Vector3(x, y, z), size = new Vector3(width, height, length) };
}

public static class Scaffold
{
    const string ScenePath = "Assets/Scenes/Bootstrap.unity";
    const string DataDir = "Assets/Data";
    const string ConfigPath = "Assets/Data/LevelConfig.asset";
    const string CombatPath = "Assets/Data/CombatConfig.asset";

    /// <summary>从零新建 Bootstrap 场景。会覆盖现有的 Bootstrap.unity。</summary>
    public static string Create()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory("Assets/Scenes");

        var cfg = AssetDatabase.LoadAssetAtPath<LevelConfig>(ConfigPath);
        if (cfg == null)
        {
            cfg = ScriptableObject.CreateInstance<LevelConfig>();
            AssetDatabase.CreateAsset(cfg, ConfigPath);
        }
        LevelData.Apply(cfg);
        EditorUtility.SetDirty(cfg);

        var combat = AssetDatabase.LoadAssetAtPath<CombatConfig>(CombatPath);
        if (combat == null)
        {
            combat = ScriptableObject.CreateInstance<CombatConfig>();
            AssetDatabase.CreateAsset(combat, CombatPath);
        }
        AssetDatabase.SaveAssets();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("SceneBuilder");
        root.AddComponent<GameState>();
        var sb = root.AddComponent<SceneBuilder>();
        sb.SetConfig(cfg);
        sb.SetCombatConfig(combat);
        sb.SetLook(AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(AssetRefs.LookProfilePath)); // 没有就不生成 Volume，见 Look.cs
        sb.Build(true);
        EditorSceneManager.SaveScene(scene, ScenePath);

        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (!scenes.Exists(s => s.path == ScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        AssetDatabase.Refresh();
        return $"OK scene={ScenePath} relays={cfg.relays.Length} obstacles={cfg.obstacles.Length}";
    }
}

// <infill>
// 由 AgentScripts/art/infill_layout.py 生成，不要手改：改规则去改那个脚本再重跑。
public static class Infill
{
    public static LevelConfig.ObstacleDef[] Obstacles() => new[]
    {
        new LevelConfig.ObstacleDef { label = "IFTank_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(85.4f, 0f, 35f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(90f, 0f, 35f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(94.6f, 0f, 35f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_1", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(87.7f, 0f, 33f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFShed_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-99.7f, 0f, -16.5f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-93.5f, 0f, -18.2f), size = new Vector3(4f, 3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_1", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-96.7f, 0f, -20.2f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_2", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-93.9f, 0f, -13.8f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-88.8f, 0f, 65.3f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-88.8f, 0f, 68.8f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-88.8f, 0f, 72.3f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_1", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-91.4f, 0f, 68.8f), size = new Vector3(0.5f, 3f, 10f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_3", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-85.4f, 0f, 67.1f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCont_1", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(56.9f, 0f, -103.9f), size = new Vector3(2.5f, 2.6f, 12f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCont_2", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(60.5f, 0f, -100.9f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCont_3", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(55.3f, 0f, -98.6f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_2", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(63.1f, 0f, -98.5f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_2", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-84.5f, 0f, -42.5f), size = new Vector3(0.5f, 3f, 7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_3", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-84.5f, 0f, -34.5f), size = new Vector3(0.5f, 3f, 7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_4", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-87.75f, 0f, -38.5f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_5", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-81.25f, 0f, -41.4f), size = new Vector3(0.5f, 3f, 2.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_6", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-81.25f, 0f, -35.6f), size = new Vector3(0.5f, 3f, 2.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRoof_1", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-84.5f, 3f, -38.5f), size = new Vector3(8.5f, 0.3f, 7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-85.9f, 0f, -36.9f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFChim_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-86.9f, 0f, -43.9f), size = new Vector3(1.5f, 12f, 1.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRock_1", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(67.1f, 0f, 82.9f), size = new Vector3(4.5f, 2.4f, 3.5f), yaw = 110f },
        new LevelConfig.ObstacleDef { label = "IFRock_2", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(68.1f, 0f, 86.7f), size = new Vector3(3.5f, 2f, 3f), yaw = 160f },
        new LevelConfig.ObstacleDef { label = "IFLow_4", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(64.9f, 0f, 85f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-78.6f, 0f, -21f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-74f, 0f, -21f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-69.4f, 0f, -21f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_5", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-76.3f, 0f, -23f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFShed_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(107f, 0f, 3.3f), size = new Vector3(4f, 3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFShed_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(108.7f, 0f, 9.5f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_3", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(110.7f, 0f, 6.3f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_6", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(104.3f, 0f, 9.1f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-42.8f, 0f, -89.2f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-42.8f, 0f, -85.7f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-42.8f, 0f, -82.2f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_7", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-45.4f, 0f, -85.7f), size = new Vector3(0.5f, 3f, 10f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_7", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-39.4f, 0f, -87.4f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCont_4", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(-84.1f, 0f, 98.1f), size = new Vector3(2.5f, 2.6f, 12f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCont_5", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(-80.5f, 0f, 101.1f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCont_6", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(-85.7f, 0f, 103.4f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_4", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-77.9f, 0f, 103.5f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_8", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-60.5f, 0f, -53f), size = new Vector3(0.5f, 3f, 7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_9", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-52.5f, 0f, -53f), size = new Vector3(0.5f, 3f, 7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_10", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-56.5f, 0f, -49.75f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_11", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-59.4f, 0f, -56.25f), size = new Vector3(0.5f, 3f, 2.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_12", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-53.6f, 0f, -56.25f), size = new Vector3(0.5f, 3f, 2.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRoof_2", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-56.5f, 3f, -53f), size = new Vector3(8.5f, 0.3f, 7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-54.9f, 0f, -51.6f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFChim_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-61.9f, 0f, -50.6f), size = new Vector3(1.5f, 12f, 1.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRock_3", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(83.1f, 0f, 80.9f), size = new Vector3(4.5f, 2.4f, 3.5f), yaw = 110f },
        new LevelConfig.ObstacleDef { label = "IFRock_4", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(84.1f, 0f, 84.7f), size = new Vector3(3.5f, 2f, 3f), yaw = 160f },
        new LevelConfig.ObstacleDef { label = "IFLow_8", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(80.9f, 0f, 83f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-99f, 0f, 41.9f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-99f, 0f, 46.5f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_9", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-99f, 0f, 51.1f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_9", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-97f, 0f, 44.2f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-27.5f, 0f, -103.2f), size = new Vector3(4f, 3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFShed_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-25.8f, 0f, -97f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_5", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-23.8f, 0f, -100.2f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_10", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-30.2f, 0f, -97.4f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(76.7f, 0f, 60.3f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(76.7f, 0f, 63.8f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(76.7f, 0f, 67.3f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_13", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(74.1f, 0f, 63.8f), size = new Vector3(0.5f, 3f, 10f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_11", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(80.1f, 0f, 62.1f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCont_7", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(98.9f, 0f, 73.6f), size = new Vector3(2.5f, 2.6f, 12f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCont_8", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(102.5f, 0f, 76.6f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCont_9", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(97.3f, 0f, 78.9f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_6", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(105.1f, 0f, 79f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_14", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-105.5f, 0f, 20.5f), size = new Vector3(0.5f, 3f, 7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_15", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-105.5f, 0f, 28.5f), size = new Vector3(0.5f, 3f, 7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_16", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-108.75f, 0f, 24.5f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_17", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-102.25f, 0f, 21.6f), size = new Vector3(0.5f, 3f, 2.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_18", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-102.25f, 0f, 27.4f), size = new Vector3(0.5f, 3f, 2.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRoof_3", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-105.5f, 3f, 24.5f), size = new Vector3(8.5f, 0.3f, 7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_9", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-106.9f, 0f, 26.1f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFChim_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-107.9f, 0f, 19.1f), size = new Vector3(1.5f, 12f, 1.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRock_5", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(-106.9f, 0f, 63.4f), size = new Vector3(4.5f, 2.4f, 3.5f), yaw = 110f },
        new LevelConfig.ObstacleDef { label = "IFRock_6", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(-105.9f, 0f, 67.2f), size = new Vector3(3.5f, 2f, 3f), yaw = 160f },
        new LevelConfig.ObstacleDef { label = "IFLow_12", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-109.1f, 0f, 65.5f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_10", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-108f, 0f, -79.6f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_11", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-108f, 0f, -75f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_12", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-108f, 0f, -70.4f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_13", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-106f, 0f, -77.3f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(24.3f, 0f, -104.5f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(30.5f, 0f, -106.2f), size = new Vector3(4f, 3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_7", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(27.3f, 0f, -108.2f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_14", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(30.1f, 0f, -101.8f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_10", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(107.7f, 0f, 51.3f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(107.7f, 0f, 54.8f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_11", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(107.7f, 0f, 58.3f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_19", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(105.1f, 0f, 54.8f), size = new Vector3(0.5f, 3f, 10f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_15", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(111.1f, 0f, 53.1f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCont_10", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(32.4f, 0f, -80.4f), size = new Vector3(2.5f, 2.6f, 12f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCont_11", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(36f, 0f, -77.4f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCont_12", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(30.8f, 0f, -75.1f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_8", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(38.6f, 0f, -75f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_20", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-77.5f, 0f, 85f), size = new Vector3(0.5f, 3f, 7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_21", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-69.5f, 0f, 85f), size = new Vector3(0.5f, 3f, 7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_22", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-73.5f, 0f, 88.25f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_23", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-76.4f, 0f, 81.75f), size = new Vector3(0.5f, 3f, 2.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_24", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-70.6f, 0f, 81.75f), size = new Vector3(0.5f, 3f, 2.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRoof_4", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-73.5f, 3f, 85f), size = new Vector3(8.5f, 0.3f, 7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_12", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-71.9f, 0f, 86.4f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFChim_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-78.9f, 0f, 87.4f), size = new Vector3(1.5f, 12f, 1.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRock_7", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(-104.4f, 0f, 100.4f), size = new Vector3(4.5f, 2.4f, 3.5f), yaw = 110f },
        new LevelConfig.ObstacleDef { label = "IFRock_8", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(-103.4f, 0f, 104.2f), size = new Vector3(3.5f, 2f, 3f), yaw = 160f },
        new LevelConfig.ObstacleDef { label = "IFLow_16", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-106.6f, 0f, 102.5f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_13", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-102.1f, 0f, 83f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_14", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-97.5f, 0f, 83f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_15", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-92.9f, 0f, 83f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_17", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-99.8f, 0f, 81f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFShed_9", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-88.2f, 0f, 22f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_10", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-82f, 0f, 20.3f), size = new Vector3(4f, 3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_9", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-85.2f, 0f, 18.3f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_18", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-82.4f, 0f, 24.7f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_25", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-109.95f, 0f, -49.5f), size = new Vector3(0.5f, 3f, 10f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_26", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-95.95f, 0f, -52.75f), size = new Vector3(0.5f, 3f, 3.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_27", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-95.95f, 0f, -46.25f), size = new Vector3(0.5f, 3f, 3.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_28", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-102.95f, 0f, -44.5f), size = new Vector3(0.5f, 3f, 14.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_29", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-107.325f, 0f, -54.5f), size = new Vector3(0.5f, 3f, 5.75f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_30", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-98.575f, 0f, -54.5f), size = new Vector3(0.5f, 3f, 5.75f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRoof_5", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-102.95f, 3f, -49.5f), size = new Vector3(14.5f, 0.3f, 10.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_13", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-106.95f, 0f, -46.9f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_14", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-99.45f, 0f, -46.9f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_10", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-107.95f, 0f, -52.7f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFChim_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-111.55f, 0f, -46f), size = new Vector3(1.5f, 12f, 1.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_11", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-66.5f, 0f, 29.15f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_12", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-52.5f, 0f, 29.15f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_13", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-59.5f, 0f, 32.65f), size = new Vector3(4f, 3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_11", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-61.2f, 0f, 26.8f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_12", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-59.8f, 0f, 26.8f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_19", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-56.3f, 0f, 25.9f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-71f, 0f, 64f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-71f, 0f, 68f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-71f, 0f, 72f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_31", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-73.4f, 0f, 68f), size = new Vector3(0.5f, 3f, 12.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_32", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-71.4f, 0f, 62f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_33", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-71.4f, 0f, 74f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFGen_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-66.9f, 0f, 64.6f), size = new Vector3(3f, 2.4f, 4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPylon_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-66.8f, 0f, 73.2f), size = new Vector3(1.2f, 13f, 1.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_20", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-66.2f, 0f, 69.2f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_16", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(100.65f, 0f, 88.6f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_17", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(100.65f, 0f, 93.2f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_18", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(105.25f, 0f, 88.6f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_19", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(105.25f, 0f, 93.2f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFGen_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(102.95f, 0f, 97.5f), size = new Vector3(3f, 2.4f, 4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_21", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(108.65f, 0f, 91.6f), size = new Vector3(0.6f, 1.1f, 6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_34", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-67f, 0f, 44f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_35", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-67f, 0f, 53f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_36", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-70.5f, 0f, 48.5f), size = new Vector3(0.5f, 3f, 9.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRoof_6", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-67f, 3f, 48.5f), size = new Vector3(9.5f, 0.3f, 7.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCont_13", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(-67.1f, 0f, 46.6f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_13", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-68.8f, 0f, 50.7f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_37", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(107.7f, 0f, 28.5f), size = new Vector3(0.5f, 3f, 7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_38", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(104.45f, 0f, 32.1f), size = new Vector3(0.5f, 3f, 7.7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_39", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(106.1f, 0f, 35.7f), size = new Vector3(0.5f, 3f, 3.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRock_9", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(107.8f, 0f, 32.7f), size = new Vector3(3.5f, 2f, 3f), yaw = 130f },
        new LevelConfig.ObstacleDef { label = "IFLow_22", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(110.9f, 0f, 34.9f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_14", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(110.6f, 0f, 30.1f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_40", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-103f, 0f, -106.45f), size = new Vector3(0.5f, 3f, 10f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_41", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-99.75f, 0f, -92.45f), size = new Vector3(0.5f, 3f, 3.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_42", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-106.25f, 0f, -92.45f), size = new Vector3(0.5f, 3f, 3.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_43", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-108f, 0f, -99.45f), size = new Vector3(0.5f, 3f, 14.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_44", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-98f, 0f, -103.825f), size = new Vector3(0.5f, 3f, 5.75f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_45", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-98f, 0f, -95.075f), size = new Vector3(0.5f, 3f, 5.75f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRoof_7", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-103f, 3f, -99.45f), size = new Vector3(14.5f, 0.3f, 10.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_15", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-105.6f, 0f, -103.45f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_16", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-105.6f, 0f, -95.95f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_15", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-99.8f, 0f, -104.45f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFChim_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-106.5f, 0f, -108.05f), size = new Vector3(1.5f, 12f, 1.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFShed_14", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(76f, 0f, 104.65f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_15", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(90f, 0f, 104.65f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFShed_16", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(83f, 0f, 108.15f), size = new Vector3(4f, 3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_16", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(81.3f, 0f, 102.3f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_17", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(82.7f, 0f, 102.3f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_23", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(86.2f, 0f, 101.4f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-36f, 0f, -44f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_9", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-36f, 0f, -40f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_10", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-36f, 0f, -36f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_46", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-38.4f, 0f, -40f), size = new Vector3(0.5f, 3f, 12.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_47", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-36.4f, 0f, -46f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_48", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-36.4f, 0f, -34f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFGen_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-31.9f, 0f, -43.4f), size = new Vector3(3f, 2.4f, 4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPylon_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-31.8f, 0f, -34.8f), size = new Vector3(1.2f, 13f, 1.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_24", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-31.2f, 0f, -38.8f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_20", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(55.1f, 0f, -79.15f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_21", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(59.7f, 0f, -79.15f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_22", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(55.1f, 0f, -83.75f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_23", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(59.7f, 0f, -83.75f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFGen_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(64f, 0f, -81.45f), size = new Vector3(3f, 2.4f, 4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_25", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(58.1f, 0f, -87.15f), size = new Vector3(0.6f, 1.1f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_49", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-43.5f, 0f, -56.5f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_50", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-34.5f, 0f, -56.5f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_51", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-39f, 0f, -53f), size = new Vector3(0.5f, 3f, 9.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRoof_8", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-39f, 3f, -56.5f), size = new Vector3(9.5f, 0.3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCont_14", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(-40.9f, 0f, -56.4f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_18", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-36.8f, 0f, -54.7f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_52", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-82.5f, 0f, -58.2f), size = new Vector3(0.5f, 3f, 7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_53", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-78.9f, 0f, -54.95f), size = new Vector3(0.5f, 3f, 7.7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_54", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-75.3f, 0f, -56.6f), size = new Vector3(0.5f, 3f, 3.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRock_10", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(-78.3f, 0f, -58.3f), size = new Vector3(3.5f, 2f, 3f), yaw = 40f },
        new LevelConfig.ObstacleDef { label = "IFLow_26", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-76.1f, 0f, -61.4f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_19", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-80.9f, 0f, -61.1f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_55", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(71f, 0f, 32.05f), size = new Vector3(0.5f, 3f, 10f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_56", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(74.25f, 0f, 46.05f), size = new Vector3(0.5f, 3f, 3.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_57", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(67.75f, 0f, 46.05f), size = new Vector3(0.5f, 3f, 3.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_58", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(66f, 0f, 39.05f), size = new Vector3(0.5f, 3f, 14.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_59", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(76f, 0f, 34.675f), size = new Vector3(0.5f, 3f, 5.75f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_60", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(76f, 0f, 43.425f), size = new Vector3(0.5f, 3f, 5.75f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRoof_9", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(71f, 3f, 39.05f), size = new Vector3(14.5f, 0.3f, 10.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_17", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(68.4f, 0f, 35.05f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_18", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(68.4f, 0f, 42.55f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_20", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(74.2f, 0f, 34.05f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFChim_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(67.5f, 0f, 30.45f), size = new Vector3(1.5f, 12f, 1.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFShed_17", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-101.15f, 0f, -4f), size = new Vector3(4f, 3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFShed_18", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-101.15f, 0f, 10f), size = new Vector3(4f, 3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFShed_19", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-104.65f, 0f, 3f), size = new Vector3(4f, 3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_21", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-98.8f, 0f, 1.3f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_22", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-98.8f, 0f, 2.7f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_27", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-97.9f, 0f, 6.2f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_11", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(82f, 0f, 18f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_12", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(86f, 0f, 18f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_13", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(90f, 0f, 18f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_61", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(86f, 0f, 20.4f), size = new Vector3(0.5f, 3f, 12.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_62", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(80f, 0f, 18.4f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_63", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(92f, 0f, 18.4f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFGen_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(82.6f, 0f, 13.9f), size = new Vector3(3f, 2.4f, 4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPylon_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(91.2f, 0f, 13.8f), size = new Vector3(1.2f, 13f, 1.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_28", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(87.2f, 0f, 13.2f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_24", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-87.9f, 0f, 52.85f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_25", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-83.3f, 0f, 52.85f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_26", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-87.9f, 0f, 48.25f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_27", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-83.3f, 0f, 48.25f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFGen_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-79f, 0f, 50.55f), size = new Vector3(3f, 2.4f, 4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_29", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-84.9f, 0f, 44.85f), size = new Vector3(0.6f, 1.1f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_64", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-108f, 0f, -31.5f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_65", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-99f, 0f, -31.5f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_66", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-103.5f, 0f, -28f), size = new Vector3(0.5f, 3f, 9.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRoof_10", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-103.5f, 3f, -31.5f), size = new Vector3(9.5f, 0.3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCont_15", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(-105.4f, 0f, -31.4f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_23", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-101.3f, 0f, -29.7f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_67", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(102f, 0f, -11.7f), size = new Vector3(0.5f, 3f, 7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_68", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(105.6f, 0f, -8.45f), size = new Vector3(0.5f, 3f, 7.7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_69", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(109.2f, 0f, -10.1f), size = new Vector3(0.5f, 3f, 3.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRock_11", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(106.2f, 0f, -11.8f), size = new Vector3(3.5f, 2f, 3f), yaw = 40f },
        new LevelConfig.ObstacleDef { label = "IFLow_30", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(108.4f, 0f, -14.9f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_24", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(103.6f, 0f, -14.6f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_70", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-84.95f, 0f, 4.5f), size = new Vector3(0.5f, 3f, 10f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_71", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-70.95f, 0f, 1.25f), size = new Vector3(0.5f, 3f, 3.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_72", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-70.95f, 0f, 7.75f), size = new Vector3(0.5f, 3f, 3.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_73", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-77.95f, 0f, 9.5f), size = new Vector3(0.5f, 3f, 14.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_74", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-82.325f, 0f, -0.5f), size = new Vector3(0.5f, 3f, 5.75f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_75", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-73.575f, 0f, -0.5f), size = new Vector3(0.5f, 3f, 5.75f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRoof_11", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-77.95f, 3f, 4.5f), size = new Vector3(14.5f, 0.3f, 10.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_19", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-81.95f, 0f, 7.1f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_20", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-74.45f, 0f, 7.1f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_25", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-82.95f, 0f, 1.3f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFChim_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-86.55f, 0f, 8f), size = new Vector3(1.5f, 12f, 1.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_14", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-67f, 0f, 97.5f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_15", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-67f, 0f, 101.5f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_16", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-67f, 0f, 105.5f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_76", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-69.4f, 0f, 101.5f), size = new Vector3(0.5f, 3f, 12.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_77", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-67.4f, 0f, 95.5f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_78", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-67.4f, 0f, 107.5f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFGen_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-62.9f, 0f, 98.1f), size = new Vector3(3f, 2.4f, 4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPylon_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-62.8f, 0f, 106.7f), size = new Vector3(1.2f, 13f, 1.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_31", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-62.2f, 0f, 102.7f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_28", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(89.65f, 0f, 49.6f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_29", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(89.65f, 0f, 54.2f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_30", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(94.25f, 0f, 49.6f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_31", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(94.25f, 0f, 54.2f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFGen_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(91.95f, 0f, 58.5f), size = new Vector3(3f, 2.4f, 4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_32", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(97.65f, 0f, 52.6f), size = new Vector3(0.6f, 1.1f, 6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_79", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(36.5f, 0f, -63.2f), size = new Vector3(0.5f, 3f, 7f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_80", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(40.1f, 0f, -59.95f), size = new Vector3(0.5f, 3f, 7.7f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_81", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(43.7f, 0f, -61.6f), size = new Vector3(0.5f, 3f, 3.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRock_12", kind = LevelConfig.ObstacleKind.Rock, position = new Vector3(40.7f, 0f, -63.3f), size = new Vector3(3.5f, 2f, 3f), yaw = 40f },
        new LevelConfig.ObstacleDef { label = "IFLow_33", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(42.9f, 0f, -66.4f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_26", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(38.1f, 0f, -66.1f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_17", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(55f, 0f, -61f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_18", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(59f, 0f, -61f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFXfmr_19", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(63f, 0f, -61f), size = new Vector3(2.5f, 2.2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_82", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(59f, 0f, -58.6f), size = new Vector3(0.5f, 3f, 12.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_83", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(53f, 0f, -60.6f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_84", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(65f, 0f, -60.6f), size = new Vector3(0.5f, 3f, 4.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFGen_9", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(55.6f, 0f, -65.1f), size = new Vector3(3f, 2.4f, 4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPylon_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(64.2f, 0f, -65.2f), size = new Vector3(1.2f, 13f, 1.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_34", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(60.2f, 0f, -65.8f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_85", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-68f, 0f, -39f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_86", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-59f, 0f, -39f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_87", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-63.5f, 0f, -35.5f), size = new Vector3(0.5f, 3f, 9.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRoof_12", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-63.5f, 3f, -39f), size = new Vector3(9.5f, 0.3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCont_16", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(-65.4f, 0f, -38.9f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_27", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-61.3f, 0f, -37.2f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRoof_13", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-42f, 3.6f, -105f), size = new Vector3(6.4f, 0.3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-39.8f, 0f, -107.9f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-39.8f, 0f, -102.1f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-44.2f, 0f, -107.9f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-44.2f, 0f, -102.1f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPump_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-42f, 0f, -106.4f), size = new Vector3(1f, 1.7f, 0.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPump_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-42f, 0f, -103.6f), size = new Vector3(1f, 1.7f, 0.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFSilo_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-25.075f, 0f, -61.9f), size = new Vector3(2.6f, 7f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFSilo_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-25.075f, 0f, -57.1f), size = new Vector3(2.6f, 7f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPipe_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-20.775f, 0f, -61.8f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_21", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-20.675f, 0f, -56.9f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTower_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-41.6f, 0f, 32.5f), size = new Vector3(2.6f, 6f, 2.6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_35", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-38.2f, 0f, 31f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_36", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-40.4f, 0f, 35.7f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_28", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-42.6f, 0f, 35.7f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPipe_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(5.9f, 0f, -107.1f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPipe_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(8.2f, 0f, -107.1f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFFork_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(11.7f, 0f, -107.8f), size = new Vector3(1.4f, 2.2f, 3.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_29", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(6.5f, 0f, -110.9f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_30", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(7.8f, 0f, -110.9f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTruck_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-28f, 0f, -74.5f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRoof_14", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(22.5f, 3.6f, 5.5f), size = new Vector3(6.4f, 0.3f, 5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(24.7f, 0f, 2.6f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(24.7f, 0f, 8.4f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(20.3f, 0f, 2.6f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(20.3f, 0f, 8.4f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPump_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(22.5f, 0f, 4.1f), size = new Vector3(1f, 1.7f, 0.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPump_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(22.5f, 0f, 6.9f), size = new Vector3(1f, 1.7f, 0.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTanker_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(61f, 0f, 107.5f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRoof_15", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(87f, 3.6f, -23f), size = new Vector3(6.4f, 0.3f, 5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_9", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(84.1f, 0f, -25.2f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_10", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(89.9f, 0f, -25.2f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_11", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(84.1f, 0f, -20.8f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_12", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(89.9f, 0f, -20.8f), size = new Vector3(0.4f, 3.6f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPump_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(85.6f, 0f, -23f), size = new Vector3(1f, 1.7f, 0.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPump_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(88.4f, 0f, -23f), size = new Vector3(1f, 1.7f, 0.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFSilo_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-15.075f, 0f, -111.4f), size = new Vector3(2.6f, 7f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFSilo_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-15.075f, 0f, -106.6f), size = new Vector3(2.6f, 7f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPipe_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-10.775f, 0f, -111.3f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFMach_22", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-10.675f, 0f, -106.4f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPipe_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-49.4f, 0f, -41.6f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPipe_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-49.4f, 0f, -39.3f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFFork_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-48.7f, 0f, -35.8f), size = new Vector3(1.4f, 2.2f, 3.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_31", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-45.6f, 0f, -41f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_32", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-45.6f, 0f, -39.7f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTruck_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(41.5f, 0f, -90.5f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTanker_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-64.5f, 0f, -111f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTanker_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-82.5f, 0f, 34f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFSilo_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(60.1f, 0f, 71.075f), size = new Vector3(2.6f, 7f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFSilo_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(64.9f, 0f, 71.075f), size = new Vector3(2.6f, 7f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPipe_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(60.2f, 0f, 66.775f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFMach_23", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(65.1f, 0f, 66.675f), size = new Vector3(2.5f, 2f, 2.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTower_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(107f, 0f, 109.1f), size = new Vector3(2.6f, 6f, 2.6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_37", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(105.5f, 0f, 105.7f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_38", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(110.2f, 0f, 107.9f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_33", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(110.2f, 0f, 110.1f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTruck_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(109f, 0f, -24f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTanker_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(27f, 0f, 63.5f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTanker_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-57f, 0f, -64.5f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTower_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-41f, 0f, -69.4f), size = new Vector3(2.6f, 6f, 2.6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_39", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-42.5f, 0f, -72.8f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_40", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-37.8f, 0f, -70.6f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_34", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-37.8f, 0f, -68.4f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTruck_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-20.5f, 0f, 43.5f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPipe_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(51.9f, 0f, 36.4f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPipe_9", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(54.2f, 0f, 36.4f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFFork_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(57.7f, 0f, 35.7f), size = new Vector3(1.4f, 2.2f, 3.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_35", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(52.5f, 0f, 32.6f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_36", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(53.8f, 0f, 32.6f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTruck_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-110f, 0f, -16f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPipe_10", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-49.1f, 0f, 17.4f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPipe_11", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-46.8f, 0f, 17.4f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFFork_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-43.3f, 0f, 16.7f), size = new Vector3(1.4f, 2.2f, 3.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_37", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-48.5f, 0f, 13.6f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_38", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-47.2f, 0f, 13.6f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFWater_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(42.325f, 0f, -104.5f), size = new Vector3(3.2f, 9f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFKiosk_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(41.525f, 0f, -100.1f), size = new Vector3(2.4f, 2.7f, 2.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPipe_12", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(45.525f, 0f, -100.7f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFStack_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-113.05f, 0f, 45f), size = new Vector3(2.5f, 5.2f, 12f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCont_17", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(-108.95f, 0f, 47.6f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_39", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-108.95f, 0f, 42.1f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFKiosk_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-84.5f, 0f, -112.65f), size = new Vector3(2.4f, 2.7f, 2.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_41", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-87.6f, 0f, -113.45f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_42", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-81.4f, 0f, -113.45f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFReel_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-84.1f, 0f, -116f), size = new Vector3(1.1f, 1.8f, 1.8f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRack_1", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(58.6f, 3.3f, -113f), size = new Vector3(1.4f, 0.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRack_2", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(52.6f, 3.3f, -113f), size = new Vector3(1.4f, 0.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_32", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(47.8f, 0f, -113f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_13", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(61.6f, 0f, -113.5f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_14", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(61.6f, 0f, -112.5f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_15", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(55.6f, 0f, -113.5f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_16", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(55.6f, 0f, -112.5f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_17", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(49.6f, 0f, -113.5f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_18", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(49.6f, 0f, -112.5f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFDump_1", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-115.55f, 0f, 84.6f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFDump_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-115.55f, 0f, 86.55f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_43", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-112.65f, 0f, 83.975f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_40", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-112.55f, 0f, 87.875f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFW_88", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-78.5f, 0f, -9.5f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_89", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-69.5f, 0f, -9.5f), size = new Vector3(0.5f, 3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFW_90", kind = LevelConfig.ObstacleKind.Wall, position = new Vector3(-74f, 0f, -6f), size = new Vector3(0.5f, 3f, 9.5f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRoof_16", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-74f, 3f, -9.5f), size = new Vector3(9.5f, 0.3f, 7.5f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCont_18", kind = LevelConfig.ObstacleKind.Container, position = new Vector3(-75.9f, 0f, -9.4f), size = new Vector3(2.5f, 2.6f, 6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_41", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-71.8f, 0f, -7.7f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTruck_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-54f, 0f, 4.5f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_33", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-97f, 0f, -83.1f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_34", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-97f, 0f, -78.5f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_35", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-97f, 0f, -73.9f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_44", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-95f, 0f, -80.8f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTanker_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-24.5f, 0f, 15f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFWater_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-82f, 0f, 114.175f), size = new Vector3(3.2f, 9f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFKiosk_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-77.6f, 0f, 114.975f), size = new Vector3(2.4f, 2.7f, 2.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPipe_13", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-78.2f, 0f, 110.975f), size = new Vector3(2.3f, 2.2f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFKiosk_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-30f, 0f, -85.15f), size = new Vector3(2.4f, 2.7f, 2.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_45", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-33.1f, 0f, -85.95f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_46", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-26.9f, 0f, -85.95f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFReel_2", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-29.6f, 0f, -88.5f), size = new Vector3(1.1f, 1.8f, 1.8f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRack_3", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-93.4f, 3.3f, 114.5f), size = new Vector3(1.4f, 0.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFRack_4", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(-99.4f, 3.3f, 114.5f), size = new Vector3(1.4f, 0.6f, 6f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_36", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-104.2f, 0f, 114.5f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_19", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-90.4f, 0f, 114f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_20", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-90.4f, 0f, 115f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_21", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-96.4f, 0f, 114f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_22", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-96.4f, 0f, 115f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_23", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-102.4f, 0f, 114f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFPost_24", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-102.4f, 0f, 115f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFDump_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-65.05f, 0f, 4.6f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFDump_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-65.05f, 0f, 6.55f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_47", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-62.15f, 0f, 3.975f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_42", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-62.05f, 0f, 7.875f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTruck_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-53f, 0f, 115f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_37", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(103.9f, 0f, 21f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_38", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(108.5f, 0f, 21f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_39", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(113.1f, 0f, 21f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_48", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(106.2f, 0f, 19f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTanker_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-115.5f, 0f, -30f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFKiosk_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(25.15f, 0f, -92f), size = new Vector3(2.4f, 2.7f, 2.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_49", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(25.95f, 0f, -95.1f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_50", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(25.95f, 0f, -88.9f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFReel_3", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(28.5f, 0f, -91.6f), size = new Vector3(1.1f, 1.8f, 1.8f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRack_5", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(29.5f, 3.3f, -64.6f), size = new Vector3(1.4f, 0.6f, 6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFRack_6", kind = LevelConfig.ObstacleKind.Roof, position = new Vector3(29.5f, 3.3f, -58.6f), size = new Vector3(1.4f, 0.6f, 6f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFTank_40", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(29.5f, 0f, -53.8f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_25", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(29f, 0f, -67.6f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_26", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(30f, 0f, -67.6f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_27", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(29f, 0f, -61.6f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_28", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(30f, 0f, -61.6f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_29", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(29f, 0f, -55.6f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFPost_30", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(30f, 0f, -55.6f), size = new Vector3(0.4f, 3.3f, 0.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFDump_5", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-100.55f, 0f, -63.4f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFDump_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-100.55f, 0f, -61.45f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_51", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-97.65f, 0f, -64.025f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_43", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-97.55f, 0f, -60.125f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTruck_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-29.5f, 0f, -112.5f), size = new Vector3(2.6f, 3f, 7.4f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_41", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-113.5f, 0f, -5.1f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_42", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-113.5f, 0f, -0.5f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFTank_43", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-113.5f, 0f, 4.1f), size = new Vector3(3.2f, 2.6f, 3.2f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_52", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-111.5f, 0f, -2.8f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFKiosk_6", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-24.5f, 0f, 65.85f), size = new Vector3(2.4f, 2.7f, 2.4f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_53", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-27.6f, 0f, 65.05f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_54", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-21.4f, 0f, 65.05f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFReel_4", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-24.1f, 0f, 62.5f), size = new Vector3(1.1f, 1.8f, 1.8f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFDump_7", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(63.6f, 0f, 98.55f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFDump_8", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(65.55f, 0f, 98.55f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFLow_55", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(62.975f, 0f, 95.65f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 90f },
        new LevelConfig.ObstacleDef { label = "IFCrate_44", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(66.875f, 0f, 95.55f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFDump_9", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-4.05f, 0f, -113.4f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFDump_10", kind = LevelConfig.ObstacleKind.Building, position = new Vector3(-4.05f, 0f, -111.45f), size = new Vector3(1.1f, 1.35f, 1.9f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFLow_56", kind = LevelConfig.ObstacleKind.LowCover, position = new Vector3(-1.15f, 0f, -114.025f), size = new Vector3(0.6f, 1.1f, 3f), yaw = 0f },
        new LevelConfig.ObstacleDef { label = "IFCrate_45", kind = LevelConfig.ObstacleKind.Crate, position = new Vector3(-1.05f, 0f, -110.125f), size = new Vector3(1.3f, 1.3f, 1.3f), yaw = 90f },
    };
    public static LevelConfig.PatrolRoute[] Dogs() => new[]
    {
        new LevelConfig.PatrolRoute { label = "IF1", waypoints = new[] { new Vector3(83f, 0f, 29.8f), new Vector3(97f, 0f, 29.8f) } },
        new LevelConfig.PatrolRoute { label = "IF2", waypoints = new[] { new Vector3(-102.5f, 0f, -24.2f), new Vector3(-90.5f, 0f, -24.2f) } },
        new LevelConfig.PatrolRoute { label = "IF4", waypoints = new[] { new Vector3(51.9f, 0f, -108.9f), new Vector3(65.1f, 0f, -108.9f) } },
        new LevelConfig.PatrolRoute { label = "IF5", waypoints = new[] { new Vector3(-91.5f, 0f, -44.9f), new Vector3(-91.5f, 0f, -32.1f) } },
        new LevelConfig.PatrolRoute { label = "IF7", waypoints = new[] { new Vector3(-81f, 0f, -26.2f), new Vector3(-67f, 0f, -26.2f) } },
        new LevelConfig.PatrolRoute { label = "IFG1", waypoints = new[] { new Vector3(-112.4f, 0f, -57.4f), new Vector3(-95.6f, 0f, -57.4f) } },
        new LevelConfig.PatrolRoute { label = "IFG2", waypoints = new[] { new Vector3(-68.6f, 0f, 22.7f), new Vector3(-50.4f, 0f, 22.7f) } },
        new LevelConfig.PatrolRoute { label = "IFG4", waypoints = new[] { new Vector3(96.5f, 0f, 86.9f), new Vector3(96.5f, 0f, 99.1f) } },
        new LevelConfig.PatrolRoute { label = "IFG6", waypoints = new[] { new Vector3(-110.9f, 0f, -108.9f), new Vector3(-110.9f, 0f, -92.1f) } },
        new LevelConfig.PatrolRoute { label = "IFG8", waypoints = new[] { new Vector3(-109.3f, 0f, -6.1f), new Vector3(-109.3f, 0f, 12.1f) } },
    };
    public static LevelConfig.PatrolRoute[] Gunners() => new[]
    {
        new LevelConfig.PatrolRoute { label = "IF3", waypoints = new[] { new Vector3(-95f, 0f, 62.5f), new Vector3(-95f, 0f, 74.5f) } },
        new LevelConfig.PatrolRoute { label = "IF6", waypoints = new[] { new Vector3(61.1f, 0f, 79.9f), new Vector3(61.1f, 0f, 89.1f) } },
        new LevelConfig.PatrolRoute { label = "IF10", waypoints = new[] { new Vector3(-89.1f, 0f, 93.1f), new Vector3(-75.9f, 0f, 93.1f) } },
        new LevelConfig.PatrolRoute { label = "IFG3", waypoints = new[] { new Vector3(-76.2f, 0f, 61.6f), new Vector3(-76.2f, 0f, 74.4f) } },
        new LevelConfig.PatrolRoute { label = "IFG7", waypoints = new[] { new Vector3(63.1f, 0f, 29.6f), new Vector3(63.1f, 0f, 46.4f) } },
        new LevelConfig.PatrolRoute { label = "IFG10", waypoints = new[] { new Vector3(-72.2f, 0f, 95.1f), new Vector3(-72.2f, 0f, 107.9f) } },
    };
    public static LevelConfig.PatrolRoute[] Drones() => new[]
    {
        new LevelConfig.PatrolRoute { label = "IFAir1", waypoints = new[] { new Vector3(-94.5f, 0f, -44.5f), new Vector3(-74.5f, 0f, -32.5f) } },
        new LevelConfig.PatrolRoute { label = "IFAir2", waypoints = new[] { new Vector3(-66.5f, 0f, -59f), new Vector3(-46.5f, 0f, -47f) } },
        new LevelConfig.PatrolRoute { label = "IFAirG5", waypoints = new[] { new Vector3(98f, 0f, 26.5f), new Vector3(118f, 0f, 38.5f) } },
        new LevelConfig.PatrolRoute { label = "IFAirG9", waypoints = new[] { new Vector3(96f, 0f, -18f), new Vector3(116f, 0f, -6f) } },
    };
}
// </infill>
