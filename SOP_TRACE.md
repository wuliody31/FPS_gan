# SOP_TRACE.md — 调用轨迹（脚本生成，不要手改）

> 由 `python AgentScripts/trace_calls.py` 从 Claude Code 的会话记录和 git 历史生成。这些调用各是干什么的、按什么顺序用，见 `CLAUDE.md` 的“反馈闭环”和“美术是怎么接进来的”（单独的一份 SOP 文档还没写）。
> 生成时间 2026-11-26 10:35，时间都是本机时间。会话记录不在版本库里，所以这份文件是提交的。

## 1. 数据来源和它的局限

| 会话 | 起 | 止 | 新的工具调用 | 记录大小 |
|---|---|---|---|---|
| `df3986ba` | 11-16 14:18 | 11-16 14:49 | 69 | 1.6 MB |
| `7ef5cec2` | 11-16 14:18 | 11-18 10:57 | 692 | 19.3 MB |
| `77fc956f` | 11-18 11:03 | 11-18 11:29 | 88 | 1.3 MB |
| `3a95eaa8` | 11-19 12:42 | 11-20 16:06 | 570 | 17.3 MB |
| `a74fa999` | 11-18 11:03 | 11-20 16:14 | 612 | 19.2 MB |
| `297e82bb` | 11-20 16:18 | 11-23 15:08 | 470 | 24.5 MB |
| `714878b7` | 11-23 15:16 | 11-25 17:37 | 530 | 43.2 MB |
| `2c810524` | 11-25 17:40 | 11-26 10:35 | 148 | 2.3 MB |

- 一共 **3179 次工具调用**（按调用 id 去重）：Bash 1619、Edit 600、Read 435、Write 128、TaskUpdate 119、Grep 105、TaskCreate 78、TaskOutput 52、WebSearch 26、Glob 7、WebFetch 4、TaskList 3、Agent 2、TaskStop 1。
- 从 1619 条 Bash 命令里认出 **2792 次关键调用**、138 种。
- git 提交 71 个。**最早的 15 个（11-13 15:08 – 11-16 14:17，M0 / M1 / tension-pass）早于现存最早的会话记录**：那一段没有调用记录，§4 里只有提交说明。
- 认不出来的：命令里靠变量传的入口（0 次，记成"变量"）；管道和 heredoc 里临时写的 python（改文件用的一次性补丁，不算流水线）；编辑器里用户自己点的操作（会话记录里没有）。
- 辅助脚本（`AgentScripts/sh/*.sh`）当时放在 `/tmp` 下，这里按搬进版本库之后的名字记；它们里面的调用也展开算进来了（按现在脚本的内容，不是当时的）。脚本里带条件的调用也按一次算，所以 `unity:capture game_view` 偏多（`botrun.sh` 只有给了截图前缀才截图），轮询循环里的 `console get` 只算一次、偏少。

## 2. 关键调用的次数

**unity-pipeline 命令**（1127 次）

| 调用 | 次数 |
|---|---|
| `unity:script recompile_status` | 219 |
| `unity:console clear` | 187 |
| `unity:console get` | 138 |
| `unity:editor playmode stop` | 131 |
| `unity:editor playmode start` | 128 |
| `unity:script recompile` | 89 |
| `unity:capture game_view` | 81 |
| `unity:console status` | 61 |
| `unity:build status` | 25 |
| `unity:build run` | 21 |
| `unity:editor save_all` | 15 |
| `unity:(cli) editors` | 10 |
| `unity:editor set_auto_tick` | 8 |
| `unity:capture scene_view` | 7 |
| `unity:(cli) open` | 5 |
| `unity:build get_settings` | 1 |
| `unity:(cli) processes` | 1 |

**编辑器脚本（`script run` 的入口）**（952 次）

| 调用 | 次数 |
|---|---|
| `run:DevSwitch.Set` | 270 |
| `run:DevSwitch.Get` | 255 |
| `run:Tune.Set` | 54 |
| `run:BakeNav.Run` | 53 |
| `run:VerifyScene.Run` | 38 |
| `run:CheckLayout.Run` | 33 |
| `run:ArtKit.Build` | 28 |
| `run:CheckArt.Run` | 27 |
| `run:LevelData.ApplyToAsset` | 20 |
| `run:DevSwitch.Order` | 20 |
| `run:ArtShots.Run` | 18 |
| `run:DevSwitch.Only` | 16 |
| `run:ArtIntake.Describe` | 13 |
| `run:Tune.Get` | 12 |
| `run:Probe.Run` | 12 |
| `run:CharShots.Run` | 12 |
| `run:CharShots.Ads` | 10 |
| `run:ArtIntake.Run` | 9 |
| `run:Look.Apply` | 7 |
| `run:Tune.SetWaves` | 4 |
| `run:Tune.SetCapBase` | 4 |
| `run:FrameView.Top` | 4 |
| `run:LookProbe.Lights` | 4 |
| `run:Tune.Cards` | 3 |
| `run:Tune.AddMissingCards` | 3 |
| `run:CheckArtCoverage.Run` | 3 |
| `run:Tune.SetGunnerWaves` | 2 |
| `run:FrameView.Run` | 2 |
| `run:Tune.SetWeapon` | 2 |
| `run:SmokeBuild.Start` | 2 |
| `run:DevSwitch.Mute` | 1 |
| `run:Tune.Weapons` | 1 |
| `run:SmokeBuild.Scenes` | 1 |
| `run:SmokeBuildCancel.Run` | 1 |
| `run:Probe2.Run` | 1 |
| `run:Probe3.Run` | 1 |
| `run:Probe4.Run` | 1 |
| `run:Probe5.Run` | 1 |
| `run:Probe6.Run` | 1 |
| `run:Probe7.Run` | 1 |
| `run:Probe8.Run` | 1 |
| `run:DrawStats.Run` | 1 |

**Blender**（62 次）

| 调用 | 次数 |
|---|---|
| `blender:gen_props.py` | 31 |
| `blender:preview_fbx.py` | 27 |
| `blender:sky_stats.py` | 4 |

**python 脚本**（309 次）

| 调用 | 次数 |
|---|---|
| `py:AgentScripts/sh/readlog.py` | 130 |
| `py:AgentScripts/runcheck.py` | 18 |
| `py:AgentScripts/art/sheet.py` | 15 |
| `py:AgentScripts/art/infill_layout.py` | 12 |
| `py:AgentScripts/art/fetch_polyhaven.py` | 10 |
| `py:AgentScripts/trace_calls.py` | 8 |
| `py:AgentScripts/art/bake_textures.py` | 5 |
| `py:AgentScripts/sh/errs.py` | 2 |
| `py:AgentScripts/sh/rstatus.py` | 1 |
| `py:AgentScripts/pack_zip.py` | 1 |
| `Temp/` 和 `/tmp` 下的一次性脚本（51 个：改文件的补丁、画布局图、比对结果） | 107 |

**辅助 shell 脚本、打包后的程序、git、系统**（342 次）

| 调用 | 次数 |
|---|---|
| `sh:AgentScripts/sh/botrun.sh` | 71 |
| `sh:AgentScripts/sh/botsum.sh` | 60 |
| `sh:AgentScripts/sh/selftest.sh` | 57 |
| `git:commit` | 55 |
| `exe:FPS_gan.exe -autoplay` | 24 |
| `sh:AgentScripts/sh/botbuild.sh` | 21 |
| `exe:FPS_gan.exe -selftest` | 19 |
| `os:结束卡住的进程` | 14 |
| `git:lfs` | 10 |
| `sh:AgentScripts/sh/verify_all.sh` | 3 |
| `git:merge` | 2 |
| `sh:AgentScripts/sh/verify_one.sh` | 2 |
| `sh:AgentScripts/sh/selftest_only.sh` | 2 |
| `git:tag` | 1 |
| `git:fetch` | 1 |

## 3. 碰过的文件

写 = 整个写出来（Write），改 = 局部改（Edit），读 = 读进上下文（Read），跑 = 被命令执行。次数来自会话记录；脚本自己读写的文件（比如 `ArtKit.Build` 写出来的 prefab）不在里面：那些生成物在 `Assets/Art/Prefabs/`、`Assets/Art/Generated/`、`Assets/Data/`、`Assets/Scenes/` 下。

**文档**（7 个）

| 文件 | 写 | 改 | 读 | 跑 |
|---|---|---|---|---|
| `HANDOFF.md` |  | 105 | 27 |  |
| `SPEC.md` |  | 94 | 21 |  |
| `CLAUDE.md` |  | 33 | 8 |  |
| `ART.md` | 1 | 2 | 1 |  |
| `ART_PLAN.md` | 1 |  | 1 |  |
| `ART_BIBLE.md` | 1 |  |  |  |
| `SOP_TRACE.md` |  |  | 1 |  |

**编辑器脚本和流水线脚本（`AgentScripts/`）**（44 个）

