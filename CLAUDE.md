# CLAUDE.md — FPS_gan（Unity 6 + HDRP，Director 驱动的小队撤离战）

> **接手 / 用户说"继续"时：先读 `HANDOFF.md`**——里面有当前分支、工作区状态、已定的设计和按顺序排好的待办。从第一条没打勾的做起；每到检查点更新它并提交。

## 项目目标
单机第一人称射击：玩家带 2 名 AI 队友潜入工业废墟，切断 3 个 relay（A 固定第一，B / C 任意顺序），守住 60 秒撤离。
两个深度维度：**Director × relay 联动** 与 **AI 队友小队取舍**。完整设计见 `SPEC.md`，立项信息见 `立项卡.md`。

## 铁律（违反 = 返工）
1. **三层分工，互不越界：**
   - **逻辑代码化**：玩法 / 系统 / AI 全用 C# 写（agent 做）。
   - **布局数据化**：功能性摆放（relay / 出生点 / 刷怪点 / 掩体与掩护位 / 巡逻路线 / 空中航点 / 补给点 / 灯光点位）写在 `LevelConfig`（ScriptableObject / JSON），由 `FPSGan.Core.SceneBuilder` 读取并生成。
   - **构图编辑化**：美术构图由用户在编辑器手摆；**agent 不得改写 `.unity` 场景文件与 `.prefab` 内容**。唯一的例外（用户 2026-11-23 允许）：`Assets/Art/Prefabs/` 和 `Assets/Art/Generated/` 下由脚本生成的包装 prefab / 网格，agent 可以生成和覆盖；下载来的原件（`Assets/Art/Source/`）不改。
2. **资产引用只走 `FPSGan.Core.AssetRefs`**，禁止散落硬编码路径。
3. **每次改动必须能编译、能 Play**，0 error 才算完成。
4. **commit early & often**，一个功能一个 commit。`main` 是上一次验收过的状态，进行中的工作放在分支上（当前 `m3-art-pipeline`，上一个验收点是标签 `m2-accepted` = v0.9.4），**用户试玩确认后**再合并，不要自行合并。`Screenshots/`、`Autoplay/` 不进版本库。
5. **命名空间**：`FPSGan`，子空间 `Core / Gameplay / AI / Squad / Director / Objectives / UI / Audio / Dev`。
6. **Director 只调预算和节奏**，不直接扣血、不传送敌人；所有玩家 / 敌人 / 队友 / relay / 警报数值走 `Assets/Data/CombatConfig.asset`（类型在 `Core/CombatConfig.cs`），不写死在代码里。
   - 组件通过 `config` 字段拿到它（SceneBuilder 赋值），每帧读，所以 Play 途中改资产立即生效。
   - **调数值改资产，不改代码**：用 `AgentScripts/Tune.cs`（只动一个字段，不会冲掉用户在 Inspector 里的手调）。`CombatConfig.cs` 里的字段初始值只在新建资产时用一次；调完把初始值同步成一样的。
   - 新增数值 = 在对应的 `XxxTuning` 类里加字段（带 Tooltip 说明为什么是这个值）。

## 技术栈（锁定，不要擅自加包）
- Unity 6000.3.5f2 + HDRP 17.3.0
- 已装：Input System、Shader Graph、VFX Graph、Test Framework、AI Navigation 2.0.16、Cinemachine 3.1.7、Pipeline 1.0.0
- Animation Rigging 仅在做机器狗腿部 IK 时再加
- **不装**：Netcode for GameObjects、Unity Transport、Unity Relay、Addressables（本作不做联网）
- 工程里的 `Assets/OutdoorsScene.unity`、`Assets/TutorialInfo/`、`Assets/Readme.asset` 是 HDRP 模板遗留，未经用户同意不要改动或删除

