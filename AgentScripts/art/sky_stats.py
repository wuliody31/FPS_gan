"""
量一张 HDRI 天空有多亮（用 Blender 自带的 Python 读 .hdr；系统的 Python 没有能读 HDR 的库）。
  <blender> -b --python AgentScripts/art/sky_stats.py -- <x.hdr> [预览.png]
打印：上半球的照度（lux，贴图原值、倍率 1 时）——HDRP 里天空的倍率 = 想要的 lux ÷ 这个数（AgentScripts/Look.cs 里用）；
最亮的方位角（度）；上半球的平均颜色。给了第二个参数就另存一张色调映射过的预览图。
"""
import sys
import bpy
import numpy as np

args = sys.argv[sys.argv.index("--") + 1:]
img = bpy.data.images.load(args[0])
w, h = img.size
px = np.empty(w * h * 4, dtype=np.float32)
img.pixels.foreach_get(px)
px = px.reshape(h, w, 4)[::-1, :, :3].astype(np.float64)  # Blender 的第 0 行在最下面：翻成第 0 行 = 天顶

lum = 0.2126 * px[..., 0] + 0.7152 * px[..., 1] + 0.0722 * px[..., 2]
theta = (np.arange(h) + 0.5) / h * np.pi
upper = theta < np.pi / 2
domega = (np.pi / h) * (2 * np.pi / w) * np.sin(theta)
lux = float((lum[upper] * (np.cos(theta[upper]) * domega[upper])[:, None]).sum())
mean = px[upper].reshape(-1, 3).mean(0)
azimuth = float(lum[upper].mean(0).argmax()) / w * 360.0
print(f"SKY {args[0]}: {w}x{h} upperHemisphereLux={lux:.4f} meanRGB=({mean[0]:.4f}, {mean[1]:.4f}, {mean[2]:.4f}) "
      f"max={px.max():.2f} brightestAzimuthDeg={azimuth:.0f}")

if len(args) > 1:
    scale = 0.18 / max(1e-6, float(np.median(lum[upper])))
    t = px * scale
    t = np.clip(t / (1.0 + t), 0, 1) ** (1 / 2.2)
    small = t[::4, ::4]
    out = bpy.data.images.new("preview", small.shape[1], small.shape[0], alpha=False)
    rgba = np.concatenate([small[::-1], np.ones(small.shape[:2] + (1,))], axis=2).astype(np.float32)
    out.pixels.foreach_set(rgba.ravel())
    out.filepath_raw = args[1]
    out.file_format = "PNG"
    out.save()
