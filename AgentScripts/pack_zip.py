#!/usr/bin/env python
"""
把"调用轨迹 + 所有调用文件 + 游戏本体"打成一个 zip（交付 / 存档用）。只读工程，不碰编辑器。
  python AgentScripts/pack_zip.py [输出目录]        # 在项目根目录跑；默认输出到工程旁边的 FPS_gan_dist/

zip 里（外面套一层 FPS_gan_<版本>_<提交>/）：
  README.md                      这包里有什么、怎么玩、怎么打开工程（打包时现写的，带这次的提交号和文件数）
  MANIFEST.txt                   每个文件的大小
  1_call_trace/                  调用轨迹：SOP_TRACE.md、git 提交历史（每个提交动了哪些文件）、生成轨迹的脚本
  2_called_files/                所有调用文件：AgentScripts/、文档、子代理定义、还留着的一次性脚本
  3_game/FPS_gan_Windows/        打包好的程序（Build/ 里的；不带日志、截图和调试符号）
  3_game/FPS_gan_UnityProject/   整个工程 = HEAD 这次提交里跟踪的全部文件
  4_evidence/                    bot 和自检的日志（文档里引用的那些）

规矩：
  - 工程那一份只收 git 跟踪的文件，内容 = HEAD。工作区里改了没提交的文件用提交的版本，并在 README 里点名。
  - Build/ 是不是用当前代码打的，这里不管：打 zip 之前自己确认（看 Assembly-CSharp.dll 的时间晚于最后改的代码）。
  - 不收：.git（历史在 git_history.txt 里）、Library/（打开工程时重建）、会话记录、截图和审查用的图。
"""
import datetime
import glob
import io
import os
import re
import subprocess
import sys
import tempfile
import zipfile

STORED = (".png", ".jpg", ".jpeg", ".zip")   # 已经压过的，不再压一遍
BUILD_SKIP_DIRS = ("Autoplay", "Screenshots")
ONE_OFF_WORDS = ("FPS_gan", "HANDOFF", "SPEC.md", "CLAUDE.md", "AgentScripts", "Assets/", "SELFTEST", "CombatConfig")


def git(*args):
    return subprocess.run(["git", "-c", "core.quotepath=false"] + list(args), capture_output=True, check=True).stdout


