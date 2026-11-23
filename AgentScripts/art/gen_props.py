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
    export("skyline.fbx", [hall.finish(sharp_deg=30), stack.finish(sharp_deg=40), tank.finish(sharp_deg=40), crane.finish(sharp_deg=50)])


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


def prism(p, r1, r2, depth, segs, squash, center, mat=0, rot=None):
    """沿 Z 的棱柱 / 棱锥，Y 方向压扁成 squash 倍（4 棱 + 压扁 = 刀身的菱形截面）。"""
    verts = bmesh.ops.create_cone(p.bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)["verts"]
    bmesh.ops.scale(p.bm, vec=Vector((1, squash, 1)), verts=verts)
    p._place(verts, center, mat, rot)


def lathe(p, profile, center, mat=0, segs=28, squash=1.0):
    """旋转体：profile 是从下到上的一串 (半径, 高度)，半径 0 = 收成一个点。squash = 前后（Y）方向压扁的倍数。"""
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
    p._place([v for ring in rings for v in ring], center, mat)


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
    """枪兵：照用户给的图二——黄色的、梨形大肚子的直立怪，没有脖子的小脑袋、鼓出来的绿眼睛、米色肚皮、灰手、细腿。高 1.8 m，朝 +Y。
    右臂（+X）夹着枪往前伸（枪在 Unity 里另外挂在 x = 0.30、高 1.29 的地方）。眼睛单独一个物体（读招的信号灯）。"""
    p = Part("gunc_skin", ["M_skin_yellow", "M_fur_cream", "M_hand"])
    lathe(p, [(0, 0.62), (0.20, 0.64), (0.33, 0.72), (0.39, 0.84), (0.40, 0.96), (0.385, 1.08), (0.345, 1.20), (0.29, 1.32),
              (0.235, 1.43), (0.19, 1.52), (0.168, 1.60), (0.158, 1.68), (0.14, 1.74), (0.10, 1.785), (0, 1.80)],
          (0, 0, 0), squash=0.88)                                                       # 梨形的身子连着头
    for sx in (-1, 1):
        limb(p, (sx * 0.16, 0.0, 0.74), (sx * 0.18, 0.01, 0.10), 0.092)                 # 腿
        ball(p, (0.10, 0.16, 0.055), (sx * 0.18, 0.06, 0.055))                          # 脚
    lh, rh = (-0.385, 0.15, 0.80), (0.335, 0.12, 1.19)
    limb(p, (-0.27, 0.0, 1.37), (-0.42, 0.02, 1.08), 0.082)                             # 左臂垂着，小臂略往前
    limb(p, (-0.42, 0.02, 1.08), (-0.39, 0.13, 0.86), 0.072)
    ball(p, (0.08, 0.08, 0.09), lh)
    limb(p, (0.27, 0.0, 1.37), (0.43, -0.07, 1.15), 0.082)                              # 右臂：上臂往后，小臂往前夹着枪
    limb(p, (0.43, -0.07, 1.15), (0.35, 0.10, 1.19), 0.072)
    ball(p, (0.08, 0.085, 0.08), rh)
    paint = [(1, inside((0, 0.21, 0.98), (0.275, 0.24, 0.31))),                         # 肚皮
             (2, inside(lh, (0.10, 0.10, 0.11))), (2, inside(rh, (0.10, 0.105, 0.10)))] # 手
    skin = organic(p, 0.018, paint)

    h = Part("gunc_hard", ["M_dark", "M_hand"])
    ball(h, (0.058, 0.03, 0.012), (0, 0.15, 1.612), mat=1, u=14, v=8)                   # 嘴：一道扁的灰线
    for sx in (-1, 1):
        ball(h, (0.033, 0.02, 0.033), (sx * 0.118, 0.137, 1.708), mat=0, u=12, v=8)     # 瞳孔
    body = join("gunc_body", [skin, h.finish(bevel=0.0, sharp_deg=80)])
    eyes = Part("gunc_eyes", ["M_eye"])
    for sx in (-1, 1):
        ball(eyes, (0.062, 0.058, 0.062), (sx * 0.102, 0.088, 1.705), u=16, v=10)
    export("creature_gunner.fbx", [body, eyes.finish(bevel=0.0, sharp_deg=80)])


