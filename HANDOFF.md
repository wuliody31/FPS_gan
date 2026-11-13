# HANDOFF — 断点续作记录

> **用户输入"继续"时：先读完本文件，然后从 §4"下一步"里第一条没打勾的做起，不要重新讨论已定的设计，不要向用户复述本文件。**
> 每到一个检查点（编译通过 / 场景重建 / 自检全绿 / bot 跑完 / 提交）就更新 §0 和 §4 并提交。
> 配套文件：`CLAUDE.md`（铁律、反馈闭环、工具链用法）、`SPEC.md`（设计）、`立项卡.md`。

## 0. 现状（最后更新：2026-11-13，第 1 次存档）

| 项 | 值 |
|---|---|
| 当前分支 | `tension-pass`（从 `main` 的 `ed41d40` 切出） |
| 稳定可玩版本 | `main`，标签 `m1-accepted`（用户已试玩通过） |
| 工作区 | **改到一半，还没编译过，现在肯定有编译错误**（见 §5）。半成品已提交为 WIP |
| Unity 编辑器 | 开着，Play Mode 已停，自检 / bot 开关都是关的 |
| 画质档 | Performant（用户已同意切换；实测 126–131 fps @1080p，占位场景） |
| 场景 | `Assets/Scenes/Bootstrap.unity` 还是 M1 的生成结果，**还没按新 SceneBuilder 重建** |

如果用户想在这期间试玩：切回 `main`（`git switch main`）就是 M1 验收版。

## 1. 用户最近的要求（原话要点）

1. "试玩手感还不错"——M1 手感通过。
2. "2 设计同意"——SPEC v0.4.1 变更记录里的 6 条实现期设计（三通道侦测、队友不打未察觉敌人、无友伤、完美猛击弹药直接入备弹、油桶参数等）已确认。
3. "可以再做一轮优化，使游戏更有趣，more fun 更刺激，更有紧张感，增加游戏难度"。
4. "左键开火，右键开镜"——右键要做成真正的开镜。
5. "确认好基础建模游戏逻辑没有问题，可切"——可以切 Performant（已切）。
6. 最新："保存完整的所有信息，下次我输入继续的时候，无损衔接继续"。

已完成并合并：M1（Performant 实测、合并进 `main`、打标签）。正在做：第 3、4 条，即本分支。

## 2. 本轮（tension-pass）已定的设计

目标：让 5 只狗打不疼 bot 的局面变成"有压力、会掉血、要做决定"，同时给玩家足够的预警信息，难而公平。

**数值来源**：新建 `CombatConfig`（ScriptableObject，`Assets/Data/CombatConfig.asset`），玩家 / 狗 / 队友 / relay / 警报数值都从它读（落实 CLAUDE.md 铁律 6）。代码里的字段初始值只在新建资产时用一次。

**机器狗更凶、更会配合**
- 视觉警觉度：看见后要盯一段时间才确认（6 m 内 0.15 s，25 m 处 1.5 s，目标蹲着 ×1.6）；警觉度过半会停下来盯着看（给玩家的预警）。脚步声和枪声仍然立刻确认。
- 嚎叫：靠自己眼睛 / 耳朵 / 挨打发现目标的狗，0.3–0.9 s 后叫来 20 m 内还没察觉的同伴（被叫来的不再往外传）。
- 追击时左右穿插（幅度 2.5 m，6 m 内改直线），加速度 30（原 Unity 默认 8）。
- 扑咬：起跳距离 3.0 → 2.6 m（解决"站着弹反够不着"），冲刺速度 11 → 13 m/s；方向在弹反窗口开始时锁定，并按目标当时的速度预判落点——一直朝一个方向跑躲不掉，要在头部闪白后变向 / 急停 / 弹反；扑咬走 NavMesh，不会穿墙。
- 硬直：单发 ≥ 18 才硬直（玩家步枪 20 可以，队友 16 不行），硬直后 0.8 s 免疫，避免被连射定身。
- 头部灯是状态提示：巡逻暗红 → 警觉变黄 → 追击红 → 前摇橙色渐亮 → 弹反窗口闪白 → 被打翻青色闪烁（可处决）。
- 新状态 `Investigate`（搜索，仍算未察觉）。

**relay 警报波次**（`AlarmDirector`，M2b 的 AI Director 的前身）
- 第一次开始读某个 relay 就拉警报：3 s 预兆（HUD 倒计时 + 警报音 + 环境音静默）→ 从刷怪点刷出一波已察觉的狗，数量按已切 relay 数取 4 / 5 / 6；场上存活上限 7 只（= SPEC 的 14 威胁点），超出的排队每 2 s 补。
- 预兆开始时，70 m 内还没察觉的巡逻狗转为向 relay 搜索（落实 `alert` 的"巡逻变搜索"）。
- 公平规则沿用 SPEC §6.4：不在小队成员 15 m 内刷、优先刷在玩家看不见的点、只刷怪不扣血。
- relay 读条基础时间 5 → 8 s（要比"预兆 + 狗跑过来"长，波次才会在读条途中赶到）；读条时挨打打断 1 s；松手仍按 10%/s 衰减。

