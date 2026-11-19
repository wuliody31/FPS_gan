# HANDOFF — 断点续作记录

> **用户输入"继续"时：先读完本文件，然后从 §3"下一步"里第一条没打勾的做起，不要重新讨论已定的设计，不要向用户复述本文件。**
> 每到一个检查点（编译通过 / 场景重建 / 自检全绿 / bot 跑完 / 提交）就更新 §0 和 §3 并提交。
> 配套文件：`CLAUDE.md`（铁律、场景生成流程、反馈闭环、工具链用法）、`SPEC.md`（设计，当前 v0.9；v0.6 起各版都待确认）、`立项卡.md`。

## 0. 现状（最后更新：2026-11-19 10:45，第 20 次存档＝v0.9 枪兵 / 无人机加量加强 + 地图建筑：自检 84 行全绿，bot 3 局 = 2 胜（S / S）/ 1 负；§3 没有待办，等用户）

| 项 | 值 |
|---|---|
| 当前分支 | 反馈的改动提交在 `m2a`；M2b 在 `m2b` 分支上做（从 `m2a` 切出）。**都没有合并进 `main`**（用户没有明确说合并） |
| HEAD | 本次提交：v0.9 枪兵 / 无人机加量加强 + 地图建筑。它前面是 `f8340dc` M2d bot 3 局调参、`c1f1d3c` M2c 撤离防守 + 登船 + 结算、`fe863b0` M2b-6 bot 学会协助和扶人、`a51b5ac`（SPEC §13 进度）、`19cdb4f` M2b-4a 倒地 / 流血 / 扶起、`eabab8b` M2b-3 第 2 名队友 + 指令轮盘、`1c646e8` M2b-2 收尾（文档）、`2700dde` M2b-2b 两个投掷能力、`e071d36` M2b-2 接进场景 / HUD / 音效 / 自检 / bot、`9ee3ac8` 补完、`46897f5` WIP。`m2a` 的最后一个提交是 `2756303` 试玩反馈（二）精英加强 |
| 工作区 | 干净 |
| 稳定版本 | `main`，标签 `m1.5-accepted`：M1 + 紧张感 / 难度一轮 + 试玩反馈调整，用户已确认 |
| 正在做 | M2b-1 / 2 / 2b / 3 / 4a / 6、M2c（撤离防守 + 登船 + 结算）、M2d（bot 3 局调参）都已完成；**M2b-4b（手枪 + 拖拽）和 M2b-5（标记 / 空投 / 支援位技能）用户说跳过**。用户 2026-11-18 自己打过一次（登船，评级 S），随后要的"枪兵 / 无人机加量加强 + 地图建筑更丰富"（§3 第 13 条）**也做完了，待他试玩**。**§3 里现在没有没打勾的条目**：下一步等用户——试玩 v0.9 的反馈，或者指定下一个阶段（SPEC §13 里排在后面的是 M3 画面与音频、M4 性能与稳定；被跳过的 M2b-4b / M2b-5 要他再提才做） |
| Unity 编辑器 | 开着：2026-11-19 10:05 左右我按 §5 重开的（它 11-18 约 21:39 被正常关掉过——`Editor.log` 结尾是完整的关闭流程，不是崩溃，也不是我关的）。之前的记录：11-17 19:31 被正常关闭过，11-18 10:20 我按 §5 重开的；`selfTest=False autoPlay=False order=nearest` |
| 画质档 | Performant |

用户 2026-11-16 的两条指示：① 试玩反馈（狗伤害偏高、开镜和后坐力不明显、弹反来不及）→ 已改，用户答复"可以接受，保留改动"；② "继续做下一步" → 即 M2a，范围按 SPEC §13，没有另外约定。

## 1. M2a 的范围与已定的设计

SPEC §13 的 M2a：3 relay 自由顺序 + flag 联动 + 无人机 + 精英（护甲 / 散热口 / 迫击）+ EMP 手雷。退出标准：bot 单机通关，B / C 两种顺序都能过。

**共用**
- `IEnemy` + `EnemyRegistry`（Gameplay）：狗、无人机、精英都登记；队友、bot、HUD、音效、警报上限都认它，不再只认 `DogAI`。`IEmpTarget.OnEmp()`。
- 数值加在 `CombatConfig`：`DroneTuning`、`EliteTuning`，EMP 相关放 `PlayerTuning`。

**EMP 手雷（§7.6）**
- G 投掷；携带上限 2，**开局带 1 个**（SPEC 没写开局数量，这是我定的，要写进 SPEC 待确认）；抬手 0.5 s（期间不能开火），引信 1.2 s，半径 6 m，只影响敌人。
- 狗：瘫痪 3 s，可处决，无伤害倍率。无人机：坠毁，砸伤落点 3 m 内的敌人 20。精英：打断当前动作，散热口暴露 2.5 s。
- C 区入口一个固定拾取点（`LevelConfig.empPickups`），走过去自动补满。

**无人机（§7.2）**
- 40 HP、威胁点 3。悬停巡逻 → 索敌 → 盘旋（半径 12–18 m、高 6–9 m）→ 预警 0.6 s（红光 + 提示音）→ 俯冲点射（8 × 3 发，间隔 0.15 s，弹道可见 60 m/s）→ 拉升，冷却 3 s。
- 不走 NavMesh，纯运动学飞行，高度始终高于掩体。目标：正在读 relay 的人优先，其次最近的小队成员。
- 侦测：视觉 35 m / 断电 15 m（带警觉度），枪声爆炸 35 m。未察觉时受伤 ×3（一枪一架）。发现目标后会叫醒 25 m 内的狗；狗的嚎叫也会叫醒它。
- 子弹对移动目标只做一部分预判：走着的人大多躲得掉，站着读条的人躲不掉。（原定 50%，实装时改成 30%，原因见 §3 第 2 条。）

