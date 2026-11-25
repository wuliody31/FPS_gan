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
分两遍：第一遍 26 组小的（带敌人），第二遍在剩下的空地上再摆一批大的（车间、营地、变电站、罐区、车库、废墟；只加建筑）。
改第二遍不会动第一遍的结果。
第三遍（2026-11-25）：停着的货车 / 油罐车、加油棚、岗楼、筒仓、水泥管堆场——占地小，塞进前两遍剩下的空当；也只加建筑。
第四遍（2026-11-25 晚）：间距收紧到 4 / 4.5 m、用上边界内侧那一圈，摆水塔、门卫亭、摞着的集装箱、管廊、垃圾箱、电缆盘；另给第二到第四遍的建筑群配第二批守卫（狗 +5、枪兵 +3、无人机 +2）。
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
        if block.strip().startswith("IF"):
            continue  # 上一次自己配的巡逻线不算"现有的"：不然每重跑一遍，第一遍的结果都会变
        out.append([v3(m.group(0)) for m in re.finditer(r"- \{x:[^}]*\}", block)])
    return out


obstacles = []  # (cx, cz, half_x, half_z)
tall_existing = []  # ((cx, cz, half_x, half_z), 顶面高度)：原有障碍物里高过 7.5 m 的（烟囱、铁塔），给无人机的巡逻线避开用
for m in re.finditer(r"- label: ?(\S*)\n\s+kind: (\d)\n\s+position: (\{[^}]*\})\n\s+size: \{x: ([-\d.e]+), y: ([-\d.e]+), z: ([-\d.e]+)\}\n\s+yaw: ([-\d.e]+)", section("obstacles")):
    if m.group(1).startswith("IF"):
        continue
    (cx, cz), sx, sz, yaw = v3(m.group(3)), float(m.group(4)), float(m.group(6)), float(m.group(7))
    c, s = abs(math.cos(math.radians(yaw))), abs(math.sin(math.radians(yaw)))
    obstacles.append((cx, cz, (sx * c + sz * s) / 2, (sx * s + sz * c) / 2))
    if int(m.group(2)) != 5 and v3(m.group(3)) and float(m.group(5)) > 7.5:
        tall_existing.append((obstacles[-1], float(m.group(5))))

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


def free(r, placed, gap_obstacle=5.0, gap_cluster=6.0, half=HALF):
    if abs(r[0]) + r[2] > half or abs(r[1]) + r[3] > half:
        return False
    for x0, x1, z0, z1 in ZONES:
        if r[0] + r[2] > x0 - 4 and r[0] - r[2] < x1 + 4 and r[1] + r[3] > z0 - 4 and r[1] - r[3] < z1 + 4:
            return False
    if any(rect_gap(r, o) < gap_obstacle for o in obstacles) or any(rect_gap(r, o) < gap_cluster for o in placed):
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

# ---------------------------------------------------------------- 第二遍（用户 2026-11-23 16:35："地图建筑物增加"）
# 在第一遍剩下的空地上再摆一批更大、成套的建筑：车间、板房营地、变电站、罐区、车库、废墟。
# 第一遍的结果一个不动（随机数接着同一个序列往下用，第一遍的代码和它用到的表都没改）；这一遍只加建筑，不加敌人。
# 规矩和第一遍一样（free()）。新的标签前缀 IFGen / IFPylon 在 ArtKit.cs 里配了模型。

def workshop():
    # 能进人的车间 14 × 10：南门、东门各 3 m，屋顶 3 m，里面两台机器，西北角外面一根烟囱
    return (8.4, 5.4), [("Wall", "IFW", -5.95, 0, 0.5, 3, 10, 0, 0), ("Wall", "IFW", 8.05, -3.25, 0.5, 3, 3.5, 0, 0), ("Wall", "IFW", 8.05, 3.25, 0.5, 3, 3.5, 0, 0),
                        ("Wall", "IFW", 1.05, 5, 0.5, 3, 14.5, 90, 0), ("Wall", "IFW", -3.325, -5, 0.5, 3, 5.75, 90, 0), ("Wall", "IFW", 5.425, -5, 0.5, 3, 5.75, 90, 0),
                        ("Roof", "IFRoof", 1.05, 0, 14.5, 0.3, 10.5, 0, 3.0), ("Building", "IFMach", -2.95, 2.6, 2.5, 2, 2.5, 0, 0),
                        ("Building", "IFMach", 4.55, 2.6, 2.5, 2, 2.5, 0, 0), ("Crate", "IFCrate", -3.95, -3.2, 1.3, 1.3, 1.3, 0, 0),
                        ("Building", "IFChim", -7.55, 3.5, 1.5, 12, 1.5, 0, 0)]


