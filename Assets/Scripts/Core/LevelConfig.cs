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
            [Range(0f, 10f)] public float intensity;
            public Color color;
        }

        [Serializable]
        public struct PatrolRoute
        {
            public string label;
            public Vector3[] waypoints;
        }

        [Header("任务点")]
        public Vector3 playerSpawn = new Vector3(0f, 0f, -80f);
        public RelayDef[] relays = Array.Empty<RelayDef>();
        public Vector3 exfilBeacon;
        public Vector3 landingPad;
        public PointDef[] defenseEntrances = Array.Empty<PointDef>();

        [Header("敌人与队友")]
        public PointDef[] enemySpawnPoints = Array.Empty<PointDef>();
        public PointDef[] coverPoints = Array.Empty<PointDef>();
        public PatrolRoute[] patrolRoutes = Array.Empty<PatrolRoute>();
        public Vector3[] airWaypoints = Array.Empty<Vector3>();

        [Header("物资与场景")]
        public PointDef[] supplyPoints = Array.Empty<PointDef>();
        public PointDef[] barrelPoints = Array.Empty<PointDef>();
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