**警报波次改为按威胁点混编**
- 狗 2 点、无人机 3 点；已察觉的敌人合计 ≤ 14 点（原来是"狗 ≤ 7 只"）。
- 波次：第 1 / 2 / 3 个 relay = 6 狗 / 5 狗 + 2 机 / 7 狗 + 2 机（总点数和原来的 6 / 8 / 10 只狗相同）。A 之后才有无人机，这就是 `alert` 的"无人机上限 +50%"（A 永远先切）。
- 精英在场时上限 ×0.3（SPEC §6.2）。
- `alert` 的"巡逻变搜索"：A 切断时，所有还没察觉的巡逻单位离开固定路线，在各自区域里游荡搜索。

**精英「破城者」（§7.3、§4.1）**
- 1200 HP、3 m/s，不计威胁点。平时休眠在 C 区岗位上；小队进入 relay C 30 m 内（或它挨打）就启动。
- 护甲 ×0.5。背部散热口 ×2，只在两种情况暴露：迫击炮发射窗口（发射前 0.5 s 起共 1.5 s，狂暴 2 s）；被 EMP 后 2.5 s。
- 转身很慢（40°/s），可以绕背。
- 迫击炮：40 伤害、半径 4 m、预警圈 1.5 s（自发光）、间隔 6 s（狂暴 4 s）；优先打正在读条的人。只伤小队。
- 召唤 2 只狗，冷却 20 s（狂暴 12 s）。HP < 50% 狂暴。
- 断电时感知距离 45 → 14 m（3 s 内有枪声则恢复），感知不到目标就不开炮。
- relay C 切断时若还活着：停炮，5 s 后退场。被击杀：掉一个战利品箱（EMP ×2 + 弹药补满 + 1 支针；"三选一"留到 M2b）。
- HUD 顶部 Boss 血条，散热口暴露时提示。队友和 bot 会走出迫击炮预警圈。

**bot**：`DevFlags.BotOrder`（"BC" / "CB"）指定顺序；躲预警圈；会打无人机；EMP 留给被 3 只以上的狗围住或精英在 15 m 内时。

**关卡数据**：B、C 区各加巡逻狗；开场 1 架悬停无人机，C 区 1 架；精英岗位在 relay C 北侧；EMP 拾取点在 C 区南入口。

## 2. 上一轮（已合并）留下的结论，M2a 调难度时要用

- bot 是按"普通玩家"校准的（命中率约 50%），至少跑 3 局再下结论，单局方差很大。
- 难度对波次大小非常敏感：差 1 只狗，bot 就从几乎无伤变成一半局数阵亡。缓冲手段有三个：队友重新部署、补给箱给队友回血、安全阀（玩家血 < 40% 或队友倒下时暂停增援）。
- 用户对整体难度的评价是"适中"（当时：6 / 8 / 10 只狗、扑咬 20）。之后扑咬降到 15、弹反变容易，实际偏松；M2a 加了无人机和精英后再整体看。
- 真实按键路径没有任何自动化覆盖，每轮都要用户亲手试。

## 3. 下一步

- [x] 1. **M2a-1 代码落地**（已提交 `1fd6ede`）：新建 `EnemyRegistry` / `EmpGrenade`，`DogAI` / `SquadMate` / `AutoPlayBot` / `GameHud` / `GameAudio` / `ExplosiveBarrel` / `SceneBuilder` / `CombatConfig` / `LevelConfig` / `DevSelfTest` / `Scaffold` 接入；`Bootstrap.unity` 与 `LevelConfig.asset` 已重建。**不要重做本条。**
- [x] 1b. **M2a-1 验收补完**（2026-11-16 14:25 完成：自检 33 行全绿含 emp A / B / C；bot `run_20261116_142310.log` 113 s `ALL_RELAYS_CUT` hp=100）：① `script recompile` + `console status` 确认 0 error；② 自检跑一次，搜 `[SELFTEST] DONE`，确认新增 EMP / 登记表探针全绿；③ bot 跑 1 局，只回传 `botsum.sh` 摘要；④ `DevSwitch.Set '[false, false]'` 复位 bot / 自检，`Mute '[false]'`；⑤ 更新 §0 / §3 并提交。
- [x] 2. **M2a-2**（已提交 `ebd4098`）：`DroneAI` / `EnemyBullet`；`AlarmDirector` 按威胁点混编（6 / 5+2 / 7+2，已察觉 ≤ 14 点）；alert 巡逻变搜索；B、C 区 3 条新巡逻狗路线 + 2 条无人机路线（`LevelConfig.dronePatrols`）；EMP 脉冲改竖直圆柱（`player.empHeight`）；`GrenadeThrower` / `EmpPickup` 拆成独立文件。自检 39 行全绿；bot 3 局全部通关（掉血 16 / 16 / 24，119–130 s，每局击落 6 架，帧率中位数 117–121）。**不要重做本条。**
  - 实现时定的细节（要写进 SPEC v0.6）：子弹预判只有 30%（`drone.bulletLead`；§1 原写 50%，那样走路只差 0.5 m，等于命中半径，躲不躲得掉全看运气）；预警的 0.6 s 里无人机悬停不动；发现目标 / 刷出来后至少盘旋 1.5 s 才第一次俯冲；最低飞行高度 4 m。
  - bot 对无人机：看到红灯就横着走、不开镜。子弹命中率 3 局分别 2/30、11/21（多数打在队友身上）、3/22。难度仍偏松，按 §2 等精英做完再整体看。
- [x] 3. **M2a-3**（已提交 `39ec7f6`，收尾的小改在本次提交）：`EliteAI` / `EliteVent` / `MortarShell` / `LootCrate`；`CombatConfig.elite`、`alarm.eliteCapMultiplier`；`LevelConfig.elitePosts`；HUD 的 Boss 血条 / 散热口提示 / 红圈警告；音效；队友和 bot 躲红圈；`DevFlags.BotOrder` + `DevSwitch.Order`。自检 47 行全部符合期望（新增 elite A–H）；bot B→C 2 局（173 / 177 s）、C→B 3 局（212 / 221 / 197 s）全部通关，掉血 0–71，帧率中位数 105–110。**不要重做本条。**
  - **bot 没有走通的两条线**：5 局里精英都是被队友隔着护甲磨死的（70–116 s），bot 从没在精英活着时读完 C。"抢着切 → 精英退场"只有自检 elite G 覆盖（走真实的 relay 切断事件）；"绕背打散热口"只有 elite B 覆盖（直接把玩家放到背后）。
  - 实现时定的细节都写进了 SPEC §7.3 并标"待确认"。
  - 截图 `Screenshots/selftest_elite_mortar.png`（开炮中：红圈、散热口、Boss 血条）、`selftest_elite_mortar_late.png`（落地前 0.2 s）、`selftest_drone_warn.png`（无人机预警）。红圈亮度调过三轮：`_UnlitColor` 不是 HDR 属性，写进去的值按伽马解释，0.3 近乎黑、2 以上整片过曝。
