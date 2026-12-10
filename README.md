# Break Point

一台单座方程式赛车的手机端赛车 Demo，按 F1 25 / Monoposto 的手感与视觉方向做的自研版本。Unity 2022.3.19f1，URP，目标 iOS 竖屏。

## 现在有什么

- **手感分层**：速度相关的下压力曲线（低速/高速刹车 G 与横向 G 分离）、侧向自由与自动回线、刹车踏板非线性、前轮抱死与 trail braking、车身俯仰、路肩 Perlin 抖动、追车相机 FOV 外扩、轮胎温度与磨损反噬抓地。
- **陀螺仪转向**：读 `Input.acceleration.x`，带死区、开机零点采集与慢跟随防漂，屏幕上可开关"自动转向"。
- **雨天三件套**：细雨丝（屏幕空间速度拉伸）、屏幕水珠（三档尺寸、向边缘聚集）、湿路面（水洼遮罩 + 湿态色 + 高光滑度 + 反光 emission）。
- **打滑甩尾**：雨天失控时车头被甩向一侧、整车横向滑出（约 58° 峰值横摆后回正），不再翻滚。
- **引擎音频**：8 档，换挡按转速比触发；降档是"连降 + 补油 blip"（机械声降调 + 短促补油），按真车逻辑做。
- **涂装系统**：1024² 8×8 贴花图集（车号 / 车手缩写 / 国旗 / 赞助标），平面贴片贴在车壳实测表面坐标上，配合自定义漆面着色器（分区光滑度 + 金属颗粒 + 清漆高光）。
- **程序化赛道**：闭环样条 + 路面/路肩/护栏/看台生成，8 条赛道数据在 `Assets/StreamingAssets/Tracks/*.json`。

## 目录

```
Assets/
  F1BrakeDemo/
    Scripts/          # 车辆、AI、相机、输入、音频、视觉特效
    Shaders/          # Livery（漆面）、LiveryDecal（贴花）、WetRoad 等
    Resources/        # 贴花图集、音频、轮胎贴图
  StreamingAssets/
    Tracks/           # 赛道样条与控制点数据（json）
    AMR23.glb         # 车辆模型（54MB，单独提交）
  Editor/             # BuildMac / BuildiOS 构建脚本
```

主要入口是 `DemoBootstrap`：空场景挂一个组件就能生成完整闭环（赛道、车辆、AI、计圈、结算）。

## 跑起来

用 Unity Hub 打开本目录（2022.3.19f1），打开 `Assets/F1BrakeDemo/Demo.unity` 直接 Play。

命令行构建：

```bash
/Applications/Unity/Hub/Editor/2022.3.19f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -quit -projectPath "$PWD" -executeMethod BuildMac.Build \
  -logFile ./build_mac.log
```

iOS 真机包：`BP_IOS_TEAM=<你的 TeamID>` 后执行 `-executeMethod BuildiOS.Build`，导出 Xcode 工程到 `Builds/iOS`。

## 调试参数

启动时追加命令行参数：`-tt`（计时赛）、`-race`、`-auto`（自动转向）、`-rain`、`-chase`、`-photo` / `-photol`（拍照机位）、`-spin`（强制甩尾）、`-crash`、`-track <id>`、`-driver <idx>`、`-steer <float>`。

## 说明

车辆模型与音频仅用于本机开发验证，未取得任何商业授权，仓库保持 private，不用于分发。
