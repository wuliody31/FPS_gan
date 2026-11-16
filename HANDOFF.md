# HANDOFF — 断点续作记录

> **用户输入"继续"时：先读完本文件，然后从 §3"下一步"里第一条没打勾的做起，不要重新讨论已定的设计，不要向用户复述本文件。**
> 每到一个检查点（编译通过 / 场景重建 / 自检全绿 / bot 跑完 / 提交）就更新 §0 和 §3 并提交。
> 配套文件：`CLAUDE.md`（铁律、场景生成流程、反馈闭环、工具链用法）、`SPEC.md`（设计，当前 v0.5）、`立项卡.md`。

## 0. 现状（最后更新：2026-11-16，第 2 次存档）

| 项 | 值 |
|---|---|
| 当前分支 | `tension-pass`（从 `main` 的 `ed41d40` 切出），工作区干净 |
| 稳定版本 | `main`，标签 `m1-accepted`（用户试玩通过的 M1） |
| 本分支状态 | **"紧张感 / 难度"一轮已做完并实测，等用户试玩确认**。没有合并进 `main` |
| Unity 编辑器 | 开着，Play Mode 已停；自检 / bot / 静音三个开关都是关的 |
| 画质档 | Performant |
| 场景 | `Bootstrap.unity` 已按新布局重建（52 个障碍物、5 只巡逻狗、13 个刷怪点、6 个补给箱、6 个油桶） |
| 数值 | `Assets/Data/CombatConfig.asset`；代码里的初始值已和它同步 |

## 1. 这一轮做了什么（细节在 SPEC v0.5 的变更记录和对应章节）

用户的要求（2026-11-13）："再做一轮优化，更有趣、更刺激、更有紧张感、增加游戏难度；左键开火、右键开镜"。

- **数值集中**：`CombatConfig`（玩家 / 狗 / 队友 / relay / 警报），用 `AgentScripts/Tune.cs` 调。
- **机器狗**：视觉警觉度、嚎叫叫同伴、追击穿插、预判扑咬（闪白后变向才躲得掉）、前摇时继续贴近、硬直免疫、头部状态灯、搜索状态。
- **relay 警报波次**（`AlarmDirector`）：读条拉警报 → 3 s 预兆 → 6 / 8 / 10 只；巡逻变搜索；场上 ≤ 7 只；安全阀；切断即取消剩余增援。读条 8 s，挨打打断 1 s。
- **枪感**：右键开镜、后坐力、连射扩散、准星随散布张开、枪模占位、枪口火光。
- **生存**：治疗针（H）、补给箱（E）、阵亡 → 失败界面 → R 重开、F5 随时重开。
- **队友**：4 发点射、射界被挡会挪位、阵亡后在下一次切断 relay 时半血重新部署、补给箱给队友回 50 血。
- **HUD**（`GameHud`）、**占位音效**（`GameAudio`，代码合成）、**断电**（`BlackoutController`）。
- **灰盒布局**：`LevelConfig.obstacles`，数据在 `AgentScripts/Scaffold.cs` 的 `LevelData`。
- **bot** 校准到普通玩家水平（命中率约 50%）；**自检**重写，27 条探针。

## 2. 实测数据（Performant，1920×1080，占位场景）

- 自检：27 条全部符合期望（最后一次：2026-11-16，提交 `8ab5900` 之后）。
- bot，最终数值（波次 6 / 8 / 10、狗 9.5 m/s、含安全阀与重新部署）连跑 3 局：全部切断三个 relay；用时 121 / 117 / 111 s；击杀 29 只；掉血 60 / 40 / 40；用针 1 / 0 / 0；弹反 9 次出手 7 次成功；帧率中位数 123 / 124 / 115 fps（最低单次采样 94）。
- 调参过程中的对照：
  - 波次 4 / 5 / 6（初稿）：bot 掉血 0–20，太松。
  - 波次 5 / 7 / 9：4 局都只挨 1 下，太松。
  - 波次 6 / 8 / 10、没有安全阀：3 局里 2 局阵亡（队友都倒下了）。
  - 结论：波次大小是主导因素而且很陡，根因是队友倒下后的雪球效应；现在靠重新部署 + 补给回血 + 安全阀缓冲。
