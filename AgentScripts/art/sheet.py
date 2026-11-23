"""把固定机位的截图拼成一张 2 × 2 的对比图，方便一次看完。
  python AgentScripts/art/sheet.py <目录> <前缀> <输出.png> <机位关键字> ...（最多 4 个）"""
import glob, os, sys
from PIL import Image
d, prefix, out, keys = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4:]
files = sorted(glob.glob(os.path.join(d, prefix + "_*.png")))
pick = [f for k in keys for f in files if k in os.path.basename(f)][:4]
w, h = 960, 540
sheet = Image.new("RGB", (w * 2, h * ((len(pick) + 1) // 2)))
for i, f in enumerate(pick):
    sheet.paste(Image.open(f).convert("RGB").resize((w, h), Image.LANCZOS), ((i % 2) * w, (i // 2) * h))
sheet.save(out)
print(out, [os.path.basename(f) for f in pick])
