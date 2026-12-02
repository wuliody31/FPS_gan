# FPS_gan

**Director 驱动的小队撤离战** —— 单机第一人称射击，Unity 6 + HDRP。

*A single-player squad extraction FPS: lead two AI teammates into an industrial ruin, cut three relays, hold the beacon for 60 seconds and make it to the dropship — while an AI Director reshapes the fight around you.*

![Unity](https://img.shields.io/badge/Unity-6000.3.5f2-black?logo=unity)
![HDRP](https://img.shields.io/badge/HDRP-17.3.0-blue)
![Platform](https://img.shields.io/badge/平台-Windows-lightgrey)
![Status](https://img.shields.io/badge/版本-v0.9.7_垂直切片-orange)

![中继器 A 的院子](docs/readme/hero.jpg)

## 这是什么

你是三人小队的队长（你 + 2 名 AI 队友），潜入一片工业废墟，切断 3 个中继器（relay），走到撤离点守住 60 秒，再冲向降落的撤离船。

每切断一个中继器，战场的规则就变一次；背后有一个读取小队状态的 AI Director，编排"紧张 → 高潮 → 喘息"的节奏。游戏只做两件事，并且把它们做深：

- **战局会变形**：Director 和中继器是同一个系统——中继器既是 Director 的输入，也是它的输出。
- **小队取舍**：读条要人掩护、扶人要停火、补给有限、分兵有风险，每分钟至少有一个有代价的选择。

这是一个垂直切片：一张地图、一个任务、一局十分钟上下。不做联网、局外成长、多关卡。

## 一局怎么打

1. **潜行开场**：出生点到 A 区之间是还没察觉你的巡逻圈。第一枪打响之前，Director 不参与。
2. **中继器 A**（固定第一个）：按住 E 读条。第一次读条会拉响警报，3 秒后一波敌人赶到——"现在读"还是"先清场"是真的要选。
3. **中继器 B、C**（任意顺序）：先切哪个，后面的仗就不一样。
4. **撤离防守**：走到信标，守 60 秒，三个入口轮流来敌。
5. **登船**：撤离船落地后只有 20 秒窗口。倒地的队友在 30 米外——回去扶，还是丢下？

| 中继器 | 切断之后 |
|---|---|
| A 中区 | **警戒**：全图的巡逻变成搜索，无人机数量上限提高 |
| B 东区 | **断电**：全图的灯灭掉，只剩应急灯和撤离信标。开着手电敌人老远就看得见你，关了可以摸黑暗杀 |
| C 北区 | 守在这里的精英「破城者」退场——抢着切，还是先杀了它拿战利品？ |

## 画面

| | |
|:-:|:-:|
| ![精英战](docs/readme/boss.jpg) | ![指令轮盘](docs/readme/squad_wheel.jpg) |
| 精英「破城者」开炮时背后的散热口会暴露 | 按住 Q 的小队指令轮盘 |
| ![登船](docs/readme/exfil.jpg) | ![地图俯瞰](docs/readme/overview.jpg) |
| 撤离船落地，20 秒登船窗口 | 地图俯瞰，光柱标出中继器的位置 |

## 玩法要点

- **AI Director**：算一个压力值，在"铺垫 / 高潮 / 喘息"三个状态之间切换，用散兵预算和遭遇卡安排敌人，来之前有预兆。它只调预算和节奏，不直接扣血、不凭空把敌人传送到你脸上。
- **两名 AI 队友**（突击位、支援位）：五条指令——跟随、保护、坚守、集火、协助（帮你读条，读得更快，但协助的人不能开火）。队友会倒地，要你按住 E 扶起来；你倒了他们也会来扶你。
- **近战**：F 猛击；狗扑过来的瞬间猛击是弹反；被打翻、瘫痪或者还没察觉的敌人可以处决，处决补子弹。
- **道具**：EMP 手雷（瘫痪机器）、瞬移信标（扔出去，人过去）、治疗针、手电。
- **空投**：每切断一个中继器投下一个箱子，里面是强力武器（重机枪、磁轨炮）。
- **最后一颗子弹**：精英的血量掉到斩杀线时，你的枪锁住只剩一发。打中它停机，打空任务失败。
- **结算评级** S / A / B / C：看带回几名队友、自己倒过几次、用时、有没有击杀精英。

## 敌人

| | | |
|:-:|:-:|:-:|
| ![狗](docs/readme/enemy_dog.jpg) | ![枪兵](docs/readme/enemy_gunner.jpg) | ![精英](docs/readme/enemy_elite.jpg) |
| **狗**：成群贴上来扑咬 | **枪兵**：隔着十几米点射 | **精英「破城者」**：迫击炮、冲撞、机炮；护甲很厚，要绕到背后打散热口 |

还有**无人机**：亮红灯预警之后俯冲射击，不走地面。

画风是有意的反差：卡通的敌人 + 写实的废土。

## 操作

| 按键 | 作用 |
|---|---|
| `W` `A` `S` `D` | 移动 |
| `Shift` / `Ctrl` / `空格` | 冲刺 / 蹲下 / 跳 |
| 鼠标左键 / 右键 | 开火 / 开镜 |
| `R` | 换弹（结算界面上是重开一局） |
| `1` / `2` `3` `4` | 步枪 / 空投拿到的强力武器 |
| `F` | 猛击、弹反、处决 |
| `E` | 按住：切断中继器、扶起队友、登船；按一下：开补给箱 |
| `G` / `T` / `H` / `L` | EMP 手雷 / 瞬移信标 / 治疗针 / 手电 |
| 按住 `Q` | 小队指令轮盘 |
| `Z` / `X` / `C` / `V` / `B` | 直接下令：跟随 / 坚守 / 集火 / 保护 / 协助 |
| `[` / `]` / `\` | 鼠标灵敏度：降低 / 提高 / 复位 |
| `Esc` | 释放鼠标（点一下窗口重新锁定） |
| `F5` / `F12` | 重开一局 / 截图 |

## 运行

目前没有打包好的下载，需要用 Unity 打开工程。

需要：Windows、[Unity 6000.3.5f2](https://unity.com/releases/editor/archive)（用 Unity Hub 安装）、[Git LFS](https://git-lfs.com/)（**先装再克隆**，否则模型和贴图拿到的只是指针文件）。

```bash
git lfs install
git clone -b m3-art-pipeline https://github.com/wuliody31/FPS_gan.git
```

用 Unity Hub 打开克隆下来的目录（第一次导入要等一会儿），打开场景 `Assets/Scenes/Bootstrap.unity`，点 Play。

最新的内容（美术换装、加密过的地图）在 `m3-art-pipeline` 分支上，所以上面克隆的是它；见下面的"分支与版本"。

## 工程是怎么搭的

整个工程是作者指挥 AI 编程助手（Claude Code）一步一步做出来的，每个里程碑由作者亲手试玩之后才算验收。协作规则写在 [`CLAUDE.md`](CLAUDE.md)，做的过程中跑过哪些命令记录在 [`SOP_TRACE.md`](https://github.com/wuliody31/FPS_gan/blob/m3-art-pipeline/SOP_TRACE.md)。

- **三层分工**：逻辑全是 C# 代码；功能性的摆放（中继器、刷怪点、掩体、巡逻路线、灯）是数据；美术构图留给人在编辑器里手摆。
- **场景是生成的**：`Bootstrap.unity` 里只有一个 `SceneBuilder`，照 `LevelConfig.asset` 生成整张地图并烘导航网格。改关卡 = 改数据，再重建。
- **数值不写在代码里**：玩家、敌人、队友、Director 的所有数值都在 `CombatConfig.asset`，游戏运行中改了立刻生效。
- **美术是脚本做的，预算为零**：建筑、载具、角色、枪都由一个 Blender 脚本生成；材质、小道具和夜空用 Poly Haven 的 CC0 素材。重跑一遍，结果一样。
- **逻辑和外观分开**：每个角色是"不缩放的逻辑体 + 看得见的外观"，换模型不动碰撞体和玩法。
- **自己能验证自己**：游戏内自检（约 100 项检查，每项都写了期望值）和一个按"普通玩家"水平校准的自动试玩 bot。打包后的程序用 `-selftest` / `-autoplay` 命令行参数就能跑。

性能：开发机是 AMD Radeon 780M 核显。v0.9.7 的打包版在 1080p 下由 bot 打一局，帧率中位数 100–106、最低 82–84（垂直同步上限 120）。

### 现在的状态

- 规模：一张地图，632 个障碍物（建筑、集装箱、掩体……），45 个巡逻的敌人（狗 22、枪兵 13、无人机 9、精英 1），Director 另外按节奏补人。
- `m3-art-pipeline` 上的版本（v0.9.5 – v0.9.7）还在等试玩验收，数值可能再调。
- 音效是代码合成的占位，HUD 是占位界面，还没有音乐。
- 绘制调用超出了自己定的预算（地图加密之后场景很满），帧率目前还在预算内。

## 分支与版本

| 分支 / 标签 | 内容 |
|---|---|
| `main` | 上一次试玩验收过的版本（v0.9.4，灰盒画面） |
| `m3-art-pipeline` | 进行中：美术流水线、换装、地图加密（v0.9.7），等试玩确认后合并 |
| 标签 `m1-accepted` / `m1.5-accepted` / `m2-accepted` | 各个里程碑验收时的状态 |

## 文档

- [`SPEC.md`](SPEC.md) —— 完整的设计文档和变更记录
- [`立项卡.md`](%E7%AB%8B%E9%A1%B9%E5%8D%A1.md) —— 立项时定下的范围和"明确不做"
- [`HANDOFF.md`](HANDOFF.md) —— 当前进度和待办
- [`CLAUDE.md`](CLAUDE.md) —— 工程规范：目录结构、场景怎么生成、怎么验证
- [`ART.md`](https://github.com/wuliody31/FPS_gan/blob/m3-art-pipeline/ART.md) / [`ART_BIBLE.md`](https://github.com/wuliody31/FPS_gan/blob/m3-art-pipeline/ART_BIBLE.md) —— 美术接入规范和画面标准（在 `m3-art-pipeline` 分支上）

## 素材与许可

- 扫描的小道具、材质和夜空（HDRI）来自 [Poly Haven](https://polyhaven.com/)（CC0），逐项记录在 [`Assets/Art/LICENSES.md`](https://github.com/wuliody31/FPS_gan/blob/m3-art-pipeline/Assets/Art/LICENSES.md)。
- 其余模型和贴图由仓库里的脚本生成；音效由代码合成。
- `Assets/OutdoorsScene.unity`、`Assets/TutorialInfo/` 等是 Unity HDRP 模板自带的文件。
- 本仓库的代码暂未附带开源许可证。
