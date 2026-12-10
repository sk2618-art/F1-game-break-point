using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 入口：搭场景（光/相机/UI）→ 开始面板（选车手 + 模式）→ 生成赛道与 4 台车 → 比赛 → 结算。
/// P0/P1 的 HUD、路肩、车损、计时赛、单视角、光照、AI 攻防都在这一层串起来。
/// </summary>
public class DemoBootstrap : MonoBehaviour
{
    [Header("比赛")]
    public int raceLaps = 5;
    public int timeTrialLaps = 5;

    [Header("赛道")]
    public float roadHalfWidth = 7f;
    public float kerbWidth = 1.2f;
    public float barrierExtra = 0.8f;
    public int samplesPerSegment = 18;

    [Header("相机")]
    public float camFov = 44f;

    // ---- 场景引用
    Transform _worldRoot;
    Transform _raceRoot;
    TrackSpline _track;
    Camera _cam;
    Light _sun;
    Canvas _canvas;
    GameObject _hudRoot;
    GameObject _startPanel;
    GameObject _resultPanel;
    RaceHUD _hud;
    RaceManager _race;
    CarController _player;
    RainScreenFX _rainScreen;
    Vector3 _lastPlayerPos;
    RainWorld _rainWorld;
    bool _argRain, _argCrash, _argSpin, _argShard;
    float _lastDebrisT, _fxArgT;
    PlayerBrakeInput _input;
    float _debugSteer;
    List<CarController> _cars = new List<CarController>();
    DriverPreset _selectedDriver;
    Text _modeHint;
    Text _weatherLabel;    // 首页天气按钮文字
    Text _tyreText;
    Text _trackText;
    Text _diffLabel;
    Text _biasLabel;
    GameObject _tyreDrawer;
    Text _pitHintText;
    Text _crashToast;
    float _crashTimer;
    bool _debugAutoThrottle;
    bool _debugPhoto;          // -photo：冻结全场 + 固定 3/4 机位，用于验收涂装
    bool _debugPhotoLeft;      // -photoL：同一机位但换到车身左侧
    bool _argChase;            // -chase：开局直接 T-Cam（看车尾扬水用）
    bool _argBlView;           // -blview：俯视全赛道，验收动态刹车线着色
    float _debugPitAt;
    ChaseCamera _camRig;
    Image _trackMap;
    Text _trackMeta;
    Image _carShot;            // 首页车款大图
    Text _carLabel;            // 车款/车队文字
    Text _carHint;             // 车款序号提示
    Text _driverLabel;         // 车手名
    Text _driverCountText;     // 车手序号
    int _driverIdx;
    int _driverDebug = -1;
    List<DriverPreset> _teamDrivers = new List<DriverPreset>();
    int _carIndex;
    int[] _carTeams = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
    Text _hudDiffLabel;
    Text _hudBiasLabel;
    float _otToastCd;
    float _otDebugT;
    Button camToggle;
    Button autoSteerBtn;
    Text autoSteerLabel;
    bool _inRace;

    static Sprite _white;

    void Start()
    {
        // 场景里序列化的旧值会覆盖代码默认值，这里强制 5 圈（竞速/计时都是 5 圈）
        raceLaps = 5;
        timeTrialLaps = 5;
        RaceConfig.Laps = raceLaps;
        Sfx.Init();
        Debug.Log("[Screen] " + Screen.width + "x" + Screen.height + " dpi=" + Screen.dpi
                  + " safe=" + Screen.safeArea);
#if UNITY_STANDALONE
        Screen.SetResolution(450, 800, FullScreenMode.Windowed);
        Screen.MoveMainWindowTo(Screen.mainWindowDisplayInfo, new Vector2Int(0, 40));
#else
        Application.targetFrameRate = 60;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
#endif
        SetupScene();
        BuildHud();
        BuildStartPanel();
        ParseFxArgs();
        TryAutoStartFromArgs();
    }