| 文件 | 写 | 改 | 读 | 跑 |
|---|---|---|---|---|
| `AgentScripts/DevSwitch.cs` | 1 | 2 | 2 | 562 |
| `AgentScripts/sh/readlog.py` |  |  |  | 130 |
| `AgentScripts/Tune.cs` |  | 6 | 3 | 85 |
| `AgentScripts/sh/botrun.sh` |  |  |  | 71 |
| `AgentScripts/sh/botsum.sh` |  |  |  | 60 |
| `AgentScripts/BakeNav.cs` |  | 5 | 2 | 53 |
| `AgentScripts/sh/selftest.sh` |  |  |  | 57 |
| `AgentScripts/VerifyScene.cs` | 1 |  |  | 38 |
| `AgentScripts/art/gen_props.py` | 1 | 3 | 7 | 31 |
| `AgentScripts/Scaffold.cs` |  | 15 | 4 | 20 |
| `AgentScripts/CheckLayout.cs` | 1 |  | 1 | 33 |
| `AgentScripts/ArtKit.cs` | 1 | 4 | 5 | 28 |
| `AgentScripts/CheckArt.cs` | 1 |  | 1 | 27 |
| `AgentScripts/art/preview_fbx.py` | 1 |  | 1 | 27 |
| `AgentScripts/CharShots.cs` | 1 |  | 1 | 22 |
| `AgentScripts/ArtIntake.cs` | 1 |  |  | 22 |
| `AgentScripts/runcheck.py` | 1 | 2 |  | 18 |
| `AgentScripts/sh/botbuild.sh` |  |  |  | 21 |
| `AgentScripts/trace_calls.py` | 2 | 9 | 2 | 8 |
| `AgentScripts/ArtShots.cs` | 1 |  |  | 18 |
| `AgentScripts/art/sheet.py` |  |  |  | 15 |
| `AgentScripts/art/infill_layout.py` | 1 | 1 |  | 12 |
| `AgentScripts/Look.cs` | 3 | 3 | 2 | 7 |
| `AgentScripts/art/fetch_polyhaven.py` | 1 |  |  | 10 |
| `AgentScripts/FrameView.cs` |  |  |  | 6 |
| `AgentScripts/art/bake_textures.py` | 1 |  |  | 5 |
| `AgentScripts/LookProbe.cs` | 1 |  | 1 | 4 |
| `AgentScripts/art/sky_stats.py` | 1 |  |  | 4 |
| `AgentScripts/sh/errs.py` |  | 2 | 1 | 2 |
| `AgentScripts/SmokeBuild.cs` |  |  |  | 4 |
| `AgentScripts/pack_zip.py` | 1 | 2 |  | 1 |
| `AgentScripts/CheckArtCoverage.cs` |  |  |  | 3 |
| `AgentScripts/sh/verify_all.sh` |  |  |  | 3 |
| `AgentScripts/sh/selftest_only.sh` |  |  |  | 2 |
| `AgentScripts/sh/verify_one.sh` |  |  |  | 2 |
| `AgentScripts/DrawStats.cs` |  |  |  | 1 |
| `AgentScripts/_Probe2.cs` |  |  |  | 1 |
| `AgentScripts/_Probe3.cs` |  |  |  | 1 |
| `AgentScripts/_Probe4.cs` |  |  |  | 1 |
| `AgentScripts/_Probe5.cs` |  |  |  | 1 |
| `AgentScripts/_Probe6.cs` |  |  |  | 1 |
| `AgentScripts/_Probe7.cs` |  |  |  | 1 |
| `AgentScripts/_Probe8.cs` |  |  |  | 1 |
| `AgentScripts/sh/rstatus.py` |  |  |  | 1 |

**游戏代码（`Assets/Scripts/`）**（54 个）

| 文件 | 写 | 改 | 读 | 跑 |
|---|---|---|---|---|
| `Assets/Scripts/Dev/DevSelfTest.cs` |  | 61 | 30 |  |
| `Assets/Scripts/Core/CombatConfig.cs` |  | 38 | 13 |  |
| `Assets/Scripts/Core/SceneBuilder.cs` |  | 33 | 20 |  |
| `Assets/Scripts/Squad/SquadMate.cs` | 1 | 24 | 5 |  |
| `Assets/Scripts/AutoPlayBot.cs` |  | 24 | 15 |  |
| `Assets/Scripts/Director/AIDirector.cs` | 1 | 14 | 10 |  |
| `Assets/Scripts/UI/GameHud.cs` |  | 15 | 6 |  |
| `Assets/Scripts/Squad/CommandWheel.cs` | 1 | 9 | 1 |  |
| `Assets/Scripts/AI/EliteAI.cs` | 1 | 8 | 4 |  |
| `Assets/Scripts/Director/AlarmDirector.cs` | 1 | 7 | 1 |  |
| `Assets/Scripts/Core/LevelConfig.cs` |  | 7 | 3 |  |
| `Assets/Scripts/Gameplay/MortarShell.cs` | 1 | 6 | 1 |  |
| `Assets/Scripts/Gameplay/PlayerMotor.cs` |  | 6 | 2 |  |
| `Assets/Scripts/Audio/GameAudio.cs` |  | 5 | 2 |  |
| `Assets/Scripts/Squad/SquadOrders.cs` | 1 | 4 | 1 |  |
| `Assets/Scripts/Gameplay/Weapon.cs` |  | 4 | 8 |  |
| `Assets/Scripts/AI/DroneAI.cs` | 1 | 3 | 2 |  |
| `Assets/Scripts/AI/DogAI.cs` |  | 3 | 4 |  |
| `Assets/Scripts/Core/DevFlags.cs` | 1 | 2 | 3 |  |
| `Assets/Scripts/Core/ArtSet.cs` | 2 | 1 | 2 |  |
| `Assets/Scripts/Core/VisualRig.cs` | 1 | 2 | 2 |  |
| `Assets/Scripts/Core/AssetRefs.cs` |  | 3 | 1 |  |
| `Assets/Scripts/AI/EnemySense.cs` | 1 | 2 |  |  |
| `Assets/Scripts/Objectives/ExfilController.cs` | 1 | 1 | 3 |  |
| `Assets/Scripts/Gameplay/Health.cs` |  | 2 | 2 |  |
| `Assets/Scripts/Gameplay/BlinkBeacon.cs` | 1 | 1 | 1 |  |
| `Assets/Scripts/Gameplay/Flashlight.cs` | 1 | 1 | 1 |  |
| `Assets/Scripts/RuntimeServices.cs` |  | 2 | 1 |  |
| `Assets/Scripts/Gameplay/Downable.cs` | 1 | 1 |  |  |
| `Assets/Scripts/Squad/CoverPoints.cs` | 1 | 1 |  |  |
| `Assets/Scripts/AI/GunnerAI.cs` | 1 |  | 4 |  |
| `Assets/Scripts/Gameplay/EmpGrenade.cs` | 1 |  | 3 |  |
| `Assets/Scripts/Core/BlackoutController.cs` | 1 |  | 2 |  |
| `Assets/Scripts/Core/HdLight.cs` | 1 |  | 1 |  |
| `Assets/Scripts/Editor/ArtImportRules.cs` | 1 |  | 1 |  |
| `Assets/Scripts/Gameplay/BlinkThrower.cs` | 1 |  | 1 |  |
| `Assets/Scripts/Gameplay/LootCrate.cs` | 1 |  | 1 |  |
| `Assets/Scripts/Gameplay/SquadLight.cs` | 1 |  | 1 |  |
| `Assets/Scripts/AI/EliteVent.cs` | 1 |  |  |  |
| `Assets/Scripts/Core/LookSettings.cs` | 1 |  |  |  |
| `Assets/Scripts/Gameplay/EnemyBullet.cs` | 1 |  |  |  |
| `Assets/Scripts/Gameplay/LightZone.cs` | 1 |  |  |  |
| `Assets/Scripts/Gameplay/MateAid.cs` | 1 |  |  |  |
| `Assets/Scripts/Objectives/RelayObjective.cs` |  |  | 4 |  |
| `Assets/Scripts/Core/GameState.cs` |  |  | 3 |  |
| `Assets/Scripts/Gameplay/EnemyRegistry.cs` |  |  | 3 |  |
| `Assets/Scripts/Gameplay/CombatFeedback.cs` |  |  | 2 |  |
| `Assets/Scripts/Gameplay/GrenadeThrower.cs` |  |  | 2 |  |
| `Assets/Scripts/Gameplay/MeleeSlam.cs` |  |  | 2 |  |
| `Assets/Scripts/Gameplay/SquadNoise.cs` |  |  | 2 |  |
| `Assets/Scripts/Gameplay/EmpPickup.cs` |  |  | 1 |  |
| `Assets/Scripts/Gameplay/ExplosiveBarrel.cs` |  |  | 1 |  |
| `Assets/Scripts/Gameplay/LastBullet.cs` |  |  | 1 |  |
| `Assets/Scripts/Gameplay/SupplyCrate.cs` |  |  | 1 |  |

**数据、工程设置、子代理**（1 个）

| 文件 | 写 | 改 | 读 | 跑 |
|---|---|---|---|---|
| `.claude/agents/art-supervisor.md` | 1 |  |  |  |

**打包后的程序**（1 个）

| 文件 | 写 | 改 | 读 | 跑 |
|---|---|---|---|---|
| `Build/FPS_gan.exe` |  |  |  | 43 |

**截图、日志（读来看结果的）**（101 个）

| 文件 | 写 | 改 | 读 | 跑 |
|---|---|---|---|---|
| `Screenshots/selftest_elite_mortar.png` |  |  | 6 |  |
| `Temp/art/ref/ref_gunner.png` |  |  | 5 |  |
| `Screenshots/selftest_drone_warn.png` |  |  | 4 |  |
| `Screenshots/selftest_look_flashlight.png` |  |  | 3 |  |
| `Screenshots/selftest_look_spawn.png` |  |  | 3 |  |
| `Temp/art/prev/creature_gunner.png` |  |  | 3 |  |
| `Temp/art/prev/pulse_rifle.png` |  |  | 3 |  |
| `Temp/art/ref/ref_dog.jpeg` |  |  | 3 |  |
| `Screenshots/layout_v094_top.png` |  |  | 2 |  |
| `Temp/art/ingame/v3_gunner_front34_lit.png` |  |  | 2 |  |
| `Temp/art/ingame/v3_gunner_side_lit.png` |  |  | 2 |  |
| `Temp/art/prev/creature_dog.png` |  |  | 2 |  |
| …另有 89 个 | 0 | 0 | 90 | 0 |

**`Temp/` 和 `/tmp` 下的一次性东西（补丁脚本、草稿、预览图；会丢，只是过程）**（170 个）

| 文件 | 写 | 改 | 读 | 跑 |
|---|---|---|---|---|
| `/tmp/rstatus.py` |  |  |  | 36 |
| `Temp/art/cmp_infill.py` | 1 |  |  | 8 |
| `Temp/art/Probe.cs` |  |  |  | 8 |
| `Temp/sop/test_expand.py` | 1 | 2 |  | 4 |
| `Temp/art/patch_handoff97.py` | 1 | 3 |  | 1 |
| `C:/Users/Lenovo/AppData/Local/Temp/selftest.sh` |  | 4 | 3 |  |
| `Temp/art/sheet.py` | 1 |  |  | 3 |
| `C:/Users/Lenovo/AppData/Local/Temp/botrun.sh` |  | 3 | 2 |  |
| `C:/Users/Lenovo/AppData/Local/Temp/botsum.sh` | 1 | 2 | 1 |  |
| `/tmp/handoff_tools/tail.py` |  |  |  | 3 |
| `/tmp/readlog.py` |  |  |  | 3 |
| `Temp/art/drone_clear.py` |  |  |  | 3 |
| …另有 158 个 | 28 | 1 | 113 | 46 |

**项目外面的（会话记录、记忆、别处的文件）**（35 个）