## 目录结构
```
Assets/
  Scenes/Bootstrap.unity           ← 唯一的游戏场景：一个 SceneBuilder 物体 + 它生成的 Generated 子树
  Data/LevelConfig.asset           ← 布局数据（relay / 障碍物 / 巡逻路线 / 无人机路线 / 枪兵路线 / 精英岗位 / 刷怪点 / 补给点 / EMP 拾取点 / 掩护位 / 撤离信标与着陆台 / 防守入口和它们外面的刷怪点 / 油桶 / 灯）
  Data/CombatConfig.asset          ← 战斗数值（玩家 / 狗 / 无人机 / 枪兵 / 精英 / mate = 突击位 / support = 支援位 / squad = 指令与掩护 /
                                     relay / exfil = 撤离防守、登船与结算 / alarm = 威胁点与刷怪的公平规则 /
                                     director = 节奏、散兵预算、遭遇卡牌组 / feel = 打击感（镜头震动、枪口闪光、火花，全是表现）/
                                     airdrop = 空投和里面的强力武器表）
  Data/ArtSet.asset                ← 美术替换表：哪个灰盒换成哪个 prefab（空表 = 全灰盒）。类型在 `Core/ArtSet.cs`。
                                     **现在是 `AgentScripts/ArtKit.cs` 整张重写的（100 多行），不要在 Inspector 里手改**——改 ArtKit 再跑 `ArtKit.Build`
  Data/LookProfile.asset           ← 画面基线（后处理 / 雾 / 阴影的 VolumeProfile），由 `AgentScripts/Look.cs` 生成
  Art/                             ← 美术素材（原件 / 材质 / 生成的网格 / 包装 prefab / 许可台账），结构见 `ART.md` §5
  Scripts/Core/                    ← SceneBuilder、LevelConfig、CombatConfig、GameState（阶段 / flags / 失败与重开）、
                                     BlackoutController、DevFlags（开发开关）、AssetRefs、HdLight（代码里建灯的唯一入口）、
                                     VisualRig（外观接口：玩法代码按 id 用信号灯 / 挂点 / 动画状态，不按名字找方块）、ArtSet、
                                     LookSettings（静态：玩家自己选的鼠标灵敏度倍率，存 PlayerPrefs；范围在 `player.sensitivityMin / Max / Step`，按键 `[` `]` `\` 在 PlayerMotor，提示在 GameHud）
  Scripts/Gameplay/                ← PlayerMotor、Weapon、MeleeSlam、StimPack、SupplyCrate、Health（含 SquadRegistry）、
                                     ExplosiveBarrel、SquadNoise、Ballistics、CombatFeedback（曳光 / 枪口闪光 / 火花 / 弹孔 / 闪白 / 镜头震动——震动只滚转和挪动相机，不改准星方向）、
                                     AirDrop / AirDropService（空投：每切断一个 relay 投一个箱子，里面是 `airdrop.weapons` 里的强力武器；在 Weapon 里每把各占一个槽，1 = 步枪、2 / 3… = 各个槽）、
                                     EnemyRegistry（IEnemy / IEmpTarget：所有敌人的登记表）、GrenadeThrower / EmpGrenade / EmpPickup、
                                     Flashlight（L 键手电）/ LightZone（常亮光圈，挂在撤离信标上）/ SquadLight（静态：敌人看某个位置算不算"有光"）、
                                     BlinkThrower / BlinkBeacon（瞬移信标，T 键；BlinkBeacon 只在运行时生成）、
                                     Downable（倒地 / 流血 / 扶起，玩家和队友各挂一个）/ MateAid（玩家按住 E 扶人）、
                                     EnemyBullet（无人机的可见弹道）、MortarShell（迫击炮预警圈）、LootCrate（精英战利品）、
                                     LastBullet（静态："最后一颗子弹"——精英血量掉到 `elite.lastBulletBelow` 时玩家的枪锁住只剩一发，打中它停机、打空任务失败；
                                     规则写在它的类注释里，触发在 EliteAI，那一枪在 Weapon，改行为先改那份注释）
  Scripts/AI/                      ← DogAI（"狗"：代码和 SPEC 里还叫机器狗，v0.9.6 起外观是举刀持盾的柴犬蛙）、DroneAI（无人机，不走 NavMesh）、
                                     GunnerAI（枪兵：隔着十几米点射；外观是端着冲锋枪的黄色梨形怪）、
                                     EliteAI + EliteVent（精英「破城者」与背部散热口）、EnemySense（三通道侦测的共用实现，枪兵在用）
  Scripts/Squad/                   ← SquadMate（队友 AI：突击位和支援位是同一个组件，role 不同）、SquadOrders（静态：全队共用的当前指令；
                                     跟随 / 保护 / 坚守 / 集火 / 协助五个模式的规则写在它的类注释里，改行为先改那里）、
                                     CommandWheel（玩家身上的指令输入：按住 Q 的轮盘 + Z / X / C / V / B 直接下令）、CoverPoints（掩护位表，挂在 Squad 物体上）
  Scripts/Director/AIDirector.cs   ← AI Director（SPEC §6）：压力值 P、build-up / peak / relax 三态机、散兵预算、遭遇卡；
                                     同时拿着狗 / 无人机 / 枪兵 / 精英四个未激活的模板（刷怪和自检都从这里克隆）
  Scripts/Objectives/              ← RelayObjective（relay 读条）、ExfilController（撤离防守 → 登船 → 胜利结算；船和着陆台是运行时生成的占位）
  Scripts/UI/GameHud.cs            ← 占位 HUD（IMGUI）
  Scripts/Audio/GameAudio.cs       ← 代码合成的占位音效
  Scripts/Dev/DevSelfTest.cs       ← 游戏内自检
  Scripts/RuntimeServices.cs       ← 每次加载游戏场景时创建 [Runtime] 物体（CombatFeedback + AirDropService + GameHud + GameAudio）
  Scripts/AutoPlayBot.cs           ← 自动试玩
  Scripts/ScreenshotTool.cs、Scripts/Editor/BuildScript.cs、Scripts/Editor/ArtImportRules.cs（`Assets/Art/` 下素材的导入规则，按文件名定）
AgentScripts/                      ← agent 用 `script run` 跑的编辑器脚本（在 Assets 外，不参与编译）
AgentScripts/art/                  ← 美术流水线里不走 Unity 的那几步（python / Blender），见下面"美术是怎么接进来的"
AgentScripts/sh/                   ← 跑自检 / bot 的辅助 shell 脚本和读输出的小工具（2026-11-25 从 `/tmp` 搬进版本库），见"反馈闭环"里的"辅助脚本"
SOP_TRACE.md                       ← 调用轨迹（做这个游戏时跑过哪些命令、碰过哪些文件）：`AgentScripts/trace_calls.py` 生成的，不要手改
ArtReview/<日期>_<名字>/           ← 美术审查的证据包（固定机位截图 + metrics），不进版本库
README.md、docs/readme/            ← GitHub 仓库主页（https://github.com/wuliody31/FPS_gan ）和它的配图。`main` 和进行中的分支上各有一份、内容一样：
                                     改它要两边都改，做法和远端仓库的注意事项见 `HANDOFF.md` §0 的"远端仓库""仓库主页"两行
```