**枪感**：右键开镜（FOV 60 → 40，举枪 0.15 s，散布 ×0.5，后坐力 ×0.65，移动 3 m/s，不能冲刺，鼠标灵敏度按 FOV 缩放）；后坐力（每发上跳 0.7°、左右 ±0.3°，镜头自己回正）；连射扩散（每发 +0.35°，上限 3°，每秒恢复 5°；移动 ×1.4，蹲 ×0.8）；准星按当前散布张开；枪模占位（几个盒子）会随开镜 / 后坐 / 换弹移动；枪口火光。

**生存**：治疗针（H，开局 2 支，3 s，+50，注射时不能开火）；补给箱（E，一次性，弹药补满 + 1 支针，位置用 LevelConfig.supplyPoints 已有的 6 个点）；玩家死亡 → 任务失败界面 → R 重开；F5 随时重开。

**HUD**（IMGUI 占位，`GameHud`）：血条 / 治疗针 / 弹药 / 换弹条 / 猛击冷却；任务目标与 relay 方位标记（B、C 要切断 A 后才显示）；警觉度弧段（指向正在注意你的狗）与画面外已察觉的狗；受伤方向弧段 + 红晕 + 低血量脉冲；警报倒计时与"增援抵达"；弹反 / 处决 / 读条 / 补给箱提示；失败界面；fps。

**音效**（`GameAudio`，全部代码合成）：枪声、换弹、狗前摇低吼、嚎叫、受伤、爆炸、警报、弹反、处决、读条嗡鸣、暴露 sting、低血量心跳、被追时的紧张脉冲。自动化运行时静音；菜单 `FPSGan/Dev/Mute Audio` 可手动静音。

**灰盒掩体**：`LevelConfig.obstacles`（集装箱 / 墙 / 矮掩体 / 箱子），由 SceneBuilder 生成并烘进 NavMesh。**布局数据还没写**（§4 第 3 步）。

**断电**：`BlackoutController`——relay B 切断后可断电的灯熄灭、月光 ×0.45。

**bot**：水平调成"不太熟练的人"（20 m 开火、0.4 s 反应、1.5° 误差、0.08 s 跟枪延迟、7 m 内边打边退、50% 概率弹反、血 ≤ 50 打针、弹药 ≤ 45 去开补给箱、只打看得见的敌人）。

## 3. 本轮已写的代码（全部未编译验证）

新增：
- `Assets/Scripts/Core/CombatConfig.cs`：`PlayerTuning / DogTuning / MateTuning / RelayTuning / AlarmTuning`。
- `Assets/Scripts/Core/BlackoutController.cs`
- `Assets/Scripts/Gameplay/StimPack.cs`、`SupplyCrate.cs`
- `Assets/Scripts/Director/AlarmDirector.cs`
- `Assets/Scripts/UI/GameHud.cs`
- `Assets/Scripts/Audio/GameAudio.cs`
- `Assets/Scripts/RuntimeServices.cs`：每次加载游戏场景时创建 `[Runtime]` 物体，挂 CombatFeedback + GameHud + GameAudio（随场景销毁重建，重开不留旧引用）。