| 文件 | 写 | 改 | 读 | 跑 |
|---|---|---|---|---|
| `C:/Users/Lenovo/.claude/jobs/7ef5cec2/tmp/Probe.cs` | 3 |  |  | 4 |
| `C:/Users/Lenovo/.claude/projects/C--Users-Lenovo-FPS-gan/memory/small-single-purpose-commands.md` | 1 | 3 | 2 |  |
| `C:/Users/Lenovo/.claude/projects/C--Users-Lenovo-FPS-gan/memory/MEMORY.md` | 1 | 2 | 1 |  |
| `C:/Users/Lenovo/.claude/projects/C--Users-Lenovo-FPS-gan/memory/art-quality-bar-and-process.md` | 1 | 1 | 1 |  |
| `C:/Users/Lenovo/.claude/projects/C--Users-Lenovo-FPS-gan/memory/user-plays-in-editor-during-sessions.md` | 1 | 1 |  |  |
| `/c/Users/Lenovo/.claude/jobs/a74fa999/tmp/hud_m2b3.py` | 1 |  |  |  |
| `C:/Users/Lenovo/.claude/jobs/7ef5cec2/tmp/DirectorProbe.cs.txt` | 1 |  |  |  |
| `C:/Users/Lenovo/.claude/jobs/7ef5cec2/tmp/DirectorProbeTail.cs.txt` | 1 |  |  |  |
| `C:/Users/Lenovo/.claude/jobs/7ef5cec2/tmp/EliteAI.cs` | 1 |  |  |  |
| `C:/Users/Lenovo/.claude/jobs/7ef5cec2/tmp/EliteMovesProbe.cs.txt` | 1 |  |  |  |
| `C:/Users/Lenovo/.claude/jobs/7ef5cec2/tmp/dircheck.py` | 1 |  |  |  |
| `C:/Users/Lenovo/.claude/jobs/7ef5cec2/tmp/errs.py` | 1 |  |  |  |
| …另有 23 个 | 23 | 0 | 0 | 0 |

**子代理**

- 11-23 14:08 `general-purpose`：Art review of A-zone sample
- 11-25 13:12 `art-supervisor`：Art review of full map

## 4. 按提交分段的调用轨迹

每个提交前面（上一个提交之后）跑过的关键调用，按第一次出现的顺序，`×n` 是次数。轮询类的（`recompile_status` / `build status` / `console …`）不列。`▸` 是用户当时发来的话（截短）；🏷 是打了标签的验收点。

### 11-13 15:08 `f0651ae` 初始快照：M0 工具链 + M1 主体
- （早于现存的会话记录）

### 11-13 15:38 `1eff5e8` 潜行开场：视锥 + 脚步 + 枪声三通道侦测
- （早于现存的会话记录）

### 11-13 15:48 `b32332d` 爆炸油桶
- （早于现存的会话记录）

### 11-13 16:21 `0c00f4e` AutoPlayBot 驱动主路径并通过 relay A / B / C
- （早于现存的会话记录）

### 11-13 16:48 `47feb33` 切到 HDRP Performant 档
- （早于现存的会话记录）

### 11-13 16:48 `ed41d40` 🏷 `m1-accepted` 合并 M1 垂直切片：用户试玩通过，Low 档帧率达标，bot 通过 relay A
- （早于现存的会话记录）

### 11-13 20:30 `bbadc0f` WIP（未编译）：tension-pass 的代码初稿 + 断点记录
- （早于现存的会话记录）

### 11-13 22:14 `4650d73` tension-pass：代码初稿通过编译（尚未重建场景、未实测）
- （早于现存的会话记录）

### 11-16 11:10 `473d83e` tension-pass：灰盒布局数据、CombatConfig 资产、按新流程重建场景；走查修正 6 处
- （早于现存的会话记录）

### 11-16 12:14 `8ab5900` tension-pass：难度实测与调参；队友重新部署；增援安全阀
- （早于现存的会话记录）

### 11-16 12:39 `2768f17` tension-pass：SPEC v0.5、CLAUDE.md / HANDOFF 更新；HUD 与开局细节
- （早于现存的会话记录）

### 11-16 13:34 `3a21f7e` 按试玩反馈调整：狗伤害、弹反时机、开镜与后坐力（SPEC v0.5.1）
- （早于现存的会话记录）

### 11-16 13:34 `3520e46` 🏷 `m1.5-accepted` 合并 tension-pass：紧张感 / 难度一轮（SPEC v0.5.1），用户试玩确认
- （早于现存的会话记录）

### 11-16 13:50 `1fd6ede` M2a-1：敌人登记表 + EMP 手雷
- （早于现存的会话记录）

### 11-16 14:17 `6ea4658` HANDOFF: 现场恢复，M2a-1 代码已提交、验收待补
- （早于现存的会话记录）