## 场景是怎么生成的（改关卡前必读）
- `Bootstrap.unity` 里的内容全部由 `SceneBuilder.Build` 生成，挂在 `Generated` 根下；**重建会删掉整棵 `Generated` 子树**，所以不要往它下面手摆东西（手摆的放在 `Generated` 外面）。
- 生成顺序是有意的：静态几何（地面 / 障碍物 / relay / 补给箱 / EMP 拾取点）→ 烘 NavMesh（只看物理碰撞体）→ 再放装饰、油桶、玩家、队友、撤离信标、狗、无人机、枪兵、Director（带狗 / 无人机 / 枪兵 / 精英四个未激活的模板）、精英。这样 NavMesh 上不会留下角色形状的洞。
- **存进场景的 MonoBehaviour 必须一个类一个文件、类名和文件名相同。** 同一个文件里的第二个 MonoBehaviour 没有自己的脚本资产，重建场景后会变成"脚本丢失"（`EmpPickup` 就这样丢过）。只在运行时 `AddComponent` 的类不受影响。重建后跑 `VerifyScene.Run` 检查。
- **烘出来的 NavMesh 数据存成单独的资产**（`Assets/Scenes/Bootstrap/NavMesh.asset`，`AssetRefs.NavMeshDataPath`，重建时覆盖）。它永远是二进制的；嵌在场景里会把 `Bootstrap.unity` 整个逼成二进制（v0.9.4 及之前就是这样）。场景文件现在是文本，`.gitattributes` 里 NavMesh / LightingData 这类资产单独标了 `binary`。
- **美术和音频的大文件走 Git LFS**，只认 `Assets/Art/` 和 `Assets/Audio/` 两个目录（规则在 `.gitattributes`）：模型、贴图、音频放别处不会进 LFS。
- **逻辑和外观是分开的（v0.9.5）**：每个角色 / 障碍物 = 不缩放的逻辑根（碰撞体、NavMeshAgent、AI）+ 看得见的子物体（角色是 `Visual`，障碍物是 `Greybox`）。玩法代码碰外观只走 `VisualRig`（`Set` / `Show` / `Find` / `Play`，id 在 `VisualIds`），**不要再写 `transform.Find("Head")` 这类按名字找方块的代码**。美术通过 `ArtSet.asset` 接进来，`BakeNav.Run` 时实例化到 `Visual` 下；美术 prefab 自己不许带碰撞体。换外观不许动身体的尺寸：自检 `bodies` 那一行（碰撞体、离地高度、agent 尺寸、信号灯数量）前后必须一样。规范在 `ART.md`，改完跑 `CheckArt.Run`。
- **美术是怎么接进来的（v0.9.6，全是脚本，重跑结果一样）**：
  1. 素材：`AgentScripts/art/fetch_polyhaven.py` 下 Poly Haven 的扫描件（CC0，自动记进 `Assets/Art/LICENSES.md`）；`bake_textures.py` 烘旧漆和贴花的贴图；
     **`gen_props.py` 用 Blender 生成其余所有模型**（墙板、集装箱、建筑、载具、狗、枪兵、无人机、精英、队友、第一人称的枪和手），导出到 `Assets/Art/Generated/`：
     `"C:/Users/Lenovo/FPS_gan_tools/blender-4.2.23-windows-x64/blender.exe" -b --python AgentScripts/art/gen_props.py -- "C:/Users/Lenovo/FPS_gan/Assets/Art/Generated" <任务名…>`
     （任务名在文件末尾的 `JOBS` 里；不写任务名 = 全部重生成）。接进 Unity 之前先看形：输出目录换成 `Temp/art/gen`，再跑 `preview_fbx.py` 渲几张预览。
  2. （布局变过的话）**重新生成建筑的挂件**：`… gen_props.py -- "…/Assets/Art/Generated" dressing`——它读 `LevelConfig.asset`，照每一面墙和每一块屋顶的位置生成一个网格 `dressing_buildings.fbx`（卷帘门、落水管、配电箱、壁灯、空调、牌子、通风口、电缆桥架、屋顶机组；不带碰撞、不超过 0.3 m 厚）。**所以顺序是 `ApplyToAsset` → `gen_props.py dressing` → `ArtKit.Build` → `BakeNav.Run`**；漏了这一步，挂件会留在原来的墙的位置上。
  3. `ArtIntake.Run`（下载来的贴图 → 材质）→ **`ArtKit.Build`**（把素材拼成 `Assets/Art/Prefabs/` 下的包装 prefab，重写 `ArtSet.asset`）→ `BakeNav.Run`（重建场景，把 prefab 实例化进去）→ `CheckArt.Run`。
  4. 看结果：`ArtShots.Run '["ArtReview/<目录>", "<前缀>"]'`（24 个固定机位，环境）、`CharShots.Run`（每种角色的近景 + 第一人称）、`CharShots.Ads`（开镜的画面）。都在编辑模式下跑，不进 Play。
  - 生物（狗 / 枪兵 / 士兵 / 手）的做法：椭球拼体块 → 体素重构 → 平滑 → 减面 → 沿区域边界切开再上色（`organic()`）；硬表面的用 `Part.box / cyl / solid / frustum` + 倒角。材质在模型里只起名字（`M_xxx`），真正的材质在 `ArtKit.cs` 里按名字配。
  - Blender 导出的东西进 Unity 之后"前"朝 −Z：`ArtKit` 里摆的时候都转 180°。`Assets/Art/Generated/` 下的模型关掉了 Unity 的自动 Mesh LOD（会把薄板减坏），所以**生成的模型现在都没有 LOD**。
  - 审查：`art-supervisor` 子代理（`.claude/agents/art-supervisor.md`，只评不做），给它一个证据包目录，它对照 `ART_BIBLE.md` 打分。
- **第一人称的枪（`gen_props.py` 的 `pulse_rifle`）有三条对位不能动**：枪口在 (0, 0.38, 0.01)（Blender 坐标，= 灰盒的枪口挂点）；瞄具框的中心在 (0, −0.06, 0.066)；
  开镜时 `Weapon.viewAdsPosition` 把框心移到屏幕正中，**框里和框周围不能有东西挡着**——枪身顶面要在瞄准线下面至少 3.5 cm、不要前准星、离眼睛近的枪托段更低、任何零件离相机 ≥ 0.2 m。
  枪模还有一层惯性（`Weapon.ViewInertia`，数值在 `feel.view*`：转视角落后、走路晃、落地下沉），开镜时只留一成半——调大了瞄具框会晃出准星。
  改了这把枪或者 `viewAdsPosition`，跑 `CharShots.Ads` 看一眼（2026-11-25 试玩反馈"开镜视野完全被遮挡"就是这么出的）。手和小臂是同一个 fbx 里的 `pulse_hands`，开镜时在画面下沿以外。
