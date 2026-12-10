# F1 Game Break Point

一台单座方程式赛车的手机端赛车 Demo。目标不是完整游戏，而是把 **F1 25 / Monoposto 那种手感**用 Unity 自己实现一遍：能开、能感觉出下压力、能雨天打滑、能换档。

Unity 2022.3.19f1 · URP · iOS 竖屏 · 单人开发 · 工程代号 `Break Point`

![F1 Game Break Point](docs/images/hero.png)

## 截图

| 开始面板 | 雨战追车 |
|---|---|
| ![开始面板](docs/images/menu.png) | ![雨战追车](docs/images/race-rain.png) |

| 涂装贴花 | 动态刹车线 |
|---|---|
| ![涂装贴花](docs/images/livery.png) | ![动态刹车线](docs/images/braking-line.png) |

## 下载

| 包 | 说明 |
|---|---|
| **[BreakPoint.ipa](https://github.com/sk2618-art/F1-game-break-point/releases/download/v0.315/BreakPoint.ipa)** | iOS 真机安装包，73MB，**未签名**。用 Xcode / AltStore / Sideloadly / TrollStore 自备 Apple ID 签名后安装（iOS 16.0+，竖屏） |
| **源码** | 右上角 `Code → Download ZIP`，或 `git clone` 后按下面「跑起来」构建 |
| **Mac 版** | 仓库里不含成品 `.app`，用 Unity 打开工程直接 Play，或按「跑起来」命令行出包 |

ipa 里是同一个工程 Release 构建，`bundle id = com.breakpointstudio.breakpoint`，装到手机上就是演示视频里那个画面。

## 手感是怎么做的

不是调参调出来的，是分层叠出来的。核心几层：

- **下压力曲线**：低速和高速用两套刹车 G 与横向 G（`brakeGLow=17` / `brakeGHigh=53`，`latGLow=1.9` / `latGHigh=4.6`），速度越高越"粘"，这是 F1 和街车最根本的区别
- **侧向自由 + 自动回线**：`selfCenter=0.55`，松方向时车会自己往走线方向回，但不硬拽
- **刹车非线性**：踏板输入走 `pow(brake, 1.55)`，前 30% 很轻，后段才咬死
- **前轮抱死与 trail braking**：重刹到底会推头，带着刹车入弯才有转向
- **车身姿态**：加减速俯仰、路肩 Perlin 抖动、追车相机按速度外扩 FOV
- **轮胎温度与磨损**：温度偏离工作区间、磨损累积都会削抓地

转向默认走陀螺仪（`Input.acceleration.x`，`gyroFullTilt=0.26g`，死区 0.035，带开机零点采集和慢跟随防漂），屏幕上可开关"自动转向"。

## 雨天

三件套，缺一个就不像：

- **细雨丝**：屏幕空间速度拉伸，600 条/秒，不要让雨丝"站"在空气里
- **屏幕水珠**：560 颗微珠 + 三档尺寸，78% 分布在屏幕边缘，透明真实水珠（不是白点）
- **湿路面**：水洼遮罩控制反射，沥青压到黑灰 `(0.22, 0.23, 0.26)`，光滑度 0.92，加不规则反光模拟积水

雨天抓地下降，打滑时是**横向甩尾**（约 58° 峰值横摆后回正），不是翻车翻滚。

## 声音

8 档，按转速比换档。降档是"连降 + 补油 blip"：机械声降调 + 130ms 的短促补油，按真车逻辑做，不是同一个音高重复。

## 涂装

1024² 的 8×8 贴花图集（车号 / 车手缩写 / 国旗 / 赞助标），平面贴片贴在车壳实测表面坐标上；漆面着色器做了分区光滑度、金属颗粒和清漆高光。

## 目录

```
Assets/
  F1BrakeDemo/
    Scripts/          # 车辆、AI、相机、输入、音频、视觉特效
    Shaders/          # Livery（漆面）、LiveryDecal（贴花）、湿路面
    Resources/        # 贴花图集、音频、轮胎贴图
  StreamingAssets/
    Tracks/           # 8 条赛道的样条与控制点（json）
    AMR23.glb         # 车辆模型（54MB）
  Editor/             # BuildMac / BuildiOS
docs/images/          # README 配图
```

入口是 `DemoBootstrap`：空场景挂一个组件就能生成完整闭环（赛道、车辆、AI、计圈、结算）。

## 跑起来

Unity Hub 打开本目录（2022.3.19f1），打开 `Assets/F1BrakeDemo/Demo.unity` 直接 Play。

命令行出 Mac 包：

```bash
/Applications/Unity/Hub/Editor/2022.3.19f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -quit -projectPath "$PWD" -executeMethod BuildMac.Build \
  -logFile ./build_mac.log
```

出 iOS 真机包：`BP_IOS_TEAM=<你的 TeamID>`，执行 `-executeMethod BuildiOS.Build`，Xcode 工程导出到 `Builds/iOS`。

## 调试参数

启动参数可以直接跳到某个状态：

`-tt`（计时赛）`-race`（正赛）`-auto`（自动转向）`-rain`（雨天）`-chase`（追车视角）`-photo` / `-photol`（拍照机位）`-spin`（强制甩尾）`-crash` `-track <id>` `-driver <idx>` `-steer <float>`

## 二次创作

**欢迎拿去改。** 代码用 MIT，随便 fork、改、商用、做成你自己的游戏，不用问我。

只有一条要求：**别把 `Assets/StreamingAssets/AMR23.glb` 当自己的作品发**。这个车模是第三方资源，仅用于本机开发验证，版权不在我这儿。你要发布自己的版本，换成自己的模型（或者 Blender 里拉个方块车先跑通逻辑也行），其余代码和逻辑全部可以带走。

如果你基于它做出了东西，欢迎开个 issue 告诉我，我想看看。

## 打赏

这套东西是下班后一点点磨出来的——手感那五层改了三百多个版本才勉强像 F1。如果你觉得有用，或者单纯想让它继续更新，可以请我喝杯咖啡：

| 微信 | 支付宝 |
|---|---|
| *（收款码待贴）* | *（收款码待贴）* |

不给也完全没关系，代码照用。

## License

代码 MIT（见 [LICENSE](LICENSE)）。`Assets/StreamingAssets/AMR23.glb` 与 `Resources/Audio` 下的音频为第三方素材，不在 MIT 覆盖范围内，仅授权在本仓库内用于演示。