### 11-16 14:27 `0c7b871` HANDOFF: M2a-1 验收补完（自检全绿、bot 1 局通关）
- ▸ 11-16 14:18 用户：继续
- `unity:(cli) editors` → `unity:editor set_auto_tick` → `unity:script recompile` → `run:DevSwitch.Get` ×3 → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Set` ×6 → `unity:editor playmode start` ×2 → `py:AgentScripts/sh/readlog.py` ×2 → `unity:editor playmode stop` ×2 → `sh:AgentScripts/sh/botsum.sh` → `sh:AgentScripts/sh/botrun.sh` → `unity:capture game_view` → `run:DevSwitch.Mute` → `git:commit`（另有 1 次一次性补丁脚本）

### 11-16 15:02 `ebd4098` M2a-2：无人机 + 可见弹道 + 警报波次按威胁点混编
- `unity:script recompile` ×2 → `run:Tune.SetWaves` ×2 → `run:Tune.Get` ×7 → `run:LevelData.ApplyToAsset` ×2 → `run:BakeNav.Run` ×3 → `sh:AgentScripts/sh/selftest.sh` ×2 → `run:DevSwitch.Get` ×4 → `run:DevSwitch.Set` ×9 → `unity:editor playmode start` ×4 → `py:AgentScripts/sh/readlog.py` ×4 → `unity:editor playmode stop` ×4 → `run:VerifyScene.Run` ×3 → `run:Probe.Run` ×2 → `git:commit` → `sh:AgentScripts/sh/botrun.sh` ×2 → `unity:capture game_view` ×2 → `sh:AgentScripts/sh/botsum.sh`（另有 4 次一次性补丁脚本）

### 11-16 15:24 `685ba39` HANDOFF: M2a-2 完成（自检 39 行全绿、bot 3 局通关）
- ▸ 11-16 15:18 用户：继续
- `sh:AgentScripts/sh/botsum.sh` ×2 → `sh:AgentScripts/sh/botrun.sh` ×2 → `run:DevSwitch.Get` ×5 → `run:DevSwitch.Set` ×6 → `unity:editor playmode start` ×2 → `unity:capture game_view` ×2 → `py:AgentScripts/sh/readlog.py` ×2 → `unity:editor playmode stop` ×2 → `git:commit` ×2

### 11-16 15:28 `2722173` SPEC v0.6 草稿：EMP、无人机、混编警报波次（精英待补）
- `git:commit` → `run:DevSwitch.Get`

### 11-16 16:38 `39ec7f6` M2a-3：精英「破城者」+ 迫击炮 + 散热口 + Boss 血条 + bot 顺序开关
- ▸ 11-16 16:20 用户：继续
- `run:Probe.Run` ×2 → `unity:editor playmode stop` ×7 → `run:DevSwitch.Get` ×11 → `unity:script recompile` ×3 → `run:LevelData.ApplyToAsset` → `run:BakeNav.Run` → `run:VerifyScene.Run` → `run:Tune.Get` ×2 → `sh:AgentScripts/sh/selftest.sh` ×3 → `run:DevSwitch.Set` ×12 → `unity:editor playmode start` ×6 → `py:AgentScripts/sh/readlog.py` ×6 → `run:Tune.Set` → `git:commit` ×2 → `run:DevSwitch.Order` ×3 → `sh:AgentScripts/sh/botsum.sh` ×3 → `sh:AgentScripts/sh/botrun.sh` ×3 → `unity:capture game_view` ×3（另有 3 次一次性补丁脚本）

### 11-16 18:19 `6f93906` M2a 收尾：SPEC v0.6、CLAUDE.md / HANDOFF 更新；红圈亮度、HUD 提示、bot 的 EMP 间隔
- ▸ 11-16 17:40 用户：继续做
- `run:DevSwitch.Get` ×13 → `unity:script recompile` ×4 → `sh:AgentScripts/sh/selftest.sh` ×4 → `run:DevSwitch.Set` ×12 → `unity:editor playmode start` ×6 → `py:AgentScripts/sh/readlog.py` ×6 → `unity:editor playmode stop` ×6 → `run:DevSwitch.Order` ×4 → `sh:AgentScripts/sh/botsum.sh` ×2 → `sh:AgentScripts/sh/botrun.sh` ×2 → `unity:capture game_view` ×2 → `unity:(cli) open` → `unity:editor set_auto_tick` → `git:commit`（另有 5 次一次性补丁脚本）

### 11-17 13:54 `6905b92` 试玩反馈（一）：队友削弱 + 新敌人「枪兵」+ 数量调到适中
- ▸ 11-17 10:13 用户：1队友数值降低，2精英怪强度不足，补充新特殊玩法增强精英怪能力3增加怪物数量3增加持枪人形怪物，补充完上三点进入M2b
- ▸ 11-17 11:08 用户：继续
- ▸ 11-17 13:13 用户：[Your previous response had no visible output. Please continue and produce a user-visible response.]
- ▸ 11-17 13:31 用户：调整狗，枪兵，无人机数量适中
- `run:DevSwitch.Get` ×17 → `run:Tune.Set` ×11 → `unity:script recompile` ×3 → `run:Tune.SetWaves` ×2 → `run:Tune.SetGunnerWaves` ×2 → `run:LevelData.ApplyToAsset` ×2 → `run:BakeNav.Run` ×2 → `run:VerifyScene.Run` ×2 → `sh:AgentScripts/sh/selftest.sh` ×3 → `run:DevSwitch.Set` ×16 → `unity:editor playmode start` ×8 → `py:AgentScripts/sh/readlog.py` ×8 → `unity:editor playmode stop` ×8 → `run:DevSwitch.Order` ×2 → `sh:AgentScripts/sh/botsum.sh` ×5 → `sh:AgentScripts/sh/botrun.sh` ×5 → `unity:capture game_view` ×5 → `git:commit`（另有 4 次一次性补丁脚本）

### 11-17 16:03 `2756303` 试玩反馈（二）：精英加强——冲撞 / 机炮 / 震地 / 狂暴三连炮，护甲加厚
- ▸ 11-17 15:24 用户：continue
- `unity:script recompile` ×4 → `run:Tune.Set` ×2 → `sh:AgentScripts/sh/selftest.sh` ×2 → `run:DevSwitch.Get` ×11 → `run:DevSwitch.Set` ×18 → `unity:editor playmode start` ×9 → `py:AgentScripts/sh/readlog.py` ×9 → `unity:editor playmode stop` ×9 → `run:DevSwitch.Order` ×4 → `sh:AgentScripts/sh/botsum.sh` ×7 → `sh:AgentScripts/sh/botrun.sh` ×7 → `unity:capture game_view` ×7 → `git:commit`（另有 4 次一次性补丁脚本）

### 11-18 10:26 `632acf4` M2b-1：AI Director——压力值 / 三态机 / 散兵预算 / 遭遇卡 / 预兆
- ▸ 11-18 10:09 用户：continue
- `run:DevSwitch.Get` ×15 → `unity:script recompile` ×2 → `run:Tune.SetCapBase` → `run:Tune.Cards` → `run:BakeNav.Run` → `run:VerifyScene.Run` → `sh:AgentScripts/sh/selftest.sh` ×3 → `run:DevSwitch.Set` ×22 → `unity:editor playmode start` ×11 → `py:AgentScripts/sh/readlog.py` ×11 → `unity:editor playmode stop` ×11 → `run:DevSwitch.Order` ×5 → `sh:AgentScripts/sh/botsum.sh` ×8 → `sh:AgentScripts/sh/botrun.sh` ×8 → `unity:capture game_view` ×8 → `unity:(cli) open` → `unity:editor set_auto_tick` → `git:commit`（另有 3 次一次性补丁脚本）

### 11-18 11:03 `46897f5` WIP: M2b-2 手电与暗处（上下文中断存档）
- ▸ 11-18 10:47 用户：继续
- ▸ 11-18 10:56 用户：test
- `run:DevSwitch.Get`

### 11-18 11:09 `9ee3ac8` M2b-2 补完到能编译：SpawnGroup 的 aware 参数、暗伏敌人占预算、新脚本的 meta
- ▸ 11-18 11:04 用户：先读 HANDOFF.md 和 CLAUDE.md。 当前工作区有 M2b-2 的未提交改动，涉及 Flashlight、LightZone、SquadLight 等文件。 先执行 git status / git diff 核对，确认能编…
- `unity:(cli) editors` → `run:DevSwitch.Get` → `unity:editor set_auto_tick` → `unity:script recompile` → `git:commit` → `run:Tune.AddMissingCards` → `run:Tune.Cards`（另有 1 次一次性补丁脚本）

### 11-18 11:54 `e071d36` M2b-2：手电与暗处——暗伏卡进牌组、场景重建、HUD / 音效、自检 light A–D、bot 断电后开手电
- ▸ 11-18 11:28 用户：把扔出道具改为两个能力，一个道具负责瞬间移动产生位移，一个对范围产生伤害
- `run:DevSwitch.Get` ×6 → `unity:script recompile` ×3 → `run:BakeNav.Run` → `run:VerifyScene.Run` → `sh:AgentScripts/sh/selftest.sh` ×2 → `run:DevSwitch.Set` ×6 → `unity:editor playmode start` ×3 → `py:AgentScripts/sh/readlog.py` ×3 → `unity:editor playmode stop` ×3 → `sh:AgentScripts/sh/botsum.sh` → `sh:AgentScripts/sh/botrun.sh` → `unity:capture game_view` → `git:commit`（另有 1 次一次性补丁脚本）

### 11-18 12:59 `2700dde` M2b-2b: 投掷道具分成两个能力（EMP 手雷加范围伤害 + 瞬移信标）
- `run:DevSwitch.Get` ×12 → `unity:script recompile` ×3 → `run:BakeNav.Run` → `run:VerifyScene.Run` → `sh:AgentScripts/sh/selftest.sh` ×3 → `run:DevSwitch.Set` ×11 → `unity:editor playmode start` ×5 → `py:AgentScripts/sh/readlog.py` ×5 → `unity:editor playmode stop` ×5 → `run:Tune.Set` → `sh:AgentScripts/sh/botsum.sh` ×2 → `sh:AgentScripts/sh/botrun.sh` ×2 → `unity:capture game_view` ×2 → `git:commit`（另有 2 次一次性补丁脚本）

### 11-18 13:06 `1c646e8` M2b-2 收尾：bot 3 局 + SPEC §7.4 / §6.8 / v0.8.1、CLAUDE.md、HANDOFF
- `run:DevSwitch.Set` → `git:commit`

### 11-18 14:37 `eabab8b` M2b-3：第 2 名队友（支援位）+ 指令轮盘（跟随 / 坚守 / 集火 / 协助）+ 掩护位
- `run:DevSwitch.Get` ×11 → `unity:script recompile` ×4 → `run:LevelData.ApplyToAsset` → `run:BakeNav.Run` → `run:VerifyScene.Run` → `run:Tune.Set` → `run:Tune.Get` → `sh:AgentScripts/sh/selftest.sh` ×2 → `run:DevSwitch.Set` ×14 → `unity:editor playmode start` ×6 → `py:AgentScripts/sh/readlog.py` ×6 → `unity:editor playmode stop` ×6 → `sh:AgentScripts/sh/botsum.sh` ×4 → `sh:AgentScripts/sh/botrun.sh` ×4 → `unity:capture game_view` ×4 → `git:commit`（另有 5 次一次性补丁脚本）

### 11-18 16:00 `19cdb4f` M2b-4a：倒地 / 流血 / 扶起（手枪和拖拽按用户指示跳过）
- ▸ 11-18 14:50 用户：M2b-4b先不做，跳过做下一个阶段
- ▸ 11-18 15:24 用户：告诉我接下来几个阶段会做些什么
- `run:DevSwitch.Get` ×14 → `unity:script recompile` ×4 → `run:BakeNav.Run` → `run:VerifyScene.Run` → `run:Tune.Set` → `sh:AgentScripts/sh/selftest.sh` ×2 → `run:DevSwitch.Set` ×18 → `unity:editor playmode start` ×8 → `py:AgentScripts/sh/readlog.py` ×8 → `unity:editor playmode stop` ×8 → `sh:AgentScripts/sh/botsum.sh` ×6 → `sh:AgentScripts/sh/botrun.sh` ×6 → `unity:capture game_view` ×6 → `git:commit`（另有 4 次一次性补丁脚本）

### 11-18 16:01 `a51b5ac` SPEC §13：M2b 一行改成现在的进度（哪些做了、哪些跳过、哪些没做）
- `git:commit`

### 11-18 16:29 `fe863b0` M2b-6：bot 学会"协助"和扶人；记录 M2b-5 按用户指示跳过
- ▸ 11-18 16:14 用户：现在开始M2b-5 跳过1. M2b-6 bot 适配与 M2b 验收：bot 学会用"协助"、扶人， M2c 撤离防守、登船、结算：守信标 60 秒（三个入口、三次脉冲、提前预警），然后 20 秒登船窗口，登船即胜利，做完这一步游戏才有"…
- `run:DevSwitch.Get` ×3 → `unity:script recompile` → `sh:AgentScripts/sh/botsum.sh` ×2 → `sh:AgentScripts/sh/botrun.sh` ×2 → `run:DevSwitch.Set` ×5 → `unity:editor playmode start` ×2 → `unity:capture game_view` ×2 → `py:AgentScripts/sh/readlog.py` ×2 → `unity:editor playmode stop` ×2 → `git:commit`（另有 1 次一次性补丁脚本）

### 11-18 17:06 `c1f1d3c` M2c：撤离防守 + 登船 + 胜利结算——一局现在能打到"赢"
- `run:DevSwitch.Get` ×6 → `unity:script recompile` ×2 → `run:LevelData.ApplyToAsset` → `run:BakeNav.Run` → `run:VerifyScene.Run` → `run:Tune.Set` → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Set` ×9 → `unity:editor playmode start` ×4 → `py:AgentScripts/sh/readlog.py` ×4 → `unity:editor playmode stop` ×4 → `sh:AgentScripts/sh/botsum.sh` ×3 → `sh:AgentScripts/sh/botrun.sh` ×3 → `unity:capture game_view` ×3 → `git:commit`（另有 2 次一次性补丁脚本）

### 11-18 18:07 `f8340dc` M2d：bot 3 局调参——扶起进度不再往回掉，bot 扶人认准一个人、登船前先算时间
- ▸ 11-18 17:13 用户：继续
- ▸ 11-18 18:00 用户：持枪者无人机数量再增加一些，强度稍微强一些，地图建筑物再多再丰富一些，make it more fun
- `unity:(cli) editors` → `run:DevSwitch.Get` ×6 → `py:AgentScripts/runcheck.py` ×4 → `run:Tune.Set` → `unity:script recompile` → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Set` ×8 → `unity:editor playmode start` ×4 → `py:AgentScripts/sh/readlog.py` ×4 → `unity:editor playmode stop` ×4 → `sh:AgentScripts/sh/botsum.sh` ×3 → `sh:AgentScripts/sh/botrun.sh` ×3 → `unity:capture game_view` ×3 → `git:commit`

### 11-19 10:35 `3640977` v0.9：枪兵 / 无人机加量加强 + 地图建筑（试玩反馈）
- ▸ 11-18 18:27 用户：暂停
- ▸ 11-19 10:06 用户：继续
- `run:DevSwitch.Get` ×9 → `unity:editor playmode stop` ×5 → `unity:script recompile` → `run:FrameView.Top` ×2 → `unity:capture scene_view` ×4 → `run:LevelData.ApplyToAsset` → `run:BakeNav.Run` → `run:VerifyScene.Run` ×2 → `run:CheckLayout.Run` → `run:Tune.Set` → `run:Tune.AddMissingCards` → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Set` ×8 → `unity:editor playmode start` ×4 → `py:AgentScripts/sh/readlog.py` ×4 → `unity:(cli) editors` ×5 → `unity:(cli) open` → `unity:editor set_auto_tick` → `sh:AgentScripts/sh/botsum.sh` ×3 → `sh:AgentScripts/sh/botrun.sh` ×3 → `unity:capture game_view` ×3 → `py:AgentScripts/runcheck.py` → `run:FrameView.Run` → `git:commit`

