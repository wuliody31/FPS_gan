#!/usr/bin/env python
"""
把做这个游戏时的"调用轨迹"从 Claude Code 的会话记录和 git 历史里挖出来，生成 SOP_TRACE.md。
  python AgentScripts/trace_calls.py                 # 读 ~/.claude/projects/C--Users-Lenovo-FPS-gan/*.jsonl，写项目根目录的 SOP_TRACE.md
  python AgentScripts/trace_calls.py <会话记录目录> <输出.md>

做的事：
  1. 读所有会话记录里的工具调用（按调用 id 去重——续接会话时旧记录会被抄进新文件）；
  2. 把每条 Bash 命令拆成"关键调用"：unity-pipeline 的命令、script run 的入口、Blender / python 脚本、辅助 shell 脚本、打包后的程序、git；
     能展开的都展开了：`for s in A B; do … $s.Run` 这类字面量循环、`t() { … "$1" }; t Tune.Set …` 这类 shell 函数、辅助脚本里面的调用；
  3. 统计每种调用的次数、每个文件被写 / 改 / 读 / 跑了多少次；
  4. 按 git 提交把调用分段：每个提交前面跑过哪些关键调用（按第一次出现的顺序，带次数），夹着用户当时发来的话；
  5. 附一份 AgentScripts/ 的清单（每个文件的入口和头一句说明，直接从文件里读）。
只读会话记录和 git 历史，不碰编辑器。会话记录不在版本库里，换一台机器跑不出同样的结果——所以生成的 SOP_TRACE.md 是提交进版本库的。
"""
import collections
import datetime
import glob
import io
import json
import os
import re
import subprocess
import sys

SESSIONS = sys.argv[1] if len(sys.argv) > 1 else os.path.expanduser("~/.claude/projects/C--Users-Lenovo-FPS-gan")
OUT = sys.argv[2] if len(sys.argv) > 2 else "SOP_TRACE.md"
ROOTS = ("C:/Users/Lenovo/FPS_gan/", "/c/Users/Lenovo/FPS_gan/")
POLLING = {"unity:script recompile_status", "unity:build status", "unity:console status", "unity:console clear", "unity:console get"}
# 辅助脚本从 /tmp 搬进了 AgentScripts/sh/：轨迹里按搬家之后的名字记
SH_HOME = "AgentScripts/sh/"


def epoch(ts):
    return datetime.datetime.strptime(ts[:19], "%Y-%m-%dT%H:%M:%S").replace(tzinfo=datetime.timezone.utc).timestamp()


def local(t):
    return datetime.datetime.fromtimestamp(t).strftime("%m-%d %H:%M")


def rel(path):
    path = path.replace("\\", "/")
    for m in ROOTS:
        if path.startswith(m):
            return path[len(m):]
    return path


def helper(path):
    """辅助脚本的规范名：/tmp/x.sh 和 AgentScripts/sh/x.sh 是同一个东西。"""
    name = os.path.basename(path)
    return SH_HOME + name if os.path.exists(SH_HOME + name) else path


def expand_loops(cmd):
    """`for v in A B C; do 身体; done`（列表是字面量）→ 身体按每个值各抄一遍。"""
    rx = re.compile(r'for (\w+) in ((?:[^;$`\n]|\\\n)+?); do (.*?); ?done', re.S)
    for _ in range(4):
        m = rx.search(cmd)
        if not m:
            break
        var, items, body = m.group(1), m.group(2).split(), m.group(3)
        if len(items) > 12 or any(c in m.group(2) for c in "$(`*"):
            cmd = cmd[:m.start()] + body + cmd[m.end():]
            continue
        cmd = cmd[:m.start()] + " ; ".join(re.sub(r'\$\{?' + var + r'\}?', it.strip('"\''), body) for it in items) + cmd[m.end():]
    return cmd


RX_FUNC = re.compile(r'\b(\w+)\(\) \{\s(.*?);\s*\}', re.S)
RX_ARG = r"""(?:'[^']*'|"(?:[^"\\]|\\.)*"|[^\s;|&<>()'"]+)"""