- **敌人和队友的模型里，弹道起点是写死在玩法代码里的**（`GunnerAI.Muzzle` = 右 0.2 / 高 1.3 / 前 0.7；`EliteAI.CannonMuzzle` = 右 0.55 / 高 2.85 / 前 1.2；精英的散热口命中体在背后 (0, 1.5, −0.8)）：模型的枪口 / 炮口 / 散热口照这些位置摆，不要反过来改代码。
- **根不缩放之后，NavMeshAgent 的 radius / height / baseOffset 都要显式写**（`DogAI.CenterHeight` 0.25、`SquadMate.CenterHeight` 0.81）：v0.9.4 里这三个数是被根的缩放悄悄乘过的。
- 障碍物带 `NavMeshModifier`（不可行走），否则集装箱顶上会烘出孤立的 NavMesh。
- 障碍物种类（`LevelConfig.ObstacleKind`，**新种类只能加在末尾**，资产里存的是序号）：集装箱 / 墙 / 矮掩体 / 箱子 / `Building`（实心的设备、小屋、烟囱）/ `Roof`（屋顶板，`position.y` 填墙的高度）/ `Platform`（高台：顶面能走，四面直壁）/ `Ramp`（坡道：`size` = 宽、升高、水平长度，yaw 0 朝 +z 往上）/ `Rock`（歪着的实心岩石，高度别低于 1.8 m）。**高台和坡道是唯一不标"不可行走"的障碍物**（顶面烘进 NavMesh，狗 / 枪兵 / 队友都上得来）；摆它们有三条规矩：高度别超过 1.5 m（无人机最低飞 4 m）、离精英的岗位 60 m 以上（迫击炮的预警圈画在地面上，人在台上看不见）、离 relay 20 m 以上（空投落点在 relay 周围 18 m 内现找）。高台上的巡逻路点要写 y（= 台面高度）。**能进人的屋子顶面不要超过 4 m**（`drone.minAltitude`）：无人机不避障，只靠"飞得比掩体高"，屋子再高它就会穿墙。门洞至少 2.5 m 宽。**不带坡道的、能站人的顶面（矮掩体、箱子、窗台）不要低于 0.9 m**：玩家跳 0.7 m（`player.jumpHeight`），再低就会被跳上去，而狗只走地面的 NavMesh，够不着站在上面的人。
- 改完布局、重建之后跑 `CheckLayout.Run`：所有功能点（relay / 刷怪点 / 巡逻点 / 掩护位 / 补给 / 入口 / 着陆台…）还在 NavMesh 上、从出生点走得到，屋顶下面有路；高台的台面从出生点走得上去（= 坡道接上了）；除了高台和坡道，别的障碍物顶上没有烘出 NavMesh（`navMeshVertsOnOtherObstacles` 要是 0）。新障碍物压住了点、堵死了路，都在这里报。
- 布局数据的"作者脚本"是 `AgentScripts/Scaffold.cs` 里的 `LevelData`：改布局 = 改那里的数据 → `LevelData.ApplyToAsset` → **`ArtKit.Build`**（路中线的贴花是照布局现算的）→ `BakeNav.Run`。
  文件末尾 `// <infill> … // </infill>` 之间的 `Infill` 类是 **`python AgentScripts/art/infill_layout.py` 生成的，不要手改**：它在原有布局的空地上按规矩（不压功能点、不挡几条直线通道、不进测试区、互相隔 5–6 m）摆成套的建筑群，分四遍——第一遍 26 组（离出生点 60 m 以上的配了守卫，+10 个敌人），第二遍 24 组大的（车间、营地、变电站…），第三遍 23 组小的（货车、加油棚、岗楼、筒仓、水泥管），第四遍 24 组（水塔、门卫亭、管廊、垃圾箱、电缆盘、摞着的集装箱；**这一遍把间距从 5 / 6 m 收到了 4 / 4.5 m、离边界 8 m**）；文件末尾还有"第二批守卫"（给第二到第四遍的建筑群再配 10 个巡逻的敌人）。结果是确定的；往后加东西就加第五遍，前面几遍的结果不会变（改完用 `git show HEAD:AgentScripts/Scaffold.cs` 里的 `Infill` 块逐行比一下）。新摆的东西标签都是 `IF` 开头，按前缀在 `ArtKit.cs` 里配模型（`IFTruck*`、`IFSilo*`…）：**加了新前缀要同时在 ArtKit 里配，不然是灰盒——跑 `CheckArtCoverage.Run`，`greybox` 要是 0**。功能点的禁区和几条直线通道两侧的 7 m 从来没放宽过；地图现在很满了（第四遍 15 万次尝试放进 24 组），再要更密只能动这两样，那会碰到路线和潜行，得用户定。**`ApplyToAsset` 会覆盖用户在 Inspector 里对 LevelConfig 的手改**，用户手改过的话先把改动搬进脚本。
- 地图东南角（x 70..125, z −110..−30）和西南角（x −90..−50, z −105..−70）是自检的测试区，不要放障碍物。
- `[Runtime]` 物体（HUD / 反馈 / 音效）和场景同生共死，重开一局（R / F5）时一起重建，不留上一局的引用。新增全局运行时服务加在 `RuntimeServices` 里，不要再用 `DontDestroyOnLoad` 单例。静态事件 / 静态列表都要有 `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` 的清理。