### 11-19 13:05 `fd0948e` WIP: v0.10-1 画面基线 + 枪兵去特效 / 敌人配色加深（用户叫停时的存档）
- ▸ 11-19 10:41 用户：make it more fun and make it more interesting and attractive
- ▸ 11-19 11:18 用户：持枪敌人只发射子弹就好，不需要特效，狗和持枪敌人颜色设计稍微深一些
- ▸ 11-19 11:50 用户：对队友的指令模块更灵敏一些设定规则，哪个模式是什么样的，灯光太亮了，瞬移增加至三个
- ▸ 11-19 11:55 用户：请把当前会话的所有关键内容整理成一份交接文档，直接写入项目根目录 HANDOFF.md： 1. 项目目标、技术栈、关键约束 2. 已完成的工作（文件路径 + 改动摘要） 3. 所有关键技术决策及理由 4. 进行中的任务、当前进度、下一步计划…
- ▸ 11-19 12:31 用户：请把当前会话的所有关键内容整理成一份交接文档，直接写入项目根目录 HANDOFF.md： 1. 项目目标、技术栈、关键约束 2. 已完成的工作（文件路径 + 改动摘要） 3. 所有关键技术决策及理由 4. 进行中的任务、当前进度、下一步计划…
- ▸ 11-19 12:31 用户：停止
- ▸ 11-19 12:33 用户：停止画面优化
- ▸ 11-19 12:33 用户：停止画面优化，优先做 请把当前会话的所有关键内容整理成一份交接文档，直接写入项目根目录 HANDOFF.md： 1. 项目目标、技术栈、关键约束 2. 已完成的工作（文件路径 + 改动摘要） 3. 所有关键技术决策及理由 4. 进行中的任务…
- ▸ 11-19 12:40 用户：停止一切画面工作。严格按顺序执行，不得跳步： 第一步：暂停现有任务清单，只写入唯一任务「写 HANDOFF.md 交接文档」，其余任务全部标记 cancelled/移除。 第二步：把当前会话所有关键内容整理成交接文档，写入项目根目录 HAN…
- ▸ 11-19 12:42 用户：读取本项目的 CLAUDE.md 和源码目录结构，以及 ~/.claude/projects/ 下本项目最近的 .jsonl 会话记录文件， 提取最后 100 条消息里的：已完成工作、关键技术决策（光照/调色/武器系统等）、进行中任务、下一…
- ▸ 11-19 13:04 用户：继续。按 HANDOFF.md §3 顺序做： 第 14 条：把工作区（含 HANDOFF.md）存成 WIP 提交到 m2b。 然后第 15 条：瞬移信标加到三个（blinkStart 1→3、blinkMax 2→3），跑自检确认。 然…
- `unity:(cli) editors` → `run:DevSwitch.Get` ×6 → `unity:capture game_view` ×4 → `unity:script recompile` ×6 → `run:Look.Apply` ×4 → `run:BakeNav.Run` ×5 → `run:LookProbe.Lights` ×2 → `run:LevelData.ApplyToAsset` ×2 → `run:VerifyScene.Run` → `sh:AgentScripts/sh/selftest.sh` ×2 → `run:DevSwitch.Set` ×4 → `unity:editor playmode start` ×2 → `py:AgentScripts/sh/readlog.py` ×2 → `unity:editor playmode stop` ×2 → `git:commit`

### 11-19 13:15 `854d90b` v0.9.1：瞬移信标加到三个（试玩反馈）
- `run:Tune.Set` ×2 → `unity:script recompile` ×3 → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Get` → `run:DevSwitch.Set` ×2 → `unity:editor playmode start` → `py:AgentScripts/sh/readlog.py` → `unity:editor playmode stop` → `git:commit`

### 11-19 14:26 `dfb066b` v0.9.1：队友指令更灵敏 + 四个模式的规则；主视角手电调暗（试玩反馈）
- ▸ 11-19 14:03 用户：主视角人物手电灯光太亮了
- ▸ 11-19 14:19 用户：增加space跳跃，反弹调为F键，在美化前最好再做什么调整，能否把游戏构建得更好玩，确认什么时候开始美化场景环境和人物与怪物建模
- `unity:script recompile` ×6 → `run:DevSwitch.Only` ×2 → `sh:AgentScripts/sh/selftest.sh` ×6 → `run:DevSwitch.Get` ×9 → `run:DevSwitch.Set` ×16 → `unity:editor playmode start` ×8 → `py:AgentScripts/sh/readlog.py` ×8 → `unity:editor playmode stop` ×8 → `sh:AgentScripts/sh/botsum.sh` ×2 → `sh:AgentScripts/sh/botrun.sh` ×2 → `unity:capture game_view` ×2 → `run:Tune.Set` → `run:BakeNav.Run` → `run:VerifyScene.Run` → `run:LookProbe.Lights` → `py:AgentScripts/runcheck.py` → `git:commit`

### 11-19 15:05 `5be5437` v0.9.1：空格跳跃 + 猛击 / 弹反改到 F（用户途中指示）；bot 3 局结果和待拍板的事记进文档
- `unity:script recompile` ×2 → `run:Tune.Set` → `run:DevSwitch.Only` ×2 → `sh:AgentScripts/sh/selftest.sh` ×2 → `run:DevSwitch.Get` ×9 → `run:DevSwitch.Set` ×15 → `unity:editor playmode start` ×7 → `py:AgentScripts/sh/readlog.py` ×7 → `unity:editor playmode stop` ×8 → `sh:AgentScripts/sh/botsum.sh` ×5 → `sh:AgentScripts/sh/botrun.sh` ×5 → `unity:capture game_view` ×5 → `py:AgentScripts/runcheck.py` → `git:commit`

### 11-19 15:42 `74592d6` v0.9.2：删掉拖拽倒地队友（用户指示；从没实现过，删的是设计和两处注释）
- ▸ 11-19 15:32 用户：打击感（镜头震动、枪口闪光）打击感再强一些，亲手试玩感觉不错，队友指挥能力需要更强一些，跟随就在身边多少的范围内，保护就负责清理小怪，现在两个队友站在boss前面一动不动，直接被打死，不把拖队友放入游戏直接删除，增加空投提供更强力武器
- `run:DevSwitch.Get`

### 11-19 16:13 `de7d6a4` v0.9.2：队友——跟随有明确的范围、新指令"保护"、对精英不站桩（试玩反馈）
- （只改了文件；没有关键调用）

### 11-19 16:31 `197cdd1` v0.9.2：打击感——镜头震动、更强的枪口闪光、命中火花（试玩反馈）
- （只改了文件；没有关键调用）

### 11-19 17:45 `8d3e184` v0.9.2：空投强力武器（重机枪 / 磁轨炮）；精英在场时队友散开（试玩反馈）
- （只改了文件；没有关键调用）

### 11-20 11:49 `305c521` v0.9.2：最后一颗子弹（精英最后 1/4 血量由一枪定胜负）；队友躲枪兵 / 无人机；文档收尾
- ▸ 11-19 17:54 用户：这关boss有点难在最后1/4血量时，增加剧情队友托付给主角最后颗子弹，胜负直接由这颗子弹能否能射到精英怪判断，射不到直接失败
- ▸ 11-20 10:05 用户：继续
- `run:DevSwitch.Get` ×10 → `py:AgentScripts/runcheck.py` ×3 → `unity:(cli) open` → `unity:editor set_auto_tick` → `unity:script recompile` → `run:Tune.Set` ×2 → `run:DevSwitch.Only` ×4 → `sh:AgentScripts/sh/selftest.sh` ×3 → `run:DevSwitch.Set` ×12 → `unity:editor playmode start` ×6 → `py:AgentScripts/sh/readlog.py` ×6 → `unity:editor playmode stop` ×6 → `sh:AgentScripts/sh/botrun.sh` ×3 → `unity:capture game_view` ×3 → `git:commit`（另有 4 次一次性补丁脚本）

### 11-20 13:32 `4b07c76` v0.9.3：重机枪调低、boss 增强、斩杀线 1/6（试玩反馈"现在有点简单了"）
- ▸ 11-20 12:03 用户：把重机枪子弹数值调低，boss再增强一些，现在有点简单了，斩杀线设到1/6，使这个游戏变得更有趣
- ▸ 11-20 13:30 用户：再增加游戏环境建筑，地形增加，怪物增加
- `run:DevSwitch.Get` ×11 → `unity:script recompile` ×3 → `run:Tune.SetWeapon` ×2 → `run:Tune.Set` ×12 → `run:Tune.Weapons` → `sh:AgentScripts/sh/selftest.sh` ×2 → `run:DevSwitch.Set` ×12 → `unity:editor playmode start` ×6 → `py:AgentScripts/sh/readlog.py` ×6 → `unity:editor playmode stop` ×6 → `run:DevSwitch.Only` ×2 → `sh:AgentScripts/sh/botrun.sh` ×4 → `unity:capture game_view` ×4 → `run:DevSwitch.Order` ×2 → `py:AgentScripts/runcheck.py` → `git:commit`（另有 4 次一次性补丁脚本）

### 11-20 14:16 `2ab7eeb` v0.9.4：更多建筑、能走上去的高台和岩石、怪物总量增加（用户途中指示）
- `run:Tune.Cards` → `unity:script recompile` ×2 → `run:Tune.Set` → `run:Tune.SetCapBase` → `run:Tune.AddMissingCards` → `run:DevSwitch.Get` ×11 → `run:FrameView.Top` ×2 → `unity:capture scene_view` ×3 → `run:LevelData.ApplyToAsset` → `run:BakeNav.Run` ×2 → `run:VerifyScene.Run` ×2 → `run:CheckLayout.Run` ×3 → `run:FrameView.Run` → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Set` ×8 → `unity:editor playmode start` ×4 → `py:AgentScripts/sh/readlog.py` ×4 → `unity:editor playmode stop` ×4 → `sh:AgentScripts/sh/botrun.sh` ×3 → `unity:capture game_view` ×3 → `py:AgentScripts/runcheck.py` → `git:commit`（另有 6 次一次性补丁脚本）

