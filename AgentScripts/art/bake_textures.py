#!/usr/bin/env python
"""
烘出 Poly Haven 里没有、又不能直接拿来用的几张贴图，放进 Assets/Art/Generated/Textures/（原料都是已经入库的 CC0 贴图 + 程序噪声）。
  python AgentScripts/art/bake_textures.py            （在项目根目录跑；结果是确定的：随机种子写死了）
出的东西：
  container_<颜色>_diff_2k.jpg / container_mask_2k.png / container_nor_gl_2k.jpg
      集装箱的旧漆面，一张贴图盖 4 m × 4 m（集装箱高 2.6 m，UV 从地面量起，所以贴图的下沿就是箱底）：
      底边一圈锈、顶梁下面往下淌的锈水痕、零星的锈斑，漆面的明暗有大块的起伏。
  decal_puddle_A/B/C.png   积水（RGBA：alpha = 水的范围）
  decal_stain_A/B.png      油渍 / 污渍
  decal_leak_A/B.png       墙上往下流的水痕
  decal_line_yellow.png    地面的黄色标线（磨损过的）
  decal_stencil_<字>.png    墙上的喷漆编号
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SRC = "Assets/Art/Source/PolyHaven"
OUT = "Assets/Art/Generated/Textures"
N = 2048


def load(asset, kind, ext="jpg", size=N):
    path = f"{SRC}/{asset}/{asset}_{kind}_2k.{ext}"
    return np.asarray(Image.open(path).convert("RGB").resize((size, size), Image.LANCZOS)).astype(np.float32) / 255


def noise(n, cutoff, seed, power=2.0):
    """周期性的噪声（频域里滤出来的，所以上下左右接得上）。cutoff 越小，斑块越大。值域归一到 0..1。"""
    rng = np.random.default_rng(seed)
    f = np.fft.fft2(rng.standard_normal((n, n)))
    fy, fx = np.meshgrid(np.fft.fftfreq(n) * n, np.fft.fftfreq(n) * n, indexing="ij")
    r = np.sqrt(fx * fx + fy * fy)
    f *= 1.0 / np.maximum(r, 1.0) ** power * np.exp(-(r / cutoff) ** 2)
    v = np.real(np.fft.ifft2(f))
    v -= v.min()
    return (v / v.max()).astype(np.float32)


def smooth(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def save_rgb(arr, name, quality=92):
    Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8)).save(f"{OUT}/{name}", quality=quality)


def save_rgba(rgb, alpha, name):
    a = np.clip(alpha, 0, 1)[..., None]
    Image.fromarray((np.concatenate([np.clip(rgb, 0, 1), a], -1) * 255).astype(np.uint8)).save(f"{OUT}/{name}", optimize=True)


def tile(img, k):
    """把一张贴图铺 k × k 遍再缩回原来的大小（1 m 的贴图 → 盖 k 米）。"""
    big = np.tile(img, (k, k, 1))
    return np.asarray(Image.fromarray((big * 255).astype(np.uint8)).resize((img.shape[1], img.shape[0]), Image.LANCZOS)).astype(np.float32) / 255


def containers():
    paint = tile(load("green_metal_rust", "diff"), 4)
    g = paint[..., 1] - np.maximum(paint[..., 0], paint[..., 2])
    is_paint = np.clip(g / 0.05, 0, 1)                                  # 1 = 原图里的绿漆，0 = 原图自带的锈点和划痕
    lum = paint @ np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)
    lum = lum / float(np.median(lum[is_paint > 0.9]))                   # 漆面的亮度归一到 1 附近
    rust = tile(load("rust_coarse_01", "diff"), 2)
    arm_paint = tile(load("green_metal_rust", "arm"), 4)
    arm_rust = tile(load("rust_coarse_01", "arm"), 2)

    v = np.linspace(1, 0, N, dtype=np.float32)[:, None] * np.ones((1, N), np.float32)   # v = 0 在图的最下面一行（箱底）
    blot = noise(N, 14, 11)
    fine = noise(N, 90, 12, power=1.2)
    big = noise(N, 5, 13)
    # 顶梁（v ≈ 0.62）下面淌下来的锈水：在横向上取一条细噪声当"哪里在漏"，往下拉长、越往下越淡
    cols = noise(N, 160, 14, power=0.6)[0]
    drip = smooth(cols, 0.62, 0.8)[None, :] * np.clip(1 - (0.63 - v) / (0.18 + 0.3 * noise(N, 40, 15)[0][None, :]), 0, 1) * (v < 0.63)
    bottom = smooth(0.09 + 0.05 * fine - v, 0.0, 0.05)                  # 箱底一圈
    # 只留零星的小锈点（大块的云状锈斑看着像贴上去的）。power 小 = 频谱平 = 斑点小而碎；1/r² 的噪声不管 cutoff 多大都是大团
    spots = smooth(noise(N, 160, 16, power=0.4), 0.74, 0.8) * 0.85
    # 锈是从棱和缝里流出来的：每隔 0.278 m 一道波纹，凹槽里积水——沿竖向的细条，上下两头重、中间轻
    u = np.linspace(0, 4, N, dtype=np.float32)[None, :]
    groove = smooth(np.abs(((u / 0.278) % 1.0) - 0.62), 0.14, 0.02)
    seam = groove * (smooth(0.3 - v, 0.0, 0.3) * 0.8 + smooth(v - 0.45, 0.0, 0.18) * (v < 0.64) * 0.6) * smooth(noise(N, 30, 17), 0.4, 0.7)
    drip = np.maximum(drip, seam)
    rust_mask = np.clip(np.maximum.reduce([bottom, spots, drip * 0.85]) + (1 - is_paint) * 0.7, 0, 1)
    shade = 0.78 + 0.34 * big                                           # 大块的明暗：晒褪的、被雨冲的

    colors = {"red": (0.40, 0.15, 0.12), "blue": (0.13, 0.22, 0.34), "green": (0.16, 0.27, 0.19), "ochre": (0.52, 0.40, 0.15), "grey": (0.42, 0.43, 0.42)}
    for name, c in colors.items():
        base = lum[..., None] * np.array(c, np.float32)[None, None, :] * shade[..., None]
        out = base * (1 - rust_mask[..., None]) + rust * 0.8 * rust_mask[..., None]
        out *= (0.9 + 0.1 * fine)[..., None]
        save_rgb(out, f"container_{name}_diff_2k.jpg")

    rough = arm_paint[..., 1] * (1 - rust_mask) + np.maximum(arm_rust[..., 1], 0.8) * rust_mask
    ao = arm_paint[..., 0] * (1 - rust_mask) + arm_rust[..., 0] * rust_mask
    mask = np.stack([np.zeros_like(rough), ao, np.zeros_like(rough)], -1)
    save_rgba(mask, 1 - rough, "container_mask_2k.png")
    save_rgb(tile(load("green_metal_rust", "nor_gl"), 4), "container_nor_gl_2k.jpg", quality=95)
    print("containers:", ", ".join(colors), "rust coverage", round(float(rust_mask.mean()), 3))


def blob(n, seed, cutoff, lo, hi, falloff=0.9):
    """一块不规则的斑：噪声乘上往边缘衰减的圆，过一道阈值。边缘一定收到 0（贴花的边不能有硬线）。"""
    y, x = np.mgrid[-1:1:n * 1j, -1:1:n * 1j].astype(np.float32)
    r = np.sqrt(x * x + y * y)
    field = noise(n, cutoff, seed) * 0.75 + (1 - smooth(r, 0.0, falloff)) * 0.6
    return smooth(field, lo, hi) * (1 - smooth(r, 0.82, 0.98))


def decals():
    n = 512
    for i, tag in enumerate("ABC"):
        a = blob(n, 30 + i, 5, 0.38, 0.86) ** 1.4                        # 边缘收得很宽：水是慢慢变浅的，不是剪出来的贴片
        save_rgba(np.ones((n, n, 3), np.float32) * np.array([0.015, 0.017, 0.02], np.float32), a, f"decal_puddle_{tag}.png")
    for i, tag in enumerate("AB"):
        a = blob(n, 40 + i, 9, 0.5, 0.95) * (0.55 + 0.45 * noise(n, 60, 50 + i))
        save_rgba(np.ones((n, n, 3), np.float32) * np.array([0.03, 0.028, 0.025], np.float32), a * 0.85, f"decal_stain_{tag}.png")
    # 墙上的水痕：竖条，上浓下淡，两侧收边
    h, w = 1024, 256
    for i, tag in enumerate("AB"):
        cols = noise(w, 30, 60 + i, power=0.8)[0]
        t = np.linspace(0, 1, h, dtype=np.float32)[:, None]             # 0 = 顶
        length = (0.35 + 0.65 * noise(w, 12, 62 + i)[0])[None, :]
        a = smooth(cols, 0.45, 0.75)[None, :] * np.clip(1 - t / length, 0, 1) ** 1.3
        a *= (1 - smooth(np.abs(np.linspace(-1, 1, w, dtype=np.float32)), 0.75, 1.0))[None, :] * (0.6 + 0.4 * noise(h, 80, 64 + i)[:, :w])
        save_rgba(np.ones((h, w, 3), np.float32) * np.array([0.05, 0.04, 0.03], np.float32), a * 0.8, f"decal_leak_{tag}.png")
    # 黄色标线：一条 15 cm 宽的线（贴花的长边是线的方向），被磨得斑驳
    h, w = 128, 1024
    wear = smooth(noise(w, 40, 70)[:h, :], 0.35, 0.6)
    across = (1 - smooth(np.abs(np.linspace(-1, 1, h, dtype=np.float32)), 0.55, 0.8))[:, None]
    save_rgba(np.ones((h, w, 3), np.float32) * np.array([0.55, 0.42, 0.06], np.float32), across * wear * 0.9, "decal_line_yellow.png")
    # 喷漆编号：粗体字 + 噪声啃掉一部分
    for text in ("A", "A-01", "02"):
        img = Image.new("L", (1024, 512), 0)
        font = None
        for f in ("impact.ttf", "arialbd.ttf", "DejaVuSans-Bold.ttf"):
            try:
                font = ImageFont.truetype(f, 400 if len(text) == 1 else 300)
                break
            except OSError:
                continue
        d = ImageDraw.Draw(img)
        box = d.textbbox((0, 0), text, font=font)
        d.text(((1024 - box[2] + box[0]) / 2 - box[0], (512 - box[3] + box[1]) / 2 - box[1]), text, fill=255, font=font)
        a = np.asarray(img.filter(ImageFilter.GaussianBlur(1.5))).astype(np.float32) / 255
        a *= smooth(noise(1024, 70, 80, power=1.0)[:512, :], 0.25, 0.5) * 0.85
        save_rgba(np.ones((512, 1024, 3), np.float32) * np.array([0.62, 0.6, 0.55], np.float32), a, f"decal_stencil_{text}.png")
    print("decals: puddle x3, stain x2, leak x2, line, stencil x3")


def walls():
    """预制混凝土墙板的贴图，一张盖 3 m × 3 m（墙高 3 m，UV 从地面量起：贴图的下沿是墙根、上沿是压顶）。
    在 dirty_concrete 上叠：压顶底下淌下来的深色水痕、墙根一圈潮湿发暗的溅水带。"""
    base = load("dirty_concrete", "diff")
    arm = load("dirty_concrete", "arm")
    v = np.linspace(1, 0, N, dtype=np.float32)[:, None] * np.ones((1, N), np.float32)   # v = 1 是墙顶
    cols = noise(N, 110, 21, power=0.7)[0]
    length = (0.25 + 0.6 * noise(N, 18, 22)[0])[None, :]
    streak = smooth(cols, 0.5, 0.78)[None, :] * np.clip(1 - (0.95 - v) / length, 0, 1) ** 1.2 * (v < 0.95)
    streak *= 0.6 + 0.4 * noise(N, 60, 23)
    damp = smooth(0.14 + 0.08 * noise(N, 25, 24) - v, 0.0, 0.1)                           # 墙根的溅水带
    dark = np.clip(streak * 0.55 + damp * 0.45, 0, 0.75)
    out = base * (1 - dark[..., None]) + base * np.array([0.32, 0.3, 0.27], np.float32) * dark[..., None]
    save_rgb(out, "wall_concrete_diff_2k.jpg")
    rough = np.clip(arm[..., 1] - 0.35 * np.clip(streak + damp, 0, 1), 0.08, 1)           # 湿的地方更光
    save_rgba(np.stack([np.zeros_like(rough), arm[..., 0], np.zeros_like(rough)], -1), 1 - rough, "wall_concrete_mask_2k.png")
    print("walls: streak coverage", round(float((streak > 0.2).mean()), 3))


os.makedirs(OUT, exist_ok=True)
walls()
containers()
decals()
