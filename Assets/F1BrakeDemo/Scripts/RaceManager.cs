using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 比赛主循环：倒计时 → 计时/分段 → 名次塔 → 轮胎与抓地 → 天气变化 → 结算。
/// 竞速赛按「圈数 + 进度」排名，计时赛单人刷圈（P0-5）。
/// </summary>
public class RaceManager : MonoBehaviour
{
    public TrackSpline track;
    public RaceHUD hud;
    public CarController playerCar;
    public PlayerBrakeInput playerInput;
    public List<CarController> cars = new List<CarController>();
    public int totalLaps = 3;
    public float countdownFrom = 4.9f;   // 5 盏灯 × 0.8s + 0.7s 保持

    public BrakeZoneSystem brakeZones;
    public Telemetry telemetry;

    public System.Action onRaceFinished;

    class CarState
    {
        public CarController car;
        public DriverPreset driver;
        public int lap;
        public float prev;
        public float lapStart;
        public float bestLap = -1f;
        public float lastLap = -1f;
        public float finish = -1f;
        public bool dnf;
        public int position = 1;
        public int hint;
        public int sector;
        public float[] sectorTimes = new float[3];
        public AIDriver ai;
        public bool ghost;          // 只有名单、没有实体车（补齐 22 位参赛人数）
        public bool eliminated;
        public float ghostProg;
        public float ghostLapT;
        public int ghostLap;
        public float ghostSpeed = 40f;
    }

    readonly List<CarState> _states = new List<CarState>();
    bool _counting, _racing, _shown;
    float _countdown, _raceTime;
    float _weatherTimer;
    float _fastestLap = -1f;
    readonly float[] _bestSector = new float[3];   // 玩家个人最快 S1/S2/S3
    float _elimTimer;
    bool _playerEliminated;
    bool _playerDnf;
    float _dnfDelay;
    bool _playerWarned;

    public bool Racing => _racing;

    public void Init(List<CarController> carList, List<DriverPreset> extras = null)
    {
        _states.Clear();
        _fastestLap = -1f;
        _shown = false;
        foreach (CarController c in carList)
        {
            c.controlsEnabled = false;
            c.Finished = false;
            c.ResetTyreState();
            _states.Add(new CarState
            {
                car = c,
                driver = c.preset,
                ai = c.GetComponent<AIDriver>(),
                lap = 0,
                prev = 0f,
                lapStart = 0f,
                sector = 0,
                sectorTimes = new float[3],
                hint = 0
            });
        }
        // 补齐参赛名单（无实体车的虚拟对手），让位置塔保持 22 位
        if (extras != null)
        {
            for (int i = 0; i < extras.Count; i++)
            {
                _states.Add(new CarState
                {
                    car = null,
                    driver = extras[i],
                    ghost = true,
                    ghostProg = 0.004f * (i + 1),
                    ghostLap = 0,
                    ghostSpeed = Mathf.Lerp(42f, 37f, extras.Count <= 1 ? 0f : (float)i / (extras.Count - 1))
                });
            }
        }

        _counting = false;
        _racing = false;
        _raceTime = 0f;
        _elimTimer = 45f;
        _playerEliminated = false;
        _playerWarned = false;
        _weatherTimer = 40f;

        // 刹车点系统 + 遥测（每次开赛重新生成，挂在赛道根节点下随之销毁）
        var sysRoot = new GameObject("RaceSystems");
        sysRoot.transform.SetParent(transform.parent != null ? transform.parent : transform, false);
        brakeZones = sysRoot.AddComponent<BrakeZoneSystem>();
        brakeZones.Init(track, hud);
        brakeZones.SetPlayer(playerCar);
        brakeZones.ResetForRace();
        // 动态刹车线：所有模式（竞速 / 计时）都铺一条绿→黄的刹车提示线，靠近刹车点变红
        BrakeLineFX.Attach(sysRoot.transform, track, playerCar, brakeZones);

        telemetry = sysRoot.AddComponent<Telemetry>();
        telemetry.Init(playerCar, brakeZones);

        if (hud != null)
        {
            hud.HideResult();
            hud.SetMessage("");
            hud.SetMode(RaceConfig.Mode == RaceMode.TimeTrial ? "TIME TRIAL · " + totalLaps + " LAPS"
                : "RACE · " + totalLaps + " LAPS");
            hud.SetLap(1, totalLaps);
            hud.SetSpeed(0f, 0);
            hud.SetSectors(null, 0, 0f, -1f, -1f, 0f);
            hud.SetTyres(72f, 0f);
            hud.SetERS(1f, true, false);
            hud.SetDRS(false);
            hud.SetPositionTower("");
            hud.SetBrake("", Color.white);
            hud.SetBrakeSummary("");
            hud.debugOn = false;
            hud.SetDebug("");
        }
    }

