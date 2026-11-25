"""
用 Blender 生成 Poly Haven 里没有的硬表面件（集装箱、混凝土墙板、灯杆、货盘…），导出 FBX 到 Assets/Art/Generated/。
  <blender> -b --python AgentScripts/art/gen_props.py -- <输出目录的绝对路径> [只生成这些: wall container pole pallet …]
约定（ART.md §2）：原点在底面中心；Blender 的 +Y 是长边（进 Unity 之后是 Z）；1 单位 = 1 米；尺寸比它要替换的碰撞盒小 0–4 cm。
材质只起名字（M_concrete / M_paint / M_steel / M_wood），真正的材质在 Unity 里按名字配（AgentScripts/ArtKit.cs）。
UV 是按米算的盒式投影：贴图盖多少米由 Unity 材质的 tiling 定，所以同一种材质在所有件上的贴图密度一样。
每条棱都倒了角、法线按面积加权——硬表面的东西在灯下有没有高光边，差的就是这个。
"""
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

ARGS = sys.argv[sys.argv.index("--") + 1:]
OUT = ARGS[0]
ONLY = set(ARGS[1:])


def material(name):
    return bpy.data.materials.get(name) or bpy.data.materials.new(name)


class Part:
    """往一个 bmesh 里堆几何体；每个面记着用第几个材质。"""

    def __init__(self, name, mats):
        self.name, self.mats, self.bm = name, mats, bmesh.new()

    def _place(self, verts, center, mat, rot=None):
        if rot is not None:
            bmesh.ops.rotate(self.bm, cent=(0, 0, 0), matrix=rot, verts=verts)
        bmesh.ops.translate(self.bm, vec=Vector(center), verts=verts)
        for f in {f for v in verts for f in v.link_faces}:
            f.material_index = mat

    def box(self, size, center, mat=0, rot=None):
        verts = bmesh.ops.create_cube(self.bm, size=1.0)["verts"]
        bmesh.ops.scale(self.bm, vec=Vector(size), verts=verts)
        self._place(verts, center, mat, rot)

    def cyl(self, r1, r2, depth, center, mat=0, segs=12, axis="Z", rot=None):
        verts = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)["verts"]
        if axis == "Y":
            bmesh.ops.rotate(self.bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(-90), 3, "X"), verts=verts)
        elif axis == "X":
            bmesh.ops.rotate(self.bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "Y"), verts=verts)
        self._place(verts, center, mat, rot)

    def sheet(self, profile, z0, z1, mat=0, flip=False):
        """波纹板：profile 是一串 (x, y) 折线，竖着拉成一张面。flip 决定哪一面朝外。"""
        lo = [self.bm.verts.new((x, y, z0)) for x, y in profile]
        hi = [self.bm.verts.new((x, y, z1)) for x, y in profile]
        for i in range(len(profile) - 1):
            quad = (lo[i], lo[i + 1], hi[i + 1], hi[i])
            self.bm.faces.new(quad[::-1] if flip else quad).material_index = mat

    def finish(self, bevel=0.0, uv_scale=1.0, uv_offset=(0.0, 0.0), sharp_deg=38):
        mesh = bpy.data.meshes.new(self.name)
        self.bm.normal_update()
        self.bm.to_mesh(mesh)
        self.bm.free()
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        for m in self.mats:
            mesh.materials.append(material(m))
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        if bevel > 0:
            mod = obj.modifiers.new("Bevel", "BEVEL")
            mod.width, mod.segments, mod.limit_method, mod.angle_limit = bevel, 2, "ANGLE", math.radians(40)
            bpy.ops.object.modifier_apply(modifier=mod.name)
        for p in mesh.polygons:
            p.use_smooth = True
        mesh.set_sharp_from_angle(angle=math.radians(sharp_deg))
        wn = obj.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
        wn.keep_sharp, wn.weight = True, 50
        bpy.ops.object.modifier_apply(modifier=wn.name)
        box_uv(mesh, uv_scale, uv_offset)
        obj.select_set(False)
        return obj


def box_uv(mesh, scale, offset):
    """盒式投影，单位是米 ÷ scale：每个面沿它最正对的那根轴投影。"""
    uv = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        axis = max(range(3), key=lambda i: abs(n[i]))
        for li in poly.loop_indices:
            co = mesh.vertices[mesh.loops[li].vertex_index].co
            u, v = (co.y, co.z) if axis == 0 else (co.x, co.z) if axis == 1 else (co.x, co.y)
            uv.data[li].uv = (u / scale + offset[0], v / scale + offset[1])


def join(name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    objs[0].name = name
    objs[0].data.name = name
    objs[0].select_set(False)
    return objs[0]


def export(filename, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    path = os.path.join(OUT, filename)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                             mesh_smooth_type="OFF", use_mesh_modifiers=True, bake_anim=False, add_leaf_bones=False)
    tris = sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons)
    print(f"GEN {filename}: objects={len(objs)} tris={tris}")
    for o in objs:
        bpy.data.objects.remove(o, do_unlink=True)


def trapezoid(start, end, outer, depth, pitch=0.278, along="Y"):
    """集装箱侧板的梯形波纹：外平 → 斜 → 内平 → 斜。outer 是外表面的坐标，depth 往里凹（带符号）。"""
    pts, t = [], start
    seg = [(0.25, 0.0), (0.245, 1.0), (0.26, 1.0), (0.245, 0.0)]  # (这一段占一个波距的多少, 走完之后在外(0)还是在内(1))
    pts.append((t, 0.0))
    while t < end - 1e-6:
        for frac, level in seg:
            t = min(end, t + pitch * frac)
            pts.append((t, level))
            if t >= end - 1e-6:
                break
    return [((outer + depth * lv, s) if along == "Y" else (s, outer + depth * lv)) for s, lv in pts]


# ---------------------------------------------------------------- 墙板

def wall_panels():
    """预制混凝土防护墙板的一段：厚 0.5、高 3.0、长 2.5（SceneBuilder 沿墙的长边一段一段排，见 ArtSet.Fit.Tile）。
    四个变体只是贴图的位置不同：排在一起不会每块都是同一片污渍。"""
    rng = random.Random(7)
    objs = []
    for tag in "ABCD":
        p = Part(f"wall_panel_{tag}", ["M_concrete"])
        p.box((0.40, 2.47, 2.57), (0, 0, 0.30 + 2.57 / 2))          # 板身（比压顶和底座每边薄 5 cm：压顶底下有一道影子）
        p.box((0.50, 2.50, 0.30), (0, 0, 0.15))                      # 底座
        p.box((0.50, 2.50, 0.14), (0, 0, 2.93))                      # 压顶
        for y in (-1.2425, 1.2425):                                   # 板缝里的填缝条（凹进去 3 cm，不透光）
            p.box((0.40, 0.015, 2.57), (0, y, 0.30 + 2.57 / 2))
        for y in (-0.62, 0.62):                                       # 吊装孔
            for x in (-0.201, 0.201):
                p.cyl(0.035, 0.035, 0.012, (x, y, 2.45), axis="X", segs=10)
        objs.append(p.finish(bevel=0.012, uv_scale=1.0, uv_offset=(rng.random() * 3, 0.0)))   # 只沿墙错开：贴图的竖向是墙高（流痕从压顶往下）
    export("wall_panel.fbx", objs)


# ---------------------------------------------------------------- 集装箱

def container(name, length):
    W, H, L = 2.46, 2.59, length
    hx, hy = W / 2, L / 2
    frame = Part(name + "_frame", ["M_paint", "M_steel"])
    px = hx - 0.015 - 0.08
    for sx in (-1, 1):
        for sy in (-1, 1):
            frame.box((0.16, 0.16, H - 0.02), (sx * px, sy * (hy - 0.08), H / 2))                       # 角柱
            for z in (0.059, H - 0.059):                                                                # 角件
                frame.box((0.178, 0.162, 0.118), (sx * (hx - 0.089), sy * (hy - 0.081), z), mat=1)
        frame.box((0.12, L - 0.32, 0.16), (sx * (hx - 0.075), 0, 0.08))                                 # 底侧梁
        frame.box((0.07, L - 0.32, 0.10), (sx * (hx - 0.05), 0, H - 0.05))                              # 顶侧梁
    for sy in (-1, 1):
        frame.box((W - 0.34, 0.14, 0.16), (0, sy * (hy - 0.07), 0.08))                                  # 底端梁
        frame.box((W - 0.34, 0.12, 0.12), (0, sy * (hy - 0.06), H - 0.06))                              # 顶端梁
    frame.box((W - 0.10, L - 0.10, 0.02), (0, 0, H - 0.035))                                            # 顶板
    frame.box((W - 0.10, L - 0.10, 0.03), (0, 0, 0.145))                                                # 底板
    frame.box((W - 0.16, L - 0.14, H - 0.30), (0, 0, H / 2))                                            # 内胆：波纹板是单面的，垫一层实心的，哪个角度都看不穿

    # 门（+Y 那一头）：两扇，每扇两根锁杆、把手、锁座、铰链
    dw, dh, dy = hx - 0.185, H - 0.30, hy - 0.035
    for sx in (-1, 1):
        cx = sx * (dw / 2 + 0.006)
        frame.box((dw, 0.04, dh), (cx, dy, 0.16 + dh / 2))
        for k in range(5):                                                                              # 门板上的横筋
            frame.box((dw - 0.12, 0.012, 0.05), (cx, dy + 0.022, 0.45 + k * 0.42))
        for rx in (0.27, 0.73):
            x = sx * (0.006 + dw * rx)
            frame.cyl(0.017, 0.017, dh + 0.10, (x, dy + 0.042, 0.16 + dh / 2), mat=1, segs=8)           # 锁杆
            for z in (0.20, H - 0.20):
                frame.box((0.07, 0.03, 0.06), (x, dy + 0.04, z), mat=1)                                 # 锁座
            for z in (0.75, 1.75):
                frame.box((0.05, 0.022, 0.04), (x, dy + 0.035, z), mat=1)                               # 导向座
            frame.box((0.30, 0.012, 0.035), (x - sx * 0.13, dy + 0.058, 1.15), mat=1)                   # 把手
        for z in (0.40, 1.00, 1.60, 2.20):
            frame.cyl(0.02, 0.02, 0.12, (sx * (hx - 0.185), dy + 0.03, z), mat=1, segs=8)               # 铰链
    body = frame.finish(bevel=0.007, uv_scale=1.0)

    skin = Part(name + "_skin", ["M_paint", "M_steel"])
    for sx in (-1, 1):                                                                                  # 两个侧面
        prof = trapezoid(-(hy - 0.16), hy - 0.16, sx * (hx - 0.03), -sx * 0.036, along="Y")
        skin.sheet(prof, 0.16, H - 0.10, flip=(sx < 0))
    prof = trapezoid(-(hx - 0.16), hx - 0.16, -(hy - 0.03), 0.036, pitch=0.25, along="X")              # 封死的那一头（-Y）
    skin.sheet(prof, 0.16, H - 0.12, flip=False)           # 朝外（-Y）。原来朝里了：从外面看这一头是空的，能看穿整个箱子
    sheets = skin.finish(bevel=0.0, uv_scale=1.0, sharp_deg=30)
    return join(name, [body, sheets])


def containers():
    export("container_40.fbx", [container("container_40", 11.96)])
    export("container_20.fbx", [container("container_20", 5.96)])


# ---------------------------------------------------------------- 灯杆

def lamp_pole():
    """6 m 的钢灯杆，灯臂伸向 +Y，臂端在 (0, 1.25, 5.9)：灯头在 Unity 里挂上去。"""
    p = Part("lamp_pole", ["M_steel", "M_concrete"])
    p.box((0.55, 0.55, 0.10), (0, 0, 0.05), mat=1)                                   # 混凝土基础
    p.box((0.34, 0.34, 0.022), (0, 0, 0.111))                                        # 底板
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.cyl(0.016, 0.016, 0.05, (sx * 0.125, sy * 0.125, 0.14), segs=6)        # 地脚螺栓
    p.cyl(0.10, 0.092, 0.20, (0, 0, 0.22), segs=12)                                  # 根部套管
    p.cyl(0.085, 0.048, 5.78, (0, 0, 0.12 + 5.78 / 2), segs=12)                      # 杆身（上细下粗）
    p.box((0.012, 0.10, 0.24), (0.082, 0, 0.75))                                     # 检修门
    p.cyl(0.028, 0.028, 1.30, (0, 0.62, 5.9), segs=8, axis="Y")                      # 灯臂
    brace = Vector((0, 0.80, 0.52))                                                  # 斜撑：从杆身 5.36 到灯臂 0.80
    rot = Matrix.Rotation(-math.atan2(brace.y, brace.z), 3, "X")
    p.cyl(0.016, 0.016, brace.length, (0, 0.40, 5.36 + 0.26), segs=6, rot=rot)
    p.box((0.07, 0.10, 0.07), (0, 1.25, 5.9))                                        # 臂端的接头
    export("lamp_pole.fbx", [p.finish(bevel=0.004, uv_scale=1.0)])


# ---------------------------------------------------------------- 货盘

def pallet():
    """欧标货盘 1.2 × 0.8 × 0.144。"""
    p = Part("pallet", ["M_wood"])
    y = -0.4 + 0.0725
    for w in (0.145, 0.10, 0.145, 0.10, 0.145):                                      # 面板
        p.box((1.2, w, 0.022), (0, y, 0.133))
        y += w / 2 + 0.0406 + (0.0725 if w == 0.10 else 0.05)
    for x in (-0.5275, 0, 0.5275):
        p.box((0.145, 0.8, 0.022), (x, 0, 0.111))                                    # 横档
        for by in (-0.35, 0, 0.35):
            p.box((0.145, 0.10, 0.078), (x, by, 0.061))                              # 垫块
    for by in (-0.35, 0, 0.35):
        p.box((1.2, 0.10, 0.022), (0, by, 0.011))                                    # 底板
    export("pallet.fbx", [p.finish(bevel=0.003, uv_scale=1.0)])


# ---------------------------------------------------------------- 中继器

def relay():
    """中继器：混凝土墩 + 设备柜 + 天线杆。碰撞是底座（直径 1.2、高 0.5）和塔身（0.55 见方，到 2.8 m）；灯罩单独一个物体（信号灯）。"""
    p = Part("relay_tower", ["M_concrete", "M_paint", "M_steel"])
    p.cyl(0.6, 0.6, 0.5, (0, 0, 0.25), segs=16)                                       # 墩
    p.box((0.54, 0.54, 1.5), (0, 0, 1.25), mat=1)                                     # 柜体
    p.box((0.62, 0.62, 0.05), (0, 0, 2.025), mat=1)                                   # 顶檐
    p.box((0.44, 0.012, 1.3), (0, -0.276, 1.25), mat=1)                               # 柜门
    p.box((0.03, 0.03, 0.14), (0.17, -0.29, 1.2), mat=2)                              # 门把手
    for z in (0.75, 1.75):
        p.cyl(0.014, 0.014, 0.10, (-0.22, -0.285, z), mat=2, segs=6)                  # 铰链
    for sx in (-1, 1):
        for k in range(6):                                                            # 两侧的百叶
            p.box((0.012, 0.36, 0.035), (sx * 0.276, 0, 1.45 + k * 0.07), mat=1, rot=Matrix.Rotation(sx * math.radians(25), 3, "Y"))
    p.cyl(0.02, 0.02, 1.5, (0.24, 0.24, 1.25), mat=2, segs=8)                         # 线管
    p.cyl(0.045, 0.04, 0.78, (0, 0, 2.44), mat=2, segs=10)                            # 天线杆
    p.cyl(0.012, 0.012, 0.9, (0, 0, 2.55), mat=2, segs=6, axis="X")                   # 横臂
    for sx in (-1, 1):
        p.cyl(0.01, 0.01, 0.5, (sx * 0.42, 0, 2.62), mat=2, segs=6)                   # 振子
    p.cyl(0.09, 0.075, 0.07, (0, 0, 2.86), mat=2, segs=12)                            # 灯座
    p.box((0.30, 0.16, 0.42), (0, 0.35, 1.55), mat=1)                                 # 背后的分线箱
    p.box((0.22, 0.10, 0.30), (-0.32, 0.05, 0.95), mat=2)                             # 侧面的电表箱
    p.cyl(0.03, 0.03, 0.9, (-0.2, 0.3, 0.95), mat=2, segs=8)                          # 第二根线管
    p.cyl(0.22, 0.22, 0.05, (0.12, -0.05, 2.32), mat=2, segs=14, rot=Matrix.Rotation(math.radians(70), 3, "X"))  # 小锅盖天线
    for z in (0.62, 0.72):
        p.box((0.56, 0.56, 0.03), (0, 0, z), mat=2)                                   # 柜脚的加强箍
    for k in range(4):                                                                # 墩上的地脚螺栓
        a = math.pi / 4 + k * math.pi / 2
        p.cyl(0.02, 0.02, 0.06, (0.45 * math.cos(a), 0.45 * math.sin(a), 0.53), mat=2, segs=6)
    tower = p.finish(bevel=0.006, uv_scale=1.0)

    lamp = Part("relay_lamp", ["M_lens"])
    verts = bmesh.ops.create_uvsphere(lamp.bm, u_segments=14, v_segments=9, radius=0.13)["verts"]
    bmesh.ops.scale(lamp.bm, vec=Vector((1, 1, 1.15)), verts=verts)
    bmesh.ops.translate(lamp.bm, vec=Vector((0, 0, 3.0)), verts=verts)
    export("relay_tower.fbx", [tower, lamp.finish(bevel=0.0, uv_scale=1.0, sharp_deg=80)])


# ---------------------------------------------------------------- 设备

def panel_tank():
    """拼装式钢板水箱 3.2 × 2.6 × 3.2（方的：碰撞盒是方的，圆罐的四个角会是看不见的墙）。"""
    p = Part("panel_tank", ["M_paint", "M_steel"])
    for y in (-1.2, 0, 1.2):
        p.box((3.14, 0.16, 0.16), (0, y, 0.08), mat=1)                                # 底梁
    p.box((3.08, 3.08, 2.26), (0, 0, 0.16 + 1.13))                                    # 箱体
    for k in range(4):                                                                # 板缝的法兰：四面，竖的
        t = -1.54 + 3.08 * k / 3
        for s_ in (-1, 1):
            p.box((0.06, 0.03, 2.26), (t, s_ * 1.555, 1.29))
            p.box((0.03, 0.06, 2.26), (s_ * 1.555, t, 1.29))
    for z in (0.16 + 0.03, 1.29, 2.42 - 0.03):                                        # 横的
        for s_ in (-1, 1):
            p.box((3.14, 0.03, 0.06), (0, s_ * 1.555, z))
            p.box((0.03, 3.14, 0.06), (s_ * 1.555, 0, z))
    p.box((3.0, 3.0, 0.04), (0, 0, 2.44))                                             # 顶板
    p.cyl(0.32, 0.32, 0.08, (0.8, -0.8, 2.50), mat=1, segs=14)                        # 人孔
    p.cyl(0.05, 0.05, 0.12, (-1.0, 1.0, 2.52), mat=1, segs=8)                         # 通气管
    for sx in (-0.2, 0.2):                                                            # 爬梯
        p.box((0.035, 0.02, 2.3), (sx, -1.575, 1.25), mat=1)
    for k in range(8):
        p.cyl(0.011, 0.011, 0.4, (0, -1.575, 0.35 + k * 0.28), mat=1, segs=6, axis="X")
    p.cyl(0.06, 0.06, 0.05, (1.0, -1.565, 0.45), mat=1, segs=10, axis="Y")            # 出水口
    export("panel_tank.fbx", [p.finish(bevel=0.006, uv_scale=1.0)])


