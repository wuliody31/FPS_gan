# HANDOFF — 断点续作记录

> **用户输入"继续"时：先读完本文件，然后从 §3"下一步"里第一条没打勾的做起，不要重新讨论已定的设计，不要向用户复述本文件。**
> 每到一个检查点（编译通过 / 场景重建 / 自检全绿 / bot 跑完 / 提交）就更新 §0 和 §3 并提交。
> 配套文件：`CLAUDE.md`（铁律、场景生成流程、反馈闭环、工具链用法）、`SPEC.md`（设计，当前 v0.9.7；v0.6 起各版都待确认；灯光重做记在 v0.9.6 的变更记录里）、`立项卡.md`。
> **接手先看 §0 和 §0c**（美术换装做到哪了、量过的数、审查第 2 轮的结论），然后是 §3 第 29 条（下一步的候选清单，头三条等用户拍板）和第 31 条（2026-11-26 的调用轨迹 / 文档核对 / 交付包，哪些做了、哪些他没再要）。§0a / §0b 是 2026-11-20、11-19 两次断掉的会话的交接，留档；§3 第 25–27 条是美术管线到 v0.9.6 的总账。

## 0. 现状（最后更新：2026-12-02——用户要"把这个游戏推到我的 GitHub 上"、"把这个主页优化的好一些"：仓库推上去了、加了 README，见下表"远端仓库""仓库主页"两行；他还问过能不能换成 UE5 / Godot，我给的估计是重写而不是转换、建议不换，他没有再提。以下是 2026-11-26 上午写的，仍然成立——**v0.9.7 之后游戏本身没有再动。** 11-25 傍晚他要"把制作游戏的调用轨迹和所有调用文件都整理出来，复现成一套SOP"，做到一半（轨迹 + 辅助脚本入库，`7c452a5`）连接断了；11-26 他把范围收成两件事——"1检查handoff和spec，claude等文件是否更新，2然后把制作游戏的调用轨迹和所有调用文件和游戏本体都整理出来整合成zip给我"——**这两件做完了**（§3 第 31 条），SOP 文档本身和重放验证他没再要。**没有进行到一半的活；等用户试玩 v0.9.7。** 接下来的候选还是 §3 第 29 条（画风那一条他定了；性能的账越欠越多）。）

| 项 | 值 |
|---|---|
| 当前分支 | `m3-art-pipeline`（从标签 `m2-accepted` 切出，没有合并） |
| 远端仓库 | `origin` = https://github.com/wuliody31/FPS_gan （**公开**；用户 2026-12-02 建的，当天推上去 6 个分支、3 个标签、LFS 约 735 MB，推完逐个对过提交号）。本机的凭据管理器里有两个 GitHub 账号，这个仓库靠本地配置 `credential.https://github.com.username = wuliody31` 选账号——**地址里不要带用户名**（LFS 的推送前检查会被拒）。直连 github.com 时断时续：推不动就在命令前加 `HTTPS_PROXY=http://127.0.0.1:7897 HTTP_PROXY=http://127.0.0.1:7897`（本机的本地代理，开着才有；只对那一条命令生效，没有写进配置） |
| 仓库主页 | `README.md` + `docs/readme/` 的 8 张配图（2026-12-02，`1ee02ac`）。**`main` 和 `m3-art-pipeline` 上各有一份、内容一样**（GitHub 主页显示的是默认分支 `main` 的那份）：改 README 要两边都改——在 m3 上提交，再用 `git merge-tree --write-tree --merge-base=<提交>^ main <提交>` + `git commit-tree` + `git update-ref` 放到 main 上，不用切分支（切分支会让 Unity 重新导入）。里面的版本号、规模、帧率出了新版本要跟着改；配图是从 `ArtReview/2026-11-25_v097/` 和 `Build/Screenshots/` 里挑的 |
| HEAD | 本次提交（2026-12-02：记下远端仓库和 README；**游戏本身没动**）。前面：`1ee02ac` README + 配图、`c9fca26`（2026-11-26：文档核对、`trace_calls.py` 的展开、打包脚本 `pack_zip.py`）、`7c452a5` 调用轨迹 `SOP_TRACE.md` + 辅助脚本搬进 `AgentScripts/sh/`、`d0ceb07` v0.9.7（第四遍布局、建筑挂件、敌人 45、boss 加强、枪模惯性、灵敏度可调）、`4774553` 第三遍布局 + 文档 + 审查第 2 轮、`cd6ea50` 精英机甲 + 主角的手、`11d477f` 枪兵持枪 / 士兵队友 / 第二遍建筑 / 修开镜、`761dbd9` 狗和枪兵照参考图 + 脉冲卡宾枪、`5a6ab35` 第一遍建筑 + 敌人 25 → 35（标题写的"33"是数错了）+ 预算提一档、`f448d85` 全图换装、`7ef5215` A 区样板角、`8ef960f` 灯光重做、`f0c6e63` 外观接口收尾（= v0.9.5） |
| 工作区 | 干净，除了 `ProjectSettings/UnityConnectSettings.asset`（`m_Enabled` 0 → 1）：**不是我改的，没提交**，多半是编辑器自己动的——问用户要不要 |
| 场景 | `Assets/Scenes/Bootstrap.unity` 2026-11-25 晚重建：障碍物 632（没有灰盒）、巡逻的敌人 45（狗 22 / 枪兵 13 / 无人机 9 / 精英 1）、`ArtSet.asset` 114 行（全是 `ArtKit.Build` 写的） |
| 能不能编译 / Play | 能：编译 0 错；`VerifyScene` missingScripts=0；`CheckArt` 0 error；`CheckArtCoverage` greybox=0；`CheckLayout` 154 个功能点全在 NavMesh 上、走得到；打包后的整套自检：102 行跑完（多的一行是灵敏度的探针）、0 异常；bot 见 §0c"验证" |
| 稳定版本 | 标签 `m2-accepted` = v0.9.4（`e60acf1`）；`main` = 它 + 一个只加 README 和配图的提交（`3bc656e`，游戏文件没动，不是合并）。v0.9.5 – v0.9.7 用户都还没有确认过：他 2026-11-25 试玩过 v0.9.6（第三遍建筑之前的版本），说"手感还可以"，然后要了 v0.9.7 这一批 |
| 正在做 | 没有进行到一半的活。**等用户试玩 v0.9.7**：boss 和敌人数量是照他的话加的，数值是我定的（SPEC 变更记录 v0.9.7 有对照表）；枪模的惯性没有人试过 |
| Unity 编辑器 | **2026-12-02 下午没在运行**（进程表里没有 Unity.exe；这一天没有碰编辑器和 `Assets/`）。上一次看到它是开着的：2026-11-26 上午读的是 `selfTest=False autoPlay=False mute=False order=nearest only=all playing=True`——**用户自己在 Play Mode 里**，所以这一轮没有碰编辑器、没有改 `Assets/` 下的任何文件 |
| 交付包 | `C:/Users/Lenovo/FPS_gan_dist/FPS_gan_v0.9.7_<提交号>.zip`（约 1.1 GB；`python AgentScripts/pack_zip.py` 生成，里面的 `README.md` 写了内容和用法）。不进版本库；出了新版本重跑脚本就是新的一包 |
| 画质档 | Performant |

用户 2026-11-16 的两条指示：① 试玩反馈（狗伤害偏高、开镜和后坐力不明显、弹反来不及）→ 已改，用户答复"可以接受，保留改动"；② "继续做下一步" → 即 M2a，范围按 SPEC §13，没有另外约定。

## 0c. 美术换装（v0.9.6，2026-11-23 至 11-25）：做到哪了

**用户的指示（原话，按时间）**——之后的取舍都照这些：

| 时间 | 原话 | 落实 |
|---|---|---|
| 11-23 上午 | "工业废土，预算0，本机只保30，4解冻5允许"；"1同意2参考对3要4你下载吧5可以下载6机器人" | 方向、预算、方案 `ART_PLAN.md` |
| 11-23 14:05 | "怪物，队友人物，主角自身手部的建模全部改为3A级别，场景增多符合主题的系列建筑让整个游戏地图更丰富，怪物更多建筑更密集" | 第一遍建筑 + 敌人 25 → 35；角色模型 |
| 11-23 14:56（两张图） | "用这两张图片分别设计狗和枪兵怪物，修改主角武器建模，换为更好看的武器类型" | 狗 = 柴犬蛙，枪兵 = 黄色梨形怪，脉冲卡宾枪。**这一条把"6机器人"改掉了** |
| 11-23 16:35（枪兵那张图） | "把枪兵改成拿枪的这样建模，队友建模优化为人类士兵，地图建筑物增加" | 枪兵双手持枪、士兵队友、第二遍建筑 |
| 11-25（试玩后） | "开镜效果太差了，视野完全被遮挡，修改"；"boss建模彻底修改，为3A级别" | 开镜重做；精英 = 攻城机甲 |
| 11-25 | "HANDOFF.md SPEC.md、CLAUDE.md更新到实际结果位置，检查下一步还需要做什么优化，同时扩增地图建筑，丰富游戏场景" | `4774553`：三份文档、§3 第 29 条、第三遍建筑 |
| 11-25 晚（看完上面的汇报） | "1画风先就这样2增加环境建筑，加一些类似的asset美化建筑，增加怪物数量，提高boss难度，手感还可以可以再优化一些" | v0.9.7（§3 第 30 条）：画风入档；第四遍建筑 + 建筑挂件；敌人 35 → 45 + 预算；boss 加强；枪模惯性 + 开镜小修 |
| 11-25 晚（我干活的途中） | "灵敏度给出可修改的范围，供玩家选择" | v0.9.7（第 30h 条）：`[` `]` 调鼠标灵敏度，0.3–3.0 倍 |

两张参考图现在在 `ArtRef/`（不进版本库，带一份 README 写了来历）；原件在 `~/.claude/image-cache/297e82bb-…/1.jpeg`、`2.webp`。

**现在是什么样**（细目在 `SPEC.md` 变更记录 v0.9.6 和 §8）

- 环境：湿沥青地面、预制混凝土墙、带锈的集装箱；所有障碍物种类都有模型；A 区院子有手摆的装饰；全图零散的积水和油渍（`Dressing_GroundWear`，300 个贴花）、几条路的黄色中线（`Dressing_Map`）；围墙外的远景剪影（含五座冷却塔）。
- 灯光：月光 0.9 lux、没有补光、HDRI 夜空的环境光 + 雾；灯有灯具；应急灯琥珀色。固定曝光没动。
- 地图：障碍物 163 → 283 → 462 → 537 → **632**（`infill_layout.py` 四遍：26 + 24 + 23 + 24 组）。第四遍把间距从 5 / 6 m 收到 4 / 4.5 m、边界留 8 m，摆了水塔、门卫亭、管廊、垃圾箱、电缆盘、摞着的集装箱。**功能点的禁区和几条直线通道没放宽；再要更密只能动这两样。**
- 建筑的挂件：`gen_props.py dressing` 照布局生成的一个网格（`dressing_buildings.fbx`，310 件：卷帘门、落水管、配电箱、壁灯、空调、牌子、通风口、桥架、屋顶机组），`ArtKit.DressingBuildings` 接进去。不带碰撞、不超过 0.3 m 厚。
- 敌人：狗（柴犬蛙，刀 + 盾）、枪兵（黄色梨形怪，双手端冲锋枪）、无人机（四旋翼）、精英（两条腿的攻城机甲：撞角、转管炮、迫击炮、背后的散热口）。巡逻 45 只（v0.9.7）；精英 2400 血，冷却都缩了一截，一次多召一只狗。
- 队友：人类士兵，突击位橄榄绿 + 小背包，支援位沙色 + 大背包和白十字，青色识别灯。
- 第一人称：脉冲卡宾枪 + 戴手套的双手和小臂；开镜时枪只占正下方一窄条；v0.9.7 起枪有惯性（转视角落后、走路晃、落地下沉，`feel.view*`）。
- **还是灰盒的**：撤离信标、着陆台、防守入口的标记、EMP 拾取点、撤离船、精英掉的战利品箱、空投箱（发光的方块 / 盒子）。

**怎么重做 / 接着做**：流水线和规矩都写进 `CLAUDE.md` 了（"美术是怎么接进来的"、第一人称的枪的三条对位、`infill_layout.py`）。一句话：`gen_props.py`（Blender）→ `ArtKit.Build` → `BakeNav.Run` → `CheckArt` / `CheckLayout` / `VerifyScene` → `ArtShots` / `CharShots` → 打包 → 包内自检 → bot。

**量过的事实**（本机 780M，1080p，Performant 档；帧率是打包后的程序里 bot 打一局，每 5 s 采一次；上限 120 是垂直同步）

| 版本 | 帧率最低 | 中位数 |
|---|---|---|
| A 区样板角（`7ef5215`，障碍物 163，敌人 25） | 114 | 119 |
| 第一遍建筑 + 敌人 35（`5a6ab35`，障碍物 283） | 101（只留了第 3 局的最低值） | 115–118 |
| 第二遍建筑（`11d477f` / `cd6ea50`，障碍物 462） | 87–91 | 106–112 |
| 第三遍建筑（`4774553`，障碍物 537；5 局） | 83–86 | 101–113 |
| 第四遍建筑 + 挂件 + 敌人 45（v0.9.7，障碍物 632） | 82–84 | 100–106 |

- 绘制统计（编辑器 Game 视图、出生点的玩家相机、所有渲染通道合计；量法：`capture game_view` 之后跑 `DrawStats.Run`）：v0.9.6 是批次 3558 / 绘制调用 3604 / 一帧 856 万面；**v0.9.7 是批次 3991 / 绘制调用 4083 / 一帧 988 万面**（预算 < 1500）。
- 场景合计（v0.9.7）：2116 个渲染器、1244 万个三角面（最精细那一级）、17 盏灯（4 盏投影）、327 个贴花。v0.9.6 是 1871 / 1055 万 / 382。
- 面数大户（v0.9.7，LOD0 合计）：扫描的隔离墩 ×179 = 426 万（有 10 级 Mesh LOD）、军用木箱 + 箱盖 ×126 = 271 万（有 LOD）、塑料箱 ×29 = 63 万、油桶罐 ×29 = 58 万；**生成的模型没有 LOD**：狗 ×23 = 40 万、水箱 ×53 = 29 万、40 尺集装箱 ×24 = 22 万、枪兵 ×13 = 18 万。

**验证**

- 打包后的整套自检：每一批都跑了，都是 101 行、`[SELFTEST] DONE`、0 异常；`bodies` 一行的碰撞体和导航尺寸没变（信号灯从 1 个渲染器变成"灰盒 + 模型"2 个）。**没有逐行和 v0.9.5 的读数对过**，只看了行数、异常和 `bodies`。
- bot（包里跑，`Autoplay/build_v09x_n.log`）：

| 轮 | 版本 | 结果 |
|---|---|---|
| v096 | 第一遍建筑 + 敌人 35 | 0 胜 3 负：168 s / 188 s 倒在 relay B 之后；315 s 守住了 60 秒、倒在登船窗口里 |
| v097 | 第二遍建筑 | 0 胜 3 负：170 s 最后一颗子弹打空；234 s / 212 s 倒地无人救（都在 relay C 的精英战） |
| v098 | 第三遍建筑 | 1 胜 2 负：230 s 胜 S；158 s 最后一颗子弹打空；185 s 倒地无人救 |
| v099 | 同上（去掉重复的贴花、通信塔换装之后各 1 局） | 2 局都胜：243 s 胜 S、299 s 胜 S |
| v0971 / v0972 | **v0.9.7**（第四遍建筑、敌人 45、预算 [8,12,15,18] / 上限 30、精英 2400 血） | 先试的那一档（狂暴线 0.6）3 局全负（186 s / 240 s / 212 s，都是倒地无人救，精英血量没下过 58%）；拨回 0.5 之后 3 局 2 胜 1 负（331 s 胜 A、257 s 胜 S；155 s 那局打掉了精英、12 s 之后倒地无人救）。精英从启动到被打掉用了 33 – 125 s |

  加敌人之前（敌人 25、预算 [5,8,10,12]）只跑过 1 局：215 s 胜 S。v0.9.6（敌人 35、预算 [6,10,12,14]、上限 24——**这两个数也是 `5a6ab35` 改的，我在上一版的文档里漏了**）：前 6 局全负，第三遍建筑之后 5 局 3 胜。v0.9.7 是照用户"增加怪物数量，提高 boss 难度"加的，数值我定的，见上表最后一行。
- bot 的"最后一颗子弹"：2026-11-20 的 8 局 + v096 那 1 局是 9 次全中；v097 起 5 次里打空了 2 次（v097 第 1 局，离它 7 m；v098 第 1 局，16 m），另外 3 次打中。瞄准误差最多偏 0.5 m，打不偏 1.8 × 2.6 m 的身子，所以多半是被什么挡了，**没查清**。`Weapon.ShootLastBullet` 现在把那一发停在了什么上记进 `LastBullet.StoppedAt`，bot 的日志里是 `[LASTBULLET] missed (the shot stopped at: …)`。