## 反馈闭环
- **编译**：编辑器开着时，用 unity-pipeline 触发编译并读 Console；**不要**在编辑器打开同一工程时跑 batchmode（会因项目已被占用而失败）。编辑器关闭时才用 batchmode 的 `CompileAndReport`。
  ```
  unity command "editor set_auto_tick" --enabled true   # 必须开，否则失焦时 Unity 不跑编译
  unity command "script recompile"                      # 异步，之后轮询：
  unity command "script recompile_status"               # 直到 completed 且 failed=false
  unity command "console status"                        # groundTruth.consoleErrors 必须为 0
  ```
  **命令名的空格要加引号**：`unity command "script recompile"` 对，`unity command script recompile` 会把 `script` 当命令名报 Command Not Found。参数放在引号外：`unity command "console get" --level error`。CLI 打错产生的 Command Not Found 也会进 Console，混淆编译判断，先 `unity command "console clear"` 再读。
- **冒烟包（编辑器外）**：`unity command "build run" --target StandaloneWindows64 --output-path Build/FPS_gan.exe --confirm true` 异步构建，`unity command "build status"` 轮询到 `completed`（首次约 5 分钟，之后十几秒；`Build/` 不进版本库）。打包后的程序用命令行参数开自动化（见 `DevFlags`）：`-selftest` / `-autoplay` / `-only relay,command` / `-order BC` / `-mute` / `-quitwhendone`。跑法：`cmd //c start "" "Build\FPS_gan.exe" -selftest -quitwhendone -mute -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile "Build\selftest.log"`，然后轮询日志里的 `[SELFTEST] DONE`（约 5 分半；截图在 `Build/Screenshots/`，bot 的日志在 `Build/Autoplay/`）。**改了渲染 / 材质 / 着色器 / 资产引用之后要打一次包跑自检**：有些问题只在包里出现。bot 也可以在包里跑（`-autoplay -quitwhendone -mute`，1080p 窗口，量帧率用这个）。**偶尔进程打完结果之后卡在退出上**（日志里已经开始关闭、CPU 不再动，2026-11-25 见过一次）：它占着 exe，下一次打包会失败——确认命令行带 `-quitwhendone`（= 是自己起的那个）之后按进程号结束它，不要按名字一锅端（用户可能自己开着一份）。
- **视觉**：两种方式：
  1. agent 直接截编辑器 Game 视图（不用进 Play）：`unity command "capture game_view" --output-path Screenshots/xxx.png`，然后读 PNG。多 project 同开时加 `--project-path`。
  2. 运行时截全屏超采样图：Play 时按 F12 / `ScreenshotTool.CaptureNow()` → `Screenshots/shot_<时间戳>_<序号>.png`。
- **玩法**：`AutoPlayBot` 写 `Autoplay/run_<时间戳>.log`（边跑边落盘）。日志行：`[FPS]` 每 5 s、`[PHASE]` 阶段切换（含潜行被什么打破）、`[CHECKPOINT]` 每切一个 relay、`[AMMO]` 开火数与每分钟消耗、`[SQUAD]` 队友状态、`[RESULT]`（`WIN grade …` / `LOSE <原因>` / `TIMEOUT` / `STUCK`）、`[EXFIL]` 撤离的阶段切换、每一波的预警、登船结果与评级，`[CHECKPOINT]` 另有"到达信标 / 守住了"两行。`[DIRECTOR]`：每 5 s 一行采样（状态、P 及四项、cap、已察觉威胁点 / 硬上限、flags、当前的卡），另有状态切换、预兆、发卡、补散兵各一行（格式见 SPEC §6.8）。另有 `[ELITE]` 精英启动 / 召唤 / 撞墙 / 狂暴 / 击杀 / 退场、`[BOT]` 掉血 / 用针 / 弹反 / 击杀统计 / Director 小结（peak 数、发过的卡、散兵组数）/ 精英掉的血是谁打的。bot 走主路径（一局 3–5 分钟，超时 600 s）：三个 relay 切完之后走到撤离信标、站在旁边守 60 s（被打出信标周围就走回来），登船窗口一开就冲刺去着陆台按住 E，倒地的队友来不及扶就丢下。切 relay 的阶段：去下一个可切的 relay，20 m 内看得见的已察觉敌人先打（远处开镜、5 发点射、7 m 内边打边退），到位后按住交互；血 ≤ 50 打针，弹药 ≤ 45 去开补给箱，50% 概率尝试弹反。断电的那一刻开手电（`[BOT] flashlight on (blackout)`），之后一直开着。无人机亮红灯、枪兵正瞄着自己时（`GunnerAI.IsAimingAt`；瞄准激光在 v0.10 去掉了）横着走；站进红圈（迫击炮 / 震地）、精英的冲撞通道、或者被精英的机炮瞄准时，过 0.35 s 的反应时间后冲刺躲开；**不把精英当普通目标**（护甲上每发只有 6 点），但散热口暴露、自己又在它身后看得见散热口时会站住打散热口——这是它唯一打得动精英的办法；到 relay 跟前而精英在 15 m 内时扔 EMP；被 3 只以上的狗围住也扔。手里有瞬移信标时，躲红圈 / 冲撞通道的同时往要躲的方向 9 m 外扔一个（一次威胁只扔一个，躲机炮不用）；`[BOT]` 小结里有 `empDamage` / `empKills` / `blinks=成功/扔出` / `airdrops=拿到/落地`。**空投**（`[AIRDROP] falling / taken`）：60 m 内有箱子（在落的也算）、眼前没有能打的敌人时先去拿，站在光柱底下等它落地；重机枪拿到就用，磁轨炮（破甲 ≥ 0.9、一共没几发）留给精英；手里有破甲的枪时把精英也当目标，排在小怪后面。对枪兵的交战距离是 32 m（其他敌人 20 m）。**最后一颗子弹**（`[LASTBULLET] started / hit / missed / cancelled`，小结里有 `lastBullet=`）：精英血量掉到斩杀线（`elite.lastBulletBelow`，v0.9.3 起是 1/6）、枪被锁住只剩一发时，bot 别的都放下，走到看得见它、离它 22 m 以内的地方，站定开镜瞄 0.9 s 再打；这期间不朝小怪开枪（朝别的东西开一枪就等于打空 = 判负）。切 B、C 的顺序用 `DevSwitch.Order '["BC"]'` / `'["CB"]'` 指定（`'[""]'` = 哪个近先切哪个，**用完改回空**）。水平按"普通玩家"校准：0.4 s 反应、3.5° 瞄准误差、0.15 s 跟枪延迟、吃真实散布，实测命中率约 50%。它倒地之后原地等队友来扶；30 m 内有队友倒地会过去按住 E 扶（身边 8 m 内有敌人先打，除非他流血剩不到 10 s）。`[BOT] downed / revived by …`、`[SQUAD] … down / revived by … / bled out / redeployed` 记录每一次倒地和扶起，小结里有 `downed` / `matesDowned` / `matesDied`。小队指令它只会一条：开始读条时 25 m 内没有已察觉的敌人、精英不在场，就下"协助"，敌人进到 18 m 内或精英启动就改回"跟随"（`[BOT] order assist / follow`，小结里有 `assistOrders` / `revives`）；坚守和集火它不用。它不会潜行、不会变向躲扑咬、不用掩体、不会绕背打散热口、不会用瞬移信标抢位置、不会硬吃一炮把条读完，但有 360° 感知——战绩只说明"主路径走得通、大致有多凶险"，不等于真人难度。**调难度时至少跑 3 局再下结论**，单局方差很大。
- **开发开关**集中在 `FPSGan.Core.DevFlags`（存 EditorPrefs，跨 Play / 域重载保持；别用静态字段，会被域重载重置）。自检和 bot 不能同时开。**任一开着时游戏不读真实键鼠**（否则旁边有人用电脑、点一下鼠标就会开火，测试结果作废），也不锁鼠标。agent 用脚本切换，**每跑完一组立刻两个都关掉**（单独一条命令，不要等到"收工前"，也不要和别的步骤串在一条命令里），否则用户手动进 Play Mode 时是 bot 在开车、按键没反应：
  ```
  unity command "script run" --file AgentScripts/DevSwitch.cs --entry DevSwitch.Set --args '[true, false]'   # [自检, bot]
  ```