### 11-20 14:35 `e60acf1` 🏷 `m2-accepted` HANDOFF：美术开工前还要改什么（评估，未开工）——场景文件是二进制、外观和逻辑耦合、断电 vs 烘焙、从没打过包
- ▸ 11-20 14:29 用户：深度思考在开始做游戏美术之前还有什么要改的
- `git:commit`

### 11-20 14:43 `79e36fb` HANDOFF：v0.9.4 试玩通过（标签 m2-accepted，main 快进）；美术管线开工，分支 m3-art-pipeline
- ▸ 11-20 14:39 用户：试玩现在可以，按顺序以游戏美术工程师的视角开始按建议顺序开始做
- `run:DevSwitch.Get` → `git:merge` → `git:lfs` → `git:tag` → `git:fetch` → `git:commit`

### 11-20 14:56 `757a680` 美术管线 1：场景文件变回文本；NavMesh 数据另存成资产；美术 / 音频走 Git LFS
- `unity:script recompile` → `run:BakeNav.Run` → `run:VerifyScene.Run` → `run:CheckLayout.Run` → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Get` → `run:DevSwitch.Set` ×2 → `unity:editor playmode start` → `py:AgentScripts/sh/readlog.py` → `unity:editor playmode stop` → `git:lfs` ×2 → `git:commit`

### 11-20 15:54 `4481442` 美术管线 2：冒烟包——游戏第一次在编辑器外跑通；打包后的程序能用命令行跑自检和 bot
- `exe:FPS_gan.exe -selftest` ×4 → `run:SmokeBuild.Start` ×2 → `unity:script recompile` ×2 → `run:SmokeBuild.Scenes` → `run:DevSwitch.Get` ×2 → `unity:editor set_auto_tick` → `run:SmokeBuildCancel.Run` → `unity:build get_settings` → `unity:build run` ×7 → `os:结束卡住的进程` → `exe:FPS_gan.exe -autoplay` → `unity:editor save_all` → `git:commit`

### 11-20 17:32 `d8cbae6` HANDOFF：美术管线 3 做到一半时会话断了——工作区编译不过（缺 SquadMate.CenterHeight）；停在哪、还要做什么
- ▸ 11-20 16:13 用户：请把当前会话的所有关键内容整理成一份交接文档，直接写入项目根目录 HANDOFF.md： 1. 项目目标、技术栈、关键约束 2. 已完成的工作（文件路径 + 改动摘要） 3. 所有关键技术决策及理由 4. 进行中的任务、当前进度、下一步计划…
- ▸ 11-20 16:14 用户：唯一任务：写 HANDOFF.md 交接文档。
- ▸ 11-20 16:18 用户：读取本项目的 CLAUDE.md 和源码目录结构，以及 ~/.claude/projects/ 下本项目最近的 .jsonl 会话记录文件， 提取最后 20 条消息里的：已完成工作、关键技术决策、进行中任务、下一步计划， 整理写入项目根目录…
- `unity:script recompile` → `run:DevSwitch.Only` → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Get` → `run:DevSwitch.Set` ×2 → `unity:editor playmode start` → `py:AgentScripts/sh/readlog.py` → `unity:editor playmode stop` → `unity:(cli) processes` → `git:merge` → `git:commit`（另有 4 次一次性补丁脚本）

### 11-20 17:58 `6bf5b82` 美术管线 3（存档，未收尾）：外观接口接通——角色 / 障碍物改成"不缩放的根 + 碰撞体 + Visual"，玩法脚本不再按名字找方块
- ▸ 11-20 17:33 用户：继续尝试
- ▸ 11-20 17:55 用户：保存，暂停
- `run:DevSwitch.Get` ×5 → `run:DevSwitch.Only` ×3 → `unity:script recompile` ×2 → `run:BakeNav.Run` → `run:VerifyScene.Run` → `run:CheckLayout.Run` → `sh:AgentScripts/sh/selftest.sh` ×2 → `run:DevSwitch.Set` ×4 → `unity:editor playmode start` ×2 → `py:AgentScripts/sh/readlog.py` ×2 → `unity:editor playmode stop` ×2 → `git:commit`

### 11-23 10:18 `bfa9668` HANDOFF：美术资产调研的要点（现成资产包候选、核显的约束、待用户拍板的事）——头脑风暴前的存档
- ▸ 11-23 09:44 用户：继续做美术部分，深度调研unity已有游戏美术资产，优先找一套完整的游戏美术包，替代游戏中的建模，要求美观度逼近3A大作，设计专门的游戏美术supervisor监督美术设计达到类3A级别，先和我头脑风暴游戏美术设计，要求最高标准，绝不粗制滥…
- `git:commit`

### 11-23 10:52 `afd9b3a` 美术美化方案 ART_PLAN.md（待用户批准）+ HANDOFF：五项拍板、免费素材调研
- ▸ 11-23 10:23 用户：工业废土，预算0，本机只保30，4解冻5允许
- ▸ 11-23 10:37 用户：开unity，设计完美术游戏美化方案后，给我看
- `run:DevSwitch.Get` ×3 → `unity:(cli) open` → `unity:editor set_auto_tick` → `run:LookProbe.Lights` → `git:lfs` → `git:commit`

### 11-23 11:04 `9c763a7` HANDOFF：用户批准美术方案（六项），开工第 1 步
- ▸ 11-23 11:00 用户：1同意2参考对3要4你下载吧5可以下载6机器人
- `git:commit` → `run:DevSwitch.Get`

### 11-23 11:27 `f0c6e63` 美术管线 3：外观接口收尾——CheckArt、ART.md、打包后的自检 101 行通过；SPEC v0.9.5、CLAUDE.md
- `run:DevSwitch.Only` ×2 → `sh:AgentScripts/sh/selftest.sh` ×3 → `run:DevSwitch.Get` ×3 → `run:DevSwitch.Set` ×6 → `unity:editor playmode start` ×3 → `py:AgentScripts/sh/readlog.py` ×3 → `unity:editor playmode stop` ×3 → `run:CheckArt.Run` → `unity:build run` → `exe:FPS_gan.exe -selftest` → `git:commit`

### 11-23 11:49 `12fe197` 美术第 1 步（一）：画面规范 ART_BIBLE.md、美术审查员子代理、Poly Haven 下载脚本、Assets/Art 的导入规则
- `py:AgentScripts/art/fetch_polyhaven.py` ×6 → `run:Probe.Run` → `git:commit` ×2 → `unity:script recompile` → `unity:capture game_view`

### 11-23 11:59 `cf63318` 美术第 1 步（二）：固定机位截图 ArtShots、入库脚本 ArtIntake、下载脚本改下 jpg 贴图；HANDOFF §0c 记进度和做法
- `run:ArtShots.Run` → `os:结束卡住的进程` → `py:AgentScripts/art/fetch_polyhaven.py` ×3 → `git:commit`

### 11-23 12:28 `ab59bfe` 美术素材入库：Poly Haven（CC0）18 套材质、25 个模型、2 张夜空；HDRP 材质和许可台账（走 Git LFS）
- `unity:script recompile` ×2 → `run:ArtIntake.Run` → `git:lfs` ×2 → `git:commit`

### 11-23 13:19 `8ef960f` 美术第 2 步（一）：灯光重做——月光 8 → 0.6 lux、去掉补光、HDRI 夜空、灯有了灯具；美术表支持地面 / 灯具 / 装饰 / 沿长边排墙板
- `blender:sky_stats.py` ×4 → `run:DevSwitch.Get` ×2 → `unity:script recompile` → `run:Look.Apply` → `run:LevelData.ApplyToAsset` ×2 → `run:BakeNav.Run` ×4 → `run:VerifyScene.Run` → `run:CheckLayout.Run` ×5 → `run:Probe.Run` ×3 → `run:ArtShots.Run` → `run:ArtIntake.Describe` → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Set` ×2 → `unity:editor playmode start` → `py:AgentScripts/sh/readlog.py` → `unity:editor playmode stop` → `blender:gen_props.py` ×2 → `git:commit`

### 11-23 14:00 `7ef5215` 美术第 2 步（二）：A 区样板角——地面、墙、掩体、集装箱、箱子、油桶、补给箱、中继器、灯具、装饰换上美术
- `run:ArtIntake.Describe` ×12 → `run:ArtIntake.Run` ×4 → `unity:script recompile` ×4 → `run:ArtKit.Build` ×6 → `run:Look.Apply` → `run:LevelData.ApplyToAsset` → `run:BakeNav.Run` ×6 → `run:VerifyScene.Run` ×3 → `run:CheckLayout.Run` ×6 → `run:ArtShots.Run` ×6 → `py:AgentScripts/art/sheet.py` ×7 → `run:Probe.Run` ×4 → `blender:gen_props.py` ×3 → `py:AgentScripts/art/bake_textures.py` ×3 → `run:CheckArt.Run` ×4 → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Get` → `run:DevSwitch.Set` ×2 → `unity:editor playmode start` → `py:AgentScripts/sh/readlog.py` → `unity:editor playmode stop` → `unity:editor save_all` → `git:commit` → `unity:build run`

### 11-23 14:09 `29788d9` HANDOFF：样板角的帧率（780M 1080p 最低 114）；用户新指示——角色模型、全图建筑、更多敌人（§3 第 27 条）
- ▸ 11-23 14:02 用户：怪物，队友人物，主角自身手部的建模全部改为3A级别，场景增多符合主题的系列建筑让整个游戏地图更丰富，怪物更多建筑更密集
- `exe:FPS_gan.exe -autoplay` → `git:commit`

### 11-23 14:26 `f448d85` 美术：全图换装 + 第 1 轮审查的修改（审查结论：不过，8 条必须改的已处理 7 条）
- `blender:gen_props.py` ×3 → `py:AgentScripts/art/fetch_polyhaven.py` → `unity:script recompile` ×2 → `run:ArtIntake.Run` ×3 → `run:ArtKit.Build` ×2 → `py:AgentScripts/art/bake_textures.py` ×2 → `run:Look.Apply` → `run:LevelData.ApplyToAsset` → `run:CheckArt.Run` → `run:BakeNav.Run` → `run:VerifyScene.Run` → `run:CheckLayout.Run` → `run:ArtShots.Run` → `py:AgentScripts/art/sheet.py` ×2 → `unity:editor save_all` → `git:commit`