- [x] 4. SPEC 升 v0.6（§4.1 / §6.8 / §7.2 / §7.3 / §7.6 / §8 / §10 / §11 / §13 / §15 / 变更记录）、CLAUDE.md（目录、生成顺序、bot 行为、开关纪律）、本文件、记忆（3 条）已更新；开关全关、顺序改回默认。
- [x] 5. **用户已试玩 M2a（2026-11-17）**，没有说"通过 / 合并"，给了四点反馈（原话）："1 队友数值降低，2 精英怪强度不足，补充新特殊玩法增强精英怪能力 3 增加怪物数量 3 增加持枪人形怪物，补充完上三点进入 M2b"。→ 第 6–9 条。**`main` 仍然没有合并**：用户没有明确说合并，继续在 `m2a` 上改；M2b 从 `m2a` 切 `m2b` 分支。
- [x] 6. **队友削弱**（未提交，和第 7 条一起提交）：`mate.damage` 16 → 12、`burstPause` 0.5 → 0.8、`aimErrorDeg` 3.5 → 4.5、`maxHP` 120 → 100。资产和 `CombatConfig.cs` 初始值都已改；自检 `redeploy` 行的期望跟配置走。
- [x] 7. **枪兵 + 怪物数量**（已提交 `6905b92`，连同第 6 条）。自检 51 行全绿；bot B→C 两局 A、B 都通过并掉血（A 点 −48 / −21，B 点各打 1 针），C 点 1 局通关、1 局超时（原因见下一条）。**不要重做本条。**
  - 已完成：`GunnerAI` + `EnemySense`（新文件）；`CombatConfig.gunner`；`LevelConfig.gunnerPatrols`；`SceneBuilder.CreateGunner / BuildGunners`（`ElitePart` 改名 `BodyPart`）；`AlarmDirector` 三种敌人按比例穿插出场（`gunnerTemplate`、`GunnersSpawned`）；bot（枪兵交战距离 32 m、被激光指着时横移）、HUD、音效；自检 `gunner A–D`，`alarm B` 改成核对不变量；`Tune.SetGunnerWaves`。
  - **数量试过两版**。第一版（波次 7 狗 + 1 枪 / 6 + 2 机 + 2 枪 / 8 + 2 + 3，上限 18，巡逻 10 狗 + 3 机 + 4 枪）：bot B→C 3 局全部在 relay A 第一波阵亡（39 / 40 / 47 s）。主因是 `alarm.investigateRadius` = 70 m 把 B、C 区的巡逻单位全引到 A（日志 `9 patrol units investigating`）。随后用户发来"调整狗，枪兵，无人机数量适中"。
  - **现在的数值（适中）**：波次 `dogsByRelaysCut` {6, 5, 6}、`dronesByRelaysCut` {0, 2, 2}、`gunnersByRelaysCut` {1, 1, 2}；`maxAwareThreat` 16；`investigateRadius` 40；巡逻 9 狗（加了 `CEast`）+ 2 机 + 3 枪兵（`AYardNorth` / `BInside` / `CWest`）。资产、`CombatConfig.cs` 初始值、`Scaffold.cs`、场景都已同步；`VerifyScene` 无脚本丢失。
  - 待做：bot B→C、C→B 各跑；注意**旧精英 + 削弱后的队友**下 bot 可能卡在 C（队友磨不动精英了），那是第 8 条要解决的，本条只看 A、B 的结果和掉血。
- [x] 8. **精英加强**（本次提交）：`EliteAI.cs` 整体重写（`EliteAction`：迫击炮 / 冲撞 / 过热 / 机炮 / 震地，一次一个动作）；`EliteTuning` 新字段；护甲 ×0.3、HP 1400；自检 `EliteMovesProbe`（elite I–M）；bot 的 `Evade`（红圈 / 冲撞通道 / 机炮，0.35 s 反应时间）和 `TryVentShot`；队友让出冲撞通道；HUD 提示；音效。**不要重做本条。**
  - 实现过程中改过两处规则：① 精英只在"到目标之间没有东西挡着"时才冲，蓄力锁定的那一刻再查一次（第一版只查起步 5 m，bot 一局里它自己撞墙 6 次，等于白送散热口窗口）；② bot 躲招加了 0.35 s 反应时间（没有的话精英一招都打不中）。
  - 细节和实测都在 SPEC §7.3 的 v0.7 段落和变更记录里。
- [x] 9. 6–8 的验收：自检 56 行全部符合期望；bot 新精英 7 局（B→C 3 局、C→B 4 局）6 局通关、1 局阵亡，整局掉血 54–236，帧率中位数 112–119；SPEC 升 v0.7、CLAUDE.md 已更新。
  - **留给后面的**：精英掉的血里玩家 / 队友 / 油桶各占多少没有量（`Health` 的事件不带来源）。有两局 bot 只打了 2–3 发散热口精英还是死了。M2b-1 里给 bot 日志加伤害归属。