def expand_functions(cmd):
    """`f() { … --file "$1" --entry "$2" ${3:+--args "$3"} … }; f X Y '[1]'` → 每一次调用就地换成函数体，$1 $2 … 换成这次调用的参数。
    只管函数体里有 unity command 的；调用只认命令位置上的（行首，; & | ( 之后，if / then / else / do / ! 之后）。"""
    pos = 0
    for _ in range(8):
        m = RX_FUNC.search(cmd, pos)
        if not m:
            break
        name, body = m.group(1), m.group(2)
        if "unity command" not in body or not re.search(r'\$\{?[1-9]', body):
            pos = m.end()
            continue

        def call(c):
            args = [a[1:-1] if a[0] in "'\"" else a for a in re.findall(RX_ARG, c.group(2))]
            b = re.sub(r'\$\{([1-9]):\+(.*?)\}', lambda p: p.group(2) if int(p.group(1)) <= len(args) else "", body)
            return c.group(1) + re.sub(r'\$\{?([1-9])\}?', lambda p: args[int(p.group(1)) - 1] if int(p.group(1)) <= len(args) else "", b)

        head = cmd[:m.start()]
        cmd = head + re.sub(r'((?:^|[;&|(]|\b(?:if|then|else|do)\b|!)[ \t]*)' + re.escape(name) + r'\b((?:[ \t]+' + RX_ARG + r')*)',
                            call, cmd[m.end():], flags=re.M)
        pos = len(head)
    return cmd


RX_RUN = re.compile(r'unity command "script run" --file "?(\S+?\.cs)"? --entry "?([\w$.{}]+)"?')
RX_UNITY = re.compile(r'unity command "([a-z_.]+(?: [a-z_]+)?)"')
RX_CLI = re.compile(r'\bunity (open|editors|processes)\b')
RX_BLENDER = re.compile(r'(?:blender(?:\.exe)?"?|"\$B(?:L)?")\s+-b\s+--python\s+(\S+?\.py)\s+--\s+"?(\S+?)"?((?:\s+[a-z_]+\b)*)')
RX_PY = re.compile(r'(?<![\w/-])python[\d.]*(?:\s+-[A-Za-z]+)*\s+((?:AgentScripts|Temp|/tmp)/\S+?\.py)')
RX_SH = re.compile(r'(?:\bbash\s+|\$\(|^|[;&|]\s*)((?:/tmp|AgentScripts/sh)/\w+\.sh)')
RX_EXE = re.compile(r'FPS_gan\.exe"?\s+(-selftest|-autoplay)')
RX_GIT = re.compile(r'\bgit (commit|tag -a|tag (?!-)[a-z0-9.-]+ |merge|fetch \. \S+|checkout -b|lfs)')
RX_KILL = re.compile(r'\btaskkill\b|Stop-Process')


def key_calls(command, helper_calls, depth=0):
    """一条 Bash 命令里的关键调用，按出现的先后：[(键, 文件或 None)]。"""
    cmd = expand_functions(expand_loops(command))
    found = []
    blender_spans = []
    for m in RX_BLENDER.finditer(cmd):
        script = m.group(1)
        where = "→项目" if "Assets/Art/Generated" in m.group(2) else "→Temp（预览）" if "Temp/" in m.group(2) else ""
        jobs = " ".join(m.group(3).split()) if os.path.basename(script) == "gen_props.py" else ""
        found.append((m.start(), "blender:" + os.path.basename(script) + where + (f" [{jobs}]" if jobs else ""), script))
        blender_spans.append((m.start(), m.end()))
    for m in RX_RUN.finditer(cmd):
        entry = m.group(2)
        found.append((m.start(), "run:" + entry if "$" not in entry else "run:（" + os.path.basename(m.group(1))[:-3] + " 的某个入口，变量）", rel(m.group(1))))
    for m in RX_UNITY.finditer(cmd):
        if m.group(1) != "script run":
            found.append((m.start(), "unity:" + m.group(1).replace("editor.playmode", "editor playmode"), None))
    for m in RX_CLI.finditer(cmd):
        found.append((m.start(), "unity:(cli) " + m.group(1), None))
    for m in RX_PY.finditer(cmd):
        if not any(a <= m.start() < b for a, b in blender_spans):
            found.append((m.start(), "py:" + rel(m.group(1)), rel(m.group(1))))
    for m in RX_SH.finditer(cmd):
        h = helper(m.group(1))
        found.append((m.start(1), "sh:" + h, h))
        if depth < 3:
            for i, (k, p) in enumerate(helper_calls.get(os.path.basename(h), [])):
                found.append((m.start(1) + 0.001 * (i + 1), k, p))
    for m in RX_EXE.finditer(cmd):
        found.append((m.start(), "exe:FPS_gan.exe " + m.group(1), "Build/FPS_gan.exe"))
    for m in RX_GIT.finditer(cmd):
        found.append((m.start(), "git:" + m.group(1).split()[0], None))
    for m in RX_KILL.finditer(cmd):
        found.append((m.start(), "os:结束卡住的进程", None))
    return [(k, p) for _, k, p in sorted(found, key=lambda f: f[0])]