def main():
    if not (os.path.isdir("Assets") and os.path.isdir(".git") and os.path.isfile("SPEC.md")):
        sys.exit("在项目根目录跑：python AgentScripts/pack_zip.py")
    out_dir = sys.argv[1] if len(sys.argv) > 1 else os.path.join("..", "FPS_gan_dist")
    head = git("rev-parse", "--short", "HEAD").decode().strip()
    branch = git("branch", "--show-current").decode().strip()
    subject = git("log", "-1", "--format=%s").decode("utf-8").strip()
    m = re.search(r"状态：(v[\d.]+)", io.open("SPEC.md", encoding="utf-8").read(2000))
    version = m.group(1) if m else "v0"
    top = f"FPS_gan_{version}_{head}"
    os.makedirs(out_dir, exist_ok=True)
    zip_path = os.path.abspath(os.path.join(out_dir, top + ".zip"))

    tracked = [p for p in git("ls-files", "-z").decode("utf-8").split("\0") if p]
    dirty = []
    status = [e for e in git("status", "--porcelain", "-z", "--untracked-files=no").decode("utf-8").split("\0") if e]
    i = 0
    while i < len(status):
        code, path = status[i][:2], status[i][3:]
        dirty.append(path)
        i += 2 if ("R" in code or "C" in code) else 1
    missing = [p for p in tracked if p not in dirty and not os.path.isfile(p)]
    if missing:
        sys.exit("这些跟踪的文件在工作区里没有：" + ", ".join(missing[:10]))

    entries = []     # (zip 里的路径, 磁盘上的文件 或 None, 内容 bytes 或 None)
    sections = {}    # 段名 → [文件数, 字节数]

    def add(section, arc, src=None, data=None):
        entries.append((arc, src, data))
        s = sections.setdefault(section, [0, 0])
        s[0] += 1
        s[1] += os.path.getsize(src) if src else len(data)

    # ---- 3_game/FPS_gan_UnityProject：HEAD 里跟踪的全部文件
    for p in tracked:
        arc = "3_game/FPS_gan_UnityProject/" + p
        if p in dirty:
            blob = git("cat-file", "blob", "HEAD:" + p)
            if blob.startswith(b"version https://git-lfs"):
                sys.exit(f"{p} 有没提交的改动，而它是 LFS 文件：先提交或者还原再打包")
            add("project", arc, data=blob)
        else:
            add("project", arc, src=p)

    # ---- 3_game/FPS_gan_Windows：打包好的程序
    if not os.path.isfile("Build/FPS_gan.exe"):
        sys.exit("没有 Build/FPS_gan.exe：先打一次包（CLAUDE.md 的'冒烟包'）")
    for base, dirs, files in os.walk("Build"):
        dirs[:] = sorted(d for d in dirs if not (base == "Build" and (d in BUILD_SKIP_DIRS or d.endswith("_DoNotShip"))))
        for f in sorted(files):
            if base == "Build" and (f.endswith(".log") or f == "build_result.txt"):
                continue
            src = os.path.join(base, f).replace("\\", "/")
            add("windows", "3_game/FPS_gan_Windows/" + src[len("Build/"):], src=src)
    built = datetime.datetime.fromtimestamp(os.path.getmtime("Build/FPS_gan_Data/Managed/Assembly-CSharp.dll"))
    code_files = [p for p in tracked if p.startswith("Assets/Scripts/") and p.endswith(".cs")]
    newest_code = max(code_files, key=os.path.getmtime)
    code_time = datetime.datetime.fromtimestamp(os.path.getmtime(newest_code))

    # ---- 1_call_trace
    add("trace", "1_call_trace/SOP_TRACE.md", src="SOP_TRACE.md")
    add("trace", "1_call_trace/trace_calls.py", src="AgentScripts/trace_calls.py")
    log = git("log", "--reverse", "--stat", "--stat-width=160", "--date=format:%Y-%m-%d %H:%M", "--format=%n=== %h  %ad%d%n%s%n%b")
    tags = git("tag", "-l", "--format=%(refname:short)  %(objectname:short)  %(subject)")
    add("trace", "1_call_trace/git_history.txt",
        data=("# git 提交历史（旧 → 新），每个提交动了哪些文件。分支 " + branch + "，HEAD " + head + "\n# 标签：\n").encode("utf-8")
        + b"".join(b"#   " + l + b"\n" for l in tags.split(b"\n") if l) + log)

    # ---- 2_called_files
    for p in tracked:
        if p.startswith("AgentScripts/"):
            add("called", "2_called_files/" + p, src=p)
        elif "/" not in p and p.endswith(".md"):
            add("called", "2_called_files/docs/" + p, src=p)
        elif p.startswith(".claude/"):
            add("called", "2_called_files/claude/" + p[len(".claude/"):], src=p)
        elif p.startswith("ArtReview/"):
            add("called", "2_called_files/" + p, src=p)
    first_commit = int(git("log", "--reverse", "--format=%at").split(b"\n")[0])
    in_sh = {os.path.basename(p) for p in tracked if p.startswith("AgentScripts/sh/")}
    one_off = [(f.replace("\\", "/"), "Temp_" + os.path.basename(os.path.dirname(f))) for f in sorted(glob.glob("Temp/art/*.py") + glob.glob("Temp/sop/*.py"))]
    for f in sorted(glob.glob(os.path.join(tempfile.gettempdir(), "*.py")) + glob.glob(os.path.join(tempfile.gettempdir(), "*.sh"))):
        if os.path.basename(f) in in_sh or os.path.getmtime(f) < first_commit:
            continue
        text = io.open(f, encoding="utf-8", errors="replace").read()
        if any(w in text for w in ONE_OFF_WORDS):
            one_off.append((f, "system_tmp"))
    for f, where in one_off:
        add("one_off", f"2_called_files/one_off/{where}/{os.path.basename(f)}", src=f)

    # ---- 4_evidence（现在就读进来：游戏开着的话，正在写的那份日志可能读不了，读不了就跳过）
    skipped = []
    for f, arc in [(f, "4_evidence/" + f.replace("\\", "/")) for f in sorted(glob.glob("Autoplay/*.log"))] + \
                  [(f, "4_evidence/packaged_run_logs/" + os.path.basename(f)) for f in sorted(glob.glob("Build/*.log"))]:
        try:
            add("evidence", arc, data=io.open(f, "rb").read())
        except OSError:
            skipped.append(f)

    def mb(n):
        return f"{n / 1e6:.1f} MB"

    n_cs = sum(1 for p in tracked if p.startswith("AgentScripts/") and p.endswith(".cs"))
    n_py = sum(1 for p in tracked if p.startswith("AgentScripts/") and p.endswith(".py"))
    n_sh = sum(1 for p in tracked if p.startswith("AgentScripts/") and p.endswith(".sh"))
    readme = f"""# FPS_gan {version} 交付包

打包时间 {datetime.datetime.now().strftime('%Y-%m-%d %H:%M')}；分支 `{branch}`，提交 `{head}`（{subject}）。
这个包由 `AgentScripts/pack_zip.py` 生成，只读工程，没有改任何东西。

## 三样东西在哪

| 你要的 | 在哪 | 有多少 |
|---|---|---|
| **调用轨迹** | `1_call_trace/` | {sections['trace'][0]} 个文件，{mb(sections['trace'][1])} |
| **所有调用文件** | `2_called_files/` | {sections['called'][0] + sections.get('one_off', [0, 0])[0]} 个文件，{mb(sections['called'][1] + sections.get('one_off', [0, 0])[1])} |
| **游戏本体**：能直接玩的程序 | `3_game/FPS_gan_Windows/` | {sections['windows'][0]} 个文件，{mb(sections['windows'][1])} |
| **游戏本体**：整个 Unity 工程 | `3_game/FPS_gan_UnityProject/` | {sections['project'][0]} 个文件，{mb(sections['project'][1])} |
| 日志（文档里引用的那些） | `4_evidence/` | {sections.get('evidence', [0, 0])[0]} 个文件，{mb(sections.get('evidence', [0, 0])[1])} |

每个文件的大小在 `MANIFEST.txt`。

## 1_call_trace/ —— 调用轨迹

- `SOP_TRACE.md`：做这个游戏时实际跑过的调用。§2 每种关键调用的次数（unity-pipeline 命令、`script run` 的入口、Blender / python 脚本、辅助脚本、打包后的程序、git）；§3 碰过的文件（写 / 改 / 读 / 跑各多少次）；§4 按提交分段的轨迹，夹着你当时发来的话；§5 `AgentScripts/` 每个文件的入口和说明。**它的局限写在它自己的 §1 里**（最早 15 个提交没有记录、辅助脚本里的调用是按现在的脚本内容算的）。
- `git_history.txt`：全部提交（旧 → 新），每个提交的说明和动了哪些文件。
- `trace_calls.py`：生成 `SOP_TRACE.md` 的脚本。它读的是 Claude Code 的会话记录（`~/.claude/projects/C--Users-Lenovo-FPS-gan/*.jsonl`），**会话记录没有放进这个包**（一百多 MB，里面是全部对话原文）。

## 2_called_files/ —— 所有调用文件

- `AgentScripts/`：{n_cs} 个编辑器脚本（`.cs`，用 `unity command "script run" --file … --entry …` 跑）、{n_py} 个 python 脚本（美术流水线在 `art/`）、{n_sh} 个辅助 shell 脚本（`sh/`）。每个是干什么的：`SOP_TRACE.md` §5，或者 `docs/CLAUDE.md` 的"反馈闭环"。
- `docs/`：`CLAUDE.md`（规矩、流程、工具用法）、`HANDOFF.md`（做到哪了、下一步）、`SPEC.md`（设计和每一版的变更记录）、`ART.md` / `ART_BIBLE.md` / `ART_PLAN.md`（美术规范和方案）、`立项卡.md`、`SOP_TRACE.md`。
- `claude/agents/art-supervisor.md`：美术审查员子代理的定义。`ArtReview/`：两轮美术审查的结论和量的数（图没有放进来）。
- `one_off/`：还留在磁盘上的一次性脚本（改文件的补丁、画布局图、比对结果；{sections.get('one_off', [0, 0])[0]} 个）。它们只是过程，不属于流水线，很多依赖当时的文件内容，**不能重跑**。
- 这些脚本都按"在工程根目录下"写的相对路径：要跑，用 `3_game/FPS_gan_UnityProject/` 里的那一份（内容相同）。

## 3_game/FPS_gan_Windows/ —— 直接玩

双击 `FPS_gan.exe`（Windows 64 位）。这个程序是 {built.strftime('%Y-%m-%d %H:%M')} 打的；工程里最后改的代码是 `{newest_code}`（{code_time.strftime('%m-%d %H:%M')}）。

| 键 | 动作 |
|---|---|
| WASD / Shift / Ctrl / 空格 | 移动 / 冲刺 / 蹲 / 跳 |
| 左键 / 右键 / R | 射击 / 开镜 / 换弹 |
| 1 / 2 / 3 | 步枪 / 空投来的武器 |
| E（按住） | 切 relay、登船、扶起倒地的队友 |
| F | 猛击 / 弹反 / 按住处决 |
| G / T / H / L | EMP 手雷 / 瞬移信标 / 治疗针 / 手电 |
| Q（按住）或 Z X C V B | 指令轮盘，或直接下令：跟随 / 坚守 / 集火 / 保护 / 协助 |
| `[` / `]` / `\\` | 鼠标灵敏度：降低 / 提高 / 回到 1.0× |
| R（倒下之后）/ F5 | 重开一局 |

命令行参数（自动化用）：`-selftest`（跑整套自检，约 6 分半）、`-autoplay`（bot 打一局）、`-mute`、`-quitwhendone`、`-only relay,command`、`-order BC`。

## 3_game/FPS_gan_UnityProject/ —— 整个工程

- 用 **Unity 6000.3.5f2**（HDRP 17.3.0）打开这个目录；游戏场景是 `Assets/Scenes/Bootstrap.unity`。
- 包里没有 `Library/`：第一次打开要联网取包（都来自 Unity 官方仓库）并重新导入全部素材，要等比较久。
- 模型和贴图是真文件（不是 Git LFS 的指针）。没有 `.git`：提交历史看 `1_call_trace/git_history.txt`。
- 跑 `AgentScripts/` 里的东西还需要：`unity` 命令行（unity-pipeline）、Python 3（`art/sheet.py` 要 Pillow）、Git Bash（`sh/*.sh`）、Blender 4.2（`art/gen_props.py`；文档里写的路径是 `C:/Users/Lenovo/FPS_gan_tools/blender-4.2.23-windows-x64/`，没有放进这个包）。
- 从哪看起：`CLAUDE.md` → `HANDOFF.md` §0 → `SPEC.md` 文末的变更记录。

## 要知道的几件事

- {version} 是分支 `{branch}` 上的版本，**v0.9.5 之后的几版你都还没有试玩确认**；`main` 还停在 v0.9.4（标签 `m2-accepted`）。
- "一套 SOP"只做了一半：调用轨迹和脚本入库做了，**单独的 SOP 文档没有写，"照着从头重跑一遍看结果一不一样"也没有验证**。`sh/` 下的 shell 脚本搬进工程之后只做了语法检查，没有从新位置整套跑过。
- 没放进来的：会话记录、`Screenshots/` 和 `ArtReview/` 里的图（约 480 MB）、`Library/`、Blender。
"""
    if dirty:
        readme += "- 打包时工作区里这些文件有没提交的改动，包里用的是**提交的版本**：" + "、".join(f"`{p}`" for p in dirty) + "。\n"
    add("meta", "README.md", data=readme.encode("utf-8"))
    manifest = "\n".join(f"{(os.path.getsize(src) if src else len(data)):>12}  {arc}" for arc, src, data in sorted(entries)) + "\n"
    add("meta", "MANIFEST.txt", data=manifest.encode("utf-8"))

    tmp_path = zip_path + ".part"
    with zipfile.ZipFile(tmp_path, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
        for arc, src, data in entries:
            how = zipfile.ZIP_STORED if arc.lower().endswith(STORED) else zipfile.ZIP_DEFLATED
            if src:
                zf.write(src, top + "/" + arc, compress_type=how)
            else:
                zf.writestr(zipfile.ZipInfo(top + "/" + arc, date_time=datetime.datetime.now().timetuple()[:6]), data, compress_type=how)
    with zipfile.ZipFile(tmp_path) as zf:
        bad = zf.testzip()
        names = set(zf.namelist())
    if bad or len(names) != len(entries):
        sys.exit(f"zip 校验没过：坏文件={bad} 条目={len(names)} 应有={len(entries)}（留在 {tmp_path}）")
    os.replace(tmp_path, zip_path)

    print("zip:", zip_path)
    print(f"size: {mb(os.path.getsize(zip_path))}  entries: {len(entries)}  crc: ok")
    for k, (n, b) in sections.items():
        print(f"  {k:9s} {n:5d} files  {mb(b)}")
    print(f"build: Assembly-CSharp.dll {built:%m-%d %H:%M}  newest code: {newest_code} {code_time:%m-%d %H:%M}  " + ("OK" if built >= code_time else "!! 包比代码旧"))
    if dirty:
        print("uncommitted (packed the committed version):", ", ".join(dirty))
    if skipped:
        print("skipped (could not read):", ", ".join(skipped))


if __name__ == "__main__":
    main()
