# 用法：errs.py <console get 的输出文件> [每条截到多少字]   不解析 JSON，直接用正则打印每条的 level 和 message（输出被截断、JSON 不完整时用）
import io,re,sys
s=io.open(sys.argv[1],encoding='utf-8',errors='replace').read()
n=int(sys.argv[2]) if len(sys.argv)>2 else 500
for m in re.finditer(r'"level":"(\w+)","message":"((?:[^"\\]|\\.)*)"', s):
    print(m.group(1),'|', m.group(2)[:n])
if '"level"' not in s: print(s[:1500])
