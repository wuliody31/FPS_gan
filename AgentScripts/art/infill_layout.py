#!/usr/bin/env python
"""
给地图"加密"：在现有布局的空地上摆成套的工业建筑群，并给新建筑群配巡逻的敌人。
  python AgentScripts/art/infill_layout.py            （项目根目录跑）
读 Assets/Data/LevelConfig.asset（现有的障碍物和所有功能点），把结果写进 AgentScripts/Scaffold.cs 末尾的
"// <infill> … // </infill>" 之间（一个 Infill 类）；LevelData 里把它拼到 obstacles / patrolRoutes / gunnerPatrols / dronePatrols 后面。
之后照常：LevelData.ApplyToAsset → BakeNav.Run → CheckLayout.Run。结果是确定的（种子写死）；标签以 IF 开头的障碍物是上一次的产物，重跑时不算"现有的"。

摆放的规矩（都来自 CLAUDE.md"场景是怎么生成的"）：
  - 不进两个自检测试区（东南 x 70..125, z -110..-30；西南 x -90..-50, z -105..-70）；
  - 离 relay 20 m 以上（空投落点在它周围 18 m 内现找）、离出生点 25 m、离撤离信标 / 着陆台 / 防守入口和刷怪点 20 m、
    离精英岗位 15 m；离其余功能点（刷怪点、掩护位、补给、油桶、巡逻路点）6 m 以上；
  - 目标之间的直线通道（出生点→A→B / C→撤离点→着陆台）两侧 7 m 不放；现有巡逻路线两侧 4 m 不放；
  - 和现有障碍物、和别的新建筑群之间至少隔 5 m（狗 / 枪兵 / 队友过得去）；离地图边界 12 m；
  - 所有东西顶面不超过 4 m（无人机最低飞 4 m，不避障），只有细烟囱例外；能进人的屋子门洞 3 m 宽。
"""
import io
import math
import random
import re

ASSET = "Assets/Data/LevelConfig.asset"
SCAFFOLD = "AgentScripts/Scaffold.cs"
SEED = 20261123
TARGET_CLUSTERS = 26

text = io.open(ASSET, encoding="utf-8").read()


def v3(s):
    m = re.search(r"x: ([-\d.e]+), y: ([-\d.e]+), z: ([-\d.e]+)", s)
    return (float(m.group(1)), float(m.group(3)))


def section(name):
    m = re.search(r"\n  " + name + r":(.*?)(?=\n  \w+:|\Z)", text, re.S)
    return m.group(1) if m else ""


def points(name):
    return [v3(m.group(0)) for m in re.finditer(r"position: \{[^}]*\}", section(name))]


def single(name):
    return v3(re.search(r"\n  " + name + r": (\{[^}]*\})", text).group(1))


def routes(name):
    out = []
    for block in re.split(r"\n  - label:", section(name))[1:]:
        out.append([v3(m.group(0)) for m in re.finditer(r"- \{x:[^}]*\}", block)])
    return out


obstacles = []  # (cx, cz, half_x, half_z)
for m in re.finditer(r"- label: ?(\S*)\n\s+kind: (\d)\n\s+position: (\{[^}]*\})\n\s+size: \{x: ([-\d.e]+), y: ([-\d.e]+), z: ([-\d.e]+)\}\n\s+yaw: ([-\d.e]+)", section("obstacles")):
    if m.group(1).startswith("IF"):
        continue
    (cx, cz), sx, sz, yaw = v3(m.group(3)), float(m.group(4)), float(m.group(6)), float(m.group(7))
    c, s = abs(math.cos(math.radians(yaw))), abs(math.sin(math.radians(yaw)))
    obstacles.append((cx, cz, (sx * c + sz * s) / 2, (sx * s + sz * c) / 2))

spawn, beacon, pad = single("playerSpawn"), single("exfilBeacon"), single("landingPad")
relays = points("relays")
keep = [(p, 25.0) for p in [spawn]] + [(p, 20.0) for p in relays + [beacon, pad] + points("defenseEntrances") + points("defenseSpawns")]
keep += [(p, 15.0) for p in points("elitePosts")]
keep += [(p, 6.0) for n in ("enemySpawnPoints", "coverPoints", "supplyPoints", "barrelPoints", "empPickups") for p in points(n)]
ground_routes = routes("patrolRoutes") + routes("gunnerPatrols")
segments = [(a, b, 4.0) for r in ground_routes for a, b in zip(r, r[1:])]
keep += [(p, 6.0) for r in ground_routes for p in r]
a_relay = relays[0]
for a, b in [(spawn, a_relay)] + [(a_relay, r) for r in relays[1:]] + [(relays[1], relays[2])] + [(r, beacon) for r in relays[1:]] + [(beacon, pad)]:
    segments.append((a, b, 7.0))
ZONES = [(70, 125, -110, -30), (-90, -50, -105, -70)]
HALF = 125 - 12


