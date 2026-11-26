# ART.md — 美术接入的技术规范

> 这份讲"美术怎么接进游戏而不改玩法"：尺寸、外观接口、读招信号、目录和流水线。
> "画面应该长什么样"在 `ART_BIBLE.md`；整体计划在 `ART_PLAN.md`。
> 一句话：**玩法只认逻辑根上的碰撞体和 `VisualRig` 里登记的 id；看得见的东西全在 `Visual` 下面，换掉它不许动任何一个玩法读数。**

## 1. 三样东西各管什么

| 东西 | 在哪 | 管什么 |
|---|---|---|
| 逻辑根 | `SceneBuilder` 生成，不缩放 | 碰撞体、NavMeshAgent、Health、AI 脚本。**美术不碰** |
| `Visual`（`VisualRig.artRoot`） | 逻辑根的子物体，不缩放 | 灰盒方块，和（配了的话）美术 prefab 的实例 |
| `ArtSet.asset`（`AssetRefs.ArtSetPath`） | `Assets/Data/` | 哪个灰盒换成哪个 prefab。删掉一行 = 那件东西退回灰盒 |

重建场景（`BakeNav.Run`）时，`SceneBuilder` 照 `ArtSet` 把 prefab 实例化到 `Visual` 下并藏起灰盒。碰撞、寻路、AI 不受影响；NavMesh 只看碰撞体，换美术不用改布局数据。

## 2. 尺寸表（美术照这个做，不是反过来）

坐标约定：**原点在脚下（地面），+Z 朝前，+Y 朝上，1 单位 = 1 米，prefab 根不缩放**。飞行单位的原点在机身中心。

| 对象 | 命中体（不能动） | 外形应该多大 | 备注 |
|---|---|---|---|
| 玩家 | 胶囊 半径 0.35、高 1.8 | — | 眼睛高度由 `PlayerMotor` 定；跳 0.7 m |
| 机器狗 | 球 半径 0.55，球心离地 0.25 | 长约 1.1、宽约 0.6、背高约 0.75 | 头在前端：头灯离地约 0.3、在原点前 0.6 |
| 无人机 | 球 半径 0.55 | 机身约 1.1 × 0.35 × 1.1，机臂展开 1.9 | 眼灯在机腹前方 (0, −0.16, 0.38) |
| 枪兵 | 胶囊 半径 0.35、高 1.8 | 人形，身高 1.8 | 枪口按 (0.22, 1.3, 0.8) 附近；面罩离地 1.62 |
| 精英 | 机身盒 1.8 × 2.6 × 1.4（中心高 1.3）+ 散热口盒 1.1 × 1.0 × 0.3（背后，中心 (0, 1.5, −0.8)） | 高约 3.2（含炮管），宽 1.8 | 眼灯 (0, 2.1, 0.7)；炮管在右肩 (0.55, 2.85, 0.3)；**散热口的外形必须盖住那个命中体** |
| 队友 | 胶囊 半径 0.325、高 1.8 | 人形，身高 1.8 | 逻辑根在腰（离地 0.81），`Visual` 已经放回地面 |
| 中继器 | 底座 + 塔身（带碰撞） | 塔高约 2.2 | `Visual` 的原点在地面；顶灯和光柱是信号 |
| 第一人称枪 | — | 枪长约 0.8 | `Visual` 原点 = 枪模原点；枪口挂点在 (0, 0.01, 0.38) |

障碍物（`LevelConfig.ObstacleKind`）：美术 prefab 的**原点在盒子底面中心，长边沿 +Z**；外形落在盒子里面，朝玩法的面误差 ≤ 5 cm（`CheckArt.Run` 会量）。

| 种类 | 灰盒尺寸（宽 × 高 × 长） | 玩法含义 |
|---|---|---|
| Container | 2.5 × 2.6 × 12 / 6 | 挡视线的高掩体，不能上 |
| Wall | 厚 0.5，高 3–3.2，长 2.75–16.5（各不相同） | 屋墙和围墙；门洞 ≥ 2.5 m 宽 |
| LowCover | 多数 3 × 1.1 × 0.6 | 蹲下挡得住、站着露头。**高度不许变** |
| Crate | 1.3 见方 | 跳不上去（跳 0.7 m） |
| Building | 储罐、发电机、机床 2–4 m；烟囱 / 电塔 / 吊腿 11–15 m | 实心，不能进 |
| Roof | 厚 0.3 的板 | 下面能走；顶面 ≤ 4 m（无人机最低飞 4 m） |
| Platform / Ramp | 高 1.2 | **顶面和坡面是走的面，美术不许凸出来** |
| Rock | 3.5–6 m，歪放 | 实心 |