def pulse_rifle():
    """主角的新枪：一把无托式的脉冲卡宾枪——整体式的棱角护罩、八角的枪口、两侧的发光条、朝着玩家的弹药屏。
    对位和原来一样：枪口在 (0, 0.38, 0.01)；枪尾不超过 -0.31（枪模原点离相机 0.55 m，再往后就贴到镜头上了）；
    弹药屏的顶不高过 0.05（开镜时视线在 0.066，屏比瞄具框离眼睛近，高了会挡住框里的下半边）；瞄具是空心的方框，中心在 (0, -0.06, 0.066)（开镜时玩家透过它看）。
    枪管、发光件各是单独的物体：枪管会被玩法代码放粗；发光件不进"整把枪发光"的信号，所以一直亮着。"""
    rx = lambda deg: Matrix.Rotation(math.radians(deg), 3, "X")
    p = Part("pulse_body", ["M_gun_shell", "M_gun_metal", "M_gun_polymer"])
    p.box((0.054, 0.52, 0.078), (0, -0.01, 0.0))                                         # 整体护罩：从枪托一直到护木
    p.box((0.058, 0.11, 0.10), (0, -0.24, -0.012))                                     # 枪托段（比护罩高一圈）
    p.box((0.060, 0.012, 0.118), (0, -0.298, -0.014), mat=2)                             # 托底板
    p.box((0.044, 0.08, 0.014), (0, -0.245, 0.044), mat=2)                               # 贴腮板
    p.box((0.050, 0.11, 0.056), (0, 0.285, 0.004), rot=rx(-13))                         # 前端往下收的斜面
    p.box((0.046, 0.09, 0.03), (0, 0.275, -0.026), rot=rx(16))                          # 前端往上收的斜面
    p.box((0.034, 0.33, 0.012), (0, 0.055, 0.044), mat=1)                                 # 顶脊（导轨）
    for k in range(9):
        p.box((0.038, 0.01, 0.006), (0, 0.02 + k * 0.022, 0.052), mat=1)                # 导轨的齿
    for sz in (-1, 1):                                                                  # 空心的瞄具框
        p.box((0.052, 0.05, 0.004), (0, -0.06, 0.066 + sz * 0.022), mat=1)
        p.box((0.004, 0.05, 0.044), (sz * 0.024, -0.06, 0.066), mat=1)
    p.box((0.03, 0.05, 0.008), (0, -0.06, 0.04), mat=1)                                 # 瞄具座
    p.box((0.012, 0.02, 0.034), (0, 0.215, 0.064), mat=1)                               # 前准星
    p.box((0.03, 0.012, 0.02), (0, 0.215, 0.054), mat=1)
    for sx in (-1, 1):
        p.box((0.004, 0.24, 0.036), (sx * 0.0275, -0.07, -0.004), mat=1)                # 侧面的深色嵌板（发光条嵌在上面）
        for k in range(7):
            p.box((0.005, 0.011, 0.046), (sx * 0.0275, 0.10 + k * 0.021, 0.0), mat=1, rot=rx(-20))   # 斜的散热鳍
        p.box((0.004, 0.07, 0.05), (sx * 0.0295, -0.24, -0.02), mat=2)                 # 枪托侧板
    p.box((0.042, 0.19, 0.036), (0, 0.15, -0.054), mat=2)                               # 下护木
    p.box((0.030, 0.042, 0.09), (0, 0.115, -0.105), mat=2, rot=rx(-16))                 # 前握把
    p.box((0.034, 0.052, 0.115), (0, -0.04, -0.092), mat=2, rot=rx(15))                 # 握把
    p.box((0.008, 0.085, 0.008), (0, 0.015, -0.066), mat=1)                             # 扳机护圈
    p.box((0.008, 0.008, 0.03), (0, 0.055, -0.052), mat=1)
    p.box((0.006, 0.01, 0.022), (0, 0.005, -0.05), mat=1, rot=rx(-15))                  # 扳机
    p.box((0.042, 0.07, 0.16), (0, -0.165, -0.105), mat=2, rot=rx(-9))                  # 握把后面的弹匣（无托式）
    p.box((0.046, 0.08, 0.02), (0, -0.16, -0.045), mat=1)                              # 弹匣井
    p.box((0.006, 0.05, 0.022), (0.028, -0.15, 0.012), mat=2)                           # 抛壳窗
    p.cyl(0.006, 0.006, 0.03, (-0.036, -0.115, 0.022), mat=1, segs=6, axis="X")          # 拉机柄
    body = p.finish(bevel=0.0035)
    b = Part("pulse_barrel", ["M_gun_shell", "M_gun_metal", "M_gun_polymer"])
    b.cyl(0.012, 0.012, 0.09, (0, 0.31, 0.01), mat=1, segs=10, axis="Y")
    b.cyl(0.022, 0.022, 0.055, (0, 0.3525, 0.01), mat=1, segs=8, axis="Y")              # 八角枪口
    for k in range(3):
        b.box((0.048, 0.006, 0.008), (0, 0.336 + k * 0.014, 0.01), mat=1)               # 枪口的开槽
    barrel = b.finish(bevel=0.002)
    g = Part("pulse_glow", ["M_glow"])
    for sx in (-1, 1):
        g.box((0.003, 0.21, 0.006), (sx * 0.0292, -0.07, 0.006))                        # 两侧的发光条
        g.box((0.003, 0.04, 0.005), (sx * 0.0312, -0.24, 0.0))
    g.box((0.026, 0.004, 0.03), (0, -0.1515, 0.039), rot=rx(-55))                       # 机匣尾上朝着玩家的弹药屏
    p2 = Part("pulse_bezel", ["M_gun_metal"])
    p2.box((0.034, 0.012, 0.04), (0, -0.145, 0.034), rot=rx(-55))                       # 弹药屏的座
    bezel = p2.finish(bevel=0.002)
    body = join("pulse_body", [body, bezel])
    export("pulse_rifle.fbx", [body, barrel, g.finish(bevel=0.0)])


JOBS = {"wall": wall_panels, "container": containers, "pole": lamp_pole, "pallet": pallet, "wire": wall_wire,
        "cdog": creature_dog, "cgunner": creature_gunner, "pulse": pulse_rifle,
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