def genset():
    """箱式发电机组 3 × 2.4 × 4：底座、箱体、两侧百叶、检修门、顶上的消声器。"""
    p = Part("genset", ["M_paint", "M_steel"])
    for x in (-1.2, 1.2):
        p.box((0.2, 3.94, 0.22), (x, 0, 0.11), mat=1)                                 # 底座纵梁
    for y in (-1.7, 0, 1.7):
        p.box((2.6, 0.16, 0.16), (0, y, 0.10), mat=1)
    p.box((2.9, 3.86, 1.82), (0, 0, 0.22 + 0.91))                                     # 箱体
    p.box((2.96, 3.94, 0.05), (0, 0, 2.065))                                          # 顶檐
    for sx in (-1, 1):
        for y0 in (-1.25, 0.25):                                                      # 每侧两组百叶
            p.box((0.02, 1.1, 1.0), (sx * 1.452, y0 + 0.5, 1.25), mat=1)              # 百叶框后的暗底
            for k in range(11):
                p.box((0.03, 1.06, 0.05), (sx * 1.462, y0 + 0.5, 0.80 + k * 0.09), rot=None if False else Matrix.Rotation(sx * math.radians(30), 3, "Y"))
    for x0 in (-0.7, 0.7):                                                            # 一头的双开检修门
        p.box((1.3, 0.02, 1.6), (x0, -1.94, 1.12))
        p.box((0.03, 0.03, 0.2), (x0 * 0.2, -1.96, 1.1), mat=1)
    p.box((0.6, 0.02, 0.5), (0.9, 1.94, 1.4), mat=1)                                  # 另一头的控制面板
    p.cyl(0.17, 0.17, 1.3, (0.6, 0.4, 2.26), mat=1, segs=12, axis="Y")                # 消声器
    p.cyl(0.07, 0.07, 0.22, (0.6, -0.4, 2.26), mat=1, segs=8)                         # 排气口（不超过 2.38）
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((0.1, 0.03, 0.1), (sx * 1.3, sy * 1.8, 2.13), mat=1)                # 吊耳
    export("genset.fbx", [p.finish(bevel=0.006, uv_scale=1.0)])


# ---------------------------------------------------------------- 墙头的铁丝网

def wall_wire():
    """墙头的防攀爬铁丝：一段 2.5 m（和墙板一样长）——中间一根外倾的角钢立柱、三道刺丝、一卷蛇腹刀片网。
    原点在墙顶中心（z = 0 是墙顶），最高到 0.6 m：3 m 的墙加上它是 3.6 m，低于无人机的 4 m。人够不着，所以不带碰撞。"""
    p = Part("wall_wire", ["M_steel"])
    # 左右对称（墙板隔一段转 180°，不对称的话铁丝会一段朝里一段朝外）：一根立柱、顶上一个 V 形托架
    p.box((0.04, 0.04, 0.30), (0, 0, 0.15))
    p.box((0.10, 0.10, 0.012), (0, 0, 0.006))                 # 底板
    for sx in (-1, 1):
        lean = sx * math.radians(38)
        p.box((0.03, 0.03, 0.34), (sx * 0.105, 0, 0.30 + 0.134), rot=Matrix.Rotation(lean, 3, "Y"))
        for d in (0.16, 0.32):                                # 每条托臂上两道刺丝，沿 Y 贯通一段
            p.cyl(0.004, 0.004, 2.5, (sx * math.sin(abs(lean)) * d, 0, 0.30 + math.cos(lean) * d), segs=4, axis="Y")
    # 蛇腹网：一条螺旋线（直径 0.45），用很多小段的细圆柱接起来
    turns, steps, r = 5, 60, 0.20
    pts = []
    for i in range(steps + 1):
        t = i / steps
        ang = t * turns * 2 * math.pi
        pts.append(Vector((r * math.cos(ang), -1.25 + 2.5 * t, 0.40 + r * math.sin(ang))))
    for a, b in zip(pts[:-1], pts[1:]):
        d = b - a
        verts = bmesh.ops.create_cone(p.bm, cap_ends=False, segments=3, radius1=0.005, radius2=0.005, depth=d.length)["verts"]
        bmesh.ops.rotate(p.bm, cent=(0, 0, 0), matrix=Vector((0, 0, 1)).rotation_difference(d).to_matrix(), verts=verts)
        bmesh.ops.translate(p.bm, vec=(a + b) / 2, verts=verts)
    export("wall_wire.fbx", [p.finish(bevel=0.0, uv_scale=1.0, sharp_deg=60)])


# ---------------------------------------------------------------- 全图的建筑（第二批：烟囱、电塔、吊机、设备、小屋、屋顶、边界墙、远景）

def ladder(p, x, y, z0, z1, mat, axis="X"):
    """一架贴在面上的直爬梯：两根立杆 + 横档。axis = 横档沿哪根轴。"""
    dx, dy = (0.2, 0.0) if axis == "X" else (0.0, 0.2)
    for s_ in (-1, 1):
        p.box((0.035, 0.035, z1 - z0), (x + s_ * dx, y + s_ * dy, (z0 + z1) / 2), mat=mat)
    n = int((z1 - z0) / 0.3)
    for k in range(n):
        p.cyl(0.011, 0.011, 0.4, (x, y, z0 + 0.2 + k * 0.3), mat=mat, segs=5, axis=axis)


def chimney():
    """方砖烟囱 1.5 × 13 × 1.5（碰撞盒是方的）：混凝土基座、砖筒身、几道钢箍、一架爬梯、压顶。"""
    p = Part("chimney", ["M_brick", "M_concrete", "M_steel"])
    p.box((1.48, 1.48, 1.2), (0, 0, 0.6), mat=1)
    p.box((1.36, 1.36, 11.5), (0, 0, 1.2 + 5.75))
    p.box((1.46, 1.46, 0.3), (0, 0, 12.85), mat=1)
    for z in (2.2, 4.4, 6.6, 8.8, 11.0):
        p.box((1.42, 1.42, 0.07), (0, 0, z), mat=2)
    ladder(p, 0, -0.715, 1.3, 12.6, 2)
    export("chimney.fbx", [p.finish(bevel=0.01)])


def lattice(p, half, z0, z1, mat, step=1.5, leg=0.07):
    """一段角钢格构：四根主肢、每 step 一圈横杆、四个面上的斜杆。"""
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((leg, leg, z1 - z0), (sx * half, sy * half, (z0 + z1) / 2), mat=mat)
    z, flip = z0, 1
    while z < z1 - 0.01:
        h = min(step, z1 - z)
        for s_ in (-1, 1):
            p.box((2 * half, 0.04, 0.04), (0, s_ * half, z + h), mat=mat)
            p.box((0.04, 2 * half, 0.04), (s_ * half, 0, z + h), mat=mat)
            ang = math.atan2(h, 2 * half) * flip
            length = math.hypot(h, 2 * half)
            p.box((length, 0.03, 0.03), (0, s_ * half, z + h / 2), mat=mat, rot=Matrix.Rotation(-ang, 3, "Y"))
            p.box((0.03, length, 0.03), (s_ * half, 0, z + h / 2), mat=mat, rot=Matrix.Rotation(ang, 3, "X"))
        z += h
        flip = -flip


def pylon():
    """输电铁塔 1.2 × 13 × 1.2：格构塔身，上面三层横担（伸出去的部分在 8 m 以上，人和无人机的碰撞都不管它）。"""
    p = Part("pylon", ["M_steel", "M_concrete"])
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((0.3, 0.3, 0.25), (sx * 0.45, sy * 0.45, 0.125), mat=1)
    lattice(p, 0.5, 0.2, 12.9, 0)
    for z, span in ((8.6, 2.6), (10.4, 2.2), (12.2, 1.8)):
        p.box((span * 2, 0.06, 0.06), (0, 0, z))
        for sx in (-1, 1):
            p.box((span, 0.04, 0.04), (sx * span / 2, 0, z + 0.3), rot=Matrix.Rotation(-sx * 0.22, 3, "Y"))
            p.cyl(0.03, 0.05, 0.5, (sx * (span - 0.1), 0, z - 0.28), segs=6)          # 绝缘子串
    export("pylon.fbx", [p.finish(bevel=0.0, sharp_deg=50)])


def gantry():
    """龙门吊：腿（1.2 × 14 × 1.2 的箱形柱）和大梁（1.6 × 1.2 × 16）分开两件。"""
    leg = Part("gantry_leg", ["M_paint", "M_steel", "M_concrete"])
    leg.box((1.18, 1.18, 0.4), (0, 0, 0.2), mat=2)
    leg.box((0.9, 0.9, 13.5), (0, 0, 0.4 + 6.75))
    for z in range(2, 14, 2):
        leg.box((0.98, 0.98, 0.06), (0, 0, z))
    leg.box((1.16, 1.16, 0.12), (0, 0, 13.92), mat=1)
    ladder(leg, 0, -0.475, 0.6, 13.6, 1)
    beam = Part("gantry_beam", ["M_paint", "M_steel"])
    beam.box((1.3, 15.96, 1.0), (0, 0, 0.55))
    for y in range(-7, 8, 2):
        beam.box((1.4, 0.05, 1.08), (0, y, 0.56))
    for sx in (-1, 1):
        beam.box((0.08, 15.9, 0.08), (sx * 0.5, 0, 1.12), mat=1)
    beam.box((1.5, 1.6, 0.5), (0, 3.0, -0.1), mat=1)                                   # 小车
    beam.cyl(0.02, 0.02, 3.2, (0, 3.0, -1.9), mat=1, segs=5)                          # 钢丝绳
    beam.box((0.35, 0.25, 0.5), (0, 3.0, -3.6), mat=1)                                 # 吊钩组
    export("gantry.fbx", [leg.finish(bevel=0.008), beam.finish(bevel=0.008)])


def machine():
    """一台设备（2.5 × 2 × 2.5）：底座、机壳、检修盖、管子、仪表箱。拉伸着用在各处的"机器"上。"""
    p = Part("machine_block", ["M_paint", "M_steel"])
    p.box((2.46, 2.46, 0.18), (0, 0, 0.09), mat=1)
    p.box((2.2, 2.2, 1.3), (0, 0, 0.18 + 0.65))
    p.box((1.5, 1.6, 0.4), (-0.2, 0, 1.68))
    for sx in (-1, 1):
        for k in range(5):
            p.box((0.02, 1.6, 0.05), (sx * 1.105, 0, 0.5 + k * 0.16), mat=1, rot=Matrix.Rotation(sx * 0.5, 3, "Y"))
    p.box((1.2, 0.02, 0.9), (0, -1.105, 0.85))
    p.box((0.5, 0.2, 0.7), (0.75, 1.13, 1.0), mat=1)
    p.cyl(0.11, 0.11, 0.5, (0.75, 0.5, 1.72), mat=1, segs=10)
    p.cyl(0.09, 0.09, 1.2, (0.75, -0.1, 1.9), mat=1, segs=10, axis="Y")
    p.cyl(0.3, 0.3, 0.12, (-0.5, 0.4, 1.93), mat=1, segs=14)
    export("machine_block.fbx", [p.finish(bevel=0.012)])


def transformer():
    """变压器（2.5 × 2.2 × 2.5）：混凝土台、油箱、两侧散热片、顶上的套管和油枕。"""
    p = Part("transformer", ["M_paint", "M_steel", "M_concrete"])
    p.box((2.46, 2.46, 0.22), (0, 0, 0.11), mat=2)
    p.box((1.5, 1.9, 1.25), (0, 0, 0.22 + 0.625))
    for sx in (-1, 1):
        for k in range(9):
            p.box((0.42, 0.03, 1.0), (sx * 0.98, -0.8 + k * 0.2, 0.9))
        p.box((0.06, 1.75, 0.06), (sx * 0.98, 0, 1.43), mat=1)
    for y in (-0.55, 0, 0.55):
        p.cyl(0.07, 0.04, 0.55, (0, y, 1.75), mat=1, segs=8)
        for k in range(4):
            p.cyl(0.11, 0.11, 0.03, (0, y, 1.58 + k * 0.1), mat=1, segs=8)
    p.cyl(0.2, 0.2, 1.2, (0.45, 0, 1.75), segs=12, axis="Y")
    p.box((0.3, 0.12, 0.4), (-0.6, -1.0, 0.8), mat=1)
    export("transformer.fbx", [p.finish(bevel=0.008)])


def shed():
    """活动板房 4 × 3 × 5：钢底架、波纹墙板、门、带栏杆的窗、平顶。门在 +Y 那一头。"""
    W, L, H = 3.96, 4.96, 2.98
    hx, hy = W / 2, L / 2
    p = Part("shed_frame", ["M_paint", "M_steel", "M_glass"])
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((0.12, 0.12, H - 0.02), (sx * (hx - 0.06), sy * (hy - 0.06), H / 2), mat=1)
        p.box((0.12, L - 0.24, 0.16), (sx * (hx - 0.06), 0, 0.08), mat=1)
        p.box((0.12, L - 0.24, 0.14), (sx * (hx - 0.06), 0, H - 0.07), mat=1)
    for sy in (-1, 1):
        p.box((W - 0.24, 0.12, 0.16), (0, sy * (hy - 0.06), 0.08), mat=1)
        p.box((W - 0.24, 0.12, 0.14), (0, sy * (hy - 0.06), H - 0.07), mat=1)
    p.box((W - 0.1, L - 0.1, 0.05), (0, 0, H - 0.03))
    p.box((0.95, 0.05, 2.05), (-0.9, hy - 0.035, 0.16 + 1.025))                       # 门
    p.box((0.04, 0.03, 0.12), (-0.55, hy - 0.005, 1.15), mat=1)
    p.box((1.3, 0.04, 0.9), (0.85, hy - 0.04, 1.6), mat=2)                            # 窗
    for k in range(5):
        p.cyl(0.012, 0.012, 0.9, (0.33 + k * 0.26, hy - 0.012, 1.6), mat=1, segs=5)
    p.box((0.04, 1.2, 0.8), (hx - 0.04, -0.6, 1.65), mat=2)                           # 侧窗
    body = p.finish(bevel=0.006)
    skin = Part("shed_skin", ["M_paint", "M_steel", "M_glass"])
    for sx in (-1, 1):
        skin.sheet(trapezoid(-(hy - 0.12), hy - 0.12, sx * (hx - 0.03), -sx * 0.025, pitch=0.2), 0.16, H - 0.14, flip=(sx < 0))
    for sy in (-1, 1):
        skin.sheet(trapezoid(-(hx - 0.12), hx - 0.12, sy * (hy - 0.07), -sy * 0.025, pitch=0.2, along="X"), 0.16, H - 0.14, flip=(sy > 0))
    export("shed.fbx", [join("shed", [body, skin.finish(bevel=0.0, sharp_deg=30)])])


def roof_panel():
    """厂房的屋顶板 10 × 0.3 × 10：上面一层波纹钢板，下面露着檩条（人是从底下往上看它的）。"""
    p = Part("roof_frame", ["M_roof", "M_steel"])
    for y in range(-4, 5, 2):
        p.box((9.96, 0.1, 0.2), (0, y, 0.12), mat=1)
    for x in (-4.9, 0, 4.9):
        p.box((0.14, 9.96, 0.24), (x, 0, 0.12), mat=1)
    p.box((9.98, 9.98, 0.02), (0, 0, 0.245))
    body = p.finish(bevel=0.004)
    skin = Part("roof_skin", ["M_roof", "M_steel"])
    prof = trapezoid(-4.98, 4.98, 0.0, 0.03, pitch=0.25, along="X")
    lo = [skin.bm.verts.new((x, -4.98, 0.262 + d)) for x, d in prof]
    hi = [skin.bm.verts.new((x, 4.98, 0.262 + d)) for x, d in prof]
    for i in range(len(prof) - 1):
        skin.bm.faces.new((lo[i], lo[i + 1], hi[i + 1], hi[i]))
    export("roof_panel.fbx", [join("roof_panel", [body, skin.finish(bevel=0.0, sharp_deg=30)])])


def boundary():
    """地图边界的高墙：一段 1 × 4 × 5，预制板 + 扶壁 + 压顶。SceneBuilder 沿四条边排。"""
    p = Part("boundary_panel", ["M_concrete"])
    # 左右对称：SceneBuilder 排的时候隔一段转 180°
    p.box((0.6, 4.94, 3.7), (0, 0, 0.15 + 1.85))
    p.box((1.0, 5.0, 0.3), (0, 0, 0.15))
    p.box((0.8, 5.0, 0.16), (0, 0, 3.92))
    for y in (-2.25, 2.25):
        p.box((0.98, 0.5, 3.55), (0, y, 0.3 + 1.775))                                  # 两头的壁柱
    export("boundary_panel.fbx", [p.finish(bevel=0.015)])


def skyline():
    """围墙外面的远景（只看剪影，很低模）：锯齿顶的厂房、大烟囱、储罐、塔吊。原点在底面中心。"""
    hall = Part("sky_hall", ["M_far"])
    hall.box((40, 25, 10), (0, 0, 5))
    for k in range(5):
        y = -10 + k * 5
        verts = [hall.bm.verts.new(v) for v in ((-20, y - 2.5, 10), (20, y - 2.5, 10), (20, y + 2.5, 10), (-20, y + 2.5, 10), (-20, y + 2.5, 13), (20, y + 2.5, 13))]
        hall.bm.faces.new((verts[0], verts[1], verts[5], verts[4]))
        hall.bm.faces.new((verts[3], verts[4], verts[5], verts[2]))
        hall.bm.faces.new((verts[0], verts[4], verts[3]))
        hall.bm.faces.new((verts[1], verts[2], verts[5]))
    stack = Part("sky_stack", ["M_far"])
    stack.cyl(2.6, 1.7, 46, (0, 0, 23), segs=14)
    stack.cyl(1.9, 1.9, 0.8, (0, 0, 46), segs=14)
    tank = Part("sky_tank", ["M_far"])
    tank.cyl(9, 9, 13, (0, 0, 6.5), segs=20)
    tank.cyl(9, 2, 1.6, (0, 0, 13.8), segs=20)
    crane = Part("sky_crane", ["M_far"])
    lattice(crane, 0.9, 0, 38, 0, step=3.0, leg=0.18)
    crane.box((1.6, 46, 1.2), (0, 9, 38.6))
    crane.box((2.2, 3, 2.2), (0, -11, 38.2))
    crane.cyl(0.05, 0.05, 14, (0, 26, 31.5), segs=4)
    cool = Part("sky_cooling", ["M_far"])                                              # 冷却塔：双曲线的筒
    profile = [(17.0, 0), (15.4, 8), (13.0, 20), (11.4, 30), (10.8, 36), (11.2, 42), (12.4, 48)]
    lathe(cool, profile, (0, 0, 0), segs=24)
    lathe(cool, [(r - 0.6, z) for r, z in reversed(profile)], (0, 0, 0), segs=24)       # 里面一层（从高处往筒口里看的时候不是空的）
    export("skyline.fbx", [hall.finish(sharp_deg=30), stack.finish(sharp_deg=40), tank.finish(sharp_deg=40), crane.finish(sharp_deg=50),
                           cool.finish(sharp_deg=40)])