    public void StartCountdown()
    {
        if (_states.Count == 0) return;
        _counting = true;
        _countdown = countdownFrom;
        _racing = false;
        _shown = false;
        if (hud != null) hud.HideResult();
    }

    void Update()
    {
        if (_states.Count == 0) return;

        // 雨天：一个 wetness 驱动全链路（抓地/刹车/AI 限速/材质/天空/雾/水花），每帧推进
        WetnessSystem.Tick(Time.deltaTime);

        if (_counting)
        {
            _countdown -= Time.deltaTime;
            float elapsed = countdownFrom - _countdown;
            int lit = Mathf.Clamp(Mathf.FloorToInt(elapsed / 0.8f), 0, 5);
            if (hud != null) hud.SetStartLights(lit);
            if (_countdown <= 0f)
            {
                _counting = false;
                _racing = true;
                _raceTime = 0f;
                foreach (CarState s in _states)
                {
                    if (s.ghost)
                    {
                        s.ghostProg = 0.004f;
                        s.ghostLap = 0;
                        s.ghostLapT = 0f;
                        s.finish = -1f;
                        s.dnf = false;
                        s.eliminated = false;
                        continue;
                    }
                    s.car.controlsEnabled = true;
                    s.lap = 0;
                    s.lapStart = 0f;
                    s.bestLap = -1f;
                    s.finish = -1f;
                    s.dnf = false;
                    s.sector = 0;
                    s.sectorTimes = new float[3];
                    s.prev = track.GetProgress(s.car.transform.position, ref s.hint);
                }
                if (playerInput != null) playerInput.BeginLaunchWindow();
                if (hud != null) { hud.SetStartLights(0); hud.SetMessage("GO!"); }
                CancelInvoke(nameof(ClearMessage));
                Invoke(nameof(ClearMessage), 0.9f);
            }
            return;
        }

        if (!_racing) return;
        _raceTime += Time.deltaTime;
        float dt = Time.deltaTime;

        if (_dnfDelay > 0f)
        {
            _dnfDelay -= dt;
            if (_dnfDelay <= 0f) ShowResults();
        }

        // ---------- 天气自动变化
        _weatherTimer -= dt;
        if (_weatherTimer <= 0f)
        {
            _weatherTimer = 40f;
            if (Random.value < 0.3f && RaceConfig.Mode == RaceMode.Race)
            {
                Weather old = RaceConfig.Weather;
                Weather nw = RaceConfig.RollWeather();
                if (nw != old)
                {
                    RaceConfig.Weather = nw;
                    GameEnvironment.Apply(RaceConfig.TimeOfDay, RaceConfig.Weather);
                    WetnessSystem.SetWeather(nw);      // 湿度按速率渐变：变湿快、变干慢
                    if (hud != null) hud.SetMessage("天气变化：" + RaceConfig.WeatherName);
                    CancelInvoke(nameof(ClearMessage));
                    Invoke(nameof(ClearMessage), 2f);
                }
            }
        }

        // ---------- 虚拟对手（名单位）推进
        foreach (CarState s in _states)
        {
            if (!s.ghost || s.finish >= 0f) continue;
            s.ghostLapT += s.ghostSpeed * dt;
            s.ghostProg += s.ghostSpeed * dt / Mathf.Max(1f, track.totalLength);
            if (s.ghostProg >= 1f)
            {
                s.ghostProg -= 1f;
                s.ghostLap++;
                if (s.ghostLap >= totalLaps) s.finish = _raceTime;
            }
        }

        // ---------- 计时 / 分段 / 冲线
        float now = _raceTime;
        foreach (CarState s in _states)
        {
            if (s.ghost) continue;
            if (s.finish >= 0f) continue;

            if (s.car.TerminalDamage)
            {
                s.finish = now;
                s.dnf = true;
                s.car.controlsEnabled = false;
                if (s.car == playerCar)
                {
                    _playerDnf = true;
                    _dnfDelay = 2.0f;   // 先让玩家看清"撞车报废"提示，再弹结果
                }
                continue;
            }

            float p = track.GetProgress(s.car.transform.position, ref s.hint);

            if (s.prev > 0.72f && p < 0.25f)
            {
                s.lap++;
                float lapTime = now - s.lapStart;
                s.lastLap = lapTime;
                if (s.sector == 2)
                    s.sectorTimes[2] = lapTime - s.sectorTimes[0] - s.sectorTimes[1];
                if (s.car == playerCar)
                {
                    if (s.sectorTimes[2] > 0f) RecordSector(2, s.sectorTimes[2]);
                    if (s.sectorTimes[0] > 0f) RecordSector(0, s.sectorTimes[0]);
                    if (s.sectorTimes[1] > 0f) RecordSector(1, s.sectorTimes[1]);
                }
                if (s.bestLap < 0f || lapTime < s.bestLap) s.bestLap = lapTime;
                if (_fastestLap < 0f || lapTime < _fastestLap) _fastestLap = lapTime;
                s.lapStart = now;
                s.sector = 0;

                if (s.car == playerCar)
                {
                    if (telemetry != null) telemetry.OnLap(s.lap, lapTime);
                    if (brakeZones != null) brakeZones.ResetLap();
                }

                if (s.lap >= totalLaps)
                {
                    s.finish = now;
                    s.car.Finished = true;
                    s.car.controlsEnabled = false;
                    if (s.car == playerCar) ShowResults();
                }
            }
            else
            {
                if (s.sector == 0 && p >= 1f / 3f)
                {
                    s.sectorTimes[0] = now - s.lapStart;
                    s.sectorTimes[1] = 0f;
                    s.sectorTimes[2] = 0f;
                    s.sector = 1;
                    if (s.car == playerCar) RecordSector(0, s.sectorTimes[0]);
                }
                else if (s.sector == 1 && p >= 2f / 3f)
                {
                    s.sectorTimes[1] = now - s.lapStart - s.sectorTimes[0];
                    s.sector = 2;
                    if (s.car == playerCar) RecordSector(1, s.sectorTimes[1]);
                }
            }

            s.prev = p;
        }

        ApplyGripAndAir();
        ApplyAiAttack();
        SortPositions();
        ApplyElimination();
        RefreshHUD();

        if (brakeZones != null) brakeZones.Tick(Time.deltaTime);
        if (telemetry != null) telemetry.Tick(Time.deltaTime);
        UpdateDebug();
    }