### 11-23 14:45 `5a6ab35` 美术 + 布局：外圈加密 26 组建筑（+120 个障碍物）、敌人 25 → 33、第一人称步枪和无人机的模型；套上美术时灰盒在生成时就藏起来
- `py:AgentScripts/art/infill_layout.py` → `run:Tune.Get` ×2 → `unity:script recompile` ×2 → `run:Tune.Set` → `run:Tune.SetCapBase` → `run:ArtKit.Build` ×2 → `run:LevelData.ApplyToAsset` → `run:BakeNav.Run` ×3 → `run:VerifyScene.Run` → `run:CheckLayout.Run` ×3 → `run:CheckArt.Run` ×2 → `unity:editor save_all` ×2 → `sh:AgentScripts/sh/selftest.sh` → `run:DevSwitch.Get` → `run:DevSwitch.Set` ×2 → `unity:editor playmode start` → `py:AgentScripts/sh/readlog.py` → `unity:editor playmode stop` → `blender:gen_props.py` ×2 → `run:ArtIntake.Run` → `run:ArtShots.Run` ×2 → `py:AgentScripts/art/sheet.py` → `git:commit` → `unity:build run`

### 11-23 16:44 `761dbd9` art: 狗/枪兵换成参考图生物模型，主角换脉冲卡宾枪
- ▸ 11-23 14:56 用户：[Image #2] 用这两张图片分别设计狗和枪兵怪物，修改主角武器建模，换为更好看的武器类型
- ▸ 11-23 15:16 用户：读取本项目的 CLAUDE.md 和源码目录结构，以及 ~/.claude/projects/ 下本项目最近的 .jsonl 会话记录文件，提取最后 10 条消息里的：已完成工作、关键技术决策（光照/调色/武器系统等）、进行中任务、下一步计…
- ▸ 11-23 15:29 用户：先不写入，继续做未完成的工作和我指定的游戏美化
- ▸ 11-23 16:34 用户：把枪兵改成拿枪的这样建模，队友建模优化为人类士兵，地图建筑物增加
- `exe:FPS_gan.exe -autoplay` ×4 → `sh:AgentScripts/sh/botbuild.sh` ×3 → `py:AgentScripts/runcheck.py` → `blender:gen_props.py` ×4 → `run:DevSwitch.Get` ×5 → `blender:preview_fbx.py` ×7 → `unity:script recompile` → `run:ArtKit.Build` ×3 → `run:BakeNav.Run` ×2 → `run:VerifyScene.Run` ×2 → `run:CheckArt.Run` ×4 → `run:CheckLayout.Run` ×2 → `run:CharShots.Run` ×3 → `unity:build run` → `exe:FPS_gan.exe -selftest` → `git:lfs` → `git:commit`

### 11-25 10:26 `11d477f` 美术：枪兵双手持枪、队友换成人类士兵、外圈再加 24 组建筑、修开镜视野
- ▸ 11-23 17:52 用户：开镜效果太差了，视野完全被遮挡，修改
- ▸ 11-23 17:53 用户：boss建模彻底修改，为3A级别
- `blender:gen_props.py` ×10 → `blender:preview_fbx.py` ×8 → `run:DevSwitch.Get` ×6 → `unity:script recompile` ×2 → `run:ArtKit.Build` ×7 → `run:BakeNav.Run` ×7 → `run:VerifyScene.Run` ×3 → `run:CheckLayout.Run` ×3 → `run:CheckArt.Run` ×5 → `run:CharShots.Run` ×3 → `py:AgentScripts/art/infill_layout.py` ×5 → `run:LevelData.ApplyToAsset` → `run:ArtShots.Run` → `py:AgentScripts/art/sheet.py` → `unity:editor save_all` ×2 → `unity:build run` ×2 → `exe:FPS_gan.exe -selftest` ×2 → `run:CharShots.Ads` ×6 → `run:Probe2.Run` → `run:Probe3.Run` → `run:Probe4.Run` → `git:commit`（另有 10 次一次性补丁脚本）

### 11-25 11:02 `cd6ea50` 美术：精英换成重型攻城机甲、主角有了手；验证这一批（自检 + bot 3 局）
- `sh:AgentScripts/sh/botbuild.sh` ×3 → `exe:FPS_gan.exe -autoplay` ×3 → `blender:gen_props.py` ×3 → `run:DevSwitch.Get` ×2 → `run:ArtKit.Build` ×2 → `run:BakeNav.Run` ×2 → `run:CheckArt.Run` ×4 → `run:CharShots.Run` ×3 → `os:结束卡住的进程` → `blender:preview_fbx.py` → `run:CharShots.Ads` → `run:VerifyScene.Run` → `run:CheckLayout.Run` → `unity:editor save_all` → `unity:build run` → `exe:FPS_gan.exe -selftest` → `py:AgentScripts/runcheck.py` → `git:commit`（另有 3 次一次性补丁脚本）

### 11-25 14:00 `4774553` v0.9.6：第三遍布局（货车、加油棚、岗楼、筒仓、水泥管）、路中线和冷却塔；文档跟上实际状态；审查第 2 轮
- ▸ 11-25 11:09 用户：：HANDOFF.md SPEC.md、CLAUDE.md更新到实际结果位置，检查下一步还需要做什么优化，同时扩增地图建筑，丰富游戏场景
- `run:DevSwitch.Get` ×6 → `blender:gen_props.py` ×2 → `blender:preview_fbx.py` ×6 → `py:AgentScripts/art/infill_layout.py` ×4 → `run:LevelData.ApplyToAsset` ×2 → `run:ArtKit.Build` ×5 → `run:BakeNav.Run` ×4 → `run:VerifyScene.Run` ×4 → `run:CheckLayout.Run` ×4 → `run:CheckArt.Run` ×5 → `run:ArtShots.Run` ×5 → `py:AgentScripts/art/sheet.py` ×2 → `run:CharShots.Run` ×2 → `run:CharShots.Ads` ×2 → `unity:capture game_view` ×3 → `run:Probe5.Run` → `run:Probe6.Run` → `unity:editor save_all` ×3 → `unity:build run` ×3 → `os:结束卡住的进程` ×5 → `exe:FPS_gan.exe -selftest` ×5 → `sh:AgentScripts/sh/botbuild.sh` ×9 → `exe:FPS_gan.exe -autoplay` ×9 → `py:AgentScripts/runcheck.py` ×2 → `sh:AgentScripts/sh/verify_all.sh` → `unity:script recompile` → `run:Probe7.Run` → `sh:AgentScripts/sh/verify_one.sh` ×2 → `git:commit`（另有 15 次一次性补丁脚本）

### 11-25 16:28 `d0ceb07` v0.9.7：第四遍建筑和建筑挂件、巡逻的敌人 45、boss 加强、枪模惯性、鼠标灵敏度可调
- ▸ 11-25 14:13 用户：1画风先就这样2增加环境建筑，加一些类似的asset美化建筑，增加怪物数量，提高boss难度，手感还可以可以再优化一些
- ▸ 11-25 15:19 用户：灵敏度给出可修改的范围，供玩家选择
- `run:DevSwitch.Get` ×7 → `run:CheckArtCoverage.Run` ×3 → `run:Probe8.Run` → `blender:gen_props.py` ×2 → `blender:preview_fbx.py` ×5 → `py:AgentScripts/art/infill_layout.py` ×2 → `run:Tune.Set` ×14 → `run:Tune.SetCapBase` → `unity:script recompile` ×5 → `run:LevelData.ApplyToAsset` → `run:ArtKit.Build` → `run:BakeNav.Run` → `run:VerifyScene.Run` ×2 → `run:CheckLayout.Run` ×2 → `run:CheckArt.Run` → `run:ArtShots.Run` → `py:AgentScripts/art/sheet.py` ×2 → `run:CharShots.Ads` → `run:CharShots.Run` → `unity:editor save_all` ×4 → `unity:build run` ×4 → `sh:AgentScripts/sh/verify_all.sh` ×2 → `os:结束卡住的进程` ×5 → `exe:FPS_gan.exe -selftest` ×5 → `sh:AgentScripts/sh/botbuild.sh` ×6 → `exe:FPS_gan.exe -autoplay` ×6 → `py:AgentScripts/runcheck.py` ×2 → `unity:capture game_view` ×2 → `run:DrawStats.Run` → `sh:AgentScripts/sh/selftest_only.sh` ×2 → `git:commit`（另有 11 次一次性补丁脚本）

### 11-25 18:10 `7c452a5` SOP（一）：调用轨迹 SOP_TRACE.md、生成它的 trace_calls.py、辅助脚本从 /tmp 搬进 AgentScripts/sh/
- ▸ 11-25 17:04 用户：把制作游戏的调用轨迹和所有调用文件都整理出来，复现成一套SOP
- ▸ 11-25 17:40 用户：先读 HANDOFF.md 和 CLAUDE.md。 当前工作区有未提交的 AgentScripts/sh/、trace_calls.py、SOP_TRACE.md， 先 git status 并检查脚本语法；确认完整后提交。 然后继续 M…
- `git:commit` ×2 → `py:AgentScripts/trace_calls.py` ×5 → `git:lfs` → `os:结束卡住的进程` → `py:AgentScripts/sh/errs.py` ×2 → `py:AgentScripts/sh/readlog.py` ×2 → `py:AgentScripts/sh/rstatus.py`（另有 4 次一次性补丁脚本）

### — `未提交` 最后一个提交之后（包括生成这份文件的这次会话）
- ▸ 11-26 10:07 用户：直接做且只进行两个任务：1检查handoff和spec，claude等文件是否更新，2然后把制作游戏的调用轨迹和所有调用文件和游戏本体都整理出来整合成zip给我
- ▸ 11-26 10:10 用户：直接做且只进行两个任务：1检查handoff和spec，claude等文件是否更新，2然后把制作游戏的调用轨迹和所有调用文件和游戏本体都 整理出来整合成zip给我
- `py:AgentScripts/trace_calls.py` ×3 → `unity:(cli) editors` → `run:DevSwitch.Get` → `git:lfs` ×2 → `py:AgentScripts/pack_zip.py`（另有 6 次一次性补丁脚本）

## 5. `AgentScripts/` 清单（直接从文件里读的）

| 文件 | 入口 / 用法 | 头一句说明 |
|---|---|---|
| `AgentScripts/ArtIntake.cs` | `ArtIntake.Run`、`ArtIntake.Describe` | 素材入库（ART.md §6）：把 Assets/Art/Source/PolyHaven/ 下载来的原件变成游戏里能用的 HDRP 材质和模型。原件不改。 |
| `AgentScripts/ArtKit.cs` | `ArtKit.Build` | "美术作者脚本"（像 Scaffold.cs 之于布局）：用代码把入库的素材拼成 Assets/Art/Prefabs/ 下的包装 prefab，并登记进 ArtSet.asset。 |
| `AgentScripts/ArtShots.cs` | `ArtShots.Run` | 美术审查用的证据包（ART_BIBLE.md §7.1）：从固定机位渲染截图，并统计每个机位里有多少东西。 |
| `AgentScripts/BakeNav.cs` | `BakeNav.Run` | 重建 Bootstrap 场景里 SceneBuilder 的 "Generated" 子树并重新烘焙 NavMesh，然后保存场景。 |
| `AgentScripts/CharShots.cs` | `CharShots.Run`、`CharShots.Ads` | 角色 / 武器模型的近景截图（和 ArtShots 的固定机位互补：那边看环境，这边看场景里的角色长什么样）。 |
| `AgentScripts/CheckArt.cs` | `CheckArt.Run` | 检查美术替换表（ArtSet.asset，只读）：每一项的 prefab 能不能被 SceneBuilder 用上、换上去会不会改玩法。 |
| `AgentScripts/CheckArtCoverage.cs` | `CheckArtCoverage.Run` | 布局里哪些障碍物还没有美术（ArtSet 里一项都对不上 → 运行时看到的是灰盒方块）。CheckArt 查的是"表里的每一项对不对"，这个查的是反过来的方向。 |
| `AgentScripts/CheckLayout.cs` | `CheckLayout.Run` | 改完布局、重建场景（BakeNav.Run）之后跑：核对 LevelConfig 里所有"人要站 / 要走到"的功能点还在 NavMesh 上， |
| `AgentScripts/CheckSpread.cs` | `CheckSpread.Run` | 数值检查 Ballistics.Deviate：各个朝向下最大偏角都不超过上限，且两个垂直方向都有散布。 |
| `AgentScripts/DevSwitch.cs` | `DevSwitch.Set`、`DevSwitch.Mute`、`DevSwitch.Order`、`DevSwitch.Only`、`DevSwitch.Get` | 开关自检 / bot（EditorPrefs）。用法：script run --file AgentScripts/DevSwitch.cs --entry DevSwitch.Set --args '[true, false]' |
| `AgentScripts/DrawStats.cs` | `DrawStats.Run` | 绘制统计（性能预算用，编辑模式下跑）：先 `unity command "capture game_view" --output-path Temp/gameview.png` 让 Game 视图渲一帧，再跑这个。 |
| `AgentScripts/FrameView.cs` | `FrameView.Run`、`FrameView.Top` | 把 Scene 视图对准地面上的一点，方便截图。 |
| `AgentScripts/Look.cs` | `Look.Apply`、`Look.Describe` | 画面基线的"作者脚本"：把下面这组天空 / 曝光 / 后处理 / 雾 / 阴影设置写进 Assets/Data/LookProfile.asset（一个 VolumeProfile）。 |
| `AgentScripts/LookProbe.cs` | `LookProbe.Lights` | 画面诊断（只读）：列出当前场景里每盏灯的类型、单位、强度、是否投影，以及有没有 HDAdditionalLightData。 |
| `AgentScripts/Scaffold.cs` | `LevelData.ApplyToAsset`、`LevelData.Apply`、`LevelData.Create`、`LevelData.Obstacles`、`LevelData.Dogs`、`LevelData.Gunners`、`LevelData.Drones` | 关卡布局数据的"作者脚本"：LevelConfig.asset 里由 agent 维护的内容全部在这里生成。 |
| `AgentScripts/SetQuality.cs` | `SetQuality.Set`、`SetQuality.Get` | 切换画质档（按名字：Performant / Balanced / High Fidelity），同时把 Standalone 平台的默认档设成同一个。 |
| `AgentScripts/SmokeBuild.cs` | `SmokeBuild.Start`、`SmokeBuild.Scenes`、`SmokeBuild.Run` | 打 Windows 冒烟包（Build/FPS_gan.exe）。构建会把编辑器卡住很久，所以这里只是"安排到下一帧开始"，马上返回： |
| `AgentScripts/Tune.cs` | `Tune.Get`、`Tune.Set`、`Tune.SetCapBase`、`Tune.Cards`、`Tune.AddMissingCards`、`Tune.Weapons`、`Tune.SetWeapon`、`Tune.ResetGroup` | 读 / 改 CombatConfig.asset 里的单个数值，不动其他字段（所以不会冲掉用户在 Inspector 里的手调）。 |
| `AgentScripts/VerifyScaffold.cs` | `VerifyScaffold.All` |  |
| `AgentScripts/VerifyScene.cs` | `VerifyScene.Run` | 检查当前打开的场景：有没有"脚本丢失"的组件，以及各种玩法组件各有几个。 |
| `AgentScripts/VerifyTools.cs` | `VerifyTools.All` |  |
| `AgentScripts/art/bake_textures.py` | `python AgentScripts/art/bake_textures.py            （在项目根目录跑；结果是确定的：随机种子写死了）` | 烘出 Poly Haven 里没有、又不能直接拿来用的几张贴图，放进 Assets/Art/Generated/Textures/（原料都是已经入库的 CC0 贴图 + 程序噪声）。 |
| `AgentScripts/art/fetch_polyhaven.py` | `用法（在项目根目录）：` | 从 Poly Haven 下载 CC0 素材（模型 / 材质贴图 / 天空 HDRI）到 Assets/Art/Source/PolyHaven/<id>/，并记进许可台账。 |
| `AgentScripts/art/gen_props.py` | `<blender> -b --python AgentScripts/art/gen_props.py -- <输出目录的绝对路径> [只生成这些: wall container pole pallet …]` | 用 Blender 生成 Poly Haven 里没有的硬表面件（集装箱、混凝土墙板、灯杆、货盘…），导出 FBX 到 Assets/Art/Generated/。 |
| `AgentScripts/art/infill_layout.py` | `python AgentScripts/art/infill_layout.py            （项目根目录跑）` | 给地图"加密"：在现有布局的空地上摆成套的工业建筑群，并给新建筑群配巡逻的敌人。 |
| `AgentScripts/art/preview_fbx.py` | `用法：blender -b --python AgentScripts/art/preview_fbx.py -- <fbx> <输出前缀> [方位角,俯仰角 …]` | 把一个生成的 fbx 用 Workbench 渲几张预览（按材质槽的名字上纯色），接进 Unity 之前先看形对不对。 |
| `AgentScripts/art/sheet.py` | `python AgentScripts/art/sheet.py <目录> <前缀> <输出.png> <机位关键字> ...（最多 4 个）` | 把固定机位的截图拼成一张 2 × 2 的对比图，方便一次看完。 |
| `AgentScripts/art/sky_stats.py` | `<blender> -b --python AgentScripts/art/sky_stats.py -- <x.hdr> [预览.png]` | 量一张 HDRI 天空有多亮（用 Blender 自带的 Python 读 .hdr；系统的 Python 没有能读 HDR 的库）。 |
| `AgentScripts/sh/botbuild.sh` | `用法：botbuild.sh <标签>` | 在打包后的程序里跑一局 bot（1080p 窗口），打印结果和帧率 |
| `AgentScripts/sh/botline.sh` | `用法：botline.sh [最长等待秒数]` | 编辑器里跑一局 bot，打印摘要（比 botsum.sh 旧，留着对照） |
| `AgentScripts/sh/botrun.sh` | `用法：botrun.sh <最长等待秒数> [截图前缀]` | 自己开 / 关 bot 开关：跑完开关一定是关的，不会留给手动试玩的人。 |
| `AgentScripts/sh/botsum.sh` | `用法：botsum.sh [最长等待秒数]` | 编辑器里跑一局 bot，只打印摘要行。[DIRECTOR] 的每 5 s 采样行不打印（太多），只打印状态切换 / 发卡 / 散兵的统计 |
| `AgentScripts/sh/errs.py` | `用法：errs.py <console get 的输出文件> [每条截到多少字]` | 不解析 JSON，直接用正则打印每条的 level 和 message（输出被截断、JSON 不完整时用） |
| `AgentScripts/sh/readlog.py` | `用法：readlog.py <console get 的输出文件> [标签...]` | 打印 message 里含任一标签的行，以及所有 error / warn。 |
| `AgentScripts/sh/rstatus.py` | `用法：rstatus.py <script recompile_status 的输出文件>` | 打印编译状态和头 45 条错误 |
| `AgentScripts/sh/selftest.sh` | `用法：selftest.sh <等待秒数> [grep 模式]` | 跑一遍自检，打印匹配的行 + 总行数 |
| `AgentScripts/sh/selftest_only.sh` | `用法：selftest_only.sh` | 在打包后的程序里跑整套自检（720p 窗口），打印行数 / DONE / 异常数和灵敏度探针那一行；卡在退出上的进程按进程号结束 |
| `AgentScripts/sh/verify_all.sh` | `用法：verify_all.sh <标签>` | 包内整套自检 + bot 3 局（日志存成 Autoplay/build_<标签>_1..3.log），顺序跑；每一步之后确认自己起的进程退了（卡在退出上的按进程号结束） |
| `AgentScripts/sh/verify_one.sh` | `用法：verify_one.sh <标签>` | 包内整套自检 + bot 1 局，另外打印"最后一颗子弹"的自检行和 bot 日志行（verify_all.sh 的单局版） |
| `AgentScripts/pack_zip.py` | `python AgentScripts/pack_zip.py [输出目录]        # 在项目根目录跑；默认输出到工程旁边的 FPS_gan_dist/` | 把"调用轨迹 + 所有调用文件 + 游戏本体"打成一个 zip（交付 / 存档用）。只读工程，不碰编辑器。 |
| `AgentScripts/runcheck.py` | `python AgentScripts/runcheck.py Autoplay/run_xxx.log [更多日志...]` | bot 日志体检（M2d 调参用）： |
| `AgentScripts/trace_calls.py` | `python AgentScripts/trace_calls.py                 # 读 ~/.claude/projects/C--Users-Lenovo-FPS-gan/*.jsonl，写项目根目录的 SOP_TR` | 把做这个游戏时的"调用轨迹"从 Claude Code 的会话记录和 git 历史里挖出来，生成 SOP_TRACE.md。 |