**美术审查**

- 第 1 轮（11-23，A 区样板角）：不过；8 条必须改的处理了 7 条（`f448d85`），剩"墙外侧和集装箱上的标识"。
- **第 2 轮（11-25，全图 + 角色）：不过。** 构图 3 / 明暗 3 / 颜色 3 / 材质 2 / 统一感 2 / 密度与叙事 2 / 可读性 3 / 性能 2（要八项都 ≥ 4）。报告原文和处理情况在 `ArtReview/2026-11-25_map/review_round2.md`（`ArtReview/` 下的文字进版本库，图片不进）。它的话归结起来：A 区院子里已经像样，出了院子是"一张平地上摆盒子"；**卡通的狗和枪兵站在写实的夜景里是两个游戏，这件事要用户本人定**；角色都还是人偶 / 方块的完成度；性能超预算；很多光找不到灯、会穿墙。审查之后只改了两处小的（relay C 的通信塔换成了铁塔、补了两个机位），其余都进了 §3 第 29 条。
- 审查员（`.claude/agents/art-supervisor.md`）现在能直接当子代理类型用了。证据包：`ArtReview/2026-11-25_map/`（21 个机位 `m5_*`、角色近景 `char_*`、`metrics.txt`）；角色和开镜前后对比另有一份在 `ArtReview/2026-11-25_characters/`。

**对用户说过的实话（别在后面的汇报里说过头）**

- 这些模型是脚本生成的，没有雕刻细节、没有骨骼、没有动画；角色整个平移、腿不迈，换弹时手不动；生物没有毛。预算 0 + 不能登录任何账号，这条路的上限就在这儿。"3A 级别"没有做到，审查员的分数是 2–3 分。
- 开镜是用同样的枪位和视野在编辑器里截图确认的（`CharShots.Ads`），**没有真人在 Play 里试过**。新的按键手感都没试。
- "敌人 25 → 33"是数错的，实际 35。

**这几天踩的坑**（没写进 CLAUDE.md 的）

- **`Temp/` 是 Unity 的临时目录**：预览图、参考图、临时补丁脚本放在 `Temp/art/` 下，编辑器一关就可能没了。要留的证据拷到 `ArtReview/`。
- `infill_layout.py` 重跑时曾把自己上一次配的巡逻线（标签 `IF…`）当成"现有的"，于是每跑一遍第一遍的结果都变——已修（`routes()` 跳过 `IF` 开头的）。改完用 `git show HEAD:AgentScripts/Scaffold.cs` 里的 `Infill` 块逐行比过，前两遍一行没变。
- `ArtKit` 里已经有一个全图撒积水的 `Dressing_GroundWear`（300 个贴花，不避障碍物）。我又写了一个撒 110 个的，查贴花总数（492）才发现重了，删掉了自己那份。**加东西之前先 grep 有没有。**
- 第一人称的枪上，斜着正对玩家的发光小屏会把身后的灯整面反射成一块白（底色调到纯黑也压不住）——改成平躺在顶面上。
- 一个 fbx 里放几个物体时把它们摊开摆（`obj.location`），`ArtKit.Piece(child)` 拿一件的时候会把它归到原点；`Piece(null)` 拿整个模型。
- 生物的手指这类细东西，体素要比它的半径小一半以上（手用的 4.5 mm），不然重构之后糊成一团；颜色交界处要 `cut_along` 切开，不然是锯齿。
- `CharShots` 每种角色只拍场景里的第一只：队友拍到的是突击位，支援位没有场景内截图。
- 包内跑 bot 的进程有一次卡在退出上（见 CLAUDE.md）；`AgentScripts/sh/verify_all.sh` / `verify_one.sh`（当时在 `/tmp` 下）里带了"按命令行认出是自己起的再结束"的收尾。
- 用户贴的参考图在会话断掉之后要从 `~/.claude/image-cache/<会话 id>/` 找回（jsonl 里在 `attachment` 记录里，不在 `user` 消息里）。

## 0a. 2026-11-20 16:06 断掉的那次会话的交接（美术管线第 3 步，做到一半）

### 0a.0 后续：2026-11-20 17:30–17:57 接着做到哪了（下面 0a.1–0a.5 是 17:25 的状态，和这里冲突的以这里为准）

用户说"继续尝试"，我照 §3 第 25-3 条从 a 做到 g；17:57 用户说"保存，暂停"，停在这里并提交了存档。

做了的：

- `SquadMate`：`CenterHeight = 0.81`；`agent.radius` / `height` / `baseOffset` 显式写成 0.325 / 1.8 / 0.81；`State` 改成带 setter 的属性，状态一变就 `visual.Play(状态名)`；`Lie` 在美术带了 `Downed` 动画时不放倒根。
- `DogAI`：`CenterHeight = 0.25`；agent 写成 0.55 / 1.0 / 0.25；头灯走 `VisualRig`；`SetState` 里调 `Play`；死亡时有 `Dead` 动画就不侧翻。`DroneAI`（眼灯）、`GunnerAI`（面罩）同样处理。`EliteAI`：`State` / `Action` 改成带 setter 的属性，姿态 = 动作名（正在做动作时）或状态名；眼灯、散热口走 `VisualRig`。
- `RelayObjective`（顶灯、光柱）、`Weapon`（枪身微光、枪管挂点）走 `VisualRig`。`CombatFeedback.OnHit`：闪的是登记成 `body` 的 renderer（狗、无人机、队友登记了；枪兵和精英没登记，和 v0.9.4 一样不闪）；没有 rig 的目标照旧找根上的 Renderer。
- `VisualRig` 加了 `Renderers(序号)` 和 `Has(状态名)`。
- `SceneBuilder.CreateDog` / `CreateDrone`：不缩放的根 + 碰撞体（狗：胶囊半径 0.55、高 1.1，就是一个球；无人机：球，半径 0.55）+ `Visual`；`DronePart` 删掉了。
- `AssetRefs.ArtSetPath`（`Assets/Data/ArtSet.asset`）；`BakeNav` 发现没有这张表就建一张空的，交给 `SetArt`，返回值多了 `artEntries=`。
- 自检 `bodies` 那一行：多量了 NavMeshAgent 的三个数（乘过根的缩放）和每个 rig 登记的信号灯各有几个 renderer，加了无人机、relay、枪模；期望文字改成了实测的基线。

验收物：

- 编译 0 错 0 警告（17:43）。
- `BakeNav.Run`：`gen=True children=20 navVerts=3674 navTris=1620 look=attached artEntries=0`。`VerifyScene`：missingScripts=0，`VisualRig=35`（13 狗 + 6 无人机 + 8 枪兵 + 2 精英 + 2 队友 + 3 relay + 枪模）。`CheckLayout`：offMesh=0、unreachable=0、`navMeshVertsOnOtherObstacles=0`。新的 `NavMesh.asset` 和原来一样大（119932 字节），但有 2115 个字节不同，没有查是哪里不同。
- `bodies`（重建后单跑）：每一项都和 0a.3 的基线一样，根的缩放全是 1。信号灯：狗 `head:1,body:1`、无人机 `eye:1,body:1`、枪兵 `head:1`、精英 `eye:1,vent:1`、队友 `body:1`、relay `lamp:1,beam:1`、枪模 `body:9`。
- 整套自检：101 行，DONE，0 error 0 warn。和 v0.9.4 那遍逐行比（`/tmp/b.txt` 对 `/tmp/n.txt`，临时文件会丢）：同样的 100 个探针、同样的顺序，25 行读数不同——毫秒 / 厘米级的读数和随机抽到的卡，我逐行看过，都在各自的期望范围里。

没弄清的一件：**`drone B` 的 `minAltitude` 以前两遍（编辑器、包）都是 4.3 m，这次是 4.0 m**（期望 ≥ 4.0，没有超）。探针量的是无人机根的 y，根的位置没变；我正要查它是不是随机的（轨道方向是随机的）时停下的。接手先单跑几遍 `DevSwitch.Only '["drone"]'`，看它是不是每次都是 4.0。

要知道的两点：① `NavMeshAgent` 的半径和高度"会被根的缩放乘一遍"是按 Unity 的行为推的（`baseOffset` 是实测的），没有单独量；② **这个存档没有打过包**。

没做的：§3 第 25-3 条的 h（`CheckArt.cs`）、i（`ART.md`）、j（打包跑自检、SPEC v0.9.5、CLAUDE.md）。

这一节是 2026-11-20 17:25 整理的。材料：`CLAUDE.md`、`Assets/Scripts/` 和 `AgentScripts/` 的目录、`~/.claude/projects/C--Users-Lenovo-FPS-gan/` 下最近两份会话记录各自的最后 20 条消息，逐项和工作区的 `git diff`、编辑器现在的编译结果对过。**这次存档只改了本文件**：编译错误没有修（修它要先定一个数，见 0a.4），编辑器和开关也没碰。

- `3a95eaa8-c1c1-46f3-8104-59aabeb0290c.jsonl`（今天做 v0.9.3 / v0.9.4 和美术管线的那次会话）：最后 20 条是 16:03–16:06，全是第 25-3 条的代码改动，最后一条是 `API Error: API returned an empty or malformed response (HTTP 200)`。多半是上下文又耗尽了（这个报错的含义记在 §5；当时用了多少没法核实）。改到一半就断了：**没编译、没重建场景、没写文档、没提交**。
- `a74fa999-a272-4c73-8fc4-b8c1bcf4d448.jsonl`（2026-11-19 上午做 v0.10 的旧会话）：最后 20 条里没有任何工作。是 11-19 12:31–12:41 那几次"写交接 / 停止画面工作"（已记在 §0b.1），加上用户今天 16:13–16:14 回到这个旧会话又发的两次写交接的要求（"请把当前会话的所有关键内容整理成一份交接文档……写完后只回复文件路径。"、"唯一任务：写 HANDOFF.md 交接文档。"），都没有得到回应。

### 0a.1 已完成的工作

已提交（细节在 §3 第 25-0 / 25-1 / 25-2 条，这里不重复）：`757a680` 场景文件变回文本、NavMesh 数据另存成资产、美术和音频走 Git LFS；`4481442` 冒烟包——包里整套自检 100 行和编辑器里一致，bot 在包里 1080p 打完一局。

没提交、留在工作区的（都属于第 25-3 条）：

- `Assets/Scripts/Dev/DevSelfTest.cs`：新探针 `bodies`（`LogBodies`；跟着 `spawn` 一起跑，也可以 `DevSwitch.Only '["bodies"]'` 单跑）。打印每种角色的根离 NavMesh 多高、所有碰撞体合起来的包围盒、碰撞体个数、根的缩放。**只有这一份编译过、跑过**（15:58），量到的 v0.9.4 灰盒基线在 0a.3。
- `Assets/Scripts/Core/VisualRig.cs`（新；同一个文件里还有静态类 `VisualIds`）：外观接口。按 id 登记信号灯（`signals`）和挂点（`sockets`），可选一个 `Animator`。玩法代码用 `VisualRig.Of(this)` 拿到它（物体上没有就补一个空的，所有调用变成空操作，不用判空），`Index(id)` 取一次序号，之后是 `Set(序号, 发光颜色)` / `Show(序号, 开关)` / `Find(挂点 id)` / `Play(状态名)` / `SetBool` / `SetFloat`。`CreateArtRoot` / `AddSignal` / `AddSocket` / `MarkGreybox` 只在编辑器里有，给 `SceneBuilder` 搭灰盒用。
- `Assets/Scripts/Core/ArtSet.cs`（新）：美术替换表（ScriptableObject，菜单 `FPSGan/Art Set`）。一项 = `key` + `prefab` + `nominalSize` + `fit`（`Exact` / `Stretch`）+ `keepGreybox`。`Find(key)` 给角色和机关用，`FindObstacle(种类, 标签, 尺寸)` 给障碍物用，`Required(key)` 列出每种角色的美术 prefab 必须带的信号灯。
- `Assets/Scripts/Core/SceneBuilder.cs`（+149 / −34 行）：
  - `art` 字段和 `SetArt`；`ApplyArt(rig, key)`（角色 / 机关）和 `ApplyObstacleArt(go, 障碍物)`。
  - `Box` 改成调新的 `Solid`：根物体不缩放，上面只有 `BoxCollider`（尺寸 = size），看得见的方块是子物体 `Greybox`。坡道也改用 `Solid`（坡道先不接美术）。补给箱的根跟着不缩放了，盖子的局部坐标换算成了米。
  - relay：根上挂 `VisualRig`，顶灯 `lamp`、光柱 `beam` 登记成信号灯，`Visual` 的原点在地面，`ApplyArt(rig, "relay")`。
  - 玩家的枪模：`ViewModel` 上挂 `VisualRig`，整把枪是信号灯 `body`，`barrel` / `muzzle` 是挂点，`ApplyArt(viewRig, "viewmodel")`。
  - 队友（`BuildMate`）：根不再是缩放过的胶囊，改成空物体 + `CapsuleCollider`（半径 0.325、高 1.8），胶囊方块挪到 `Visual` 下；key 是 `mate.assault` / `mate.support`；手电的局部坐标换算成米 (0, 0.495, 0.39)。**3 个编译错误都在这一段。**
  - 枪兵（`CreateGunner`）：身体 / 头 / 枪三个方块挪到 `Visual` 下，头登记成信号灯 `head`。
  - 精英（`CreateElite`）：机身的 `BoxCollider` 放在根上；散热口的命中体是单独的子物体 `Vent`（`BoxCollider` + `EliteVent`）；看得见的四个方块（`Body` / `Cannon` / `Eye` / `VentPlate`）在 `Visual` 下，`eye`、`vent` 登记成信号灯。

### 0a.2 关键技术决策和理由

1. **逻辑根和外观分开。** 逻辑根不缩放，上面是碰撞体、NavMeshAgent、AI；看得见的东西全在子物体 `Visual`（`VisualRig.artRoot`）下面。理由：v0.9.4 里队友、狗、无人机和所有障碍物的根本身就是一个被缩放的方块，美术模型挂上去会被压扁，藏掉方块又会把碰撞一起藏掉。
2. **`Visual` 的约定**：原点在脚下（地面），+Z 朝前，1 单位 = 1 米，不缩放；飞行单位的原点在机身中心。
3. **玩法代码只认 id，不认方块的名字。** id 集中在 `VisualIds`：信号灯 `head`（狗的头灯、枪兵的面罩）/ `eye`（无人机、精英）/ `vent`（精英的散热口）/ `lamp`、`beam`（relay）/ `body`（枪模），挂点 `barrel` / `muzzle`。理由：现在 AI 脚本是 `transform.Find("Head")` 再直接改发光，每换一个模型都要改 AI 代码。
4. **灰盒和美术一起受信号驱动，玩法代码不用知道现在显示的是哪一个。** 美术 prefab 的根上也挂一个 `VisualRig`（`isArt = true`），信号灯、挂点、Animator 由用户在 Inspector 里填；逻辑根上的 rig 在 `Awake` 里找到它，把两边同 id 的 renderer 合在一起改，并把灰盒的 renderer 关掉。灰盒不删；`keepGreybox` 让两者同时显示，用来对位置。
5. **动画是可选的，状态名 = 玩法代码里的枚举名。** `Play("Windup")` 这类调用在没有 Animator、或者 Animator 里没有这个状态时返回 false，调用方这时自己做占位表现（比如死亡时把灰盒放倒）。理由：敌人可以先换成不带动画的刚性模型，不用等动画。
6. **换什么由一张表（`ArtSet`）决定，用户在 Inspector 里填，重建场景不丢。** 这是铁律 1 的落实：agent 不碰 prefab，用户也不用往 `Generated` 下面手摆。表是空的、或者某一项没填，那一样就还是灰盒，所以可以一样一样换。key 的写法：`dog` / `drone` / `gunner` / `elite` / `mate.assault` / `mate.support` / `relay` / `viewmodel`；`obstacle.<ObstacleKind 的名字>`；`obstacle.<种类>:<LevelConfig 里的 label>`（单独一个障碍物，比按种类的优先）。
7. **读招信号不能丢。** `ArtSet.Required(key)` 规定了必需的信号灯：狗 `head`、无人机 `eye`、枪兵 `head`、精英 `eye` + `vent`、relay `lamp` + `beam`、枪模 `body`。prefab 缺 `VisualRig`、没勾 `isArt`、或者缺任何一个必需的灯，`ApplyArt` 就不用它，打一条警告，继续用灰盒。
8. **命中体不跟着外观走。** 碰撞体留在逻辑根（或它的直接子物体）上，尺寸和 v0.9.4 一样。精英的散热口因此拆成了两个东西：命中体 `Vent`（名字没变，`EliteVent` 挂在上面，bot 也按这个名字找它）和看得见的 `VentPlate`。
9. **障碍物的美术 prefab 自己不许带碰撞体。** 它实例化在 `Generated` 下面，带了就会被烘进 NavMesh、挡子弹，`LevelConfig` 里的布局和实际的碰撞就对不上了。尺寸对不上时：`Exact` 只用在每边差 5 cm 以内的障碍物上，`Stretch` 把 prefab 拉伸到障碍物的尺寸（墙这类长度不一的先用它顶着）。
10. **用一行自检守住"换外观不改玩法"。** `bodies` 探针量的是命中判定、扑咬距离、导航避让用的那些数；改之前先量了基线，改之后必须一样。
11. 这一步在代码注释里叫 **v0.9.5**（SPEC 里还没有这一条）。