## 3. 外观接口（`Assets/Scripts/Core/VisualRig.cs`）

玩法代码只做四件事，全部按 id：

- `Set(信号, 颜色)`：写这个信号下所有 renderer 的 `_EmissiveColor`（HDR）。
- `Show(信号, 开关)`：开关 renderer（只有中继器的光柱用）。
- `Find(挂点)`：取一个 Transform（枪口、枪管）。
- `Play(状态名)`：Animator 里有同名状态就过渡过去；没有就什么都不做，由代码做占位表现。

美术 prefab 要做的：**根上挂一个 `VisualRig`，勾 `isArt`，把信号灯的 renderer 和挂点拖进去**（由 `AgentScripts/ArtIntake.cs` 生成包装 prefab 时填好；手工做也一样）。

| key | 必需的信号（缺一个就不换） | 可选 |
|---|---|---|
| `dog` | `head` | `body`（打中闪白） |
| `drone` | `eye` | `body` |
| `gunner` | `head`（面罩） | `body` |
| `elite` | `eye`、`vent` | — |
| `mate.assault` / `mate.support` | — | `body` |
| `relay` | `lamp`、`beam` | — |
| `viewmodel` | `body` | 挂点 `barrel`、`muzzle` |

信号灯要求：是**单独的 renderer**（或单独的子网格），材质是 HDRP/Lit 且开了 Emission——代码用 MaterialPropertyBlock 改整个 renderer 的发光，和别的部件共用 renderer 的话会一起亮。

状态名（= 代码里的枚举名，Animator 的状态照这个起名；时长是玩法定的，动画只能配合）：

| 角色 | 状态 | 关键时长 |
|---|---|---|
| 狗 | Patrol / Investigate / Alert / Chase / Flank / **Windup** / **Pounce** / Recover / Stunned / Dead | Windup 0.8 s，其中最后 0.4 s 是弹反窗口；Recover 0.5 s |
| 无人机 | Patrol / Search / Orbit / **Warn** / **Strafe** / Climb / Crashing / Dead | Warn 0.6 s |
| 枪兵 | Patrol / Investigate / Alert / Advance / **Aim** / **Burst** / Reposition / Stunned / Dead | Aim 0.6 s |
| 精英 | 状态 Dormant / Active / Stunned / Leaving / Gone / Dead；动作 Mortar / **ChargeWindup** / Charging / Overheat / Cannon / Stomp | ChargeWindup 1.1 s；过热（散热口打开）1.6 s；迫击炮预警 1.5 s；震地预警 0.7 s；机炮瞄准 0.7 s |
| 队友 | Follow / Combat / Hold / Cover / Assist / Revive / **Downed** / Rally / Protect | — |

死亡 / 倒地：Animator 里有 `Dead` / `Downed` 状态时，代码不再把逻辑根放倒，姿态归动画；没有就照旧放倒（灰盒的做法）。

## 4. 读招信号（换了模型也必须看得见）

| 信号 | 现在的表现 | 规定的可见距离 |
|---|---|---|
| 狗：起疑 → 追击 | 眼睛和嘴里（v0.9.6 之前是"头灯"；信号 id 还叫 `head`）暗红 → 黄 → 亮红 | 25 m |
| 狗：前摇 / 弹反窗口 | 眼睛和嘴里橙色渐亮，最后 0.4 s **闪白** | 8 m（它在 3.2 m 内才起跳） |
| 狗 / 枪兵 / 精英：被打翻或 EMP 瘫痪（可处决） | 青色闪烁 | 10 m |
| 无人机：俯冲预警 | 眼灯红色高亮快闪 0.6 s | 30 m |
| 枪兵：已察觉 | 两只眼睛（v0.9.6 之前是"面罩"；信号 id 还叫 `head`）从暗绿变暗红（故意不闪、不泛光——用户的要求） | 15 m |
| 精英：蓄力冲撞 | 观察窗里的镜头白热快闪 + 地面红色通道 | 40 m |
| 精英：散热口暴露 | 背后百叶缝里的散热芯橙色快闪 = "打这里" | 25 m（从背后） |
| 迫击炮 / 震地 | 地面红圈 | 圈内任何位置 |
| 中继器：能切 | 橙色顶灯 + 26 m 高橙色光柱 | 全图（光柱） |
| 撤离信标 | 绿色光柱 | 全图 |