    void RecordSector(int i, float t)
    {
        if (i < 0 || i > 2 || t <= 0.001f) return;
        if (_bestSector[i] <= 0f || t < _bestSector[i] - 0.0005f) _bestSector[i] = t;
    }

    void UpdateDebug()
    {
        if (hud == null) return;
        if (!hud.debugOn || playerCar == null)
        {
            hud.SetDebug("");
            return;
        }
        string z = "-";
        if (brakeZones != null)
            z = "P" + brakeZones.Perfect + "/E" + brakeZones.Early + "/L" + brakeZones.Late +
                " (" + brakeZones.ZoneCount + " zones)";
        hud.SetDebug(
            "SURF " + playerCar.Surface + "   V " + playerCar.Speed.ToString("0.0") + " m/s" +
            " (" + Mathf.RoundToInt(playerCar.SpeedKmh) + " kph)   grip " + playerCar.gripMultiplier.ToString("0.00") + "\n" +
            "TYRE " + Mathf.RoundToInt(playerCar.TyreTemp) + "C  wear " + Mathf.RoundToInt(playerCar.TyreWear) + "%" +
            "   dirtyAir " + playerCar.dirtyAir.ToString("0.00") + "\n" +
            "DMG F" + playerCar.FrontWingDamage + " R" + playerCar.RearWingDamage +
            " FL" + playerCar.FloorDamage + " S" + playerCar.SuspensionDamage +
            "   pace " + (playerCar.preset != null ? playerCar.preset.pace.ToString("0.000") : "-") + "\n" +
            "ZONES " + z + "   BEST " + (PlayerState().bestLap > 0f ? RaceHUD.Format(PlayerState().bestLap) : "--") +
            "\n" + (telemetry != null ? "CSV " + System.IO.Path.GetFileName(telemetry.CsvPath) : "") +
            "   [Tab 关闭]");
    }