重写 / 修改：
- `AI/DogAI.cs`（重写，见 §2）；静态 `DogAI.All`、事件 `StateChanged` / `Howled`；`ForceAware()`、`Investigate()`、`Target`、`Suspicion`、`IsKnockedDown`。
- `Squad/SquadMate.cs`（重写）：读配置；射界被队友挡住时横向挪位；`ShotsHit`；事件 `Fired`。
- `Gameplay/Weapon.cs`（重写）：开镜 / 后坐 / 扩散；`Reserve` 改为属性；`FireAt` 返回 bool；`RefillAll()`；`Suppressed`；事件 `ReloadStarted / ReloadFinished / DryFired`；数值属性 `MagSize / Damage / RoundsPerMinute / ReloadTime`。
- `Gameplay/PlayerMotor.cs`（重写）：读配置；`AimBlend`、`AddRecoil()`、`IsMoving`、`IsDead`、`WalkSpeed`；死亡处理（调用 `GameState.Lose`）。
- `Gameplay/MeleeSlam.cs`（重写）：读配置；`HasExecuteTarget`、`Cooldown`、`PerfectSlamAmmo`、`ExecuteAmmoRefund`；事件 `Slammed / PerfectSlammed / Executed`。
- `Gameplay/CombatFeedback.cs`（重写）：去掉 OnGUI（准星移到 GameHud）；枪口火光；`HitMarker01`、`LastHitKill`；不再自己自动创建。
- `Gameplay/Health.cs`：`DamagedFrom`、`Healed`、`Heal()`。
- `Gameplay/ExplosiveBarrel.cs`：加了爆炸事件（**命名冲突，见 §5**）。
- `Core/GameState.cs`（重写）：`Lose()`、`Restart()`、`IsOver`、`LoseReason`；R / F5 重开。
- `Objectives/RelayObjective.cs`（重写）：读配置；静态 `All`；事件 `AlarmRaised / Interrupted / Completed`；`IsLocked`、`PlayerInRange`、`InterruptRemaining`、`Duration`、`InteractRadius`；顶灯随状态变色；OnGUI 移到 GameHud。
- `Core/SceneBuilder.cs`（重写）：生成顺序改为"静态几何 → 烘 NavMesh（只看物理碰撞体）→ 再放油桶 / 玩家 / 队友 / 狗 / Director"；新增障碍物、补给箱、枪模、边界墙、断电控制器；去掉静态占位靶和刷怪点方块（改画 Gizmo）；`SetCombatConfig()`。
- `Core/LevelConfig.cs`：`ObstacleDef` + `obstacles`。
- `Core/DevFlags.cs`：`MuteAudio`。`Core/AssetRefs.cs`：`CombatConfigPath`。
- `AutoPlayBot.cs`（重写，见 §2）；静态 `Instance`。

没动、但**必须跟着改**的：`Assets/Scripts/Dev/DevSelfTest.cs`（见 §5）。

## 4. 下一步（按顺序做，做完打勾）

- [ ] 1. 修掉 §5 列的编译阻塞，`script recompile` 到 0 error。
- [ ] 2. 建 `Assets/Data/CombatConfig.asset`（脚本里：没有才新建，已有不覆盖）。`AgentScripts/BakeNav.cs` 里加 `sb.SetCombatConfig(...)`；`Scaffold.cs` 的 `Scaffold.Create` 同步。
- [ ] 3. 写灰盒布局数据（`AgentScripts/Scaffold.cs` 的 `LevelData`，加 `Obstacles()` 和一个只改布局字段的 `ApplyLayout()`）：出生点到 A 之间三条通道（集装箱排）、A 区围合、B 区房间（留门）、C 区与途中的散落掩体；巡逻路线按通道重排（保持离出生点 ≥ 30 m 或被掩体挡住视线）；每个 relay 周围 15–60 m 内至少 3 个方向的刷怪点（现有：A 有 A1/A2/S1/S2，B 有 B1/B2，C 有 C1/C2，各补 1–2 个）。
- [ ] 4. `BakeNav.Run` 重建场景，控制台 0 error；Scene 视图俯视截图检查布局；进 Play 截 Game 视图检查 HUD 和枪模。
- [ ] 5. 重写 `DevSelfTest`：保留原有探针并适配新接口；新增——开镜 / 散布 / 后坐力数值、治疗针、补给箱、警觉度（远处要盯一会儿才确认、蹲着更慢）、嚎叫叫来同伴、警报波次（预兆 3 s、刷出数量、不在 15 m 内刷、巡逻狗转搜索）、读条被打断、玩家死亡进入 Lost。步枪 TTK 探针改用运行时造的 60 血靶子（场景里的静态靶已删）；克隆狗改用 `AlarmDirector.Instance.dogTemplate`。跑到全绿。
- [ ] 6. bot 连跑 3 局以上，记录：是否通关、掉血、用针数、弹药、用时、帧率（Performant）。目标区间：bot 通常能通关但明显掉血（单局掉血 60–150、会用到治疗针），不是 0 伤，也不是必死。按数据调 `CombatConfig`（先调波次数量和狗的穿插 / 预判，再动别的）。
- [ ] 7. SPEC 升 v0.5：把 §2 的内容写进对应章节和变更记录（relay 读条 8 s、打断、警报波次是 Director 之前的过渡方案、狗的新数值、开镜 / 后坐力、治疗针已提前实装、补给箱、F5、HUD、占位音效、障碍物数据）；§13 标注 M1 已验收；§15 更新待调项（弹反够不着已通过 2.6 m 起跳解决，待实测）。
- [ ] 8. CLAUDE.md：数值改 CombatConfig 的规矩、场景生成顺序、RuntimeServices、新的 AgentScripts、"长文件用 Write 工具写，不要用超长 heredoc"。更新记忆文件。
- [ ] 9. 按功能分几次提交到 `tension-pass`；把自检 / bot 开关都关掉；给用户报告：做了什么、实测数据、怎么试玩、哪些是我定的需要确认。**不要自行合并进 `main`**，等用户试玩。