颜色的规矩（环境里什么颜色不能用）在 `ART_BIBLE.md` §3。

## 5. 目录和文件

```
Assets/Art/                    ← 只有这里（和 Assets/Audio/）的模型 / 贴图走 Git LFS
  Source/<来源>/<资产名>/       ← 下载来的原件（FBX、贴图），不手改
  Materials/                   ← 流水线生成的 HDRP 材质
  Generated/                   ← 脚本生成的网格（墙、集装箱、储罐……）
  Prefabs/                     ← 包装 prefab：ArtSet 引用的是这里的东西
  LICENSES.md                  ← 许可台账：每件素材的来源、许可、日期。没记账的不许进
ArtRef/                        ← 用户给的参考图（不进版本库）
ArtReview/                     ← 审查员的记录和证据包（截图不进版本库，结论进）
Tools/ （工程外：C:/Users/Lenovo/FPS_gan_tools/） ← 便携版 Blender、下载缓存
```

- **agent 不改 `.unity` 和已有 `.prefab` 的内容**（铁律 1）。例外（用户 2026-11-23 允许）：`Assets/Art/Prefabs/` 下的包装 prefab 由脚本生成和覆盖；资产包里的原件不动。
- 资产路径只走 `AssetRefs`（铁律 2）；`ArtSet` 里引用的是对象，不是路径。
- 贴图：颜色图 sRGB；法线图标成 Normal（OpenGL 约定的 `nor_gl`）；HDRP 的 mask map 是线性的（R 金属度、G 环境光遮蔽、B 细节遮罩、A 光滑度 = 1 − 粗糙度）。

## 6. 流水线和检查

| 步骤 | 命令 | 说明 |
|---|---|---|
| 下载 | `python AgentScripts/art/fetch_polyhaven.py <id> …` | 只下 CC0 的 Poly Haven；自动记台账；mask map 在这一步从 arm 贴图打好 |
| 生成 | Blender 跑 `AgentScripts/art/gen_props.py`（命令在 `CLAUDE.md`） | Poly Haven 里没有的全部模型：墙板、集装箱、建筑、载具、角色、第一人称的枪和手；改了布局之后重跑它的 `dressing` 任务（建筑的挂件） |
| 入库 | `ArtIntake.Run` | 下载来的贴图 → HDRP 材质，模型的材质槽重映射过去（贴图的导入设置在 `Assets/Scripts/Editor/ArtImportRules.cs`）；`ArtIntake.Describe` 看一个模型的尺寸、面数、LOD |
| 拼装和登记 | `ArtKit.Build` | 把素材拼成 `Assets/Art/Prefabs/` 下的包装 prefab，并**整张重写** `ArtSet.asset`——不要在 Inspector 里手改 `ArtSet`，改 `AgentScripts/ArtKit.cs` |
| 重建 | `BakeNav.Run` → `VerifyScene.Run` → `CheckLayout.Run` | 和改布局一样 |
| 检查 | `CheckArt.Run`、`CheckArtCoverage.Run` | 前者：信号灯齐不齐、带没带碰撞体、外形出没出盒子、着色器、LOD；后者：布局里有没有障碍物还是灰盒（`greybox` 要是 0） |
| 玩法没变 | 自检 `bodies` 一行 + 整套 102 行 | 换外观前后逐行对 |
| 包里没问题 | 冒烟包跑自检 | 改了材质 / 着色器 / 资产引用之后必做 |
| 画面 | `ArtShots.Run`（固定机位，环境）、`CharShots.Run`（角色近景和第一人称）、`CharShots.Ads`（开镜）→ 美术审查员 | 见 `ART_BIBLE.md` §7 |

> 这张表 2026-11-26 照实际的流水线改过：原来写的"登记 = `ArtIntake.Assign`"这个入口现在没有（`ArtIntake` 只有 `Run` 和 `Describe`），登记是 `ArtKit.Build` 做的。完整的顺序和坑在 `CLAUDE.md`"美术是怎么接进来的"。