def helper_bodies():
    """辅助脚本各自里面的关键调用（脚本调脚本的，展开三层）。"""
    bodies = {os.path.basename(f): io.open(f, encoding="utf-8", errors="replace").read() for f in glob.glob(SH_HOME + "*.sh")}
    calls = {}
    for _ in range(3):
        for name, body in bodies.items():
            # 搬家之后它们互相用 "$HERE/x.sh" 调用：换回看得见的路径再认
            body = re.sub(r'^\s*#.*$', '', body, flags=re.M).replace('"$HERE/', SH_HOME)
            calls[name] = [(k, p) for k, p in key_calls(body, calls, depth=1)]
    return calls


def inventory():
    """AgentScripts/ 下每个文件：入口和头一句说明，直接从文件里读。"""
    rows = []
    for f in sorted(glob.glob("AgentScripts/*.cs")):
        s = io.open(f, encoding="utf-8", errors="replace").read()
        entries = re.findall(r'^\s+public static \S+ ([A-Z]\w*)\(', s, re.M)
        m = re.search(r'/// <summary>\s*\n\s*/// (.+)', s) or re.search(r'/// <summary>(.+?)</summary>', s)
        cls = re.search(r'public static class (\w+)', s)
        rows.append((f.replace("\\", "/"), "、".join(f"`{(cls.group(1) if cls else '?')}.{e}`" for e in entries) or "—", (m.group(1).strip() if m else "")[:130]))
    for f in sorted(glob.glob("AgentScripts/*.py") + glob.glob("AgentScripts/art/*.py") + glob.glob(SH_HOME + "*")):
        s = io.open(f, encoding="utf-8", errors="replace").read()
        doc = []
        for l in s.split("\n")[:10]:
            if l.startswith("#!"):
                continue
            # 只要头上的注释 / 文档字符串：shell 脚本碰到第一行不是注释的就停，python 碰到 import 或赋值就停
            if (f.endswith(".sh") and not l.startswith("#")) or re.match(r'(import|from) |\w+ ?=', l):
                break
            if l.strip(' "#'):
                doc.append(l.strip(' "#'))
        usage = next((l for l in doc if re.search(r'用法|python |blender|\.sh ', l)), "")
        about = next((l for l in doc if l != usage), "")
        if usage and not about and re.search(r'\S {3,}\S', usage):
            usage, about = re.split(r' {3,}', usage, maxsplit=1)
        rows.append((f.replace("\\", "/"), ("`" + usage[:120] + "`") if usage else "—", about[:130]))
    return rows