## 5. 已知的编译阻塞与必改项

1. `AutoPlayBot.TickParry` 调用了 `melee.TrySlam()`，`MeleeSlam` 里还没有这个方法。要加：不在冷却、不在前摇时启动 `DoSlam` 协程并返回 true（走真实前摇，不是 `DebugSlamNow`）。
2. `ExplosiveBarrel` 里新加的静态事件叫 `Exploded`，和已有的实例属性 `public bool Exploded` 重名。把事件改名为 `Detonated`，`GameAudio` 里的订阅同步改。
3. `DevSelfTest.cs` 还在用已删除的成员：`weapon.roundsPerMinute` → `RoundsPerMinute`，`weapon.reloadTime` → `ReloadTime`，`motor.walkSpeed` → `WalkSpeed`，`melee.perfectSlamAmmo` → `PerfectSlamAmmo`，`melee.executeAmmoRefund` → `ExecuteAmmoRefund`；`GameObject.Find("Target_Dog")` 的靶子已不存在。第 1 步先做最小改动让它编译过，第 5 步再整体重写。
4. relay 探针的期望值会变：`baseTime` 现在是 8 s，`DebugHold(2.5f)` 推进 0.3125 而不是 0.5。
5. 其余新文件没编译过，可能还有拼写 / 命名空间错误，按编译器报的逐条修。

## 6. 操作须知（细节在 CLAUDE.md 的"反馈闭环"）

- 编译：`unity command "script recompile"` → 等约 25 s → `unity command "script recompile_status"`（要 `completed` 且 `failed:false`）。命令名带空格必须加引号。
- 读控制台：`unity command "console get" > /tmp/cc.txt` 后用 `python /tmp/readlog.py /tmp/cc.txt SELFTEST STEALTH`（脚本在 /tmp，丢了就重写：解析 JSON 的 `entries`，打印含关键字或 level 为 error / warn 的行）。
- 开关：`unity command "script run" --file AgentScripts/DevSwitch.cs --entry DevSwitch.Set --args '[自检, bot]'`。两个不能同时开；**收工前必须都关**，否则用户试玩时键鼠没反应。
- 重建场景：`unity command "script run" --file AgentScripts/BakeNav.cs --entry BakeNav.Run`（Play Mode 中会拒绝执行）。
- bot 日志：`Autoplay/run_*.log`（不进版本库）。截图：`unity command "capture game_view" --output-path Screenshots/x.png`。
- 写 C# 文件用 Write 工具；一条 Bash 命令里塞多个大 heredoc 会被截断导致整条命令失败（本轮踩过）。小改动用 `python - <<'EOF'` 做带断言的字符串替换。
- 测试代码里所有循环都要有上限；协程里禁止不带 yield 的 while。
- git：`main` = 已验收；里程碑在分支上做；`Screenshots/`、`Autoplay/`、`.plastic/`、`Assets/_Recovery/` 已忽略。

## 7. 对比基线（M1 验收时的数据）

- 自检：出生点 6 s 内 5 只狗都未察觉；蹲着 4 m 背后不被发现；暗杀一枪毙命；15 m 外的狗被枪声惊动、40 m 外不受影响；1.8 m 蹲着处决成功 +15 发；步枪 3 枪 60 → 0；换弹 −30；1 s 走 5 m；扑咬 20 / 次；弹反打翻 +10 发；relay：B 锁定、0.50 → 0.30 衰减、切 A 后 alert；队友跟随 6 m、能击杀；油桶连锁、敌 60 / 友 20。
- bot（M1，无波次、无掩体）：A 约 22–24 s，B 约 40 s，C 约 64 s；开 23 枪；5 只狗全灭；**掉血 0**；队友开 8 枪。这就是"难度太低"的证据。
- 帧率：Performant 126–131 fps，High Fidelity 105–119 fps（1920×1080，占位场景）。

## 8. 等用户决定 / 需要告知用户的事

- 本轮所有新设计（§2）都是我按"更刺激、更难"的要求定的，做完要在报告里列出来请用户确认，尤其是：relay 读条 5 → 8 s；警报波次的数量；治疗针和补给箱提前到现在做（SPEC 原计划 M2b）。
- `Assets/_Recovery/0.unity` 是早先编辑器崩溃时 Unity 留下的恢复副本，没删，已从 git 排除；可以提醒用户在 Project 窗口里删掉。
- 游戏名和命名空间 `FPSGan` 仍是暂定。