def camp():
    # 板房营地：三间板房围成一个朝南开口的院子，院里两只箱子，口上一段矮墙
    return (9.1, 4.8), [("Building", "IFShed", -7, -0.85, 4, 3, 5, 0, 0), ("Building", "IFShed", 7, -0.85, 4, 3, 5, 0, 0),
                        ("Building", "IFShed", 0, 2.65, 4, 3, 5, 90, 0), ("Crate", "IFCrate", -1.7, -3.2, 1.3, 1.3, 1.3, 0, 0),
                        ("Crate", "IFCrate", -0.3, -3.2, 1.3, 1.3, 1.3, 0, 0), ("LowCover", "IFLow", 3.2, -4.1, 0.6, 1.1, 3, 90, 0)]


def substation():
    # 变电站：三面围墙里三台变压器，门口一台发电机组和一座铁塔
    return (6.4, 4.2), [("Building", "IFXfmr", -4, 1.5, 2.5, 2.2, 2.5, 0, 0), ("Building", "IFXfmr", 0, 1.5, 2.5, 2.2, 2.5, 0, 0),
                        ("Building", "IFXfmr", 4, 1.5, 2.5, 2.2, 2.5, 0, 0), ("Wall", "IFW", 0, 3.9, 0.5, 3, 12.5, 90, 0),
                        ("Wall", "IFW", -6, 1.9, 0.5, 3, 4.5, 0, 0), ("Wall", "IFW", 6, 1.9, 0.5, 3, 4.5, 0, 0),
                        ("Building", "IFGen", -3.4, -2.6, 3, 2.4, 4, 90, 0), ("Building", "IFPylon", 5.2, -2.7, 1.2, 13, 1.2, 0, 0),
                        ("LowCover", "IFLow", 1.2, -3.3, 0.6, 1.1, 3, 90, 0)]


def tank_block():
    # 罐区：四个储罐两两一排，旁边一台发电机组，前面一道管线
    return (6.1, 5.0), [("Building", "IFTank", -4.4, 3.35, 3.2, 2.6, 3.2, 0, 0), ("Building", "IFTank", 0.2, 3.35, 3.2, 2.6, 3.2, 0, 0),
                        ("Building", "IFTank", -4.4, -1.25, 3.2, 2.6, 3.2, 0, 0), ("Building", "IFTank", 0.2, -1.25, 3.2, 2.6, 3.2, 0, 0),
                        ("Building", "IFGen", 4.5, 1.05, 3, 2.4, 4, 0, 0), ("LowCover", "IFLow", -1.4, -4.65, 0.6, 1.1, 6, 90, 0)]


def garage():
    # 车库：三面墙、朝南敞开，屋顶 3 m，里面停着一只集装箱
    return (4.9, 4.0), [("Wall", "IFW", -4.5, 0, 0.5, 3, 7.5, 0, 0), ("Wall", "IFW", 4.5, 0, 0.5, 3, 7.5, 0, 0), ("Wall", "IFW", 0, 3.5, 0.5, 3, 9.5, 90, 0),
                        ("Roof", "IFRoof", 0, 0, 9.5, 0.3, 7.5, 0, 3.0), ("Container", "IFCont", -1.9, 0.1, 2.5, 2.6, 6, 0, 0),
                        ("Crate", "IFCrate", 2.2, 1.8, 1.3, 1.3, 1.3, 0, 0)]