### 0a.3 进行中的任务：停在哪里

第 25-3 条。那次会话给这一步立的范围：角色改成"不缩放的逻辑根 + 碰撞体 + `Visual` 子物体"；AI 脚本不再按名字找方块；障碍物改成"不缩放的根 + 碰撞 + `Greybox` 子物体"；`ArtSet` 按种类 / 标签换外观 prefab、可以隐藏灰盒；`ART.md`（尺寸表、接口、信号规范、目录约定）；整套自检的行为不变；提交。

`bodies` 的基线（15:58 量的，v0.9.4 的场景和代码；单位米）：

| 角色 | 根离 NavMesh | 碰撞体合起来的包围盒 | 包围盒底离 NavMesh | 碰撞体个数 | 根的缩放 |
|---|---|---|---|---|---|
| 狗 | 0.25 | 1.10 × 1.10 × 1.10 | −0.30 | 1 | (0.60, 0.50, 1.10) |
| 枪兵 | 0.00 | 0.70 × 1.80 × 0.70 | 0.00 | 1 | 1 |
| 精英 | 0.00 | 1.80 × 2.60 × 1.65 | 0.00 | 2 | 1 |
| 突击位 / 支援位 | 0.81 | 0.65 × 1.80 × 0.65 | −0.09 | 1 | (0.65, 0.90, 0.65) |
| 玩家 | 0.05 | 0.70 × 1.80 × 0.70 | 记录里这一段被截断了 | | |

做了的和没做的（"没有"的几项都用 grep 核对过）：

| 部分 | 状态 |
|---|---|
| `VisualRig` / `VisualIds` / `ArtSet` | 写完了，没编译过 |
| `SceneBuilder`：障碍物、relay、枪模、队友、枪兵、精英 | 改了，没编译过、没跑过 |
| `SceneBuilder`：狗（`CreateDog`）、无人机（`CreateDrone`） | **没改**：根还是缩放过的方块，没有 `VisualRig` |
| `Squad.SquadMate.CenterHeight` | **不存在**，3 个编译错误都是它。`SquadMate.cs` 第 129 行还是 `agent.baseOffset = 0.9f` |
| 玩法脚本改走 `VisualRig` | **一个都没改**，还在按名字找：`DogAI`（`Find("Head")`）、`DroneAI`（`Find("Eye")`）、`GunnerAI`（`Find("Head")`）、`EliteAI`（`Find("Eye")` / `Find("Vent")`）、`RelayObjective`（`Find("Lamp")` / `Find("Beam")`）、`Weapon`（`viewModel.Find("Barrel")`） |
| `AssetRefs.ArtSetPath`、`ArtSet.asset`、`BakeNav` 里调 `SetArt` | 都没有（`ArtSetPath` 只出现在注释里） |
| `AgentScripts/CheckArt.cs`、`ART.md` | 都没有（代码注释和那条警告里已经提到它们） |
| 重建场景、`VerifyScene`、`CheckLayout`、自检、打包 | 都没做 |
| SPEC 的 v0.9.5、CLAUDE.md | 没写 |

### 0a.4 下一步

按顺序的清单在 §3 第 25-3 条（a–j），从第一条没打勾的做起。先知道三件事：

- **第一步是恢复编译**：在 `SquadMate` 里加 `CenterHeight`。我建议 0.81，不是 0.9。基线里队友的根离 NavMesh 是 0.81，正好是代码里写的 0.9 乘根的 y 缩放 0.9（狗是 0.5 × 0.5 = 0.25）——我由此推断 `NavMeshAgent.baseOffset` 被根的缩放乘了一遍，没有单独做实验确认。根不缩放之后想让 `bodies` 那一行不变，就得写 0.81。
- **用户急着在编辑器里试玩的话**：`git stash -u` 就回到 `4481442`（能编译、能玩），接着做的时候 `git stash pop`。我没有这么做，这次只写了文档。
- 25-3 做完是 25-4（断电光照方案 + 性能样板），然后**停下来等用户**定风格、模型和动画从哪来、A 区样板。

### 0a.5 坑

1. **`SceneBuilder` 和玩法脚本要一起改完，再重建场景。** 枪兵的 `Head`、精英的 `Eye` 已经挪到 `Visual` 下面了，而 `transform.Find("Head")` 只找直接子物体：现在重建场景的话，面罩和眼灯的发光会不报错地失效；`EliteAI` 的 `Find("Vent")` 找到的是没有 renderer 的命中体，散热口也不亮了——那是"打这里"的信号。relay 的 `Lamp` / `Beam` 和枪模的 `Barrel` 没挪位置，暂时还找得到。
2. **根的缩放一去掉，被它悄悄乘过的数都会变。** 实测到的是 `baseOffset`（见 0a.4）；`NavMeshAgent` 的半径和高度我推断也一样（队友和狗的代码里都没有显式设，枪兵和精英设了），没量过——改的时候显式写出来，再用 `bodies` 和整套自检对。挂在根下面、按缩放后的局部坐标写的子物体也要换算（队友的手电、补给箱的盖子已经换算了；运行时挂上去的东西没查）。狗最麻烦：根缩放 (0.6, 0.5, 1.1) 下实测的碰撞包围盒是边长 1.1 m 的立方体（胶囊被缩放成了一个球），中心离地只有 0.25 m——`DogAI` 第 132 行的注释以为是 0.5 m。
3. **`bodies` 探针里的期望文字是量之前写的，和实测对不上**：写的是狗 0.42、精英包围盒 1.70 深、队友 0.82，实测是 0.25、1.65、0.81。以实测为准，把期望文字改掉。
4. 整套自检多了 `bodies` 这一行，现在是 **101 行**（CLAUDE.md 和 `selftest.sh` 的说明里还是 100）。
5. `DevSwitch.Only` 还是 `bodies`，没改回空（CLAUDE.md："用完改回 `'[""]'`"）。
6. **打中闪白是按目标根上的 `Renderer` 找的**（`CombatFeedback.OnHit`）。根变成空物体之后就闪不了：狗和无人机改完会丢掉这个反馈，要改成走 `VisualRig`。枪兵和精英的根本来就是空物体，v0.9.4 里它们有没有闪白我没核对。
7. **死亡 / 倒地现在是把整个根放倒**（`DogAI` 第 732 行、`SquadMate` 第 719 行），碰撞体跟着倒。这一步只加 `rig.Play(...)` 的入口，返回 false 时照旧放倒根；别顺手改成"只放倒 `Visual`"，那会改变倒地队友的命中体，自检的期望值是按现在的写的。
8. **加了 `CenterHeight`、还没重建场景的中间状态不要交给用户**：场景里的队友还是缩放过的根，按 0a.4 的推断，`baseOffset` 改成 0.81 之后会再被乘一次 0.9，人会往地里陷 8 cm。§3 第 25-3 条的 b–f 连着做完再停。
9. 16:04 又撞了一次"一条 Bash 命令太长被截断，一个文件都没写出来"（CLAUDE.md 里写过）：一个 python heredoc 塞了 6 处替换。之后改用 Edit 工具一处一处改，6 处都落下去了。

## 0b. 更早的一次交接：2026-11-19 上午那次会话的最后一段（2026-11-19 10:41–12:41，v0.10）

这一节是 2026-11-19 12:50 整理的：材料是上一次会话记录（`~/.claude/projects/C--Users-Lenovo-FPS-gan/a74fa999-a272-4c73-8fc4-b8c1bcf4d448.jsonl`）的最后 100 条消息，逐项和工作区的 `git diff` 对过。那 100 条从 11:20 开始；v0.10-1 的前半段（10:41–11:20）是照 diff、代码注释和更早的几条消息补的。那次会话在上下文耗尽后连续 4 次空响应，**没来得及写文档，也没有提交**。这次存档只改了本文件。

### 0b.1 用户在这一段里的指示（原话，按时间）

| 时间 | 原话 | 落实情况 |
|---|---|---|
| 10:41 | "make it more fun and make it more interesting and attractive" | 我拆成三步：v0.10-1 画面基线（调色 Volume + 光照 + 发光点缀）、v0.10-2 打击感（镜头震动 / 枪口闪光 / 敌人死亡碎片）、v0.10-3 击杀播报 + 连杀计分。**只做了 -1 的大半**；-2、-3 一行代码都没写 |
| 11:18 | "持枪敌人只发射子弹就好，不需要特效，狗和持枪敌人颜色设计稍微深一些" | 代码改完、场景重建过、自检里枪兵和狗的行符合期望。没提交，用户还没看过 |
| 11:50 | "对队友的指令模块更灵敏一些设定规则，哪个模式是什么样的，灯光太亮了，瞬移增加至三个" | **三件都没开始**（这条之后会话只有空响应）。→ §3 第 15 / 16 / 17 条 |
| 11:55 起，多次 | "请把当前会话的所有关键内容整理成一份交接文档，直接写入项目根目录 HANDOFF.md……写完后只回复文件路径" | 本次存档 |
| 12:33 | "停止画面优化" | 见下一行 |
| 12:40 | "停止一切画面工作。……暂停现有任务清单，只写入唯一任务「写 HANDOFF.md 交接文档」，其余任务全部标记 cancelled/移除。……除 HANDOFF.md 外，禁止改动任何其他文件。禁止继续 v0.10 系列画面任务。"（节选） | v0.10-2 / v0.10-3 取消；v0.10-1 原地停住，**用户明确说恢复之前不要接着做**。任务清单在新会话里是空的，不用清理 |

### 0b.2 已完成的工作（全部在工作区，未提交）

新文件：

- `Assets/Scripts/Core/HdLight.cs`（+ `.meta`）：`HdLight.Add(go, type, intensity, color, range, shadows)`，代码里建灯的唯一入口（为什么见 0b.3 第 1 条）。
- `AgentScripts/Look.cs`：画面基线的"作者脚本"。`Look.Apply` 生成 `LookProfile.asset`（已存在就整体覆盖），`Look.Describe` 列出资产里的组件。
- `AgentScripts/LookProbe.cs`：`LookProbe.Lights`，只读，列出当前场景每盏灯的类型 / 单位 / 强度 / 是否投影 / 有没有 `HDAdditionalLightData`。
- `Assets/Data/LookProfile.asset`（+ `.meta`）：一个 VolumeProfile，12 个组件（夜空渐变、固定曝光、ACES、Bloom、暗角、对比度 / 饱和度、分离调色、距离雾、阴影距离、接触阴影、关掉运动模糊）。

改动的文件：

- `Assets/Scripts/Core/AssetRefs.cs`：加 `LookProfilePath`。
- `Assets/Scripts/Core/SceneBuilder.cs`：`look` 字段和 `SetLook`；`BuildLook` 在 `Generated` 下生成一个全局 Volume（priority 10）引用 LookProfile，资产不存在就不生成、打一条警告；月光、补光、点光、手电都改用 `HdLight.Add`（月光 8 lux 带软阴影，补光 3.2 lux，手电 3600 cd）；点光的高度读 `LightDef.height`；每个 relay 头顶加一根光柱 `Beam`；狗和枪兵的配色加深；`Marker` 的自发光 0.35 → 0.08。
- `Assets/Scripts/Core/LevelConfig.cs`：`LightDef.intensity` 的单位改成坎德拉（滑条 0–2000，Tooltip 写了换算），新增 `height`（0 = 室外 4 m 灯杆）。
- `AgentScripts/Scaffold.cs`：`cfg.lights` 从 8 盏变 14 盏、强度全部换成坎德拉数值；`Light(...)` 多一个 `height` 参数；`Scaffold.Create` 也会 `SetLook`。
- `AgentScripts/BakeNav.cs`：重建时把 LookProfile 交给 SceneBuilder；返回值多一段 `look=attached` 或 `look=MISSING (run Look.Apply)`。
- `Assets/Scripts/Objectives/RelayObjective.cs`：光柱只在这个 relay"现在能切"时亮（`!IsCut && !IsLocked`）。
- `Assets/Scripts/Objectives/ExfilController.cs`：撤离信标的绿色光柱 `BeaconBeam`（Travel / Prep / Hold 三个阶段亮，登船窗口打开后熄灭）；船灯改用 `HdLight.Add`，1200 cd。
- `Assets/Scripts/AI/GunnerAI.cs`：删掉瞄准激光（`LineRenderer`）和面罩的变亮 / 闪烁，面罩只剩三种不变化的暗色。
- `Assets/Scripts/AI/DogAI.cs`：弹反窗口的闪白 `ParryGlow` ×40 → ×12。
- `Assets/Scripts/AI/EliteAI.cs`：散热口暴露时的亮度 40 ± 15 → 14 ± 4。
- `Assets/Scripts/Dev/DevSelfTest.cs`：加了三张画面截图（`selftest_look_spawn.png` / `selftest_look_flashlight.png` / `selftest_look_boarding.png`），探针和行数没变（84 行）。
- `Assets/Data/LevelConfig.asset`、`Assets/Scenes/Bootstrap.unity`：11:27 用当时的代码跑 `ApplyToAsset` + `BakeNav` 生成的。

这一段**没有动**的：`CombatConfig.asset` / `CombatConfig.cs`（一个战斗数值都没改）、玩家的武器和道具代码（`Weapon.cs`、`GrenadeThrower`、`BlinkThrower` 等）、`SPEC.md`、`CLAUDE.md`。

### 0b.3 关键技术决策和理由

光照：

1. **代码里建灯只走 `HdLight.Add`。** 直接 `AddComponent<Light>()` 再写 `intensity` 不行：HDRP 之后给灯补 `HDAdditionalLightData` 时会把强度重置成默认值。`LookProbe.Lights` 实测，v0.9 及之前场景里的月光和补光各是 10 万 lux（两个"太阳"），8 盏点光全是 600 流明，代码里写的 0.6 / 0.25 / 400 这些数没有生效；画面是靠自动曝光压回来的，所以暖光灯、发光的 relay、"断电变暗"都看不出来。`HdLight.Add` 先加附加组件、再写强度。
2. **单位固定**：方向光 lux，点光 / 聚光坎德拉（= 1 m 处的 lux）。灯挂 4 m 高时脚下的照度 = 坎德拉 ÷ 16。
3. **曝光固定，不用自动曝光**：自动曝光会把"断电"补回来，切断 B 前后看不出差别。
4. **固定曝光 EV −0.3（倍率约等于 1），让灯的强度去迁就它，不是反过来。** 工程里所有发光 / Unlit 的颜色（敌人的眼睛、预警圈、弹道、散热口）都是按倍率 1 调的。试过 EV −1.5（月光 1 lux）和 −2.3（月光 2 lux）：数值上更像夜晚，但那些发光物在 Play Mode 截图里过曝。最后回到 −0.3，把灯、天空、雾的数值全部 ×4：月光 8 lux、补光 3.2 lux、点光 56–320 cd、手电 3600 cd、船灯 1200 cd。**以后调亮度改灯，别动 `Look.cs` 里的 `FixedExposure`**——动它等于把所有发光物一起调。
5. **只有月光投影**（软阴影；阴影距离 70 m、2 级级联，写在 LookProfile 里）；点光、手电、船灯都不投影（核显）。**加了投影之后的帧率还没量。**
6. **天空换成夜空渐变（`GradientSky`），环境光跟着天空走（Dynamic）**：工程默认的天空是白天的亮度，配夜间曝光整片过曝；天空也决定影子里有多黑。
7. **灯的摆放仍然是数据**（铁律 1）：`LevelConfig.lights`，作者脚本是 `Scaffold.cs`。配色的规矩：暖光 = 有人待过的地方，冷光 = 设备，红光 = 断电后还亮着的应急灯。新加的 6 盏：A → B、A → C 路上各一盏路灯，西仓库 / 泵房 / 废墟屋里各一盏（挂在屋顶下 2.6–2.8 m），变电站一盏冷光。
8. **光柱当地标**：relay 头顶一根约 26 m 高的橙色细光柱，只在能切的时候亮（B、C 的位置要切断 A 之后才知道）；撤离信标一根约 40 m 高的绿色光柱，三个 relay 切完后亮、登船窗口打开后灭（那时亮的是着陆台和船）。都是自发光的圆柱体，不是灯，不占实时灯的预算。

调色 / 后处理（数值在 `Look.cs`；只用 Performant 档允许的东西，没有 SSGI / SSR / 体积雾）：