# ---------------------------------------------------------------- 第一人称步枪、无人机

def rifle():
    """第一人称的突击步枪。枪管的轴线沿 +Y，枪口在 (0, 0.38, 0.01)——和灰盒枪的枪口挂点同一个位置（弹道和枪口火光从那里出）。
    枪管单独一个物体：拿着强力武器时玩法代码会把它放粗。没有手：免费的、带骨骼的写实手臂找不到，见 ART_PLAN §6。"""
    p = Part("rifle_body", ["M_gun_metal", "M_gun_polymer", "M_glass"])
    p.box((0.046, 0.30, 0.070), (0, -0.10, -0.005))                                    # 机匣
    p.box((0.040, 0.30, 0.012), (0, -0.10, 0.036))                                     # 机匣顶上的导轨
    for k in range(13):
        p.box((0.044, 0.008, 0.006), (0, -0.24 + k * 0.022, 0.045))                    # 导轨的齿
    p.box((0.048, 0.26, 0.052), (0, 0.18, 0.004), mat=1)                               # 护木
    for k in range(6):
        p.box((0.052, 0.022, 0.03), (0, 0.075 + k * 0.04, 0.006))                      # 护木的散热孔边框
    p.box((0.030, 0.24, 0.010), (0, 0.18, 0.034))                                      # 护木顶导轨
    p.box((0.006, 0.05, 0.022), (0.026, -0.11, 0.008))                                 # 抛壳窗
    p.box((0.012, 0.05, 0.012), (-0.03, -0.06, 0.018))                                 # 拉机柄
    p.box((0.036, 0.062, 0.21), (0, -0.065, -0.135), mat=1, rot=Matrix.Rotation(math.radians(-10), 3, "X"))   # 弹匣
    p.box((0.040, 0.07, 0.03), (0, -0.065, -0.045))                                    # 弹匣井
    p.box((0.034, 0.05, 0.11), (0, -0.215, -0.09), mat=1, rot=Matrix.Rotation(math.radians(18), 3, "X"))     # 握把
    p.box((0.008, 0.07, 0.035), (0, -0.155, -0.052))                                   # 扳机护圈
    p.box((0.038, 0.06, 0.05), (0, -0.28, -0.002))                                     # 机匣尾
    p.cyl(0.02, 0.02, 0.20, (0, -0.39, 0.002), segs=10, axis="Y")                      # 枪托管
    p.box((0.042, 0.13, 0.11), (0, -0.44, -0.025), mat=1)                              # 枪托
    p.box((0.046, 0.02, 0.13), (0, -0.51, -0.025), mat=1)                              # 托底板
    # 机械框式瞄具：一个空心的方框，中心在 (0, -0.06, 0.066)——和灰盒的准镜框同一个位置。
    # 开镜时 Weapon 把这个框的中心移到屏幕中心，玩家是**透过它**看的（红点由 HUD 画），所以中间必须是空的，不能装镜片
    for sz in (-1, 1):
        p.box((0.052, 0.05, 0.004), (0, -0.06, 0.066 + sz * 0.022))
        p.box((0.004, 0.05, 0.044), (sz * 0.024, -0.06, 0.066))
    p.box((0.02, 0.02, 0.008), (0, -0.045, 0.094))                                     # 框顶上的发射器
    p.box((0.018, 0.012, 0.05), (0, 0.285, 0.055))                                     # 准星座
    body = p.finish(bevel=0.0035)

    b = Part("rifle_barrel", ["M_gun_metal", "M_gun_polymer", "M_glass"])
    b.cyl(0.0105, 0.0105, 0.20, (0, 0.24, 0.01), segs=12, axis="Y")                    # 枪管（露在护木外面的那截）
    b.cyl(0.016, 0.016, 0.055, (0, 0.352, 0.01), segs=12, axis="Y")                    # 制退器
    for k in range(3):
        b.box((0.036, 0.008, 0.012), (0, 0.335 + k * 0.014, 0.01))                     # 制退器的开槽
    export("rifle.fbx", [body, b.finish(bevel=0.002)])


def drone():
    """敌方的四旋翼无人机：机身、四条机臂、电机和桨盘、起落架、机腹的传感器球（眼灯，单独一个物体）、机头下的枪管。
    整个在半径 0.55 的球里（碰撞体）。机头朝 +Y；眼灯在 (0, 0.38, -0.16)，和灰盒的位置一样。"""
    p = Part("drone_body", ["M_gun_polymer", "M_gun_metal"])
    p.box((0.30, 0.46, 0.11), (0, 0, 0))                                               # 机身
    p.box((0.22, 0.26, 0.05), (0, -0.02, 0.075))                                       # 电池舱
    p.box((0.16, 0.14, 0.05), (0, 0.22, -0.03))                                        # 机头下巴
    for sx in (-1, 1):
        for sy in (-1, 1):
            ang = math.atan2(sy * 0.36, sx * 0.36)
            p.box((0.36, 0.04, 0.03), (sx * 0.24, sy * 0.24, 0.0), rot=Matrix.Rotation(ang, 3, "Z"), mat=1)   # 机臂
            p.cyl(0.035, 0.035, 0.06, (sx * 0.36, sy * 0.36, 0.03), mat=1, segs=10)   # 电机
            p.cyl(0.165, 0.165, 0.006, (sx * 0.36, sy * 0.36, 0.066), segs=18)        # 桨盘（转起来的样子）
            p.cyl(0.008, 0.008, 0.16, (sx * 0.13, sy * 0.17, -0.13), mat=1, segs=5)   # 起落架腿
        p.cyl(0.008, 0.008, 0.40, (sx * 0.13, 0, -0.21), mat=1, segs=5, axis="Y")     # 起落架横杆
    p.cyl(0.013, 0.013, 0.22, (0.06, 0.34, -0.07), mat=1, segs=8, axis="Y")           # 枪管
    p.box((0.05, 0.10, 0.05), (0.06, 0.22, -0.07), mat=1)
    p.cyl(0.07, 0.07, 0.03, (0, 0.38, -0.105), mat=1, segs=12)                        # 传感器球的座
    body = p.finish(bevel=0.006)
    eye = Part("drone_eye", ["M_lens"])
    verts = bmesh.ops.create_uvsphere(eye.bm, u_segments=14, v_segments=9, radius=0.062)["verts"]
    bmesh.ops.translate(eye.bm, vec=Vector((0, 0.38, -0.16)), verts=verts)
    export("drone.fbx", [body, eye.finish(bevel=0.0, sharp_deg=80)])


# ---------------------------------------------------------------- 照用户给的两张图做的敌人、主角的新枪（2026-11-23）
# 生物的做法：先用椭球 / 旋转体把体块拼出来 → 体素重构成一张连续的表面 → 平滑（体块之间的折痕变成圆滑的过渡）→
# 按区域刷颜色（肚皮、脸、手脚）。刀、盾、牙、眼睛这些硬的小件不参加重构，最后并进去。

def ball(p, radii, center, mat=0, rot=None, u=24, v=14):
    """一个拉伸过的球。radii = 三个方向的半径。"""
    verts = bmesh.ops.create_uvsphere(p.bm, u_segments=u, v_segments=v, radius=1.0)["verts"]
    bmesh.ops.scale(p.bm, vec=Vector(radii), verts=verts)
    p._place(verts, center, mat, rot)


def limb(p, a, b, r, mat=0):
    """从 a 到 b 的一截圆滚滚的肢体（两头是圆的）。"""
    a, b = Vector(a), Vector(b)
    d = b - a
    rot = Vector((0, 0, 1)).rotation_difference(d).to_matrix()
    ball(p, (r, r, d.length / 2 + r * 0.7), (a + b) / 2, mat, rot=rot, u=14, v=10)


def taper(p, a, b, r0, r1, n=9, mat=0):
    """从 a 到 b 一根粗细渐变的肢体（小臂）：一串挨着的球，体素重构之后是一根光滑的锥形圆柱，中间没有腰。"""
    a, b = Vector(a), Vector(b)
    for k in range(n):
        t = k / (n - 1)
        r = r0 + (r1 - r0) * t
        ball(p, (r, r, r), a.lerp(b, t), mat, u=12, v=8)


def prism(p, r1, r2, depth, segs, squash, center, mat=0, rot=None):
    """沿 Z 的棱柱 / 棱锥，Y 方向压扁成 squash 倍（4 棱 + 压扁 = 刀身的菱形截面）。"""
    verts = bmesh.ops.create_cone(p.bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)["verts"]
    bmesh.ops.scale(p.bm, vec=Vector((1, squash, 1)), verts=verts)
    p._place(verts, center, mat, rot)


def lathe(p, profile, center, mat=0, segs=28, squash=1.0, rot=None):
    """旋转体：profile 是从下到上的一串 (半径, 高度)，半径 0 = 收成一个点。squash = 前后（Y）方向压扁的倍数。rot = 挪到 center 之前先绕原点转一下。"""
    rings = []
    for r, z in profile:
        if r <= 1e-6:
            rings.append([p.bm.verts.new((0, 0, z))])
        else:
            rings.append([p.bm.verts.new((r * math.cos(2 * math.pi * k / segs), r * squash * math.sin(2 * math.pi * k / segs), z))
                          for k in range(segs)])
    for a, b in zip(rings, rings[1:]):
        for k in range(segs):
            k2 = (k + 1) % segs
            if len(a) == 1 and len(b) == 1:
                continue
            if len(a) == 1:
                p.bm.faces.new((a[0], b[k2], b[k]))
            elif len(b) == 1:
                p.bm.faces.new((a[k], a[k2], b[0]))
            else:
                p.bm.faces.new((a[k], a[k2], b[k2], b[k]))
    p._place([v for ring in rings for v in ring], center, mat, rot)


def inside(center, radii):
    """刷颜色用的区域：一个椭球。返回带符号的函数——里面是负的，外面是正的，0 正好在边界上。"""
    c, r = Vector(center), Vector(radii)
    return lambda q: ((q.x - c.x) / r.x) ** 2 + ((q.y - c.y) / r.y) ** 2 + ((q.z - c.z) / r.z) ** 2 - 1.0


def cut_along(bm, region):
    """沿一个区域的边界把网格切开：切完之后每个面都整个在边界的一侧，颜色的交界线是一条光滑的曲线，而不是一格一格的锯齿。"""
    val = {v: region(v.co) for v in bm.verts}
    cut = set()
    for e in list(bm.edges):
        a, b = e.verts
        fa, fb = val[a], val[b]
        if (fa < 0.0) == (fb < 0.0):
            continue
        t = min(0.9, max(0.1, fa / (fa - fb)))
        co = a.co.lerp(b.co, t)
        _, v = bmesh.utils.edge_split(e, a, t)
        v.co = co
        cut.add(v)
    for f in list(bm.faces):
        on = [v for v in f.verts if v in cut]
        if len(on) == 2:
            try:
                bmesh.utils.face_split(f, on[0], on[1])
            except ValueError:
                pass