- **没有被任何自动化覆盖的**：所有真实按键路径（左键、右键开镜、V、H、E、R、F5、鼠标视角）、声音好不好听、开镜的观感、真人的实际难度。不开自检 / bot 进 Play Mode 8 秒无报错、HUD 正常显示，仅此而已。

## 3. 下一步

- [ ] 1. **等用户试玩**并收集反馈。需要用户确认的设计清单在 SPEC 变更记录 v0.5（8 条）。重点问：难度（太难 / 太简单 → 先改 `alarm.dogsByRelaysCut`）、读条 8 s、开镜手感、弹反窗口、音效是否吵。
- [ ] 2. 按反馈调整。数值用 `Tune.cs` 改资产，改完同步 `CombatConfig.cs` 的初始值；改完跑自检 + 至少 3 局 bot。
- [ ] 3. 用户确认后：合并进 `main`（`git switch main && git merge --no-ff tension-pass`），打标签，更新本文件和记忆。
- [ ] 4. 之后进 M2a（SPEC §13）：3 relay 的 flag 联动落到玩法上、无人机、精英、EMP。开工前先和用户确认范围。

## 4. 已知问题 / 留给后面的

- 难度曲线陡（见 §2）。根治要等 M2b 的倒地 / 扶起和按压力值调节的 Director。
- 完整的潜行路线（从出生点一路蹲到 relay A 不被发现）没有被验证过：bot 是站着走的，4.6 s 就被 `Dog_2` 看见。警觉度和掩体是为它准备的，但走不走得通要人试。
- 补给箱目前只有 bot 弹药 ≤ 45 才会去开，多数局里一个都没开；玩家版的补给节奏没有数据。
- 断电（relay B）之后狗的视觉距离缩到 10 m，但玩家还没有手电，场景也只是变暗一点；"黑暗里被找到"这个瞬间要等 M2b。
- HUD 是 IMGUI 占位；中文日志在 `console get` 里显示成乱码（Windows 控制台编码），所以给机器读的日志行都用英文。
- `Assets/_Recovery/0.unity` 是早先编辑器崩溃留下的恢复副本，没删，已从 git 排除；可以提醒用户在 Project 窗口里删掉。
- 游戏名和命名空间 `FPSGan` 仍是暂定。

## 5. 操作须知（完整版在 CLAUDE.md）

- 编译：`unity command "script recompile"` → 等约 30 s → `unity command "script recompile_status"`（要 `completed` 且 `failed:false`）。命令名带空格必须加引号。
- 开关：`unity command "script run" --file AgentScripts/DevSwitch.cs --entry DevSwitch.Set --args '[自检, bot]'`。两个不能同时开；**收工前必须都关**，否则用户试玩时键鼠没反应。
- 重建场景：`... --file AgentScripts/BakeNav.cs --entry BakeNav.Run`。改布局先跑 `... --file AgentScripts/Scaffold.cs --entry LevelData.ApplyToAsset`。
- 调数值：`... --file AgentScripts/Tune.cs --entry Tune.Set --args '["dog.chaseSpeed", 9.5]'`。
- 自检约 95 s，结果在 Console 搜 `[SELFTEST]`；bot 一局约 2 分钟，日志在 `Autoplay/run_*.log`。
- `/tmp` 下的辅助脚本（会丢，丢了重写）：`readlog.py`（解析 `console get` 的 JSON，打印含关键字或 error / warn 的行）、`rstatus.py`（解析 recompile_status）、`botrun.sh` / `botline.sh`（进 Play、等 `[RESULT]`、打印摘要、退出 Play）。
- 编辑器不在了（`unity status` 里没有这个工程）：`unity open "C:/Users/Lenovo/FPS_gan"`，就绪后 `unity command "editor set_auto_tick" --enabled true`。
- auto 模式的安全判定服务偶尔不可用，表现为 Bash / Edit / Write 全部被拦、只有读操作能用（2026-11-16 上午持续了一个多小时）。遇到时不要空转重试，告诉用户并等恢复。
- git：`main` = 已验收；工作在分支上做；`Screenshots/`、`Autoplay/`、`.plastic/`、`Assets/_Recovery/` 已忽略。