9. **画面设置放在一份资产里（`LookProfile.asset`），场景里的 Volume 只是引用它**：用户在 Inspector 里手调不会被重建场景冲掉。路径走 `AssetRefs.LookProfilePath`（铁律 2）。`BakeNav` 只负责挂，不负责建。**`Look.Apply` 会整体覆盖手调**，和 `ApplyToAsset` 是同一个坑。
10. ACES；对比度 +14、饱和度 +8；分离调色：暗部偏冷 (0.40, 0.48, 0.62)、亮部偏暖 (0.62, 0.52, 0.40)、balance −10，要的是冷月光对暖灯光的反差；暗角 0.3 / 0.35；接触阴影开；**运动模糊关掉**（转身时看不清敌人）。
11. 距离雾（不是体积雾）：`meanFreePath` 130、最高 60 m、固定颜色 (0.08, 0.14, 0.22)。远处沉进夜色里，也盖住地图边缘那圈墙。
12. Bloom：阈值 1.1，强度 0.28 → 0.18、扩散 0.65 → 0.55（**代码里是新值，资产里还是旧值**，见 0b.4）。理由是贴脸的大面积发光不能把屏幕糊掉。同一轮把三处发光的倍数也压了：散热口 40 ± 15 → 14 ± 4（站在精英背后 3 m 时整屏一片黄，看不见散热口在哪）、狗的弹反闪白 ×40 → ×12（2.5 m 外泛光盖住三分之一个屏幕）、信标的标记方块 0.35 → 0.08（灯下是一块纯白）。**这一轮改完之后还没有截图验证。**

敌人外观和武器：

13. **枪兵"只发射子弹"**：去掉的是瞄准激光和面罩的变亮 / 闪烁。留下的：可见弹道（`EnemyBullet`）、瞄准时 HUD 的"被枪兵瞄准"和一声提示音、`IsAimingAt`（HUD 和 bot 靠它，所以行为没变）。面罩现在是三种都压在 1 以下的暗色（不泛光、不闪）：没察觉 = 暗琥珀，已察觉 = 暗红，被 EMP 瘫痪 = 暗青。战斗数值没动：自检里还是瞄准 0.60 s、4 发点射、每发 7。
14. **配色加深**（都在 `SceneBuilder`）：狗的身体 (0.5, 0.28, 0.28) → (0.26, 0.13, 0.13)、头的底色 (0.9, 0.25, 0.2) → (0.5, 0.12, 0.1)，头上的状态灯照旧由 `DogAI` 按状态驱动；枪兵的身体 (0.3, 0.33, 0.2) → (0.15, 0.17, 0.11)、头 (1, 0.6, 0.15) → (0.4, 0.22, 0.06)。
15. **玩家的武器系统这一段没有任何改动**（`Weapon.cs`、后坐力、散布、弹药、EMP 手雷、瞬移信标的代码和数值都和 v0.9 一样）。和武器 / 道具有关的只有一条还没做的要求：瞬移信标加到三个（§3 第 15 条）。

### 0b.4 v0.10-1 停在哪里

验证过的（11:27–11:33 那一轮，用的是上面第 4 条的 EV −0.3 版本，已包含枪兵去特效和配色加深）：

- 编译 0 错；`Look.Apply`（12 个组件）→ `ApplyToAsset`（lights=14）→ `BakeNav`（`look=attached`）都成功；更早一轮（11:13）`VerifyScene` missingScripts=0。
- 自检跑完 84 行（DONE）。**我只看了 spawn / dogs / gunner A–D / light A / restart 这几行**，都符合期望；其余的行没有逐行看。
- 截图在 `Screenshots/`：`look_before_spawn.png`（改之前的 Game 视图）、`look_iter1.png`–`look_iter3.png`（前三轮曝光）、`selftest_look_spawn.png` / `selftest_look_flashlight.png` / `selftest_look_boarding.png` / `selftest_elite_mortar.png` / `selftest_parry.png` / `selftest_drone_warn.png`（11:27 那一轮）。

之后（11:36）又改了一批代码，**只重新编译过（0 错），后面的步骤都没做**。所以现在：

| 东西 | 代码里 | 资产 / 场景里 | 要跑什么才一致 |
|---|---|---|---|
| Bloom 强度 / 扩散 | 0.18 / 0.55（`Look.cs`） | 0.28 / 0.65（`LookProfile.asset`） | `Look.Apply` |
| 撤离信标那盏灯 `Exfil` | 260 cd（`Scaffold.cs`） | 400 cd（`LevelConfig.asset` 和场景） | `LevelData.ApplyToAsset` → `BakeNav.Run` |
| 标记方块的自发光 | 0.08（`SceneBuilder.Marker`） | 0.35（场景） | `BakeNav.Run` |
| 散热口 / 弹反闪白的亮度 | 14 ± 4 / ×12 | 运行时才算，已经生效 | 不用 |
| 手电那张自检截图 | 截完多等 0.3 s 再关灯 | 上一轮那张很可能是关灯之后才写盘的 | 再跑一次自检 |

还没做的：最后一批改动之后的自检和截图；bot（v0.10 一局都没跑，月光投影和多出来的 6 盏灯对帧率的影响没有数据）；SPEC（没有 v0.10 的条目）；CLAUDE.md；提交。

**用户 11:50 说的"灯光太亮了"，说的就是 11:27 重建的这一版**（月光 8 lux、补光 3.2 lux、点光 56–400 cd、手电 3600 cd、Bloom 0.28）。

### 0b.5 下一步

见 §3 第 14–17 条。顺序：先把工作区存成一个 WIP 提交 → 瞬移信标加到三个 → 队友指令 →（等用户说恢复画面工作）灯光太亮 + v0.10-1 收尾。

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
- [x] 10. **进入 M2b**（分支已切，现在就在 `m2b` 上；下面各步都已做完或按用户指示跳过）：`git switch -c m2b`（从 `m2a`，不合并 `main`）。SPEC §13 的 M2b 很大，拆成六步，一步一个提交；退出标准是"Director 日志出现完整三态循环，且出现 ≥ 4 种遭遇卡"，所以先做 M2b-1。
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

- [x] 14. **把工作区存成一个 WIP 提交**（`fd0948e`，2026-11-19 下午；20 个文件，和 §0b.2 的清单一致，没有调任何数）。**不要重做。**
- [x] 15. **瞬移信标增加到三个**（用户 2026-11-19 11:50 原话："瞬移增加至三个"；下午他确认了数值：`blinkStart` 1 → 3、`blinkMax` 2 → 3）。**已做完，不要重做。**
  - 结果：资产和 `CombatConfig.cs` 初始值都是 3 / 3，`elite.lootBlink` 没动；自检 84 行跑完（DONE，0 error），和信标有关的 6 行（`emp C` / `blink A–C` / `elite H` / `restart`）符合期望；`blink C` 的期望值原来写死"剩 0"，改成跟 `blinkMax` 走；SPEC §5.1 表、§7.6b、变更记录 v0.9.1。bot 那 1 局和第 16 条一起跑。
- [x] 16. **队友指令更灵敏 + 每个模式的规则写清楚**（用户 2026-11-19 11:50 原话："对队友的指令模块更灵敏一些设定规则，哪个模式是什么样的"）。**已做完，不要重做。** 设计、量出来的延迟、规则表都在 SPEC §5.3 的"v0.9.1 的落实"和变更记录 v0.9.1，这里只记接手要知道的：
  - 先量后改：自检新增 `command G`（一行，量五种场景下"下指令 → 队友有反应"的秒数）。量出来的主因是**交战中下"坚守"和"跟随"，队友 5 s 内一步不动**；改完 0.06 s 起步。集火第一枪 0.69 → 0.16 s。
  - 改动：`SquadOrders.Serial`（每条要马上照办的指令加一，队友当帧照办）；跟随 = 先归队（`MateState.Rally`）；坚守 = 先到位（`postReached`）；集火点名的目标 0.15 s 开火；队友加速度 8 → 24；**Z / X / C / B 直接下指令**（1 / 2 在 SPEC 里留给了切枪，所以没用数字键）；HUD 轮盘上写规则、下完指令有 3 秒回执。数值在 `CombatConfig.squad`（6 个新字段）。
  - 四个模式的规则，代码里的权威版本是 `Squad/SquadOrders.cs` 的类注释。改行为先改那里，再改 HUD（`GameHud.DrawWheel` / `OrderEffect`）和 SPEC §5.3 的表。
  - `SquadMate.OnEnable` 里把 `seenSerial` 对齐：不在场时（阵亡、被禁用）下过的指令不追认。没有这一步，自检 `redeploy` 那行会是 `state=Rally`。
  - 自检现在 **85 行、约 5 分半**：`/tmp/selftest.sh` 的等待给 **320**。只调一个探针用 `DevSwitch.Only '["relay,command"]'`（约 1 分半；`command` 的 E / F 两段要 relay C 已解锁，所以带上 `relay`），**用完改回 `'[""]'`**。
  - 真实按键（Z X C B、按住 Q）没有自动化覆盖。轮盘本身没改。
- [x] 16b. **主视角手电调暗**（用户 2026-11-19 下午会话途中的原话："主视角人物手电灯光太亮了"）。**已做完。**
  - 亮度进了配置：`CombatConfig.player.flashlightIntensity`（坎德拉），3600 → 900，`Flashlight` / `SquadMate` 运行时每帧写进灯里（Play 途中改 Inspector 立即生效）。**两名队友的手电用同一个数，也一起降了**——用户点名的只是主视角那一支，报告里说明了。
  - 灯从枪托后面 `(0.15, -0.12, 0.2)` 挪到相机左前方 `(-0.25, -0.12, 0.3)`：原来整把枪在光锥里、离灯几十厘米，被照成纯白。光锥 62° / 38° → 56° / 30°。
  - 为这个重建了场景（`BakeNav.Run`，`VerifyScene` missingScripts=0）。**副作用**：v0.10 里改了代码、还没进场景的"标记方块自发光 0.35 → 0.08"跟着生效了。`LookProfile.asset`（Bloom 还是 0.28 / 0.65）和 `LevelConfig.asset`（Exfil 灯还是 400 cd）没动，§0b.4 那张表的前两行仍然成立。
  - 对比截图：`Screenshots/flashlight_before_3600cd.png` / `flashlight_after_900cd.png`。
  - 重建之后整套自检 85 行逐行看过，全部符合期望（`dogs:` 那行的状态顺序是 §4 记过的老问题）。
- [x] 16c. **空格跳跃 + 猛击 / 弹反改到 F**（用户 2026-11-19 下午会话途中的原话："增加space跳跃，反弹调为F键"）。**已做完，不要重做。**
  - 跳跃：`PlayerMotor`（空格；`Jump()` 给测试用；`IsGrounded` 带 0.2 s 的容差——`CharacterController.isGrounded` 在瞬移之后要先掉 0.1 m 才落地，不加容差的话自检里瞬移完马上开枪会吃到"空中散布"）；`player.jumpHeight` 0.7、`player.airSpreadMultiplier` 2；人在空中时把 `stepOffset` 设成 0。
  - **0.7 m 是有意的：跳不上矮掩体（1.1 m）和箱子（1.2–1.3 m）**，和瞬移信标"上不了箱顶"是同一条规矩。自检 `jump` 实测跳 0.68 m、顶着 1.1 m 的掩体跳上不去。用户要是想"能翻上掩体"，那是另一件事（SPEC §15"跳多高"），而且要在做场景美术之前定。
  - "反弹"我理解成弹反 = 猛击键：猛击 / 弹反 / 按住处决是同一个键，一起从 V 改到 F（`MeleeSlam`、HUD 四处提示）。SPEC 里原来留给"拖拽"的 F 被占了（拖拽没做）；V 现在空着。直接下指令的第四个键仍然是 B，没有挪到 V（按惯了 V 弹反的手会误按）。
  - 自检现在 **86 行**（多了 `jump`），`selftest.sh` 的等待给 **325**。最后一版代码整套跑过，逐行符合期望。
- [ ] 17. **（用户说恢复画面工作之后才做）灯光太亮了 + v0.10-1 收尾**。用户 2026-11-19 11:50 原话："灯光太亮了"；12:40 又说"停止一切画面工作……禁止继续 v0.10 系列画面任务"；下午他点名了其中一样——"主视角人物手电灯光太亮了"——**手电已经做了（第 16b 条）**。剩下的（月光 / 路灯和屋里的灯 / Bloom / 整体）仍然**等他明确说可以再动**。
  - "太亮"说的是 11:27 重建的那一版（数值见 §0b.4 最后一段）。他没说是哪一种灯太亮（月光 / 路灯和屋里的灯 / 手电 / 整体）。
  - 调的时候改灯，不改曝光（§0b.3 第 4 条）。入口：点光在 `Scaffold.cs` 的 `cfg.lights`（→ `ApplyToAsset`）；月光和补光在 `SceneBuilder.BuildMoonlight`；手电已经改成配置 `player.flashlightIntensity`（第 16b 条）；船灯在 `ExfilController.BuildProps`。先出"现在 / 降一档"的对比截图让他挑，别一次改到底。
  - 收尾清单（按顺序）：`Look.Apply` → `LevelData.ApplyToAsset`（`LevelConfig.asset` 现有的改动是我的脚本生成的，不是用户手改）→ `BakeNav.Run`（返回值里要有 `look=attached`）→ `VerifyScene.Run` → 自检 84 行**逐行**看（上一次只看了几行；`selftest.sh` 的等待给 305）+ 看 `Screenshots/selftest_*.png`（精英开炮、弹反、手电、登船、出生点）→ bot 至少 1 局看帧率 → SPEC 升 v0.10、CLAUDE.md（见 §4 新增的几条）→ 提交。
- [x] 18. （**已被第 19、20 条取代**：用户 11-19 傍晚试玩了 v0.9.1 并给了反馈。① 那个"bot 三连败"的对照实验没有做——v0.9.2 改了队友的站位和躲避之后 bot 是三连胜，现象不在了，当时的原因没有查；④ 的建议留作记录。）**等用户**（2026-11-19 15:10 起）。他试玩 v0.9.1 之前不要自己开新的大块工作。他只说"继续"时：先做 ①，然后停下来问 ②–④。
  - ① **bot 3 局全输在撤离段，没查清是不是今天的改动造成的**（数据在 SPEC 变更记录 v0.9.1 的"验证"；v0.9 是 2 胜 1 负）。对照实验只改配置：`Tune.Set '["squad.mateAcceleration", 8]'`、`Tune.Set '["squad.mateTurnSpeed", 120]'`，跑 3 局，和现在的 24 / 360 比；跑完**改回来或者定下来**，两边的结果都记进 SPEC。开跑前先 `DevSwitch.Get`——用户这两天经常自己在编辑器里；**一条命令只跑一局**（§5）。
  - ② 用户要拍板的（SPEC §15 里各有一行）：§5.3 的规则表对不对；Z X C B 这四个键行不行、第四个键要不要挪到空出来的 V；队友的手电要不要跟着主视角一起暗；跳 0.7 m（上不了掩体）对不对。
  - ③ 第 17 条：除手电以外的"灯光太亮了"，等他说可以动。
  - ④ 他 2026-11-19 下午问的三件事（原话："在美化前最好再做什么调整，能否把游戏构建得更好玩，确认什么时候开始美化场景环境和人物与怪物建模"）。我在当次汇报里给了回答，这里留底；**都是建议，没有开工，等他挑**：
    - **美化之前最好先定下来的**（都是"美术做完再改就要返工"的东西）：a. 尺寸——跳多高、掩体多高、门多宽、屋顶多高（现在 0.7 / 1.1 / ≥ 2.5 / ≤ 4 m）；b. 布局——v0.9 新加的仓库 / 泵房 / 废墟 / 变电站好不好玩只有真人能试，bot 不进屋、不用掩体；c. 被跳过的玩法做不做——拖拽 + 手枪（M2b-4b）、空投 / 标记 / 支援位技能（M2b-5）——它们决定要哪些模型和动作；d. 每种角色的状态清单（狗 10 个、枪兵 9 个、精英十来个、队友 8 个）就是动作清单，冻结之后才能去找 / 做模型；e. 碰撞体尺寸，和换了模型也必须保留的信号（狗头闪白 = 弹反窗口、无人机红灯、迫击炮红圈、散热口发亮、relay 光柱）；f. 光照基线（第 17 条）——材质是照着它调的；g. 代码侧：现在敌人的颜色和发光是脚本直接写在方块上的，换模型之前要先把"逻辑"和"外观"拆开（外观做成可替换的 prefab，路径进 `AssetRefs`）。
    - **怎么更好玩**（按我认为的性价比排）：先让他自己打两三局 v0.9.1（bot 说明不了手感）；然后是 拖拽倒地队友（SPEC 的第三个标志性瞬间"拖着队友冲向舱门"现在玩不到）、空投三选一（局中的选择）、撤离段和精英战的难度曲线（bot 和他自己 11-18 那几局主要输在这两处）、打击感（镜头震动 / 枪口闪光 / 死亡碎片——上午被取消的 v0.10-2，成本低）。
    - **什么时候开始美化**：我的建议是现在不开始。门槛四条：他试玩通过 v0.9.1（合并、打标签）；c 项拍板；a、b 项冻结；光照基线定下来。过了门槛的顺序：代码侧把外观拆出来 → 先做一小块（A 区）当样板，在核显上量帧率 → 角色从狗开始（数量最多、状态最影响读招）→ 其余场景 → 音频和 UI。**模型从哪来要他定**（资产包 / 自己做 / 外包）：我做不了三维模型；按铁律 1，场景构图是他在编辑器里手摆，我不能改 `.unity` / `.prefab` 的内容。