def organic(p, voxel, paint, smooth=8, keep=0.3):
    """把 Part 里拼好的体块重构成一张光滑的表面。paint = [(材质序号, 区域函数), …]，先写的优先；都不中的是 0 号材质。
    keep = 减面之后留下几成的面（体素重构出来的面是均匀的小方格，平的地方用不着那么密）。"""
    mesh = bpy.data.meshes.new(p.name)
    p.bm.normal_update()
    p.bm.to_mesh(mesh)
    p.bm.free()
    obj = bpy.data.objects.new(p.name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    for m in p.mats:
        mesh.materials.append(material(m))
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    mod = obj.modifiers.new("Remesh", "REMESH")
    mod.mode, mod.voxel_size, mod.adaptivity = "VOXEL", voxel, 0.0
    bpy.ops.object.modifier_apply(modifier=mod.name)
    mod = obj.modifiers.new("Smooth", "SMOOTH")
    mod.factor, mod.iterations = 0.6, smooth
    bpy.ops.object.modifier_apply(modifier=mod.name)
    if keep < 1.0:
        mod = obj.modifiers.new("Decimate", "DECIMATE")
        mod.ratio = keep
        bpy.ops.object.modifier_apply(modifier=mod.name)
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    for _, region in paint:
        cut_along(bm, region)
    for f in bm.faces:
        f.smooth = True
        c = f.calc_center_median()
        f.material_index = next((m for m, region in paint if region(c) < 0.0), 0)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    box_uv(mesh, 1.0, (0.0, 0.0))
    obj.select_set(False)
    return obj


def creature_dog():
    """"狗"：照用户给的图一——柴犬脸、蛙一样趴着的宽扁身子，右手举短刀、左手举圆盾，张着嘴。
    没法做毛：是光滑的玩偶质感。朝 +Y；身子和头落在碰撞球里（半径 0.55、球心离地 0.25），刀和盾出头。
    眼睛和嘴里是单独的一个物体（dogc_glow）：读招的信号灯——平时暗红，起跳前变橙、弹反窗口闪白。"""
    hands = [(sx * 0.48, 0.29, 0.67) for sx in (-1, 1)]
    p = Part("dogc_skin", ["M_fur_tan", "M_fur_cream"])
    ball(p, (0.40, 0.42, 0.25), (0, -0.06, 0.27))                                       # 宽扁的身子
    ball(p, (0.30, 0.27, 0.24), (0, 0.14, 0.36))                                        # 胸
    ball(p, (0.255, 0.235, 0.225), (0, 0.30, 0.56))                                     # 头
    ball(p, (0.115, 0.13, 0.08), (0, 0.50, 0.51))                                       # 吻（上颌）
    ball(p, (0.10, 0.105, 0.04), (0, 0.485, 0.35), rot=Matrix.Rotation(math.radians(14), 3, "X"))   # 下颌（张着）
    for sx in (-1, 1):
        ball(p, (0.15, 0.13, 0.125), (sx * 0.155, 0.385, 0.47))                         # 腮上的毛
        ball(p, (0.078, 0.042, 0.10), (sx * 0.175, 0.26, 0.755), rot=Matrix.Rotation(sx * -0.4, 3, "Y"))   # 耳朵
        ball(p, (0.15, 0.20, 0.12), (sx * 0.36, -0.22, 0.13))                           # 后腿
        ball(p, (0.09, 0.15, 0.042), (sx * 0.46, -0.02, 0.042), rot=Matrix.Rotation(sx * -0.35, 3, "Z"))   # 后脚（蹼）
        limb(p, (sx * 0.27, 0.16, 0.42), (sx * 0.46, 0.28, 0.65), 0.078)                # 举着的前肢
        ball(p, (0.085, 0.085, 0.085), (sx * 0.48, 0.29, 0.67))                         # 手
    paint = [(1, inside((0, 0.12, 0.24), (0.31, 0.38, 0.25))),                          # 肚皮和前胸
             (1, inside((0, 0.46, 0.43), (0.30, 0.25, 0.125))),                         # 脸的下半边：腮、吻、下巴
             (1, inside((0, 0.56, 0.50), (0.09, 0.10, 0.06)))]                          # 吻尖
    for sx in (-1, 1):
        paint.append((1, inside((sx * 0.46, -0.02, 0.03), (0.13, 0.19, 0.06))))         # 脚
        paint.append((1, inside((sx * 0.49, 0.30, 0.69), (0.10, 0.10, 0.10))))          # 手
        paint.append((1, inside((sx * 0.095, 0.47, 0.675), (0.035, 0.06, 0.028))))      # 眉点（柴犬的"四眼"）
    skin = organic(p, 0.014, paint)

    h = Part("dogc_hard", ["M_dark", "M_tooth", "M_blade", "M_shield", "M_fur_cream"])
    ball(h, (0.046, 0.04, 0.036), (0, 0.615, 0.535), mat=0, u=14, v=9)                  # 鼻头
    for sx in (-1, 1):
        ball(h, (0.024, 0.012, 0.027), (sx * 0.108, 0.522, 0.607), mat=0, u=10, v=7)    # 瞳孔（发光的眼睛只露出周围一圈）
        ball(h, (0.046, 0.012, 0.062), (sx * 0.172, 0.297, 0.75), mat=4, rot=Matrix.Rotation(sx * -0.4, 3, "Y"), u=12, v=8)   # 耳朵里面
        h.cyl(0.013, 0.001, 0.05, (sx * 0.05, 0.585, 0.425), mat=1, segs=6, rot=Matrix.Rotation(math.pi, 3, "X"))   # 上犬齿
        h.cyl(0.011, 0.001, 0.04, (sx * 0.042, 0.565, 0.40), mat=1, segs=6)                                         # 下犬齿
        for k in (-1, 0, 1):
            h.cyl(0.011, 0.001, 0.045, (sx * (0.49 + k * 0.045), 0.125 - abs(k) * 0.012, 0.03), mat=0, segs=5, axis="Y")   # 爪
    # 右手（+X）的短刀：往外歪 20°、往前歪 8°。刀身是压扁的菱形截面
    tilt = Matrix.Rotation(math.radians(20), 3, "Y") @ Matrix.Rotation(math.radians(8), 3, "X")
    at = lambda d: Vector(hands[1]) + tilt @ Vector((0, 0, d))
    h.cyl(0.021, 0.021, 0.15, at(0.0), mat=3, segs=8, rot=tilt)                         # 柄
    ball(h, (0.028, 0.028, 0.02), at(-0.085), mat=2, rot=tilt, u=10, v=6)               # 柄头
    h.box((0.11, 0.032, 0.02), at(0.085), mat=3, rot=tilt)                              # 护手
    prism(h, 0.043, 0.043, 0.17, 4, 0.2, at(0.18), mat=2, rot=tilt)                     # 刀身
    prism(h, 0.043, 0.002, 0.13, 4, 0.2, at(0.33), mat=2, rot=tilt)                     # 刀尖
    # 左手（-X）的圆盾：盾面朝前、略微朝外
    turn = Matrix.Rotation(math.radians(18), 3, "Z")
    sc = Vector((-0.50, 0.375, 0.66))
    on = lambda d: sc + turn @ Vector((0, d, 0))
    h.cyl(0.215, 0.215, 0.022, on(0.0), mat=2, segs=28, axis="Y", rot=turn)             # 盾缘
    h.cyl(0.195, 0.14, 0.035, on(0.022), mat=3, segs=28, axis="Y", rot=turn)            # 盾面（微微鼓起）
    ball(h, (0.055, 0.035, 0.055), on(0.04), mat=2, rot=turn, u=14, v=8)                # 盾心
    for k in range(8):
        a = k * math.pi / 4
        ball(h, (0.012, 0.01, 0.012), on(0.036) + turn @ Vector((math.cos(a) * 0.165, 0, math.sin(a) * 0.165)), mat=2, u=8, v=5)   # 铆钉
    hard = h.finish(bevel=0.0, sharp_deg=45)
    body = join("dogc_body", [skin, hard])

    g = Part("dogc_glow", ["M_eye"])
    for sx in (-1, 1):
        ball(g, (0.043, 0.034, 0.043), (sx * 0.105, 0.492, 0.607), u=14, v=9)           # 眼睛
    ball(g, (0.082, 0.085, 0.04), (0, 0.50, 0.405), u=16, v=10)                         # 嘴里
    export("creature_dog.fbx", [body, g.finish(bevel=0.0, sharp_deg=80)])


def creature_gunner():
    """枪兵：照用户给的图——黄色的、梨形大肚子的直立怪，没有脖子的平顶小脑袋、鼓出来的绿眼睛、米色肚皮、灰手、往两边岔开的细腿。高 1.8 m，朝 +Y。
    双手端着一把短粗的鼓式冲锋枪抵在右肩前：枪的轴线在 x = 0.2、高 1.30，枪口在 y = 0.70——就是 GunnerAI.Muzzle（弹道从那里出）。
    右手握把、左手从身前横过来托着护木。枪（gunc_gun）和眼睛（gunc_eyes，读招的信号灯）各是单独的物体。"""
    gx, gz = 0.20, 1.30
    p = Part("gunc_skin", ["M_skin_yellow", "M_fur_cream", "M_hand"])
    lathe(p, [(0, 0.60), (0.19, 0.62), (0.31, 0.69), (0.375, 0.80), (0.395, 0.93), (0.385, 1.05), (0.355, 1.16), (0.31, 1.27),
              (0.26, 1.37), (0.205, 1.46), (0.168, 1.53), (0.152, 1.60), (0.148, 1.68), (0.14, 1.735), (0.115, 1.775), (0.06, 1.796), (0, 1.80)],
          (0, 0, 0), squash=0.86)                                                       # 梨形的身子连着头（头顶是平的）
    ball(p, (0.335, 0.27, 0.30), (0, 0.12, 0.93))                                       # 往前挺的肚子
    ball(p, (0.30, 0.20, 0.22), (0, -0.14, 0.80))                                       # 屁股
    for sx, fy in ((-1, 0.07), (1, -0.05)):                                             # 左脚在前半步：端枪的站姿
        limb(p, (sx * 0.16, 0.0, 0.72), (sx * 0.20, fy * 0.6, 0.40), 0.105)             # 大腿
        limb(p, (sx * 0.20, fy * 0.6, 0.40), (sx * 0.235, fy, 0.09), 0.078)             # 小腿
        ball(p, (0.095, 0.165, 0.055), (sx * 0.24, fy + 0.07, 0.055))                   # 脚
        ball(p, (0.125, 0.12, 0.11), (sx * 0.265, 0.01, 1.35))                          # 肩
    rh, lh = (gx + 0.012, 0.315, 1.175), (gx - 0.015, 0.50, 1.222)
    limb(p, (0.275, 0.0, 1.36), (0.465, 0.10, 1.13), 0.092)                             # 右臂：肘往外撑，手握在握把上
    limb(p, (0.465, 0.10, 1.13), (0.26, 0.29, 1.165), 0.074)
    ball(p, (0.078, 0.085, 0.082), rh)
    limb(p, (-0.265, 0.03, 1.36), (-0.15, 0.37, 1.17), 0.09)                            # 左臂：从身前横过来，托着护木
    limb(p, (-0.15, 0.37, 1.17), (0.13, 0.49, 1.215), 0.072)
    ball(p, (0.085, 0.08, 0.07), lh)
    for k in range(3):
        ball(p, (0.03, 0.03, 0.03), (gx - 0.05, 0.345 + k * 0.012, 1.215 - k * 0.042), u=10, v=7)   # 右手的三根指头（绕到握把左边）
        ball(p, (0.03, 0.03, 0.034), (gx + 0.052, 0.455 + k * 0.045, 1.265), u=10, v=7)            # 左手的三根指头（搭在护木右边）
    ball(p, (0.03, 0.036, 0.03), (gx - 0.05, 0.50, 1.275), u=10, v=7)                   # 左手拇指
    paint = [(1, inside((0, 0.23, 0.95), (0.285, 0.26, 0.30))),                         # 肚皮
             (2, inside(rh, (0.115, 0.12, 0.125))), (2, inside(lh, (0.125, 0.125, 0.115)))]   # 手
    skin = organic(p, 0.016, paint)

    h = Part("gunc_hard", ["M_dark", "M_hand"])
    ball(h, (0.066, 0.03, 0.011), (0, 0.128, 1.615), mat=1, u=14, v=8)                  # 嘴：一道扁的灰线
    for sx in (-1, 1):
        ball(h, (0.034, 0.02, 0.034), (sx * 0.122, 0.132, 1.708), mat=0, u=12, v=8)     # 瞳孔
    body = join("gunc_body", [skin, h.finish(bevel=0.0, sharp_deg=80)])
    eyes = Part("gunc_eyes", ["M_eye"])
    for sx in (-1, 1):
        ball(eyes, (0.064, 0.06, 0.064), (sx * 0.104, 0.082, 1.705), u=16, v=10)

    # 枪：短粗的鼓式冲锋枪。枪尾埋在肩窝里（抵肩），看得见的是机匣往前的部分
    rx = lambda deg: Matrix.Rotation(math.radians(deg), 3, "X")
    g = Part("gunc_gun", ["M_gun_shell", "M_gun_metal", "M_gun_polymer"])
    at = lambda y, dz=0.0, dx=0.0: (gx + dx, y, gz + dz)
    g.box((0.07, 0.10, 0.105), at(0.15, -0.012), mat=2)                                 # 枪托（大半埋在肩里）
    g.box((0.084, 0.25, 0.122), at(0.325, -0.004))                                      # 机匣
    g.box((0.090, 0.05, 0.05), at(0.25, 0.022), mat=1)                                  # 机匣后段的加强箍
    g.box((0.040, 0.24, 0.014), at(0.325, 0.064), mat=1)                                # 顶导轨
    for k in range(9):
        g.box((0.046, 0.011, 0.007), at(0.225 + k * 0.025, 0.073), mat=1)               # 导轨的齿
    g.box((0.036, 0.075, 0.012), at(0.30, 0.085), mat=1)                                # 瞄具座
    for sz in (-1, 1):                                                                  # 方框瞄具
        g.box((0.05, 0.06, 0.005), at(0.30, 0.113 + sz * 0.02), mat=1)
        g.box((0.005, 0.06, 0.045), at(0.30, 0.113, sz * 0.0225), mat=1)
    g.box((0.006, 0.07, 0.03), at(0.33, 0.012, 0.043), mat=1)                           # 抛壳窗
    g.cyl(0.008, 0.008, 0.035, at(0.37, 0.03, -0.055), mat=1, segs=6, axis="X")         # 拉机柄
    g.box((0.044, 0.056, 0.13), at(0.30, -0.12), mat=2, rot=rx(14))                     # 握把
    g.box((0.010, 0.085, 0.010), at(0.365, -0.098), mat=1)                              # 扳机护圈
    g.box((0.010, 0.010, 0.036), at(0.405, -0.082), mat=1)
    g.cyl(0.078, 0.078, 0.07, at(0.41, -0.135), mat=1, segs=18, axis="X")               # 弹鼓
    g.cyl(0.05, 0.05, 0.082, at(0.41, -0.135), mat=0, segs=14, axis="X")                # 弹鼓的轴盖
    g.cyl(0.018, 0.018, 0.092, at(0.41, -0.135), mat=1, segs=8, axis="X")
    g.box((0.05, 0.06, 0.03), at(0.41, -0.062), mat=1)                                  # 弹鼓口
    g.box((0.066, 0.17, 0.082), at(0.535, 0.0), mat=2)                                  # 护木
    for sx in (-1, 1):
        for k in range(5):
            g.box((0.006, 0.014, 0.05), at(0.475 + k * 0.03, 0.006, sx * 0.0325), mat=1, rot=rx(-18))   # 护木的散热槽
        g.box((0.005, 0.18, 0.02), at(0.335, -0.03, sx * 0.0425), mat=1)                # 机匣两侧的嵌条
    g.box((0.03, 0.15, 0.012), at(0.535, 0.046), mat=1)                                 # 护木顶导轨
    g.box((0.014, 0.02, 0.04), at(0.60, 0.06), mat=1)                                   # 准星
    g.cyl(0.03, 0.03, 0.02, at(0.628), mat=1, segs=10, axis="Y")                        # 护木前箍
    g.cyl(0.017, 0.017, 0.07, at(0.655), mat=1, segs=10, axis="Y")                      # 枪管
    g.cyl(0.029, 0.029, 0.055, at(0.6775), mat=1, segs=8, axis="Y")                     # 八角的制退器
    for k in range(3):
        g.box((0.064, 0.007, 0.012), at(0.662 + k * 0.015), mat=0)                      # 制退器的开槽
    export("creature_gunner.fbx", [body, eyes.finish(bevel=0.0, sharp_deg=80), g.finish(bevel=0.004)])


def pulse_rifle():
    """主角的新枪：一把无托式的脉冲卡宾枪——整体式的棱角护罩、八角的枪口、两侧的发光条、机匣尾上朝着玩家的弹药屏。
    对位和原来一样：枪口在 (0, 0.38, 0.01)；瞄具是空心的方框，中心在 (0, -0.06, 0.066)（开镜时玩家透过它看，红点由 HUD 画）；
    枪尾不超过 -0.31（枪模原点离相机 0.55 m，再往后就贴到镜头上了）。
    **开镜的视野**（用户试玩："开镜效果太差了，视野完全被遮挡"）：开镜时眼睛在 (0, -0.52, 0.066)，视野只有 33°。所以——
      - 瞄具框里面不许有东西：框前面的枪身顶面（含枪口）要落在"从眼睛往下 2.5° 的那条线"以下，没有前准星，没有高出来的导轨；
      - 框后面（离眼睛更近）的东西都压在枪身顶面 TOP 以下：没有贴腮板；弹药屏平躺在顶面上；枪托段再低 2 cm。
    改了这把枪跑 CharShots.Ads 看一眼。
    枪管、发光件各是单独的物体：枪管会被玩法代码放粗；发光件不进"整把枪发光"的信号，所以一直亮着。"""
    rx = lambda deg: Matrix.Rotation(math.radians(deg), 3, "X")
    TOP = 0.028                                                                         # 枪身的顶面（瞄准线在 0.066）
    dz = TOP - 0.039                                                                    # 枪身比第一版整体低了 1.1 cm；枪管的轴线还在 0.01
    p = Part("pulse_body", ["M_gun_shell", "M_gun_metal", "M_gun_polymer"])
    body = lambda size, c, **kw: p.box(size, (c[0], c[1], c[2] + dz), **kw)
    body((0.054, 0.45, 0.078), (0, 0.025, 0.0))                                         # 整体护罩：从枪托前面一直到护木
    body((0.058, 0.115, 0.066), (0, -0.2425, -0.029))                                  # 枪托段：顶面比护罩低 3.5 cm（它离眼睛最近，开镜时齐平的话是屏幕底下一大块）
    body((0.060, 0.012, 0.072), (0, -0.303, -0.029), mat=2)                            # 托底板
    body((0.050, 0.11, 0.05), (0, 0.285, 0.0), rot=rx(-13))                             # 前端往下收的斜面
    body((0.046, 0.09, 0.03), (0, 0.275, -0.026), rot=rx(16))                           # 前端往上收的斜面
    p.box((0.03, 0.26, 0.006), (0, 0.02, TOP + 0.003), mat=1)                           # 顶上一条矮脊（到 y = 0.15 为止：再往前就进瞄具框了）
    p.box((0.04, 0.075, 0.004), (0, -0.06, TOP + 0.002), mat=1)                         # 瞄具的底板
    p.box((0.03, 0.04, 0.008), (0, -0.06, TOP + 0.005), mat=1)                          # 瞄具的立柱
    for sz in (-1, 1):                                                                  # 空心的瞄具框：里面净宽 7.2 cm、净高 5.4 cm（开镜时离眼睛 0.46 m）
        p.box((0.078, 0.012, 0.0025), (0, -0.06, 0.066 + sz * 0.0285), mat=1)             # 框做得又薄又浅：进深 3 cm 的时候透视里是一圈粗黑边
        p.box((0.0025, 0.012, 0.06), (sz * 0.0375, -0.06, 0.066), mat=1)
    for sx in (-1, 1):
        body((0.004, 0.24, 0.036), (sx * 0.0275, -0.07, -0.004), mat=1)                 # 侧面的深色嵌板（发光条嵌在上面）
        for k in range(7):
            body((0.005, 0.011, 0.046), (sx * 0.0275, 0.10 + k * 0.021, 0.0), mat=1, rot=rx(-20))   # 斜的散热鳍
        body((0.004, 0.07, 0.05), (sx * 0.0295, -0.24, -0.02), mat=2)                   # 枪托侧板
    body((0.042, 0.19, 0.036), (0, 0.15, -0.054), mat=2)                                # 下护木
    body((0.030, 0.042, 0.09), (0, 0.115, -0.105), mat=2, rot=rx(-16))                  # 前握把
    body((0.034, 0.052, 0.115), (0, -0.04, -0.092), mat=2, rot=rx(-15))                 # 握把（下端往后斜：手握上去才顺）
    body((0.008, 0.085, 0.008), (0, 0.015, -0.066), mat=1)                              # 扳机护圈
    body((0.008, 0.008, 0.03), (0, 0.055, -0.052), mat=1)
    body((0.006, 0.01, 0.022), (0, 0.005, -0.05), mat=1, rot=rx(-15))                   # 扳机
    body((0.042, 0.07, 0.16), (0, -0.165, -0.105), mat=2, rot=rx(-9))                   # 握把后面的弹匣（无托式）
    body((0.046, 0.08, 0.02), (0, -0.16, -0.045), mat=1)                                # 弹匣井
    body((0.006, 0.05, 0.022), (0.028, -0.15, 0.012), mat=2)                            # 抛壳窗
    p.cyl(0.006, 0.006, 0.03, (-0.036, -0.115, 0.022 + dz), mat=1, segs=6, axis="X")    # 拉机柄
    main = p.finish(bevel=0.0035)

    b = Part("pulse_barrel", ["M_gun_shell", "M_gun_metal", "M_gun_polymer"])
    b.cyl(0.012, 0.012, 0.09, (0, 0.31, 0.01), mat=1, segs=10, axis="Y")
    b.cyl(0.019, 0.019, 0.055, (0, 0.3525, 0.01), mat=1, segs=8, axis="Y")              # 八角枪口
    for k in range(3):
        b.box((0.042, 0.006, 0.008), (0, 0.336 + k * 0.014, 0.01), mat=1)               # 枪口的开槽
    barrel = b.finish(bevel=0.002)

    g = Part("pulse_glow", ["M_glow", "M_screen"])
    for sx in (-1, 1):
        g.box((0.003, 0.21, 0.006), (sx * 0.0292, -0.07, 0.006 + dz))                   # 两侧的发光条
        g.box((0.003, 0.04, 0.005), (sx * 0.0312, -0.24, dz))
    # 弹药屏：平躺在顶面上的一小条（单独一种材质，哑光、微亮）。不能斜着正对玩家：身后有灯的时候它整面反光，
    # 开镜时就是准星正下方的一块白（试过 55° 斜面，底色调到纯黑也压不住）
    g.box((0.018, 0.034, 0.002), (0, -0.15, TOP + 0.001), mat=1)
    # 主角的手（用户："主角自身手部的建模"）：戴手套的两只手和穿着作战服的小臂。右手握握把、食指贴在扳机护圈上方；
    # 左手握前握把，小臂从左下方伸过来。腰射时在屏幕右下角；开镜时都在画面下沿以外（握把在瞄准线下面 17 cm，33° 的视野看不到）。
    # 单独一个物体（pulse_hands）：不进"整把枪发光"的信号。和枪是一体的，跟着枪模一起动（没有骨骼，换弹时不会单独动）。
    h = Part("pulse_hands", ["M_sleeve", "M_glove"])
    lean = rx(-15)
    ball(h, (0.026, 0.024, 0.048), (0.008, -0.075, -0.105), rot=lean, u=14, v=10)       # 右手掌（在握把后面）
    ball(h, (0.016, 0.035, 0.045), (0.024, -0.045, -0.10), rot=lean, u=14, v=10)        # 手背
    for t in (0.35, 0.55, 0.75):                                                        # 中指、无名指、小指：从前面绕过握把
        yc, z = -0.025 - 0.03 * t, -0.0475 - 0.111 * t
        ball(h, (0.026, 0.013, 0.0105), (0.0, yc + 0.032, z), u=12, v=8)
        ball(h, (0.011, 0.014, 0.0105), (-0.022, yc + 0.012, z), u=10, v=7)
    limb(h, (0.02, -0.02, -0.062), (0.021, 0.04, -0.058), 0.0095)                       # 食指：伸直贴在护圈上面（不扣扳机）
    limb(h, (-0.004, -0.072, -0.072), (-0.024, -0.03, -0.062), 0.011)                   # 拇指：绕到握把左边
    limb(h, (0.012, -0.08, -0.11), (0.03, -0.13, -0.15), 0.03)                          # 手腕
    taper(h, (0.03, -0.13, -0.15), (0.15, -0.46, -0.32), 0.031, 0.05)                   # 小臂
    ball(h, (0.022, 0.026, 0.045), (-0.016, 0.098, -0.118), rot=rx(-16), u=14, v=10)    # 左手掌（在前握把左后）
    for t in (0.2, 0.42, 0.64, 0.86):                                                   # 四根指头：从前面绕过前握把
        yc, z = 0.127 - 0.024 * t, -0.073 - 0.086 * t
        ball(h, (0.024, 0.012, 0.010), (0.0, yc + 0.027, z), u=12, v=8)
        ball(h, (0.0105, 0.013, 0.010), (0.02, yc + 0.008, z), u=10, v=7)
    limb(h, (-0.02, 0.10, -0.085), (-0.026, 0.15, -0.07), 0.011)                        # 拇指：顺着护木往前
    limb(h, (-0.02, 0.085, -0.125), (-0.055, 0.04, -0.165), 0.03)                       # 手腕
    taper(h, (-0.055, 0.04, -0.165), (-0.33, -0.30, -0.34), 0.031, 0.05, n=11)          # 小臂
    hands = organic(h, 0.0045, [(1, inside((0.008, -0.04, -0.10), (0.062, 0.095, 0.078))),
                                (1, inside((-0.004, 0.118, -0.115), (0.062, 0.075, 0.078)))], smooth=5, keep=0.4)
    hands.name = hands.data.name = "pulse_hands"
    export("pulse_rifle.fbx", [main, barrel, g.finish(bevel=0.0), hands])


def camo():
    """两张可以无缝平铺的迷彩贴图（队友的作战服）：低频噪声分成四档颜色，再叠一层细的布纹。512×512，一张盖 0.6 m。"""
    import numpy as np
    n = 512
    fx = np.fft.fftfreq(n)[:, None] * n
    fy = np.fft.fftfreq(n)[None, :] * n
    radius = np.sqrt(fx * fx + fy * fy)

    def noise(seed, cutoff):
        rng = np.random.default_rng(seed)
        spec = np.fft.fft2(rng.standard_normal((n, n))) * np.exp(-(radius / cutoff) ** 2)
        field = np.real(np.fft.ifft2(spec))
        return (field - field.mean()) / field.std()

    sets = {"olive": [(0.36, 0.40, 0.27), (0.20, 0.24, 0.16), (0.52, 0.52, 0.38), (0.31, 0.26, 0.18)],
            "tan": [(0.56, 0.48, 0.34), (0.35, 0.30, 0.21), (0.69, 0.63, 0.48), (0.37, 0.39, 0.27)]}
    for k, (name, cols) in enumerate(sets.items()):
        big, small = noise(11 + k, 5.0), noise(23 + k, 11.0)
        img = np.empty((n, n, 4), dtype=np.float32)
        img[..., 3] = 1.0
        img[..., :3] = cols[0]
        img[big > 0.55, :3] = cols[1]
        img[big < -0.75, :3] = cols[2]
        img[(small > 1.05) & (big <= 0.55), :3] = cols[3]
        weave = 1.0 + 0.05 * noise(31 + k, 120.0)[..., None]
        img[..., :3] = np.clip(img[..., :3] * weave, 0.0, 1.0)
        image = bpy.data.images.new(f"tex_camo_{name}", n, n, alpha=False)
        image.pixels.foreach_set(img.ravel())
        os.makedirs(os.path.join(OUT, "Textures"), exist_ok=True)
        image.filepath_raw = os.path.join(OUT, "Textures", f"camo_{name}_diff.png")
        image.file_format = "PNG"
        image.save()
        bpy.data.images.remove(image)
        print(f"GEN Textures/camo_{name}_diff.png: {n}x{n}")


def soldier(kind):
    """队友：一个端着卡宾枪的人类士兵——头盔、风镜、面罩、防弹背心（三个弹匣包）、腰带、腿上的枪套、护膝、作战靴。高 1.8 m，朝 +Y。
    kind = "assault"（突击手：小背包）/ "support"（支援手：大背包、铺盖卷、背上的白十字、电台天线）。
    两个物体：<前缀>_body（衣服 + 装具 + 枪：打中闪白的信号）、<前缀>_glow（青色的识别灯：头盔后面、两肩、胸口、背包——青 = 己方，一直亮）。"""
    pre = "matea" if kind == "assault" else "mates"
    gx, gz = 0.10, 1.37                                                                 # 枪的轴线
    rx = lambda deg: Matrix.Rotation(math.radians(deg), 3, "X")
    p = Part(pre + "_skin", ["M_uniform", "M_glove", "M_boot", "M_mask"])
    ball(p, (0.185, 0.13, 0.14), (0, 0, 0.95))                                          # 胯
    ball(p, (0.175, 0.12, 0.17), (0, 0.005, 1.12))                                     # 腰腹
    ball(p, (0.20, 0.13, 0.19), (0, 0, 1.31))                                          # 胸
    ball(p, (0.215, 0.10, 0.075), (0, -0.01, 1.45))                                       # 斜方肌
    limb(p, (0, -0.005, 1.47), (0, 0.0, 1.58), 0.066)                                   # 脖子
    ball(p, (0.088, 0.103, 0.115), (0, 0.012, 1.665))                                   # 头
    ball(p, (0.07, 0.07, 0.06), (0, 0.035, 1.60))                                       # 下巴
    knees = []
    for sx, fy in ((-1, 0.08), (1, -0.05)):                                             # 左脚在前半步
        knee = (sx * 0.115, fy * 0.6 + 0.02, 0.50)
        knees.append(knee)
        limb(p, (sx * 0.10, 0.0, 0.88), knee, 0.102)                                   # 大腿
        limb(p, knee, (sx * 0.125, fy, 0.16), 0.08)                                     # 小腿
        ball(p, (0.092, 0.098, 0.07), (sx * 0.125, fy, 0.235))                          # 裤脚扎在靴筒上，鼓出来一圈
        ball(p, (0.04, 0.07, 0.085), (sx * 0.19, fy * 0.3, 0.70))                       # 裤子侧面的口袋
        ball(p, (0.066, 0.15, 0.066), (sx * 0.13, fy + 0.06, 0.064))                  # 靴子
        ball(p, (0.064, 0.075, 0.10), (sx * 0.125, fy - 0.01, 0.10))                  # 靴跟
        ball(p, (0.09, 0.09, 0.09), (sx * 0.225, 0, 1.425))                            # 三角肌
    rh, lh = (gx + 0.005, 0.275, gz - 0.085), (gx, 0.50, gz - 0.047)
    limb(p, (0.225, 0, 1.43), (0.30, 0.05, 1.17), 0.07)                                # 右臂：手握在握把上
    limb(p, (0.30, 0.05, 1.17), (0.14, 0.24, 1.27), 0.058)
    ball(p, (0.045, 0.05, 0.05), rh)
    limb(p, (-0.225, 0, 1.43), (-0.18, 0.22, 1.20), 0.07)                              # 左臂：从身前伸过去，托着护木
    limb(p, (-0.18, 0.22, 1.20), (0.04, 0.44, 1.31), 0.058)
    ball(p, (0.048, 0.055, 0.036), lh)
    for k in range(4):
        ball(p, (0.016, 0.016, 0.02), (gx - 0.032, 0.262 + k * 0.006, gz - 0.05 - k * 0.022), u=8, v=6)    # 右手的指头（绕到握把左边）
        ball(p, (0.016, 0.016, 0.022), (gx + 0.034, 0.47 + k * 0.021, gz - 0.02), u=8, v=6)                # 左手的指头（搭在护木右边）
    ball(p, (0.016, 0.02, 0.016), (gx - 0.034, 0.50, gz - 0.012), u=8, v=6)             # 左手拇指
    paint = [(2, lambda q: q.z - 0.195),                                                # 靴子
             (1, inside(rh, (0.07, 0.075, 0.075))), (1, inside(lh, (0.075, 0.08, 0.07))),   # 手套
             (3, inside((0, 0.01, 1.70), (0.13, 0.15, 0.135)))]                          # 面罩（头和脖子）
    skin = organic(p, 0.011, paint, smooth=6, keep=0.35)

    r = Part(pre + "_round", ["M_helmet", "M_pad", "M_lens"])                           # 圆的硬件：不倒角
    lathe(r, [(0.085, 0.02), (0.120, 0.02), (0.124, 0.05), (0.119, 0.085), (0.102, 0.112), (0.072, 0.128), (0.035, 0.134), (0, 0.135)],
          (0, 0.004, 1.665), squash=1.13, rot=rx(12))                                   # 头盔：前沿在眉毛上面，后沿压到后脑勺
    ball(r, (0.084, 0.036, 0.037), (0, 0.09, 1.672), mat=2, u=18, v=10)                 # 风镜的镜片
    ball(r, (0.094, 0.03, 0.046), (0, 0.078, 1.672), mat=1, u=18, v=10)                 # 风镜的框
    for sx in (-1, 1):
        r.cyl(0.043, 0.043, 0.036, (sx * 0.10, 0.0, 1.645), mat=1, segs=14, axis="X")   # 耳机
    for (kx, ky, kz) in knees:
        ball(r, (0.07, 0.035, 0.08), (kx, ky + 0.085, kz + 0.005), mat=1, u=14, v=8)   # 护膝
    ball(r, (0.05, 0.05, 0.065), (0.31, 0.03, 1.165), mat=1, u=14, v=8)                 # 护肘
    ball(r, (0.05, 0.05, 0.065), (-0.19, 0.20, 1.19), mat=1, u=14, v=8)
    round_ = r.finish(bevel=0.0, sharp_deg=80)

    g = Part(pre + "_gear", ["M_vest", "M_helmet", "M_pad", "M_mark", "M_gun_metal", "M_gun_polymer"])
    g.box((0.30, 0.06, 0.34), (0, 0.135, 1.285))                                        # 前插板
    g.box((0.30, 0.06, 0.36), (0, -0.13, 1.29))                                         # 后插板
    g.box((0.415, 0.24, 0.19), (0, 0, 1.185))                                           # 腰封
    for sx in (-1, 1):
        g.box((0.06, 0.27, 0.02), (sx * 0.105, 0.0, 1.503))                            # 肩带
        g.box((0.06, 0.02, 0.07), (sx * 0.105, 0.14, 1.478))
        g.box((0.06, 0.02, 0.06), (sx * 0.105, -0.137, 1.483))
        g.box((0.008, 0.11, 0.022), (sx * 0.123, 0.0, 1.705), mat=2)                    # 头盔的侧导轨
    for k in (-1, 0, 1):
        g.box((0.072, 0.045, 0.125), (k * 0.092, 0.185, 1.195))                           # 三个弹匣包
        g.box((0.076, 0.05, 0.03), (k * 0.092, 0.186, 1.25), mat=2)                    # 包盖
        g.box((0.03, 0.03, 0.02), (k * 0.092, 0.186, 1.27), mat=4)                      # 露出来的弹匣
    g.box((0.11, 0.022, 0.07), (-0.07, 0.172, 1.385))                                   # 胸口的杂物包
    g.box((0.045, 0.012, 0.04), (0, 0.142, 1.728), mat=2)                               # 头盔前面的夜视仪座
    g.box((0.39, 0.275, 0.05), (0, 0, 1.03), mat=2)                                     # 腰带
    g.box((0.06, 0.03, 0.035), (0, 0.135, 1.03), mat=4)                                  # 腰带扣
    g.box((0.045, 0.085, 0.15), (0.225, 0.01, 0.80), mat=2)                             # 右腿的枪套
    g.box((0.03, 0.04, 0.07), (0.227, -0.02, 0.895), mat=5, rot=rx(-12))                # 手枪的握把
    g.box((0.03, 0.235, 0.03), (0.205, 0.005, 0.78), mat=2)                             # 枪套的绑腿带
    g.box((0.05, 0.11, 0.12), (-0.215, -0.03, 0.93))                                   # 左胯的回收袋
    g.box((0.055, 0.04, 0.11), (-0.165, -0.135, 1.36), mat=2)                         # 电台
    g.cyl(0.004, 0.003, 0.27 if kind == "support" else 0.14, (-0.165, -0.135, 1.55 if kind == "support" else 1.485), mat=2, segs=6)   # 天线
    if kind == "assault":
        g.box((0.26, 0.11, 0.29), (0, -0.21, 1.31))                                    # 小背包
        g.box((0.20, 0.03, 0.12), (0, -0.275, 1.27))                                    # 背包的外袋
        g.box((0.27, 0.12, 0.03), (0, -0.21, 1.445), mat=2)                             # 背包盖
        for sx in (-1, 1):
            g.box((0.055, 0.05, 0.075), (sx * 0.15, 0.135, 0.985))                      # 腰带上的手雷包
    else:
        g.box((0.31, 0.16, 0.40), (0, -0.235, 1.27))                                     # 大背包
        g.box((0.24, 0.04, 0.16), (0, -0.325, 1.17))                                    # 外袋
        g.box((0.32, 0.17, 0.035), (0, -0.235, 1.46), mat=2)                             # 背包盖
        for sx in (-1, 1):
            g.box((0.06, 0.10, 0.18), (sx * 0.185, -0.225, 1.19))                         # 侧袋
            g.box((0.02, 0.13, 0.115), (sx * 0.10, -0.235, 1.53), mat=2)                  # 捆铺盖卷的带子
        g.cyl(0.055, 0.055, 0.32, (0, -0.235, 1.53), mat=0, segs=12, axis="X")           # 铺盖卷
        g.box((0.10, 0.006, 0.03), (0, -0.316, 1.36), mat=3)                            # 背上的白十字（医疗 / 支援）
        g.box((0.03, 0.006, 0.10), (0, -0.316, 1.36), mat=3)
    # 卡宾枪：枪托抵在右胸，枪口朝前
    at = lambda y, dz=0.0, dx=0.0: (gx + dx, y, gz + dz)
    g.box((0.04, 0.10, 0.07), at(0.215, -0.012), mat=5)                                  # 枪托
    g.cyl(0.014, 0.014, 0.10, at(0.22, 0.006), mat=4, segs=8, axis="Y")                # 缓冲管
    g.box((0.05, 0.20, 0.075), at(0.34), mat=4)                                         # 机匣
    g.box((0.03, 0.20, 0.012), at(0.34, 0.043), mat=4)                                  # 顶导轨
    for k in range(8):
        g.box((0.034, 0.01, 0.006), at(0.255 + k * 0.024, 0.051), mat=4)
    g.box((0.04, 0.065, 0.012), at(0.335, 0.058), mat=5)                                # 红点瞄具
    for sz in (-1, 1):
        g.box((0.044, 0.065, 0.005), at(0.335, 0.086 + sz * 0.02), mat=5)
        g.box((0.005, 0.065, 0.045), at(0.335, 0.086, sz * 0.02), mat=5)
    g.box((0.034, 0.045, 0.10), at(0.275, -0.085), mat=5, rot=rx(14))                   # 握把
    g.box((0.008, 0.075, 0.008), at(0.33, -0.072), mat=4)                               # 扳机护圈
    g.box((0.008, 0.008, 0.03), at(0.365, -0.055), mat=4)
    g.box((0.032, 0.06, 0.16), at(0.395, -0.11), mat=4, rot=rx(-10))                    # 弹匣
    g.box((0.046, 0.25, 0.056), at(0.565, 0.002), mat=5)                                # 护木
    g.box((0.03, 0.25, 0.01), at(0.565, 0.034), mat=4)
    for sx in (-1, 1):
        for k in range(6):
            g.box((0.005, 0.022, 0.012), at(0.475 + k * 0.036, 0.004, sx * 0.0225), mat=4)   # 护木的散热孔
    g.box((0.012, 0.02, 0.034), at(0.67, 0.052), mat=4)                                 # 准星
    g.cyl(0.016, 0.016, 0.075, at(0.63, -0.004, -0.04), mat=4, segs=10, axis="Y")       # 护木左边的战术灯
    g.cyl(0.011, 0.011, 0.13, at(0.75), mat=4, segs=8, axis="Y")                        # 枪管
    g.cyl(0.016, 0.016, 0.05, at(0.82), mat=4, segs=8, axis="Y")                        # 消焰器
    gear = g.finish(bevel=0.004)
    body = join(pre + "_body", [skin, round_, gear])

    e = Part(pre + "_glow", ["M_glow"])
    e.box((0.05, 0.014, 0.014), (0, -0.147, 1.69))                                      # 头盔后面的识别灯
    for sx in (-1, 1):
        e.box((0.03, 0.03, 0.006), (sx * 0.105, 0.0, 1.514))                            # 两肩
    e.box((0.045, 0.006, 0.018), (-0.07, 0.166, 1.435))                                   # 胸口
    if kind == "assault":
        e.box((0.12, 0.006, 0.012), (0, -0.266, 1.40))                                  # 背包
    else:
        e.box((0.14, 0.006, 0.012), (0, -0.316, 1.44))
    export(f"soldier_{kind}.fbx", [body, e.finish(bevel=0.0)])


def soldiers():
    soldier("assault")
    soldier("support")


def solid(p, pts, mat=0):
    """一块多面体装甲：给一堆角点，取它们的凸包（斜面、楔形、梯形台都靠它）。共面的三角面并回一张面，倒角和高光边才干净。"""
    verts = [p.bm.verts.new(q) for q in pts]
    bmesh.ops.convex_hull(p.bm, input=verts)
    faces = list({f for v in verts if v.is_valid for f in v.link_faces})
    for f in faces:
        f.material_index = mat
    bmesh.ops.dissolve_limit(p.bm, angle_limit=math.radians(1.0), verts=[v for v in verts if v.is_valid],
                             edges=list({e for f in faces if f.is_valid for e in f.edges}))
    for v in verts:
        if v.is_valid:
            for f in v.link_faces:
                f.material_index = mat


def frustum(p, c0, half0, c1, half1, mat=0):
    """两头大小不一样的方台：一头中心 c0、半宽 (hx, hy)，另一头 c1、(hx, hy)；两头的面都平行于 XY。"""
    pts = [(c[0] + sx * h[0], c[1] + sy * h[1], c[2]) for c, h in ((c0, half0), (c1, half1)) for sx in (-1, 1) for sy in (-1, 1)]
    solid(p, pts, mat)


def strut(p, a, b, r, mat=0, segs=8):
    """从 a 到 b 的一根圆杆（液压杆、管线、支架）。"""
    a, b = Vector(a), Vector(b)
    d = b - a
    rot = Vector((0, 0, 1)).rotation_difference(d).to_matrix()
    p.cyl(r, r, d.length, (a + b) / 2, mat=mat, segs=segs, rot=rot)


def elite():
    """精英「破城者」：一台两条腿的重型攻城机甲。朝 +Y，高 3.2 m（和 NavMeshAgent 的高度一样）。
    对位（玩法代码按这些位置算命中和弹道，不能挪）：机身的命中盒 x ±0.9、y ±0.7、z 0..2.6；
      - 头灯（elite_eye，信号 eye）在正面 (0, 0.7, 2.1)：休眠暗橙、启动之后红、被瘫痪青、冲撞前白；
      - 散热口（elite_vent，信号 vent）在背后 (0, -0.8, 1.5)，1.1 宽 × 1.0 高：暴露时发橙光 = "打这里"，命中体就是这一块；
      - 机炮在右肩上，炮口在 (0.55, 1.2, 2.85)（EliteAI.CannonMuzzle）；迫击炮在左肩。
    三个物体：elite_body（装甲、骨架、武器）、elite_eye、elite_vent。腿是站定的姿势（没有骨骼，整台是平移的）。"""
    rx = lambda deg: Matrix.Rotation(math.radians(deg), 3, "X")
    ry = lambda deg: Matrix.Rotation(math.radians(deg), 3, "Y")
    p = Part("elite_body", ["M_armor", "M_frame", "M_joint", "M_hazard", "M_dark"])
    A, F, J, H, D = 0, 1, 2, 3, 4

    # ---- 腿：反关节（膝盖朝前），脚掌宽大 ----
    for sx in (-1, 1):
        cx = sx * 0.52
        frustum(p, (cx, 0.10, 0.0), (0.25, 0.42), (cx, 0.05, 0.22), (0.19, 0.30))                # 脚掌
        frustum(p, (cx, 0.05, 0.22), (0.17, 0.26), (cx, 0.03, 0.30), (0.13, 0.18), F)            # 脚背
        for k in (-1, 1):
            solid(p, [(cx + k * 0.13 + dx, y, z) for dx in (-0.07, 0.07) for y, z in ((0.50, 0.0), (0.50, 0.15), (0.70, 0.0), (0.66, 0.07))], F)   # 两只脚趾（楔形）
        solid(p, [(cx + dx, y, z) for dx in (-0.12, 0.12) for y, z in ((-0.30, 0.0), (-0.30, 0.16), (-0.46, 0.0), (-0.42, 0.08))], F)              # 脚后跟
        p.cyl(0.14, 0.14, 0.50, (cx, 0.03, 0.34), mat=J, segs=14, axis="X")                      # 踝关节
        frustum(p, (cx, 0.03, 0.34), (0.15, 0.13), (cx, 0.24, 0.88), (0.18, 0.17), F)            # 小腿（往前倾）
        solid(p, [(cx + dx, y, z) for dx in (-0.21, 0.21) for y, z in ((0.15, 0.38), (0.28, 0.42), (0.47, 0.84), (0.34, 0.86), (0.40, 0.60))])     # 小腿前面的装甲板
        p.box((0.44, 0.03, 0.07), (cx, 0.385, 0.66), mat=H, rot=rx(-25))                         # 装甲板上的警示条
        p.cyl(0.19, 0.19, 0.52, (cx, 0.24, 0.90), mat=J, segs=16, axis="X")                      # 膝关节
        p.cyl(0.10, 0.10, 0.56, (cx, 0.24, 0.90), mat=F, segs=10, axis="X")                      # 膝关节的轴盖
        solid(p, [(cx + dx, y, z) for dx in (-0.2, 0.2) for y, z in ((0.40, 0.80), (0.52, 0.92), (0.44, 1.08), (0.32, 1.04))])                     # 护膝
        frustum(p, (cx, 0.24, 0.90), (0.19, 0.19), (sx * 0.46, -0.06, 1.30), (0.22, 0.25), F)    # 大腿（往后收到胯上）
        solid(p, [(sx * 0.70 + dx, y, z) for dx in (-0.03, 0.05) for y, z in ((0.34, 0.98), (-0.20, 1.40), (-0.36, 1.18), (0.10, 0.82))])          # 大腿外侧的装甲板
        strut(p, (cx - sx * 0.10, -0.16, 0.36), (cx - sx * 0.10, -0.26, 1.16), 0.05, J)          # 腿后面的液压缸
        strut(p, (cx - sx * 0.10, -0.14, 0.24), (cx - sx * 0.10, -0.20, 0.70), 0.028, D)         # 液压杆
        strut(p, (cx + sx * 0.08, -0.18, 0.40), (sx * 0.40, -0.40, 1.24), 0.022, D, 6)           # 一根管线
        p.cyl(0.24, 0.24, 0.30, (sx * 0.50, -0.06, 1.30), mat=J, segs=16, axis="X")              # 髋关节
        p.cyl(0.13, 0.13, 0.34, (sx * 0.50, -0.06, 1.30), mat=F, segs=10, axis="X")

    # ---- 骨盆和腰 ----
    frustum(p, (0, -0.03, 1.08), (0.36, 0.34), (0, -0.03, 1.44), (0.44, 0.44), F)                # 骨盆
    solid(p, [(sx * w, y, z) for sx in (-1, 1) for w, y, z in ((0.26, 0.40, 1.42), (0.18, 0.52, 1.18), (0.12, 0.44, 0.92), (0.26, 0.30, 1.10))]) # 裆甲
    p.cyl(0.40, 0.40, 0.12, (0, -0.03, 1.50), mat=J, segs=24)                                    # 腰环（上半身在它上面转）
    p.cyl(0.44, 0.44, 0.04, (0, -0.03, 1.50), mat=F, segs=24)

    # ---- 上半身：多面体的装甲壳 ----
    hull = []
    for z, hx, y0, y1 in ((1.56, 0.56, -0.54, 0.48), (1.94, 0.66, -0.62, 0.66), (2.38, 0.58, -0.58, 0.44), (2.54, 0.46, -0.48, 0.26)):
        hull += [(sx * hx, y, z) for sx in (-1, 1) for y in (y0, y1)]
    solid(p, hull)
    for sx in (-1, 1):
        # 肩甲：外沿到命中盒的边（x = 0.9）
        solid(p, [(sx * x, y, z) for x, y, z in ((0.60, -0.40, 1.96), (0.60, 0.42, 1.96), (0.90, -0.34, 2.06), (0.90, 0.36, 2.06),
                                                  (0.88, -0.30, 2.42), (0.88, 0.30, 2.42), (0.58, -0.38, 2.56), (0.58, 0.36, 2.56))])
        p.box((0.03, 0.50, 0.07), (sx * 0.905, 0.02, 2.14), mat=H)                               # 肩甲上的警示条
        for k in (-1, 1):
            p.cyl(0.03, 0.03, 0.03, (sx * 0.895, k * 0.22, 2.32), mat=J, segs=8, axis="X")       # 铆钉
        # 手臂：短粗的上臂 + 撞锤一样的前臂
        frustum(p, (sx * 0.76, 0.02, 1.98), (0.12, 0.14), (sx * 0.77, 0.14, 1.50), (0.10, 0.11), F)
        p.cyl(0.13, 0.13, 0.26, (sx * 0.77, 0.14, 1.48), mat=J, segs=12, axis="X")               # 肘
        solid(p, [(sx * 0.77 + dx, y, z) for dx in (-0.13, 0.13) for y, z in ((0.04, 1.34), (0.06, 1.62), (0.62, 1.22), (0.60, 1.50), (0.66, 1.36))])   # 前臂的装甲套
        p.cyl(0.10, 0.10, 0.16, (sx * 0.77, 0.70, 1.345), mat=J, segs=12, axis="Y", rot=rx(-12)) # 撞锤头
        p.cyl(0.12, 0.12, 0.05, (sx * 0.77, 0.79, 1.326), mat=H, segs=12, axis="Y", rot=rx(-12))
        strut(p, (sx * 0.77, -0.02, 1.86), (sx * 0.77, 0.30, 1.60), 0.035, J)                    # 手臂的液压缸
    # 正面：上斜面上的"头"——一个缩在装甲里的观察窗，头灯在里面
    solid(p, [(sx * x, y, z) for sx in (-1, 1) for x, y, z in ((0.34, 0.52, 1.90), (0.30, 0.78, 1.98), (0.30, 0.74, 2.26), (0.34, 0.40, 2.36))])
    p.box((0.50, 0.06, 0.20), (0, 0.765, 2.10), mat=D, rot=rx(6))                                # 观察窗的凹槽（深色）
    p.box((0.62, 0.10, 0.045), (0, 0.80, 2.235), rot=rx(6))                                      # 眉檐
    p.box((0.62, 0.08, 0.04), (0, 0.80, 1.975), rot=rx(6))                                       # 下檐
    for sx in (-1, 1):
        p.box((0.05, 0.08, 0.24), (sx * 0.285, 0.795, 2.105), rot=rx(6))                         # 观察窗两侧的立柱
        p.cyl(0.045, 0.045, 0.05, (sx * 0.20, 0.80, 2.07), mat=J, segs=10, axis="Y")             # 两只辅助镜头的座
    # 胸前的撞角（"破城"）：一块前倾的铲形装甲，下沿一排齿
    solid(p, [(sx * x, y, z) for sx in (-1, 1) for x, y, z in ((0.62, 0.50, 1.86), (0.66, 0.84, 1.62), (0.64, 0.92, 1.30), (0.56, 0.60, 1.14), (0.60, 0.46, 1.50))])
    for k in range(-2, 3):
        solid(p, [(k * 0.26 + dx, y, z) for dx in (-0.08, 0.08) for y, z in ((0.70, 1.22), (0.92, 1.30), (1.04, 1.12), (0.74, 1.06))], F)    # 撞角的齿
    p.box((1.30, 0.03, 0.08), (0, 0.80, 1.69), mat=H, rot=rx(35))                                # 撞角上沿的警示条
    for sx in (-1, 1):
        p.box((0.05, 0.10, 0.16), (sx * 0.40, 0.88, 1.46), mat=F, rot=rx(15))                    # 拖钩座
        strut(p, (sx * 0.34, 0.90, 1.52), (sx * 0.46, 0.90, 1.52), 0.022, J, 6)
        for k in range(3):
            p.cyl(0.028, 0.028, 0.025, (sx * (0.20 + k * 0.17), 0.60, 1.83), mat=J, segs=8, axis="Y", rot=rx(35))   # 铆钉
    # 侧面：检修盖、把手、散热格栅
    for sx in (-1, 1):
        p.box((0.03, 0.40, 0.26), (sx * 0.655, 0.10, 1.76), mat=F, rot=ry(sx * -14))             # 检修盖
        strut(p, (sx * 0.69, -0.02, 1.84), (sx * 0.69, 0.22, 1.84), 0.014, J, 6)                 # 把手
        for k in range(4):
            p.box((0.03, 0.26, 0.022), (sx * 0.63, -0.34, 1.66 + k * 0.05), mat=D, rot=ry(sx * -14))   # 侧面的小格栅
    # 顶上：舱盖、烟幕发射器、天线、吊环
    p.cyl(0.19, 0.19, 0.05, (-0.02, -0.14, 2.565), mat=F, segs=18)                               # 舱盖
    p.cyl(0.14, 0.14, 0.03, (-0.02, -0.14, 2.60), mat=J, segs=18)
    p.box((0.10, 0.04, 0.03), (-0.02, 0.02, 2.60), mat=J)                                        # 舱盖的铰链
    for k in range(3):
        p.cyl(0.035, 0.035, 0.16, (-0.20 + k * 0.09, 0.20, 2.62), mat=J, segs=8, rot=rx(-35))    # 烟幕发射器
    strut(p, (-0.36, -0.42, 2.54), (-0.38, -0.46, 3.18), 0.008, D, 5)                            # 天线
    p.cyl(0.03, 0.03, 0.06, (-0.36, -0.42, 2.57), mat=J, segs=8)
    for sx in (-1, 1):
        p.box((0.03, 0.10, 0.07), (sx * 0.38, -0.40, 2.585), mat=F)                              # 吊环座

    # ---- 机炮（右肩上）：三管转管炮，炮口在 y = 1.2 ----
    cx, cz = 0.55, 2.85
    p.cyl(0.16, 0.16, 0.14, (cx, -0.05, 2.60), mat=J, segs=16)                                   # 炮座
    p.box((0.36, 0.46, 0.08), (cx, -0.05, 2.69), mat=F)                                          # 摇架
    for sx in (-1, 1):
        p.box((0.04, 0.26, 0.20), (cx + sx * 0.19, -0.05, 2.80), mat=F)                          # 耳轴板
        p.cyl(0.05, 0.05, 0.06, (cx + sx * 0.21, -0.05, 2.85), mat=J, segs=10, axis="X")
    p.box((0.30, 0.66, 0.28), (cx, -0.16, cz))                                                   # 机匣
    p.box((0.32, 0.20, 0.30), (cx, -0.40, cz), mat=F)                                            # 机匣尾
    p.box((0.22, 0.30, 0.03), (cx, -0.12, cz + 0.155), mat=F)                                    # 顶盖
    p.cyl(0.18, 0.18, 0.18, (cx - 0.25, -0.22, cz - 0.02), mat=F, segs=16, axis="X")             # 弹鼓
    p.cyl(0.10, 0.10, 0.20, (cx - 0.25, -0.22, cz - 0.02), mat=J, segs=10, axis="X")
    p.box((0.12, 0.14, 0.10), (cx - 0.16, -0.02, cz - 0.02), mat=D)                              # 供弹槽
    p.cyl(0.12, 0.12, 0.34, (cx, 0.34, cz), mat=F, segs=14, axis="Y")                            # 炮管护套
    for k in range(5):
        p.cyl(0.128, 0.128, 0.022, (cx, 0.21 + k * 0.065, cz), mat=J, segs=14, axis="Y")         # 护套上的散热环
    for k in range(3):
        a = k * 2 * math.pi / 3 + math.pi / 2
        p.cyl(0.036, 0.036, 0.68, (cx + 0.062 * math.cos(a), 0.84, cz + 0.062 * math.sin(a)), mat=J, segs=10, axis="Y")   # 三根炮管
    p.cyl(0.105, 0.105, 0.05, (cx, 0.74, cz), mat=F, segs=14, axis="Y")                          # 炮管箍
    p.cyl(0.11, 0.11, 0.07, (cx, 1.145, cz), mat=F, segs=14, axis="Y")                           # 炮口箍
    p.box((0.05, 0.16, 0.05), (cx + 0.17, 0.10, cz + 0.10), mat=D)                               # 瞄准镜
    p.cyl(0.03, 0.03, 0.02, (cx + 0.17, 0.19, cz + 0.10), mat=J, segs=8, axis="Y")

    # ---- 迫击炮（左肩上）：炮管朝前上方 ----
    mx = -0.52
    p.box((0.40, 0.50, 0.07), (mx, -0.20, 2.60), mat=F)                                          # 座板
    p.cyl(0.10, 0.10, 0.12, (mx, -0.30, 2.67), mat=J, segs=12)                                   # 球座
    tilt = rx(-20)
    base = Vector((mx, -0.30, 2.70))
    up = tilt @ Vector((0, 0, 1))
    p.cyl(0.115, 0.115, 0.50, base + up * 0.25, mat=A, segs=16, rot=tilt)                        # 炮管
    p.cyl(0.128, 0.128, 0.05, base + up * 0.475, mat=F, segs=16, rot=tilt)                       # 炮口箍
    p.cyl(0.128, 0.128, 0.04, base + up * 0.12, mat=F, segs=16, rot=tilt)
    p.cyl(0.092, 0.092, 0.02, base + up * 0.495, mat=D, segs=16, rot=tilt)                       # 炮膛（黑的）
    for sx in (-1, 1):
        strut(p, base + up * 0.36 + Vector((sx * 0.10, 0.02, 0)), (mx + sx * 0.17, 0.02, 2.63), 0.016, J, 6)   # 两脚架
    for k in range(2):
        p.cyl(0.05, 0.05, 0.20, (mx - 0.10 + k * 0.13, -0.40, 2.74), mat=H, segs=10)             # 备用的迫击炮弹
        p.cyl(0.05, 0.012, 0.07, (mx - 0.10 + k * 0.13, -0.40, 2.875), mat=J, segs=10)

    # ---- 背后：散热口的框和百叶、排气管、弹药箱 ----
    for z in (0.975, 2.025):
        p.box((1.24, 0.34, 0.07), (0, -0.78, z), mat=F)                                          # 散热口的上下框
    for sx in (-1, 1):
        p.box((0.07, 0.34, 1.12), (sx * 0.585, -0.78, 1.5), mat=F)                               # 左右框
        solid(p, [(sx * x, y, z) for x, y, z in ((0.62, -0.60, 1.0), (0.62, -0.60, 2.0), (0.62, -0.92, 1.1), (0.62, -0.92, 1.9),
                                                  (0.70, -0.60, 1.05), (0.70, -0.60, 1.95))])   # 框两边的加强筋
        p.cyl(0.075, 0.075, 0.46, (sx * 0.34, -0.52, 2.74), mat=F, segs=12, rot=rx(8))           # 排气管
        p.cyl(0.085, 0.085, 0.06, (sx * 0.34, -0.553, 2.975), mat=J, segs=12, rot=rx(8))
        p.cyl(0.06, 0.06, 0.02, (sx * 0.34, -0.556, 3.0), mat=D, segs=12, rot=rx(8))             # 排气管口（黑的）
        p.box((0.20, 0.20, 0.30), (sx * 0.46, -0.50, 1.28), mat=A)                               # 腰后的弹药箱
        p.box((0.21, 0.21, 0.03), (sx * 0.46, -0.50, 1.44), mat=F)
        strut(p, (sx * 0.30, -0.60, 2.04), (sx * 0.34, -0.50, 2.52), 0.03, D, 6)                 # 散热口通到排气管的管子
    for k in range(8):
        p.box((1.10, 0.11, 0.022), (0, -0.90, 1.06 + k * 0.126), mat=F, rot=rx(-32))             # 百叶（缝里透出散热芯的光）
    p.box((0.05, 0.05, 1.0), (0, -0.925, 1.5), mat=F)                                            # 百叶中间的立柱
    body = p.finish(bevel=0.008)

    eye = Part("elite_eye", ["M_eye"])
    ball(eye, (0.16, 0.07, 0.085), (0, 0.775, 2.105), u=20, v=10)                                # 主镜头（一道横着的光）
    for sx in (-1, 1):
        ball(eye, (0.036, 0.03, 0.036), (sx * 0.20, 0.825, 2.07), u=10, v=7)                     # 两只辅助镜头
    vent = Part("elite_vent", ["M_vent"])
    vent.box((1.08, 0.05, 0.98), (0, -0.74, 1.5))                                                # 散热芯
    for k in range(9):
        vent.box((0.03, 0.10, 0.96), (-0.48 + k * 0.12, -0.80, 1.5))                             # 散热片
    export("elite.fbx", [body, eye.finish(bevel=0.0, sharp_deg=80), vent.finish(bevel=0.0)])


# ---------------------------------------------------------------- 第三批场景件（2026-11-25，用户："扩增地图建筑，丰富游戏场景"）
# 载具和成套的场站设备。都是实心的碰撞盒，所以外形也做成"看不穿"的：车底有油箱和侧裙、岗楼是实心的塔身、水泥管的管口堵着。

def wheel(p, x, y, r=0.5, w=0.32, mat_tire=0, mat_hub=1):
    p.cyl(r, r, w, (x, y, r), mat=mat_tire, segs=16, axis="X")
    p.cyl(r * 0.48, r * 0.48, w + 0.03, (x, y, r), mat=mat_hub, segs=10, axis="X")


def truck_front(name):
    """卡车的车头和底盘（两种车共用）。碰撞盒 2.6 × 3.0 × 7.4，车头朝 +Y。材质：M_cab 车头的漆、M_paint 货厢 / 罐体的漆、M_steel、M_tire、M_glass。"""
    p = Part(name, ["M_cab", "M_paint", "M_steel", "M_tire", "M_glass"])
    C, P, S, T, G = 0, 1, 2, 3, 4
    p.box((0.95, 6.9, 0.24), (0, -0.15, 0.78), mat=S)                                   # 大梁
    for sx in (-1, 1):
        wheel(p, sx * 1.1, 2.5, mat_tire=T, mat_hub=S)                                  # 前轮
        for y in (-1.75, -2.95):
            wheel(p, sx * 1.02, y, w=0.5, mat_tire=T, mat_hub=S)                        # 后轮（双胎）
        p.box((0.5, 1.5, 0.6), (sx * 1.0, 0.5, 0.6), mat=S)                             # 油箱 / 工具箱（把车底填上）
        p.box((0.05, 2.5, 0.5), (sx * 1.255, 0.4, 0.55), mat=S)                         # 侧防护
        p.box((0.56, 2.3, 0.05), (sx * 1.0, -2.35, 1.07), mat=S)                        # 后轮的挡泥板
        p.box((0.5, 0.04, 0.5), (sx * 1.02, -3.62, 0.5), mat=T)                         # 挡泥皮
    p.box((2.5, 0.22, 0.32), (0, 3.56, 0.62), mat=S)                                    # 前保险杠
    p.box((2.4, 0.12, 0.2), (0, -3.62, 0.62), mat=S)                                    # 后防撞梁
    p.box((2.0, 0.5, 0.5), (0, -3.2, 0.62), mat=S)                                      # 尾部的横梁箱（把车尾底下填上）
    # 平头的驾驶室
    solid(p, [(sx * x, y, z) for sx in (-1, 1) for x, y, z in ((1.22, 1.75, 0.95), (1.22, 3.66, 0.95), (1.22, 3.66, 1.9), (1.16, 3.5, 2.78), (1.16, 1.75, 2.78))], C)
    p.box((2.1, 0.03, 0.78), (0, 3.588, 2.34), mat=G, rot=Matrix.Rotation(math.radians(10.3), 3, "X"))   # 风挡
    p.box((1.7, 0.05, 0.55), (0, 3.67, 1.4), mat=S)                                     # 进气格栅
    for k in range(4):
        p.box((1.6, 0.07, 0.03), (0, 3.66, 1.2 + k * 0.13), mat=C)
    for sx in (-1, 1):
        p.box((0.32, 0.06, 0.2), (sx * 0.95, 3.665, 1.08), mat=G)                        # 大灯
        p.box((0.03, 1.0, 0.62), (sx * 1.205, 2.75, 2.28), mat=G)                       # 侧窗
        p.box((0.03, 1.2, 0.03), (sx * 1.23, 2.7, 1.9), mat=S)                          # 门缝
        p.box((0.05, 0.1, 0.34), (sx * 1.25, 3.52, 2.25), mat=S)                        # 后视镜
        p.box((0.3, 0.7, 0.06), (sx * 1.05, 2.55, 0.92), mat=S)                         # 踏板
    solid(p, [(sx * 1.1, y, z) for sx in (-1, 1) for y, z in ((1.8, 2.78), (3.3, 2.78), (1.8, 2.97))], C)   # 导流罩
    p.cyl(0.07, 0.07, 1.55, (1.02, 1.6, 2.15), mat=S, segs=10)                          # 排气管
    p.box((2.3, 0.1, 1.7), (0, 1.62, 1.85), mat=S)                                      # 驾驶室后面的护架
    return p, (C, P, S, T, G)


def truck():
    """两种卡车（一个 fbx 两个物体）：truck_box 厢式货车、truck_tank 油罐车。"""
    p, (C, P, S, T, G) = truck_front("truck_box")
    p.box((2.52, 4.95, 2.05), (0, -1.15, 1.93), mat=P)                                  # 货厢
    for k in range(7):
        for sx in (-1, 1):
            p.box((0.03, 0.06, 1.95), (sx * 1.27, -3.45 + k * 0.78, 1.93), mat=P)       # 厢板的立筋
    p.box((2.56, 4.99, 0.1), (0, -1.15, 0.94), mat=S)                                   # 下边梁
    p.box((2.56, 4.99, 0.06), (0, -1.15, 2.94), mat=S)                                  # 上边梁
    for sx in (-1, 1):
        p.box((0.02, 0.03, 1.9), (sx * 0.3, -3.64, 1.93), mat=S)                        # 后门的锁杆
        p.box((0.12, 0.04, 0.06), (sx * 0.3, -3.645, 1.4), mat=S)
    p.box((0.02, 0.02, 1.95), (0, -3.635, 1.93), mat=S)                                 # 门缝
    box = p.finish(bevel=0.012)

    q, (C, P, S, T, G) = truck_front("truck_tank")
    q.cyl(1.06, 1.06, 4.5, (0, -1.15, 1.9), mat=P, segs=24, axis="Y")                   # 罐体
    for y in (-3.4, 1.1):
        ball(q, (1.06, 0.22, 1.06), (0, y, 1.9), mat=P, u=24, v=8)                     # 两头的封头
    for y in (-2.9, -1.2, 0.5):
        q.cyl(1.085, 1.085, 0.08, (0, y, 1.9), mat=S, segs=24, axis="Y")               # 加强圈
        q.box((2.0, 0.3, 0.2), (0, y, 0.98), mat=S)                                     # 鞍座
    for y in (-2.1, -0.3):
        q.cyl(0.26, 0.26, 0.08, (0, y, 2.955), mat=S, segs=12)                            # 人孔盖
    q.box((0.5, 4.2, 0.03), (0, -1.15, 2.945), mat=S)                                     # 罐顶的走道
    q.box((0.04, 0.04, 1.9), (0.5, -3.66, 1.9), mat=S)                                  # 尾部的爬梯
    q.box((0.04, 0.04, 1.9), (0.1, -3.66, 1.9), mat=S)
    for k in range(6):
        q.box((0.4, 0.03, 0.03), (0.3, -3.66, 1.1 + k * 0.32), mat=S)
    for sx in (-1, 1):
        q.box((0.3, 3.6, 0.3), (sx * 1.1, -1.5, 1.2), mat=S)                            # 两侧的管箱
    tank = q.finish(bevel=0.012, sharp_deg=50)
    tank.location = (4.0, 0, 0)                                                         # 摊开摆：ArtKit 拿一件的时候会归到原点
    export("truck.fbx", [box, tank])


def forklift():
    """叉车。碰撞盒 1.4 × 2.2 × 3.3，叉子朝 +Y。"""
    p = Part("forklift", ["M_paint", "M_steel", "M_tire"])
    for sx in (-1, 1):
        p.cyl(0.3, 0.3, 0.24, (sx * 0.52, 0.55, 0.3), mat=2, segs=14, axis="X")         # 前轮
        p.cyl(0.24, 0.24, 0.2, (sx * 0.5, -0.75, 0.24), mat=2, segs=14, axis="X")       # 后轮
        p.box((0.05, 0.06, 1.25), (sx * 0.55, -0.62, 1.53), mat=1, rot=Matrix.Rotation(math.radians(8), 3, "X"))    # 护顶架的后柱
        p.box((0.05, 0.06, 1.3), (sx * 0.55, 0.42, 1.5), mat=1, rot=Matrix.Rotation(math.radians(-6), 3, "X"))     # 前柱
        p.box((0.07, 0.1, 2.0), (sx * 0.34, 0.93, 1.1), mat=1)                          # 门架
        p.box((0.1, 0.9, 0.045), (sx * 0.26, 1.425, 0.07), mat=1)                       # 叉子
        p.box((0.1, 0.05, 0.5), (sx * 0.26, 1.0, 0.3), mat=1)
    solid(p, [(sx * x, y, z) for sx in (-1, 1) for x, y, z in ((0.62, -1.35, 0.35), (0.62, -1.35, 1.0), (0.62, -0.5, 1.12), (0.62, -0.5, 0.2), (0.5, -1.38, 0.5))])   # 配重
    p.box((1.2, 1.25, 0.6), (0, 0.1, 0.55))                                             # 车身
    p.box((0.9, 0.5, 0.3), (0, -0.25, 1.0))                                             # 座椅下的机罩
    p.box((0.5, 0.5, 0.12), (0, -0.25, 1.2), mat=2)                                     # 座垫
    p.box((0.5, 0.1, 0.5), (0, -0.52, 1.45), mat=2)                                     # 靠背
    p.cyl(0.03, 0.03, 0.5, (0, 0.3, 1.1), mat=1, segs=8, rot=Matrix.Rotation(math.radians(-30), 3, "X"))    # 方向柱
    p.cyl(0.17, 0.17, 0.03, (0, 0.42, 1.32), mat=2, segs=14, rot=Matrix.Rotation(math.radians(-30), 3, "X"))  # 方向盘
    p.box((1.2, 1.2, 0.05), (0, -0.1, 2.14), mat=1)                                     # 护顶
    for k in range(4):
        p.box((1.1, 0.03, 0.03), (0, -0.5 + k * 0.3, 2.175), mat=1)
    p.box((0.75, 0.06, 0.06), (0, 0.93, 2.1), mat=1)                                    # 门架的横梁
    p.box((0.75, 0.06, 0.06), (0, 0.93, 0.6), mat=1)
    p.box((0.9, 0.04, 0.7), (0, 1.0, 0.75), mat=1)                                      # 货叉架
    p.cyl(0.04, 0.04, 1.5, (0, 0.9, 0.95), mat=1, segs=8)                               # 起升油缸
    p.box((0.2, 0.08, 0.12), (0.4, -1.4, 0.75), mat=2)                                  # 尾灯
    bmesh.ops.translate(p.bm, vec=Vector((0, -0.2475, 0)), verts=p.bm.verts[:])         # 前后居中
    export("forklift.fbx", [p.finish(bevel=0.008)])


def guard_tower():
    """岗楼。碰撞盒 2.6 × 6.0 × 2.6：实心的混凝土塔身 + 顶上的岗亭（一圈窗）+ 探照灯和天线。门和梯子在 +Y 面。"""
    p = Part("guard_tower", ["M_concrete", "M_paint", "M_steel", "M_glass"])
    frustum(p, (0, 0, 0.0), (1.2, 1.2), (0, 0, 0.5), (1.1, 1.1))                        # 基座
    frustum(p, (0, 0, 0.5), (1.05, 1.05), (0, 0, 3.3), (0.95, 0.95))                    # 塔身
    p.box((0.9, 0.06, 1.95), (0, 1.03, 1.5), mat=2)                                     # 铁门
    p.box((0.06, 0.04, 0.2), (0.3, 1.07, 1.45), mat=1)
    for sx in (-1, 1):
        p.box((0.04, 0.04, 2.6), (-0.75 + sx * 0.2, 1.06, 2.0), mat=2)                  # 爬梯
    for k in range(8):
        p.box((0.4, 0.03, 0.03), (-0.75, 1.06, 0.85 + k * 0.32), mat=2)
    p.box((2.56, 2.56, 0.16), (0, 0, 3.38), mat=0)                                      # 岗亭的楼板
    p.box((2.4, 2.4, 0.75), (0, 0, 3.83), mat=1)                                        # 窗下墙
    p.box((2.3, 2.3, 0.8), (0, 0, 4.6), mat=3)                                          # 窗（一圈深色玻璃）
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((0.14, 0.14, 0.82), (sx * 1.13, sy * 1.13, 4.6), mat=1)               # 窗角的立柱
    p.box((0.08, 2.4, 0.84), (0, 0, 4.6), mat=1)                                        # 中梃
    p.box((2.4, 0.08, 0.84), (0, 0, 4.6), mat=1)
    solid(p, [(sx * 1.29, sy * 1.29, 5.02) for sx in (-1, 1) for sy in (-1, 1)] + [(sx * 1.0, sy * 1.0, 5.3) for sx in (-1, 1) for sy in (-1, 1)], 2)   # 屋顶
    p.cyl(0.2, 0.24, 0.3, (0.6, 0.8, 5.5), mat=2, segs=12, axis="Y")                    # 探照灯
    p.box((0.08, 0.08, 0.2), (0.6, 0.8, 5.33), mat=2)
    p.cyl(0.015, 0.01, 0.65, (-0.8, -0.8, 5.63), mat=2, segs=5)                         # 天线
    for sx in (-1, 1):
        p.box((0.05, 2.56, 0.05), (sx * 1.255, 0, 3.55), mat=2)                         # 楼板边的护栏
    export("guard_tower.fbx", [p.finish(bevel=0.012)])


def silo():
    """筒仓。碰撞盒 2.6 × 7.0 × 3.0（筒身半径 1.22，梯子在 -Y 一侧，到 -1.5）：落地的波纹筒身、锥顶、爬梯（带护笼）、检修门、顶上的呼吸阀和栏杆。"""
    p = Part("silo", ["M_paint", "M_steel", "M_concrete"])
    p.cyl(1.28, 1.28, 0.25, (0, 0, 0.125), mat=2, segs=24)                                # 基础
    p.cyl(1.22, 1.22, 5.85, (0, 0, 0.25 + 2.925), segs=28)                              # 筒身
    for k in range(7):
        p.cyl(1.245, 1.245, 0.07, (0, 0, 0.5 + k * 0.9), mat=1, segs=28)                # 箍
    p.cyl(1.22, 0.25, 0.7, (0, 0, 6.45), segs=28)                                       # 锥顶
    p.cyl(0.2, 0.2, 0.2, (0, 0, 6.88), mat=1, segs=10)                                  # 呼吸阀
    p.box((0.8, 0.06, 1.5), (0, 1.235, 1.1), mat=1)                                      # 检修门
    for sx in (-1, 1):
        p.box((0.04, 0.04, 5.6), (sx * 0.2, -1.27, 3.2), mat=1)                   # 爬梯
    for k in range(17):
        p.box((0.4, 0.03, 0.03), (0, -1.27, 0.55 + k * 0.32), mat=1)
    for k in range(5):
        p.box((0.5, 0.2, 0.03), (0, -1.39, 2.4 + k * 0.8), mat=1)                      # 护笼的圈（简化成一块薄板）
    p.cyl(0.07, 0.07, 5.0, (-1.05, 0.72, 3.0), mat=1, segs=8)                            # 进料管
    for k in range(12):
        a = k * math.pi / 6
        p.box((0.03, 0.03, 0.5), (1.18 * math.cos(a), 1.18 * math.sin(a), 6.33), mat=1)   # 顶上的栏杆柱
    p.cyl(1.2, 1.2, 0.03, (0, 0, 6.57), mat=1, segs=28)                               # 栏杆（一圈薄片）
    export("silo.fbx", [p.finish(bevel=0.01, sharp_deg=45)])


def pipe_stack():
    """一垛水泥管（下面两根、上面一根）。碰撞盒 2.3 × 2.2 × 3.2。管口里面堵着深色的端板：碰撞是实心的，不能让人以为打得穿。"""
    p = Part("pipe_stack", ["M_concrete", "M_dark", "M_wood"])
    R, L = 0.55, 3.14
    for x, z in ((-0.57, R + 0.1), (0.57, R + 0.1), (0.0, R + 1.04)):
        p.cyl(R, R, L, (x, 0, z), segs=20, axis="Y")
        for sy in (-1, 1):
            p.cyl(R + 0.03, R + 0.03, 0.14, (x, sy * (L / 2 - 0.07), z), segs=20, axis="Y")     # 承口
            p.cyl(R - 0.09, R - 0.09, 0.02, (x, sy * (L / 2 + 0.002), z), mat=1, segs=20, axis="Y")   # 管口（深色）
    for y in (-0.9, 0.9):
        p.box((2.2, 0.14, 0.1), (0, y, 0.05), mat=2)                                    # 垫木
        for sx in (-1, 1):
            solid(p, [(sx * x, y + dy, z) for dy in (-0.07, 0.07) for x, z in ((1.0, 0.1), (1.14, 0.1), (1.14, 0.34))], 2)   # 楔子
    export("pipe_stack.fbx", [p.finish(bevel=0.01, sharp_deg=45)])


def fuel_station():
    """加油棚的两样（一个 fbx 两个物体）：canopy_post 棚柱（0.4 × 3.6 × 0.4）、fuel_pump 加油机（1.0 × 1.7 × 0.5，正面朝 ±Y）。"""
    p = Part("canopy_post", ["M_paint", "M_steel", "M_concrete"])
    p.box((0.4, 0.4, 0.45), (0, 0, 0.225), mat=2)                                       # 混凝土墩
    p.box((0.24, 0.24, 3.0), (0, 0, 0.45 + 1.5))                                        # 方钢柱
    p.box((0.38, 0.38, 0.14), (0, 0, 3.52), mat=1)                                      # 柱头
    for sx in (-1, 1):
        solid(p, [(sx * x, dy, z) for dy in (-0.03, 0.03) for x, z in ((0.12, 3.0), (0.19, 3.45), (0.12, 3.45))], 1)   # 牛腿
    post = p.finish(bevel=0.008)
    q = Part("fuel_pump", ["M_paint", "M_steel", "M_glass"])
    q.box((0.88, 0.48, 0.12), (0, 0, 0.06), mat=1)                                      # 底座
    q.box((0.8, 0.42, 1.15), (0, 0, 0.12 + 0.575))                                      # 机身
    q.box((0.86, 0.46, 0.4), (0, 0, 1.47), mat=1)                                       # 机头
    for sy in (-1, 1):
        q.box((0.6, 0.02, 0.26), (0, sy * 0.235, 1.47), mat=2)                          # 显示屏
        q.box((0.5, 0.02, 0.5), (0, sy * 0.215, 0.75), mat=1)                           # 面板
    for sx in (-1, 1):
        q.box((0.06, 0.12, 0.3), (sx * 0.45, 0, 1.0), mat=1)                            # 油枪座
        strut(q, (sx * 0.45, 0, 1.2), (sx * 0.44, 0.1, 0.35), 0.02, 1, 6)               # 油管
    pump = q.finish(bevel=0.008)
    pump.location = (2.0, 0, 0)
    export("fuel_station.fbx", [post, pump])


# ---------------------------------------------------------------- 第四批（2026-11-25，用户："增加环境建筑，加一些类似的asset美化建筑"）
# 新的地标（水塔、门卫亭、管廊、垃圾箱、电缆盘）+ 给现有建筑的墙和屋顶挂上东西（卷帘门、落水管、配电箱、通风口、空调、灯、牌子、电缆桥架、屋顶机组）。

def water_tower():
    """水塔。碰撞盒 3.2 × 9 × 3.2：往上收的混凝土筒身 + 顶上的钢水柜 + 锥顶；铁门和爬梯在 +Y 面。"""
    p = Part("water_tower", ["M_concrete", "M_paint", "M_steel"])
    p.cyl(1.3, 1.3, 0.3, (0, 0, 0.15), segs=20)                                         # 基础
    p.cyl(1.02, 0.86, 5.3, (0, 0, 2.95), segs=20)                                       # 筒身
    p.box((0.8, 0.1, 1.9), (0, 0.97, 1.25), mat=2)                                      # 铁门
    for sx in (-1, 1):
        p.box((0.04, 0.04, 3.4), (0.7 + sx * 0.2, 0.74, 3.9), mat=2)                    # 爬梯
    for k in range(10):
        p.box((0.4, 0.03, 0.03), (0.7, 0.74, 2.4 + k * 0.33), mat=2)
    p.cyl(1.6, 1.6, 0.06, (0, 0, 5.63), mat=2, segs=24)                                 # 检修平台
    p.cyl(1.15, 1.55, 0.7, (0, 0, 6.0), mat=1, segs=24)                                 # 水柜的锥底
    p.cyl(1.55, 1.55, 2.0, (0, 0, 7.35), mat=1, segs=24)                                # 水柜
    for z in (6.45, 7.35, 8.25):
        p.cyl(1.575, 1.575, 0.07, (0, 0, z), mat=2, segs=24)                            # 箍
    p.cyl(1.55, 0.2, 0.5, (0, 0, 8.6), mat=1, segs=24)                                  # 锥顶
    p.cyl(0.12, 0.12, 0.12, (0, 0, 8.9), mat=2, segs=8)
    for k in range(12):
        a = k * math.pi / 6
        p.box((0.03, 0.03, 0.55), (1.56 * math.cos(a), 1.56 * math.sin(a), 5.93), mat=2)   # 平台的栏杆
    export("water_tower.fbx", [p.finish(bevel=0.01, sharp_deg=45)])


def kiosk():
    """门卫亭。碰撞盒 2.4 × 2.7 × 2.4：墩座、一圈窗、出檐的平顶；门在 +Y 面。"""
    p = Part("kiosk", ["M_paint", "M_steel", "M_glass", "M_concrete"])
    p.box((2.36, 2.36, 0.2), (0, 0, 0.1), mat=3)                                        # 墩座
    p.box((2.1, 2.1, 0.9), (0, 0, 0.65))                                                # 窗下墙
    p.box((2.0, 2.0, 1.0), (0, 0, 1.6), mat=2)                                          # 一圈窗
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((0.14, 0.14, 1.0), (sx * 0.98, sy * 0.98, 1.6))                       # 角柱
    p.box((0.06, 2.04, 1.0), (0, 0, 1.6))                                               # 中梃
    p.box((2.04, 0.06, 1.0), (0, 0, 1.6))
    p.box((2.1, 2.1, 0.3), (0, 0, 2.25))                                                # 窗上墙
    p.box((2.38, 2.38, 0.1), (0, 0, 2.45), mat=1)                                       # 屋顶
    p.box((0.8, 0.06, 1.9), (0.45, 1.06, 1.15), mat=1)                                  # 门
    p.box((0.06, 0.04, 0.14), (0.15, 1.1, 1.15), mat=3)                                 # 门把手
    p.box((0.5, 0.32, 0.18), (-0.6, 0.2, 2.59), mat=1)                                  # 屋顶上的空调
    p.box((2.36, 0.12, 0.06), (0, -1.12, 0.95), mat=1)                                  # 窗台
    export("kiosk.fbx", [p.finish(bevel=0.01)])


def pipe_rack():
    """管廊的一跨（架在柱子上，底面离地 3.3 m）。碰撞盒 1.4 × 0.6 × 6：两根纵梁 + 横撑 + 三根管子。原点在底面中心。"""
    p = Part("pipe_rack", ["M_steel", "M_paint"])
    for sx in (-1, 1):
        p.box((0.12, 5.96, 0.2), (sx * 0.62, 0, 0.1))                                   # 纵梁
    for k in range(5):
        p.box((1.3, 0.1, 0.08), (0, -2.6 + k * 1.3, 0.24))                              # 横撑
    p.cyl(0.14, 0.14, 5.96, (-0.36, 0, 0.43), mat=1, segs=12, axis="Y")                 # 三根管子
    p.cyl(0.11, 0.11, 5.96, (0.0, 0, 0.4), mat=1, segs=12, axis="Y")
    p.cyl(0.08, 0.08, 5.96, (0.32, 0, 0.37), segs=10, axis="Y")
    for y in (-2.0, 0.0, 2.0):
        p.cyl(0.158, 0.158, 0.05, (-0.36, y, 0.43), segs=12, axis="Y")                  # 法兰
        p.cyl(0.128, 0.128, 0.05, (0.0, y + 0.6, 0.4), segs=12, axis="Y")
    export("pipe_rack.fbx", [p.finish(bevel=0.006, sharp_deg=45)])


def dumpster():
    """垃圾箱。碰撞盒 1.1 × 1.35 × 1.9（长边沿 +Y）：下窄上宽的斗、两片盖、叉车口、四只小轮。"""
    p = Part("dumpster", ["M_paint", "M_steel", "M_dark"])
    solid(p, [(sx * x, sy * y, z) for sx in (-1, 1) for sy in (-1, 1) for x, y, z in ((0.44, 0.84, 0.18), (0.53, 0.9, 1.12))])   # 斗
    p.box((1.1, 1.86, 0.05), (0, 0, 1.145), mat=1)                                      # 口沿
    p.box((1.06, 0.92, 0.04), (0, -0.465, 1.2), mat=2, rot=Matrix.Rotation(math.radians(5), 3, "X"))    # 盖
    p.box((1.06, 0.92, 0.04), (0, 0.465, 1.2), mat=2, rot=Matrix.Rotation(math.radians(-5), 3, "X"))
    p.cyl(0.03, 0.03, 1.08, (0, 0, 1.25), mat=1, segs=6, axis="X")                      # 盖的铰轴
    for sy in (-1, 1):
        p.box((0.9, 0.06, 0.12), (0, sy * 0.915, 0.75), mat=1)                          # 叉车口
        for sx in (-1, 1):
            p.cyl(0.09, 0.09, 0.06, (sx * 0.4, sy * 0.68, 0.09), mat=2, segs=10, axis="X")   # 小轮
            p.box((0.06, 0.1, 0.1), (sx * 0.4, sy * 0.68, 0.16), mat=1)
    for sx in (-1, 1):
        p.box((0.03, 1.5, 0.06), (sx * 0.535, 0, 0.7), mat=1)                           # 侧面的加强筋
    export("dumpster.fbx", [p.finish(bevel=0.012)])


def cable_reel():
    """电缆盘（立着）。碰撞盒 1.1 × 1.8 × 1.8：两片木盘 + 缠着黑电缆的筒 + 垫的楔子。"""
    p = Part("cable_reel", ["M_wood", "M_dark", "M_steel"])
    for sx in (-1, 1):
        p.cyl(0.9, 0.9, 0.08, (sx * 0.5, 0, 0.9), segs=24, axis="X")                    # 木盘
        p.cyl(0.15, 0.15, 0.1, (sx * 0.5, 0, 0.9), mat=2, segs=10, axis="X")            # 轴套
        for k in range(6):
            a = k * math.pi / 3
            p.cyl(0.03, 0.03, 0.1, (sx * 0.5, 0.55 * math.cos(a), 0.9 + 0.55 * math.sin(a)), mat=2, segs=6, axis="X")   # 螺栓
        for sy in (-1, 1):
            solid(p, [(sx * 0.5 + dx, sy * y, z) for dx in (-0.1, 0.04) for y, z in ((0.3, 0.0), (0.62, 0.0), (0.62, 0.2))])   # 楔子
    p.cyl(0.62, 0.62, 0.92, (0, 0, 0.9), mat=1, segs=24, axis="X")                      # 电缆
    export("cable_reel.fbx", [p.finish(bevel=0.008, sharp_deg=45)])


def level_obstacles():
    """从 Assets/Data/LevelConfig.asset 读出所有障碍物（给下面的 dressing 用）。"""
    import io
    import re
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    text = io.open(os.path.join(root, "Assets", "Data", "LevelConfig.asset"), encoding="utf-8").read()
    sec = re.search(r"\n  obstacles:(.*?)(?=\n  \w+:|\Z)", text, re.S).group(1)
    out = []
    for m in re.finditer(r"- label: ?(\S*)\n\s+kind: (\d)\n\s+position: \{x: ([-\d.e]+), y: ([-\d.e]+), z: ([-\d.e]+)\}\n\s+size: \{x: ([-\d.e]+), y: ([-\d.e]+), z: ([-\d.e]+)\}\n\s+yaw: ([-\d.e]+)", sec):
        v = [float(m.group(i)) for i in range(3, 10)]
        out.append({"label": m.group(1), "kind": int(m.group(2)), "x": v[0], "y": v[1], "z": v[2], "sx": v[3], "sy": v[4], "sz": v[5], "yaw": v[6]})
    return out


class Face:
    """一面墙的一个面。u = 沿墙走多远（墙的中点是 0），d = 离墙面多远，h = 离地多高。挂上去的东西都不超过 0.3 m 厚
    （人的身体半径是 0.35：贴墙不到 0.35 m 厚的东西不带碰撞也走不进去——ART.md 的规矩）。坐标：Blender 的 (x, y) = Unity 的 (x, z)。"""

    def __init__(self, part, px, py, heading_deg, side):
        th = math.radians(heading_deg)
        self.p, self.o = part, Vector((px, py, 0))
        self.t = Vector((math.sin(th), math.cos(th), 0))
        self.n = Vector((math.cos(th), -math.sin(th), 0)) * side
        self.rot = Matrix.Rotation(math.radians(90 - heading_deg), 3, "Z")

    def at(self, u, d, h):
        return self.o + self.t * u + self.n * d + Vector((0, 0, h))

    def box(self, size, u, d, h, mat=0):                    # size = (沿墙, 出墙, 高)
        self.p.box(size, self.at(u, d, h), mat, rot=self.rot)

    def pipe_up(self, r, length, u, d, h, mat=0):
        self.p.cyl(r, r, length, self.at(u, d, h), mat=mat, segs=8)

    def pipe_along(self, r, length, u, d, h, mat=0):
        self.p.cyl(r, r, length, self.at(u, d, h), mat=mat, segs=8, axis="X", rot=self.rot)

    def disc_out(self, r, depth, u, d, h, mat=0):
        self.p.cyl(r, r, depth, self.at(u, d, h), mat=mat, segs=12, axis="Y", rot=self.rot)


def dressing():
    """给现有建筑的墙和屋顶挂东西：一个 fbx、一个物体（dressing_buildings），位置是世界坐标，照 LevelConfig 现算（种子写死）。
    只有网格，没有碰撞。**改了布局之后要重跑**（和 ArtKit 的路中线一样）。不动的：A 区的墙（手摆过了）、地图边界墙、矮于 2.5 m 的墙。
    材质：M_steel 钢、M_paint 设备的灰漆、M_dark 黑（格栅、电缆、灯罩）、M_shutter 卷帘门、M_sign 牌子。"""
    S, P, D, SH, SG = 0, 1, 2, 3, 4
    obs = level_obstacles()
    rects = []
    for o in obs:
        c, s = abs(math.cos(math.radians(o["yaw"]))), abs(math.sin(math.radians(o["yaw"])))
        rects.append((o["x"], o["z"], (o["sx"] * c + o["sz"] * s) / 2, (o["sx"] * s + o["sz"] * c) / 2, o["kind"]))

    def blocked(x, y, skip, r):
        return any(i != skip and k != 5 and abs(x - cx) < hx + r and abs(y - cy) < hy + r for i, (cx, cy, hx, hy, k) in enumerate(rects))

    rng = random.Random(20261125)
    p = Part("dressing_buildings", ["M_steel", "M_paint", "M_dark", "M_shutter", "M_sign"])
    count = {}

    def note(name):
        count[name] = count.get(name, 0) + 1

    for i, o in enumerate(obs):
        if o["kind"] != 1 or o["label"].startswith(("Boundary_", "A_")) or o["sy"] < 2.5:
            continue
        along_x = o["sx"] > o["sz"]
        length, thick, heading = (o["sx"], o["sz"], o["yaw"] + 90) if along_x else (o["sz"], o["sx"], o["yaw"])
        if length < 3.0 or thick > 1.2:
            continue
        H = o["sy"]
        wall_shutter = rng.random() < 0.22 and length >= 4.6 and H >= 2.9        # 卷帘门一面墙定一次：两个面都有，像一扇真的门
        for side in (1, -1):
            th = math.radians(heading)
            nx, ny = math.cos(th) * side, -math.sin(th) * side
            f = Face(p, o["x"] + nx * thick / 2, o["z"] + ny * thick / 2, heading, side)
            slots = int(length // 3.0)
            rolls = [(rng.uniform(-0.4, 0.4), rng.random(), rng.random()) for _ in range(slots)]     # 先把随机数取完：后面跳过谁都不影响别的墙
            shutter = wall_shutter and not blocked(f.at(0, 0.6, 0).x, f.at(0, 0.6, 0).y, i, 0.0)
            if shutter:
                top = min(H - 0.35, 2.9)
                for sx in (-1, 1):
                    f.box((0.12, 0.12, top), sx * 1.56, 0.06, top / 2)                               # 门框
                f.box((3.24, 0.2, 0.28), 0, 0.1, top + 0.14)                                         # 卷筒盒
                for k in range(int(top / 0.14)):
                    f.box((3.0, 0.05 + 0.02 * (k % 2), 0.13), 0, 0.04, 0.07 + k * 0.14, SH)          # 帘片
                f.box((3.0, 0.08, 0.08), 0, 0.05, 0.04)                                              # 底梁
                note("shutter")
            for k, (jitter, roll, pick) in enumerate(rolls):
                u = -length / 2 + (k + 0.5) * length / slots + jitter
                if abs(u) > length / 2 - 0.8 or (shutter and abs(u) < 2.1) or roll > 0.55:
                    continue
                q = f.at(u, 0.6, 0)
                if blocked(q.x, q.y, i, 0.0):                # 这一段墙面贴着别的东西（箱子、机器）：不挂
                    continue
                if pick < 0.2:                               # 落水管
                    f.pipe_up(0.055, H - 0.25, u, 0.1, 0.1 + (H - 0.25) / 2)
                    for h in (0.6, 1.8, H - 0.5):
                        f.box((0.2, 0.1, 0.04), u, 0.05, h)
                    f.box((0.12, 0.2, 0.1), u, 0.14, 0.08)
                    note("downpipe")
                elif pick < 0.38:                            # 配电箱 + 线管
                    f.box((0.45, 0.14, 0.6), u, 0.07, 1.35, P)
                    f.box((0.38, 0.012, 0.5), u, 0.146, 1.35)
                    f.pipe_up(0.022, H - 1.85, u + 0.12, 0.05, (1.65 + H - 0.2) / 2)
                    f.pipe_along(0.022, 1.2, u + 0.72, 0.05, H - 0.2)
                    note("junction")
                elif pick < 0.52:                            # 通风格栅
                    f.box((0.9, 0.06, 0.6), u, 0.03, 2.05)
                    for j in range(5):
                        f.box((0.8, 0.03, 0.05), u, 0.07, 1.83 + j * 0.11, D)
                    note("vent")
                elif pick < 0.66:                            # 空调外机
                    f.box((0.85, 0.26, 0.55), u, 0.15, 2.0, P)
                    f.disc_out(0.2, 0.02, u, 0.285, 2.0, D)
                    for sx in (-1, 1):
                        f.box((0.05, 0.26, 0.05), u + sx * 0.3, 0.15, 1.7)
                    note("ac")
                elif pick < 0.78:                            # 壁灯（不亮：厂子停了）
                    h = min(2.5, H - 0.35)
                    f.box((0.14, 0.05, 0.2), u, 0.025, h)
                    f.box((0.1, 0.2, 0.04), u, 0.12, h + 0.06)
                    f.box((0.14, 0.12, 0.16), u, 0.2, h - 0.04, D)
                    note("lamp")
                elif pick < 0.88:                            # 牌子
                    f.box((0.9, 0.025, 0.55), u, 0.0125, 1.75, SG)
                    f.box((0.9, 0.03, 0.08), u, 0.015, 1.52, D)
                    note("sign")
                else:                                        # 电缆桥架
                    f.box((2.2, 0.14, 0.05), u, 0.1, H - 0.45)
                    for j in (-1, 0, 1):
                        f.box((0.04, 0.14, 0.2), u + j * 0.9, 0.1, H - 0.34)
                    f.pipe_along(0.03, 2.2, u, 0.07, H - 0.405, D)
                    f.pipe_along(0.025, 2.2, u, 0.13, H - 0.41, D)
                    note("tray")

    # 屋顶上的机组：只放在能进人的屋子的屋顶上（够大的那些），0.4 m 高——加上去顶面还在 4 m 以下
    for o in obs:
        if o["kind"] != 5 or o["label"].startswith(("Dock", "IFRack")) or min(o["sx"], o["sz"]) < 5.0 or o["y"] + o["sy"] + 0.4 > 4.0:
            continue
        th = math.radians(o["yaw"])
        for _ in range(1 if o["sx"] * o["sz"] < 70 else 2):
            ox, oz, turn = rng.uniform(-o["sx"] / 2 + 1.3, o["sx"] / 2 - 1.3), rng.uniform(-o["sz"] / 2 + 1.3, o["sz"] / 2 - 1.3), rng.random() < 0.5
            wx, wy = o["x"] + ox * math.cos(th) + oz * math.sin(th), o["z"] - ox * math.sin(th) + oz * math.cos(th)
            top = o["y"] + o["sy"]
            rot = Matrix.Rotation(-th + (math.pi / 2 if turn else 0), 3, "Z")
            p.box((1.1, 0.8, 0.34), (wx, wy, top + 0.17), P, rot=rot)
            p.cyl(0.26, 0.26, 0.04, (wx, wy, top + 0.36), mat=D, segs=12)
            p.box((1.16, 0.86, 0.04), (wx, wy, top + 0.02), S, rot=rot)
            note("roof_unit")
    print("DRESSING", count)
    export("dressing_buildings.fbx", [p.finish(bevel=0.0, sharp_deg=45)])


JOBS = {"wall": wall_panels, "container": containers, "pole": lamp_pole, "pallet": pallet, "wire": wall_wire,
        "cdog": creature_dog, "cgunner": creature_gunner, "pulse": pulse_rifle, "camo": camo, "soldier": soldiers, "elite": elite,
        "truck": truck, "forklift": forklift, "tower": guard_tower, "silo": silo, "pipes": pipe_stack, "fuel": fuel_station,
        "water": water_tower, "kiosk": kiosk, "rack": pipe_rack, "dumpster": dumpster, "reel": cable_reel, "dressing": dressing,
        "rifle": rifle, "drone": drone,
        "chimney": chimney, "pylon": pylon, "gantry": gantry, "machine": machine, "transformer": transformer,
        "shed": shed, "roof": roof_panel, "boundary": boundary, "skyline": skyline,
        "relay": relay, "tank": panel_tank, "genset": genset}

bpy.ops.wm.read_factory_settings(use_empty=True)
os.makedirs(OUT, exist_ok=True)
for key, job in JOBS.items():
    if not ONLY or key in ONLY:
        job()
print("GEN_DONE")