    void ClearMessage()
    {
        if (hud != null) hud.SetMessage("");
    }

    /// <summary>局部湿度（含干湿车线）× 轮胎温度 × 磨损 → 抓地；同时算脏空气与跟车距离。</summary>
    void ApplyGripAndAir()
    {
        float globalWet = WetnessSystem.Value;
        foreach (CarState s in _states)
        {
            if (s.ghost) continue;
            CarController c = s.car;

            // 干湿车线查表：车线（±2.6m）上 wetness×0.6，线外 ×1.0 —— 纯查表，物理与视觉同步
            float lat = c.track != null ? c.track.GetLateral(c.transform.position, ref s.hint) : 0f;
            c.wetness = globalWet <= 0.001f ? 0f : WetnessSystem.TrackWetAt(lat);
            float baseGrip = WetnessSystem.GripFor(RaceConfig.Compound, c.wetness);

            float tempFactor = c.TyreTemp < 70f ? 0.95f : c.TyreTemp <= 104f ? 1f : 0.92f;
            float wearFactor = 1f - c.TyreWear * 0.0025f;
            c.tyreWearRate = RaceConfig.Tyre.wearRate;
            c.gripMultiplier = Mathf.Clamp(baseGrip * tempFactor * wearFactor, 0.42f, 1.10f);

            // 脏空气：前车 12m 内
            c.dirtyAir = 0f;
            float myProgress = c.track.GetProgress(c.transform.position, ref s.hint);
            foreach (CarState o in _states)
            {
                if (o == s || o.ghost) continue;
                float op = o.car.track.GetProgress(o.car.transform.position, ref o.hint);
                float gap = Mathf.Repeat(op - myProgress + 1f, 1f);
                float meters = gap * track.totalLength;
                if (meters > 0f && meters < 12f)
                    c.dirtyAir = Mathf.Max(c.dirtyAir, 1f - meters / 12f);
            }
        }
    }

    void ApplyAiAttack()
    {
        foreach (CarState s in _states)
        {
            if (s.ghost || s.ai == null || s.car == playerCar) continue;
            if (s.driver == null || s.driver.aggression < 0.9f) continue;
            if (s.ai.Attacking) continue;

            float myP = track.GetProgress(s.car.transform.position, ref s.hint);
            foreach (CarState o in _states)
            {
                if (o == s || o.ghost) continue;
                float op = o.car.track.GetProgress(o.car.transform.position, ref o.hint);
                float gap = Mathf.Repeat(op - myP + 1f, 1f) * track.totalLength;
                if (gap > 0f && gap < 14f && Mathf.Abs(s.car.lateralOffset - o.car.lateralOffset) < 2f)
                {
                    s.ai.TryAttack(s.car.lateralOffset > 0f ? -1f : 1f);
                    break;
                }
            }
        }
    }

    void SortPositions()
    {
        _states.Sort((a, b) => Key(b).CompareTo(Key(a)));
        for (int i = 0; i < _states.Count; i++) _states[i].position = i + 1;
    }

    static float Prog(CarState s)
    {
        if (s.ghost) return s.ghostLap + s.ghostProg;
        return s.lap + s.prev;
    }

    static float Key(CarState s)
    {
        if (s.finish >= 0f) return 1e6f - s.finish;
        if (s.ghost) return s.ghostLap + s.ghostProg;
        return s.lap + s.prev;
    }