- [x] 19. **用户 2026-11-19 傍晚试玩 v0.9.1 之后的反馈**（**全部做完，2026-11-20**）（原话）："打击感（镜头震动、枪口闪光）打击感再强一些，亲手试玩感觉不错，队友指挥能力需要更强一些，跟随就在身边多少的范围内，保护就负责清理小怪，现在两个队友站在boss前面一动不动，直接被打死，不把拖队友放入游戏直接删除，增加空投提供更强力武器"。"亲手试玩感觉不错"是对 v0.9.1 的整体评价（没说合并）。拆成四步，一步一个提交，做完一步在这里打勾：
  - [x] 19a.（`74592d6`）**删掉"拖拽倒地队友"**：它从来没实现过，删的是设计——SPEC 的标志性瞬间 3、趣味清单、§5.5、键位表、§4.2、§13–§15，和代码里两处"还没做"的注释。
  - [x] 19b. **队友指挥**（已提交）：① "跟随" = 待在队长身边 `squad.followRadius`（7 m）的圈里，交战时也不出圈，没敌人时站在队长身后两侧；`mate.followMax`、`squad.rallyReach` / `rallySeconds` 删了。② 新指令"保护"（`SquadOrder.Protect`，轮盘左边 / V 键，圈 11 m）：只清小怪，不打精英。③ 对精英不站桩：`SquadMate.StrafeFrom`（躲机炮）、`TickEliteSpacing`（离它不到 10 m 就退、打它时每 1.6 s 横着挪一步）。轮盘五项，"协助"挪到左下、只在 relay 旁边出现。自检 `command H / I / J` 三行是新的：改之前 H = 13.4 / 12.2 m 不跟，J = 机炮 8 发中 8 发、两人一步没动；改之后 H = 1.7 / 4.9 m，J = 中 0 发。规则的权威版本仍是 `SquadOrders.cs` 的类注释。
  - [x] 19c. **打击感**（已提交）：都在 `Gameplay/CombatFeedback.cs`（运行时服务，不用重建场景），数值是新的一组 `CombatConfig.feel`。镜头震动：震动量 0–1，开火 / 挨打 / 爆炸 / 猛击 / 弹反 / 击杀往上加，画面幅度是它的平方；**只滚转相机、挪相机位置，不改准星方向**（自检 `feel A` 量的是 0.000°）。枪口闪光：四角星形的闪光 + 枪口前 0.6 m 一盏 0.05 s 的点光（180 cd）；队友开枪有一颗小闪光、不带灯；枪兵没有（用户说过枪兵不要特效）。命中溅火花；枪模后坐 0.045 → 0.06、`player.fovKick` 1.2 → 1.8。自检新增 `feel A / B / C`。第一版 `fireShake` 0.16 连射抖不起来（每 0.1 s 掉 0.22），改成 0.34：连射 10 发震动量到上限 0.6、滚转 1.25°。截图 `Screenshots/selftest_feel_muzzle.png`。
  - [x] 19d.（`8d3e184`）**空投强力武器**：每切断一个 relay 6 s 后空投一个箱子（重机枪 150 发 / 磁轨炮 8 发，轮着给），走到跟前自动到手；`Gameplay/AirDrop.cs`、`AirDropService.cs`、`Weapon.cs` 的武器槽、`CombatConfig.airdrop`。规则在 SPEC §5.6。bot 会捡会用。自检 96 行。
  - [x] 19e. **"最后一颗子弹"**（用户 2026-11-19 17:54 自己试玩途中发来的，原话）："这关boss有点难在最后1/4血量时，增加剧情队友托付给主角最后颗子弹，胜负直接由这颗子弹能否能射到精英怪判断，射不到直接失败"。**已做完并提交，不要重做。** 规则在 SPEC §7.3"最后一颗子弹"，代码里的权威版本是 `Gameplay/LastBullet.cs` 的类注释。接手要知道的：
    - 流程：精英血量掉到 `elite.lastBulletBelow`（25%）→ `EliteAI.OnDamaged` 把血量夹在那条线上、`BeginLastBullet`（踉跄 `lastBulletStagger` 6 s、散热口开）→ `LastBullet.Begin` → `Weapon.LoadLastBullet`（锁枪、0.6 s 保险、要松开扳机再按）→ 玩家开火走 `Weapon.ShootLastBullet`（零散布、穿过一切 `IDamageable`、只有场景几何体挡得住）→ `LastBullet.Resolve(hit)`：打中 `EliteAI.FinishOff`，打空 `GameState.Lose`。精英退场 / 被禁用 / 被直接 Kill 时 `LastBullet.Cancel`（枪还回来）。新一局 `RuntimeServices` 调 `LastBullet.Reset`。
    - 进行中血量是在 `Damaged` 回调里夹回去的（`Health.TakeDamage` 在回调之后才判断死没死），所以 `Health` 没有改。副作用：bot 小结里"精英掉的血是谁打的"会把这期间被夹掉的伤害也算进去（三局里 player 961–1000 / mate 58–102，加起来略多于 1050）。
    - 队友不打正等着这一发的精英（`SquadMate.LeftToLeader`）。bot：`TickLastBullet`（22 m 内、看得见、站定开镜瞄 0.9 s 再打；`weapon.LastBulletMode` 时别的开火逻辑都不碰枪）。
    - 自检：`SpawnElite` 默认 `DebugLastBullet(false)`，原有探针不受影响；`LastBulletProbe` 四行（触发 / 隔着枪兵打中 / 隔着墙打空 / 退场作废）。打空那段会 `Lose`，同一帧里 `DebugReopen` 拨回去——**必须同一帧**，否则 `ExfilController.Update` 看到 `IsOver` 会把撤离流程收掉。
    - 截图 `Screenshots/selftest_lastbullet.png`。
  - [x] 19e′. **队友被枪兵瞄着 / 被无人机盯上时横着走**（`SquadMate.AimedAtBy`，和 19e 同一个提交——同一个文件里两处改动，没法分开暂存）。原来只躲精英的机炮。起因是 11-19 17:51 那局 bot 在 relay A 50 s 就全队倒地（3 名枪兵 79 发中 60 发）。效果：敌人子弹的命中率 57% / 76% → 13% / 17% / 16%（SPEC 变更记录 v0.9.2"验证"里的表）。**它让枪兵和无人机对队友的威胁小了很多，用户嫌太容易的话先回调这里。**
  - [x] 19f. **收尾**：最后一版代码整套自检 **100 行**逐行符合期望（`selftest.sh` 的等待给 **380**；`elite C` 的出膛时间有一次量到 0.61 s，单独重跑是 0.51 s，采样抖动）；bot 3 局全胜（S / S / S，205 / 249 / 209 s，`Autoplay/run_20261120_113013 / 113514 / 114018.log`）；SPEC 变更记录 v0.9.2 写完；CLAUDE.md 跟上了。
- [x] 21. **用户 2026-11-20 中午试玩 v0.9.2 之后的反馈**（**三处数值都做完并提交了；"更有趣"的建议见下**）（原话）："把重机枪子弹数值调低，boss再增强一些，现在有点简单了，斩杀线设到1/6，使这个游戏变得更有趣"。→ v0.9.3。做完一步在这里打勾：
  - 依据：他那一局的日志 `Autoplay/run_20261120_115809.log`（没有 `[BOT]` 行，是他自己打的）——只切了 A 就去了 C，手里只有第一个空投的重机枪；精英 120.8 s 启动、134.7 s 狂暴、137.5 s 到 1/4 线、138.8 s 被最后一颗子弹打死。**从启动到停机 18 s**。重机枪打护甲每发 16.9，63 发（4 秒多的火力）就够把 1400 打到 350。
  - [x] 21a. **重机枪**："子弹数值"我两种读法都照做一档：单发伤害 26 → 22、弹药 150 → 100（他以前说"队友数值降低"指的是伤害这类数，所以伤害一定要降；HUD 上那个大数字是弹药量，也降）。磁轨炮他没提，不动。`Tune.cs` 加一个改武器表单项的入口（不冲掉 Inspector 的手调）。
  - [x] 21b. **boss 增强**：血量 1400 → 1800；出招更密（各招冷却缩短 15–20%）；机炮每发 5 → 6；狂暴后一次召 3 只狗（新字段 `elite.summonCountEnraged`）。目标：重机枪一整条弹链全打在护甲上也到不了斩杀线（100 × 14.3 = 1430 < 1500），得打散热口或者换枪。
  - [x] 21c. **斩杀线 1/6**：`elite.lastBulletBelow` 0.25 → 1/6（1800 血时是 300）。别的规则不动。
  - [x] 21d. 验证和文档：整套自检 100 行逐行符合期望；bot 4 局 3 胜 1 负（`Autoplay/run_20261120_130049 / 130627 / 131952 / 132440.log`；第 4 局用 `DevSwitch.Order '["CB"]'` 走了用户那局的路线，跑完改回了空）；精英战从 14–48 s 变成 38–51 s，输的那局输在精英战。数据和说明在 SPEC 变更记录 v0.9.3。**没动磁轨炮**（用户没提；8 发仍够一个人打到斩杀线）。帧率 111–112：上午量到的 95–96 是机器状态，不是 v0.9.2 的开销。
  - "使这个游戏变得更有趣"是宽泛的话：只给建议让他挑，不自己开大块工作（记忆里记过这条）。他紧接着在途中发来了具体的要求（第 22 条），所以建议放到第 22 条做完之后的汇报里。
- [x] 22. （**全部做完并提交了**）**用户 2026-11-20 13:30 左右、我跑 bot 途中发来的**（原话）："再增加游戏环境建筑，地形增加，怪物增加"。→ v0.9.4。三件事：
  - [x] 22a. （做了：西区车间、东北厂房、西北油罐区、码头两台龙门吊、配电室东面的集装箱；细目在 SPEC §8）**建筑**：`Scaffold.cs` 的 `LevelData` 里再加一批建筑（能进人的屋子、设备、遮蔽物），避开测试区和功能点；`ApplyToAsset`（先确认 `LevelConfig.asset` 没有用户手改）→ `BakeNav.Run` → `VerifyScene` → `CheckLayout`。
  - [x] 22b. （做了：新种类 `Platform` / `Ramp` / `Rock`；两座 1.2 m 的高台各两条坡道、11 块岩石。高台和坡道不标"不可行走"，顶面进 NavMesh。没有做起伏的地面）**地形**：现在的地面是一整块平地。先看 `SceneBuilder` / `LevelConfig` 支持什么——没有高差的概念的话，要加一种能走上去的障碍物（坡道 / 平台）；**注意三条规矩**：狗只走 NavMesh（平台要有坡道连着、进 NavMesh）、能站人的顶面不低于 0.9 m 除非有坡道、无人机最低飞 4 m。
  - [x] 22c. （做了：巡逻 19 → 25；`alarm.maxAwareThreat` 16 → 20；`director.capBase` → [5, 8, 10, 12]；新卡 `horde` 6 狗 / `strike_team` 2 狗 + 1 机 + 2 枪兵）**怪物增加**：v0.9 时"数量更多"我只改了比例没改总量，这次他又说了一遍，所以**这次加总量**：开场巡逻的数量，和 / 或同时已察觉敌人的上限（`alarm.maxAwareThreat` 16）、散兵预算。改完跑 bot ≥ 3 局看帧率和胜负。
  - [x] 22d. 整套自检 100 行逐行符合期望；bot 3 局 2 胜 1 负（`Autoplay/run_20261120_135839 / 140522 / 140907.log`）；截图 `Screenshots/layout_v093_top.png` / `layout_v094_top.png` / `layout_v094_west.png`；SPEC v0.9.4、CLAUDE.md 都跟上了。
  - 接手要知道的：① 高台上的巡逻路点要写 y（`new Vector3(x, 1.2f, z)`），`CheckLayout` 按"采到的高度和路点写的高度差不超过 0.6 m"查；② `CheckLayout` 现在把离地 0.6 m 以上的 NavMesh 顶点分成"高台 / 坡道上的"和"别的障碍物上的"，后者要是 0——这次查严之后发现补给箱顶上一直有一小块孤立的 NavMesh，给补给箱加了 `NavMeshModifier`；③ 补给箱顶面 0.7 m，玩家跳 0.68 m，差 2 cm 上不去——以后谁动 `player.jumpHeight` 要留意；④ bot 3 局里每 5 s 采样的已察觉威胁点最高 16，没碰到新上限 20。
- [ ] 25. **美术管线（M3 的前半）**——用户 2026-11-20 14:39 的原话："试玩现在可以，按顺序以游戏美术工程师的视角开始按建议顺序开始做"。"建议顺序"是第 24 条最后一行。他 14:18–14:29 自己打过一局 v0.9.4（`Autoplay/run_20261120_141809.log`）。
  - [x] 25-0. 合并、打标签：标签 `m2-accepted`（= `e60acf1`），`main` 快进到它（用 `git fetch . m2b:main`，没切工作区）；之后的工作在新分支 **`m3-art-pipeline`** 上，没有合并。没有远端仓库。
  - [x] 25-1.（= 第 24 条 A1）**场景文件变回文本 + 大文件存储**。猜对了：NavMeshData 嵌在场景里把整个文件逼成了二进制。`SceneBuilder.SaveNavMeshAsset` 把它另存成 `Assets/Scenes/Bootstrap/NavMesh.asset`（`AssetRefs.NavMeshDataPath`；每次重建覆盖，GUID 可能变，场景同一次保存里跟着改），`Bootstrap.unity` 现在是 `%YAML`（5.4 万行）。`.gitattributes`：NavMesh / LightingData 资产标 `binary`（它们永远是二进制，盖过 `*.asset text` 那条）；Git LFS（`git lfs install --local`，本机 3.5.1）**只管 `Assets/Art/**` 和 `Assets/Audio/**`** 下的模型 / 贴图 / 音频，模板遗留的图片不动。重建后 `VerifyScene` / `CheckLayout` 全过，整套自检 100 行和 v0.9.4 一致。注意：每次重建场景，文本场景的 fileID 会整个换一遍，diff 仍然是整文件——能看、能合并手摆的部分，但别指望重建的 diff 小。
  - [x] 25-2.（= A5）**冒烟包：游戏第一次在编辑器外跑，结果是通的**。`unity command "build run" --target StandaloneWindows64 --output-path Build/FPS_gan.exe --confirm true`（管线自带的异步构建；`build status` 轮询。首次 282 s、146 MB、0 错 0 警告；之后增量 16 s）。打包后的程序用命令行参数开自动化（`DevFlags`）：`-selftest` / `-autoplay` / `-only x,y` / `-order BC` / `-mute` / `-quitwhendone`。**结果**：包里整套自检 100 行和编辑器里一致，日志里没有异常、没有着色器报错，截图正常（运行时 `Shader.Find` 的 HDRP/Unlit 没被裁掉）；bot 在包里 1080p 打完一局（S，265 s），帧率中位数 120、最低 117——**是垂直同步的上限**，灰盒场景远没吃满这台机器。坑：① 工程设置"后台运行"是关的，窗口一失焦游戏就暂停，第一次测试 10 分钟只跑了 33 行——自动化模式下 `RuntimeServices` 把 `Application.runInBackground` 打开；② 用 `cmd //c start "" Build\FPS_gan.exe … -logFile Build\x.log` 脱离启动再轮询日志，不要让一条 Bash 命令等它（10 分钟上限）；③ `EditorApplication.delayCall` 在编辑器失焦时不触发，别用它安排构建（`AgentScripts/SmokeBuild.cs` 里留了 `Scenes` 和撤销入口）；④ 构建顺手把 `ProjectSettings/UnityConnectSettings.asset` 的 `m_Enabled` 改成了 1（Unity 服务连接），我还原了；`HDRenderPipelineGlobalSettings.asset` 被 HDRP 填了一张设置表，是它自己的账，留着。Build Settings 里游戏场景排第一，模板的 OutdoorsScene 留在表里但不勾选。
  - [x] 25-3.（= A2 + A3，2026-11-23 收尾并提交）外观接口 + 灰盒开关 + `ART.md`。**a–g 做完并存档了（2026-11-20 17:57，结果在 §0a.0），剩 h–j；用户说了"保存，暂停"，等用户说继续。** 接着做之前先查 §0a.0 里那个没弄清的 `drone B` 读数。决策和坑在 §0a.2 / §0a.5：
    - [x] a. 开工前：`DevSwitch.Get` 看 `playing`；`DevSwitch.Only '[""]'`（现在还是 `bodies`）。
    - [x] b. 恢复编译：`Assets/Scripts/Squad/SquadMate.cs` 加 `public const float CenterHeight`（建议 0.81，理由在 §0a.4），第 129 行的 `agent.baseOffset` 和第 926 行都改用它；`agent.radius` / `agent.height` 也显式写出来（§0a.5 第 2 条）。
    - [x] c. `SceneBuilder.CreateDog` / `CreateDrone` 照枪兵和精英的样子改：不缩放的逻辑根 + 碰撞体 + `Visual`，头灯 / 眼灯登记成信号灯，`ApplyArt(rig, "dog")` / `ApplyArt(rig, "drone")`。
    - [x] d. 玩法脚本改走 `VisualRig`：`DogAI` / `DroneAI` / `GunnerAI` / `EliteAI` / `RelayObjective` / `Weapon`（按名字找方块的那几行列在 §0a.3 的表里）；`CombatFeedback.OnHit` 的打中闪白；死亡 / 倒地先调 `rig.Play(...)`，返回 false 再照旧放倒（§0a.5 第 6、7 条）。
    - [x] e. `AssetRefs.ArtSetPath`；`BakeNav` 把 `ArtSet.asset` 交给 `SceneBuilder.SetArt`（照 LookProfile 的做法；资产不存在时全是灰盒）。
    - [x] f. 编译 0 错 → `BakeNav.Run` → `VerifyScene.Run`（missingScripts=0）→ `CheckLayout.Run`。
    - [x] g. 自检：先 `DevSwitch.Only '["bodies"]'`，和 §0a.3 的基线逐项对；再整套跑（现在是 101 行），和 v0.9.4 那遍逐行对，行为不许变。跑完关开关、`Only '[""]'`。
    - [x] h. `AgentScripts/CheckArt.cs`（`CheckArt.Run`）：`ArtSet` 里每一项的 prefab 有没有 `VisualRig` / `isArt` / 必需的信号灯，障碍物的 prefab 带没带碰撞体。
    - [x] i. `ART.md`：尺寸表、外观接口（`VisualIds`、`Visual` 的约定、状态名和每个状态多长）、读招信号规范、目录约定（只有 `Assets/Art/`、`Assets/Audio/` 进 LFS）。
    - [x] j.（2026-11-23：包里 101 行跑完，和编辑器里同样的探针同样的顺序，日志里没有异常和着色器报错；`drone B` 的 minAltitude 单跑三遍是 4.1 / 4.3 / 4.0——随机波动，探针量的是无人机根的 y，被 `drone.minAltitude` 4.0 钳住，不是这次改动带来的）打一次包跑整套自检（改了资产引用，CLAUDE.md 的规矩）；SPEC 变更记录 v0.9.5、CLAUDE.md（目录结构、"场景是怎么生成的"、自检行数）、本文件；提交"美术管线 3"。
  - [ ] 25-4.（**没有按原样做**：用户 11-23 批准了 `ART_PLAN.md`，直接上了真的素材，帧率是在真场景上量的，见 §0c；"断电时同屏几盏灯、撑不撑得住"仍然没量，并进第 29-6 条）（= A4 + B2）断电光照方案 + 性能样板。那次会话给这一步立的范围：验证"全实时直接光、不烘焙"撑不撑得住断电（量同屏灯数和帧率）；合成负载的性能样板（程序生成的带骨骼角色 × 25 + 带贴图的静态网格），在编辑器和冒烟包里各量一次帧率，给出面数 / 贴图预算；结果写进 `ART.md`。**这一步是量和定方案，不调画面**：灯的亮度、Bloom 这些仍然归第 17 条，等用户说可以动。
  - 做完 25-4 停下来：风格、模型和动画从哪来（资产包 / 生成 / 外包）、A 区样板，都要他定。