- [ ] 10. **进入 M2b**：`git switch -c m2b`（从 `m2a`，不合并 `main`）。SPEC §13 的 M2b 很大，拆成六步，一步一个提交；退出标准是"Director 日志出现完整三态循环，且出现 ≥ 4 种遭遇卡"，所以先做 M2b-1。
  - [x] **M2b-1 Director v2 核心**（SPEC §6.1–§6.6、§6.8；本次提交）。**不要重做。**
    - 做了什么：`AlarmDirector.cs` 用 `git mv` 改名 `AIDirector.cs`（保住脚本 GUID）并整体重写——压力值 P、build-up / peak / relax、散兵预算、遭遇卡（先抽卡、放 3 s 预兆、再落地）、`[DIRECTOR]` 日志；`CombatConfig.director`（`DirectorTuning` + `EncounterCard`，牌组 6 张，是资产里的一个列表，不是单独的 ScriptableObject）；`alarm` 里删掉了三张波次表和 `holdReinforcementsBelowHP`；`Health.DamagedBy`（伤害归属）；`Weapon.DebugSetAmmo`；`SquadMate.Redeploy`；`Tune.SetCapBase` / `Tune.Cards`（删了 `SetWaves` 等三个）；bot 日志加 Director 小结和精英伤害归属；HUD 预兆文字；自检 `alarm A / B` 改写 + `director A–E`，自检开头把 Director 冻住。
    - 和 SPEC §6.1–§6.6 原文不一样的地方全部列在 SPEC §6.8 的表里（低弹药项只看玩家、`capBase` [4, 6, 8, 10]、散兵 12 s 冷却、精英在场时不发卡也不补散兵、"压制"卡先用枪兵顶替）。
    - 验收：自检 61 行全部符合期望；bot 8 局的日志每局都有完整三态循环，合计出现全部 6 种卡；用 `dircheck.py`（在 `C:/Users/Lenovo/.claude/jobs/7ef5cec2/tmp/`，会丢，丢了照 SPEC §14 趣味验收 4 重写）逐行核对：已察觉威胁点从没超过 16，每张卡落地时都放得下。
    - **bot 的通关率不好看，问题在精英战，不在 Director**：最终代码 5 局 = 2 通关 / 2 阵亡 / 1 超时（精英剩 33 血），失败全部发生在精英战；relay A、B 两段 8 局全过。详见 SPEC 变更记录 v0.8 的表和 §15"精英战对 bot 是五五开"。**用户还没试玩过 v0.7 的精英**，所以没有擅自削它。
    - `/tmp` 辅助脚本这一步改过：`console get` 要加 `--tail 600`（默认只回最近 100 条）；`readlog.py` 用 `raw_decode`；`botsum.sh` 打印 Director 的状态切换 / 发卡行。
    - **留给后面的**：① 精英的召唤不受 Director "P ≥ 0.8 暂停新增刷怪"的约束（它不是 Director 刷的），要不要管等用户试玩精英之后一起定；② bot 打精英有个陷阱——它会把精英打到狂暴，狂暴后躲着炮读不完 C，又不会绕背，只能耗；M2b-6 适配 bot 时让它二选一（要么不开火抢着读，要么打到底）；③ 无人机的"压制模式"和"暗伏"卡没做。
  - [x] **M2b-2 手电与暗处**（§7.4）：L 键手电（玩家 + 队友）；断电时"目标有光 → 视觉距离恢复灯亮数值"接进 `EnemySense` / `DogAI` / `DroneAI`；撤离信标光圈；暗伏卡。
    - [x] **代码落地、能编译**（`46897f5` WIP 存档 + 紧接着的"补完"提交）：新文件 `Flashlight`（玩家，L 键，开局关）/ `LightZone`（信标光圈）/ `SquadLight`（静态：`FlashlightOn`、`IsLit(pos)`）；`DogAI` / `DroneAI` / `EnemySense` / `EliteAI` 的视觉距离改成按目标逐个算（`SquadLight.IsLit`）；`SquadMate.beam` 跟着队长开关；`SceneBuilder.Torch`（玩家相机下 + 队友胸口各一盏聚光灯）、信标挂 `LightZone`；`LevelConfig.beaconLightRadius`；`EncounterCard.unaware` + 代码默认牌组里的 `ambush`；`AIDirector.SpawnGroup(..., aware)`，暗伏刷出来的敌人记在 `lurkers` 里、算预算时占位置（`Room()`），`CardIsAmbush` 给 HUD / 音效用。
      - WIP 存档当时是**编译不过的**（`SpawnGroup` 的调用改了、签名没改），补完后 `recompile_status` failed=False、`consoleErrors` 0。
    - [x] **接进场景 / HUD / 音效 / 自检 / bot**（本次提交）：① `Tune.AddMissingCards`（代码默认牌组里有、资产里没有的卡按 id 追加，已有的不动）→ 资产牌组 7 张，含 `ambush`（4 狗 = 8 点，blackout only，unaware）；② `BakeNav.Run` 重建，`VerifyScene`：missingScripts=0，`Flashlight=1 LightZone=1`；③ HUD：左下"手电 开 / 关 [L]"、断电后右上角说明现在敌人按哪个距离看你（手电 / 光圈 / 摸黑）、暗伏的预兆"黑暗里有东西在动……"和落地提示；音效：开关一声、暗伏的预兆不拉警报（压低的低吼）、落地没有号角；④ 自检 65 行全部符合期望：新增 `light A`（狗 18 m / 无人机 25 m / 枪兵 20 m：关灯没察觉、警觉度 0，开灯靠视觉发现）、`light B`（临时光圈 + 信标光圈内外）、`light C`（队友的灯跟着队长）、`light D`（暗伏卡：4 只全部没察觉，潜伏占 8 点；惊动一只后 潜伏 6 + 已察觉 2；清完进 relax）；`elite F` 加了开 / 关手电，`director D` 核对断电前抽不到暗伏，`death` / `restart` 核对手电熄灭和复位；⑤ bot 在切断 B 的那一刻开手电（`[BOT] flashlight on (blackout)`）。
      - `AIDirector` 新的测试入口：`DebugForceCard(id)`（只抽这一张，规则照旧）、`DebugCanDraw(id)`、`DebugAnyPhase(true)`（自检跑到 `LightProbe` 时三个 relay 都切完了、阶段是 Defense，Director 平时只在 Relay 阶段运转；第一次跑 `light D` 就是因为这个得到 `state=Frozen card 'none'`）。
      - bot 只跑了 1 局（`run_20261118_114155.log`）：A、B 通过，133 s 阵亡在精英战（和 M2b-1 记录的"精英战五五开"一致），帧率中位数 102。暗伏卡这局没抽到（断电后只进了一次 peak，而且是精英触发的，放不下卡）。
      - `/tmp/botsum.sh` 的摘要多打印 `[BOT] flashlight` 行。
    - [x] **bot 3 局 + 文档**：SPEC §7.4"手电的落实"、§6.8"暗伏卡"、变更记录 v0.8.1、§15 新增一行；CLAUDE.md 目录 / `Tune.AddMissingCards` / bot 行为。3 局 = 上面那 1 局 + M2b-2b 之后跑的 2 局（`run_20261118_125247.log` 通关、`run_20261118_125950.log` 阵亡在精英战），1 胜 2 负，负的都在精英战。
      - **暗伏卡 3 局都没出现，而且按现在的流程几乎出不来**（断电后精英在场、硬上限 5 点放不下 8 点的卡；先 C 后 B 时切完 B Director 就停了）。没有为此改规则，三个可选做法写在 SPEC §15，**等用户定**。
  - [x] **M2b-2b 投掷道具改成两个能力**（用户 2026-11-18 会话途中的新指示，原话："把扔出道具改为两个能力，一个道具负责瞬间移动产生位移，一个对范围产生伤害"）。单独提交。设计和实测写在 SPEC §7.6 / §7.6b 和变更记录 v0.8.2，这里只记接手要知道的：
    - **我的解读**：范围伤害 = 给原来的 EMP 手雷（G）加伤害（落点 40 / 边缘 20），脉冲保留；位移 = 新道具瞬移信标（T，`BlinkThrower` + `BlinkBeacon`）。用户原话没说要不要保留瘫痪；如果他要的是"手雷只有伤害"，得拆脉冲并重调精英战——已写进 SPEC §15，**等试玩反馈，别自己先改**。
    - `EmpGrenade.Pulse(center, radius, height)` 仍然是"只有脉冲、没有伤害"，自检的 `gunner D` / `elite B` 靠它；真手雷走 `EmpGrenade.Blast`。
    - 信标的 `linearDamping` 必须是 0：`BlinkThrower.TryThrowAt` 的抛物线按纯重力解，带阻力会落在目标前面（自检 `blink A / C` 就是这么查出来的）。
    - 自检现在 69 行，全程约 215 s：`/tmp/selftest.sh` 的等待秒数要给到 **205**（给 135 时跑不到 DONE）。
    - bot 只跑了 1 局（`run_20261118_125247.log`，通关 229 s）。信标在 bot 手里只多挪了 4 m（它扔完还在往同方向冲刺）；要让 bot 用得更像样（比如被狗围住时往空地扔）留给 M2b-6。
    - `/tmp/botsum.sh` 的摘要多打印 `[BOT] blink` 行。
  - [x] **M2b-3 第 2 名队友 + 指令轮盘**（§5.2–§5.4；本次提交）。**不要重做。** 设计和实测写在 SPEC §5.2 / §5.3 的"v0.8.3"段落和变更记录 v0.8.3，这里只记接手要知道的：
    - 新文件 `Squad/SquadOrders.cs`（静态，全队共用一条指令）、`Squad/CommandWheel.cs`（玩家身上）、`Squad/CoverPoints.cs`（挂在 `Squad` 物体上）。`SquadMate` 一个组件两种 `role`；数值 `CombatConfig.mate` / `.support` / `.squad`。
    - **自检里支援位平时是禁用的**（开头就 `SetActive(false)`），只在 `CommandProbe` 里出场；`MateActive()` 只管突击位。原有探针的期望值都是按"一名队友"写的，别顺手把支援位放出来。
    - 自检现在 75 行、全程约 250 s：`/tmp/selftest.sh` 的等待秒数给 **245**。
    - `SupportTuning` 继承 `MateTuning`、在构造函数里改初始值。Unity 序列化没问题（资产里 `support:` 一组的值是对的）；`Tune.Set '["support.damage", 17]'` 能用。
    - 改布局数据走的是 `LevelData.ApplyToAsset`：跑之前确认过 `LevelConfig.asset` 没有未提交的手改，跑完 diff 里只多了 7 个掩护位。
    - bot 4 局全过（数据在 SPEC 变更记录 v0.8.3）。bot 不下指令，"协助"留给 M2b-6。bot 日志现在有 `[SQUAD] … down / redeployed`，`/tmp/botsum.sh` 会打印。
    - **没有任何自动化覆盖真实按键**：按住 Q 出轮盘、鼠标选、松开确认，以及 T / G / L，都要用户亲手试。轮盘开着时鼠标不转视角是 `PlayerMotor.LookSuppressed`，自检只核对了这个标志位。
    - **留给后面的**：① 支援位的技能（治疗 / 战地补给 / 标记）在 M2b-5，扶人在 M2b-4；② 精英战变容易了，没有调（SPEC §15）；③ 跟随没有编队点、指令不能分人下、掩护位不看来敌方向（SPEC §15）。
  - [x] **M2b-4a 倒地 / 流血 / 扶起**（§5.5、§5.4 的"扶人"、§4.2 失败条件；本次提交）。**不要重做。** 设计和实测写在 SPEC §5.5 的"v0.8.4 的落实"和变更记录 v0.8.4，这里只记接手要知道的：
    - 新文件 `Gameplay/Downable.cs`（玩家和两名队友各挂一个）、`Gameplay/MateAid.cs`（玩家身上）。`Health` 现在有三种"不行了"：`IsDowned`（倒地）、`IsDead`（真死了）、`IsOut`（两者之一）。**判断"这个小队成员还能不能当目标 / 能不能动"用 `IsOut`；判断"要不要重新部署 / 任务失败"用 `IsDead`。** 敌人代码里已经全换成 `IsOut`。
    - 致命伤害现在是"先倒地"。测试里要一个**阵亡**的队友用 `health.Kill()`（`RedeployProbe` 就是这么改的），不要用 9999 伤害。
    - 自检现在 80 行、全程约 4 分半：`/tmp/selftest.sh` 的等待秒数给 **270**。
    - `SquadMate.PassThroughLeader`：队长的 CharacterController 和队友的碰撞体互相忽略。`PlayerMotor.Teleport` 会关开 CharacterController，忽略关系会丢，所以它发 `BodyReset` 事件让队友重新设；队友物体被 `SetActive` 关开之后也在 `OnEnable` 里重设。
    - bot 6 局：4 通关 / 1 判负 / 1 STUCK（STUCK 是改"能穿过队友"之前的）。数据和我没查清的地方（精英战变长、队友在炮火下扶不起人）都在 SPEC 变更记录 v0.8.4 和 §15。
    - bot 不会扶队友（留给 M2b-6）。真实按键（按住 E 扶人）没有自动化覆盖。
  - [跳过] **M2b-4b 手枪 + 拖拽**——**用户 2026-11-18 的指示（原话）："M2b-4b先不做，跳过做下一个阶段"。没有做，也不要自己去做，除非用户再提。** 留下的缺口：倒地的玩家没有武器可用（原文是"只能用手枪"）；倒地的队友只能扶、不能拖。已写进 SPEC §15。
  - [跳过] **M2b-5 标记 / callout + 空投三选一 + 支援位技能**——**用户 2026-11-18 的指示（原话）："现在开始M2b-5 跳过1. M2b-6 bot 适配与 M2b 验收：bot 学会用"协助"、扶人， M2c 撤离防守、登船、结算：守信标 60 秒（三个入口、三次脉冲、提前预警），然后 20 秒登船窗口，登船即胜利，做完这一步游戏才有"赢"， 2.M2d：bot 连跑3局调参"。** 我的理解：M2b-5 不做；做 M2b-6（去掉"捡空投"）+ M2c，然后 M2d（10 局改成 3 局）。**没有做，也不要自己去做。** 留下的缺口：没有空投；支援位没有治疗 / 补给 / 标记技能；集火没有标记；精英战利品还是"三样都给"。
  - [x] **M2b-6 bot 学会"协助"和扶人**（本次提交）。**不要重做。**
    - 协助：bot 开始读条时，25 m 内没有已察觉的敌人、精英不在场、还有队友站着，就下"协助"（走 `CommandWheel.Issue`）；有敌人进到 18 m 内或者精英启动，改回"跟随"。精英战里不下协助——那会让两名队友停火，结果没法用几局 bot 评估，先不碰。
    - 扶人：30 m 内有队友倒地就过去按住 E（`MateAid.ExternalHold`）；身边 8 m 内有已察觉的敌人先打，除非他流血剩不到 10 s。躲红圈 / 冲撞的优先级比扶人高。
    - bot 2 局（`run_20261118_162125.log`、`run_20261118_162455.log`）都通关；每局下了 5–6 次协助，每个 relay 都是"下协助 → 警报波来了改回跟随 → 清完再下"；第 1 局 bot 亲手扶起支援位一次（从走过去到扶起用了 14 s，中间躲过炮），他 0.7 s 后又倒了（扶起来只有 30 血）。两局都没有队友流血流完（M2b-4a 的 6 局里有 4 局两人都流完）——样本只有 2 局。
    - "M2b 验收"里的退出标准（三态循环 + ≥ 4 种卡）放到 M2d 的 3 局里一起核对。