def seg_dist(p, a, b):
    ax, az, bx, bz = a[0], a[1], b[0], b[1]
    dx, dz = bx - ax, bz - az
    t = 0 if dx == dz == 0 else max(0, min(1, ((p[0] - ax) * dx + (p[1] - az) * dz) / (dx * dx + dz * dz)))
    return math.hypot(p[0] - ax - t * dx, p[1] - az - t * dz)


def rect_point_dist(r, p):
    return math.hypot(max(abs(p[0] - r[0]) - r[2], 0), max(abs(p[1] - r[1]) - r[3], 0))


def rect_seg_dist(r, a, b):
    # 够用的近似：沿线段取样
    n = max(2, int(math.hypot(b[0] - a[0], b[1] - a[1]) / 1.5))
    return min(rect_point_dist(r, (a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n)) for i in range(n + 1))


def rect_gap(r, q):
    return max(abs(r[0] - q[0]) - r[2] - q[2], abs(r[1] - q[1]) - r[3] - q[3])


def free(r, placed):
    if abs(r[0]) + r[2] > HALF or abs(r[1]) + r[3] > HALF:
        return False
    for x0, x1, z0, z1 in ZONES:
        if r[0] + r[2] > x0 - 4 and r[0] - r[2] < x1 + 4 and r[1] + r[3] > z0 - 4 and r[1] - r[3] < z1 + 4:
            return False
    if any(rect_gap(r, o) < 5.0 for o in obstacles) or any(rect_gap(r, o) < 6.0 for o in placed):
        return False
    if any(rect_point_dist(r, p) < d for p, d in keep):
        return False
    return not any(rect_seg_dist(r, a, b) < d for a, b, d in segments)


# 一组建筑 = [(种类, 标签前缀, dx, dz, 宽, 高, 长, yaw, y)]，坐标相对这一组的中心；(half_x, half_z) 是它占的地方
KINDS = {"Container": 0, "Wall": 1, "LowCover": 2, "Crate": 3, "Building": 4, "Roof": 5, "Rock": 8}


def tank_row():
    return (7.0, 2.2), [("Building", "IFTank", -4.6, 0, 3.2, 2.6, 3.2, 0, 0), ("Building", "IFTank", 0, 0, 3.2, 2.6, 3.2, 0, 0),
                        ("Building", "IFTank", 4.6, 0, 3.2, 2.6, 3.2, 0, 0), ("LowCover", "IFLow", -2.3, -2.0, 0.6, 1.1, 3, 90, 0)]


def shed_pair():
    return (6.0, 4.2), [("Building", "IFShed", -3.2, 0.5, 4, 3, 5, 0, 0), ("Building", "IFShed", 3.0, -1.2, 4, 3, 5, 90, 0),
                        ("Crate", "IFCrate", -0.2, -3.2, 1.3, 1.3, 1.3, 0, 0), ("LowCover", "IFLow", 2.6, 3.2, 0.6, 1.1, 3, 90, 0)]


def machine_yard():
    return (6.0, 4.0), [("Building", "IFMach", -3.2, 0.8, 2.5, 2, 2.5, 0, 0), ("Building", "IFXfmr", 0.3, 0.8, 2.5, 2.2, 2.5, 0, 0),
                        ("Building", "IFMach", 3.8, 0.8, 2.5, 2, 2.5, 0, 0), ("Wall", "IFW", 0.3, 3.4, 0.5, 3, 10, 90, 0),
                        ("LowCover", "IFLow", -1.4, -2.6, 0.6, 1.1, 3, 90, 0)]


def container_block():
    return (6.6, 4.4), [("Container", "IFCont", -1.6, -2.4, 2.5, 2.6, 12, 90, 0), ("Container", "IFCont", 2.0, 0.6, 2.5, 2.6, 6, 90, 0),
                        ("Container", "IFCont", -3.2, 2.9, 2.5, 2.6, 6, 90, 0), ("Crate", "IFCrate", 4.6, 3.0, 1.3, 1.3, 1.3, 0, 0)]


def boiler_house():
    # 一间能进人的小锅炉房 8 × 7：南面开 3 m 的门，屋顶 3 m，旁边一根烟囱
    w = [("Wall", "IFW", -4, 0, 0.5, 3, 7, 0, 0), ("Wall", "IFW", 4, 0, 0.5, 3, 7, 0, 0), ("Wall", "IFW", 0, 3.25, 0.5, 3, 7.5, 90, 0),
         ("Wall", "IFW", -2.9, -3.25, 0.5, 3, 2.2, 90, 0), ("Wall", "IFW", 2.9, -3.25, 0.5, 3, 2.2, 90, 0),
         ("Roof", "IFRoof", 0, 0, 8.5, 0.3, 7, 0, 3.0), ("Building", "IFMach", 1.6, 1.4, 2.5, 2, 2.5, 0, 0),
         ("Building", "IFChim", -5.4, 2.4, 1.5, 12, 1.5, 0, 0)]
    return (6.4, 4.0), w


