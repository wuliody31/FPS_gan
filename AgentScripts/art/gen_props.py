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
        p.box((0.46, 2.47, 2.57), (0, 0, 0.30 + 2.57 / 2))          # 板身
        p.box((0.50, 2.50, 0.30), (0, 0, 0.15))                      # 底座
        p.box((0.50, 2.50, 0.14), (0, 0, 2.93))                      # 压顶
        for y in (-1.2425, 1.2425):                                   # 板缝里的填缝条（凹进去 3 cm，不透光）
            p.box((0.40, 0.015, 2.57), (0, y, 0.30 + 2.57 / 2))
        for y in (-0.62, 0.62):                                       # 吊装孔
            for x in (-0.231, 0.231):
                p.cyl(0.035, 0.035, 0.012, (x, y, 2.45), axis="X", segs=10)
        objs.append(p.finish(bevel=0.012, uv_scale=1.0, uv_offset=(rng.random() * 3, rng.random() * 3)))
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
    skin.sheet(prof, 0.16, H - 0.12, flip=True)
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


JOBS = {"wall": wall_panels, "container": containers, "pole": lamp_pole, "pallet": pallet, "wire": wall_wire,
        "relay": relay, "tank": panel_tank, "genset": genset}

bpy.ops.wm.read_factory_settings(use_empty=True)
os.makedirs(OUT, exist_ok=True)
for key, job in JOBS.items():
    if not ONLY or key in ONLY:
        job()
print("GEN_DONE")