- [x] 26. **美术方向头脑风暴 + 资产包调研**——用户 2026-11-23 上午的原话："继续做美术部分，深度调研unity已有游戏美术资产，优先找一套完整的游戏美术包，替代游戏中的建模，要求美观度逼近3A大作，设计专门的游戏美术supervisor监督美术设计达到类3A级别，先和我头脑风暴游戏美术设计，要求最高标准，绝不粗制滥造"。**他说的是"先头脑风暴"：没买、没导入任何资产，没建 supervisor 的文件，代码没动。等他对下面的问题拍板再开工。** 第 25-3 条的 h–j、25-4 仍然没做（它们是换美术的前置，方向定了之后先做）。
  - [x] 26a. 调研（2026-11-23，只用了网页搜索；**Asset Store 的页面在这个环境里打不开，规格和价格都来自搜索摘要，买之前要他自己打开页面看截图和视频——我没有看到过任何一个包的画面**）。结论：**没有一套包同时覆盖"废弃工业环境 + 四种机器人敌人 + 第一人称枪和手 + 队友"**，只能"每一层选一家发行商"，再靠灯光 / 调色 / 贴花 / 材质校准统一。
    - 环境：ScansFactory《Abandoned Factory Buildings - Day/Night Scene》（$45，HDRP，列了 Unity 6000.0.50f1，v1.8 2026-07，4.5 GB，摄影测量，带夜景示例和 80 个模块化室内件）；Leartes《Abandoned Industrial Factory Environment》（$99.99，180 个网格，单件 1–4K 面，HDRP 工程，Unity 6 没确认；同家另一个包有"虚幻移植、着色器变体多、打包 1.5 小时"的差评）；ScansFactory《Warehouse - Abandoned Factory District》（差评：拼不严、导入有粉色贴图）；Megascans 2026-11-05 起在 Fab 上全库免费（Fab 标准许可，没查到官方的 Unity 一键导出）；道具：VIS Games《Industrial Props Bundle》（850 个 prefab，Unity 6 三管线）、Dekogon 的灯具 / 工地包。Unity 官方的 Time Ghost Environment 免费、HDRP、Unity 6，但是自然场景，只能当打光参考。
    - 敌人：Shumn1y《Sci-Fi Mecha Pack》（打折 $164.99 / 原价 $329.99，三管线，Unity 6000.0.28f1，标签有机甲 / 无人机 / 士兵 / 武器 / rigged / animated；**里面具体有几个、有没有四足，没查到**）——同一家出四种敌人，设计语言才统一；Alesky《Robot Dog Pack》（$22，三管线，两只狗各 16–17 个动画：走 / 待机 / 三段跳 / 受击 / 开关机，**没有扑咬和前摇**）；PROTOFACTOR 四足机甲（€27.59）；FaxLab3D 人形机器人只有 6 个姿势、没有移动和战斗动画。
    - 枪和手："… With Hands" 系列每把 $20（Heat 772 突击步枪、Volt Shock 狙击、GM-63 等，同一作者、同一双手；HDRP 没确认，原始版本 Unity 2020.3）；AF Creations 的科幻武器包（HDRP / URP，Unity 6000.1，带不带手没写）。
    - 性能参照：780M 约等于笔记本 GTX 1650；HDRP 项目《Projekt Z》优化后在 Steam Deck 上 30 fps，靠的是动态分辨率 / FSR。摄影测量场景在核显上原生 1080p 有风险。
  - [x] 26b. **他 2026-11-23 上午拍板了，原话："工业废土，预算0，本机只保30，4解冻5允许"**——① 方向：写实工业废土；② **预算 0**（26a 里所有付费候选作废，只用免费素材）；③ 本机 780M 只保 30 帧，观感在独显机器的高画质档上评；④ **画面解冻**：灯光 / 调色 / Bloom 可以动了（第 17 条、v0.10-1 画面基线不再冻结）；⑤ **允许**我用脚本在 `Assets/Art/` 下新建包装 prefab（挂 `VisualRig`、填信号灯），不改资产包原件——CLAUDE.md 铁律 1 还没改写，做第 25-3 条 j 时一起改。队友是人还是机器人、布局要不要对齐模数，他没答；方案里按"只换皮不换骨、布局不动"和"队友是戴面罩的士兵"写了，等他看方案时定。随后他说："开unity，设计完美术游戏美化方案后，给我看"。
  - [x] 26b-2. 免费素材调研（2026-11-23）。**Poly Haven 用公开接口核实过**（`https://api.polyhaven.com/assets?t=models` 等，CC0，能脚本下载，FBX + 1K–8K 贴图，贴图是 diff / nor_gl / arm 三张，进 HDRP 要把 arm 转成 mask map）：522 个模型、871 套材质、61 张夜景天空；和这张图对得上的有模块化工厂立面 / 铁丝网 / 工业管道 / 风管 / 电线杆、桥式起重机、发电机、压缩机、配电箱、两种混凝土隔离墩、油桶、路灯 / 泛光灯 / 安防灯、十几种岩石，材质有 `container_side`、波纹铁皮、预制混凝土墙、沥青、锈铁等；**没有**集装箱模型、大储罐、烟囱、电塔、机器人、突击步枪。其余来源都只有搜索摘要、要登录才能下，没核实：Megascans（Fab，2026-11-05 起全库免费，无 Unity 一键导出）、Asset Store 免费步枪《FPS Gun 4K - Assault Rifle 1》（没提手臂和动画）、Sketchfab 的 CC-BY 机器人（Spot / Go2 等，面数几十万到两百万，没有能直接用的动画）、Mixamo（人形动作）。**没有找到免费、写实、带骨骼动画的机器狗。**本机没装 Blender。ambientCG 的接口当时没连上。
  - [x] 26b-3.（已批准，见 26b-4） **方案写好了：项目根目录 `ART_PLAN.md`（2026-11-23），等他看**。要点：环境 = Poly Haven 扫描素材 + 脚本生成的模块化建筑件，碰撞 / 寻路不动；灯光整套重做（去掉全局补光、每盏灯配灯具、局部光池、雨后湿地面、高度雾），第一阶段全实时灯（断电 = 关灯），探针体积放到后面评估；敌人 = 刚性部件的机器 + 程序动作（风险最大，样板角之后再定）；审查员 = 只评不做的子代理，八项打分全 ≥ 4 且不踩红线才过，三个关口必须他本人看；五步：地基 → A 区样板角 → 角色与可读性 → 全图 → 打磨。**方案 §10 有六件事等他定（路线、参考游戏、湿地面、肯不肯登录下载一次、能不能装 Blender、枪兵是机器人还是人）。他点头之前不下载、不导入任何东西。**
  - [x] 26b-4. **他 2026-11-23 11:00 批准了方案，原话："1同意2参考对3要4你下载吧5可以下载6机器人"**——① 路线同意：我从 `ART_PLAN.md` §9 的第 1 步做到第 2 步（A 区样板角）再给他看；② 参考游戏就按那四个（塔科夫夜景 / 地铁：离去 / 潜行者 2 / 切尔诺贝利人）；③ 要雨后湿地面；④ "你下载吧"——**我只能下不用登录的来源（Poly Haven、ambientCG 这类 CC0）；Fab / Sketchfab / Asset Store / Mixamo 要他的账号登录，我下不了，也不走盗版站**，第 3 步做角色时先找免登录的替代，缺什么再列给他；⑤ 可以装便携版 Blender（放工程外）；⑥ 枪兵做成机器人（队友按"戴头盔面罩的士兵"，他没反对）。他这条消息还附了 3 张图，但给出的路径下没有文件，**我没看到图**，要请他放进 `ArtRef/`。
  - [x] 26c-1. 第 1 步"地基"（`12fe197` / `cf63318` / `ab59bfe`：规范、审查员、下载和入库脚本、素材）。
  - [x] 26c-2. 第 2 步"A 区样板角"（`8ef960f` 灯光、`7ef5215` 换装）。审查第 1 轮不过，改了 7 条（`f448d85`）。**"把样板角给用户看、由他定方向"这个关口没有单独走**：他在途中直接发了后面的指示（第 27、28 条），之后试玩过并提了开镜和 boss。
  - 原来的问题清单（留档）：① 方向（写实废土 / 近未来军工 / 我推荐的"锈蚀的写实工厂 + 冷硬干净的机器"对比）；② 预算；③ 780M 是画质的验收机还是只是下限；④ 队友是戴头盔的人还是友方机器人；⑤ 允不允许把布局对齐到所选环境包的模数（地图会小改，要重新试玩）；⑥ 允不允许我在 `Assets/Art/Rigs/` 下新建"包装 prefab"（挂 `VisualRig`、填信号灯；不改包里原有的 prefab）——铁律 1 写的是 agent 不改 `.prefab` 内容。
  - [x] 26c.（规范和审查员都有了；审查到现在两轮都不过，见 §0c） 方向定了之后：`ART_BIBLE.md`（参考图板、色彩脚本、保留色、材质规范）+ 美术 supervisor（提的方案：独立的审查 subagent，只评不做，六道关——准入 / 样板 / 一致性 / 可读性 / 性能 / 回归，固定机位截图打分，低于 4 分不放行）+ A 区样板。
- [x] 27.（都做了一版；离"3A 级别"还远，见第 29 条） **角色模型 + 全图建筑 + 更多敌人**——用户 2026-11-23 约 14:05 的原话："怪物，队友人物，主角自身手部的建模全部改为3A级别，场景增多符合主题的系列建筑让整个游戏地图更丰富，怪物更多建筑更密集"。进度写在 §0c。
  - [x] 27a.（`f448d85` 全图换装；`5a6ab35` / `11d477f` / 本次 三遍加建筑，障碍物 163 → 537） 全图的建筑：给还是灰盒的种类（Building / Roof / Platform / Ramp / Rock、边界墙）配上美术；按主题加成套的新建筑（改 `Scaffold.cs` 的布局 → `ApplyToAsset` → `BakeNav` → `CheckLayout`）。
  - [x] 27b.（只加了巡逻数量：25 → 35，`5a6ab35`；同时在场上限和散兵预算没动。bot 见 §0c） 敌人更多：巡逻数量、同时在场上限、散兵预算（`CombatConfig` / `LevelConfig`），改完 bot 至少 3 局。
  - [x] 27c.（**没有按这一行写的做**：用户随后给了两张图，狗和枪兵照图做成了生物，不是机器人；无人机和精英是脚本生成的机器。没有程序动作） 敌人的模型（狗 / 无人机 / 枪兵 / 精英）：开源的真实机器人模型（刚性部件）+ 程序动作，信号灯照 `ART.md` §4。
  - [x] 27d. 队友的模型（人类士兵）、主角的手和枪（脉冲卡宾枪）。
  - [x] 27e. SPEC v0.9.6、CLAUDE.md、包内自检、bot、审查第 2 轮（不过）都做了。"给用户看"：他 11-25 试玩过中间版本；最后这一版（第三遍建筑）还没看过。
- [x] 28. **2026-11-23 下午到 11-25 用户途中发来的几条**（原话在 §0c 的表里），都做完并提交了：
  - [x] 28a. 狗和枪兵照两张参考图做、主角换枪（`761dbd9`）。
  - [x] 28b. 枪兵双手持枪、队友换成人类士兵、第二遍建筑（+179 个障碍物）、修开镜（`11d477f`）。
  - [x] 28c. 精英换成攻城机甲、主角的手（`cd6ea50`）。
  - [x] 28d. 第三遍建筑（+75 个障碍物：货车、油罐车、加油棚、岗楼、筒仓、水泥管、叉车）、路中线、远景的冷却塔；三份文档；美术审查第 2 轮（本次提交）。