    /// <summary>淘汰赛：起跑 14s 后开始，每 4s 判定一次，位置掉出前 5 即淘汰。</summary>
    void ApplyElimination()
    {
        if (RaceConfig.Mode != RaceMode.Race) return;
        _elimTimer -= Time.deltaTime;
        if (_elimTimer > 0f) return;
        _elimTimer = 15f;

        // 玩家第一次掉出前 5 只给警告，下一次判定还没回到前 5 才淘汰
        bool skipPlayer = false;
        if (!_playerWarned)
        {
            CarState ps = PlayerState();
            if (ps != null && !ps.dnf && ps.finish < 0f && ps.position > 5)
            {
                _playerWarned = true;
                skipPlayer = true;
                if (hud != null)
                {
                    hud.SetMessage("掉出前 5！12 秒内回到前 5，否则淘汰");
                    CancelInvoke(nameof(ClearMessage));
                    Invoke(nameof(ClearMessage), 2.4f);
                }
            }
        }

        // 每次判定只淘汰“当前最后一名”（位置 > 5 的里最靠后的那台），
        // 这样场上不会在开局 30 秒内被一次性清空，节奏接近真实比赛的前进式淘汰。
        CarState last = null;
        foreach (CarState s in _states)
        {
            if (s.dnf || s.finish >= 0f) continue;
            if (s.position <= 5) continue;
            if (skipPlayer && s.car == playerCar) continue;
            if (last == null || s.position > last.position) last = s;
        }

        int outCount = 0;
        if (last != null)
        {
            last.dnf = true;
            last.eliminated = true;
            outCount = 1;
            if (last.car != null)
            {
                last.car.controlsEnabled = false;
                if (last.ai != null) last.ai.enabled = false;
            }
            if (last.car == playerCar) _playerEliminated = true;
        }

        if (_playerEliminated)
        {
            _racing = false;
            ShowResults();
            return;
        }
        if (outCount > 0 && hud != null)
        {
            hud.SetMessage((last != null && last.car == playerCar) ? "你被淘汰了" : "最后一名淘汰（P6 以后逐台出局）");
            CancelInvoke(nameof(ClearMessage));
            Invoke(nameof(ClearMessage), 1.6f);
        }
    }

    void RefreshHUD()
    {
        if (hud == null) return;
        hud.SetLap(Mathf.Max(1, PlayerState().lap + 1), totalLaps);
        hud.SetSpeed(playerCar != null ? playerCar.SpeedKmh : 0f, GearOf(playerCar));
        hud.SetPositionTower(BuildTower());
        hud.SetDRS(playerCar != null && playerCar.SpeedKmh > 210f);
        hud.SetERS(playerCar != null && playerCar.OvertakeReady ? 1f : 0.4f,
                   playerCar != null && playerCar.OvertakeReady,
                   playerCar != null && playerCar.OvertakeActive);

        CarState ps = PlayerState();
        float lapTime = _racing && ps.finish < 0f ? _raceTime - ps.lapStart : ps.lastLap > 0f ? ps.lastLap : 0f;
        hud.SetSectors(ps.sectorTimes, ps.sector, lapTime, ps.bestLap, _fastestLap,
                       ps.bestLap > 0f ? lapTime - ps.bestLap : 0f, _bestSector);
        hud.SetTyres(ps.car.TyreTemp, ps.car.TyreWear);
    }

    CarState PlayerState()
    {
        foreach (CarState s in _states)
            if (s.car == playerCar) return s;
        return _states[0];
    }

    static int GearOf(CarController c)
    {
        if (c == null || c.SpeedKmh < 3f) return 0;
        return Mathf.Clamp(Mathf.FloorToInt(c.SpeedKmh / 26f) + 1, 1, 8);
    }

    string BuildTower()
    {
        if (RaceConfig.Mode == RaceMode.TimeTrial)
        {
            CarState ps = PlayerState();
            return "TIME TRIAL\nBEST  " + (ps.bestLap > 0f ? RaceHUD.Format(ps.bestLap) : "--:--.---")
                   + "\nFAST  " + (_fastestLap > 0f ? RaceHUD.Format(_fastestLap) : "--:--.---");
        }

        // 22 车全场：只显示前 10 + 玩家所在位置，避免面板溢出屏幕
        var sb = new StringBuilder();
        foreach (CarState s in _states)
        {
            bool isPlayer = s.car == playerCar;
            if (s.position > 10 && !isPlayer) continue;
            if (s.position == 11 && !isPlayer) continue;
            if (s.position > 10) sb.Append("  ···\n");
            sb.Append(RowText(s));
        }
        return sb.ToString();
    }

    string RowText(CarState s)
    {
        Color col = s.driver != null ? s.driver.teamColor : Color.white;
        string hex = ColorUtility.ToHtmlStringRGB(col);
        // 用累计圈进度算差距（完赛后 Key 带 1e6 偏移，会把差距炸到千万级）
        float leaderProg = Prog(_states[0]);
        float myProg = Prog(s);
        float gapSec = Mathf.Clamp((leaderProg - myProg) * track.totalLength / 45f, 0f, 599f);
        string gap = s.position == 1 ? "--.---" : "+" + Mathf.Max(0f, gapSec).ToString("0.000");
        if (s.eliminated) gap = "<color=#d9433f>OUT</color>";
        else if (s.dnf) gap = "DNF";
        string name = s.driver != null ? s.driver.shortName : (s.car != null ? s.car.name : "AI");
        string row = "<color=#" + hex + ">■</color> " + s.position + ". " + name + "  " + gap + "\n";
        return s.eliminated ? "<color=#7a7f88>" + row + "</color>" : row;
    }