- [x] 11. **M2c 撤离防守 + 登船 + 胜利结算**（SPEC §4.2 的"v0.8.5 的落实"、§4.3、变更记录 v0.8.5；本次提交）。**不要重做。**
  - 新文件 `Objectives/ExfilController.cs`；`AIDirector` 的防守模式；`GameState.Win()`；布局数据里信标周围的院子和 `LevelConfig.defenseSpawns`；数值 `CombatConfig.exfil`。
  - 流程：`Phase.Defense`（三个 relay 切完）→ 走到信标 14 m 内 → `Stage.Prep` 5 s → `Stage.Hold` 60 s（脉冲 0 / 20 / 40 s，离开信标计时暂停）→ `Phase.Boarding` 20 s → 着陆台按住 E 2 s → `Phase.Won`。
  - **`reinforce_cancel` 对防守没有影响**：照原文它会让第三波永远不来（三个 relay 都切了才有防守），用户这次说的是"三次脉冲"，按三次做了。已写进 SPEC §15 等他定。
  - 自检现在 84 行、约 5 分钟：`/tmp/selftest.sh` 的等待秒数给 **300**。`ExfilProbe` 用 `ExfilController.DebugJump` / `DebugReset` 和 `GameState.DebugReopen` 在同一局里把撤离走了两遍（一遍超时判负、一遍胜利），走完把阶段拨回 Defense 给后面的探针用。
  - bot 3 局：1 胜（评级 B，297 s）/ 2 负（都输在精英战及其余波，没走到撤离）。`/tmp/botsum.sh` 的等待给 **480**，摘要多打印 `[EXFIL]` 和脉冲 / 终局卡的行。
  - **留给 M2d 的**（都有日志依据，见 SPEC 变更记录 v0.8.5）：① 扶人在精英的炮火下基本扶不起来（扶起要连续 4 s，进度每秒掉 0.5）；② bot 在两名倒地的队友之间来回换目标；③ bot 登船时不权衡"扶不扶人"，直接丢下。
