using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPSGan.Core
{
    /// <summary>
    /// 场景布局数据（铁律 1：布局数据化）。
    /// 功能性摆放全部写在这里，由 SceneBuilder 读取并生成；
    /// 美术构图由用户在编辑器里手摆，不进这份数据。
    ///
    /// 字段含义与 SPEC §8 "LevelConfig 数据" 对应。
    /// 所有坐标为世界坐标，y 由 SceneBuilder 贴合地面后使用。
    /// </summary>
    [CreateAssetMenu(menuName = "FPSGan/Level Config", fileName = "LevelConfig")]
    public class LevelConfig : ScriptableObject
    {
        [Serializable]
        public struct RelayDef
        {
            [Tooltip("唯一 id，对应 flag：A=alert, B=blackout, C=reinforce_cancel")]
            public string id;
            public Vector3 position;
            [Tooltip("true = 固定第一个可切（A 区）")]
            public bool fixedFirst;
        }

        [Serializable]
        public struct PointDef
        {
            public string label;
            public Vector3 position;
        }

        [Serializable]
        public struct LightDef
        {
            public string label;
            public Vector3 position;
            [Tooltip("断电时是否熄灭（应急灯 / 撤离信标填 false）")]
            public bool blackoutable;
            [Range(1f, 40f)] public float range;
            [Tooltip("坎德拉（= 1 m 处的 lux 数）。灯挂 4 m 高时，正下方地面的照度是这个数 ÷ 16；月光是 8 lux。320 = 脚下 20 lux，一圈明显的暖光")]
            [Range(0f, 2000f)] public float intensity;
            public Color color;
            [Tooltip("挂多高（米）。0 = 室外灯杆的 4 m；屋里的灯填屋顶下面的高度")]
            public float height;
            // ---- v0.9.6 加的（新字段只能加在末尾）：灯具。玩法不看这些——"算不算有光"只认手电和光圈（SquadLight）----
            [Tooltip("灯具种类。None = 没有灯具的点光（灰盒的老做法）；其余的会生成灯具（ArtSet 的 light.<种类>，没配就是灰盒灯杆）和一盏朝下的聚光灯。position 是灯具落地 / 贴墙的位置")]
            public LightFixture fixture;
            [Tooltip("灯具朝哪边（度，绕 y 轴，0 = +z）：灯杆的灯臂、壁灯和泛光灯照过去的方向")]
            public float yaw;
            [Tooltip("投不投影。用的是缓存阴影（静态物体的影子只在开始时算一次），一个区域最多一两盏")]
            public bool shadows;
        }

        /// <summary>灯具种类（新种类只能加在末尾）。高度 height 填 0 时各自的默认值：Pole 6 m、Wall 2.8 m、Ceiling 3 m、Flood 1.7 m、Beacon 2.6 m。</summary>
        public enum LightFixture
        {
            None,
            [Tooltip("灯杆：杆子立在 position，灯头伸向 yaw 那一侧，往下照")] Pole,
            [Tooltip("壁灯：贴在墙上，position 是墙面上的点，照向 yaw")] Wall,
            [Tooltip("吊灯：挂在屋顶下面，垂直往下照")] Ceiling,
            [Tooltip("工地泛光灯：三脚架立在地上，平着照向 yaw")] Flood,
            [Tooltip("警示灯：贴在墙上的琥珀色小灯，断电后还亮")] Beacon,
        }

        [Serializable]
        public struct PatrolRoute
        {
            public string label;
            public Vector3[] waypoints;
        }

        // 新种类只能加在末尾：资产里存的是序号
        public enum ObstacleKind { Container, Wall, LowCover, Crate, Building, Roof, Platform, Ramp, Rock }

        /// <summary>
        /// 灰盒障碍物：一个盒子。挡子弹、挡视线、挖 NavMesh。
        /// Building = 实心的设备 / 小屋 / 烟囱；Roof = 屋顶板（position.y 抬到墙顶，下面照常能走）。
        /// 地形（v0.9.4）：Platform = 高台，顶面能走（进 NavMesh），四面是直壁，只能从坡道上去；
        ///   Ramp = 坡道，size = (宽, 升高, 水平长度)，yaw 0 时朝 +z 往上走，position 是它占地的中心；
        ///   Rock = 岩石 / 土堆，歪着的实心块，不能走上去。
        /// 高台和坡道是全图唯一"顶上能站人"的东西：狗、枪兵、队友都能顺着坡道上来。高度别超过 1.5 m（无人机最低飞 4 m，人站上去头顶要留出余量），
        /// 离精英的岗位 60 m 以上（迫击炮的预警圈画在地面上，人在台子上看不见它），离 relay 20 m 以上（空投的落点在 relay 周围 18 m 内现找）。
        /// 能进人的屋子顶面不要超过 CombatConfig.drone.minAltitude（4 m）：无人机不避障，只靠"飞得比掩体高"。
        /// </summary>
        [Serializable]
        public struct ObstacleDef
        {
            public string label;
            public ObstacleKind kind;
            [Tooltip("底面中心（y 一般为 0；屋顶板填墙的高度）")]
            public Vector3 position;
            [Tooltip("x = 宽，y = 高，z = 长")]
            public Vector3 size;
            [Tooltip("绕 y 轴的朝向（度）。0 = 长边沿 z 轴")]
            public float yaw;
        }

        [Header("任务点")]
        public Vector3 playerSpawn = new Vector3(0f, 0f, -80f);
        public RelayDef[] relays = Array.Empty<RelayDef>();
        public Vector3 exfilBeacon;
        [Tooltip("撤离信标的光圈半径（SPEC §7.4）：断电后站在圈里的人，敌人按\"灯亮\"的距离看得见")]
        public float beaconLightRadius = 10f;
        public Vector3 landingPad;
        public PointDef[] defenseEntrances = Array.Empty<PointDef>();
        [Tooltip("撤离防守的刷怪点：label 写它属于哪个入口（和 defenseEntrances 的 label 一样）。脉冲从被点名的入口外面的这些点进来")]
        public PointDef[] defenseSpawns = Array.Empty<PointDef>();

        [Header("敌人与队友")]
        public PointDef[] enemySpawnPoints = Array.Empty<PointDef>();
        public PointDef[] coverPoints = Array.Empty<PointDef>();
        public PatrolRoute[] patrolRoutes = Array.Empty<PatrolRoute>();
        [Tooltip("无人机的悬停巡逻路线：一条一架，只用 x / z，高度取 CombatConfig.drone.patrolHeight")]
        public PatrolRoute[] dronePatrols = Array.Empty<PatrolRoute>();
        [Tooltip("枪兵的巡逻路线：一条一名，出生在第一个点、面朝第二个点。只有一个点 = 原地站岗")]
        public PatrolRoute[] gunnerPatrols = Array.Empty<PatrolRoute>();
        [Tooltip("精英的岗位（SPEC §4.1：守卫 C 区）。一个点一只，label 留空也行；面朝最近的 relay")]
        public PointDef[] elitePosts = Array.Empty<PointDef>();
        public Vector3[] airWaypoints = Array.Empty<Vector3>();

        [Header("物资与场景")]
        public PointDef[] supplyPoints = Array.Empty<PointDef>();
        public PointDef[] barrelPoints = Array.Empty<PointDef>();
        [Tooltip("EMP 手雷的固定拾取点（SPEC §7.6：C 区入口 1 个）")]
        public PointDef[] empPickups = Array.Empty<PointDef>();
        [Tooltip("灰盒掩体与墙。功能性布局（哪里有掩体、哪里是通道）归这里；美术构图由用户在编辑器里手摆")]
        public ObstacleDef[] obstacles = Array.Empty<ObstacleDef>();
        public LightDef[] lights = Array.Empty<LightDef>();
        [Header("地形")]
        [Tooltip("生成的地面尺寸（米）")]
        public Vector2 groundSize = new Vector2(250f, 250f);

        public IEnumerable<string> AllrelayIds()
        {
            foreach (var r in relays)
                yield return r.id;
        }
    }
}