- **进 / 停 Play Mode、改 `Assets/` 下的文件之前，先 `DevSwitch.Get` 看 `playing`**。为 True 而且不是自己刚启动的，说明用户在编辑器里：先做不碰编辑器的活（文档、提交），回头再看；不要直接把它停掉。
- **脚本批量作业**：`unity command "script run" --file AgentScripts/Xxx.cs --entry Xxx.Entry`。`AgentScripts/` 放在 Assets 外（不触发导入），相对路径按项目根解析。常驻的几份：
  - `BakeNav.cs`（`BakeNav.Run`）：重建 Bootstrap 场景里的 `Generated` 子树 + 烘焙 NavMesh + 保存。只动 `Generated`；Play Mode 中、或当前打开的是别的场景且有未保存改动时会拒绝执行。`CombatConfig.asset` 不存在时按代码默认值新建，已存在不覆盖。改了 SceneBuilder 或 LevelConfig 之后跑它。
  - `Scaffold.cs`：`LevelData.ApplyToAsset` 用脚本里的布局数据覆盖 `LevelConfig.asset`；`Scaffold.Create` 是从零建场景用的，**会新建并覆盖 Bootstrap.unity，场景里有手摆内容后不要再跑**。
  - `CheckLayout.cs`（`CheckLayout.Run`，只读，编辑模式下跑）：见上面"场景是怎么生成的"。
  - `Tune.cs`：`Tune.Get '["dog.chaseSpeed"]'` / `Tune.Set '["dog.chaseSpeed", 9.5]'` / `Tune.SetCapBase '[4, 6, 8, 10]'`（散兵预算的基数）/ `Tune.Cards`（列出遭遇卡牌组；改牌组在 Inspector 里改 `director.cards`）/ `Tune.AddMissingCards`（代码默认牌组里新加的卡不会自己进已有的资产，用它按 id 追加，已有的卡不动）/ `Tune.Weapons`（列出空投武器表）/ `Tune.SetWeapon '["lmg", "ammo", 100]'`（改某一把空投武器的某一个数）/ `Tune.ResetGroup '["dog"]'`，读改 `CombatConfig.asset` 的单个数值。组名：player / dog / drone / gunner / elite / mate / support / squad / relay / exfil / alarm / director / feel / airdrop。
  - `DevSwitch.cs`：`Set '[自检, bot]'`、`Mute '[true]'`（静音）、`Order '["BC"]'`（bot 切 B、C 的顺序）、`Only '["relay,command"]'`（自检只跑点名的探针，名字见 `DevSelfTest.Start`；**用完改回 `'[""]'`**）、`Get`。`VerifyScene.cs`：`Run` 列出当前场景里脚本丢失的组件和各玩法组件的数量，重建场景后跑。`CheckArt.cs`：`Run` 检查美术替换表（信号灯齐不齐、prefab 带没带碰撞体、外形出没出盒子、着色器、LOD），改了 `ArtSet` 之后跑。`SetQuality.cs`：按名字切画质档。`FrameView.cs`：`Run` 斜俯视 / `Top` 正俯视，对准 Scene 视图后截图。`CheckSpread.cs`：散布数值检查。
  - `ArtKit.cs`（`ArtKit.Build`）：重拼所有包装 prefab、重写 `ArtSet.asset`（**会覆盖 Inspector 里对 ArtSet 的手改**）；画面上的取舍（颜色、湿度、贴图盖多少米）都在这个文件里。`ArtIntake.cs`：下载来的贴图 / 模型入库。
    `ArtShots.cs` / `CharShots.cs`：固定机位截图（见"美术是怎么接进来的"）。`CheckArtCoverage.cs`（`Run`）：布局里哪些障碍物在 `ArtSet` 里一项都对不上（= 运行时是灰盒方块），加了新的障碍物标签之后跑。
    `DrawStats.cs`（`Run`）：绘制统计——先 `unity command "capture game_view" --output-path Temp/gameview.png` 再跑它，前半是那一帧的批次 / 绘制调用 / 面数，后半是场景合计和面数最多的网格。
  - `runcheck.py`（不走编辑器，直接 `python AgentScripts/runcheck.py Autoplay/run_a.log Autoplay/run_b.log …`，文件名写全）：bot 日志体检——结果、P 的最大值和"连续 ≥ 0.8 最长多久"、三态循环、卡的种类、威胁点有没有超上限、倒地 / 扶起次数、撤离段时间线，最后一行是几局的合计。**`Autoplay/` 里最新的日志可能是用户自己试玩留下的**（游戏开着就在写；没有 `[BOT]` / `[RESULT]` 行），别当成 bot 的。
  - **辅助脚本 `AgentScripts/sh/`**（2026-11-25 从 `/tmp` 搬进版本库；都按自己的位置找项目根，`bash AgentScripts/sh/xxx.sh …` 在哪儿跑都行；`.gitattributes` 里 `*.sh` 固定 LF）。
    编辑器里跑的：`selftest.sh <等待秒数> [grep 模式]`（开自检开关 → 进 Play → 等 → 读 Console → 停 → 关开关）、`botrun.sh <最长秒数> [截图前缀]`（一局 bot 的全量日志，**别直接输出**）、`botsum.sh [秒数]`（同一局只打摘要行，优先用）、`botline.sh`（更早的摘要版）；开头都先看 `playing`，已经在 Play Mode 就拒绝。
    包里跑的：`selftest_only.sh`（整套自检）、`botbuild.sh <标签>`（一局 bot，日志拷成 `Autoplay/build_<标签>.log`）、`verify_one.sh <标签>`（自检 + 1 局）、`verify_all.sh <标签>`（自检 + 3 局，约 25 分钟，放后台跑）；跑完按"命令行带 `-quitwhendone`"认出卡在退出上的进程再结束。
    读输出的小工具：`readlog.py`（从 `console get` 的输出里挑带标签的行和 error / warn）、`rstatus.py`（读 `recompile_status` 的输出）、`errs.py`（JSON 不完整时用正则硬读）。
    **搬家之后 shell 脚本只过了 `bash -n`，还没有从新位置整套跑过**（三个 python 小工具用造出来的输入跑过）：第一次用的时候留意路径。
  - `trace_calls.py`（不走编辑器：`python AgentScripts/trace_calls.py`）：从 Claude Code 的会话记录（`~/.claude/projects/C--Users-Lenovo-FPS-gan/*.jsonl`）和 git 历史生成项目根目录的 `SOP_TRACE.md`——每种关键调用的次数、碰过的文件、按提交分段的调用轨迹、`AgentScripts/` 的清单。会话记录不在版本库里，所以生成的 `SOP_TRACE.md` 是提交的；它的局限写在它自己的 §1 里。
  - `pack_zip.py`（不走编辑器：`python AgentScripts/pack_zip.py [输出目录]`，默认输出到工程旁边的 `FPS_gan_dist/`）：把调用轨迹、所有调用文件、游戏本体（`Build/` 里打包好的程序 + 整个工程的已提交文件）打成一个 zip，顶层带一份说明。只读工程，不碰编辑器；`Build/` 是不是最新的它不管——打 zip 之前先确认包是用当前代码打的。
  - 不常用的几份：`LookProbe.cs`（`LookProbe.Lights`，只读：列出场景里每盏灯的类型 / 单位 / 强度 / 投不投影——方向光是 lux，点光和聚光是坎德拉，`LevelConfig.lights` 里填的就是坎德拉）、`Look.cs`（`Look.Apply` 重写 `LookProfile.asset`，**会覆盖 Inspector 里的手调**）、`SmokeBuild.cs`（早先的打包入口，现在用上面的 `build run`；`SmokeBuild.Scenes` 整理 Build Settings 的场景表）、`VerifyScaffold.cs` / `VerifyTools.cs`（M0 时的两个存在性检查）、`art/sheet.py`（把几张固定机位的截图拼成 2 × 2 的对比图）、`art/sky_stats.py`（用 Blender 自带的 python 量一张 HDRI 天空有多亮）。