    // 打包后可直接 `open F1BrakeDemo.app --args -tt` 跳过开始面板（便于自动化验证）
    void TryAutoStartFromArgs()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        RaceMode? mode = null;
        int driverIdx = 0;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].ToLowerInvariant();
            if (a == "-tt" || a == "-timetrial") mode = RaceMode.TimeTrial;
            else if (a == "-race") mode = RaceMode.Race;
            else if (a == "-driver" && i + 1 < args.Length) int.TryParse(args[i + 1], out driverIdx);
            else if (a == "-auto") _debugAutoThrottle = true;
            else if (a == "-steer" && i + 1 < args.Length) float.TryParse(args[i + 1], out _debugSteer);
            else if (a == "-chase") _argChase = true;
            else if (a == "-blview") { _argBlView = true; BrakeLineFX.DebugSpeed = 62f; }
            else if (a == "-photo") _debugPhoto = true;
            else if (a == "-photol") { _debugPhoto = true; _debugPhotoLeft = true; }
            else if (a == "-pittest") _debugPitAt = 3f;
            else if ((a == "-track" || a == "-circuit") && i + 1 < args.Length)
            {
                if (!TrackLibrary.IsLoaded) TrackLibrary.Load();
                TrackLibrary.SelectById(args[i + 1].ToLowerInvariant());
                if (_trackText != null) _trackText.text = "赛道：" + TrackLibrary.SelectedName;
                RefreshTrackMap();
                RefreshTrackMeta();
            }
        }
        if (mode == null) return;
        RaceConfig.Mode = mode.Value;
        RaceConfig.Laps = mode.Value == RaceMode.TimeTrial ? timeTrialLaps : raceLaps;
        doctorIdxClamp(ref driverIdx);
        OnDriverSelected(DriverDatabase.All[driverIdx]);
    }

    void doctorIdxClamp(ref int i)
    {
        if (i < 0) i = 0;
        if (i >= DriverDatabase.All.Count) i = DriverDatabase.All.Count - 1;
    }

    static Sprite White
    {
        get
        {
            if (_white == null)
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.SetPixel(0, 0, Color.white);
                tex.SetPixel(1, 0, Color.white);
                tex.SetPixel(0, 1, Color.white);
                tex.SetPixel(1, 1, Color.white);
                tex.Apply();
                _white = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));
            }
            return _white;
        }
    }

    // ------------------------------------------------------------------ 场景

    void SetupScene()
    {
        _worldRoot = new GameObject("F1_Demo_World").transform;

        if (Object.FindObjectOfType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        // 太阳
        GameObject sunGo = null;
        foreach (Light l in Object.FindObjectsOfType<Light>())
        {
            if (l.type == LightType.Directional) { _sun = l; sunGo = l.gameObject; break; }
            l.enabled = false;
        }
        if (_sun == null)
        {
            sunGo = new GameObject("Sun");
            _sun = sunGo.AddComponent<Light>();
            _sun.type = LightType.Directional;
            _sun.shadows = LightShadows.Soft;
        }
        _sun.transform.SetParent(_worldRoot, false);
        _sun.transform.rotation = Quaternion.Euler(50f, 35f, 0f);
        _sun.intensity = 1.45f;
        _sun.color = new Color(1f, 0.96f, 0.90f);
        RenderSettings.ambientIntensity = 2.2f;

        // 相机
        _cam = Camera.main;
        if (_cam == null)
        {
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            _cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<AudioListener>();
        }
        _cam.transform.SetParent(_worldRoot, false);
        _cam.farClipPlane = 4500f;

        // UI
        var canvasGo = new GameObject("Canvas", typeof(RectTransform));
        canvasGo.transform.SetParent(_worldRoot, false);
        _canvas = canvasGo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0f;
        canvasGo.AddComponent<GraphicRaycaster>();

        GameEnvironment.Configure(_sun, _cam);
        VisualRig.EnableCameraPost(_cam);
        VisualRig.SetupPostFX();
        GameEnvironment.Apply(TimeOfDay.Noon, Weather.Sunny);
    }

    void ParseFxArgs()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].ToLowerInvariant();
            if (a == "-rain") _argRain = true;
            else if (a == "-crash") _argCrash = true;
            else if (a == "-spin") _argSpin = true;
            else if (a == "-shard") _argShard = true;
        }
        if (_argRain) { RaceConfig.Weather = Weather.Rain; }

        _rainScreen = RainScreenFX.Attach(_canvas.transform);
        _rainWorld = RainWorld.Attach(_worldRoot, _cam);
        Debug.Log("[FX] 雨天特效就绪 rain=" + (RaceConfig.Weather == Weather.Rain));
    }

    // ------------------------------------------------------------------ 开始面板

    void BuildStartPanel()
    {
        var panelGo = new GameObject("StartPanel");
        panelGo.transform.SetParent(_canvas.transform, false);
        var img = panelGo.AddComponent<Image>();
        img.sprite = White;
        img.color = new Color(0.030f, 0.038f, 0.058f, 1f);
        img.raycastTarget = true;
        var rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        // 对角线半透明 BREAK POINT 底纹
        for (int wi = 0; wi < 3; wi++)
        {
            Text mark = CreateText(panelGo.transform, "BgMark" + wi, "BREAK POINT", 132 + wi * 6,
                new Color(1f, 1f, 1f, 0.055f - wi * 0.012f));
            Place(mark.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 520f - wi * 620f), new Vector2(1600f, 220f));
            mark.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 32f);
        }

        var title = CreateText(panelGo.transform, "Title", "BREAK POINT", 52, Color.white);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(940f, 70f));

        var sub = CreateText(panelGo.transform, "Sub", "2026 方程式 · 左右选车手 → 5 圈竞速 / 5 圈计时", 21,
            new Color(0.72f, 0.78f, 0.9f));
        Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -168f), new Vector2(940f, 36f));
        sub.resizeTextForBestFit = true;
        sub.resizeTextMinSize = 12;
        sub.resizeTextMaxSize = 21;

        var weatherInfo = CreateText(panelGo.transform, "WeatherInfo",
            "竖屏单手：左侧踏板刹车 / 右侧踏板油门（线性行程）", 18,
            new Color(0.55f, 0.62f, 0.72f));
        Place(weatherInfo.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(980f, 28f));
        weatherInfo.resizeTextForBestFit = true;
        weatherInfo.resizeTextMinSize = 10;
        weatherInfo.resizeTextMaxSize = 18;

        // ---- 选车：5 种配色的高清车图，左右箭头 / 滑动切换（点车图直接开跑）
        _carTeams = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
        _carIndex = 0;

        _carShot = CreateImage(panelGo.transform, "CarShot", new Vector2(0f, 500f), new Vector2(900f, 520f),
            Color.white);
        _carShot.raycastTarget = true;
        _carShot.preserveAspect = true;
        var swipe = _carShot.gameObject.AddComponent<CarouselSwipe>();
        swipe.OnSwipe = StepCar;
        swipe.OnClick = () =>
            OnDriverSelected(_selectedDriver != null ? _selectedDriver : LeadDriver(_carTeams[_carIndex]));

        Button carPrev = CreateButton(panelGo.transform, "CarPrev", "◀", new Color(0.12f, 0.16f, 0.22f),
            new Vector2(90f, 90f), new Vector2(-462f, 500f), 26);
        carPrev.onClick.AddListener(() => StepCar(-1));
        Button carNext = CreateButton(panelGo.transform, "CarNext", "▶", new Color(0.12f, 0.16f, 0.22f),
            new Vector2(90f, 90f), new Vector2(462f, 500f), 26);
        carNext.onClick.AddListener(() => StepCar(1));

        _carLabel = CreateText(panelGo.transform, "CarLabel", "", 26, Color.white);
        Place(_carLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 210f), new Vector2(940f, 34f));
        _carHint = CreateText(panelGo.transform, "CarHint", "", 17, new Color(0.60f, 0.68f, 0.80f));
        Place(_carHint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 174f), new Vector2(940f, 26f));

        // ---- 车手：当前车队的正式车手，左右箭头 / 滑动切换
        var drvStrip = CreateImage(panelGo.transform, "DriverStrip", new Vector2(0f, -560f),
            new Vector2(620f, 74f), new Color(0.055f, 0.070f, 0.100f, 1f));
        drvStrip.raycastTarget = true;
        var drvSwipe = drvStrip.gameObject.AddComponent<CarouselSwipe>();
        drvSwipe.OnSwipe = StepDriver;
        drvSwipe.OnClick = () => { };

        Button drvPrev = CreateButton(panelGo.transform, "DriverPrev", "◀", new Color(0.12f, 0.16f, 0.22f),
            new Vector2(74f, 74f), new Vector2(-352f, -560f), 22);
        drvPrev.onClick.AddListener(() => StepDriver(-1));
        Button drvNext = CreateButton(panelGo.transform, "DriverNext", "▶", new Color(0.12f, 0.16f, 0.22f),
            new Vector2(74f, 74f), new Vector2(352f, -560f), 22);
        drvNext.onClick.AddListener(() => StepDriver(1));

        _driverLabel = CreateText(panelGo.transform, "DriverLabel", "", 24, Color.white);
        Place(_driverLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -550f), new Vector2(600f, 30f));
        _driverCountText = CreateText(panelGo.transform, "DriverCount", "", 16, new Color(0.60f, 0.68f, 0.80f));
        Place(_driverCountText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -580f), new Vector2(600f, 22f));

        // 调试：-car 2 直接停在第三辆车，便于截图验收
        string[] cl = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < cl.Length - 1; i++)
        {
            if (cl[i].ToLowerInvariant() == "-car" && int.TryParse(cl[i + 1], out int ci))
                _carIndex = Mathf.Clamp(ci, 0, _carTeams.Length - 1);
            if (cl[i].ToLowerInvariant() == "-drv" && int.TryParse(cl[i + 1], out int di))
                _driverDebug = di;
        }
        RefreshCarShot();
        if (_driverDebug > 0 && _teamDrivers.Count > 0)
        {
            _driverIdx = Mathf.Clamp(_driverDebug, 0, _teamDrivers.Count - 1);
            RefreshDrivers();
        }

        // ---- 轮胎配方：用轮胎特写图卡选择
        _tyreText = CreateText(panelGo.transform, "TyreTitle",
            "轮胎配方：" + CarWheels.CompoundName(RaceConfig.Compound), 20, new Color(0.80f, 0.86f, 0.95f));
        Place(_tyreText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -338f), new Vector2(900f, 30f));

        TyreCompound[] comps =
        {
            TyreCompound.Soft, TyreCompound.Medium, TyreCompound.Hard, TyreCompound.Inter, TyreCompound.Wet
        };
        for (int i = 0; i < comps.Length; i++)
        {
            TyreCompound capturedTyre = comps[i];
            Button tb = CreateTyreCard(panelGo.transform, "Tyre_" + i, capturedTyre,
                new Vector2(168f, 132f), new Vector2(-352f + i * 176f, -423f), 17);
            tb.onClick.AddListener(() =>
            {
                RaceConfig.Compound = capturedTyre;
                if (_tyreText != null) _tyreText.text = "轮胎配方：" + CarWheels.CompoundName(capturedTyre);
            });
        }

        // ---- 赛道选择 + 俯视缩略图
        if (!TrackLibrary.IsLoaded) TrackLibrary.Load();
        _trackText = CreateText(panelGo.transform, "TrackTitle", "赛道：" + TrackLibrary.SelectedName, 20,
            new Color(0.76f, 0.88f, 0.62f));
        Place(_trackText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 132f), new Vector2(900f, 30f));

        _trackMap = CreateImage(panelGo.transform, "TrackMap", new Vector2(0f, -10f), new Vector2(560f, 180f),
            Color.white);
        RefreshTrackMap();

        // 缩略图下方的真实赛道数据（长度 / 圈数 / 弯数 / DRS / 圈速纪录）
        _trackMeta = CreateText(panelGo.transform, "TrackMeta", "", 15, new Color(0.74f, 0.80f, 0.90f));
        Place(_trackMeta.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 104f), new Vector2(880f, 28f));
        RefreshTrackMeta();

        Button prevTrack = CreateButton(panelGo.transform, "TrackPrev", "◀", new Color(0.12f, 0.16f, 0.22f),
            new Vector2(90f, 74f), new Vector2(-340f, -10f), 22);
        prevTrack.onClick.AddListener(() =>
        {
            TrackLibrary.Prev();
            if (_trackText != null) _trackText.text = "赛道：" + TrackLibrary.SelectedName;
            RefreshTrackMap();
            RefreshTrackMeta();
        });
        Button nextTrack = CreateButton(panelGo.transform, "TrackNext", "▶", new Color(0.12f, 0.16f, 0.22f),
            new Vector2(90f, 74f), new Vector2(340f, -10f), 22);
        nextTrack.onClick.AddListener(() =>
        {
            TrackLibrary.Next();
            if (_trackText != null) _trackText.text = "赛道：" + TrackLibrary.SelectedName;
            RefreshTrackMap();
            RefreshTrackMeta();
        });

        Button raceBtn = CreateButton(panelGo.transform, "ModeRace", "竞速赛\n5 圈", new Color(0.72f, 0.06f, 0.07f),
            new Vector2(330f, 80f), new Vector2(-190f, -205f), 24);
        raceBtn.onClick.AddListener(() => OnModeSelected(RaceMode.Race));

        Button ttBtn = CreateButton(panelGo.transform, "ModeTT", "计时赛\n5 圈刷圈", new Color(0.12f, 0.14f, 0.18f),
            new Vector2(330f, 80f), new Vector2(190f, -205f), 24);
        ttBtn.onClick.AddListener(() => OnModeSelected(RaceMode.TimeTrial));

        _modeHint = CreateText(panelGo.transform, "ModeHint", "", 22, new Color(0.95f, 0.85f, 0.35f), TextAnchor.MiddleCenter);
        Place(_modeHint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -278f), new Vector2(1020f, 30f));
        _modeHint.resizeTextForBestFit = true;
        _modeHint.resizeTextMinSize = 10;
        _modeHint.resizeTextMaxSize = 22;

        // ---- 驾驶模式（差速锁/刹车比已移到游戏内）
        Button driveBtn = CreateButton(panelGo.transform, "DriveMode",
            "驾驶模式：" + RaceConfig.DrivingName, new Color(0.10f, 0.20f, 0.30f),
            new Vector2(430f, 62f), new Vector2(-232f, -690f), 19);
        driveBtn.onClick.AddListener(() =>
        {
            RaceConfig.Driving = RaceConfig.Rookie ? DrivingMode.Pro : DrivingMode.Rookie;
            var t = driveBtn.GetComponentInChildren<Text>();
            if (t != null) t.text = "驾驶模式：" + RaceConfig.DrivingName;
        });

        // ---- 天气：首页手动选晴 / 雨（不再随机）
        Button weatherBtn = CreateButton(panelGo.transform, "WeatherBtn", "", new Color(0.10f, 0.26f, 0.40f),
            new Vector2(300f, 62f), new Vector2(282f, -690f), 19);
        var weatherLabel = weatherBtn.GetComponentInChildren<Text>();
        _weatherLabel = weatherLabel;
        System.Action refreshWeather = () =>
        {
            var wt = weatherBtn.GetComponentInChildren<Text>();
            if (wt != null) wt.text = RaceConfig.WeatherName;
        };
        weatherBtn.onClick.AddListener(() =>
        {
            RaceConfig.WeatherManual = true;
            // 晴 → 阴 → 雨 → 晴
            if (RaceConfig.ManualWeather == Weather.Sunny) RaceConfig.ManualWeather = Weather.Cloudy;
            else if (RaceConfig.ManualWeather == Weather.Cloudy) RaceConfig.ManualWeather = Weather.Rain;
            else RaceConfig.ManualWeather = Weather.Sunny;
            RaceConfig.Weather = RaceConfig.ManualWeather;
            var wt = weatherBtn.GetComponentInChildren<Text>();
            if (wt != null) wt.text = RaceConfig.WeatherName;
        });
        if (weatherLabel != null) weatherLabel.text = RaceConfig.WeatherName;


        _startPanel = panelGo;
        Bgm.Play(panelGo.transform);
        UpdateModeButtonVisual();
    }

    /// <summary>某队第一位正式车手（选车即选队）。</summary>
    DriverPreset LeadDriver(int teamId)
    {
        for (int i = 0; i < DriverDatabase.All.Count; i++)
        {
            DriverPreset d = DriverDatabase.All[i];
            if (d.teamId == teamId && !d.isReserve) return d;
        }
        for (int i = 0; i < DriverDatabase.All.Count; i++)
            if (DriverDatabase.All[i].teamId == teamId) return DriverDatabase.All[i];
        return DriverDatabase.All.Count > 0 ? DriverDatabase.All[0] : null;
    }

    /// <summary>刷新首页车款大图与文字，并同步当前选择（点车图即可开跑）。</summary>
    void RefreshCarShot()
    {
        if (_carTeams == null || _carTeams.Length == 0) return;
        int team = _carTeams[Mathf.Clamp(_carIndex, 0, _carTeams.Length - 1)];
        DriverPreset lead = LeadDriver(team);

        if (_carShot != null)
        {
            Texture2D tex = Resources.Load<Texture2D>("Liveries/Cars/team" + team);
            if (tex != null)
            {
                _carShot.sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f), 100f);
                _carShot.color = Color.white;
            }
            else
            {
                _carShot.sprite = White;
                _carShot.color = lead != null ? Color.Lerp(lead.teamColor, new Color(0.05f, 0.06f, 0.09f), 0.25f)
                                              : new Color(0.15f, 0.18f, 0.24f);
            }
        }

        if (lead != null)
        {
            _selectedDriver = lead;
            if (_carLabel != null) _carLabel.text = lead.shortName + " " + lead.number + "  ·  " + lead.teamName;
            if (_carHint != null)
                _carHint.text = "◀  " + (_carIndex + 1) + " / " + _carTeams.Length + " 辆车  ·  左右滑动切换  ·  点车图开跑  ▶";
            _driverIdx = 0;
            RefreshDrivers();
        }
    }

    /// <summary>刷新当前车队的车手条（只列正式车手，跳过预备车手）。</summary>
    void RefreshDrivers()
    {
        _teamDrivers.Clear();
        int team = _carTeams[Mathf.Clamp(_carIndex, 0, _carTeams.Length - 1)];
        foreach (DriverPreset p in DriverDatabase.All)
            if (p.teamId == team && !p.isReserve) _teamDrivers.Add(p);
        if (_teamDrivers.Count == 0)
            foreach (DriverPreset p in DriverDatabase.All)
                if (p.teamId == team) _teamDrivers.Add(p);
        if (_teamDrivers.Count == 0) return;

        _driverIdx = ((_driverIdx % _teamDrivers.Count) + _teamDrivers.Count) % _teamDrivers.Count;
        DriverPreset d = _teamDrivers[_driverIdx];
        _selectedDriver = d;
        if (_driverLabel != null) _driverLabel.text = d.displayName + "  #" + d.number;
        if (_driverCountText != null)
            _driverCountText.text = "车手 " + (_driverIdx + 1) + " / " + _teamDrivers.Count +
                                    "  ·  左右滑动切换车手";
    }

    /// <summary>左右切换车手（dir=+1 下一位，-1 上一位）。</summary>
    void StepDriver(int dir)
    {
        if (_teamDrivers.Count == 0) return;
        _driverIdx = ((_driverIdx + dir) % _teamDrivers.Count + _teamDrivers.Count) % _teamDrivers.Count;
        RefreshDrivers();
    }

    /// <summary>左右切换车款（dir=+1 下一辆，-1 上一辆）。</summary>
    void StepCar(int dir)
    {
        if (_carTeams == null || _carTeams.Length == 0) return;
        _carIndex = ((_carIndex + dir) % _carTeams.Length + _carTeams.Length) % _carTeams.Length;
        RefreshCarShot();
    }

    void OnModeSelected(RaceMode mode)    {
        RaceConfig.Mode = mode;
        RaceConfig.Laps = mode == RaceMode.TimeTrial ? timeTrialLaps : raceLaps;
        UpdateModeButtonVisual();
        // 已经选过车手就立刻开赛，否则给出明确的下一步提示（避免"点了没反应"）
        if (_selectedDriver != null) OnDriverSelected(_selectedDriver);
    }

    void UpdateModeButtonVisual()
    {
        if (_startPanel == null) return;
        foreach (Button b in _startPanel.GetComponentsInChildren<Button>())
        {
            if (b.name == "ModeRace")
                b.GetComponent<Image>().color = RaceConfig.Mode == RaceMode.Race
                    ? new Color(0.72f, 0.06f, 0.07f) : new Color(0.12f, 0.14f, 0.18f);
            if (b.name == "ModeTT")
                b.GetComponent<Image>().color = RaceConfig.Mode == RaceMode.TimeTrial
                    ? new Color(0.72f, 0.06f, 0.07f) : new Color(0.12f, 0.14f, 0.18f);
        }
        if (_modeHint != null)
        {
            _modeHint.text = RaceConfig.Mode == RaceMode.TimeTrial
                ? "当前：计时赛 " + RaceConfig.Laps + " 圈（无 AI，只刷最快圈）→ 点车图开跑"
                : "当前：竞速赛 " + RaceConfig.Laps + " 圈（场上 11 台真车 · 11 种涂装 · 名单 22 位 · P6 起淘汰）→ 点车图开跑";
        }
    }

    /// 碰撞：HUD 红色提示 + 相机抖动（只有玩家的碰撞才提示，避免 AI 互相撞也刷屏）
    void OnCarImpact(CarController a, CarController b, float impact, float closing)
    {
        if (_player == null) return;
        if (a != _player && b != _player) return;
        float kmh = closing * 3.6f;
        string who = b == null ? "撞墙" : (a == _player ? "撞到 " + b.name : "被 " + b.name + " 撞");
        if (_player.TerminalDamage)
            ShowCrashToast("撞车报废 · " + who + " · " + Mathf.RoundToInt(kmh) + " km/h · 专业模式无法继续行驶",
                new Color(1f, 0.22f, 0.18f), 5f);
        else
            ShowCrashToast("碰撞！ " + who + " · " + Mathf.RoundToInt(kmh) + " km/h · " + _player.DamageText,
                new Color(1f, 0.32f, 0.26f), 1.8f);
        if (_camRig != null) _camRig.Shake(Mathf.Clamp(impact / 35f, 0.25f, 1f));
    }

    void UpdatePitHud()
    {
        if (_pitHintText == null || _player == null) return;
        if (_player.PitRequested)
        {
            _pitHintText.enabled = true;
            if (_player.PitHold > 0.02f)
            {
                int left = Mathf.Max(1, Mathf.CeilToInt(CarController.PitNeedTime - _player.PitHold));
                _pitHintText.text = "换胎中… 保持停稳 " + left + "s";
            }
            else if (_player.PitDistance <= _player.PitZoneLength)
            {
                _pitHintText.text = "已到起点线 · 停稳 1.3s 完成换胎";
            }
            else
            {
                _pitHintText.text = "前往起点线换胎（距 " + Mathf.RoundToInt(_player.PitDistance) + " m）";
            }
        }
        else _pitHintText.enabled = false;
    }

    /// 自动转向开关：开 = 交给 AI 走线，关 = 陀螺仪/拖动自己打舵
    void ToggleAutoSteer()
    {
        if (_input == null) return;
        _input.autoSteer = !_input.autoSteer;
        _input.RecalibrateGyro();
        if (autoSteerLabel != null)
            autoSteerLabel.text = _input.autoSteer ? "自动转向 开" : "自动转向 关";
        Debug.Log("[Steer] 自动转向=" + _input.autoSteer);
    }

    /// 车内视角 ↔ T-Cam
    void ToggleCamera()
    {
        var cc = _cam != null ? _cam.GetComponent<ChaseCamera>() : null;
        if (cc != null) cc.SetCockpit(!cc.InCockpit);
    }

    void OnDriverSelected(DriverPreset driver)
    {
        _selectedDriver = driver;
        RaceConfig.Weather = _argRain ? Weather.Rain
            : (RaceConfig.WeatherManual ? RaceConfig.ManualWeather : RaceConfig.RollWeather());
        RaceConfig.TimeOfDay = RaceConfig.RollTimeOfDay();
        if (RaceConfig.Mode != RaceMode.TimeTrial) RaceConfig.Mode = RaceMode.Race;
        RaceConfig.Laps = RaceConfig.Mode == RaceMode.TimeTrial ? timeTrialLaps : raceLaps;

        _startPanel.SetActive(false);
        Bgm.Stop();
        BuildRace();
        _fxArgT = 3.5f;
        DumpShaders("after-build");
        StartCoroutine(DumpGround());
    }

    // ------------------------------------------------------------------ 比赛构建

    void BuildRace()
    {
        CleanupRace();
        _raceRoot = new GameObject("Race").transform;
        _raceRoot.SetParent(_worldRoot, false);

        BuildTrack();
        // 固定正午，但按抽到的天气应用（雨天 → 湿地 + 雾 + 雨丝）
        WetnessSystem.SetWeather(RaceConfig.Weather, true);      // 先定湿度，光照/材质/雾都按它插值
        GameEnvironment.Apply(TimeOfDay.Noon, RaceConfig.Weather);
        if (_argChase && _cam != null)
        {
            var cc = _cam.GetComponent<ChaseCamera>();
            if (cc != null) cc.SetCockpit(false);
        }
        // 雨天＝赛道湿透但天空不下雨：不发射雨丝粒子，只有头盔面镜水珠
        bool wetTrack = WetnessSystem.Value > 0.05f;
        if (_rainScreen != null) _rainScreen.SetRain(wetTrack);
        if (_rainWorld != null) _rainWorld.SetRain(wetTrack);
        if (_player != null) _lastPlayerPos = _player.transform.position;

        _cars.Clear();
        float playerProgress = 0f, playerLane = 0f;
        if (_track.config != null)
        {
            playerProgress = 10f / Mathf.Max(1f, _track.totalLength);
            playerLane = 2.3f;
        }
        _player = CreateCar("Car_Player", _selectedDriver, playerProgress, playerLane, true);
        _cars.Add(_player);

        if (RaceConfig.Mode == RaceMode.Race)
        {
            // 场上真车 11 台（玩家 + 10 对手，11 支车队各一台，11 种涂装）；名单仍按 22 位显示
            const int carCount = 11;
            const int fieldSize = 22;
            List<DriverPreset> rivals = PickRivals(_selectedDriver, carCount - 1);
            float rowGap = 9.5f / Mathf.Max(1f, _track.totalLength);   // 发车格前后间距约 9.5m
            for (int i = 0; i < rivals.Count; i++)
            {
                int row = i / 2;
                float lane = (i % 2 == 0) ? -2.0f : 2.0f;               // 两列交错
                float progress = rowGap * (row + 1);

                // F1 25 式发车格：两列错开、每格 7.4m，间距按配置里的发车格数量对齐
                if (_track.config != null)
                {
                    float ahead = 10f + (i + 1) * 7.4f;   // 整列排在起点线之后，避免开局误计一圈
                    progress = ahead / Mathf.Max(1f, _track.totalLength);
                    lane = ((i + 1) % 2 == 0) ? -2.3f : 2.3f;
                }
                _cars.Add(CreateCar("Car_AI_" + i, rivals[i], progress, lane, false));
            }

            // 其余 13 位只进名单（无实体车），位置塔照常显示 22 位
            _extras = new List<DriverPreset>();
            foreach (DriverPreset p in DriverDatabase.All)
            {
                if (_extras.Count >= fieldSize - carCount) break;
                if (p == _selectedDriver || rivals.Contains(p) || p.isReserve) continue;
                _extras.Add(p);
            }
        }

        // 相机切到 T-Cam
        var camComp = _cam.GetComponent<ChaseCamera>();
        if (camComp == null) camComp = _cam.gameObject.AddComponent<ChaseCamera>();
        camComp.target = _player.transform;
        // 场景里序列化的旧值会覆盖代码默认值，这里显式赋值
        camComp.offset = new Vector3(0f, 2.05f, -5.0f);
        camComp.lookHeight = 0.22f;
        camComp.lookAhead = 7f;
        camComp.fov = camFov;
        camComp.SetCockpit(!_argChase);   // 默认车内视角，C/V 或"切换视角"按钮切换
        _camRig = camComp;
        if (_argBlView && _cam != null)
        {
            camComp.enabled = false;          // 俯视全赛道（验收刹车线）
            Vector3 c = Vector3.zero;
            for (int i = 0; i < _track.Count; i++) c += _track.points[i];
            c /= Mathf.Max(1, _track.Count);
            _cam.transform.position = new Vector3(c.x, 1150f, c.z);
            _cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _cam.farClipPlane = 4000f;
        }
        if (_debugPhoto)
        {
            camComp.enabled = false;          // 关掉跟随，改固定机位
            if (_hudRoot != null) _hudRoot.SetActive(false);
            if (_canvas != null) _canvas.gameObject.SetActive(false);
            Time.timeScale = 0f;              // 冻结发车，车停在发车格
        }
        _cam.transform.position = _player.transform.position + Vector3.up * 1.2f;

        _hudRoot.SetActive(true);
        _input.car = _player;
        _input.tapGain = _selectedDriver.startReaction;

        // 车-车碰撞系统（样条空间判定，防穿模 + 互相车损）
        var colGo = new GameObject("CarCollision");
        colGo.transform.SetParent(_raceRoot, false);
        var colSys = colGo.AddComponent<CarCollisionSystem>();
        colSys.track = _track;
        colSys.cars = _cars;
        CarCollisionSystem.Impact = OnCarImpact;

        // 进站换胎完成后刷新玩家胎边色环
        var cw = _player.GetComponent<CarWheels>();
        if (cw != null) _player.OnTyreFitted = t => cw.SetCompoundColor(CarWheels.CompoundColor(t));

        var raceGo = new GameObject("RaceManager");
        raceGo.transform.SetParent(_raceRoot, false);
        _race = raceGo.AddComponent<RaceManager>();
        _race.track = _track;
        _race.hud = _hud;
        _race.playerCar = _player;
        _race.playerInput = _input;
        _race.totalLaps = RaceConfig.Laps;
        _race.onRaceFinished = OnRaceFinished;
        _race.Init(_cars, _extras);
        _race.StartCountdown();

        _inRace = true;

        // 调试：`--args -race -drawer` 直接把换胎抽屉展开，便于自动化截图
        foreach (string a in System.Environment.GetCommandLineArgs())
            if (a.ToLowerInvariant() == "-drawer" && _tyreDrawer != null) _tyreDrawer.SetActive(true);
    }

    List<DriverPreset> _extras = new List<DriverPreset>();

    List<DriverPreset> PickRivals(DriverPreset player, int count)
    {
        var result = new List<DriverPreset>();
        // 先每支车队各取一台（跳过玩家所在车队），保证 11 台车 = 11 种涂装
        for (int t = 0; t <= 10 && result.Count < count; t++)
        {
            if (t == player.teamId) continue;
            foreach (DriverPreset p in DriverDatabase.All)
            {
                if (p.teamId != t || p.isReserve) continue;
                result.Add(p);
                break;
            }
        }
        // 名额还有剩再补人（同队第二车手，默认用不到）
        foreach (DriverPreset p in DriverDatabase.All)
        {
            if (result.Count >= count) break;
            if (p == player || p.isReserve || result.Contains(p)) continue;
            result.Add(p);
        }
        Debug.Log("[Race] 对手 " + result.Count + " 台，全场 " + (result.Count + 1) + " 台");
        return result;
    }

    void CleanupRace()
    {
        _inRace = false;
        if (_race != null) _race.enabled = false;
        _race = null;
        if (_raceRoot != null) Object.Destroy(_raceRoot.gameObject);
        _raceRoot = null;
        _track = null;
        _cars.Clear();
        _player = null;
        if (_input != null) _input.car = null;
        if (_hud != null) _hud.HideResult();
        if (_hudRoot != null) _hudRoot.SetActive(false);
        var camComp = _cam != null ? _cam.GetComponent<ChaseCamera>() : null;
        if (camComp != null) camComp.target = null;
    }

    System.Collections.IEnumerator DumpGround()
    {
        yield return new WaitForSeconds(1.5f);
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nofog") >= 0)
        {
            Debug.Log("[FogTest] fog off, density was " + RenderSettings.fogDensity);
            RenderSettings.fog = false;
            yield return new WaitForSeconds(0.5f);
        }
        bool dbg = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-matdebug") >= 0;
        bool dbg2 = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-matdebug2") >= 0;
        if (dbg2) { foreach (var g in GameObject.FindObjectsOfType<Transform>()) if (g.name == "SkyDome") g.gameObject.SetActive(false); }
        if (dbg) { foreach (var g in GameObject.FindObjectsOfType<Transform>()) if (g.name == "SkyDome") g.gameObject.SetActive(false); }
        var rs = Object.FindObjectsOfType<MeshRenderer>();
        Debug.Log("[AllGeo] count=" + rs.Length);
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-onlyroad") >= 0)
        {
            int hid = 0;
            foreach (var rr in rs) { if (rr.gameObject.name != "Road") { rr.gameObject.SetActive(false); hid++; } }
            foreach (var g in GameObject.FindObjectsOfType<Transform>()) if (g.name == "SkyDome") g.gameObject.SetActive(false);
            Debug.Log("[OnlyRoad] hid=" + hid);
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hideall") >= 0)
        {
            int hid = 0;
            foreach (var rr in rs)
            {
                if (rr.bounds.size.y < 1.0f && (rr.bounds.size.x > 40f || rr.bounds.size.z > 40f) && rr.gameObject.name != "Road")
                { rr.gameObject.SetActive(false); hid++; }
            }
            Debug.Log("[HideAll] hid=" + hid);
        }
        foreach (var rr in rs)
        {
            if (rr.bounds.size.y < 1.0f && (rr.bounds.size.x > 40f || rr.bounds.size.z > 40f))
                Debug.Log("[FlatGeo] " + rr.gameObject.name + " size=" + rr.bounds.size + " c=" + rr.bounds.center +
                          " mat=" + (rr.sharedMaterial != null ? rr.sharedMaterial.name : "null") +
                          " shader=" + (rr.sharedMaterial != null && rr.sharedMaterial.shader != null ? rr.sharedMaterial.shader.name : "-"));
        }
        foreach (var r in rs)
        {
            string n = r.gameObject.name;
            if (n == "Road")
            {
                var mm = r.sharedMaterial;
                var tex = mm != null && mm.HasProperty("_BaseMap") ? mm.GetTexture("_BaseMap") : null;
                Debug.Log("[RoadMat] shader=" + (mm != null ? mm.shader.name : "-") +
                          " hasBaseMap=" + (mm != null && mm.HasProperty("_BaseMap")) +
                          " tex=" + (tex != null ? tex.name + " " + tex.width + "x" + tex.height : "null") +
                          " baseColor=" + (mm != null && mm.HasProperty("_BaseColor") ? mm.GetColor("_BaseColor").ToString() : "-"));
                var t2 = tex as Texture2D;
                if (t2 != null)
                {
                    try { Debug.Log("[RoadMat] px(10,10)=" + t2.GetPixel(10, 10) + " px(300,300)=" + t2.GetPixel(300, 300)); }
                    catch (System.Exception e) { Debug.Log("[RoadMat] GetPixel fail " + e.Message); }
                }
            }
            if (r.bounds.size.x > 60f || r.bounds.size.z > 60f)
                Debug.Log("[BigGeo] " + n + " size=" + r.bounds.size + " c=" + r.bounds.center + " mat=" + (r.sharedMaterial != null ? r.sharedMaterial.name : "null"));
            if (!(n.Contains("Road") || n.Contains("Grass") || n.Contains("Gravel") || n.Contains("Line") || n.Contains("Ground"))) continue;
            var m = r.sharedMaterial;
            string col = m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : (m != null && m.HasProperty("_Color") ? m.GetColor("_Color").ToString() : "n/a");
            if (dbg2 && n == "Road")
            {
                r.sharedMaterial = MaterialFactory.CreateChecker(Color.red, Color.black, 60);
                r.sharedMaterial.SetFloat("_Cull", 0f);
                var mf = r.GetComponent<MeshFilter>();
                Debug.Log("[GroundGeo] Road 替换棋盘 cull0 verts=" + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : -1) +
                          " meshBounds=" + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.ToString() : "-") +
                          " rq=" + r.sharedMaterial.renderQueue);
            }
            if (dbg2 && n != "Road" && n != "StartLine") r.gameObject.SetActive(false);
            if (dbg && m != null)
            {
                Color c = Color.magenta;
                if (n.Contains("Road")) c = Color.red;
                else if (n.Contains("Line")) c = Color.green;
                else if (n.Contains("Gravel")) c = Color.blue;
                else if (n.Contains("Grass")) c = Color.yellow;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            }
            Debug.Log("[GroundGeo] " + n + " enabled=" + r.enabled + " active=" + r.gameObject.activeInHierarchy +
                      " boundsC=" + r.bounds.center + " boundsS=" + r.bounds.size + " cull=" + (m != null && m.HasProperty("_Cull") ? m.GetFloat("_Cull").ToString("0") : "-") +
                      " renderFace=" + (m != null && m.HasProperty("_RenderFace") ? m.GetFloat("_RenderFace").ToString("0") : "-") +
                      " cam=" + (Camera.main != null ? Camera.main.transform.position.ToString() : "-"));
            Debug.Log("[Ground] " + n + " mat=" + (m != null ? m.name : "null") + " shader=" + (m != null ? m.shader.name : "-") +
                      " color=" + col + " smooth=" + (m != null && m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness").ToString("0.00") : "-"));
        }
    }

    void DumpShaders(string tag)
    {
        var sb = RenderSettings.skybox;
        Debug.Log("[ShaderDump] skybox=" + (sb == null ? "null" : sb.name + " shader=" + (sb.shader == null ? "null" : sb.shader.name) + (sb.shader != null && sb.shader.isSupported ? "" : " UNSUPPORTED")));
        Debug.Log("[ShaderDump] ambientMode=" + RenderSettings.ambientMode + " fogMode=" + RenderSettings.fogMode + " pipeline=" + (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null ? "null" : UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.name));
        var seen = new System.Collections.Generic.HashSet<string>();
        foreach (var r in FindObjectsOfType<Renderer>())
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) { if (seen.Add("null")) Debug.Log("[ShaderDump] " + tag + " null material on " + r.name); continue; }
                string key = m.shader == null ? "null-shader(" + m.name + ")" : m.shader.name + (m.shader.isSupported ? "" : " [UNSUPPORTED]");
                if (seen.Add(key)) Debug.Log("[ShaderDump] " + tag + " : " + key + " | " + r.name + " baseColor=" + (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : "n/a") + " surface=" + (m.HasProperty("_Surface") ? m.GetFloat("_Surface").ToString() : "n/a"));
            }
        }
    }

    void BuildTrack()
    {
        var trackGo = new GameObject("Track");
        trackGo.transform.SetParent(_raceRoot, false);
        TrackSpline spline = trackGo.AddComponent<TrackSpline>();
        spline.samplesPerSegment = samplesPerSegment;
        spline.roadHalfWidth = roadHalfWidth;
        spline.kerbWidth = kerbWidth;
        spline.barrierExtra = barrierExtra;

        Vector3[] pts =
        {
            new Vector3(0f, 0f, -95f),
            new Vector3(85f, 0f, -95f),
            new Vector3(140f, 0f, -72f),
            new Vector3(158f, 0f, -28f),
            new Vector3(135f, 0f, 14f),
            new Vector3(85f, 0f, 24f),
            new Vector3(48f, 0f, 55f),
            new Vector3(2f, 0f, 38f),
            new Vector3(-45f, 0f, 62f),
            new Vector3(-96f, 0f, 34f),
            new Vector3(-128f, 0f, -25f),
            new Vector3(-95f, 0f, -82f),
            new Vector3(-42f, 0f, -100f)
        };
        spline.controlPoints.Clear();
        spline.controlPoints.AddRange(pts);

        // 「赛道即数据」：优先用 StreamingAssets/Tracks/*.json 里的真实赛道配置
        if (!TrackLibrary.IsLoaded) TrackLibrary.Load();
        TrackConfig cfg = TrackLibrary.Selected;
        if (cfg != null)
        {
            spline.ApplyConfig(cfg);
            Debug.Log("[Track] 使用配置赛道：" + cfg.trackName + " 路点=" + cfg.waypoints.Count +
                      " 长度=" + (spline.totalLength / 1000f).ToString("0.000") + "km 宽=" + (spline.roadHalfWidth * 2f) + "m");
        }
        else
        {
            spline.Build();
            Debug.Log("[Track] 使用默认程序化赛道");
        }
        _track = spline;

        TrackBuilder.Build(spline, trackGo.transform);
    }

    CarController CreateCar(string name, DriverPreset driver, float progress, float lane, bool isPlayer)
    {
        var root = new GameObject(name);
        root.transform.SetParent(_raceRoot, false);

        Vector3 p = _track.PointAt(progress) + _track.RightAt(progress) * lane;
        p.y = 0.02f;
        root.transform.position = p;
        root.transform.rotation = Quaternion.LookRotation(_track.TangentAt(progress), Vector3.up);

        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        var body = new GameObject("Body").transform;
        body.SetParent(root.transform, false);

        Color color = driver != null ? driver.teamColor : new Color(0.88f, 0.12f, 0.12f);
        Material bodyMat = MaterialFactory.Create(color, 0.55f);
        Material wingMat = MaterialFactory.Create(new Color(0.09f, 0.09f, 0.1f), 0.35f);

        Transform frontWing;
        if (isPlayer)
        {
            // 玩家：方块车只作为 glb 加载失败时的兜底
            AddBox(body, "Chassis", new Vector3(1.55f, 0.34f, 3.3f), new Vector3(0f, 0.45f, 0f), bodyMat);
            AddBox(body, "Nose", new Vector3(0.85f, 0.16f, 1.1f), new Vector3(0f, 0.4f, 1.95f), bodyMat);
            frontWing = AddBox(body, "FrontWing", new Vector3(2.0f, 0.06f, 0.45f), new Vector3(0f, 0.12f, 2.15f), wingMat);
            AddBox(body, "RearWing", new Vector3(1.6f, 0.06f, 0.4f), new Vector3(0f, 0.96f, -1.78f), wingMat);
            AddBox(body, "Airbox", new Vector3(0.4f, 0.3f, 0.55f), new Vector3(0f, 0.74f, -0.35f), bodyMat);
            AddBox(body, "Cockpit", new Vector3(0.55f, 0.1f, 0.6f), new Vector3(0f, 0.64f, 0.5f), wingMat);
        }
        else
        {
            // 对手：单个合并 mesh 的低模 F1（1 个 draw call）
            frontWing = LowPolyCar.Build(body, color);
        }

        Vector3[] wheelPos =
        {
            new Vector3(-0.82f, 0.36f, 1.1f),
            new Vector3(0.82f, 0.36f, 1.1f),
            new Vector3(-0.82f, 0.36f, -1.15f),
            new Vector3(0.82f, 0.36f, -1.15f)
        };
        var pivots = new Transform[4];
        var spins = new Transform[4];
        Material tyreMat = MaterialFactory.Create(new Color(0.07f, 0.07f, 0.08f), 0.1f);
        for (int i = 0; i < 4; i++)
        {
            var pivot = new GameObject("WheelPivot" + i);
            pivot.transform.SetParent(body, false);
            pivot.transform.localPosition = wheelPos[i];

            var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = "Wheel" + i;
            cyl.transform.SetParent(pivot.transform, false);
            cyl.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            cyl.transform.localScale = new Vector3(0.72f, 0.14f, 0.72f);
            cyl.GetComponent<Renderer>().sharedMaterial = tyreMat;
            Object.Destroy(cyl.GetComponent<Collider>());

            pivots[i] = pivot.transform;
            spins[i] = cyl.transform;
        }

        var car = root.AddComponent<CarController>();
        car.track = _track;
        car.body = body;
        car.frontWingVisual = frontWing;
        car.wheelVisuals = spins;
        car.steerWheels = new[] { pivots[0], pivots[1] };
        car.wheelPivots = pivots;
        car.groundY = 0.02f;
        car.isPlayer = isPlayer;
        car.maxSpeed = 91.67f;                                            // 330 km/h
        car.damageSensitivity = _track != null && _track.config != null
            ? _track.config.barrier.damageSensitivity
            : 1f;
        if (isPlayer && RaceConfig.Rookie) car.damageSensitivity *= 0.35f;  // 新手模式仅轻微车损
        car.ApplyPreset(driver);
        car.tyreWearRate = RaceConfig.Tyre.wearRate;

        // 全部用 AMR23 真车模（glb 只加载一次并缓存，逐台实例化）
        CarModelLoader.Attach(body, color, !isPlayer, driver != null ? driver.teamId : 9,
            driver != null ? driver.number : 0,
            driver != null ? DriverDatabase.All.IndexOf(driver) : -1);   // 对手连方块轮一起隐藏
        // 轮组：自转 + 胎边配方色环（玩家用所选配方，对手默认中性黄）
        CarWheels.Attach(root.transform, body,
            isPlayer ? CarWheels.CompoundColor(RaceConfig.Compound) : (Color?)CarWheels.CompoundColor(TyreCompound.Medium));
        if (isPlayer) CarCockpitProps.Attach(body);      // 必须在车模之后挂，避免被 HideBlockCar 关掉
        RoosterTail.Attach(root.transform, car);         // 车尾扬水：每个后轮一束，按湿度×车速发射、按距离开关

        if (isPlayer)
        {
            var src = root.AddComponent<AudioSource>();
            src.playOnAwake = false;
            var eng = root.AddComponent<EngineAudio>();
            eng.car = car;
            if (_cam != null)
            {
                var amb = _cam.GetComponent<AmbientAudio>();
                if (amb == null) amb = _cam.gameObject.AddComponent<AmbientAudio>();
                amb.player = car;
            }
            Debug.Log("[Audio] 引擎=" + (Resources.Load<AudioClip>("Audio/accel") != null)
                      + " 刹车降档=" + (Resources.Load<AudioClip>("Audio/brake_down") != null)
                      + " 环境音=风声+雨声 撞击音=合成");
        }

        if (isPlayer)
        {
            car.OnLockup += () => Sfx.Scrape(0.45f);      // 前轮抱死：一声胎噪
            // 轻微碰撞：前翼碎片；完全损毁：甩轮
            car.OnDamage += (state, impact) =>
            {
                // 声音跟撞击走：每次都响，音量按撞击速度；碎片另有 1s 冷却
                Sfx.Impact(Mathf.Clamp01(impact / 30f));
                if (state < DamageState.Minor || state == DamageState.Terminal) return;
                if (Time.time - _lastDebrisT < 1.0f) return;
                _lastDebrisT = Time.time;
                CrashFX.SpawnFrontWingDebris(car, color, state >= DamageState.Major ? 7 : 5);
            };
            car.OnTerminal += () =>
            {
                CrashFX.DetachWheel(car, true);
                CrashFX.SpawnFrontWingDebris(car, color, 8);
            };
        }

        var ai = root.AddComponent<AIDriver>();
        ai.car = car;
        ai.laneOffset = lane;
        ai.aggression = driver != null ? driver.aggression : 1f;
        ai.speedMultiplier = isPlayer || driver == null ? 1f
            : Mathf.Clamp(0.90f + 0.08f * driver.composure, 0.90f, 1.02f);
        ai.autoBrakeEnabled = !isPlayer;
        ai.controlThrottle = !isPlayer;   // 玩家油门由虚拟踏板线性给出

        return car;
    }

    Transform AddBox(Transform parent, string name, Vector3 scale, Vector3 localPos, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        Object.Destroy(go.GetComponent<Collider>());
        return go.transform;
    }

    // ------------------------------------------------------------------ HUD（1920×1080）

    void BuildHud()
    {
        // 全屏刹车热区（最底层，避免挡住按钮）
        var brakeGo = new GameObject("BrakeArea");
        brakeGo.transform.SetParent(_canvas.transform, false);
        var brakeImg = brakeGo.AddComponent<Image>();
        brakeImg.sprite = White;
        brakeImg.color = new Color(0f, 0f, 0f, 0f);
        brakeImg.raycastTarget = false;
        Stretch(brakeImg.rectTransform);
        _input = brakeGo.AddComponent<PlayerBrakeInput>();
        PedalUI.Build(_canvas.transform);

        // 视角切换按钮（车内 ↔ T-Cam），放在右侧 ERS/DRS 组下方
        camToggle = CreateButton(_canvas.transform, "CamBtn", "切换视角",
            new Color(0.10f, 0.13f, 0.18f, 0.88f), new Vector2(150f, 56f), Vector2.zero, 18);
        Place(camToggle.image.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
              new Vector2(34f, -578f), new Vector2(150f, 50f));
        camToggle.onClick.AddListener(ToggleCamera);

        // 自动转向开关（在视角按钮下方）
        autoSteerBtn = CreateButton(_canvas.transform, "AutoSteerBtn", "自动转向 关",
            new Color(0.13f, 0.20f, 0.26f, 0.88f), new Vector2(150f, 56f), Vector2.zero, 17);
        Place(autoSteerBtn.image.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
              new Vector2(34f, -636f), new Vector2(150f, 50f));
        autoSteerBtn.onClick.AddListener(ToggleAutoSteer);
        autoSteerLabel = autoSteerBtn.GetComponentInChildren<Text>();

        _hudRoot = new GameObject("HUD", typeof(RectTransform));
        _hudRoot.transform.SetParent(_canvas.transform, false);
        Stretch((RectTransform)_hudRoot.transform);
        _hudRoot.SetActive(false);

        _hud = _hudRoot.AddComponent<RaceHUD>();
        var t = _hudRoot.transform;

        // 位置塔
        _hud.posTowerText = CreateText(t, "PosTower", "", 15, Color.white, TextAnchor.UpperLeft);
        Place(_hud.posTowerText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f, -66f), new Vector2(320f, 420f));
        _hud.posTowerText.lineSpacing = 1.02f;

        _hud.lapText = CreateText(t, "Lap", "LAP 1 / 3", 30, Color.white, TextAnchor.MiddleLeft);
        Place(_hud.lapText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f, -500f), new Vector2(320f, 44f));

        _hud.modeText = CreateText(t, "Mode", "", 22, new Color(0.6f, 0.66f, 0.75f), TextAnchor.MiddleCenter);
        Place(_hud.modeText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(760f, 30f));

        // 起跑灯：F1 五灯柱，每柱上下两盏红灯
        Image slPanel = CreatePanel(t, "StartLights", new Color(0.05f, 0.05f, 0.06f, 0.92f),
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 300f), new Vector2(540f, 132f));
        _hud.startLightRoot = slPanel.gameObject;
        var lamps = new Image[10];
        for (int i = 0; i < 5; i++)
        {
            float x = -200f + i * 100f;
            Image post = CreatePanel(slPanel.transform, "LampPost" + i, new Color(0.12f, 0.13f, 0.15f, 1f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(64f, 104f));
            lamps[i * 2] = CreateLamp(post.transform, new Vector2(0f, 24f));
            lamps[i * 2 + 1] = CreateLamp(post.transform, new Vector2(0f, -24f));
        }
        _hud.startLamps = lamps;
        slPanel.gameObject.SetActive(false);

        // 分段计时面板（右上）
        Image sectorPanel = CreatePanel(t, "SectorPanel", new Color(0.04f, 0.05f, 0.06f, 0.86f),
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-26f, -62f), new Vector2(420f, 210f));

        var s1Label = CreateText(sectorPanel.transform, "S1L", "S1", 16, new Color(0.6f, 0.65f, 0.72f));
        Place(s1Label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-140f, -14f), new Vector2(80f, 22f));
        var s2Label = CreateText(sectorPanel.transform, "S2L", "S2", 16, new Color(0.6f, 0.65f, 0.72f));
        Place(s2Label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(80f, 22f));
        var s3Label = CreateText(sectorPanel.transform, "S3L", "S3", 16, new Color(0.6f, 0.65f, 0.72f));
        Place(s3Label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(140f, -14f), new Vector2(80f, 22f));

        _hud.sectorS1Text = CreateText(sectorPanel.transform, "S1", "", 20, Color.white);
        Place(_hud.sectorS1Text.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-140f, -40f), new Vector2(120f, 26f));
        _hud.sectorS2Text = CreateText(sectorPanel.transform, "S2", "", 20, Color.white);
        Place(_hud.sectorS2Text.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(120f, 26f));
        _hud.sectorS3Text = CreateText(sectorPanel.transform, "S3", "", 20, Color.white);
        Place(_hud.sectorS3Text.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(140f, -40f), new Vector2(120f, 26f));

        Text MakeRow(string key, string value, float y, Color color, out Text valueText)
        {
            var lab = CreateText(sectorPanel.transform, key + "L", key, 19, color, TextAnchor.MiddleLeft);
            Place(lab.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, y), new Vector2(200f, 26f));
            valueText = CreateText(sectorPanel.transform, key + "V", value, 20, Color.white, TextAnchor.MiddleRight);
            Place(valueText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, y), new Vector2(180f, 26f));
            return lab;
        }

        Text tmp;
        MakeRow("CURRENT TIME", "", -74f, new Color(0.85f, 0.88f, 0.92f), out tmp);
        _hud.currentTimeText = tmp;
        MakeRow("BEST TIME", "", -108f, new Color(0.4f, 0.9f, 0.5f), out tmp);
        _hud.bestTimeText = tmp;
        MakeRow("FASTEST TIME", "", -142f, new Color(0.75f, 0.5f, 0.95f), out tmp);
        _hud.fastestTimeText = tmp;
        MakeRow("DELTA TIME", "", -176f, new Color(0.95f, 0.8f, 0.35f), out tmp);
        _hud.deltaTimeText = tmp;

        // 右下：档位 / 速度 / ERS / DRS / Overtake
        _hud.gearText = CreateText(t, "Gear", "N", 86, Color.white, TextAnchor.MiddleCenter);
        Place(_hud.gearText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-92f, 300f), new Vector2(72f, 62f));

        _hud.speedText = CreateText(t, "Speed", "0", 74, Color.white, TextAnchor.MiddleRight);
        Place(_hud.speedText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(24f, 300f), new Vector2(190f, 66f));

        var speedUnit = CreateText(t, "SpeedUnit", "KPH", 24, new Color(0.6f, 0.66f, 0.74f), TextAnchor.MiddleRight);
        Place(speedUnit.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(24f, 268f), new Vector2(190f, 20f));

        _hud.ersBar = CreatePanel(t, "ERSBar", new Color(0.2f, 0.7f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -300f), new Vector2(200f, 10f));
        _hud.ersBar.type = Image.Type.Filled;
        _hud.ersBar.fillMethod = Image.FillMethod.Horizontal;
        _hud.ersBar.fillAmount = 1f;

        _hud.ersText = CreateText(t, "ERSLabel", "ERS", 16, new Color(0.6f, 0.66f, 0.74f), TextAnchor.MiddleLeft);
        Place(_hud.ersText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-250f, -294f), new Vector2(200f, 20f));

        _hud.overtakeLight = CreatePanel(t, "OTLight", new Color(0.3f, 0.85f, 0.4f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -334f), new Vector2(16f, 16f));
        _hud.overtakeText = CreateText(t, "OTLabel", "OT READY", 16, new Color(0.6f, 0.66f, 0.74f), TextAnchor.MiddleLeft);
        Place(_hud.overtakeText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-250f, -328f), new Vector2(200f, 20f));

        _hud.drsLight = CreatePanel(t, "DRSLight", new Color(0.3f, 0.32f, 0.36f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -368f), new Vector2(16f, 16f));
        _hud.drsText = CreateText(t, "DRSLabel", "DRS", 16, new Color(0.6f, 0.66f, 0.74f), TextAnchor.MiddleLeft);
        Place(_hud.drsText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-250f, -362f), new Vector2(60f, 20f));

        // 左下：轮胎四宫格
        _hud.tyreBlocks = new Image[4];
        _hud.tyreLabels = new Text[4];
        Vector2[] tyrePos =
        {
            new Vector2(38f, 660f), new Vector2(90f, 660f),
            new Vector2(38f, 712f), new Vector2(90f, 712f)
        };
        for (int i = 0; i < 4; i++)
        {
            _hud.tyreBlocks[i] = CreatePanel(t, "Tyre" + i, new Color(0.3f, 0.85f, 0.4f),
                new Vector2(0f, 0f), new Vector2(0f, 0f), tyrePos[i], new Vector2(46f, 46f));
            _hud.tyreLabels[i] = CreateText(t, "TyreT" + i, "", 14, Color.white, TextAnchor.MiddleCenter);
            Place(_hud.tyreLabels[i].rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), tyrePos[i], new Vector2(46f, 46f));
        }
        _hud.tyreInfoText = CreateText(t, "TyreInfo", "M  0%", 18, new Color(0.7f, 0.75f, 0.82f), TextAnchor.MiddleLeft);
        Place(_hud.tyreInfoText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(38f, 628f), new Vector2(200f, 24f));

        // 刹车点判定 + 本场统计（左上，LAP 下方）
        _hud.brakeSummaryText = CreateText(t, "BrakeSummary", "", 16,
            new Color(0.62f, 0.68f, 0.78f), TextAnchor.MiddleLeft);
        Place(_hud.brakeSummaryText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(34f, -530f), new Vector2(400f, 24f));

        _hud.brakeText = CreateText(t, "BrakeZoneText", "", 28, Color.white, TextAnchor.MiddleCenter);
        Place(_hud.brakeText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 290f), new Vector2(940f, 46f));

        // 标定面板（Tab 开关）
        _hud.debugText = CreateText(t, "DebugPanel", "", 15,
            new Color(0.85f, 0.9f, 1f, 0.92f), TextAnchor.UpperLeft);
        Place(_hud.debugText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 470f), new Vector2(900f, 250f));
        _hud.debugText.enabled = false;

        // 中上提示
        _hud.messageText = CreateText(t, "Message", "", 36, Color.white, TextAnchor.MiddleCenter);
        Place(_hud.messageText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 360f), new Vector2(900f, 76f));
        _hud.messageText.enabled = false;

        // 刹车提示 + Overtake 按钮
        var brakeHint = CreateText(t, "BrakeHint", "", 18, new Color(0.75f, 0.8f, 0.86f, 0.9f));

        // ---- 游戏内调校：差速锁 / 前后刹车比（原 OVERTAKE 按钮位置，超车改为自动）
        _hudDiffLabel = CreateText(t, "HDiffLabel", "", 14, new Color(0.85f, 0.92f, 1f, 0.8f), TextAnchor.MiddleCenter);
        Place(_hudDiffLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(258f, 604f), new Vector2(236f, 20f));
        CreateSlider(t, "HDiffSlider", 0f, 100f, RaceConfig.DiffLock,
            new Vector2(258f, 562f), new Vector2(236f, 18f), new Color(0.22f, 0.52f, 0.95f), v =>
            {
                RaceConfig.DiffLock = Mathf.Round(v);
                RefreshHudSetup();
            }, 0.62f);

        _hudBiasLabel = CreateText(t, "HBiasLabel", "", 14, new Color(1f, 0.90f, 0.80f, 0.8f), TextAnchor.MiddleCenter);
        Place(_hudBiasLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(258f, 538f), new Vector2(236f, 20f));
        CreateSlider(t, "HBiasSlider", 50f, 66f, RaceConfig.BrakeBias * 100f,
            new Vector2(258f, 496f), new Vector2(236f, 18f), new Color(0.95f, 0.55f, 0.15f), v =>
            {
                RaceConfig.BrakeBias = Mathf.Round(v) * 0.01f;
                RefreshHudSetup();
            }, 0.62f);
        RefreshHudSetup();

        BuildTyreDrawer(t);
        BuildPitAndCrashHints(t);
        BuildResultPanel();
    }

    // ---- 抽屉式换胎：点“换胎”展开 5 种配方
    void BuildTyreDrawer(Transform parent)
    {
        Button toggle = CreateButton(parent, "PitBtn", "换胎 ▾", new Color(0.13f, 0.32f, 0.22f),
            new Vector2(206f, 58f), new Vector2(286f, 418f), 18);
        toggle.onClick.AddListener(() =>
        {
            if (_tyreDrawer == null) return;
            _tyreDrawer.SetActive(!_tyreDrawer.activeSelf);
        });

        var go = new GameObject("TyreDrawer", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        Place(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 175f), new Vector2(900f, 390f));
        var img = go.AddComponent<Image>();
        img.sprite = White;
        img.color = new Color(0.03f, 0.05f, 0.08f, 0.96f);

        var title = CreateText(go.transform, "TDTitle", "进站换胎 · 选配方", 28, Color.white);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(860f, 36f));

        var tip = CreateText(go.transform, "TDTip", "点按后开到起点线停稳 1.3 秒完成换胎", 18,
            new Color(0.72f, 0.80f, 0.90f));
        Place(tip.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(860f, 26f));

        TyreCompound[] comps = { TyreCompound.Soft, TyreCompound.Medium, TyreCompound.Hard, TyreCompound.Inter, TyreCompound.Wet };
        for (int i = 0; i < comps.Length; i++)
        {
            TyreCompound c = comps[i];
            Button b = CreateTyreCard(go.transform, "TD_" + i, c,
                new Vector2(160f, 150f), new Vector2(-344f + i * 172f, -30f), 16);
            b.onClick.AddListener(() => PickTyreFromDrawer(c));
        }

        Button close = CreateButton(go.transform, "TDClose", "收起", new Color(0.18f, 0.20f, 0.24f),
            new Vector2(200f, 54f), new Vector2(0f, -128f), 20);
        close.onClick.AddListener(() => go.SetActive(false));

        go.SetActive(false);
        _tyreDrawer = go;
    }

    void PickTyreFromDrawer(TyreCompound c)
    {
        if (_tyreDrawer != null) _tyreDrawer.SetActive(false);
        if (_player == null) return;
        if (_player.PitRequested && _player.PendingTyre == c) { _player.CancelPitStop(); return; }
        _player.RequestPitStop(c);
        ShowCrashToast("已预约 " + RaceConfig.TyreSpecs[(int)c].name + "：开到起点线停稳 1.3 秒", new Color(1f, 0.85f, 0.35f), 2.4f);
    }

    void BuildPitAndCrashHints(Transform parent)
    {
        _pitHintText = CreateText(parent, "PitHint", "", 26, new Color(1f, 0.88f, 0.30f), TextAnchor.MiddleCenter);
        Place(_pitHintText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 322f), new Vector2(940f, 40f));
        _pitHintText.enabled = false;

        _crashToast = CreateText(parent, "CrashToast", "", 34, new Color(1f, 0.35f, 0.28f), TextAnchor.MiddleCenter);
        Place(_crashToast.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 246f), new Vector2(980f, 46f));
        _crashToast.enabled = false;
    }

    void ShowCrashToast(string msg, Color color, float seconds)
    {
        if (_crashToast == null) return;
        _crashToast.text = msg;
        _crashToast.color = color;
        _crashToast.enabled = true;
        _crashTimer = seconds;
    }

    void RefreshHudSetup()
    {
        if (_hudDiffLabel != null) _hudDiffLabel.text = "差速锁 " + Mathf.RoundToInt(RaceConfig.DiffLock) + "%";
        if (_hudBiasLabel != null) _hudBiasLabel.text = "前刹比 " + Mathf.RoundToInt(RaceConfig.BrakeBias * 100f) + "%";
    }

    /// <summary>自动超车：跟在对手后面且速度更快时自动开启 Overtake（无需按键）。</summary>
    void UpdateAutoOvertake()
    {
        if (_player == null || _track == null || _cars.Count < 2) return;
        if (_otToastCd > 0f) _otToastCd -= Time.deltaTime;
        _otDebugT += Time.deltaTime;
        if (!_player.OvertakeReady || _player.OvertakeActive) return;
        if (_player.Speed < 42f) return;

        float best = float.MaxValue;
        float bestSpeed = 0f;
        for (int i = 0; i < _cars.Count; i++)
        {
            CarController c = _cars[i];
            if (c == null || c == _player) continue;
            float gap = Mathf.Repeat(c.Progress - _player.Progress + 1f, 1f) * _track.totalLength;
            if (gap > 4f && gap < best) { best = gap; bestSpeed = c.Speed; }
        }

        if (best < 60f && _player.Speed > bestSpeed + 0.5f)
        {
            _player.ActivateOvertake();
            Debug.Log("[OT] 自动超车 gap=" + best.ToString("0.0") + "m spd=" + _player.Speed.ToString("0.0"));
            if (_otToastCd <= 0f)
            {
                _otToastCd = 3f;
                ShowCrashToast("自动超车 · 已开启 Overtake", new Color(0.35f, 0.9f, 1f), 1.4f);
            }
        }
    }

    void RefreshSetupLabels()
    {
        if (_diffLabel != null)
            _diffLabel.text = "差速锁  " + Mathf.RoundToInt(RaceConfig.DiffLock) + "%";
        if (_biasLabel != null)
            _biasLabel.text = "前后刹车比  前 " + Mathf.RoundToInt(RaceConfig.BrakeBias * 100f) + "%";
    }

    void BuildResultPanel()
    {
        var go = new GameObject("ResultPanel");
        go.transform.SetParent(_canvas.transform, false);
        var img = go.AddComponent<Image>();
        img.sprite = White;
        img.color = new Color(0.02f, 0.03f, 0.05f, 0.94f);
        Stretch(img.rectTransform);

        _hud.resultPanel = go;
        _hud.resultText = CreateText(go.transform, "ResultText", "", 30, Color.white, TextAnchor.MiddleCenter);
        Place(_hud.resultText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(900f, 820f));

        Button again = CreateButton(go.transform, "AgainBtn", "再来一局", new Color(0.75f, 0.08f, 0.09f), new Vector2(300f, 82f), new Vector2(-180f, -350f), 26);
        again.onClick.AddListener(RestartRace);

        Button home = CreateButton(go.transform, "HomeBtn", "返回首页", new Color(0.14f, 0.16f, 0.2f), new Vector2(300f, 82f), new Vector2(180f, -350f), 26);
        home.onClick.AddListener(GoHome);

        go.SetActive(false);
        _resultPanel = go;
    }

    void OnOvertake()
    {
        if (_player != null) _player.ActivateOvertake();
    }

    void OnRaceFinished()
    {
        _inRace = false;
    }

    void RestartRace()
    {
        if (_selectedDriver == null) return;
        _hud.HideResult();
        Bgm.Stop();
        BuildRace();
    }

    void GoHome()
    {
        CleanupRace();
        if (_hud != null) _hud.HideResult();
        // 比赛中可能被随机天气改过，回首页恢复成首页选的那档
        RaceConfig.Weather = RaceConfig.WeatherManual ? RaceConfig.ManualWeather : Weather.Sunny;
        if (_weatherLabel != null) _weatherLabel.text = RaceConfig.WeatherName;
        WetnessSystem.Reset();                                   // 回首页：赛道恢复干地
        if (_rainScreen != null) _rainScreen.SetRain(false);
        if (_rainWorld != null) _rainWorld.SetRain(false);
        _startPanel.SetActive(true);
        Bgm.Play(_startPanel.transform);
    }

    float _perfAcc;
    int _perfFrames;

    void Update()
    {
        // 帧率采样（每 5 秒写一次 Player.log，便于对比 LOD 前后）
        _perfAcc += Time.unscaledDeltaTime;
        _perfFrames++;
        if (_perfAcc >= 5f)
        {
            Debug.Log("[Perf] fps=" + Mathf.RoundToInt(_perfFrames / _perfAcc));
            _perfAcc = 0f;
            _perfFrames = 0;
        }

        if (_argBlView && _cam != null && _track != null && _track.Count > 4)
        {
            Vector3 c = Vector3.zero;
            for (int i = 0; i < _track.Count; i++) c += _track.points[i];
            c /= _track.Count;
            _cam.transform.position = new Vector3(c.x, 1150f, c.z);
            _cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _cam.farClipPlane = 4000f;
        }

        if (_debugPhoto && _player != null && _cam != null)
        {
            Vector3 p = _player.transform.position;
            Vector3 fwd = _player.transform.forward;
            Vector3 right = _player.transform.right;
            Vector3 camPos = p + fwd * 5.6f + (_debugPhotoLeft ? right : -right) * 4.3f + Vector3.up * 2.15f;
            _cam.transform.position = Vector3.Lerp(_cam.transform.position, camPos, 0.25f);
            _cam.transform.LookAt(p + Vector3.up * 0.52f - fwd * 0.2f);
        }

        if (_rainScreen != null && _player != null)
        {
            _rainScreen.Speed01 = Mathf.Clamp01(_player.Speed / 91.67f);
            _rainScreen.Wet01 = WetnessSystem.Value;
            // 方向：车身横向速度（横风/转向/漂移）决定水珠被吹向哪侧
            Vector3 pos = _player.transform.position;
            Vector3 v = (pos - _lastPlayerPos) / Mathf.Max(1e-4f, Time.deltaTime);
            _lastPlayerPos = pos;
            Vector3 fwd = _player.transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.01f)
            {
                Vector3 right = Vector3.Cross(Vector3.up, fwd.normalized);
                float lat = Vector3.Dot(v, right);
                _rainScreen.SideWind = Mathf.Clamp(lat / 16f, -1f, 1f);
            }
        }

        // 调试：-crash / -spin 在开跑 3.5s 后强制触发一次
        if (_inRace && _player != null && _fxArgT > 0f)
        {
            _fxArgT -= Time.unscaledDeltaTime;
            if (_fxArgT <= 0f)
            {
                if (_argCrash)
                {
                    Debug.Log("[FX] 调试：强制完全损毁");
                    _player.ForceTerminal();
                }
                if (_argSpin) { _player.SpinDebug = true; }
                if (_argShard)
                {
                    Debug.Log("[FX] 调试：前翼碎片");
                    CrashFX.SpawnFrontWingDebris(_player,
                        _selectedDriver != null ? _selectedDriver.teamColor : Color.white, 6);
                }
            }
        }

        if (_inRace) UpdatePitHud();
        if (_inRace && _player != null)
        {
            if (_input != null && Mathf.Abs(_debugSteer) > 0.01f) _input.debugSteer = _debugSteer;
            if (Mathf.Abs(_debugSteer) > 0.01f) _player.FeelDebug = true;
            if (_debugAutoThrottle)
            {
                _player.throttleInput = 1f;                        // 调试：自动油门
                if (_input != null) _input.debugThrottle = 1f;
            }
            UpdateAutoOvertake();
            if (_debugPitAt > 0f)
            {
                _debugPitAt -= Time.deltaTime;
                if (_debugPitAt <= 0f) PickTyreFromDrawer(TyreCompound.Soft);
            }
        }
        if (_crashTimer > 0f)
        {
            _crashTimer -= Time.unscaledDeltaTime;
            if (_crashTimer <= 0f && _crashToast != null) _crashToast.enabled = false;
        }

        if (Input.GetKeyDown(KeyCode.R) && _inRace) RestartRace();
        if (Input.GetKeyDown(KeyCode.Escape) && _inRace) GoHome();
        if (Input.GetKeyDown(KeyCode.Tab) && _hud != null) _hud.ToggleDebug();
    }

    // ------------------------------------------------------------------ UI 工具

    void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static Sprite _lampSprite;
    static Sprite LampSprite()
    {
        if (_lampSprite != null) return _lampSprite;
        const int S = 64;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2f - 1f;
                float dy = (y + 0.5f) / S * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((1f - d) / 0.10f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        _lampSprite = Sprite.Create(tex, new Rect(0f, 0f, S, S), new Vector2(0.5f, 0.5f));
        return _lampSprite;
    }

    Image CreateLamp(Transform parent, Vector2 pos)
    {
        var go = new GameObject("Lamp");
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.sprite = LampSprite();
        img.color = new Color(0.16f, 0.05f, 0.05f, 0.85f);
        img.raycastTarget = false;
        Place(img.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(46f, 46f));
        return img;
    }



    Text CreateText(Transform parent, string name, string content, int size, Color color,
                    TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.font = GetFont();
        t.text = content;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    Image CreatePanel(Transform parent, string name, Color color, Vector2 anchor, Vector2 pivot,
                      Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.sprite = White;
        img.color = color;
        img.raycastTarget = false;   // 让点击穿透到全屏刹车热区
        Place(img.rectTransform, anchor, pivot, pos, size);
        return img;
    }

    Button CreateButton(Transform parent, string name, string label, Color color, Vector2 size, Vector2 pos, int fontSize)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.sprite = White;
        img.color = color;
        Place(img.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);

        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(Sfx.Click);
        var colors = btn.colors;
        colors.highlightedColor = Color.Lerp(color, Color.white, 0.2f);
        colors.pressedColor = Color.Lerp(color, Color.black, 0.25f);
        btn.colors = colors;

        var labelText = CreateText(go.transform, "Label", label, fontSize, Color.white, TextAnchor.MiddleCenter);
        // iOS 上默认字体的字宽和桌机不同，固定字号会把中文裁掉，这里让它按框自动缩放
        labelText.resizeTextForBestFit = true;
        labelText.resizeTextMinSize = 11;
        labelText.resizeTextMaxSize = fontSize;
        labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
        labelText.verticalOverflow = VerticalWrapMode.Overflow;
        labelText.lineSpacing = 1f;
        var lrt = labelText.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
        return btn;
    }

    // ------------------------------------------------------------------ 轮胎图卡 / 赛道缩略图

    static Sprite _spriteSoft, _spriteMedium, _spriteHard, _spriteInter, _spriteWet;

    static Sprite LoadTyreSprite(TyreCompound c)
    {
        if (c == TyreCompound.Soft) { if (_spriteSoft != null) return _spriteSoft; }
        else if (c == TyreCompound.Medium) { if (_spriteMedium != null) return _spriteMedium; }
        else if (c == TyreCompound.Hard) { if (_spriteHard != null) return _spriteHard; }
        else if (c == TyreCompound.Inter) { if (_spriteInter != null) return _spriteInter; }
        else { if (_spriteWet != null) return _spriteWet; }

        string file = c == TyreCompound.Soft ? "soft"
                    : c == TyreCompound.Medium ? "medium"
                    : c == TyreCompound.Hard ? "hard"
                    : c == TyreCompound.Inter ? "inter" : "wet";
        var tex = Resources.Load<Texture2D>("Tyres/" + file);
        Sprite sp = null;
        if (tex != null) sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f));

        if (c == TyreCompound.Soft) _spriteSoft = sp;
        else if (c == TyreCompound.Medium) _spriteMedium = sp;
        else if (c == TyreCompound.Hard) _spriteHard = sp;
        else if (c == TyreCompound.Inter) _spriteInter = sp;
        else _spriteWet = sp;
        return sp;
    }

    /// <summary>带轮胎特写图的配方卡片（首页与换胎抽屉共用）。</summary>
    Button CreateTyreCard(Transform parent, string name, TyreCompound c, Vector2 size, Vector2 pos, int fontSize)
    {
        Button btn = CreateButton(parent, name, "", new Color(0.09f, 0.10f, 0.13f, 1f), size, pos, fontSize);

        var photoGo = new GameObject("Photo", typeof(RectTransform));
        photoGo.transform.SetParent(btn.transform, false);
        var pr = (RectTransform)photoGo.transform;
        pr.anchorMin = new Vector2(0.03f, 0.20f);
        pr.anchorMax = new Vector2(0.97f, 0.99f);
        pr.offsetMin = Vector2.zero;
        pr.offsetMax = Vector2.zero;
        var photo = photoGo.AddComponent<Image>();
        Sprite sp = LoadTyreSprite(c);
        photo.sprite = sp != null ? sp : White;
        photo.color = Color.white;
        photo.preserveAspect = true;
        photo.raycastTarget = false;

        TyreSpec spec = RaceConfig.TyreSpecs[(int)c];
        var lab = CreateText(btn.transform, "Name", spec.name + " " + spec.shortName, fontSize, Color.white,
            TextAnchor.MiddleCenter);
        var lr = lab.rectTransform;
        lr.anchorMin = new Vector2(0f, 0f);
        lr.anchorMax = new Vector2(1f, 0.20f);
        lr.offsetMin = new Vector2(0f, 2f);
        lr.offsetMax = Vector2.zero;
        return btn;
    }

    Image CreateImage(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.sprite = White;
        img.color = color;
        img.raycastTarget = false;
        Place(img.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
        return img;
    }

    void RefreshTrackMap()
    {
        if (_trackMap == null) return;
        _trackMap.sprite = BuildTrackMap(TrackLibrary.Selected);
    }

    /// <summary>缩略图下方的真实数据行。</summary>
    void RefreshTrackMeta()
    {
        if (_trackMeta == null) return;
        TrackConfig c = TrackLibrary.Selected;
        if (c == null) { _trackMeta.text = ""; return; }
        string meta = string.Format("{0} km · {1} 圈 · {2} 弯({3}) · {4} 个 DRS · 最窄 {5:0.#}m",
            c.totalLength.ToString("0.000"), c.laps, c.cornerCount, c.cornerDirection,
            c.drsZones, c.minWidth);
        if (!string.IsNullOrEmpty(c.lapRecord))
            meta += string.Format(" · 赛道纪录 {0} {1} {2}", c.lapRecord, c.lapRecordHolder, c.lapRecordYear);
        _trackMeta.text = meta;
    }

    /// <summary>把赛道中心线画成 900x300 的俯视缩略图（Catmull-Rom 采样 + 圆头描边）。</summary>
    Sprite BuildTrackMap(TrackConfig cfg)
    {
        const int W = 900, H = 300;
        var px = new Color[W * H];
        var bg = new Color(0.045f, 0.06f, 0.085f, 1f);
        for (int i = 0; i < px.Length; i++) px[i] = bg;

        if (cfg != null && cfg.waypoints != null && cfg.waypoints.Count >= 3)
        {
            int n = cfg.waypoints.Count;
            var pts = new List<Vector2>();
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = Wp(cfg.waypoints[(i - 1 + n) % n]);
                Vector2 p1 = Wp(cfg.waypoints[i]);
                Vector2 p2 = Wp(cfg.waypoints[(i + 1) % n]);
                Vector2 p3 = Wp(cfg.waypoints[(i + 2) % n]);
                for (int k = 0; k < 10; k++) pts.Add(CatmullRom(p0, p1, p2, p3, k / 10f));
            }

            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (var q in pts)
            {
                minX = Mathf.Min(minX, q.x); maxX = Mathf.Max(maxX, q.x);
                minY = Mathf.Min(minY, q.y); maxY = Mathf.Max(maxY, q.y);
            }
            const float pad = 26f;
            float sX = (W - pad * 2f) / Mathf.Max(1f, maxX - minX);
            float sY = (H - pad * 2f) / Mathf.Max(1f, maxY - minY);
            float sc = Mathf.Min(sX, sY);
            float ox = (W - (maxX - minX) * sc) * 0.5f;
            float oy = (H - (maxY - minY) * sc) * 0.5f;

            var line = new Color(0.72f, 0.84f, 1f, 1f);
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[(i + 1) % pts.Count];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) * sc));
                for (int k = 0; k <= steps; k++)
                {
                    Vector2 q = Vector2.Lerp(a, b, k / (float)steps);
                    Stamp(px, W, H, ox + (q.x - minX) * sc, oy + (q.y - minY) * sc, 4, line);
                }
            }
            Vector2 sp0 = pts[0];
            Stamp(px, W, H, ox + (sp0.x - minX) * sc, oy + (sp0.y - minY) * sc, 8, new Color(0.20f, 1f, 0.40f));
        }

        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, W, H), new Vector2(0.5f, 0.5f));
    }

    static Vector2 Wp(Vec2 v) => new Vector2(v.x, v.z);

    static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                       + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    static void Stamp(Color[] px, int W, int H, float cx, float cy, int r, Color col)
    {
        int x0 = Mathf.Max(0, Mathf.RoundToInt(cx) - r), x1 = Mathf.Min(W - 1, Mathf.RoundToInt(cx) + r);
        int y0 = Mathf.Max(0, Mathf.RoundToInt(cy) - r), y1 = Mathf.Min(H - 1, Mathf.RoundToInt(cy) + r);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy <= r * r) px[y * W + x] = col;
            }
    }

    Slider CreateSlider(Transform parent, string name, float min, float max, float value,
                        Vector2 pos, Vector2 size, Color fillColor, UnityEngine.Events.UnityAction<float> onChanged,
                        float alpha = 1f)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        Place(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);

        var bgGo = new GameObject("Background", typeof(RectTransform));
        bgGo.transform.SetParent(go.transform, false);
        var bg = bgGo.AddComponent<Image>();
        bg.sprite = White;
        bg.color = new Color(0.10f, 0.13f, 0.18f, 0.55f * alpha);
        Stretch((RectTransform)bgGo.transform);

        var faGo = new GameObject("Fill Area", typeof(RectTransform));
        faGo.transform.SetParent(go.transform, false);
        var fa = (RectTransform)faGo.transform;
        fa.anchorMin = Vector2.zero;
        fa.anchorMax = Vector2.one;
        fa.offsetMin = new Vector2(6f, 6f);
        fa.offsetMax = new Vector2(-6f, -6f);

        var fillGo = new GameObject("Fill", typeof(RectTransform));
        fillGo.transform.SetParent(faGo.transform, false);
        var fr = (RectTransform)fillGo.transform;
        fr.anchorMin = Vector2.zero;
        fr.anchorMax = Vector2.one;
        fr.pivot = new Vector2(0f, 0.5f);
        fr.offsetMin = Vector2.zero;
        fr.offsetMax = Vector2.zero;
        var fillImg = fillGo.AddComponent<Image>();
        fillImg.sprite = White;
        fillColor.a = 0.85f * alpha;
        fillImg.color = fillColor;

        var haGo = new GameObject("Handle Slide Area", typeof(RectTransform));
        haGo.transform.SetParent(go.transform, false);
        var ha = (RectTransform)haGo.transform;
        ha.anchorMin = Vector2.zero;
        ha.anchorMax = Vector2.one;
        ha.offsetMin = new Vector2(14f, 0f);
        ha.offsetMax = new Vector2(-14f, 0f);

        var hGo = new GameObject("Handle", typeof(RectTransform));
        hGo.transform.SetParent(haGo.transform, false);
        var hr = (RectTransform)hGo.transform;
        hr.anchorMin = new Vector2(0.5f, 0.5f);
        hr.anchorMax = new Vector2(0.5f, 0.5f);
        hr.pivot = new Vector2(0.5f, 0.5f);
        float hs = Mathf.Clamp(size.y * 0.85f, 16f, 30f);
        hr.sizeDelta = new Vector2(hs, hs);
        var hImg = hGo.AddComponent<Image>();
        hImg.sprite = White;
        hImg.color = new Color(0.95f, 0.97f, 1f, 0.75f * alpha);

        var slider = go.AddComponent<Slider>();
        slider.fillRect = fr;
        slider.handleRect = hr;
        slider.targetGraphic = hImg;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = true;
        slider.value = value;
        if (onChanged != null) slider.onValueChanged.AddListener(onChanged);
        return slider;
    }

    void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    Font _font;

    Font GetFont()
    {
        if (_font != null) return _font;
        // 先挑系统里的中文字体（Unity 内置 LegacyRuntime/Arial 不一定有 CJK 字形）
        string[] cjk = { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Hiragino Sans GB",
                         "Noto Sans CJK SC", "Source Han Sans SC", "Noto Sans SC", "Arial" };
        try { _font = Font.CreateDynamicFontFromOSFont(cjk, 24); } catch { }
        if (_font == null) { try { _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { } }
        if (_font == null) { try { _font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
        if (_font == null) _font = Font.CreateDynamicFontFromOSFont("Arial", 24);
        return _font;
    }
}