def ruin():
    # 废墟：塌剩两面半的墙，没有屋顶，里面一堆乱石
    return (4.5, 4.1), [("Wall", "IFW", -4, 0.3, 0.5, 3, 7, 0, 0), ("Wall", "IFW", -0.4, 3.55, 0.5, 3, 7.7, 90, 0), ("Wall", "IFW", 3.2, 1.9, 0.5, 3, 3.3, 0, 0),
                        ("Rock", "IFRock", 0.2, 0.2, 3.5, 2.0, 3, 40, 0), ("LowCover", "IFLow", 2.4, -2.9, 0.6, 1.1, 3, 90, 0),
                        ("Crate", "IFCrate", -2.4, -2.6, 1.3, 1.3, 1.3, 0, 0)]


MAKERS2 = [workshop, camp, substation, tank_block, garage, ruin]
TARGET2 = 24
first, tries2 = len(placed), 0
while len(placed) - first < TARGET2 and tries2 < 90000:
    tries2 += 1
    maker = MAKERS2[(len(placed) - first + tries2 // 5000) % len(MAKERS2)]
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
print(f"pass 2: clusters +{len(placed) - first} (tries {tries2})")

# ---------------------------------------------------------------- 第三遍（用户 2026-11-25："扩增地图建筑，丰富游戏场景"）
# 前两遍摆的都是房子和设备；这一遍是"有人在这儿干过活"的东西：停着的货车和油罐车、加油棚、岗楼、筒仓、水泥管堆场、叉车。
# 占地都比第二遍的小，塞得进剩下的空当。规矩还是 free()；前两遍的结果不动（随机数接着往下用）；只加建筑，不加敌人。
# 一组里面的东西要么挨着、要么隔 1.6 m 以上：留一条半米宽的缝，人钻得进去而狗进不来。
# 新的标签前缀 IFTruck / IFTanker / IFFork / IFTower / IFSilo / IFPipe / IFPost / IFPump 在 ArtKit.cs 里配了模型（gen_props.py 第三批）。

def fuel_stop():
    # 加油棚：四根柱子撑着 6.4 × 5 的棚顶（顶面 3.9 m，无人机从上面过），棚下两台加油机。
    # 做得小是因为前两遍之后剩下的空当只放得下这么大（带一辆油罐车的大号版本一处都摆不进去）；油罐车单独停在别处
    return (3.4, 2.7), [("Roof", "IFRoof", 0, 0, 6.4, 0.3, 5.0, 0, 3.6),
                        ("Building", "IFPost", -2.9, -2.2, 0.4, 3.6, 0.4, 0, 0), ("Building", "IFPost", 2.9, -2.2, 0.4, 3.6, 0.4, 0, 0),
                        ("Building", "IFPost", -2.9, 2.2, 0.4, 3.6, 0.4, 0, 0), ("Building", "IFPost", 2.9, 2.2, 0.4, 3.6, 0.4, 0, 0),
                        ("Building", "IFPump", -1.4, 0, 1.0, 1.7, 0.5, 0, 0), ("Building", "IFPump", 1.4, 0, 1.0, 1.7, 0.5, 0, 0)]


def truck_park():
    # 两辆货车并排（隔 2 m）+ 一台叉车 + 一只箱子
    return (5.8, 4.2), [("Building", "IFTruck", -3.3, 0, 2.6, 3, 7.4, 0, 0), ("Building", "IFTruck", 1.3, 0.4, 2.6, 3, 7.4, 0, 0),
                        ("Building", "IFFork", 5.0, -1.6, 1.4, 2.2, 3.3, 0, 0), ("Crate", "IFCrate", 5.0, 2.4, 1.3, 1.3, 1.3, 0, 0)]


def silo_yard():
    # 两座筒仓（7 m 高）+ 一垛水泥管 + 一台机器
    return (4.0, 3.7), [("Building", "IFSilo", -2.4, 2.075, 2.6, 7, 3, 0, 0), ("Building", "IFSilo", 2.4, 2.075, 2.6, 7, 3, 0, 0),
                        ("Building", "IFPipe", -2.3, -2.225, 2.3, 2.2, 3.2, 90, 0), ("Building", "IFMach", 2.6, -2.325, 2.5, 2, 2.5, 0, 0)]


def tower_post():
    # 岗楼（6 m 高）+ 两段矮墙 + 一只箱子
    return (3.9, 3.2), [("Building", "IFTower", 0, 0.6, 2.6, 6, 2.6, 0, 0), ("LowCover", "IFLow", -1.5, -2.8, 0.6, 1.1, 3, 90, 0),
                        ("LowCover", "IFLow", 3.2, -0.6, 0.6, 1.1, 3, 0, 0), ("Crate", "IFCrate", 3.2, 1.6, 1.3, 1.3, 1.3, 0, 0)]


def pipe_yard():
    # 两垛水泥管挨着 + 一台叉车 + 两只箱子
    return (4.0, 3.1), [("Building", "IFPipe", -2.6, 1.4, 2.3, 2.2, 3.2, 0, 0), ("Building", "IFPipe", -0.3, 1.4, 2.3, 2.2, 3.2, 0, 0),
                        ("Building", "IFFork", 3.2, 0.7, 1.4, 2.2, 3.3, 0, 0), ("Crate", "IFCrate", -2.0, -2.4, 1.3, 1.3, 1.3, 0, 0),
                        ("Crate", "IFCrate", -0.7, -2.4, 1.3, 1.3, 1.3, 0, 0)]


def lone_truck():
    return (1.4, 3.8), [("Building", "IFTruck", 0, 0, 2.6, 3, 7.4, 0, 0)]


def lone_tanker():
    return (1.4, 3.8), [("Building", "IFTanker", 0, 0, 2.6, 3, 7.4, 0, 0)]


MAKERS3 = [fuel_stop, truck_park, silo_yard, tower_post, pipe_yard, lone_truck, fuel_stop, lone_tanker]
TARGET3 = 30
LIMIT3 = {"fuel_stop": 3, "tower_post": 6, "silo_yard": 5, "lone_tanker": 5, "lone_truck": 9}
made = {}
second, tries3 = len(placed), 0
while len(placed) - second < TARGET3 and tries3 < 120000:
    tries3 += 1
    pick = (len(placed) - second + tries3 // 5000) % len(MAKERS3)
    while made.get(MAKERS3[pick].__name__, 0) >= LIMIT3.get(MAKERS3[pick].__name__, 99):   # 加油棚、岗楼这类"一张图上不该有十个"的，到数了就换下一种
        pick = (pick + 1) % len(MAKERS3)
    maker = MAKERS3[pick]
    (hx, hz), parts = maker()
    turn = rng.random() < 0.5
    if turn:
        hx, hz = hz, hx
    cx, cz = round(rng.uniform(-HALF, HALF) * 2) / 2, round(rng.uniform(-HALF, HALF) * 2) / 2
    rect = (cx, cz, hx, hz)
    if not free(rect, placed):
        continue
    placed.append(rect)
    made[maker.__name__] = made.get(maker.__name__, 0) + 1
    for kind, prefix, dx, dz, w, h, l, yaw, y in parts:
        if turn:
            dx, dz, yaw = -dz, dx, (yaw + 90) % 180
        counts[prefix] = counts.get(prefix, 0) + 1
        defs.append((f"{prefix}_{counts[prefix]}", kind, cx + dx, y, cz + dz, w, h, l, yaw))
print(f"pass 3: clusters +{len(placed) - second} (tries {tries3}) {made}")

# ---------------------------------------------------------------- 第四遍（用户 2026-11-25 晚："增加环境建筑……增加怪物数量"）
# 前三遍把"互相隔 5–6 m"的规矩用满了。这一遍把间距收紧（和原有障碍物隔 4 m、建筑群之间隔 4.5 m——狗、枪兵、队友的身体直径不到 1.2 m，照样过得去），
# 并且用上离边界 8–12 m 的那一圈。功能点的禁区、几条直线通道两侧的 7 m、两个测试区都**不放宽**。
# 新东西：水塔、门卫亭、两层摞着的集装箱、管廊、垃圾箱、电缆盘（gen_props.py 第四批，标签 IFWater / IFKiosk / IFStack / IFRack / IFDump / IFReel）。

def water_works():
    # 水塔（9 m 高）+ 门卫亭 + 一垛水泥管
    return (3.7, 3.3), [("Building", "IFWater", -2.0, 1.175, 3.2, 9, 3.2, 0, 0), ("Building", "IFKiosk", 2.4, 1.975, 2.4, 2.7, 2.4, 0, 0),
                        ("Building", "IFPipe", 1.8, -2.025, 2.3, 2.2, 3.2, 90, 0)]


def stack_yard():
    # 两层摞着的 40 尺集装箱（5.2 m 高）+ 旁边一只单层的 + 一只箱子
    return (3.4, 6.1), [("Building", "IFStack", -2.05, 0, 2.5, 5.2, 12, 0, 0), ("Container", "IFCont", 2.05, 2.6, 2.5, 2.6, 6, 0, 0),
                        ("Crate", "IFCrate", 2.05, -2.9, 1.3, 1.3, 1.3, 0, 0)]


def gatehouse():
    # 门卫亭 + 两段矮墙 + 一只电缆盘
    return (3.5, 2.7), [("Building", "IFKiosk", 0, 1.35, 2.4, 2.7, 2.4, 0, 0), ("LowCover", "IFLow", -3.1, 0.55, 0.6, 1.1, 3, 0, 0),
                        ("LowCover", "IFLow", 3.1, 0.55, 0.6, 1.1, 3, 0, 0), ("Building", "IFReel", 0.4, -2.0, 1.1, 1.8, 1.8, 90, 0)]


def rack_line():
    # 一段管廊：三对柱子撑着两跨 6 m 的管架（底面 3.3 m、顶面 3.9 m，人从底下过，无人机从上面过），一头接一个储罐
    parts = [("Roof", "IFRack", 0, -4.6, 1.4, 0.6, 6, 0, 3.3), ("Roof", "IFRack", 0, 1.4, 1.4, 0.6, 6, 0, 3.3),
             ("Building", "IFTank", 0, 6.2, 3.2, 2.6, 3.2, 0, 0)]
    for dz in (-7.6, -1.6, 4.4):
        for dx in (-0.5, 0.5):
            parts.append(("Building", "IFPost", dx, dz, 0.4, 3.3, 0.4, 0, 0))
    return (1.8, 7.9), parts


def dump_corner():
    # 两只垃圾箱并排 + 一段矮墙 + 一只箱子
    return (3.1, 2.2), [("Building", "IFDump", -0.9, 1.55, 1.1, 1.35, 1.9, 90, 0), ("Building", "IFDump", 1.05, 1.55, 1.1, 1.35, 1.9, 90, 0),
                        ("LowCover", "IFLow", -1.525, -1.35, 0.6, 1.1, 3, 90, 0), ("Crate", "IFCrate", 2.375, -1.45, 1.3, 1.3, 1.3, 0, 0)]


MAKERS4 = [water_works, stack_yard, gatehouse, rack_line, dump_corner, garage, shed_pair, machine_yard, lone_truck, ruin, tank_row, lone_tanker]
TARGET4 = 36
LIMIT4 = {"water_works": 3, "stack_yard": 5, "gatehouse": 4, "rack_line": 3, "dump_corner": 5, "lone_truck": 3, "lone_tanker": 2, "garage": 4, "ruin": 4}
made4 = {}
third, tries4 = len(placed), 0
half4 = 125 - 8
while len(placed) - third < TARGET4 and tries4 < 150000:
    tries4 += 1
    pick = (len(placed) - third + tries4 // 5000) % len(MAKERS4)
    while made4.get(MAKERS4[pick].__name__, 0) >= LIMIT4.get(MAKERS4[pick].__name__, 99):
        pick = (pick + 1) % len(MAKERS4)
    maker = MAKERS4[pick]
    (hx, hz), parts = maker()
    turn = rng.random() < 0.5
    if turn:
        hx, hz = hz, hx
    cx, cz = round(rng.uniform(-half4, half4) * 2) / 2, round(rng.uniform(-half4, half4) * 2) / 2
    rect = (cx, cz, hx, hz)
    if not free(rect, placed, gap_obstacle=4.0, gap_cluster=4.5, half=half4):
        continue
    placed.append(rect)
    made4[maker.__name__] = made4.get(maker.__name__, 0) + 1
    for kind, prefix, dx, dz, w, h, l, yaw, y in parts:
        if turn:
            dx, dz, yaw = -dz, dx, (yaw + 90) % 180
        counts[prefix] = counts.get(prefix, 0) + 1
        defs.append((f"{prefix}_{counts[prefix]}", kind, cx + dx, y, cz + dz, w, h, l, yaw))
print(f"pass 4: clusters +{len(placed) - third} (tries {tries4}) {made4}")

# ---- 第二批守卫（"增加怪物数量"）：给第二到第四遍的建筑群里离出生点 60 m 以上的配巡逻——狗 +5、枪兵 +3、无人机 +2。
# 接在第一遍那 10 条后面，前面的不动。巡逻线在建筑群外面 2.5 m；两头和中点四周 1.2 m 得是空的；互相隔 30 m 以上，别扎堆。
def_rects = []
for label, kind, x, y, z, w, h, l, yaw in defs:
    c, s = abs(math.cos(math.radians(yaw))), abs(math.sin(math.radians(yaw)))
    def_rects.append((x, z, (w * c + l * s) / 2, (w * s + l * c) / 2, y + h, kind))


def clear(p, r):
    return (all(rect_point_dist(o, p) >= r for o in obstacles) and
            all(k == "Roof" or rect_point_dist((x, z, hx, hz), p) >= r for x, z, hx, hz, top, k in def_rects) and
            abs(p[0]) < 118 and abs(p[1]) < 118 and
            not any(x0 - 4 < p[0] < x1 + 4 and z0 - 4 < p[1] < z1 + 4 for x0, x1, z0, z1 in ZONES))


def tall_near(a, b, r):
    return (any(top > 7.5 and rect_seg_dist((x, z, hx, hz), a, b) < r for x, z, hx, hz, top, k in def_rects) or
            any(rect_seg_dist(o, a, b) < r for o, top in tall_existing))


def ground_line(cx, cz, hx, hz):
    if hx >= hz:
        return (cx - hx, cz - hz - 2.5), (cx + hx, cz - hz - 2.5)
    return (cx - hx - 2.5, cz - hz), (cx - hx - 2.5, cz + hz)


PATTERN = ["dog", "dog", "gunner", "dog", "drone", "dog", "gunner", "dog", "drone", "gunner"]
quota = {"dog": 5, "gunner": 3, "drone": 2}
chosen = []
for cx, cz, hx, hz in placed[first:]:
    if not any(quota.values()):
        break
    if math.hypot(cx - spawn[0], cz - spawn[1]) < 60 or any(math.hypot(cx - px, cz - pz) < 30 for px, pz in chosen):
        continue
    a, b = ground_line(cx, cz, hx, hz)
    if not all(clear(p, 1.2) for p in (a, b, ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2))):
        continue
    order = PATTERN[len(chosen) % len(PATTERN):] + PATTERN
    kind = next((k for k in order if quota[k] > 0), None)
    if kind == "drone":
        air = ((cx - 10, cz - 6), (cx + 10, cz + 6))
        if tall_near(air[0], air[1], 6.0):          # 无人机巡逻在 8 m 高：线上 6 m 内有高过 7.5 m 的东西（烟囱、铁塔、水塔）就改配地面的
            kind = next((k for k in ("dog", "gunner") if quota[k] > 0), None)
        else:
            a, b = air
    if kind is None:
        continue
    quota[kind] -= 1
    chosen.append((cx, cz))
    if kind == "dog":
        dog_routes.append((f"IFG{len(chosen)}", a, b))
    elif kind == "gunner":
        gunner_routes.append((f"IFG{len(chosen)}", a, b))
    else:
        drone_routes.append((f"IFAirG{len(chosen)}", a, b))
print(f"guards 2: +{len(chosen)} left={quota}")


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
