# CLAUDE.md — FPS_gan（Unity 6 + HDRP，Director 驱动的小队撤离战）

> **接手 / 用户说"继续"时：先读 `HANDOFF.md`**——里面有当前分支、工作区状态、已定的设计和按顺序排好的待办。从第一条没打勾的做起；每到检查点更新它并提交。

## 项目目标
单机第一人称射击：玩家带 2 名 AI 队友潜入工业废墟，切断 3 个 relay（A 固定第一，B / C 任意顺序），守住 60 秒撤离。
两个深度维度：**Director × relay 联动** 与 **AI 队友小队取舍**。完整设计见 `SPEC.md`，立项信息见 `立项卡.md`。

## 铁律（违反 = 返工）
1. **三层分工，互不越界：**
   - **逻辑代码化**：玩法 / 系统 / AI 全用 C# 写（agent 做）。
   - **布局数据化**：功能性摆放（relay / 出生点 / 刷怪点 / 掩体与掩护位 / 巡逻路线 / 空中航点 / 补给点 / 灯光点位）写在 `LevelConfig`（ScriptableObject / JSON），由 `FPSGan.Core.SceneBuilder` 读取并生成。
   - **构图编辑化**：美术构图由用户在编辑器手摆；**agent 不得改写 `.unity` 场景文件与 `.prefab` 内容**。
2. **资产引用只走 `FPSGan.Core.AssetRefs`**，禁止散落硬编码路径。
3. **每次改动必须能编译、能 Play**，0 error 才算完成。
4. **commit early & often**，一个功能一个 commit。`main` 是上一次验收过的状态，进行中的里程碑放在分支上（当前 `m1-vertical-slice`），里程碑验收后再合并。`Screenshots/`、`Autoplay/` 不进版本库。
5. **命名空间**：`FPSGan`，子空间 `Core / Gameplay / AI / Squad / Director / Objectives`。
6. **Director 只调预算和节奏**，不直接扣血、不传送敌人；所有 Director / 队友 / 敌人数值走 `ScriptableObject` 配置，不写死在代码里。

## 技术栈（锁定，不要擅自加包）
- Unity 6000.3.5f2 + HDRP 17.3.0
- 已装：Input System、Shader Graph、VFX Graph、Test Framework
- 待装（工具链接入后）：AI Navigation、Cinemachine；Animation Rigging 仅在做机器狗腿部 IK 时再加
- **不装**：Netcode for GameObjects、Unity Transport、Unity Relay、Addressables（本作不做联网）
- 工程里的 `Assets/OutdoorsScene.unity`、`Assets/TutorialInfo/`、`Assets/Readme.asset` 是 HDRP 模板遗留，未经用户同意不要改动或删除

## 目录结构
```
Assets/
  Scenes/Bootstrap.unity           ← 唯一手动场景（空，挂 SceneBuilder）
  Scripts/Core/SceneBuilder.cs     ← 读 LevelConfig，生成功能性场景 + NavMesh + 光照基线
  Scripts/Core/LevelConfig.cs      ← 场景布局数据
  Scripts/Core/AssetRefs.cs        ← 资产引用常量
  Scripts/Core/GameState.cs        ← 全局状态 / 任务流 / flags（alert, blackout, reinforce_cancel）
  Scripts/Gameplay/                ← 玩家控制器 / 武器 / 生命 / 倒地扶起 / 补给
  Scripts/AI/                      ← 机器狗 / 无人机 / 精英 状态机
  Scripts/Squad/                   ← 队友 AI / 指令轮盘 / 掩护位查询
  Scripts/Director/                ← 压力值 / 三态机 / 威胁预算 / 刷怪
  Scripts/Objectives/              ← relay / 撤离点 / 防守脉冲
  Scripts/Editor/BuildScript.cs    ← 编译检查（见"反馈闭环"）
  Scripts/ScreenshotTool.cs        ← 截图（runtime）
  Scripts/AutoPlayBot.cs           ← 自动试玩（runtime）
```

## 反馈闭环
- **编译**：编辑器开着时，用 unity-pipeline 触发编译并读 Console；**不要**在编辑器打开同一工程时跑 batchmode（会因项目已被占用而失败）。编辑器关闭时才用 batchmode 的 `CompileAndReport`。
  ```
  unity command "editor set_auto_tick" --enabled true   # 必须开，否则失焦时 Unity 不跑编译
  unity command "script recompile"                      # 异步，之后轮询：
  unity command "script recompile_status"               # 直到 completed 且 failed=false
  unity command "console status"                        # groundTruth.consoleErrors 必须为 0
  ```
  **命令名的空格要加引号**：`unity command "script recompile"` 对，`unity command script recompile` 会把 `script` 当命令名报 Command Not Found。参数放在引号外：`unity command "console get" --level error`。CLI 打错产生的 Command Not Found 也会进 Console，混淆编译判断，先 `unity command "console clear"` 再读。
- **视觉**：两种方式：
  1. agent 直接截编辑器 Game 视图（不用进 Play）：`unity command "capture game_view" --output-path Screenshots/xxx.png`，然后读 PNG。多 project 同开时加 `--project-path`。
  2. 运行时截全屏超采样图：Play 时按 F12 / `ScreenshotTool.CaptureNow()` → `Screenshots/shot_<时间戳>_<序号>.png`。