- [x] 12. **M2d bot 连跑 3 局调参**（SPEC 变更记录 v0.8.6；本次提交）。**不要重做。**
  - 调了一个数值：`squad.reviveDecay` 0.5 → 0（资产和 `CombatConfig.cs` 初始值都改了）。改了 bot 两处打法：扶人认准一个人；登船前先算时间再决定扶不扶。
  - 基线 3 局（M2c 那 3 局）1 胜 2 负 → 调后 3 局 3 胜（S / S / B）。没有卡死 / 超时，P 最高 0.63，威胁点没超上限。M2b 的退出标准（三态循环、≥ 4 种卡）也达到了：6 种卡，暗伏第一次在实战里出现。
  - `AgentScripts/runcheck.py <日志…>`：bot 日志体检，只读。**要把日志文件名写全**——`$(ls …)` 这种命令替换的写法被用户拒绝过（见记忆 `small-single-purpose-commands`）。
  - **`Autoplay/` 里最新的日志不一定是 bot 的**：游戏开着时 `AutoPlayBot` 一直在写日志，用户自己试玩也会留下一份（没有 `[BOT]` / `[RESULT]` 行）。取"最近 3 局"之前先看一眼。
  - 用户 2026-11-18 自己打过一次（`run_20261118_174248.log`）：4 局，前 3 局输在精英战，第 4 局登船、评级 S。细节在 SPEC 变更记录 v0.8.6 末尾。
