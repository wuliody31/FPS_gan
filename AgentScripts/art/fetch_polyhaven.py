#!/usr/bin/env python
"""
从 Poly Haven 下载 CC0 素材（模型 / 材质贴图 / 天空 HDRI）到 Assets/Art/Source/PolyHaven/<id>/，并记进许可台账。
只用官方公开接口（https://api.polyhaven.com），不需要登录；所有 Poly Haven 资产都是 CC0。

用法（在项目根目录）：
  python AgentScripts/art/fetch_polyhaven.py --res 2k concrete_road_barrier_02 asphalt_04 qwantani_night_puresky
  python AgentScripts/art/fetch_polyhaven.py --preview Temp/ph_preview.png barrel_03 street_lamp_01 ...   只拼一张缩略图，不下载

下载的内容：
  模型   <id>.fbx + textures/ 下每个材质一组 jpg（diff / nor_gl / arm，有的还有 emissive / alpha）
  材质   <id>_diff / _nor_gl / _arm / _disp（jpg；disp 没有 jpg 时取 png）
  天空   <id>_<res>.hdr
另外为每张 arm 贴图（R = AO, G = 粗糙度, B = 金属度）生成一张 HDRP 的 mask map：<…>_mask_<res>.png
  （R = 金属度, G = AO, B = 细节遮罩（不用，填 0）, A = 光滑度 = 1 − 粗糙度）。
已经下载过、大小对得上的文件不重复下载。
"""
import argparse, datetime, hashlib, io, json, os, sys, urllib.request

API = "https://api.polyhaven.com"
UA = {"User-Agent": "FPSGan-art-pipeline/1.0 (personal game project)"}
ROOT = os.path.join("Assets", "Art", "Source", "PolyHaven")
LEDGER = os.path.join("Assets", "Art", "LICENSES.md")
TYPES = {0: "hdri", 1: "texture", 2: "model"}
TEXTURE_MAPS = ["Diffuse", "nor_gl", "arm", "Displacement"]
SHORT = {"Diffuse": "diff", "nor_gl": "nor_gl", "arm": "arm", "Displacement": "disp"}


def get(url, binary=False, tries=3):
    last = None
    for _ in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=120) as r:
                data = r.read()
            return data if binary else json.loads(data.decode("utf-8"))
        except Exception as e:  # noqa: BLE001 - 网络错误重试几次再报
            last = e
    raise RuntimeError(f"GET {url} failed: {last}")


def download(entry, dest):
    """entry = {url, size, md5}。返回 True = 这次真的下了。"""
    if os.path.exists(dest) and os.path.getsize(dest) == entry.get("size", -1):
        return False
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    data = get(entry["url"], binary=True)
    if entry.get("md5") and hashlib.md5(data).hexdigest() != entry["md5"]:
        raise RuntimeError(f"md5 mismatch: {entry['url']}")
    with open(dest, "wb") as f:
        f.write(data)
    return True


def make_mask(arm_path):
    """arm（R AO / G rough / B metal）→ HDRP mask map（R metal / G AO / B 0 / A smoothness）。"""
    from PIL import Image
    out = arm_path.replace("_arm_", "_mask_")
    out = os.path.splitext(out)[0] + ".png"
    if os.path.exists(out) and os.path.getmtime(out) >= os.path.getmtime(arm_path):
        return out
    ao, rough, metal = Image.open(arm_path).convert("RGB").split()
    smooth = rough.point(lambda v: 255 - v)
    Image.merge("RGBA", (metal, ao, Image.new("L", ao.size, 0), smooth)).save(out, optimize=True)
    return out


def model_map(key):
    """模型的贴图键 → 文件名里的短名；不要的返回 None。单材质是 Diffuse / nor_gl / arm，多材质是 <材质>_diff / _nor_gl / _arm。"""
    k = key.lower()
    if k in ("blend", "gltf", "fbx", "usd"):
        return None
    if k == "diffuse":
        return "diff"
    for keep in ("diff", "nor_gl", "arm", "emissive", "alpha"):
        if k == keep or k.endswith("_" + keep):
            return k
    return None


def pick(formats, order):
    for f in order:
        if f in formats:
            return f, formats[f]
    return None, None