def main():
    hc = helper_bodies()
    files = sorted(glob.glob(os.path.join(SESSIONS, "*.jsonl")), key=os.path.getmtime)
    seen, calls, tools, prompts, sessions, agents = set(), [], collections.Counter(), [], [], []
    touched = collections.defaultdict(collections.Counter)
    unresolved = 0
    for fn in files:
        first = last = None
        n = 0
        for line in io.open(fn, encoding="utf-8"):
            try:
                r = json.loads(line)
            except Exception:
                continue
            ts = r.get("timestamp")
            if ts:
                first = first or ts
                last = ts
            kind = r.get("type")
            if kind == "assistant":
                for b in r.get("message", {}).get("content", []) or []:
                    if not isinstance(b, dict) or b.get("type") != "tool_use" or b.get("id") in seen:
                        continue
                    seen.add(b.get("id"))
                    n += 1
                    name, inp = b["name"].split("__")[-1], b.get("input", {}) or {}
                    tools[name] += 1
                    t = epoch(ts) if ts else 0
                    if name == "Bash":
                        for i, (key, path) in enumerate(key_calls(inp.get("command", ""), hc)):
                            calls.append((t + i * 1e-4, key))
                            unresolved += "变量）" in key
                            if path:
                                touched[path]["跑"] += 1
                    elif name in ("Write", "Edit", "NotebookEdit") and inp.get("file_path"):
                        touched[rel(inp["file_path"])]["写" if name == "Write" else "改"] += 1
                    elif name == "Read" and inp.get("file_path"):
                        touched[rel(inp["file_path"])]["读"] += 1
                    elif name == "Agent":
                        agents.append((t, inp.get("subagent_type") or "general-purpose", inp.get("description", "")))
            elif kind in ("user", "queue-operation") and ts:
                text = r.get("message", {}).get("content") if kind == "user" else (r.get("content") if r.get("operation") == "enqueue" else None)
                if not isinstance(text, str):
                    continue
                text = re.sub(r"<([a-z-]+)>.*?</\1>", "", text, flags=re.S).strip()
                text = re.sub(r"^\[Image[^\]]*\]\s*", "", text).strip()
                sig = (int(epoch(ts)) // 300, text[:40])
                if text and not text.startswith(("<task-notification", "Caveat:", "[Request interrupted")) and sig not in seen:
                    seen.add(sig)
                    prompts.append((epoch(ts), text))
        sessions.append((os.path.basename(fn)[:8], first, last, n, os.path.getsize(fn)))
    calls.sort()
    prompts.sort()

    log = subprocess.run(["git", "log", "--reverse", "--format=%h\t%at\t%s"], capture_output=True).stdout.decode("utf-8", "replace").strip().split("\n")
    commits = [(h, int(at), s) for h, at, s in (l.split("\t", 2) for l in log if l.count("\t") >= 2)]
    tags = subprocess.run(["git", "tag", "-l", "--format=%(refname:short)\t%(objectname:short)"], capture_output=True).stdout.decode("utf-8", "replace").split("\n")
    tag_of = {}
    for line in tags:
        if "\t" in line:
            name, obj = line.split("\t")
            target = subprocess.run(["git", "rev-list", "-n", "1", "--abbrev-commit", name], capture_output=True).stdout.decode().strip()
            tag_of[target[:7]] = name

    out = []
    w = out.append
    w("# SOP_TRACE.md — 调用轨迹（脚本生成，不要手改）")
    w("")
    w("> 由 `python AgentScripts/trace_calls.py` 从 Claude Code 的会话记录和 git 历史生成。这些调用各是干什么的、按什么顺序用，见 `CLAUDE.md` 的“反馈闭环”和“美术是怎么接进来的”（单独的一份 SOP 文档还没写）。")
    w(f"> 生成时间 {datetime.datetime.now().strftime('%Y-%m-%d %H:%M')}，时间都是本机时间。会话记录不在版本库里，所以这份文件是提交的。")
    w("")
    w("## 1. 数据来源和它的局限")
    w("")
    w("| 会话 | 起 | 止 | 新的工具调用 | 记录大小 |")
    w("|---|---|---|---|---|")
    for sid, first, last, n, size in sessions:
        w(f"| `{sid}` | {local(epoch(first)) if first else '—'} | {local(epoch(last)) if last else '—'} | {n} | {size / 1e6:.1f} MB |")
    first_call = min((t for t, _ in calls), default=0)
    early = [c for c in commits if c[1] < first_call]
    w("")
    w(f"- 一共 **{sum(tools.values())} 次工具调用**（按调用 id 去重）：" + "、".join(f"{k} {v}" for k, v in tools.most_common()) + "。")
    w(f"- 从 {tools['Bash']} 条 Bash 命令里认出 **{len(calls)} 次关键调用**、{len(set(k for _, k in calls))} 种。")
    w(f"- git 提交 {len(commits)} 个。**最早的 {len(early)} 个（{local(early[0][1])} – {local(early[-1][1])}，M0 / M1 / tension-pass）早于现存最早的会话记录**：那一段没有调用记录，§4 里只有提交说明。")
    w("- 认不出来的：命令里靠变量传的入口（" + str(unresolved) + " 次，记成\"变量\"）；管道和 heredoc 里临时写的 python（改文件用的一次性补丁，不算流水线）；编辑器里用户自己点的操作（会话记录里没有）。")
    w("- 辅助脚本（`AgentScripts/sh/*.sh`）当时放在 `/tmp` 下，这里按搬进版本库之后的名字记；它们里面的调用也展开算进来了（按现在脚本的内容，不是当时的）。脚本里带条件的调用也按一次算，所以 `unity:capture game_view` 偏多（`botrun.sh` 只有给了截图前缀才截图），轮询循环里的 `console get` 只算一次、偏少。")
    w("")
    w("## 2. 关键调用的次数")
    w("")
    count = collections.Counter(k for _, k in calls)
    base = collections.Counter()
    for k, v in count.items():
        base[re.sub(r"(→\S+)? \[.*\]$", r"\1", k)] += v
    groups = [("unity-pipeline 命令", ("unity:",)), ("编辑器脚本（`script run` 的入口）", ("run:",)), ("Blender", ("blender:",)), ("python 脚本", ("py:",)),
              ("辅助 shell 脚本、打包后的程序、git、系统", ("sh:", "exe:", "git:", "os:"))]
    for title, prefix in groups:
        rows = [(k, v) for k, v in base.most_common() if k.startswith(prefix)]
        temp = [(k, v) for k, v in rows if k.startswith(("py:Temp/", "py:/tmp/"))]
        rows = [(k, v) for k, v in rows if (k, v) not in temp]
        w(f"**{title}**（{sum(v for _, v in rows) + sum(v for _, v in temp)} 次）")
        w("")
        w("| 调用 | 次数 |")
        w("|---|---|")
        for k, v in rows:
            w(f"| `{k}` | {v} |")
        if temp:
            w(f"| `Temp/` 和 `/tmp` 下的一次性脚本（{len(temp)} 个：改文件的补丁、画布局图、比对结果） | {sum(v for _, v in temp)} |")
        w("")
    jobs = collections.Counter()
    for k, v in count.items():
        m = re.search(r"gen_props\.py→项目 \[(.*)\]$", k)
        if m:
            for j in m.group(1).split():
                jobs[j] += v
    if jobs:
        w("`gen_props.py` 往项目里生成时点过的任务名：" + "、".join(f"`{j}` ×{n}" for j, n in jobs.most_common()) + "。")
        w("")
    w("## 3. 碰过的文件")
    w("")
    w("写 = 整个写出来（Write），改 = 局部改（Edit），读 = 读进上下文（Read），跑 = 被命令执行。次数来自会话记录；脚本自己读写的文件（比如 `ArtKit.Build` 写出来的 prefab）不在里面：那些生成物在 `Assets/Art/Prefabs/`、`Assets/Art/Generated/`、`Assets/Data/`、`Assets/Scenes/` 下。")
    w("")

    def table(title, pick, limit=300):
        rows = [(p, c) for p, c in touched.items() if pick(p)]
        rows.sort(key=lambda pc: (-(pc[1]["写"] + pc[1]["改"] + pc[1]["跑"]), -pc[1]["读"], pc[0]))
        if not rows:
            return
        w(f"**{title}**（{len(rows)} 个）")
        w("")
        w("| 文件 | 写 | 改 | 读 | 跑 |")
        w("|---|---|---|---|---|")
        for p, c in rows[:limit]:
            w(f"| `{p}` | {c['写'] or ''} | {c['改'] or ''} | {c['读'] or ''} | {c['跑'] or ''} |")
        if len(rows) > limit:
            rest = rows[limit:]
            w(f"| …另有 {len(rest)} 个 | {sum(c['写'] for _, c in rest)} | {sum(c['改'] for _, c in rest)} | {sum(c['读'] for _, c in rest)} | {sum(c['跑'] for _, c in rest)} |")
        w("")

    in_repo = lambda p: not re.match(r"^(/|[A-Za-z]:)", p)
    table("文档", lambda p: in_repo(p) and p.endswith(".md") and "/" not in p)
    table("编辑器脚本和流水线脚本（`AgentScripts/`）", lambda p: p.startswith("AgentScripts/"))
    table("游戏代码（`Assets/Scripts/`）", lambda p: p.startswith("Assets/Scripts/"))
    table("数据、工程设置、子代理", lambda p: in_repo(p) and (p.startswith(("Assets/Data/", "Assets/Settings/", "ProjectSettings/", "Packages/", ".claude/", "Assets/Art/")) or p in (".gitignore", ".gitattributes")))
    table("打包后的程序", lambda p: p.startswith("Build/") and p.endswith(".exe"))
    table("截图、日志（读来看结果的）", lambda p: in_repo(p) and p.endswith((".png", ".jpg", ".jpeg", ".log")) or p.startswith(("Screenshots/", "Autoplay/")), limit=12)
    table("`Temp/` 和 `/tmp` 下的一次性东西（补丁脚本、草稿、预览图；会丢，只是过程）", lambda p: p.startswith(("Temp/", "/tmp/")) or re.match(r"^[A-Za-z]:/Users/\w+/AppData/Local/Temp/", p) is not None, limit=12)
    table("项目外面的（会话记录、记忆、别处的文件）", lambda p: not in_repo(p) and not p.startswith("/tmp/") and "AppData/Local/Temp" not in p, limit=12)
    if agents:
        w("**子代理**")
        w("")
        for t, kind, desc in agents:
            w(f"- {local(t)} `{kind}`：{desc}")
        w("")

    w("## 4. 按提交分段的调用轨迹")
    w("")
    w("每个提交前面（上一个提交之后）跑过的关键调用，按第一次出现的顺序，`×n` 是次数。轮询类的（`recompile_status` / `build status` / `console …`）不列。`▸` 是用户当时发来的话（截短）；🏷 是打了标签的验收点。")
    w("")
    ci = pi = 0
    prev = 0
    bounds = commits + [("未提交", int(datetime.datetime.now().timestamp()) + 60, "最后一个提交之后（包括生成这份文件的这次会话）")]
    for h, at, subject in bounds:
        seg = []
        while ci < len(calls) and calls[ci][0] <= at + 30:
            seg.append(calls[ci][1])
            ci += 1
        said = []
        while pi < len(prompts) and prompts[pi][0] <= at:
            said.append(prompts[pi])
            pi += 1
        order = collections.OrderedDict()
        for k in seg:
            k = re.sub(r"(→\S+)? \[.*\]$", r"\1", k)
            if k not in POLLING and not k.startswith(("py:Temp/", "py:/tmp/")):
                order[k] = order.get(k, 0) + 1
        temp = sum(1 for k in seg if k.startswith(("py:Temp/", "py:/tmp/")))
        if h == "未提交" and not order and not said:
            continue
        tag = f" 🏷 `{tag_of[h]}`" if h in tag_of else ""
        w(f"### {local(at) if h != '未提交' else '—'} `{h}`{tag} {subject[:100]}")
        for t, text in said:
            one = " ".join(text.split())
            w(f"- ▸ {local(t)} 用户：{one[:120]}{'…' if len(one) > 120 else ''}")
        if order:
            w("- " + " → ".join(f"`{k}`" + (f" ×{n}" if n > 1 else "") for k, n in order.items()) + (f"（另有 {temp} 次一次性补丁脚本）" if temp else ""))
        elif at < first_call:
            w("- （早于现存的会话记录）")
        else:
            w("- （只改了文件" + (f"，{temp} 次一次性补丁脚本" if temp else "") + "；没有关键调用）")
        w("")
        prev = at

    w("## 5. `AgentScripts/` 清单（直接从文件里读的）")
    w("")
    w("| 文件 | 入口 / 用法 | 头一句说明 |")
    w("|---|---|---|")
    for f, entry, about in inventory():
        w(f"| `{f}` | {entry} | {about} |")
    w("")
    io.open(OUT, "w", encoding="utf-8", newline="\n").write("\n".join(out) + "\n")
    print(f"sessions={len(sessions)} toolCalls={sum(tools.values())} keyCalls={len(calls)} distinct={len(count)} unresolved={unresolved} files={len(touched)} prompts={len(prompts)} commits={len(commits)} -> {OUT} ({len(out)} lines)")


if __name__ == "__main__":
    main()