- [x] 13. **枪兵 / 无人机加量加强 + 地图建筑更丰富**（SPEC §6.8 / §7.2 / §7.8 / §8、变更记录 v0.9；本次提交）。**不要重做。** 用户 2026-11-18 试玩后的指示（原话）："持枪者无人机数量再增加一些，强度稍微强一些，地图建筑物再多再丰富一些，make it more fun"。
  - 我的理解：① 枪兵和无人机的数量多一些（巡逻、散兵、遭遇卡里的占比）；② 这两种敌人稍微强一点（"稍微"）；③ 灰盒地图加建筑（布局数据走 `Scaffold.cs` 的 `LevelData`，不手改场景）。"more fun" 当作这三件事的目的，不另开新系统。
  - 做法和验收：改数值走 `Tune.cs` 并同步代码初始值；改布局后 `ApplyToAsset`（先确认资产没有手改）→ `BakeNav.Run` → `VerifyScene.Run`，再核对所有功能点（relay / 刷怪点 / 巡逻点 / 掩护位 / 补给 / 着陆台…）还在 NavMesh 上、从出生点走得到；自检全绿；bot 至少 3 局；俯视截图。
  - **开始前先 `DevSwitch.Get`**：写这一条的时候用户还在 Play Mode 里（17:42 起），我没有动 `Assets/` 和编辑器。
  - **用户 2026-11-18 18:40 左右说"暂停"，停在这里（改动都在工作区，没有提交）：**
    - 已做：`Scaffold.cs` 加了 4 处建筑（西仓库、A → B 废墟、泵房、变电站废墟，前三处有屋顶）、出生点两侧的小屋、三块设备、三根烟囱 / 铁塔、3 个油桶、2 条枪兵路线、2 条无人机路线；`LevelConfig.ObstacleKind` 加了 `Building` / `Roof`；数值（资产和代码初始值都改了）：枪兵单发 6 → 7、点射间隔 1.6 → 1.3，无人机血 40 → 50、单发 8 → 9、冷却 3 → 2.5，散兵权重 狗 / 枪兵 / 无人机 0.45 / 0.3 / 0.25、枪兵和无人机一组 2 个；牌组加了 `gun_line`（3 枪兵）、`air_raid`（3 机）、`combined`（2 狗 + 1 机 + 1 枪兵），资产里现在 10 张。硬上限 16 没动。
    - 已验证：编译 0 错；`ApplyToAsset` 的 diff 只有新增；`BakeNav` + `VerifyScene`（missingScripts=0，DroneAI=5、GunnerAI=6、ExplosiveBarrel=9）；新脚本 `AgentScripts/CheckLayout.cs`：86 个功能点都在 NavMesh 上、从出生点走得到，屋顶下有路、屋顶上没有孤岛；自检跑完 84 行（DONE），**我只核对了和这次改动有关的那十几行**（setup / spawn / alarm B / director D、E / drone A–E / gunner A–D / light A / restart，都符合期望），其余的行没有逐行看。
    - 截图：`Screenshots/layout_v08_top.png`（改之前）、`Screenshots/layout_v09_top.png`（改之后），同一个俯视机位。
    - **2026-11-19 用户说"继续"之后补完的**：重开了编辑器（它 11-18 晚上被正常关掉了）；自检其余的行逐行看过，84 行全部符合期望；bot 3 局 = 2 胜（S / S）/ 1 负（104 s 输在精英战），没有卡死，P 最高 0.70，帧率中位数 112–118；SPEC 升 v0.9，CLAUDE.md 加了障碍物种类 / 屋顶高度的规矩和 `CheckLayout`。数据和没量到的东西（新建筑在战斗里有没有用、强度变化量不出来）都在 SPEC 变更记录 v0.9 和 §15。
    - **硬上限 `alarm.maxAwareThreat` 没动**：变的是敌人里枪兵 / 无人机的比例，不是同时在场的总量。用户要是说"还是不够多"，那才是动它的时候（它是难度旋钮，动了至少再跑 3 局）。
    - 第三张截图：`Screenshots/layout_v09_warehouse.png`（西仓库的斜俯视）。
    - 我停掉过一次不是我启动的 Play Mode：用户那局打完后游戏暂停在结算界面 12 分钟，而他要的改动必须改代码、重建场景。

（下面是第 5 条原来的内容，留作记录）
- 原第 5 条 **等用户**：试玩 M2a，并对下面几件事拍板（详见 SPEC §15）。
  - ① 队友能隔着护甲把精英磨死——要不要限制（只在散热口暴露时打 / 打护甲无效 / 维持现状）。改了之后 bot 很可能过不了 C，要连 bot 的打法一起调。
  - ② EMP 开局带 1 个；无人机子弹 30% 预判；波次 6 狗 / 5 狗 + 2 机 / 7 狗 + 2 机；精英感知不看遮挡。
  - ③ 难度：bot 的掉血 0–71，样本太少没有调。用户试玩后再定。
  - 用户确认后：打标签 `m2a-accepted`、合并进 `main`，然后按 SPEC §13 开 M2b（Director v2 + 遭遇卡 + 第 2 名队友 + 指令轮盘 + 倒地 / 扶起 + 手电 + 空投）。

## 4. 已知问题 / 留给后面的