def fetch(asset_id, res):
    info = get(f"{API}/info/{asset_id}")
    kind = TYPES.get(info.get("type"))
    if kind is None:
        raise RuntimeError(f"{asset_id}: unknown asset type {info.get('type')}")
    files = get(f"{API}/files/{asset_id}")
    out_dir = os.path.join(ROOT, asset_id)
    got, total, arms = 0, 0, []

    def grab(entry, rel):
        nonlocal got, total
        dest = os.path.join(out_dir, rel.replace("/", os.sep))
        got += 1 if download(entry, dest) else 0
        total += entry.get("size", 0)
        if "_arm_" in os.path.basename(dest):
            arms.append(dest)

    if kind == "model":
        fbx_all = files.get("fbx", {})
        r = res if res in fbx_all else sorted(fbx_all, key=lambda k: int(k[:-1]))[0]
        grab(fbx_all[r]["fbx"], f"{asset_id}.fbx")
        # FBX 自己引用的贴图是 exr / png（一张十几 MB），不要；改下同名的 jpg：每个材质一组 diff / nor_gl / arm（有的还有 emissive / alpha）
        for key, by_res in files.items():
            short = model_map(key)
            if short is None:
                continue
            rr = r if r in by_res else sorted(by_res, key=lambda k: int(k[:-1]))[0]
            ext, entry = pick(by_res[rr], ["png", "jpg"] if short.endswith("alpha") else ["jpg", "png"])
            if entry:
                grab(entry, f"textures/{asset_id}_{short}_{rr}.{ext}")
    elif kind == "texture":
        for m in TEXTURE_MAPS:
            if m not in files:
                continue
            r = res if res in files[m] else sorted(files[m], key=lambda k: int(k[:-1]))[0]
            ext, entry = pick(files[m][r], ["jpg", "png"])
            if entry:
                grab(entry, f"{asset_id}_{SHORT[m]}_{r}.{ext}")
    else:  # hdri
        hd = files.get("hdri", {})
        r = res if res in hd else sorted(hd, key=lambda k: int(k[:-1]))[0]
        ext, entry = pick(hd[r], ["hdr", "exr"])
        grab(entry, f"{asset_id}_{r}.{ext}")

    masks = [make_mask(a) for a in arms]
    return {"id": asset_id, "kind": kind, "name": info.get("name", asset_id), "authors": ", ".join(info.get("authors", {}).keys()),
            "polycount": info.get("polycount"), "downloaded": got, "bytes": total, "masks": len(masks), "res": res}


def ledger(rows):
    header = ("# 素材许可台账\n\n"
              "> 每件进工程的外来素材记一行；没记账的不许进。由 `AgentScripts/art/fetch_polyhaven.py` 自动追加，其他来源手工加。\n"
              "> CC0 = 公有领域贡献，不需要署名，可以商用。\n\n"
              "| 素材 | 类型 | 来源 | 作者 | 许可 | 要不要署名 | 下载日期 |\n|---|---|---|---|---|---|---|\n")
    text = open(LEDGER, encoding="utf-8").read() if os.path.exists(LEDGER) else header
    today = datetime.date.today().isoformat()
    for r in rows:
        if f"| `{r['id']}` |" in text:
            continue
        text += f"| `{r['id']}` | {r['kind']} | [Poly Haven](https://polyhaven.com/a/{r['id']}) | {r['authors']} | CC0 | 不用 | {today} |\n"
    os.makedirs(os.path.dirname(LEDGER), exist_ok=True)
    with io.open(LEDGER, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def preview(ids, out, cell=256, cols=6):
    from PIL import Image, ImageDraw
    rows = (len(ids) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * cell, rows * (cell + 18)), (24, 24, 24))
    draw = ImageDraw.Draw(sheet)
    for i, a in enumerate(ids):
        x, y = (i % cols) * cell, (i // cols) * (cell + 18)
        try:
            data = get(f"https://cdn.polyhaven.com/asset_img/thumbs/{a}.png?height={cell}", binary=True)
            im = Image.open(io.BytesIO(data)).convert("RGBA")
            im.thumbnail((cell, cell))
            bg = Image.new("RGBA", im.size, (60, 60, 60, 255))
            sheet.paste(Image.alpha_composite(bg, im).convert("RGB"), (x + (cell - im.width) // 2, y))
        except Exception as e:  # noqa: BLE001
            draw.text((x + 4, y + 4), f"no thumb: {e}"[:40], fill=(255, 80, 80))
        draw.text((x + 4, y + cell + 2), a[:40], fill=(230, 230, 230))
    os.makedirs(os.path.dirname(out) or ".", exist_ok=True)
    sheet.save(out)
    print(f"preview {out} ({len(ids)} assets)")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("ids", nargs="+")
    ap.add_argument("--res", default="2k")
    ap.add_argument("--preview", help="只拼缩略图到这个文件，不下载")
    a = ap.parse_args()
    if a.preview:
        preview(a.ids, a.preview)
        return 0
    rows, failed = [], []
    for i in a.ids:
        try:
            r = fetch(i, a.res)
            rows.append(r)
            print(f"{r['id']}: {r['kind']} files +{r['downloaded']} ({r['bytes'] / 1e6:.1f} MB) masks={r['masks']} tris={r['polycount']}")
        except Exception as e:  # noqa: BLE001
            failed.append(i)
            print(f"{i}: FAILED {e}")
    ledger(rows)
    print(f"done: {len(rows)} ok, {len(failed)} failed {failed if failed else ''}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