def rock_pile():
    return (4.6, 3.4), [("Rock", "IFRock", -1.6, 0.4, 4.5, 2.4, 3.5, 20, 0), ("Rock", "IFRock", 2.2, -0.6, 3.5, 2.0, 3, 70, 0),
                        ("LowCover", "IFLow", 0.5, 2.6, 0.6, 1.1, 3, 90, 0)]


MAKERS = [tank_row, shed_pair, machine_yard, container_block, boiler_house, rock_pile]
rng = random.Random(SEED)
placed, defs, dog_routes, gunner_routes, drone_routes = [], [], [], [], []
counts = {}
tries = 0
while len(placed) < TARGET_CLUSTERS and tries < 60000:
    tries += 1
    maker = MAKERS[(len(placed) + tries // 4000) % len(MAKERS)]
    (hx, hz), parts = maker()
    turn = rng.random() < 0.5
    if turn:
        hx, hz = hz, hx
    cx, cz = round(rng.uniform(-HALF, HALF) * 2) / 2, round(rng.uniform(-HALF, HALF) * 2) / 2
    rect = (cx, cz, hx, hz)
    if not free(rect, placed):
        continue
    placed.append(rect)
    for kind, prefix, dx, dz, w, h, l, yaw, y in parts:
        if turn:
            dx, dz, yaw = -dz, dx, (yaw + 90) % 180
        counts[prefix] = counts.get(prefix, 0) + 1
        defs.append((f"{prefix}_{counts[prefix]}", kind, cx + dx, y, cz + dz, w, h, l, yaw))
    # 这一组外面 3 m 处沿长边的一条巡逻线（离出生点 60 m 以上才配敌人：开局要安静）
    if math.hypot(cx - spawn[0], cz - spawn[1]) >= 60:
        if hx >= hz:
            a, b = (cx - hx, cz - hz - 3.0), (cx + hx, cz - hz - 3.0)
        else:
            a, b = (cx - hx - 3.0, cz - hz), (cx - hx - 3.0, cz + hz)
        n = len(dog_routes) + len(gunner_routes)
        (gunner_routes if n % 3 == 2 else dog_routes).append((f"IF{len(placed)}", a, b))
        if len(drone_routes) < 2 and n % 5 == 4:
            drone_routes.append((f"IFAir{len(drone_routes) + 1}", (cx - 10, cz - 6), (cx + 10, cz + 6)))

dog_routes, gunner_routes = dog_routes[:5], gunner_routes[:3]


def f(x):
    return f"{x:g}f"


lines = ["// <infill>", "// 由 AgentScripts/art/infill_layout.py 生成，不要手改：改规则去改那个脚本再重跑。",
         "public static class Infill", "{",
         "    public static LevelConfig.ObstacleDef[] Obstacles() => new[]", "    {"]
for label, kind, x, y, z, w, h, l, yaw in defs:
    lines.append(f"        new LevelConfig.ObstacleDef {{ label = \"{label}\", kind = LevelConfig.ObstacleKind.{kind}, position = new Vector3({f(x)}, {f(y)}, {f(z)}), "
                 f"size = new Vector3({f(w)}, {f(h)}, {f(l)}), yaw = {f(yaw)} }},")
lines.append("    };")
for name, rs in (("Dogs", dog_routes), ("Gunners", gunner_routes), ("Drones", drone_routes)):
    lines += [f"    public static LevelConfig.PatrolRoute[] {name}() => new[]", "    {"]
    for label, a, b in rs:
        lines.append(f"        new LevelConfig.PatrolRoute {{ label = \"{label}\", waypoints = new[] {{ new Vector3({f(a[0])}, 0f, {f(a[1])}), new Vector3({f(b[0])}, 0f, {f(b[1])}) }} }},")
    lines.append("    };")
lines += ["}", "// </infill>"]

src = io.open(SCAFFOLD, encoding="utf-8", newline="").read()
nl = "\r\n" if "\r\n" in src else "\n"
block = nl.join(lines)
if "// <infill>" in src:
    src = re.sub(r"// <infill>.*?// </infill>", lambda _: block, src, flags=re.S)
else:
    src = src.rstrip() + nl + nl + block + nl
io.open(SCAFFOLD, "w", encoding="utf-8", newline="").write(src)
kinds = {}
for d in defs:
    kinds[d[1]] = kinds.get(d[1], 0) + 1
print(f"clusters={len(placed)} (tries {tries}) obstacles +{len(defs)} {kinds} dogs +{len(dog_routes)} gunners +{len(gunner_routes)} drones +{len(drone_routes)}")
print("clusters at:", " ".join(f"({r[0]:g},{r[1]:g})" for r in placed))