- 完整的潜行路线（从出生点一路蹲到 relay A 不被发现）没人走过。
- 断电后玩家还没有手电，"黑暗里被找到"的体验要等 M2b。
- `reinforce_cancel`（切断 C）在 M2a 里只体现为精英退场；"取消防守阶段最后一波"要等 M2c 有防守阶段。
- HUD 是 IMGUI 占位；中文日志在 `console get` 里是乱码，给机器读的日志行都用英文。
- `Assets/_Recovery/0.unity` 是早先编辑器崩溃留下的恢复副本，已从 git 排除，可提醒用户删掉。
- 游戏名和命名空间 `FPSGan` 仍是暂定。
- C→B 顺序下精英战比 B→C 长 20–45 s（队友命中率 44–48% 对 65–67%），原因没查清；已排除"断电让它少开炮"（两种顺序都是约 5 s 一发）。
- 带着队友时"黑暗里摸到精英背后"按代码逻辑不成立（精英一启动队友就朝它开火，枪声让它的感知恢复到 45 m），没有实测。和 §3 第 5 条的 ① 一起定。
- 自检 `dogs:` 那一行的状态列表是 `Patrol,Alert,Flank,Chase,…`，期望文字写的是 `…,Chase,Flank,…`：七个状态都出现了，只是先后顺序和期望文字不一样。M2a 之前就是这样，没有动它。
- CLI 报过 `Auto-update failed`（需跑 `claude doctor`），与工程无关。

## 5. 操作须知（完整版在 CLAUDE.md）

- 编译：`unity command "script recompile"` → 等约 35 s → `unity command "script recompile_status"`。命令名带空格必须加引号。
- 开关：`unity command "script run" --file AgentScripts/DevSwitch.cs --entry DevSwitch.Set --args '[自检, bot]'`。两个不能同时开；**每跑完一组立刻都关**。bot 切 B、C 的顺序：`DevSwitch.Order --args '["BC"]'` / `'["CB"]'`，用完改回 `'[""]'`。
- 重建场景：`... --file AgentScripts/BakeNav.cs --entry BakeNav.Run`。改布局先跑 `... --file AgentScripts/Scaffold.cs --entry LevelData.ApplyToAsset`。
- 调数值：`... --file AgentScripts/Tune.cs --entry Tune.Set --args '["dog.chaseSpeed", 9.5]'`，改完同步 `CombatConfig.cs` 里的初始值。
- 自检约 5 分钟（`selftest.sh 300 "."`），Console 搜 `[SELFTEST]`，另存几张带 HUD 的截图到 `Screenshots/selftest_*.png`；bot 一局现在 3–4 分钟（`botsum.sh 320`，放后台跑），日志在 `Autoplay/run_*.log`。
- **Play Mode 运行期间不要改 `Assets/` 下的文件**（会触发重编译，把 Play Mode 踢掉）；文档和 `AgentScripts/` 可以改。
- `/tmp` 下的辅助脚本（会丢，丢了重写）：`readlog.py`、`rstatus.py`、`selftest.sh <秒> <grep>`、`botrun.sh`（全量日志，**别直接输出**；自己开关 bot 开关，发现已在 Play Mode 会拒绝）、`botline.sh`（摘要）、`botsum.sh`（最省，优先用）。
- **bot / 自检开关用完立刻关，不要留到"收工前"**：2026-11-16 15:17 bot 跑完后开关还开着，用户手动进 Play Mode 时是 bot 在开车、键鼠没反应。每跑完一组就 `DevSwitch.Set '[false, false]'`，单独一条命令，不要和别的步骤串在一起（串在一起的那条被拒绝，开关就没关成）。
- **进 Play Mode / 停 Play Mode 之前先 `DevSwitch.Get` 看 `playing`**：为 True 而且不是自己刚启动的，说明用户在编辑器里（可能暂停着在看东西）。先做不碰编辑器的活（文档、提交）；改 `Assets/` 下的文件也会触发重编译把它踢掉，所以同样要等。回头再看一次：它已经退出就照常继续；还在而用户已经明确说了继续，才停掉它，并在报告里写明"停掉了一次不是我启动的 Play Mode"。`botrun.sh` / `selftest.sh` 开头有同样的检查，发现已在 Play Mode 会拒绝执行。
- 命令拆小：一条 Bash 只做一件事；改文档用 Edit 工具，不要用 python heredoc 一次改多处再顺手提交。
- 重建场景后跑 `... --file AgentScripts/VerifyScene.cs --entry VerifyScene.Run`：列出脚本丢失的组件和各玩法组件的数量。
- **存进场景的 MonoBehaviour 必须一个类一个文件、类名和文件名相同**。同一个文件里的第二个 MonoBehaviour 没有自己的脚本资产，场景里对它的引用只按类名临时对上，改动文件后重建场景就会变成"脚本丢失"（M2a-2 时 `EmpPickup` 就这样丢过，自检报 `no EmpPickup in scene`）。只在运行时 `AddComponent` 的类（`ExplosionFlash`、`EmpGrenade`）不受影响。
- `console status` 里偶尔有 2 条 `Failed to handle /api/exec` / `Pipeline: unhandled error`：是域重载时 pipeline 的连接被掐断，不是编译错误，`console clear` 后再看。
- 编辑器不在了：`unity open "C:/Users/Lenovo/FPS_gan"`，就绪后 `unity command "editor set_auto_tick" --enabled true`。
- 一条 Bash 命令别太长（多个大 heredoc 会被截断、整条失败）；C# 文件用 Write / Edit 工具写。
- auto 模式的安全判定服务偶尔不可用（Bash / Edit / Write 全被拦，只有读操作能用）。遇到时不要空转，告诉用户并等恢复。
- **上下文预算（2026-11-16 事故后新增）**：`100% context used` 时出现的 `API Error: empty or malformed response (HTTP 200)` 是超长请求 / 自动压缩失败，**不是代理或网关拦截**，改代理配置无效。纪律：① 单轮任务 ≤ 10 分钟，一个功能一个 commit；② 一局 bot 约 2 分钟，只回传 `botsum.sh` / `botline.sh` 的摘要行，不要把 `botrun.sh` 全量日志灌进上下文；③ 上下文接近 80% 或连续两次空响应时**停止重试**，先更新本文件并提交，再 `/compact` 或开新会话；④ 长任务跑完先落盘现场（HANDOFF + commit）再做下一项，避免结果随空响应丢失。
