# 用法：blender -b --python AgentScripts/art/preview_fbx.py -- <fbx> <输出前缀> [方位角,俯仰角 …]
# 把一个生成的 fbx 用 Workbench 渲几张预览（按材质槽的名字上纯色），接进 Unity 之前先看形对不对。
# 颜色只是预览用的近似值；正式的材质在 ArtKit.cs 里。
import bpy, sys, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
fbx, out = argv[0], argv[1]
views = [tuple(float(x) for x in a.split(",")) for a in argv[2:]] or [(35, 12), (0, 5), (90, 5), (145, 20)]

COLORS = {
    "M_fur_tan": (0.62, 0.30, 0.10), "M_fur_cream": (0.86, 0.74, 0.55), "M_dark": (0.03, 0.025, 0.02),
    "M_mouth": (0.55, 0.12, 0.14), "M_tooth": (0.9, 0.88, 0.8), "M_blade": (0.45, 0.46, 0.48), "M_shield": (0.16, 0.11, 0.07),
    "M_eye": (0.02, 0.02, 0.02), "M_skin_yellow": (0.9, 0.62, 0.05), "M_hand": (0.22, 0.2, 0.18),
    "M_gun_shell": (0.33, 0.35, 0.33), "M_gun_metal": (0.08, 0.08, 0.09), "M_gun_polymer": (0.025, 0.025, 0.03),
    "M_glow": (0.1, 0.9, 1.0), "M_lens": (0.05, 0.12, 0.16),
    "M_uniform": (0.36, 0.40, 0.27), "M_glove": (0.1, 0.1, 0.09), "M_boot": (0.07, 0.055, 0.04), "M_mask": (0.06, 0.06, 0.065),
    "M_armor": (0.24, 0.27, 0.25), "M_frame": (0.09, 0.095, 0.10), "M_joint": (0.16, 0.16, 0.17), "M_hazard": (0.75, 0.52, 0.05),
    "M_cab": (0.36, 0.14, 0.1), "M_tire": (0.03, 0.03, 0.03), "M_paint": (0.33, 0.4, 0.42), "M_steel": (0.13, 0.13, 0.14),
    "M_concrete": (0.5, 0.5, 0.48), "M_glass": (0.03, 0.04, 0.05), "M_wood": (0.4, 0.3, 0.2), "M_far": (0.2, 0.2, 0.22),
    "M_shutter": (0.2, 0.33, 0.28), "M_sign": (0.6, 0.45, 0.1), "M_dark": (0.03, 0.03, 0.035),
    "M_vent": (1.0, 0.5, 0.05), "M_sleeve": (0.36, 0.40, 0.27), "M_screen": (0.1, 0.5, 0.6),
    "M_vest": (0.42, 0.36, 0.26), "M_helmet": (0.3, 0.33, 0.24), "M_pad": (0.04, 0.04, 0.045), "M_mark": (0.9, 0.9, 0.88),
}

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for m in bpy.data.materials:
    c = COLORS.get(m.name.split(".")[0], (0.5, 0.5, 0.5))
    m.diffuse_color = (*c, 1.0)

lo = Vector((1e9,) * 3); hi = Vector((-1e9,) * 3)
for o in objs:
    for corner in o.bound_box:
        w = o.matrix_world @ Vector(corner)
        lo = Vector(map(min, lo, w)); hi = Vector(map(max, hi, w))
center = (lo + hi) / 2
radius = (hi - lo).length / 2
print("PREVIEW bounds min=%s max=%s" % (tuple(round(x, 3) for x in lo), tuple(round(x, 3) for x in hi)))

scene = bpy.context.scene
scene.render.engine = "BLENDER_WORKBENCH"
scene.display.shading.light = "STUDIO"
scene.display.shading.color_type = "MATERIAL"
scene.display.shading.show_shadows = True
scene.display.shading.show_cavity = True
scene.display.shading.show_object_outline = False
scene.render.resolution_x = 640
scene.render.resolution_y = 640
scene.render.film_transparent = False
scene.view_settings.view_transform = "Standard"
world = bpy.data.worlds.new("w"); scene.world = world
world.color = (0.55, 0.55, 0.55)

cam_data = bpy.data.cameras.new("cam"); cam_data.lens = 70
cam = bpy.data.objects.new("cam", cam_data); scene.collection.objects.link(cam); scene.camera = cam
dist = radius / math.tan(cam_data.angle / 2) * 1.15
for i, (az, el) in enumerate(views):
    # 方位角 0 = 从正前方（模型朝 +Y，相机在 +Y 一侧）看；90 = 从模型的右手边（+X）看
    a, e = math.radians(az), math.radians(el)
    d = Vector((math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), math.sin(e)))
    cam.location = center + d * dist
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = "%s_%d.png" % (out, i)
    bpy.ops.render.render(write_still=True)
print("PREVIEW_DONE")