- [ ] 29. **下一步该优化什么**——用户 2026-11-25 的原话："检查下一步还需要做什么优化"。**这是查出来的清单，一件都没开工（除了标了"已做"的），等他挑**。依据：美术审查第 2 轮（不过）、`metrics.txt` 里量的数、bot 的战绩（§0c）、读代码。
  - **A. 要用户先定的（不定，后面的会白做）**
    - [x] 29-1. **画风**——用户 2026-11-25 晚："画风先就这样"。卡通的敌人 + 写实的环境这个反差保留；`ART_BIBLE.md` §1 / §5、`ART.md` §4 改了，参考图进了 `ArtRef/`。审查员下次不该再把它本身当毛病。
    - [x] 29-2. **难度**——他没有要回调，要的是"增加怪物数量，提高 boss 难度"：见第 30 条。之后调不调等他试玩。
    - [ ] 29-3. **角色从哪来**：要到他说的"3A 级别"，得有雕刻 + 贴图 + 骨骼 + 动画的角色。预算 0、我又登录不了任何账号，脚本生成这条路到头了（审查员给材质和统一感打 2 分）。要么他给能用的来源 / 预算，要么接受现在的档次、把力气花在灯光和环境上。
  - **B. 性能**（帧率还够：最低 84；但预算超了，再往里加东西之前该先还账）
    - [ ] 29-4. **绘制调用 3604 / 预算 1500，一帧 856 万个三角面**。按便宜到贵：① 查扫描件的 Mesh LOD 在游戏里是不是真的生效（隔离墩 ×147、木箱 ×110 占了一半多的面）；② 给重复最多的材质开 GPU Instancing；③ 生成的模型补 LOD（狗 1.75 万面 ×18 只、枪兵、水箱、集装箱）——`ArtImportRules` 对 `Assets/Art/Generated/` 关了自动 LOD，可以只对生物和实心件打开，或者在 `gen_props.py` 里多导一级减面的再配 `LODGroup`；④ 小件设剔除距离；⑤ 遮挡剔除；⑥ 一垛箱子合成一个网格。每做一样在包里重量一次。
    - [ ] 29-5. **贴花**：v0.9.7 把 `Dressing_GroundWear` 里压在障碍物底下、落在测试区里的去掉了（382 → 327）。还可以再减（现在每个贴花不管多远都画到 70 m）。
    - [ ] 29-6. **灯**：眼睛附近 11–12 盏（预算 ≤ 8，审查员说这个统计口径偏宽）、投影 4 盏（预算 ≤ 2）。先量同屏真正起作用的有几盏。
  - **C. 画面**（审查第 2 轮"必须改的"，按它排的先后；它的原文在 `ArtReview/2026-11-25_map/review_round2.md`）
    - [ ] 29-7. **没有来处的光、穿墙的光**：屋里不投影的灯会照到墙外的地上；撤离信标、EMP 拾取点这些还是直接发光的方块。每盏灯配灯具（台账里有泛光灯、安防灯、壁灯），靠墙的灯要么投影要么收范围。
    - [ ] 29-8. **A 区以外又空又黑**：新摆的地标（加油棚、岗楼、筒仓）没有一盏灯，是全黑的剪影；地面没有变化（都是同一张沥青），墙根和箱脚没有杂物。注意灯的预算（29-6）。
    - [ ] 29-9. 围墙贴图横向重复；实心的"建筑"是贴了墙图的方块（要门、卷帘、雨棚、管线）；集装箱侧面糊、顶面都是同样两道锈、蓝色太饱和；全图没有一处真正映得出灯的积水。
    - [ ] 29-10. **各角色的完成度**：狗没有毛、背面是一个团、没有尾巴、盾的背面是纯色圆片；枪兵的枪太小、纯黑；精英是平涂的方块机甲；队友是球关节的人偶、没有脸；无人机整机死黑、旋翼是实心圆盘、休眠的眼灯是青色（和"青 = 可处决"撞色）；第一人称的枪是长方体拼的、镜框太粗、枪尾是一大块纯色面。
    - [ ] 29-11. **还是灰盒的玩法物件**：撤离信标、着陆台、防守入口的标记、EMP 拾取点、撤离船、战利品箱、空投箱。
    - [x] 29-12.（已做）relay C 的通信塔一直是没换装的灰盒高柱 → 换成了格构铁塔；补了两个机位（`20_b_door`、`21_exfil_inside`）。
  - **D. 证据和流程上的缺口**
    - [ ] 29-13. **读招信号没有一张亮起来的图**（审查的红线之一）：要 Play Mode 里每种敌人在规定距离、亮处和暗处各一张；外加带 HUD / 手电 / 断电后的同机位图。现在的截图全是编辑模式下拍的。
    - [ ] 29-14. **bot 的最后一颗子弹打空**（见 §0c"验证"）：诊断的日志已经加了，下次打空看 `the shot stopped at:` 后面是什么。
    - [ ] 29-15. 没有任何动画。不买资源的前提下，最便宜的一步是程序动作：走路时身体上下颠、狗扑咬前压低、枪兵开枪时后坐——都在 `Visual` 这一层做，不碰逻辑根。
    - [ ] 29-16. `ART_BIBLE.md` §1 / §5 和 `ART.md` §4 在 v0.9.7 跟上了画风的决定，`ArtRef/` 也有了；`ART_PLAN.md` 和 `ART.md` 的其余部分（尺寸表、流水线）还没核对。
    - [ ] 29-19. **手感的其余候选**（用户只说"可以再优化一些"，没点名；v0.9.7 只做了枪模惯性和开镜小修）：后坐力曲线、命中反馈（命中标记 / 命中声）、移动的起停和冲刺转向、开镜快慢、换弹动作。**等他说是哪一样**，别自己铺开。
    - [ ] 29-17. 自检只看了"101 行、0 异常、`bodies`"，没有逐行和 v0.9.5 的读数对；真实按键路径（开镜、换弹、轮盘…）没人试过。
    - [ ] 29-18. 小事：`Assets/Art/Generated/rifle.fbx`（第一版步枪）现在没有东西引用它；`ProjectSettings/UnityConnectSettings.asset` 那处不明改动；包里的进程偶尔卡在退出上（原因没查）。
- [x] 30. **v0.9.7**——用户 2026-11-25 晚的原话："1画风先就这样2增加环境建筑，加一些类似的asset美化建筑，增加怪物数量，提高boss难度，手感还可以可以再优化一些"。都做了，细目和数值对照表在 `SPEC.md` 变更记录 v0.9.7：
  - [x] 30a. 画风入档（见 29-1）。
  - [x] 30b. 第四遍布局（`infill_layout.py`，+95 个障碍物，间距收紧到 4 / 4.5 m）；`gen_props.py` 第四批：水塔、门卫亭、管廊、垃圾箱、电缆盘；摞着的集装箱（`ArtKit` 里用两只 40 尺的拼）。
  - [x] 30c. 建筑的挂件（`gen_props.py dressing` → `dressing_buildings.fbx` → `ArtKit.DressingBuildings`）。**改了布局要重新生成它**（CLAUDE.md 里写了）。
  - [x] 30d. 敌人：巡逻 35 → 45（`infill_layout.py` 末尾的"第二批守卫"）；`director.capBase` → [8, 12, 15, 18]、`alarm.maxAwareThreat` → 30。用 `Tune.cs` 改的资产，`CombatConfig.cs` 的初始值同步了。
  - [x] 30e. boss：血量 2400、迫击炮 / 冲撞 / 机炮的冷却各缩一截、一次多召一只狗。伤害和预警时间没动。**狂暴线先试过 0.6**：bot 3 局（`build_v0971_*`）都没把它打到六成以下就全队倒了，拨回了 0.5，再跑的是 `build_v0972_*`。
  - [x] 30h. **鼠标灵敏度可调**（途中追加的一句："灵敏度给出可修改的范围，供玩家选择"）：`Core/LookSettings.cs`（倍率，存 PlayerPrefs）；范围 0.3–3.0、一格 0.1 在 `player.sensitivityMin / Max / Step`；`[` `]` 和反斜杠键在 `PlayerMotor`；HUD 右上角一行小字 + 调的时候右下角的刻度条；自检多了 `look` 一行（102 行）。用按键而不是滑条：没有设置菜单，HUD 的 `OnGUI` 只处理重绘事件。
  - [x] 30f. 手感：枪模惯性（`Weapon.ViewInertia`，`feel.view*`）、瞄具框做薄、枪托压低、开镜时枪退到 0.56 m。
  - [x] 30g. 新的检查脚本：`CheckArtCoverage.Run`（布局里哪些障碍物没有美术）、`DrawStats.Run`（绘制统计）。
  - 验证：自检 102 行跑完（多的一行是灵敏度的探针）、0 异常；bot 先试的那一档（狂暴线 0.6）3 局全负（186 s / 240 s / 212 s，都是倒地无人救，精英血量没下过 58%）；拨回 0.5 之后 3 局 2 胜 1 负（331 s 胜 A、257 s 胜 S；155 s 那局打掉了精英、12 s 之后倒地无人救）。精英从启动到被打掉用了 33 – 125 s。
- [x] 31. **调用轨迹 / 文档核对 / 交付包**（2026-11-25 傍晚 – 11-26，游戏本身没动）。他的两句原话：11-25 17:04 "把制作游戏的调用轨迹和所有调用文件都整理出来，复现成一套SOP"；11-26 "直接做且只进行两个任务：1检查handoff和spec，claude等文件是否更新，2然后把制作游戏的调用轨迹和所有调用文件和游戏本体都整理出来整合成zip给我"。**后一句把范围收窄了：做的是下面打勾的；没打勾的他没有再要，别自己接着做。**
  - [x] 31a. 调用轨迹：`AgentScripts/trace_calls.py` → `SOP_TRACE.md`（从会话记录和 git 历史生成：每种关键调用的次数、碰过的文件、按提交分段的轨迹、脚本清单）。11-26 补了两处展开：shell 函数的参数（原来有 70 次 `script run` 的入口认不出来，现在 0）、辅助脚本互相调用。它的局限写在 `SOP_TRACE.md` §1。
  - [x] 31b. 辅助脚本从 `/tmp` 搬进 `AgentScripts/sh/`（`7c452a5`），不再写死 `/tmp` 和项目路径；`.gitattributes` 里 `*.sh` 固定 LF。`errs.py` 的正则原件就是坏的（反斜杠在当初的 heredoc 里丢了），修了。**shell 脚本只过了 `bash -n`，没有从新位置真跑过**——两天里用户都在用编辑器。三个 python 小工具用造出来的输入跑过。
  - [x] 31c. 文档核对（11-26，拿资产和代码对的）。**改掉的过时处**：
    - `CLAUDE.md`：目录结构补了 `AgentScripts/sh/`、`SOP_TRACE.md`、`Editor/ArtImportRules.cs`；"反馈闭环"补了辅助脚本、`trace_calls.py`、`pack_zip.py` 和几份从没列过的脚本（`LookProbe` / `SmokeBuild` / `VerifyScaffold` / `VerifyTools` / `art/sheet.py` / `art/sky_stats.py`）；三处说错的——bot 的"最后一颗子弹"写的是 1/4（v0.9.3 起是 1/6）、"枪兵的激光"（v0.10 就去掉了，判定是 `IsAimingAt`）、Director 的模板写的三个（是四个，含枪兵）。
    - `SPEC.md`：§7.3"最后一颗子弹"里三处还写着 1/4 线 / 0.25；§6.8 的散兵预算和硬上限补了现在的数（[8, 12, 15, 18] / 30）；§13 的 M3 一行补了进度。
    - `ART.md` §6：流水线那张表照实际的改了（原表没有 `gen_props.py` / `ArtKit.Build` / `CheckArtCoverage` / `CharShots`，写着一个不存在的入口 `ArtIntake.Assign`，自检还是 101 行）。
    - 本文件：§0、§0c、§5 里"辅助脚本在 `/tmp` 下"的说法。
    - **对得上、没动的**：Unity 和各个包的版本；`CombatConfig.asset` 里 v0.9.7 的数（精英 2400 血和各项冷却、`capBase`、`maxAwareThreat`、灵敏度范围）以及 `CombatConfig.cs` 里同步过的初始值；布局（障碍物 632，巡逻 45 = 狗 22 / 枪兵 13 / 无人机 9 / 精英 1，`ArtSet` 114 行）；`ART.md` 的尺寸表（对的是自检 `bodies` 那一行）；自检 102 行；`RuntimeServices` / `ObstacleKind` / 命令行参数 / `DevSwitch` 和 `Tune` 的入口；文档里点到的文件都在（`Assets/Audio/` 是给以后留的规则，目录还没有）。
    - **没有逐条核对的**：SPEC 正文各节的全部数字（它开头就声明"以资产为准"；正文是一层层叠上去的，§4 / §6 / §7 里还留着当时的"硬上限 14 / 16 点""一次召唤 2 只狗"）；CLAUDE.md 里 bot 行为的每一句（只抽查了交战距离 20 / 32 m、瞄准误差、反应时间）；`ART_PLAN.md`（11-23 批准时的方案，留档）。
  - [x] 31d. 交付包：`python AgentScripts/pack_zip.py` → `C:/Users/Lenovo/FPS_gan_dist/FPS_gan_v0.9.7_<提交号>.zip`（约 1.1 GB、两千多个文件，打完自己校验 CRC）。里面四块：`1_call_trace/`（`SOP_TRACE.md`、git 提交历史、生成脚本）、`2_called_files/`（`AgentScripts/`、文档、子代理定义、还留着的一次性脚本）、`3_game/`（`FPS_gan_Windows/` 能直接玩的程序 + `FPS_gan_UnityProject/` 整个工程的已提交文件）、`4_evidence/`（bot 和自检的日志），顶层一份 `README.md`。**程序没有重打**：`Assembly-CSharp.dll` 是 11-25 16:14 编的，晚于最后改的代码（`GameHud.cs` 16:11），之后 `Assets/` 没有提交过改动。没放进去的：`.git`、`Library/`、会话记录、截图和审查用的图。
  - [ ] 31e.（他没再要）单独的一份 SOP 文档。
  - [ ] 31f.（他没再要）重放验证：Blender 全量重新生成后和已提交的 fbx 比、`infill_layout.py` 重跑后和 `Scaffold.cs` 比、编辑器里重跑 `ArtKit.Build` → `BakeNav.Run` 看工作区变不变。没做过，所以"照着能一模一样重做出来"这句话现在不能说。
  - [ ] 31g. 核对时看到、没处理的（要动 `Assets/`，当时用户在 Play Mode 里）：`CombatConfig.cs` 里 `elite.maxHP` 的 Tooltip 还写着"斩杀线 300 血、要打掉 1500"——2400 血时是 400 / 2000。只是注释，不影响数值。
- [x] 24.（评估已被采纳：第 25 条照它的顺序在做） **美术开工前还要改什么**（用户 2026-11-20 下午的提问，原话："深度思考在开始做游戏美术之前还有什么要改的"）。**这是评估，一件都没开工，等他挑**。查代码得到的事实和结论（只读地查的，没改任何东西）：
  - A 组：不先做，美术会返工或者丢。
    - A1 **场景文件是二进制的**。`Bootstrap.unity` 的 21 个历史版本全是二进制（工程设置是 Force Text；多半是 `NavMeshSurface.BuildNavMesh()` 造出来的 NavMeshData 嵌在场景里，把整个文件逼成了二进制——没有做实验确认）。后果：不能 diff、不能合并；`.gitattributes` 把 `*.unity` 标成 `text eol=lf`，git 会对它做换行转换——21 个版本我逐个核对过文件头里记的大小和实际大小，都一致、没坏，但那是因为内容里碰巧没有 `0D 0A` 这两个字节。用户手摆的美术会存进这个文件。修法：BakeNav 把 NavMeshData 另存成资产，场景变回文本；模型 / 贴图 / 音频上 Git LFS（现在 `.gitattributes` 里没有 LFS，工程里 0 个 prefab / 材质 / 模型资产）。
    - A2 **美术怎么挂到灰盒上没有定**。重建会删掉整棵 `Generated`；NavMesh 只烘 `Generated` 下的碰撞体，所以手摆在外面、带碰撞的美术 AI 是看不见的。要定：功能性的东西（墙、掩体、高台、relay、敌人）走"按种类 / 标签换外观 prefab"（路径进 `AssetRefs`，重建不丢），纯装饰手摆在 `Generated` 外面而且不带碰撞；外加一个"隐藏灰盒的渲染、保留碰撞"的开关。
    - A3 **外观和逻辑绑在一起**。AI 脚本按名字找 `Head` / `Eye` / `Vent` / `Lamp` / `Beam` / `Barrel` 这些方块、用 MaterialPropertyBlock 直接改发光（11 个脚本）；死亡和倒地是把整个物体放倒；10 个脚本在运行时自己 `CreatePrimitive` + `Shader.Find` 造方块和材质（弹道、预警圈、弹孔、空投箱、战利品箱、撤离船…）；全工程没有一个 Animator。换模型之前要先定"外观接口"：每种角色要哪些挂点和信号灯、每个状态多长（狗前摇 0.8 s / 弹反窗口 0.4 s、枪兵瞄准 0.6 s、精英冲撞蓄力 1.1 s…动画必须对上这些数）。
    - A4 **断电和烘焙光照冲突**。SPEC §12 的低档写"烘焙光照"，但断电是运行时关掉 11 盏点光、月光 ×0.45（`BlackoutController`），烘焙的灯关不掉；重建场景也会让烘焙作废。另外"看着亮"和"算不算亮"是两回事：`SquadLight.IsLit` 在断电后只认手电和撤离信标的 LightZone，三盏不断电的灯里两盏红色应急灯看着亮、玩法上算暗。做灯光美术前要先定方案并让用户确认 v0.10 的光照基线（第 17 条）。
    - A5 **从没在编辑器外跑过**。没有 `Build/` 目录，文档里也没有打包的记录；Build Settings 第一个场景是模板的 `OutdoorsScene`（`BuildScript.BuildWindows` 自己指定了只打 Bootstrap）；12 处运行时 `Shader.Find("HDRP/Lit" / "HDRP/Unlit")`——Unlit 如果没有被任何进包的材质引用会被裁掉；HUD 的中文靠系统字体。先打一个冒烟包。
  - B 组：决定"要做哪些美术"的拍板。B1 玩法冻结：v0.6 起每一版都是"待确认"，`main` 还停在 m1.5，这两天改了 4 版——试玩 v0.9.4 → 合并打标签 → 冻结布局和尺寸表（跳 0.7 / 掩体 1.1 / 门 ≥ 2.5 / 屋顶 ≤ 3.5 / 高台 1.2 / 无人机 4 m），定要不要起伏的地面、手枪 / 标记 / 支援位技能做不做。B2 风格和性能预算：780M 核显 + HDRP，现在全是方块 110 fps；先做性能样板（一个带骨骼的角色 × 25 + 一小块场景）再定面数和贴图预算。B3 敌人全是机器人，可以做成刚体零件 + 代码动画，绕开骨骼动画；机器狗的四足是最难的（Mixamo 不支持），先定做法。B4 无人机不避障，4 m 以上只能放细烟囱——想要高楼天际线得先定是加避障还是只放外圈。B5 第一人称枪模现在是世界里的方块（会穿墙、吃场景灯），做枪和手之前定渲染方式。B6 读招信号清单（狗头闪白、无人机红灯、红圈、冲撞通道、散热口、光柱）写成规范。
  - C 组：可以和美术并行。HUD（1184 行 IMGUI）和音效（代码合成）按计划 M3 换；地图边界是 4 m 的墙、250 × 250 大半是空地，要定远景怎么收边；补给箱顶 0.7 m 和跳 0.68 m 只差 2 cm。
  - 我建议的顺序：他试玩 v0.9.4 并拍板 → A1 + A5（小、不改玩法）→ A2 + A3（外观接口）→ A4 的方案原型 + B2 的性能样板 → 他定风格和资产来源 → A 区做一小块样板。