    void ShowResults()
    {
        if (_shown) return;
        _shown = true;
        _racing = false;

        var sb = new StringBuilder();
        sb.AppendLine(_playerDnf ? "撞车报废 · DNF"
            : _playerEliminated
            ? "ELIMINATED · 掉出前 5 被淘汰"
            : RaceConfig.Mode == RaceMode.TimeTrial ? "TIME TRIAL RESULT" : "RACE RESULT");
        sb.AppendLine();

        var hudRows = new System.Collections.Generic.List<string>();

        if (RaceConfig.Mode == RaceMode.TimeTrial)
        {
            CarState ps = PlayerState();
            sb.AppendLine("最快圈  " + (ps.bestLap > 0f ? RaceHUD.Format(ps.bestLap) : "--"));
            sb.AppendLine("上一圈  " + (ps.lastLap > 0f ? RaceHUD.Format(ps.lastLap) : "--"));
            sb.AppendLine("轮胎磨损 " + Mathf.RoundToInt(ps.car.TyreWear) + "%   车损 " + ps.car.DamageLevel);
        }
        else
        {
            _states.Sort((a, b) =>
            {
                float ka = a.dnf ? 1e7f : a.finish >= 0f ? a.finish : 1e6f;
                float kb = b.dnf ? 1e7f : b.finish >= 0f ? b.finish : 1e6f;
                return ka.CompareTo(kb);
            });
            var rows = new System.Collections.Generic.List<string>();
            int playerRow = -1;
            for (int i = 0; i < _states.Count; i++)
            {
                CarState s = _states[i];
                string name = s.car == playerCar ? "YOU" : (s.driver != null ? s.driver.shortName : "AI");
                string time = s.dnf ? "DNF" : s.finish >= 0f ? RaceHUD.Format(s.finish) : "--";
                string best = s.bestLap > 0f ? RaceHUD.Format(s.bestLap) : "--";
                rows.Add(string.Format("{0}. {1,-4}  {2}   最快 {3}", i + 1, name, time, best));
                if (s.car == playerCar) playerRow = i;
            }
            // 日志里保留完整名单；HUD 只显示前 10 + 玩家行（22 行会溢出糊成一团）
            for (int i = 0; i < rows.Count; i++) sb.AppendLine(rows[i]);
            hudRows.AddRange(rows.GetRange(0, Mathf.Min(10, rows.Count)));
            if (playerRow >= 10)
            {
                hudRows.Add("…");
                hudRows.Add(rows[playerRow]);
            }
            sb.AppendLine();
            sb.AppendLine("最快圈 " + (_fastestLap > 0f ? RaceHUD.Format(_fastestLap) : "--"));
        }

        sb.AppendLine();
        if (brakeZones != null)
            sb.AppendLine("刹车点 完美 " + brakeZones.Perfect + " · 早 " + brakeZones.Early +
                          " · 晚 " + brakeZones.Late);
        if (telemetry != null)
        {
            sb.AppendLine(telemetry.LastLapLine);
            sb.AppendLine("遥测 CSV: " + telemetry.CsvPath);
            telemetry.OnFinish();
        }

        if (hud != null)
        {
            hud.SetMessage("");
            string head = sb.ToString();
            int cut = head.IndexOf("\n\n");
            // 头部（标题/轮胎/车损）+ 精简排名 + 尾部统计
            var hudText = new System.Text.StringBuilder();
            hudText.Append(head.Substring(0, cut >= 0 ? cut : head.Length).TrimEnd());
            hudText.AppendLine();
            hudText.AppendLine();
            for (int i = 0; i < hudRows.Count; i++) hudText.AppendLine(hudRows[i]);
            hudText.AppendLine();
            hudText.Append("最快圈 " + (_fastestLap > 0f ? RaceHUD.Format(_fastestLap) : "--"));
            if (brakeZones != null)
                hudText.Append("\n刹车点 完美 " + brakeZones.Perfect + " · 早 " + brakeZones.Early + " · 晚 " + brakeZones.Late);
            hud.ShowResult(hudText.ToString());
        }
        if (onRaceFinished != null) onRaceFinished();
    }
}
