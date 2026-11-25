# 用法：readlog.py <console get 的输出文件> [标签...]
# 打印 message 里含任一标签的行，以及所有 error / warn。
import json, io, sys

tags = sys.argv[2:] or ['SELFTEST']
s = io.open(sys.argv[1], encoding='utf-8', errors='replace').read()
i = s.index('{', s.index('console get'))
# 只解析第一个 JSON 对象：带参数调用时（--tail 600），结果后面还跟着一段参数 JSON
d, _ = json.JSONDecoder().raw_decode(s[i:])
for e in d.get('entries', []):
    m = e['message']
    if any(t in m for t in tags) or e['level'] in ('error', 'warn'):
        print(e['level'], '|', m[:760])
print('-- entries:', len(d.get('entries', [])), 'counts:', d.get('counts'))