- [x] 23.（他试玩了，答复"试玩现在可以"；①–③ 里没拍板的几件仍然留在 SPEC §15）**等用户试玩 v0.9.4**（2026-11-20 14:20 起）。他试玩之前不要自己开新的大块工作；他只说"继续"而没有新的反馈时，停下来问他下面的事，不要自己挑一件开工。
  - ① 要他拍板的（SPEC §15 里各有一行）：v0.9.3——"子弹数值"我把重机枪的单发伤害和弹药量都降了，boss 只加了数值没加新招，磁轨炮没动（8 发仍够一个人打到斩杀线）；v0.9.4——高台只有 1.2 m、敌人上得来，没有做起伏的地面，怪物加的是总量。v0.9.2 留下的：最后一颗子弹的细节、队友躲枪兵 / 无人机之后是不是太安全、保护模式、打击感的幅度。
  - ② 没有数据的：新建筑和高台好不好用（bot 不进屋、不上高台；高台上的战斗没有人打过）；boss 对真人够不够难（bot 7 局里输了 2 局，都输在精英战里连着吃炮）。
  - ③ 他说的"使这个游戏变得更有趣"——我在当次汇报里给的建议（都没开工，等他挑）：a. 给 boss 加一个新招式而不是再加数值（比如狂暴后的"过载冲击波"要跳起来躲——让新加的跳跃有用）；b. 击杀播报 + 连杀计分（一直有回报，结算多一个分数）；c. 开局词条三选一（永夜 / 狗潮 / 断粮，SPEC §4.4 写过，每局不一样）；d. 高台和屋子用起来：在高台上放补给 / 把一个空投落点引到那边，让人有理由去。
  - ④ 第 17 条：除手电以外的"灯光太亮了" + v0.10-1 画面基线收尾，等他说可以动画面。`Scaffold.cs` 里 Exfil 那盏灯我改回了 400（资产里一直是 400；v0.10-1 想降到 260 没生效），免得这次套用布局时顺带改了画面。
- [x] 20. （**已被第 21 条取代**：他当天中午就试玩了并给了反馈；下面 ① 里没被第 21 条覆盖的几件仍然待他拍板。）**等用户试玩 v0.9.2**（2026-11-20 11:55 起）。他试玩之前不要自己开新的大块工作；他只说"继续"而没有新的反馈时，停下来问他下面的事，不要自己挑一件开工。
  - ① 要他拍板的（SPEC §15 里各有一行）：**最后一颗子弹**的细节（零散布、穿过小怪、没有时间限制、打在哪都算、0.6 s 保险）和难度方向（给一发还是两发、踉跄多久）；**空投的强度**（bot 拿着磁轨炮 14–48 s 就把精英打到 1/4 线，精英战现在对 bot 很短）；**队友躲枪兵 / 无人机**之后是不是太安全了；保护模式要不要在散热口暴露时也打精英；打击感的幅度（全在 `CombatConfig.feel`）；v0.9.1 留下的那几条（规则表、Z X C V B、跳 0.7 m、队友手电）。
  - ② 第 17 条：除手电以外的"灯光太亮了" + v0.10-1 画面基线收尾，等他说可以动画面。
  - ③ 他 11-19 问过"什么时候开始美化"：我当时的回答留在第 18 条 ④ 里。其中"被跳过的玩法做不做"现在的状态：拖拽已删；空投做成了强力武器（原文的"三选一战术包"没做）；手枪、标记 / callout、支援位技能仍然没做，也没人提。
  - ④ 没有真人试过的：最后一颗子弹"打空"的那条路（只有自检走过）；新按键 1 / 2 / 3 切枪、V 保护；镜头震动和枪口那盏灯的手感。
- [取消] **v0.10-2 打击感（镜头震动 / 枪口闪光 / 敌人死亡碎片）、v0.10-3 击杀播报 + 连杀计分**——是我从 "make it more fun and make it more interesting and attractive" 拆出来的，一行代码都没写。用户 2026-11-19 12:40 的指示把它们取消了。**不要自己去做，除非用户再提。**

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

2026-11-25（v0.9.6）留下的——完整的清单是 §3 第 29 条，这里只记"现在就是坏的 / 不对的"：

- **设定和画面对不上**：SPEC 和代码里还叫"机器狗"、EMP 是"机器人克星"，画面上狗是柴犬蛙、枪兵是黄色的胖子。
- 新枪的弹药屏是装饰，不显示真的弹药数；打的还是原来步枪的数值和声音。
- 角色没有任何动画；死亡 / 倒地还是把整个根放倒（占位表现）。
- 撤离信标、着陆台、入口标记、EMP 拾取点、撤离船、战利品箱、空投箱还是发光的方块。
- **精英被流弹提前吵醒**（v0.9.7 的 bot 日志里见过：开局 19 s / 41 s 就 `[ELITE] woke (hit) hp=2394`，掉的 6 点正好是一发步枪打在护甲上）。出生点、A 的南门和北门、relay C、精英的岗位都在 x = 0 这条线上，步枪射程 150 m；敌人多了之后往北开的枪也多了，之前的日志里都是 `woke (proximity)`。它醒了之后威胁点上限一直乘 0.3，等小队走到 C 时它的各种首次延迟也早过了。**没有处理**——要不要让它只被近处的攻击吵醒，等用户定。
- **性能的账越欠越多**（v0.9.7）：批次 3991 / 预算 1500。帧率还够，但用户每次都要"再多一些"——下次再加之前先做 §3 第 29 条 B 组。
- 枪模的惯性（v0.9.7）没有人试过；觉得晕或者碍事就把 `feel.viewSwayPerDegPerSec` / `viewBobAmount` / `viewLandDip` 调成 0。
- 水塔（9 m）、摞着的集装箱（5.2 m）也高过无人机的最低飞行高度；新配的无人机巡逻线避开了高过 7.5 m 的东西，俯冲追人时仍然可能穿过去。
- 岗楼（6 m）、筒仓（7 m）、烟囱和铁塔高过无人机的最低飞行高度 4 m：它巡逻在 8 m 过得去，俯冲追人时可能穿过去（烟囱一直是这样）。离无人机巡逻线不到 3 m 的有三处：`WS_Chimney`、`IFChim_1`、`C_Mast`（都是 12 m 的）。
- 一组建筑里面有些半米到一米宽的缝（机器之间、矮墙和筒仓之间），人挤得进去而狗的导航进不来——第一遍就有，没有逐个清；第四遍间距收紧之后建筑群之间最窄 4 m。
- `Assets/Art/Generated/rifle.fbx` 没有东西引用了。

2026-11-19 v0.10 留下的（**灯光那几条在 v0.9.6 的灯光重做里一并处理了**；其余的没动）：

- **月光投影和新加的 6 盏灯对帧率的影响没有量**。`SceneBuilder.BuildMoonlight` 的注释写着"本机核显实测帧率见 SPEC 变更记录 v0.10"，这条记录不存在。
- 性能预算写的是"实时灯同屏 ≤ 8"；场景里现在有 14 盏点光 + 2 盏方向光 + 3 支手电 + 船灯，同屏有几盏没有核对过。
- 枪兵去掉特效是照用户原话做的，有三个副作用要他试玩时确认：警觉度上升时面罩不再变色（潜行时看不出它起没起疑）；被 EMP 瘫痪（= 可以处决）从闪烁的亮青变成不动的暗青；瞄准的预警只剩 HUD 的一行字和一声提示音。
- 文字过时、行为没变：自检 `gunner C` 的期望文字里还写着 "walking sideways from the laser"；CLAUDE.md 讲 bot 的那段还写"枪兵的激光指着自己时横着走"（判定用的是 `IsAimingAt`）。
- CLAUDE.md 还没跟上：目录结构里没有 `Core/HdLight.cs`、`Data/LookProfile.asset`、`AgentScripts/Look.cs` / `LookProbe.cs`；"代码里建灯只走 `HdLight.Add`"、"`LevelConfig.lights` 的强度是坎德拉"、"`Look.Apply` 会覆盖手调"这三条规矩没写进去；`BakeNav` 的说明里没有 LookProfile。SPEC 没有 v0.10 的条目。（2026-11-26 核对：CLAUDE.md 的目录结构里现在有 `HdLight`、`LookProfile.asset`、`Look.cs`；`LookProbe.cs`、"点光的强度是坎德拉"、"`Look.Apply` 会覆盖手调"这次补进去了。SPEC 仍然没有单独的 v0.10 条目，灯光重做记在 v0.9.6 的变更记录里。）
- `Screenshots/` 里的 `selftest_*.png` 现在是 2026-11-19 下午最后一次整套自检截的：散热口、弹反闪白、标记方块、手电都是新值；Bloom 还是旧值（`Look.Apply` 没跑）。

2026-11-19 下午 v0.9.1 留下的：

- **bot 3 局全输在撤离段**（守信标或者登船窗口里全队倒地），v0.9 是 2 胜 1 负。是不是今天的改动造成的没查清——§3 第 18 条 ①。
- 帧率中位数从 112–118 掉到 104–106。v0.9 之后动过渲染的只有 v0.10 的画面基线，没有单独量是哪一样占的。
- 新按键（空格跳、F 猛击 / 弹反 / 处决、Z X C B 下指令）和轮盘都没有真人试过。
- 跳 0.7 m 上不了任何掩体：这是我定的，用户原话只有"增加 space 跳跃"。
- F 原来在 SPEC 里留给"拖拽倒地队友"（没做），现在给了猛击；V 空着。
- 队友的手电跟着主视角的一起从 3600 降到 900 cd（同一个配置数），用户点名的只是主视角。
- bot 在登船窗口里会连着去扶同一名刚被扶起（30 血）又倒下的队友，把时间耗光（第 3 局就是这么输的）。M2d 给它加过"登船前先算时间"，这种"扶起来马上又倒"的情况没算进去。

## 5. 操作须知（完整版在 CLAUDE.md）

- 编译：`unity command "script recompile"` → 等约 35 s → `unity command "script recompile_status"`。命令名带空格必须加引号。
- 开关：`unity command "script run" --file AgentScripts/DevSwitch.cs --entry DevSwitch.Set --args '[自检, bot]'`。两个不能同时开；**每跑完一组立刻都关**。bot 切 B、C 的顺序：`DevSwitch.Order --args '["BC"]'` / `'["CB"]'`，用完改回 `'[""]'`。
- 重建场景：`... --file AgentScripts/BakeNav.cs --entry BakeNav.Run`。改布局先跑 `... --file AgentScripts/Scaffold.cs --entry LevelData.ApplyToAsset`。
- 调数值：`... --file AgentScripts/Tune.cs --entry Tune.Set --args '["dog.chaseSpeed", 9.5]'`，改完同步 `CombatConfig.cs` 里的初始值。
- 自检现在 102 行、约 6 分半（`bash AgentScripts/sh/selftest.sh 380 "."`），Console 搜 `[SELFTEST]`，另存几张带 HUD 的截图到 `Screenshots/selftest_*.png`；bot 一局 3–5 分钟（`bash AgentScripts/sh/botsum.sh 320`，放后台跑），日志在 `Autoplay/run_*.log`。
- **Play Mode 运行期间不要改 `Assets/` 下的文件**（会触发重编译，把 Play Mode 踢掉）；文档和 `AgentScripts/` 可以改。
- 辅助脚本在 `AgentScripts/sh/`（2026-11-25 从 `/tmp` 搬进了版本库，不会再丢；上面 §3 的旧条目里写的 `/tmp/xxx.sh` 指的就是它们）：`readlog.py`、`rstatus.py`、`selftest.sh <秒> <grep>`、`botrun.sh`（全量日志，**别直接输出**；自己开关 bot 开关，发现已在 Play Mode 会拒绝）、`botline.sh`（摘要）、`botsum.sh`（最省，优先用）。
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
- **2026-11-19 上下文又耗尽了一次**：10:41–11:37 连着做画面（6 轮改代码和重编译、5 次重建场景、两遍自检，一次读了 6 张截图），中间没有存档也没有提交；11:37 起每一轮都是空响应，用户连发多次"写交接文档"都没有得到文件。补三条纪律：① 用户一句宽泛的话、我自己拆出来的大块工作，开工前先提交、先在本文件 §3 里立条目，每做完一轮验证就存一次；② 用户说"写交接"或"停止"时，第一个动作就是写本文件，不要先去读状态、跑命令（上次就是先读了本文件全文和几条命令的输出，没轮到写就又空响应了）；③ 截图读进上下文很占地方，一轮只看最关键的一两张。
- **画面相关的操作**（v0.10 起）：代码里建灯只用 `HdLight.Add`；查灯的实际单位和强度用 `... --file AgentScripts/LookProbe.cs --entry LookProbe.Lights`；改画面基线 = 改 `AgentScripts/Look.cs` 里的数 → `... --entry Look.Apply`（**会覆盖用户在 Inspector 里对 `LookProfile.asset` 的手调**，跑之前先看资产有没有手改）；改灯的摆放和强度 = 改 `Scaffold.cs` 的 `cfg.lights` → `ApplyToAsset` → `BakeNav.Run`。编辑模式下看效果：`unity command "capture game_view" --output-path Screenshots/xxx.png`。
- **一条 Bash 命令只跑一局 bot / 一遍自检**（2026-11-19）：Bash 的超时上限是 10 分钟，后台跑也一样。我把三局 bot 串在一个 `for` 里（约 15 分钟），发现之后只能中途杀掉——杀掉的那一刻 bot 开关是开着的、编辑器在 Play Mode 里，要立刻手动 `editor.playmode stop` + `DevSwitch.Set '[false, false]'`。
- **bot 跑到一半没了日志，先看 `Editor.log`**：2026-11-19 14:49 第 4 局跑到 55 s 就没有新日志了，`botsum.sh` 干等了 480 s。`Editor.log` 里是 `Loaded scene 'Temp/__Backupscenes/0.backup'`——Play Mode 被正常退出了，不是我的脚本停的（多半是用户在编辑器里按了停止）。这种时候那一局不算，也不要马上再开一局去抢编辑器。
- Git Bash 的 `/tmp` 在 python 代码里不通（`open('/tmp/x')` 会去找 `C:\tmp`）：临时文件的路径用命令行参数传进去（`python - /tmp/x <<'EOF'`，`sys.argv[1]`），或者干脆用 Edit 工具。
- **美术流水线的命令**（2026-11-25）：全在 CLAUDE.md"美术是怎么接进来的"里。Blender 在工程外：`C:/Users/Lenovo/FPS_gan_tools/blender-4.2.23-windows-x64/blender.exe`。临时的补丁脚本和预览图在 `Temp/art/`（会丢）。
- **包里跑自检和 bot 的辅助脚本**（也在 `AgentScripts/sh/` 下）：`botbuild.sh <标签>` = 包里跑一局 bot（1080p 窗口）、把日志拷成 `Autoplay/build_<标签>.log`、打印结果和帧率的最低 / p10 / 中位数；`verify_all.sh <标签>` = 整套自检 + bot 3 局顺着跑（约 25 分钟，后台跑，`timeout` 给 45 分钟——**后台命令的超时可以超过 10 分钟**，下面那条"一条 Bash 只跑一局"是前台的限制）；`verify_one.sh <标签>` = 自检 + 1 局。每一步之后等进程退出，卡住的按"命令行带 `-quitwhendone`"认出来再结束。
- **美术审查**：`art-supervisor` 子代理，提示里只给证据包目录和里面有什么，别替画面说话。它一轮约 8 分钟、要看 40 多张图。
- **2026-11-20 16:06 会话又断了一次**（多半还是上下文耗尽：那份会话记录有 17 MB，一个下午连着做了 v0.9.3、v0.9.4、美术管线第 1、2 步，又开了第 3 步）。前两步是提交过的，丢的只有第 3 步的半截，但工作区被留在了编译不过的状态，用户没法进 Play Mode。补两条纪律：① 做完一个提交、要开下一大步之前先看上下文还剩多少，不够就停在提交点上更新本文件，不要开新的一步；② 跨文件的改动先写被引用的定义（这次缺的是 `SquadMate.CenterHeight`），再改用到它的地方，这样断在哪一步都还能编译。