- **玩法**：`AutoPlayBot` 写 `Autoplay/run_<时间戳>.log`（边跑边落盘）。日志行：`[FPS]` 每 5 s、`[PHASE]` 阶段切换（含潜行被什么打破）、`[CHECKPOINT]` 每切一个 relay、`[AMMO]` 开火数与每分钟消耗、`[SQUAD]` 队友状态、`[RESULT]`（`ALL_RELAYS_CUT` / `LOSE` / `TIMEOUT` / `STUCK`），以后还有 `[DIRECTOR]`（格式见 SPEC §6.5）。bot 走主路径：去下一个可切的 relay，20 m 内有已察觉的敌人就先打，到位后按住交互；带 0.4 s 反应时间和 1° 瞄准误差，但不闪避、不猛击、不用掩体，战绩不代表真人难度。
- **开发开关**集中在 `FPSGan.Core.DevFlags`（存 EditorPrefs，跨 Play / 域重载保持；别用静态字段，会被域重载重置）。自检和 bot 不能同时开。**任一开着时游戏不读真实键鼠**（否则旁边有人用电脑、点一下鼠标就会开火，测试结果作废），也不锁鼠标。agent 用脚本切换，跑完务必两个都关掉，否则用户手动试玩时按键没反应：
  ```
  unity command "script run" --file AgentScripts/DevSwitch.cs --entry DevSwitch.Set --args '[true, false]'   # [自检, bot]
  ```
- **脚本批量作业**：`unity command "script run" --file AgentScripts/Xxx.cs --entry Xxx.Entry`。`AgentScripts/` 放在 Assets 外（不触发导入），相对路径按项目根解析。常驻的几份：
  - `BakeNav.cs`（`BakeNav.Run`）：重建 Bootstrap 场景里的 `Generated` 子树 + 烘焙 NavMesh + 保存。只动 `Generated`；当前打开的是别的场景且有未保存改动时会拒绝执行。改了 SceneBuilder 或 LevelConfig 之后跑它。
  - `Scaffold.cs`：`LevelData.ApplyIntroPatrols` 只更新 LevelConfig 的巡逻路线；`Scaffold.Create` 是从零建场景用的，**会新建并覆盖 Bootstrap.unity，场景里有手摆内容后不要再跑**。
  - `DevSwitch.cs`、`FrameView.cs`（对准 Scene 视图截图）、`CheckSpread.cs`（散布数值检查）。
- **输入**：工程只启用新 Input System（`activeInputHandler=1`），legacy `Input.GetKeyDown` 运行时会抛异常，一律用 `Keyboard.current`。
- **Play Mode 测试纪律**：
  - 游戏内自检写在 `Assets/Scripts/Dev/DevSelfTest.cs`（`[RuntimeInitializeOnLoadMethod]` 自动挂载，菜单 `FPSGan/Dev/Enable Self Test` 开关），结果打到 Console 搜 `[SELFTEST]`，**不要在 Play Mode 里用 `script run` 驱动运行中对象**——它引起的编译重载会把 Play Mode 踢掉。
  - **自检平时保持关闭**（EditorPrefs `FPSGan.DevSelfTest`）：它会传送玩家、禁用狗、直接切断 relay A，开着的话手动试玩会被打乱。agent 跑自检前打开，跑完关掉。
  - 自检走的是 `FireAt` / `DebugSlamNow` / `DebugExecuteNow` / `DebugHold` 这些代码入口，**不覆盖真实按键路径**（左键 / V / 按住 E），按键手感要人工试。
  - 探针之间要互相隔离：测狗时禁用队友（否则狗没扑到就被打死），测队友时只放一只狗；用 `SetActive(false)` 整体禁用，只关脚本的话 NavMeshAgent 还会走。
  - **协程 / 测试代码里禁止写不带 `yield` 的 `while` 循环**。`while (MagAmmo > 0) FireAt(...)` 会因为射速冷却拒绝开火而永远不递减，把编辑器主线程锁死（只能手动停 Play Mode 或杀进程收场）。所有循环都要有迭代上限守卫。
  - 自检失败导致编辑器卡死时：进程会消失（`editors running` 为 0），用 `unity open <项目路径>` 重开，然后 `editor set_auto_tick --enabled true`。

## 渲染铁律（HDRP 分档）
- 开发机是 AMD Radeon 780M 核显，**默认用 HDRP Performant 档**：烘焙光照、接触阴影、ACES 调色、Bloom、贴花；无 SSGI / SSR / 体积雾。
- Mid / High 档对应 `Assets/Settings/` 里的 `HDRP Balanced` / `HDRP High Fidelity`，高画质特效做成可开关，不能让核心玩法依赖它们。
- "3A 感"靠光照（冷月光 + 暖点光）、调色、贴花，参数见 `LOOKDEV.md`（M3 时从 CoopFPS 实例复制并按分档改）。
- `SceneBuilder` 只给**代码基线**（默认 Volume + 方向光 + HDRI），最终效果由用户手调。

## 性能预算
本机 Low 档 1080p ≥ 30 fps；draw call < 1500；实时灯同屏 ≤ 8；同屏敌人由 Director 的 Cap 约束。Mid / High 档的 60 fps 在独显机器上验收。

## 验收规则（每条任务）
每个任务 = 单一目标 + 可验证产出（编译 0 error / 截图 / Autoplay log）。完成后自己报告：**改了什么 + 验收物在哪**。禁止写"应该可以了""差不多完成"这类无产出结论。
