using System.Collections.Generic;
using System.IO;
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
            Light("YardWarm", 0, -45, true, 20, 280, new Color(1f, 0.72f, 0.48f)),
            Light("AWarm", -10, -10, true, 20, 320, new Color(1f, 0.7f, 0.45f)),
            Light("AEmergency", 10, -10, false, 10, 56, new Color(1f, 0.15f, 0.1f)),
            Light("BCool", 60, -20, true, 20, 240, new Color(0.6f, 0.75f, 1f)),
            Light("CCool", 0, 60, true, 20, 240, new Color(0.6f, 0.75f, 1f)),
            Light("CEmergency", -8, 60, false, 12, 56, new Color(1f, 0.15f, 0.1f)),
            Light("Exfil", 0, 90, false, 25, 260, new Color(1f, 0.95f, 0.85f)),
            // v0.10：两条路上各一盏路灯，四处建筑各一盏
            Light("ABRoad", 40, -16, true, 18, 240, new Color(1f, 0.72f, 0.48f)),
            Light("ACRoad", 2, 32, true, 18, 240, new Color(1f, 0.72f, 0.48f)),
            Light("WarehouseIn", -24, 30, true, 12, 180, new Color(1f, 0.68f, 0.4f), 2.8f),
            Light("PumpIn", 52.5f, 19.5f, true, 10, 140, new Color(1f, 0.68f, 0.4f), 2.8f),
            Light("RuinIn", 31, -29.5f, true, 10, 120, new Color(1f, 0.6f, 0.35f), 2.6f),
            Light("Substation", 26, 45, true, 14, 200, new Color(0.55f, 0.8f, 1f)),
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
        };

        // 精英的岗位（SPEC §4.1）：relay C 北侧 12 m，面朝 relay。小队进入 relay C 30 m 内它就启动，
        // 之后 relay C 一直在它的迫击炮射程里；它站在去撤离点的路上
        cfg.elitePosts = new[] { P("C", 0, 72) };

        cfg.airWaypoints = new[] { new Vector3(0, 8, -60), new Vector3(-20, 8, -20), new Vector3(20, 8, 20), new Vector3(0, 8, 60) };

        cfg.obstacles = Obstacles();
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

        return list.ToArray();
    }

    static Vector3 V(float x, float z) => new Vector3(x, 0f, z);

    static LevelConfig.PointDef P(string label, float x, float z) =>
        new LevelConfig.PointDef { label = label, position = new Vector3(x, 0f, z) };

    static LevelConfig.PatrolRoute Route(string label, params Vector3[] waypoints) =>
        new LevelConfig.PatrolRoute { label = label, waypoints = waypoints };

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