- **写文件**：C# 文件用 Write / Edit 工具写。一条 Bash 命令太长（比如塞了多个大 heredoc）会被截断，整条命令解析失败，一个文件都不会写出来。小范围批量改用 `python - <<'EOF'` 做带 `assert s.count(old)==1` 的字符串替换，一条命令别超过约 60 行。
- **输入**：工程只启用新 Input System（`activeInputHandler=1`），legacy `Input.GetKeyDown` 运行时会抛异常，一律用 `Keyboard.current`。
- **Play Mode 测试纪律**：
  - 游戏内自检写在 `Assets/Scripts/Dev/DevSelfTest.cs`（`[RuntimeInitializeOnLoadMethod]` 自动挂载，菜单 `FPSGan/Dev/Enable Self Test` 开关），结果打到 Console 搜 `[SELFTEST]`，**不要在 Play Mode 里用 `script run` 驱动运行中对象**——它引起的编译重载会把 Play Mode 踢掉。
  - **自检平时保持关闭**（EditorPrefs `FPSGan.DevSelfTest`）：它会传送玩家、造狗、切断 relay、最后杀死玩家并重开一局，开着的话手动试玩会被打乱。agent 跑自检前打开，跑完关掉。整套约 6 分半（102 行；`bash AgentScripts/sh/selftest.sh 380 "."`），跑完打印 `[SELFTEST] DONE`；每行都写了期望值。只调一个探针时用 `DevSwitch.Only`（比如 `'["relay,command"]'` 约 1 分半：`command` 的后两段要 relay C 已解锁，所以带上 `relay`），提交前再整套跑一遍。
  - 自检走的是 `FireAt` / `DebugSlamNow` / `DebugExecuteNow` / `DebugHold` / `ExternalHold` / `ExternalAim` / `TryUse` / `TryOpen` 这些代码入口，**不覆盖真实按键路径**（左键 / 右键 / 空格跳 / F 猛击和处决 / H / 按住 E / R / F5 / 按住 Q 的轮盘 / Z X C V B 下指令 / `[` `]` `\` 调灵敏度），按键手感要人工试。
  - 探针之间要互相隔离：除了"出生点"探针，其余都不用场景里的巡逻狗 / 无人机 / 精英（开头就整体禁用），而是用 `AIDirector.Instance` 上的 `dogTemplate` / `droneTemplate` / `gunnerTemplate` / `eliteTemplate` 在测试区现造、用完 `ClearEnemies()`；测狗时禁用队友（否则狗没扑到就被打死）。**支援位在自检开头就被禁用，只在 `CommandProbe` 里出场**——原有的探针都按"只有突击位一名队友"写的期望值；`MateActive()` 只开关突击位。用 `SetActive(false)` 整体禁用，只关脚本的话 NavMeshAgent 还会走。**`SpawnElite` 造出来的精英默认关掉"最后一颗子弹"**（`DebugLastBullet(false)`：原有的探针都按"血打光才死"写的），只有 `LastBulletProbe` 打开；它的"打空"那一段会让任务失败，同一帧里用 `GameState.DebugReopen` 拨回去。敌人自己带定时行为的（精英启动 8 s 后召唤），探针要先把它推迟掉，不然会落进后面的步骤里。**Director 在自检开头就被冻住**（`DebugFreeze(true)`：不采样、不发卡、不补散兵），否则潜行一被打破它就开始刷怪；要看它的探针（`AlarmProbe` / `DirectorProbe`）自己解冻、用完再冻上。
  - 改了玩家姿态（蹲 / 跑）之后要 `yield` 两帧再做依赖它的事：姿态要等 `PlayerMotor` 下一次 Update 才写进 `SquadNoise`。
  - 采样"峰值"类的量（扩散、后坐力、是否进入过某状态）要逐帧采，不能只在某一刻看一眼。
  - **不开自检 / bot 进 Play Mode 检查时先 `DevSwitch.Mute '[true]'`**（否则电脑会突然出声），看完改回 `false`。这种模式下游戏会读真实键鼠，保持很短（几秒）。
  - **协程 / 测试代码里禁止写不带 `yield` 的 `while` 循环**。`while (MagAmmo > 0) FireAt(...)` 会因为射速冷却拒绝开火而永远不递减，把编辑器主线程锁死（只能手动停 Play Mode 或杀进程收场）。所有循环都要有迭代上限守卫。
  - 自检失败导致编辑器卡死时：进程会消失（`editors running` 为 0），用 `unity open <项目路径>` 重开，然后 `editor set_auto_tick --enabled true`。

## 渲染铁律（HDRP 分档）
- 开发机是 AMD Radeon 780M 核显，**默认用 HDRP Performant 档**：烘焙光照、接触阴影、ACES 调色、Bloom、贴花；无 SSGI / SSR / 体积雾。
- Mid / High 档对应 `Assets/Settings/` 里的 `HDRP Balanced` / `HDRP High Fidelity`，高画质特效做成可开关，不能让核心玩法依赖它们。
- "3A 感"靠光照（冷月光 + 暖点光）、调色、贴花，参数见 `LOOKDEV.md`（M3 时从 CoopFPS 实例复制并按分档改）。
- `SceneBuilder` 只给**代码基线**（默认 Volume + 方向光 + HDRI），最终效果由用户手调。

## 性能预算
本机 Low 档 1080p ≥ 30 fps；draw call < 1500；实时灯同屏 ≤ 8；同屏敌人由 Director 的 Cap 约束。Mid / High 档的 60 fps 在独显机器上验收。
- **实测（v0.9.7，2026-11-25 晚：障碍物 632、巡逻的敌人 45）**：包里 bot 打一局，帧率最低 82–84、中位数 100–106（垂直同步上限 120）——在预算里；**绘制调用不在，而且越加越多**：编辑器里出生点的视角，所有渲染通道合计 3991 个批次、一帧 988 万个三角面（场景一共 1244 万面、327 个贴花；v0.9.6 是 3558 / 856 万）。**往场景里再加东西之前先做 `HANDOFF.md` §3 第 29 条 B 组**（扫描件的 LOD 生没生效、GPU Instancing、生成的模型补 LOD、遮挡剔除）。
- 量法：帧率 = 包里跑 bot，读日志的 `[FPS]` 行；批次 / 面数 / 场景合计 = `unity command "capture game_view"` 之后跑 `DrawStats.Run`。

## 验收规则（每条任务）
每个任务 = 单一目标 + 可验证产出（编译 0 error / 截图 / Autoplay log）。完成后自己报告：**改了什么 + 验收物在哪**。禁止写"应该可以了""差不多完成"这类无产出结论。
