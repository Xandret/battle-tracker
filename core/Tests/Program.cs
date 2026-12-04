// ═══════════ Тесты движка на C# ═══════════
// Главный тест — эталон v29: 400 сценариев из shared/golden отыгрываются так же, как в трекере,
// строка в строку. Запуск: dotnet run --project Tests (из core/). Код возврата 0 — всё зелёное.
// dotnet run --project Tests -- calibrate [ходов рукопашной] [ходов стрельбы] — сверка модели со столом: shared/calibration/*
// (или calibrate-melee / calibrate-ranged по отдельности)
// dotnet run --project Tests -- polygon — полигон движения (Г55): core/polygon/polygon.html
// dotnet run -c Release --project Tests -- bench-paths [зазор между линиями, м] [figs] — замер путей (FlowField) на карте 4000 × 3000 м; figs — старые фигурки-капсулы
using System.Text.Json;
using BattleCore;

var tests = new List<(string Name, Action Run)>();
void Test(string name, Action run) => tests.Add((name, run));
void Eq<T>(T actual, T expected, string what)
{
    if (!EqualityComparer<T>.Default.Equals(actual, expected))
        throw new Exception($"{what}: ожидалось «{expected}», получено «{actual}»");
}

string root = FindRoot();
JsonElement ReadJson(string rel) => JsonDocument.Parse(File.ReadAllText(Path.Combine(root, rel))).RootElement;

// ── основа: генератор и числа как в JS ──
Test("mulberry32 совпадает с JS", () =>
{
    var r = new Mulberry32(42u);
    double[] js = { 0.6011037519201636, 0.44829055899754167, 0.8524657934904099, 0.6697340414393693, 0.17481389874592423 };
    foreach (var v in js) Eq(r.Next(), v, "mulberry32(42)");
    var q = new Mulberry32(4294967295u);
    Eq(q.Next(), 0.8964226141106337, "mulberry32(2³²−1) #1");
    Eq(q.Next(), 0.189478256739676, "mulberry32(2³²−1) #2");
});
Test("округление и печать чисел как в JS", () =>
{
    Eq(Js.Round(2.5), 3.0, "Math.round(2.5)");
    Eq(Js.Round(-2.5), -2.0, "Math.round(−2.5)");
    Eq(Js.Round(0.49999999999999994), 0.0, "Math.round(0.49999999999999994)");
    Eq(Js.R1(1323.94), 1323.9, "r1(1323.94)");
    Eq(Js.Num(Js.R1(-0.04)), "0", "минус ноль печатается как 0");
    Eq(Js.Num(0.1 + 0.2), "0.30000000000000004", "String(0.1 + 0.2)");
    Eq(Js.Num(1323.9), "1323.9", "String(1323.9)");
    Eq(Js.Num(415), "415", "целое без .0");
});

// ── эталон v29: как engine.test.mjs трекера ──
var scenarios = ReadJson("shared/golden/scenarios.json");
var golden = ReadJson("shared/golden/golden.json");
Test("эталон содержит все сценарии", () => Eq(golden.GetArrayLength(), scenarios.GetArrayLength(), "число сценариев"));
foreach (var sc in scenarios.EnumerateArray())
{
    int n = sc.GetProperty("n").GetInt32();
    var g = golden[n];
    Test($"сценарий {n}: {sc.GetProperty("action").GetProperty("kind").GetString()}", () => RunScenario(sc, g));
}

void RunScenario(JsonElement sc, JsonElement g)
{
    var st = sc.GetProperty("state");
    var units = st.GetProperty("units").EnumerateArray().Select(UnitFromJson).ToList();
    var commanders = st.GetProperty("commanders").EnumerateArray().Select(CommanderFromJson).ToList();
    var factions = st.GetProperty("factions").EnumerateArray()
        .ToDictionary(f => f.GetProperty("id").GetInt32(), f => f.GetProperty("name").GetString());
    var rng = new Mulberry32(sc.GetProperty("seed").GetDouble());
    var ctx = new EngineContext
    {
        Rules = Rules.Base,
        Rng = rng.Next,
        CommanderOf = u => commanders.FirstOrDefault(c => c.Id == u.CommanderId),
        FactionName = id => id.HasValue && factions.TryGetValue(id.Value, out var name) ? name : "Без фракции",
    };
    void Apply(int id, Patch p) { var u = units.First(x => x.Id == id); p.ApplyTo(u); }

    var a = sc.GetProperty("action");
    string kind = a.GetProperty("kind").GetString();
    string title, tone; List<string> lines;
    double turn = st.GetProperty("turn").GetDouble();
    if (kind == "battle")
    {
        var A = units.First(u => u.Id == a.GetProperty("att").GetInt32());
        var B = units.First(u => u.Id == a.GetProperty("def").GetInt32());
        var q = a.GetProperty("req");
        var req = new BattleRequest
        {
            Mode = q.GetProperty("mode").GetString(),
            SitPct = q.GetProperty("sitPct").GetDouble(),
            FatigueMode = q.GetProperty("fatigueMode").GetString(),
            Mutual = q.GetProperty("mutual").GetBoolean(),
            Charge = q.GetProperty("charge").GetBoolean(),
            CounterCharge = q.GetProperty("counterCharge").GetBoolean(),
        };
        var r = Combat.ResolveBattle(A, B, req, ctx);
        foreach (var p in r.Patches) Apply(p.Id, p.Patch);
        title = r.Title; lines = r.Lines; tone = r.Tone;
    }
    else if (kind == "morale" || kind == "flee")
    {
        var u = units.First(x => x.Id == a.GetProperty("id").GetInt32());
        var r = kind == "morale" ? MoraleRules.MoraleCheck(u, ctx) : MoraleRules.FleeCheck(u, ctx);
        Apply(u.Id, r.Patch);
        title = r.Title; lines = r.Lines; tone = r.Tone;
    }
    else
    {
        var r = Turn.EndTurn(units, ctx);
        units = r.Units; turn += 1;
        title = $"— Конец хода {Js.Num(turn - 1)} —";
        lines = r.Lines.Count > 0 ? r.Lines : new List<string> { "Без изменений" };
        tone = "info";
    }

    var gl = g.GetProperty("log");
    Eq(title, gl.GetProperty("title").GetString(), "заголовок записи журнала");
    var glines = gl.GetProperty("lines").EnumerateArray().Select(x => x.GetString()).ToList();
    for (int i = 0; i < Math.Max(lines.Count, glines.Count); i++)
        Eq(i < lines.Count ? lines[i] : "(нет строки)", i < glines.Count ? glines[i] : "(нет строки)", $"строка журнала {i + 1}");
    Eq(tone, gl.GetProperty("tone").GetString(), "тон записи");
    Eq(turn, g.GetProperty("turn").GetDouble(), "номер хода");
    foreach (var gu in g.GetProperty("units").EnumerateArray())
    {
        var eu = units.First(u => u.Id == gu.GetProperty("id").GetInt32());
        foreach (var prop in gu.EnumerateObject())
            Eq(FieldOf(eu, prop.Name), JsonValue(prop.Value), $"отряд {eu.Id}, поле {prop.Name}");
    }
}

// ── И1: строй, фигурки, ход за столом ──
Test("строй в метрах совпадает с трекером (battlemap.footprint)", () =>
{
    var R = Rules.Base;
    Footprint F(string type, double n) => Formation.Of(new Unit { Type = type, Soldiers = n }, R);
    Eq((F("infantry", 1000).Front, F("infantry", 1000).Depth), (125.0, 8.0), "пехота 1000");
    Eq((F("cavalry", 1000).Front, F("cavalry", 1000).Depth), (300.0, 15.0), "конница 1000");
    Eq((F("pike", 1000).Front, F("pike", 1000).Depth), (100.0, 10.0), "пикинёры 1000");
    Eq((F("archer", 300).Front, F("archer", 300).Depth), (60.0, 5.0), "стрелки 300");
    Eq((F("infantry", 500).Front, F("infantry", 500).Depth), (63.0, 8.0), "потери сужают фронт");
    Eq((F("infantry", 3).Front, F("infantry", 3).Depth), (1.0, 3.0), "горстка в одну колонну");
});
Test("раскладка на фигурки (Г32, старый режим тел — Rules.Figures): 1000 пехоты по 10 — квадратики 5 × 2, 4 ряда по 25", () =>
{
    var u = new Unit { Id = 7, Type = "infantry", Soldiers = 1000 };
    Eq(Formation.Shape(u, 10, Rules.Figures), (5, 2), "форма пехоты");
    var figs = Formation.Layout(u, 10, Rules.Figures);
    Eq(figs.Count, 100, "фигурок");
    Eq(figs.Sum(f => f.Men), 1000.0, "бойцов всего");
    Eq(figs.Max(f => f.Rank), 3, "последний ряд квадратиков");
    var front = figs.Where(f => f.Rank == 0).ToList();
    Eq(front.Count, 25, "квадратиков в переднем ряду");
    Eq(front.Sum(f => f.Width), 125.0, "ширина переднего ряда = фронт строя");
    Eq((front[0].Width, front[0].Depth, front[0].Men), (5.0, 2.0, 10.0), "квадратик 5 × 2 м");
    Eq(front.Min(f => f.X - f.Width / 2), -62.5, "левый край строя");
    Eq(front[0].Y, -3.0, "передний ряд — у переднего края (шеренги 1–2)");
    var half = Formation.Layout(new Unit { Type = "infantry", Soldiers = 500 }, 10, Rules.Figures);
    Eq(half.Sum(f => f.Men), 500.0, "500 бойцов");
    Eq(half.Where(f => f.Rank == 0).Sum(f => f.Width), 63.0, "потери сужают фронт — как фишка трекера");
    Eq(Formation.Layout(u, 1, Rules.Figures).Count, 1000, "1:1 — по фигурке на бойца");
    Eq(Formation.Shape(new Unit { Type = "pike", Soldiers = 1000 }, 10, Rules.Figures), (5, 2), "пикинёры: 10 шеренг — тоже 5 × 2");
    Eq(Formation.Shape(new Unit { Type = "archer", Soldiers = 1000 }, 10, Rules.Figures), (2, 5), "стрелки: 5 шеренг — колонки 2 × 5");
    Eq(Formation.Shape(new Unit { Type = "cavalry", Soldiers = 1000 }, 10, Rules.Figures), (10, 1), "конница: 5 шеренг — 10 всадников в ряд");
    Eq(Formation.Layout(new Unit { Type = "cavalry", Soldiers = 1000 }, 10, Rules.Figures).Count, 100, "конница 5 × 200 по 10");
});
Test("масштаб фигурок под битву (Г24)", () =>
{
    Eq(Formation.ScaleFor(2500), 1.0, "стычка 1:1");
    Eq(Formation.ScaleFor(33000), 10.0, "Второй Пикшарп 1:10");
    Eq(Formation.ScaleFor(90000), 20.0, "огромное сражение 1:20");
});
Test("ход за столом: одно зерно — один исход; натиск бьёт сильнее", () =>
{
    var inf = Templates.Get("infantry"); var kn = Templates.Get("knights");
    TurnOutcome Run(bool charge, uint seed) => Tabletop.Turn(kn.Make(1, "Рыцари", 1000, 1), inf.Make(2, "Пехота", 1000, 2),
        new TurnSetup { ChargeA = charge }, new EngineContext { Rng = new Mulberry32(seed).Next });
    var x = Run(true, 5); var y = Run(true, 5);
    Eq((x.LossA, x.LossB), (y.LossA, y.LossB), "воспроизводимость");
    double withCharge = 0, without = 0;
    for (uint s = 1; s <= 200; s++) { withCharge += Run(true, s).LossB; without += Run(false, s).LossB; }
    if (!(withCharge > without * 1.5)) throw new Exception($"натиск: {withCharge} против {without}");
});

// ── И1: поштучная рукопашная (Г26–Г30) ──
TurnOutcome Mel(string ta, string tb, uint seed, TurnSetup s = null, MeleeOptions o = null)
{
    s ??= new TurnSetup(); o ??= new MeleeOptions { FullContact = true };
    var A = Templates.Get(ta); var B = Templates.Get(tb);
    var (pa, pb) = MeleeSim.Setup(A.Make(1, A.Name, 1000, 1), B.Make(2, B.Name, 1000, 2), s, o, Rules.Base);
    return MeleeSim.Turn(pa, pb, s.ChargeA, s.Ground, new EngineContext { Rng = new Mulberry32(seed).Next }, o);
}
Test("поштучная рукопашная: одно зерно — один исход, в конце хода целые солдаты", () =>
{
    var x = Mel("infantry", "infantry", 7); var y = Mel("infantry", "infantry", 7);
    Eq((x.LossA, x.LossB), (y.LossA, y.LossB), "воспроизводимость");
    Eq(x.LossA == Math.Floor(x.LossA) && x.LossB == Math.Floor(x.LossB), true, "целые солдаты");
    Eq(x.Strikes, 4, "пехота на пехоту: у каждой стороны атака и ответ — 4 окна");
    Eq(Mel("guard", "infantry", 7).Strikes, 5, "гвардия (дисц. 80+): 2 атаки + ответ; пехота: атака + 1 ответ");
});
Test("натиск — всплеск (Г29): первые 2 с цель не отвечает, потом бьются", () =>
{
    var o = Mel("knights", "infantry", 3, new TurnSetup { ChargeA = true });
    var at2 = o.Timeline.First(p => p[0] == 2);
    Eq(at2[1], 1000.0, "рыцари никого не потеряли за первые 2 с");
    Eq(at2[2] < 1000, true, "пехота уже теряет людей");
    Eq(o.LossA > 0, true, "потом пехота бьёт своей атакой");
    var p = Mel("knights", "pikemen", 3, new TurnSetup { ChargeA = true });
    Eq(p.Timeline.First(q => q[0] == 2)[1] < 1000, true, "пики во фронт гасят натиск — рыцари теряют людей с первых секунд");
});
Test("полный контакт (Г27): пехота на пехоту — средние потери стола ±10%", () =>
{
    double tA = 0, tB = 0, mA = 0, mB = 0;
    var inf = Templates.Get("infantry");
    for (uint i = 1; i <= 200; i++)
    {
        var t = Tabletop.Turn(inf.Make(1, "A", 1000, 1), inf.Make(2, "B", 1000, 2), new TurnSetup(), new EngineContext { Rng = new Mulberry32(i).Next });
        var m = Mel("infantry", "infantry", i + 5000);
        tA += t.LossA; tB += t.LossB; mA += m.LossA; mB += m.LossB;
    }
    if (Math.Abs(mA / tA - 1) > 0.1 || Math.Abs(mB / tB - 1) > 0.1)
        throw new Exception($"стол {tA / 200:0}/{tB / 200:0}, модель {mA / 200:0}/{mB / 200:0}");
});
Test("лоб в лоб без заворота (Г27): рыцари 300 м против пехоты 125 м — в бою половина рыцарей", () =>
{
    var o = Mel("knights", "infantry", 1, null, new MeleeOptions());
    if (!(o.EngagedA >= 0.45 && o.EngagedA <= 0.55)) throw new Exception($"рыцари в бою: {o.EngagedA:0.00}");
    Eq(o.EngagedB, 1.0, "пехота в бою вся");
});

// ── И1: стрельба по баллистике (Г33, Г37–Г41) ──
TurnOutcome Shoot(string ta, string tb, uint seed, TurnSetup s = null, RangedOptions o = null, Rules r = null, Action<Placed, Placed> tweak = null)
{
    s ??= new TurnSetup(); o ??= new RangedOptions(); r ??= Rules.Base;
    var A = Templates.Get(ta); var B = Templates.Get(tb);
    var (pa, pb) = RangedSim.Setup(A.Make(1, A.Name, 1000, 1), B.Make(2, B.Name, 1000, 2), s, r);
    tweak?.Invoke(pa, pb);
    return RangedSim.Turn(pa, pb, new EngineContext { Rules = r, Rng = new Mulberry32(seed).Next }, o);
}
Test("баллистика: скорость лука, полёт без воздуха по школьной формуле, прицел в точку", () =>
{
    var bow = Rules.Base.Ranged.Bows["longbow"];
    if (Math.Abs(Ballistics.V0(bow) - 56.92) > 0.05) throw new Exception($"v0 = {Ballistics.V0(bow)}");
    double v = 50, th = 20 * Math.PI / 180, d = 120;
    double exact = d * Math.Tan(th) - 9.81 * d * d / (2 * v * v * Math.Cos(th) * Math.Cos(th));
    double got = Ballistics.HeightAt(v, th, 0, 9.81, d, 0.02);
    if (Math.Abs(got - exact) > 0.01) throw new Exception($"z({d}) = {got:0.000}, должно {exact:0.000}");
    double k = Ballistics.DragK(bow, Rules.Base.Ranged), v0 = Ballistics.V0(bow);
    double low = Ballistics.Aim(v0, k, 9.81, 100, -0.4, 0.02).Value;
    if (Math.Abs(Ballistics.HeightAt(v0, low, k, 9.81, 100, 0.02) + 0.4) > 0.01) throw new Exception("настильный прицел мимо");
    double high = Ballistics.Aim(v0, k, 9.81, 100, -0.4, 0.02, high: true).Value;
    if (Math.Abs(Ballistics.HeightAt(v0, high, k, 9.81, 100, 0.02) + 0.4) > 0.01) throw new Exception("навесной прицел мимо");
    Eq(high > low + 0.5, true, "навес круче настильного");
    Eq(Ballistics.Aim(v0, k, 9.81, 400, 0, 0.02) == null, true, "400 м боевому луку не достать");
});
Test("стрельба: одно зерно — один исход; по своим не бьют; пехота на 100 м не отвечает", () =>
{
    var x = Shoot("archers", "infantry", 11); var y = Shoot("archers", "infantry", 11);
    Eq((x.LossA, x.LossB, x.Shots.Arrows), (y.LossA, y.LossB, y.Shots.Arrows), "воспроизводимость");
    Eq(x.Shots.HitsFriendly, 0L, "стрелы по своим на 100 м");
    Eq(x.LossA, 0.0, "потери стрелков");
    Eq(x.Shots.Arrows > 1000 && x.Shots.Arrows < 8000, true, $"стрел за ход: {x.Shots.Arrows}");
    Eq(Shoot("archers", "archers", 11).LossA > 0, true, "лучники-цель отвечают стрелами");
});
Test("опорная стычка (Г37): лучники → пехота, 100 м — средние стола ±10%", () =>
{
    double t = 0, m = 0; var A = Templates.Get("archers"); var B = Templates.Get("infantry");
    for (uint i = 1; i <= 200; i++)
    {
        t += TabletopVolley.Turn(A.Make(1, "A", 1000, 1), B.Make(2, "B", 1000, 2), new TurnSetup(), new EngineContext { Rng = new Mulberry32(i).Next }).LossB;
        m += Shoot("archers", "infantry", i + 3000).LossB;
    }
    if (Math.Abs(m / t - 1) > 0.1) throw new Exception($"стол {t / 200:0}, модель {m / 200:0}");
});
Test("баллистика сверх стола: вблизи смертоноснее, в спину вдвое, лес укрывает (Г38)", () =>
{
    double Mean(Func<uint, TurnOutcome> f) { double s = 0; for (uint i = 1; i <= 40; i++) s += f(i).LossB; return s / 40; }
    double at100 = Mean(i => Shoot("archers", "infantry", i));
    double at30 = Mean(i => Shoot("archers", "infantry", i, new TurnSetup { Distance = 30 }));
    double back = Mean(i => Shoot("archers", "infantry", i, null, null, null, (pa, pb) => pb.Facing = 180));
    double forest = Mean(i => Shoot("archers", "infantry", i, null, new RangedOptions { Forest = (x, y) => y > -14 }));
    if (!(at30 > at100 * 1.2)) throw new Exception($"30 м: {at30:0}, 100 м: {at100:0}");
    if (!(back > at100 * 1.6)) throw new Exception($"в спину: {back:0}, в лицо: {at100:0}");
    if (!(forest < at100 * 0.9)) throw new Exception($"в лесу: {forest:0}, в поле: {at100:0}");
});

// ── карта 6а: общие сценарии с трекером (правило 7) — shared/golden/map.json, см. MapCases.cs ──
if (args.Length > 0 && args[0] == "bench-paths") { BenchPaths(args.Length > 1 ? double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 400, args.Contains("figs"), args.Contains("reserve"), args.Where(a => a.Length > 1 && a[0] == 'k' && char.IsDigit(a[1])).Select(a => int.Parse(a.Substring(1))).FirstOrDefault(), args.Where(a => a.StartsWith("rows")).Select(a => int.Parse(a.Substring(4))).FirstOrDefault()); return 0; }
if (args.Length > 0 && args[0] == "orders") { foreach (var (n, r) in OrdersTests.All()) { try { r(); Console.WriteLine("✓ " + n); } catch (Exception e) { Console.WriteLine("✘ " + n + ": " + e.Message); } } return 0; }
if (args.Length > 0 && args[0] == "b1-cross") { MenBodyProbe.Cross(); return 0; }
if (args.Length > 0 && args[0] == "b1-river") { MenBodyProbe2.River(); return 0; }
if (args.Length > 0 && args[0] == "b1-bench") { MenBodyBench.Run(); return 0; }
if (args.Length > 0 && args[0] == "battle-figs") { BattleTests.Use = Rules.Figures; foreach (var (n, r) in BattleTests.All()) { var sw = System.Diagnostics.Stopwatch.StartNew(); try { r(); Console.WriteLine($"✓ {n} ({sw.Elapsed.TotalSeconds:0.0} с)"); } catch (Exception e) { Console.WriteLine($"✘ {n}: {e.Message} ({sw.Elapsed.TotalSeconds:0.0} с)"); } } return 0; }
if (args.Length > 0 && args[0] == "b2") { MenMeleeProbe.Run(args.Length > 1 ? args[1] : null); return 0; }
if (args.Length > 0 && args[0] == "b3-rally") { MenRallyProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "b3-unwrap") { MenUnwrapProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "b3-g44") { MenG44Probe.Run(); return 0; }
if (args.Length > 0 && args[0] == "g94b") { MenTurnBattleProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "g90-pike") { MenPikeFrontProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "g90-depth") { MenChargeDepthProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "g90") { MenChargeProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "g86") { MenRigidProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "g94") { MenTurnProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "g81") { MenRetreatProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "fleew") { MenFleeWidthProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "lake") { MenLakeTrace.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "gap") { MenGapProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "wheel") { MenWheelProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "house") { MenHouseProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "walls") { ArrowWallProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "garrison") { GarrisonProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "gate") { GateProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "duel") { DuelProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "ai") { AiProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "snap-bench") { SnapBenchProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "penet") { PenetrationProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "jerk-big") { MenJerkBigProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "ford") { FordProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "forest") { MenForestProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "tune") { MenTuneProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "jerk-trace") { MenJerkTrace.Run(); return 0; }
if (args.Length > 0 && args[0] == "jerk") { MenJerkProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "g87-hit") { MenScaleHitProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "g87-lay") { MenScaleLayoutProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "g87") { MenScaleProbe.Run(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "b3-flee") { MenFleeProbe.Run(); return 0; }
if (args.Length > 0 && args[0] == "b2-mix") { MenMeleeMix.Run(); return 0; }
if (args.Length > 0 && args[0] == "b2-knights") { MenMeleeKnights.Run(); return 0; }
if (args.Length > 0 && args[0] == "b2-flank") { MenMeleeFlank.Run(); return 0; }
if (args.Length > 0 && args[0] == "b1-ov") { MenBodyProbe3.Overlaps(args.Skip(1).ToArray()); return 0; }
if (args.Length > 0 && args[0] == "b1") { foreach (var (n, r) in MenBodyTests.All()) { var sw = System.Diagnostics.Stopwatch.StartNew(); try { r(); Console.WriteLine($"✓ {n} ({sw.Elapsed.TotalSeconds:0.0} с)"); } catch (Exception e) { Console.WriteLine($"✘ {n}: {e.Message} ({sw.Elapsed.TotalSeconds:0.0} с)"); } } return 0; }
if (args.Length > 0 && args[0] == "men") { foreach (var (n, r) in MenTests.All()) { try { r(); Console.WriteLine("✓ " + n); } catch (Exception e) { Console.WriteLine("✘ " + n + ": " + e.Message); } } return 0; }
if (args.Length > 0 && args[0] == "jumps") { var all = Polygon.Jumps(); Console.WriteLine($"прыжков {all.Count}"); foreach (var l in all.Take(20)) Console.WriteLine("  " + l); return 0; }
foreach (var (name, run) in MapCases.All(ReadJson("shared/golden/map.json"))) Test(name, run);

// ── шаблоны отрядов: общие сценарии с трекером (правило 7) — shared/golden/templates.json, см. TemplateCases.cs ──
if (args.Length > 0 && args[0] == "templates") { foreach (var (n, r) in TemplateCases.All(ReadJson("shared/golden/templates.json"))) { try { r(); Console.WriteLine("✓ " + n); } catch (Exception e) { Console.WriteLine("✘ " + n + ": " + e.Message); } } return 0; }
foreach (var (name, run) in TemplateCases.All(ReadJson("shared/golden/templates.json"))) Test(name, run);

// ── И1: движение строя фигурками (Г31 шаг 1; Г52–Г54), см. MoveTests.cs ──
foreach (var (name, run) in MoveTests.All()) Test(name, run);

// ── И1: бой в движении (БД1; Г62–Г64), см. BattleTests.cs ──
foreach (var (name, run) in BattleTests.All()) Test(name, run);
foreach (var (name, run) in AiTests.All()) Test(name, run);   // Г113: ИИ-помощник, Г116: оценка обстановки
// ── данные для рисунка (В6), см. LookTests.cs ──
foreach (var (name, run) in LookTests.All()) Test(name, run);
// ── живые бойцы (Г75–Г78), см. MenTests.cs ──
foreach (var (name, run) in MenTests.All()) Test(name, run);
foreach (var (name, run) in MenBodyTests.All()) Test(name, run);   // Б1: бойцы — тела (Г82, Г92)
// ── приказы и ход (И2, Г79–Г81), см. OrdersTests.cs ──
foreach (var (name, run) in OrdersTests.All()) Test(name, run);
// Г118: мерило гладкого движения вместо порога 45 м/с — по всем сценам полигона, по каждому бойцу, кадр 0,2 с: скорость не выше своей
// наибольшей +10 %, конь не едет назад и вбок быстрее шага, курс не быстрее 90/180 °/с, разгон и тормоз не резвее нормы. Пока —
// планка-трещотка (Smooth.MaxShare, MaxGrossShare — черновик): доля нарушений среди замеров и доля грубых (больше GrossK пределов)
Test("мерило гладкости (Г118): по всем сценам полигона доля нарушений и доля грубых (> 4 пределов) не выше планки Rules.Smooth; грубых «скорость» и «конь задом/вбок» быстрее 2 норм — нет", () =>
{
    var S = Rules.Base.Smooth;
    var rep = Polygon.Smooth();
    double share = rep.Samples > 0 ? rep.Count / (double)rep.Samples : 0;
    int gross = rep.Recs.Count(r => r.val > r.lim * S.GrossK);
    double grossShare = rep.Samples > 0 ? gross / (double)rep.Samples : 0;
    var tele = rep.Recs.Where(r => (r.kind == "скорость" || r.kind == "конь задом" || r.kind == "конь вбок") && r.val > 2 * Rules.Base.Gait.HorseGallop).ToList();   // Г126: «телепорт» — быстрее двух галопов
    string by = string.Join(", ", rep.ByKind.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}"));
    if (share > S.MaxShare || grossShare > S.MaxGrossShare || tele.Count > 0)
        throw new Exception($"нарушений {rep.Count} из {rep.Samples} ({share * 100:0.00} % при планке {S.MaxShare * 100:0.0} %), грубых {gross} ({grossShare * 100:0.000} % при планке {S.MaxGrossShare * 100:0.00} %), телепортов {tele.Count}: {by}{(tele.Count > 0 ? " | " + tele[0].line : "")}");
});

if (args.Length > 0 && args[0] == "polygon") { Polygon.Write(root); return 0; }
// Г118: мерило гладкости по сценам полигона (dotnet run --project Tests -- smooth [сцена…] [--all]): счёт по видам и первые примеры
// разбор боя из игры (кнопка «Сохранить бой для разбора»): replay <файл.jbf> [ходов=1] [выгрузка.csv шаг_с] — заметка Алекса, ход за ходом:
// где отряды, кто упёрся, кто бежит, журнал хода; выгрузка — положения бойцов для раскадровки (draw.py: время;отряд;№;x;y;курс;место x;y;жёсткий)
if (args.Length > 1 && args[0] == "replay")
{
    var ses = BattleFile.Load(args[1], out var info);
    int turns = args.Length > 2 ? int.Parse(args[2]) : 1;
    string dump = args.Length > 3 ? args[3] : null; double every = args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 1;
    Console.WriteLine($"«{info.Note}» — ход {info.Turn}, сборка {info.Build}, сохранено {info.Saved}; отрядов {ses.Battle.Movers.Count}, бойцов {ses.Battle.Movers.Sum(m => m.Men.Count(x => x.Alive))}");
    if (dump != null && System.IO.File.Exists(dump)) System.IO.File.Delete(dump);
    var bt = ses.Battle; double clock0 = bt.Clock;
    for (int t = 0; t < turns && ses.Phase != Phase.Over; t++)
    {
        double last = -1;
        ses.Go();
        while (ses.Step(st =>
        {
            double now = bt.Clock - clock0 + st;
            if (dump == null || now - last < every - 1e-6) return; last = now;
            using var w = System.IO.File.AppendText(dump);
            foreach (var m in bt.Movers) foreach (var man in m.Men.Where(x => x.Alive))
            { var h = Soldiers.HomeOf(m, man); w.WriteLine(FormattableString.Invariant($"{now:0.0};{m.P.U.Name};{man.Id};{man.X:0.00};{man.Y:0.00};{man.Facing:0};{h.x:0.00};{h.y:0.00};{(man.WasRigid ? 1 : 0)}")); }
        })) { }
        Console.WriteLine($"── ход {ses.Turn - 1}");
        foreach (var m in bt.Movers)
        {
            var alive = m.Men.Where(x => x.Alive).ToList();
            double far = alive.Count > 0 ? alive.Max(x => { var h = Soldiers.HomeOf(m, x); return JsMath.Hypot(h.x - x.X, h.y - x.Y); }) : 0;
            Console.WriteLine($"  «{m.P.U.Name}» ({m.P.X:0},{m.P.Y:0}) курс {m.P.Facing:0} {m.P.U.Status} бойцов {alive.Count}{(m.Order != null ? $" приказ {m.Order.Kind}{(m.Order.Kind == OrderKind.Attack ? " на " + m.Order.TargetId : "")}" : "")}{(m.Done ? " дошёл" : "")}{(m.Held ? " упёрся" : "")}{(m.InMelee ? " в бою" : "")}{(m.Fleeing ? " бежит" : "")}; дальше всех от места {far:0} м{(bt.TaskOf(m) != null ? $"; ИИ: {bt.TaskOf(m).Why}" : "")}");
        }
        foreach (var l in ses.Logs[ses.Logs.Count - 1]) if (!l.StartsWith("ƒ")) Console.WriteLine("  · " + l);
    }
    return 0;
}
// поиск падений: учебное поле игры, N зёрен, приказы как у игрока (атака ближайшего, натиск, точка, держать, ИИ), до 10 ходов
if (args.Length > 0 && args[0] == "fuzz")
{
    int n = args.Length > 1 ? int.Parse(args[1]) : 20, bad = 0;
    for (int seed = 1; seed <= n; seed++)
    {
        var tmap = Terrain.Create(1600, 1100, Terrain.Id("field"));
        Terrain.PaintDisc(tmap, "z", 230, 64, 26, 1); Terrain.PaintDisc(tmap, "z", 230, 64, 13, 2);
        Terrain.PaintRect(tmap, "t", 40, 40, 90, 90, Terrain.Id("forest"));
        Terrain.PaintSegment(tmap, "t", 0, 116, 320, 104, 1, Terrain.Id("water"));
        Terrain.PaintSegment(tmap, "t", 140, 111, 156, 110, 1, Terrain.Id("ford"));
        Terrain.PaintSegment(tmap, "t", 236, 107, 252, 106, 1, Terrain.Id("ford"));
        var geo = new Geo { Map = tmap, W = Terrain.WidthM(tmap), H = Terrain.HeightM(tmap) };
        var bt = new Battle(geo, Rules.Base, new EngineContext { Rng = new Mulberry32((uint)seed).Next });
        var ses = new BattleSession(bt);
        void Put(string tpl, int id, string name, double x, double y, double f, int side) { var m = bt.Add(Templates.Get(tpl).Make(id, name, 1000, side), x, y, f); bt.Order(m, new MoveOrder { Kind = OrderKind.Hold }); }
        Put("infantry", 1, "Пехота Арнора", 620, 900, 0, 1); Put("infantry", 2, "Пехота Арнора II", 820, 900, 0, 1); Put("archers", 3, "Лучники Арнора", 720, 990, 0, 1);
        Put("knights", 4, "Королевская стража", 1150, 930, 0, 1); Put("pikemen", 5, "Пикинёры", 380, 930, 0, 1);
        Put("infantry", 11, "Пехота Дарлтонов", 700, 260, 180, 2); Put("infantry", 12, "Пехота Тосавы", 920, 260, 180, 2); Put("militia", 13, "Ополчение Вульфхартов", 540, 380, 180, 2);
        Put("knights", 14, "Конница Дарлтонов", 1180, 300, 180, 2); Put("crossbowmen", 15, "Арбалетчики Берга", 820, 160, 180, 2);
        var rnd = new Mulberry32((uint)(seed * 7919));
        if (seed % 2 == 0) bt.AssignSide(2, AiKind.Flank, 1); else bt.AssignSide(2, AiKind.Advance, 4);
        int turn = 0;
        try
        {
            for (turn = 1; turn <= 10 && ses.Phase != Phase.Over; turn++)
            {
                foreach (var m in bt.Movers.Where(q => q.P.U.FactionId == 1 && q.P.U.Status == "active" && q.P.U.Soldiers > 0))
                {
                    double r = rnd.Next();
                    var foe = bt.Movers.Where(e => e.P.U.FactionId == 2 && e.P.U.Soldiers > 0 && e.P.U.Status == "active").OrderBy(e => JsMath.Hypot(e.P.X - m.P.X, e.P.Y - m.P.Y)).FirstOrDefault();
                    if (r < 0.45 && foe != null) ses.SetOrder(m, new MoveOrder { Kind = OrderKind.Attack, TargetId = foe.P.U.Id, Charge = m.P.U.Type == "cavalry" && rnd.Next() < 0.6 });
                    else if (r < 0.75) ses.SetOrder(m, new MoveOrder { X = 100 + rnd.Next() * 1400, Y = 100 + rnd.Next() * 900, Facing = rnd.Next() * 360 });
                    else if (r < 0.85) ses.SetOrder(m, new MoveOrder { Kind = OrderKind.Hold });
                }
                ses.Go(); while (ses.Step()) { }
            }
            Console.WriteLine($"зерно {seed}: {turn - 1} ходов, без ошибок");
        }
        catch (Exception e) { bad++; Console.WriteLine($"зерно {seed}, ход {turn}: {e}"); }
    }
    Console.WriteLine($"ошибок: {bad} из {n}");
    return 0;
}
if (args.Length > 0 && args[0] == "calc")
{
    var bt = new Battle(MoveTests.Open(1000, 1000), Rules.Base, new EngineContext { Rng = new Mulberry32(5).Next });
    var b = bt.Add(Templates.Get("infantry").Make(2, "Пехота", 1000, 2), 500, 500, 0);
    var a = bt.Add(Templates.Get("knights").Make(1, "Рыцари", 1000, 1), 500, 330, 180);
    var c = bt.Add(Templates.Get("archers").Make(3, "Лучники", 1000, 2), 380, 420, 0);
    bt.Order(a, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2, Charge = true });
    bt.Order(c, new MoveOrder { Kind = OrderKind.Attack, TargetId = 1 });
    for (int i = 0; i < 2; i++) { var log = bt.Turn(); foreach (var l in log) if (l.StartsWith("ƒ") && (l.Contains("🏹") || l.Contains("залп") || l.Contains("🎲") || l.Contains("🕐") || !l.StartsWith("ƒ   "))) Console.WriteLine(l); Console.WriteLine($"— строк {log.Count}, из них ƒ {log.Count(l => l.StartsWith("ƒ"))}; стрельб {bt.Shots.Arrows}"); }
    return 0;
}
if (args.Length > 0 && args[0] == "cav") { if (args.Contains("own")) Rules.Base.Move.HorseBodyOwnCourseInMelee = true; Polygon.CavProbe(args[1]); return 0; }
if (Environment.GetEnvironmentVariable("PROF") == "1") AppDomain.CurrentDomain.ProcessExit += (_, __) => Console.Error.WriteLine("PROF " + string.Join(" ", Enumerable.Range(0, 18).Select(i => i + ":" + Prof.Sec(i).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))));
if (args.Length > 0 && args[0] == "smooth")
{
    if (Environment.GetEnvironmentVariable("OWN_MELEE") == "1") Rules.Base.Move.HorseBodyOwnCourseInMelee = true;
    if (Environment.GetEnvironmentVariable("OWN_ALL") == "1") Rules.Base.Move.HorseBodyOwnCourse = true;
    if (Environment.GetEnvironmentVariable("HKP") == "1") Rules.Base.Men.HorseKeepPush = true;
    if (Environment.GetEnvironmentVariable("HKP") == "2") { Rules.Base.Men.HorseKeepPush = true; Rules.Base.Men.HorseKeepPushMode = 2; }
    if (Environment.GetEnvironmentVariable("NOSPLIT") == "1") Rules.Base.Move.SplitAround = false;
    if (Environment.GetEnvironmentVariable("ARCS") != null) Rules.Base.Move.SplitArcs = Environment.GetEnvironmentVariable("ARCS") == "1";
    if (Environment.GetEnvironmentVariable("SMARG") != null) Rules.Base.Move.SplitMarginM = double.Parse(Environment.GetEnvironmentVariable("SMARG"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("RAMPK") != null) Rules.Base.Move.SplitRampK = double.Parse(Environment.GetEnvironmentVariable("RAMPK"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("NC") == "1") Rules.Base.Move.NarrowCentered = true;
    if (Environment.GetEnvironmentVariable("CSK") != null) Rules.Base.Move.CorridorSlowK = double.Parse(Environment.GetEnvironmentVariable("CSK"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("SMH") == "1") Rules.Base.Move.SlotMorphHorse = true;
    if (Environment.GetEnvironmentVariable("NLH") == "1") Rules.Base.Move.NarrowLeadHorse = true;
    if (Environment.GetEnvironmentVariable("TRAIL") == "1") Rules.Base.Move.TrailColumns = true;
    if (Environment.GetEnvironmentVariable("BAX0") == "1") Rules.Base.Men.BodyAxisTurnDegPerSec = 0;
    if (Environment.GetEnvironmentVariable("FRONT0") == "1") Rules.Base.Men.HorseFrontStrict = false;
    if (Environment.GetEnvironmentVariable("AVOID") == "1") Rules.Base.Men.HorseAvoid = true;
    if (Environment.GetEnvironmentVariable("OWNAVOID") == "1") Rules.Base.Men.OwnAvoid = true;
    if (Environment.GetEnvironmentVariable("SOFTMELEE") == "1") Rules.Base.Men.SoftOwnPushInMelee = true;
    if (Environment.GetEnvironmentVariable("ORPH") == "1") Rules.Base.Men.OrphansSpread = true;
    if (Environment.GetEnvironmentVariable("RSFIGHT") != null) Rules.Base.Men.ReseatInFight = Environment.GetEnvironmentVariable("RSFIGHT") == "1";
    if (Environment.GetEnvironmentVariable("CHORSE") != null) Rules.Base.Men.CascadeHorse = Environment.GetEnvironmentVariable("CHORSE") == "1";
    if (Environment.GetEnvironmentVariable("PAIRS") != null) Rules.Base.Men.Pairs = Environment.GetEnvironmentVariable("PAIRS") == "1";
    if (Environment.GetEnvironmentVariable("HURRY") != null) Rules.Base.Move.HurryWheel = Environment.GetEnvironmentVariable("HURRY") == "1";
    if (Environment.GetEnvironmentVariable("DVIA") == "0") Rules.Base.Move.DeployViaMinM = 0;
    if (Environment.GetEnvironmentVariable("DVDEG") != null) Rules.Base.Move.DeployViaMaxDeg = double.Parse(Environment.GetEnvironmentVariable("DVDEG"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("DVMIN") != null) Rules.Base.Move.DeployViaMinM = double.Parse(Environment.GetEnvironmentVariable("DVMIN"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("NSTOP") != null) Rules.Base.Move.NarrowStopAtFoe = Environment.GetEnvironmentVariable("NSTOP") == "1";
    if (Environment.GetEnvironmentVariable("WCAP") != null) Rules.Base.Men.WrapWindCap = Environment.GetEnvironmentVariable("WCAP") == "1";
    if (Environment.GetEnvironmentVariable("WREAR") != null) Rules.Base.Men.WrapWindRearShare = double.Parse(Environment.GetEnvironmentVariable("WREAR"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("WPASS") != null) Rules.Base.Men.WrapWindPassable = Environment.GetEnvironmentVariable("WPASS") == "1";
    if (Environment.GetEnvironmentVariable("NOREF") != null) Rules.Base.Move.NoReformInMelee = Environment.GetEnvironmentVariable("NOREF") == "1";
    if (Environment.GetEnvironmentVariable("SEEKS") != null) Rules.Base.Men.WrapSeekSticky = Environment.GetEnvironmentVariable("SEEKS") == "1";
    if (Environment.GetEnvironmentVariable("ISTAND") != null) { Rules.Base.Men.WrapInnerStand = Environment.GetEnvironmentVariable("ISTAND") != "0"; Rules.Base.Men.WrapInnerStandHorseOnly = Environment.GetEnvironmentVariable("ISTAND") == "2"; }
    if (Environment.GetEnvironmentVariable("WWONLY") != null) Rules.Base.Men.WrapWindOnly = Environment.GetEnvironmentVariable("WWONLY") == "1";
    if (Environment.GetEnvironmentVariable("WFOLD") != null) Rules.Base.Men.WrapWindFold = Environment.GetEnvironmentVariable("WFOLD") == "1";
    if (Environment.GetEnvironmentVariable("PWEAP") != null) Rules.Base.Men.PairByWeapon = Environment.GetEnvironmentVariable("PWEAP") == "1";
    if (Environment.GetEnvironmentVariable("TPAIRS") != null) { Rules.Base.Men.TrimPairs = Environment.GetEnvironmentVariable("TPAIRS") != "0"; Rules.Base.Men.TrimPairsMeleeOnly = Environment.GetEnvironmentVariable("TPAIRS") == "2"; }
    if (Environment.GetEnvironmentVariable("CIRC") != null) Rules.Base.Men.CircleDeg = double.Parse(Environment.GetEnvironmentVariable("CIRC"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("CIRCN") != null) Rules.Base.Men.CircleMaxMen = int.Parse(Environment.GetEnvironmentVariable("CIRCN"));
    if (Environment.GetEnvironmentVariable("PIKELEN") != null) Rules.Base.Men.PikeByLength = Environment.GetEnvironmentVariable("PIKELEN") == "1";
    if (Environment.GetEnvironmentVariable("FHELP") != null) Rules.Base.Men.FlankHelp = Environment.GetEnvironmentVariable("FHELP") != "0";
    if (Environment.GetEnvironmentVariable("FLEND") != null) Rules.Base.Ai.FlankLineEnd = Environment.GetEnvironmentVariable("FLEND") != "0";
    if (Environment.GetEnvironmentVariable("HRIDER") != null) Rules.Base.Men.HorseRider = Environment.GetEnvironmentVariable("HRIDER") != "0";
    if (Environment.GetEnvironmentVariable("ZARMOR") != null) Rules.Base.Men.ZoneArmor = Environment.GetEnvironmentVariable("ZARMOR") != "0";
    if (Environment.GetEnvironmentVariable("NWIDE") != null) { Rules.Base.Move.NoWidenNearFoe = Environment.GetEnvironmentVariable("NWIDE") != "0"; if (Environment.GetEnvironmentVariable("NWIDE") != "0" && Environment.GetEnvironmentVariable("NWIDE") != "1") Rules.Base.Move.NoWidenFoeM = double.Parse(Environment.GetEnvironmentVariable("NWIDE"), System.Globalization.CultureInfo.InvariantCulture); }
    if (Environment.GetEnvironmentVariable("NNARROW") != null) Rules.Base.Move.NoNarrowFoeM = double.Parse(Environment.GetEnvironmentVariable("NNARROW"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("NNSHARE") != null) Rules.Base.Move.NoNarrowMinShare = double.Parse(Environment.GetEnvironmentVariable("NNSHARE"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("NTOFOE") != null) Rules.Base.Move.NarrowToFoe = Environment.GetEnvironmentVariable("NTOFOE") != "0";
    if (Environment.GetEnvironmentVariable("NNCH") != null) Rules.Base.Move.NoNarrowChargeM = double.Parse(Environment.GetEnvironmentVariable("NNCH"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("REARACC") != null) Rules.Base.Men.RearAccelK = double.Parse(Environment.GetEnvironmentVariable("REARACC"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("REARHORSE") != null) Rules.Base.Men.RearAccelHorseOnly = Environment.GetEnvironmentVariable("REARHORSE") == "1";
    if (Environment.GetEnvironmentVariable("NOBAL") == "1") Rules.Base.Men.NoBalanceNarrowMelee = true;
    if (Environment.GetEnvironmentVariable("NOCASC") == "1") Rules.Base.Men.NoCascadeNarrowMelee = true;
    if (Environment.GetEnvironmentVariable("CSPAN") != null) Rules.Base.Men.CascadeSpanMelee = int.Parse(Environment.GetEnvironmentVariable("CSPAN"));
    if (Environment.GetEnvironmentVariable("CSPANALL") == "1") Rules.Base.Men.CascadeSpanHorseOnly = false;
    if (Environment.GetEnvironmentVariable("NOCASCH") == "1") Rules.Base.Men.NoCascadeHorseMelee = true;
    if (Environment.GetEnvironmentVariable("BALSET") != null) { Rules.Base.Men.BalanceSettledFirst = Environment.GetEnvironmentVariable("BALSET") == "1"; Rules.Base.Men.BalanceWaitArrive = Environment.GetEnvironmentVariable("BALSET") == "2"; }
    if (Environment.GetEnvironmentVariable("NOCASCM") == "1") Rules.Base.Men.NoCascadeMelee = true;
    if (Environment.GetEnvironmentVariable("TAWARE") == "0") Rules.Base.Ai.TurnAware = false;
    if (Environment.GetEnvironmentVariable("HHORSE") == "0") Rules.Base.Move.HurryWheelHorseMps = 0;
    if (Environment.GetEnvironmentVariable("GNS") != null) Rules.Base.Men.GallopNoStand = Environment.GetEnvironmentVariable("GNS") == "1";
    if (Environment.GetEnvironmentVariable("PGAP") != null) Rules.Base.Men.PairGapM = double.Parse(Environment.GetEnvironmentVariable("PGAP"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("LUNGE") != null) Rules.Base.Men.StepInM = double.Parse(Environment.GetEnvironmentVariable("LUNGE"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("CLINK") != null) Rules.Base.Men.CascadeLinkK = double.Parse(Environment.GetEnvironmentVariable("CLINK"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("OCASC") != null) Rules.Base.Men.OrphansCascade = Environment.GetEnvironmentVariable("OCASC") == "1";
    if (Environment.GetEnvironmentVariable("TRIM2") != null) Rules.Base.Men.TrimBothEdges = Environment.GetEnvironmentVariable("TRIM2") == "1";
    if (Environment.GetEnvironmentVariable("WSTAY") == "1") Rules.Base.Men.WrapStayIfFull = true;
    if (Environment.GetEnvironmentVariable("ESTAND") != null) Rules.Base.Men.EnemyStandM = double.Parse(Environment.GetEnvironmentVariable("ESTAND"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("NWCOL") == "0") Rules.Base.Men.NoWrapInColumn = false;
    if (Environment.GetEnvironmentVariable("WSEEKX") == "0") Rules.Base.Men.WrapSeekExclusive = false;
    if (Environment.GetEnvironmentVariable("WQUEUE") == "0") Rules.Base.Men.WrapQueueLines = false;
    if (Environment.GetEnvironmentVariable("WWIND") != null) Rules.Base.Men.WrapWind = Environment.GetEnvironmentVariable("WWIND") == "1";
    if (Environment.GetEnvironmentVariable("WWONLY") == "1") Rules.Base.Men.WrapWindOnly = true;
    if (Environment.GetEnvironmentVariable("WWK") != null) Rules.Base.Men.WrapWindSpeedK = double.Parse(Environment.GetEnvironmentVariable("WWK"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("SOFTWB") == "1") Rules.Base.Men.SoftWrapBoth = true;
    if (Environment.GetEnvironmentVariable("WTRAIL") == "1") Rules.Base.Men.WrapTrail = true;
    if (Environment.GetEnvironmentVariable("WEVERY") != null) Rules.Base.Men.WrapEverySec = double.Parse(Environment.GetEnvironmentVariable("WEVERY"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("WWAVE") != null) Rules.Base.Men.WrapWaveCols = int.Parse(Environment.GetEnvironmentVariable("WWAVE"));
    if (Environment.GetEnvironmentVariable("WEDGE") == "1") Rules.Base.Men.WrapEdgeOnly = true;
    if (Environment.GetEnvironmentVariable("SOFTWRAP") == "1") Rules.Base.Men.SoftWrapPush = true;
    if (Environment.GetEnvironmentVariable("STOPBACK") == "1") Rules.Base.Men.EnemyStopBack = true;
    if (Environment.GetEnvironmentVariable("FTEND") != null) Rules.Base.Move.FigTurnEndMps = double.Parse(Environment.GetEnvironmentVariable("FTEND"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("NOWRAP") == "1") Rules.Base.Men.WrapOff = true;
    if (Environment.GetEnvironmentVariable("NTOL") != null) Rules.Base.Move.NarrowTolShare = double.Parse(Environment.GetEnvironmentVariable("NTOL"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("FARBACK") != null) Rules.Base.Command.FarBackK = double.Parse(Environment.GetEnvironmentVariable("FARBACK"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("FOEFACE") != null) Rules.Base.Men.HorseFoeFaceDeg = double.Parse(Environment.GetEnvironmentVariable("FOEFACE"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("BRAKEALL") == "1") Rules.Base.Move.BrakeAll = true;
    if (Environment.GetEnvironmentVariable("NWALL") != null) Rules.Base.Men.NearWallM = double.Parse(Environment.GetEnvironmentVariable("NWALL"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("OBNARROW") == "1") Rules.Base.Men.OwnBrakeNarrow = true;
    if (Environment.GetEnvironmentVariable("KEEPDEG") != null) Rules.Base.Move.KeepSpeedDeg = double.Parse(Environment.GetEnvironmentVariable("KEEPDEG"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("FLEAD") != null) Rules.Base.Men.FightLeadM = double.Parse(Environment.GetEnvironmentVariable("FLEAD"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("PRESS") != null) Rules.Base.Men.PressWaitSec = double.Parse(Environment.GetEnvironmentVariable("PRESS"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("OBMELEE") == "1") Rules.Base.Men.OwnBrakeMelee = true;
    if (Environment.GetEnvironmentVariable("MELACC") != null) Rules.Base.Men.MeleeAccelK = double.Parse(Environment.GetEnvironmentVariable("MELACC"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("RSNAP") != null) Rules.Base.Men.RigidSnapM = double.Parse(Environment.GetEnvironmentVariable("RSNAP"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("OBRAKE") == "0") Rules.Base.Men.OwnBrake = false;
    if (Environment.GetEnvironmentVariable("OPASS") != null) Rules.Base.Men.OwnPassMps = double.Parse(Environment.GetEnvironmentVariable("OPASS"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("SDEEP") != null) Rules.Base.Men.SoftDeepM = double.Parse(Environment.GetEnvironmentVariable("SDEEP"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("STHAW") == "0") Rules.Base.Men.SoftThaw = false;
    if (Environment.GetEnvironmentVariable("SOFT") != null && Environment.GetEnvironmentVariable("SOFT") != "off") { Rules.Base.Men.SoftOwnPush = true; Rules.Base.Men.SoftPushMps = double.Parse(Environment.GetEnvironmentVariable("SOFT"), System.Globalization.CultureInfo.InvariantCulture); }
    if (Environment.GetEnvironmentVariable("SOFT") == "off") Rules.Base.Men.SoftOwnPush = false;
    if (Environment.GetEnvironmentVariable("AVSIDE") != null) Rules.Base.Men.HorseAvoidSideK = double.Parse(Environment.GetEnvironmentVariable("AVSIDE"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("AVMAX") != null) Rules.Base.Men.HorseAvoidMaxMps = double.Parse(Environment.GetEnvironmentVariable("AVMAX"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("AVSEC") != null) Rules.Base.Men.HorseAvoidSec = double.Parse(Environment.GetEnvironmentVariable("AVSEC"), System.Globalization.CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("MACC") != null) Rules.Base.Move.SlotMorphAccK = double.Parse(Environment.GetEnvironmentVariable("MACC"), System.Globalization.CultureInfo.InvariantCulture);
    bool all = args.Contains("--all");
    int ti = Array.IndexOf(args, "--trace");
    if (ti >= 0 && ti + 2 < args.Length) { Polygon.TraceUnit = args[ti + 1]; Polygon.TraceMan = int.Parse(args[ti + 2]); }
    Polygon.TraceCol = args.Contains("--col");
    int td = Array.IndexOf(args, "--dump"); if (td >= 0) { var dp = args[td + 1].Split(','); Polygon.DumpFile = dp[0]; Polygon.DumpEvery = double.Parse(dp[1], System.Globalization.CultureInfo.InvariantCulture); Polygon.DumpFrom = double.Parse(dp[2], System.Globalization.CultureInfo.InvariantCulture); Polygon.DumpTo = double.Parse(dp[3], System.Globalization.CultureInfo.InvariantCulture); if (System.IO.File.Exists(dp[0])) System.IO.File.Delete(dp[0]); }
    int tn = Array.IndexOf(args, "--near"); if (tn >= 0) Polygon.TraceNear = double.Parse(args[tn + 1], System.Globalization.CultureInfo.InvariantCulture);
    Soldiers.SeatStats = new Dictionary<(string unit, string why), int>();
    var rep = Polygon.Smooth(args.Skip(1).Where((a, i) => a != "--all" && a != "--col" && !(ti >= 0 && i + 1 >= ti && i + 1 <= ti + 2) && !(tn >= 0 && (i + 1 == tn || i + 1 == tn + 1)) && !(td >= 0 && (i + 1 == td || i + 1 == td + 1))).ToArray());
    Console.WriteLine($"замеров {rep.Samples}, нарушений {rep.Count}; кони вплотную (Г122): {rep.HorsePairs} пар за {rep.HorseFrames} кадров отрядов, наибольшее {rep.HorsePairsWorst} — {rep.HorsePairsAt}; в схватке {rep.HorsePairsMelee}");
    foreach (var kv in rep.ByKind.OrderByDescending(k => k.Value)) Console.WriteLine($"  {kv.Key}: {kv.Value} (худшее {rep.Worst[kv.Key]:0.0})");
    foreach (var kv in rep.AccWhy.OrderByDescending(k => k.Value).Take(16)) Console.WriteLine($"  разгон — {kv.Key}: {kv.Value}");
    foreach (var g in rep.AccByUnit.GroupBy(k => k.Key.unit).OrderByDescending(g => g.Sum(x => x.Value.n)).Take(10))
    {
        Console.WriteLine($"  разгон · «{g.Key}»: {g.Sum(x => x.Value.n)}");
        foreach (var x in g.OrderBy(x => x.Key.slot).Where(x => x.Value.n >= 1500)) Console.WriteLine($"      {x.Key.slot * 15,4} с: {x.Value.n,6} — {x.Value.what}");
    }
    if (Soldiers.SeatStats != null) foreach (var g in Soldiers.SeatStats.GroupBy(k => k.Key.unit).OrderByDescending(g => g.Sum(x => x.Value)).Take(6)) Console.WriteLine($"  смен места в схватке · «{g.Key}»: {g.Sum(x => x.Value)} — " + string.Join("; ", g.OrderByDescending(x => x.Value).Select(x => $"{x.Key.why}: {x.Value}")));
    foreach (var kv in rep.ReseatByUnit.OrderByDescending(k => k.Value.sum)) Console.WriteLine($"  в пересадке · «{kv.Key}»: в среднем {kv.Value.sum / Math.Max(1, kv.Value.n):0} бойцов за замер в схватке, из них сдвинуты цепочкой {kv.Value.shifted / Math.Max(1, kv.Value.n):0}, дальше 3 м от места {kv.Value.far / Math.Max(1, kv.Value.n):0} (замеров {kv.Value.n})");
    foreach (var kv in rep.SideWhy.OrderByDescending(k => k.Value).Take(10)) Console.WriteLine($"  конь вбок — {kv.Key}: {kv.Value}");
    foreach (var kv in rep.BodyJumps.OrderByDescending(k => k.Value).Take(8)) Console.WriteLine($"  курс тела коня прыгнул > 45°: {kv.Key} — {kv.Value} коней");
    foreach (var kv in rep.ByScene.OrderByDescending(k => k.Value)) Console.WriteLine($"  сцена «{kv.Key}»: {kv.Value}{(rep.HorseByScene.TryGetValue(kv.Key, out var hp) ? $"; кони вплотную {hp}" : "")}");
    foreach (var g in rep.HorseByUnit.GroupBy(k => (k.Key.scene, k.Key.unit)).OrderByDescending(g => g.Sum(x => x.Value.n)).Take(12))
    {
        Console.WriteLine($"  кони вплотную · {g.Key.scene} · «{g.Key.unit}»: {g.Sum(x => x.Value.n)}");
        foreach (var x in g.OrderBy(x => x.Key.slot).Where(x => x.Value.n >= 200)) Console.WriteLine($"      {x.Key.slot * 15,4} с: {x.Value.n,6} — {x.Value.what}");
    }
    foreach (var kind in rep.ByKind.Keys) foreach (var l in rep.Lines.Where(l => l.Contains($": {kind} — ")).Take(all ? 1000 : 4)) Console.WriteLine("  " + l);
    foreach (var g in rep.Recs.GroupBy(r => r.kind)) { Console.WriteLine($"худшие по виду «{g.Key}»:"); foreach (var r in g.OrderByDescending(r => r.val).Take(6)) Console.WriteLine("  " + r.line); }
    Console.WriteLine("по отрядам и видам:");
    foreach (var g in rep.Recs.GroupBy(r => (r.scene, r.unit, r.kind)).OrderByDescending(g => g.Count()).Take(40))
    {
        var bins = g.GroupBy(r => { double q = r.val / Math.Max(1e-9, r.lim); return q < 1.25 ? "≤1,25" : q < 1.5 ? "≤1,5" : q < 2 ? "≤2" : q < 4 ? "≤4" : ">4"; }).OrderBy(b => b.Key);
        Console.WriteLine($"  {g.Key.scene} · «{g.Key.unit}» · {g.Key.kind}: {g.Count()}  [{string.Join(", ", bins.Select(b => $"{b.Key}: {b.Count()}"))}]  по 5 с: {string.Join(" ", g.GroupBy(r => (int)(r.t / 5) * 5).OrderBy(b => b.Key).Select(b => $"{b.Key}:{b.Count()}"))}");
    }
    return 0;
}
if (args.Length > 0 && args[0] == "calibrate") { Calibrate(args.Length > 1 ? int.Parse(args[1]) : 1000); CalibrateRanged(args.Length > 2 ? int.Parse(args[2]) : 400); return 0; }
if (args.Length > 0 && args[0] == "calibrate-melee") { Calibrate(args.Length > 1 ? int.Parse(args[1]) : 1000); return 0; }
if (args.Length > 0 && args[0] == "calibrate-ranged") { CalibrateRanged(args.Length > 1 ? int.Parse(args[1]) : 400); return 0; }

void Calibrate(int RUNS)
{
    // Матрица Г21: пехота, конница, пики, стрелки × поле, лес, холм; конница — с натиском и без; плюс фланг и тыл
    string[] types = { "infantry", "knights", "pikemen", "archers" };
    var setups = new List<(string A, string B, Ground G, bool Charge, string Sector)>();
    foreach (var g in new[] { Ground.Field, Ground.Forest, Ground.Hill })
        foreach (var ta in types) foreach (var tb in types)
        {
            setups.Add((ta, tb, g, false, "front"));
            if (ta == "knights") setups.Add((ta, tb, g, true, "front"));
        }
    foreach (var sec in new[] { "flank", "rear" })
    {
        setups.Add(("infantry", "infantry", Ground.Field, false, sec));
        setups.Add(("knights", "infantry", Ground.Field, true, sec));
    }
    // Г21: не меньше 200 ходов на пару; по умолчанию 1000 — при 200 шум средних (~4% в лесу) сам съедает допуск ±10%
    string Ru(Ground g) => g == Ground.Field ? "поле" : g == Ground.Forest ? "лес" : "холм";
    string SecRu(string s) => s == "front" ? "фронт" : s == "flank" ? "фланг" : "тыл";
    string Pct(double model, double table) => table == 0 ? "—" : $"{(model / table - 1) * 100:+0;−0;0}%";
    bool Close(double model, double table) => Math.Abs(model - table) <= Math.Max(5, 0.10 * table);
    EngineContext Ctx(int seed) => new EngineContext { Rng = new Mulberry32((uint)seed).Next };

    var target = new System.Text.StringBuilder();
    target.AppendLine("# Мишень поштучной модели: ход рукопашной за столом (Г21)");
    target.AppendLine();
    target.AppendLine($"По {RUNS} ходов на пару, отряды по 1000 из шаблонов v30.2, A бьёт первым. Считает настоящий ResolveBattle трекера.");
    target.AppendLine("Потери — убитые + раненые за ход. Холм: A выше B (черновик 6а). Стрелки в контакте рубятся (Г28). Сгенерировано `dotnet run --project Tests -- calibrate`.");
    target.AppendLine();
    target.AppendLine("| A | B | местность | натиск | сектор | потери A: среднее ± откл. | потери B: среднее ± откл. | B в 10–90% | B сломлен |");
    target.AppendLine("|---|---|---|---|---|---|---|---|---|");

    var cmp = new System.Text.StringBuilder();
    var geo = new System.Text.StringBuilder();
    var rows = new List<object>();
    int idx = 0, okMean = 0, okSpread = 0, okSpreadTurn = 0;
    var sdRatio = new List<double>(); var sdRatioTurn = new List<double>();
    foreach (var s in setups)
    {
        idx++;
        var ta = Templates.Get(s.A); var tb = Templates.Get(s.B);
        var setup = new TurnSetup { Ground = s.G, ChargeA = s.Charge, SectorA = s.Sector };
        TurnOutcome Model(int i, MeleeOptions o)
        {
            var (pa, pb) = MeleeSim.Setup(ta.Make(1, ta.Name, 1000, 1), tb.Make(2, tb.Name, 1000, 2), setup, o, Rules.Base);
            return MeleeSim.Turn(pa, pb, s.Charge, s.G, Ctx(idx * 100000 + 50000 + i + 1), o);
        }
        var table = Enumerable.Range(0, RUNS).Select(i => Tabletop.Turn(ta.Make(1, ta.Name, 1000, 1), tb.Make(2, tb.Name, 1000, 2), setup, Ctx(idx * 100000 + i + 1))).ToList();
        var full = Enumerable.Range(0, RUNS).Select(i => Model(i, new MeleeOptions { FullContact = true })).ToList();
        var turn = Enumerable.Range(0, RUNS).Select(i => Model(i, new MeleeOptions { FullContact = true, Fortune = FortuneMode.PerTurn })).ToList();

        Stat A(List<TurnOutcome> xs) => Stat.Of(xs.Select(o => o.LossA));
        Stat B(List<TurnOutcome> xs) => Stat.Of(xs.Select(o => o.LossB));
        double Broken(List<TurnOutcome> xs) => xs.Count(o => o.MoraleB == 0) / (double)xs.Count;
        var tA = A(table); var tB = B(table); var mA = A(full); var mB = B(full); var uB = B(turn);
        double rs = tB.Sd > 0 ? mB.Sd / tB.Sd : 1, ru = tB.Sd > 0 ? uB.Sd / tB.Sd : 1;
        bool mean = Close(mA.Mean, tA.Mean) && Close(mB.Mean, tB.Mean);
        bool spread = rs >= 0.8 && rs <= 1.25, spreadTurn = ru >= 0.8 && ru <= 1.25;
        if (mean) okMean++; if (spread) okSpread++; if (spreadTurn) okSpreadTurn++;
        sdRatio.Add(rs); sdRatioTurn.Add(ru);

        target.AppendLine($"| {ta.Name} | {tb.Name} | {Ru(s.G)} | {(s.Charge ? "да" : "—")} | {SecRu(s.Sector)} | {tA.Mean:0} ± {tA.Sd:0} | {tB.Mean:0} ± {tB.Sd:0} | {tB.P10:0}–{tB.P90:0} | {Broken(table) * 100:0}% |");
        cmp.AppendLine($"| {ta.Name} | {tb.Name} | {Ru(s.G)} | {(s.Charge ? "да" : "—")} | {SecRu(s.Sector)} | {tA.Mean:0} → {mA.Mean:0} ({Pct(mA.Mean, tA.Mean)}) | {tB.Mean:0} → {mB.Mean:0} ({Pct(mB.Mean, tB.Mean)}) | {tB.Sd:0} → {mB.Sd:0} (×{rs:0.00}) | ×{ru:0.00} | {Broken(table) * 100:0}% → {Broken(full) * 100:0}% | {(mean ? "✔" : "✘")}{(spread ? "" : " разброс")} |");

        object geoRow = null;
        if (s.Sector == "front")
        {
            var g = Enumerable.Range(0, RUNS).Select(i => Model(i, new MeleeOptions())).ToList();
            var gA = A(g); var gB = B(g);
            geo.AppendLine($"| {ta.Name} | {tb.Name} | {Ru(s.G)} | {(s.Charge ? "да" : "—")} | {g[0].EngagedA * 100:0}% | {g[0].EngagedB * 100:0}% | {gA.Mean:0} ({Pct(gA.Mean, mA.Mean)}) | {gB.Mean:0} ({Pct(gB.Mean, mB.Mean)}) |");
            geoRow = new { engagedA = g[0].EngagedA, engagedB = g[0].EngagedB, lossA = gA, lossB = gB };
        }
        rows.Add(new
        {
            a = s.A, b = s.B, ground = s.G.ToString().ToLowerInvariant(), charge = s.Charge, sector = s.Sector, runs = RUNS,
            table = new { lossA = tA, lossB = tB, brokenB = Broken(table) },
            model = new { lossA = mA, lossB = mB, brokenB = Broken(full), fortunePerTurnSdB = uB.Sd },
            geometry = geoRow, withinTolerance = mean, spreadSimilar = spread,
        });
    }

    double Median(List<double> xs) { var v = xs.OrderBy(x => x).ToList(); return v[v.Count / 2]; }
    var md = new System.Text.StringBuilder();
    md.AppendLine("# Поштучная рукопашная против стола (И1, Г21, Г26–Г30)");
    md.AppendLine();
    md.AppendLine($"По {RUNS} ходов на пару, отряды по 1000 из шаблонов, фигурки 1:10. Модель — `MeleeSim` (ход 15 с, шаг 0,1 с), стол — `Tabletop.Turn` (настоящий ResolveBattle).");
    md.AppendLine("Сгенерировано `dotnet run --project Tests -- calibrate`. Допуск Г21: среднее ±10% (для малых потерь — ±5 человек), разброс «похож» — отклонение ×0,8–1,25 от стола.");
    md.AppendLine();
    md.AppendLine("## Итог");
    md.AppendLine();
    md.AppendLine($"- Средние потери обеих сторон в допуске: **{okMean} из {setups.Count}** стычек.");
    md.AppendLine($"- Разброс похож (бросок удачи на каждый удар): **{okSpread} из {setups.Count}**, медиана отношения ×{Median(sdRatio):0.00}.");
    md.AppendLine($"- Для сравнения — один бросок удачи на весь ход: похож в {okSpreadTurn} из {setups.Count}, медиана ×{Median(sdRatioTurn):0.00}.");
    md.AppendLine();
    md.AppendLine("## Полный контакт: все колонны в бою (здесь проверяется ±10%)");
    md.AppendLine();
    md.AppendLine("Формат: стол → модель (отклонение). «Разброс B» — стандартное отклонение потерь B; «на ход» — отношение разброса, если бросать удачу раз за ход.");
    md.AppendLine();
    md.AppendLine("| A | B | местность | натиск | сектор | потери A | потери B | разброс B | на ход | B сломлен | итог |");
    md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
    md.Append(cmp);
    md.AppendLine();
    md.AppendLine("## Лоб в лоб по геометрии (без заворота): намеренное расхождение Г27");
    md.AppendLine();
    md.AppendLine("Строи стоят лицом к лицу, центр к центру; бьют только колонны, что касаются врага. Свисающие ряды заворачивают на фланг вместе с движением (Г31) — здесь их ещё нет. В скобках — отличие от полного контакта.");
    md.AppendLine();
    md.AppendLine("| A | B | местность | натиск | A в бою | B в бою | потери A | потери B |");
    md.AppendLine("|---|---|---|---|---|---|---|---|");
    md.Append(geo);

    var dir = Path.Combine(root, "shared", "calibration");
    Directory.CreateDirectory(dir);
    var jo = new JsonSerializerOptions { WriteIndented = true, IncludeFields = true };
    File.WriteAllText(Path.Combine(dir, "tabletop.md"), target.ToString());
    File.WriteAllText(Path.Combine(dir, "melee.md"), md.ToString());
    File.WriteAllText(Path.Combine(dir, "melee.json"), JsonSerializer.Serialize(rows, jo));
    File.Delete(Path.Combine(dir, "tabletop.json"));
    Console.WriteLine($"рукопашная: {setups.Count} стычек × {RUNS} ходов; в допуске {okMean}, разброс похож {okSpread} → {dir}");
}

void CalibrateRanged(int RUNS)
{
    // Г37: опорные стычки — ±10%; остальное — что баллистика даёт сверх стола (новые правила, отчёт ГМу)
    EngineContext Ctx(int seed, Rules r) => new EngineContext { Rules = r, Rng = new Mulberry32((uint)seed).Next };
    string Pct(double model, double table) => table == 0 ? "—" : $"{(model / table - 1) * 100:+0;−0;0}%";
    bool Close(double model, double table) => Math.Abs(model - table) <= Math.Max(5, 0.10 * table);
    int idx = 0; long friendly = 0;
    var rows = new List<object>();
    (Stat tA, Stat tB, Stat mA, Stat mB, ShotStats st, double bT, double bM) Run(string label, string sa, string sb, TurnSetup s,
        Func<Placed, Placed, RangedOptions> opt = null, Rules r = null, Action<Placed, Placed> tweak = null)
    {
        idx++; r ??= Rules.Base;
        var A = Templates.Get(sa); var B = Templates.Get(sb);
        var table = Enumerable.Range(0, RUNS).Select(i => TabletopVolley.Turn(A.Make(1, A.Name, 1000, 1), B.Make(2, B.Name, 1000, 2), s, Ctx(idx * 100000 + i + 1, r))).ToList();
        var st = new ShotStats();
        var model = Enumerable.Range(0, RUNS).Select(i =>
        {
            var (pa, pb) = RangedSim.Setup(A.Make(1, A.Name, 1000, 1), B.Make(2, B.Name, 1000, 2), s, r);
            tweak?.Invoke(pa, pb);
            return RangedSim.Turn(pa, pb, Ctx(idx * 100000 + 50000 + i + 1, r), opt?.Invoke(pa, pb) ?? new RangedOptions(), st);
        }).ToList();
        friendly += st.HitsFriendly;
        var res = (Stat.Of(table.Select(x => x.LossA)), Stat.Of(table.Select(x => x.LossB)), Stat.Of(model.Select(x => x.LossA)), Stat.Of(model.Select(x => x.LossB)),
                   st, table.Count(x => x.MoraleB == 0) / (double)RUNS, model.Count(x => x.MoraleB == 0) / (double)RUNS);
        rows.Add(new
        {
            label, a = sa, b = sb, distance = s.Distance, ground = s.Ground.ToString().ToLowerInvariant(), runs = RUNS,
            table = new { lossA = res.Item1, lossB = res.Item2 }, model = new { lossA = res.Item3, lossB = res.Item4 },
            arrowsPerTurn = st.Arrows / (double)RUNS, hitRate = st.Arrows > 0 ? st.Hits / (double)st.Arrows : 0,
            friendlyHits = st.HitsFriendly, blocked = st.Blocked, killedShare = st.Out > 0 ? st.Killed / (double)st.Out : 0,
        });
        return res;
    }
    string Shots(ShotStats st) => $"{st.Arrows / (double)RUNS:0} | {(st.Arrows > 0 ? st.Hits * 100.0 / st.Arrows : 0):0}%";

    var md = new System.Text.StringBuilder();
    md.AppendLine("# Стрельба по баллистике против стола (И1, Г33, Г37–Г41)");
    md.AppendLine();
    md.AppendLine($"По {RUNS} ходов на строку, отряды по 1000 из шаблонов. Модель — `RangedSim`: каждая стрела летит сама (сопротивление воздуха, ошибка прицела), попадание — в момент встречи с телом. Стол — `TabletopVolley` (настоящий ResolveBattle, дальний бой).");
    md.AppendLine("Число стрел — по формуле стола × коэффициент лука (`Rules.Ranged.Bows[…].VolleyK`), подобранный на опорной стычке. Всё, что не опорная стычка, — то, что баллистика даёт сверх стола: это новые правила, их одобряет ГМ. Сгенерировано `dotnet run --project Tests -- calibrate-ranged`.");
    md.AppendLine();

    md.AppendLine("## Опорные стычки (Г37): поле, 100 м, пехота в строю — здесь проверяется ±10%");
    md.AppendLine();
    md.AppendLine("| стрелки | лук | стол: потери B | модель: потери B | разброс B | стрел за ход | попаданий | итог |");
    md.AppendLine("|---|---|---|---|---|---|---|---|");
    int ok = 0, total = 0;
    foreach (var sa in new[] { "archers", "militia_archers", "crossbowmen" })
    {
        var t = Templates.Get(sa);
        var r = Run("опорная", sa, "infantry", new TurnSetup());
        bool pass = Close(r.mB.Mean, r.tB.Mean); total++; if (pass) ok++;
        double rs = r.tB.Sd > 0 ? r.mB.Sd / r.tB.Sd : 1;
        md.AppendLine($"| {t.Name} | {Rules.Base.Ranged.Bows[Ballistics.BowKeyFor(t.Make(1, t.Name, 1, 1))].Name} | {r.tB.Mean:0} ± {r.tB.Sd:0} | {r.mB.Mean:0} ± {r.mB.Sd:0} ({Pct(r.mB.Mean, r.tB.Mean)}) | ×{rs:0.00} | {Shots(r.st)} | {(pass ? "✔" : "✘")} |");
    }
    md.AppendLine();
    md.AppendLine($"В допуске: **{ok} из {total}**.");
    md.AppendLine();

    md.AppendLine("## Дистанция: лучники → пехота, поле");
    md.AppendLine();
    md.AppendLine("За столом дистанция не важна; в баллистике вблизи стрелы точнее, у предела дальности — реже попадают.");
    md.AppendLine();
    md.AppendLine("| дистанция | стол: потери B | модель: потери B | к столу | стрел за ход | попаданий |");
    md.AppendLine("|---|---|---|---|---|---|");
    foreach (var d in new[] { 30.0, 60, 100, 150, 200 })
    {
        var r = Run($"дистанция {d}", "archers", "infantry", new TurnSetup { Distance = d });
        md.AppendLine($"| {d:0} м | {r.tB.Mean:0} | {r.mB.Mean:0} | {Pct(r.mB.Mean, r.tB.Mean)} | {Shots(r.st)} |");
    }
    md.AppendLine();

    md.AppendLine("## Цели: лучники → разные отряды, 100 м, поле");
    md.AppendLine();
    md.AppendLine("Броня — та же, что за столом (шанс вывести = 1 / (защита ÷ 10)); отличаются тело и глубина строя: конь — большая мишень, мелкий строй пропускает больше стрел за спину.");
    md.AppendLine();
    md.AppendLine("| цель | стол: потери B | модель: потери B | к столу | стрел за ход | попаданий |");
    md.AppendLine("|---|---|---|---|---|---|");
    foreach (var tb in new[] { "militia", "infantry", "guard", "pikemen", "knights" })
    {
        var r = Run($"цель {tb}", "archers", tb, new TurnSetup());
        md.AppendLine($"| {Templates.Get(tb).Name} | {r.tB.Mean:0} | {r.mB.Mean:0} | {Pct(r.mB.Mean, r.tB.Mean)} | {Shots(r.st)} |");
    }
    md.AppendLine();

    md.AppendLine("## Местность и строй: лучники → пехота, 100 м");
    md.AppendLine();
    md.AppendLine("| условия | стол: потери B | модель: потери B | к столу | к модели в поле | стрел за ход | попаданий |");
    md.AppendLine("|---|---|---|---|---|---|---|");
    var field = Run("поле", "archers", "infantry", new TurnSetup());
    void Row(string name, (Stat tA, Stat tB, Stat mA, Stat mB, ShotStats st, double bT, double bM) r) =>
        md.AppendLine($"| {name} | {r.tB.Mean:0} | {r.mB.Mean:0} | {Pct(r.mB.Mean, r.tB.Mean)} | {Pct(r.mB.Mean, field.mB.Mean)} | {Shots(r.st)} |");
    Row("поле (опорная)", field);
    var forest = Run("лес", "archers", "infantry", new TurnSetup { Ground = Ground.Forest },
        (pa, pb) => new RangedOptions { Forest = (x, y) => y > -(pb.Fp.Depth / 2 + 10) });
    Row("цель в лесу, 10 м от опушки (Г38: за столом ×1,4)", forest);
    md.AppendLine($"|  | стрел застряло в ветвях: {forest.st.Blocked * 100.0 / Math.Max(1, forest.st.Arrows):0}% |  |  |  |  |  |");
    var hill = Run("холм", "archers", "infantry", new TurnSetup { Ground = Ground.Hill },
        (pa, pb) => new RangedOptions { GroundZ = (x, y) => y < -(pb.Fp.Depth / 2 + 50) ? Rules.Base.Ranged.MetersPerLevel : 0 });
    Row($"стрелки на холме +{Rules.Base.Ranged.MetersPerLevel:0} м (Г41)", hill);
    var open = new Rules(); open.Map.Formation["infantry"] = new Rules.FormationR(2, 8, 2);
    Row("цель разомкнула ряды: 2 × 2 м на бойца (Г34)", Run("разомкнутый строй", "archers", "infantry", new TurnSetup(), null, open));
    Row("стрелы в спину (цель стоит к стрелкам тылом)", Run("в спину", "archers", "infantry", new TurnSetup(), null, null, (pa, pb) => pb.Facing = 180));
    md.AppendLine();

    md.AppendLine("## Перестрелка: лучники ⇄ лучники, 100 м, поле");
    md.AppendLine();
    var duel = Run("перестрелка", "archers", "archers", new TurnSetup());
    md.AppendLine("| | стол | модель | к столу |");
    md.AppendLine("|---|---|---|---|");
    md.AppendLine($"| потери A | {duel.tA.Mean:0} ± {duel.tA.Sd:0} | {duel.mA.Mean:0} ± {duel.mA.Sd:0} | {Pct(duel.mA.Mean, duel.tA.Mean)} |");
    md.AppendLine($"| потери B | {duel.tB.Mean:0} ± {duel.tB.Sd:0} | {duel.mB.Mean:0} ± {duel.mB.Sd:0} | {Pct(duel.mB.Mean, duel.tB.Mean)} |");
    md.AppendLine();

    md.AppendLine("## Куда попадают стрелы (опорная стычка лучников) и доля убитых (Г39)");
    md.AppendLine();
    var p = field.st.Parts; double hits = Math.Max(1, field.st.Hits);
    md.AppendLine($"Голова и плечи {p["head"] * 100 / hits:0}%, торс {p["torso"] * 100 / hits:0}%, ноги {p["legs"] * 100 / hits:0}%. " +
                  $"Выбыл каждый {field.st.Hits / (double)Math.Max(1, field.st.Out):0.0}-й задетый (броня пехоты 60 → 1 из 6). " +
                  $"Убитых среди выбывших: {field.st.Killed * 100.0 / Math.Max(1, field.st.Out):0}% — как у броска летальности стола в среднем (нормировка частей тела {Rules.Base.Ranged.PartNorm}).");
    md.AppendLine();
    md.AppendLine($"Стрел по своим за все прогоны: {friendly}.");

    var dir = Path.Combine(root, "shared", "calibration");
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, "ranged.md"), md.ToString());
    File.WriteAllText(Path.Combine(dir, "ranged.json"), JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }));
    Console.WriteLine($"стрельба: опорных в допуске {ok} из {total} → {dir}");
}

// Замер путей (dotnet run -c Release --project Tests -- bench-paths [зазор, м]): синтетический бой на карте 4000 × 3000 м
// (река с бродами и мостом, рощи, кусты), 20 отрядов по 1500 — 30 тыс. бойцов, две стороны в линию в gap м друг от друга.
// Перед каждым ходом каждому, кто в строю и не в схватке, — «атаковать ближайшего врага» (как сцена из сохранения). 2 хода.
// dotnet run -c Release --project Tests -- bench-paths [зазор] [figs] [reserve] [kN] [rowsN] — figs: старые фигурки-капсулы (Rules.Figures), иначе бойцы-тела; kN — людей в теле (Г87; без него — по численности);
// rowsN — линий на сторону по 10 отрядов (15 тыс.), через 400 м; rows5 — 150 тыс. на карте 4000 × 5400 м (замер Г97);
// reserve: за каждой линией ещё 10 отрядов в 400 м — резерв на марше вдали от врага (замер Г86)
void BenchPaths(double gap, bool figures = false, bool reserve = false, int bodyK = 0, int rows = 0)
{
    var R = figures ? Rules.Figures : Rules.Base;
    var setup = System.Diagnostics.Stopwatch.StartNew();
    var map = MapGen.Generate("river", new Dictionary<string, object>
    {
        ["widthM"] = 4000.0, ["depthM"] = 3000.0 + Math.Max(0, rows - 2) * 800, ["width"] = "mid", ["direction"] = "along", ["fords"] = 2.0, ["bridges"] = 1.0,
    }, 11);
    var geo = new Geo { Map = map, W = Terrain.WidthM(map), H = Terrain.HeightM(map) };
    var bt = new Battle(geo, R, new EngineContext { Rng = new Mulberry32(16).Next }) { BodyK = bodyK };   // Г87: kN — людей в теле (0 — по численности)
    string[] tpl = { "infantry", "militia", "pikemen", "knights", "archers", "guard", "militia", "infantry", "elite_cavalry", "foot_knights" };
    // строй целиком на суше (с запасом 5 м) — иначе фигурки стоят в воде
    bool Dry(Unit u, double x, double y)
    {
        var fp = Formation.Of(u, R);
        for (double py = y - fp.Depth / 2 - 5; py <= y + fp.Depth / 2 + 5; py += 2.5)
            for (double px = x - fp.Front / 2 - 5; px <= x + fp.Front / 2 + 5; px += 2.5)
            {
                if (px < 0 || py < 0 || px >= geo.W || py >= geo.H) return false;
                int c = (int)(py / Terrain.CellM) * map.W + (int)(px / Terrain.CellM);
                if (BattleMap.MoveMult(map, c, BattleMap.IsHorse(u), R) == null) return false;
            }
        return true;
    }
    int id = 0;
    for (int side = 1; side <= 2; side++)
    for (int row = 0; row < Math.Max(rows, reserve ? 2 : 1); row++)
    {
        double line = geo.H / 2 + (side == 1 ? -gap / 2 - row * 400 : gap / 2 + row * 400), cursor = 100;
        for (int k = 0; k < 10; k++)
        {
            var T = Templates.Get(tpl[(k + 3 * side) % tpl.Length]);
            var u = T.Make(++id, $"{T.Name} {id}", 1500, side);
            double front = Formation.Of(u, R).Front, x = cursor + front / 2;
            while (x + front / 2 < geo.W - 100 && !Dry(u, x, line)) x += 10;
            if (x + front / 2 >= geo.W - 100) { line += side == 1 ? -150 : 150; cursor = 100; x = cursor + front / 2; while (!Dry(u, x, line)) x += 10; }
            bt.Add(u, x, line, side == 1 ? 180 : 0);
            cursor = x + front / 2 + 40;
        }
    }
    double men = bt.Movers.Sum(m => m.P.U.Soldiers);
    Prof.Reset();
    double rigSum = 0; int rigN = 0, rigU = 0, rigK = 0; long arrowsDone = 0;
    void PrintProf()
    {
        Console.WriteLine($"   взгляд вперёд: смотрящих {Prof.N[5]}, соседей просмотрено {Prof.N[6]} ({(Prof.N[5] > 0 ? Prof.N[6] / (double)Prof.N[5] : 0):0.0} на смотрящего); толкотня: пар в клетках {Prof.N[7]}, вызовов пары {Prof.N[8]}, с перекрытием {Prof.N[9]}");
        Console.WriteLine($"   фазы: движение {Prof.Sec(0):0.00} (бойцы: смыкание и курсы {Prof.Sec(10):0.00}, якоря {Prof.Sec(11):0.00}, желания {Prof.Sec(12):0.00}, взгляд {Prof.Sec(13):0.00}, шаг {Prof.Sec(14):0.00}, расталкивание и итог {Prof.Sec(15):0.00} = сетка {Prof.Sec(18):0.00} + пары {Prof.Sec(19):0.00} + сброс {Prof.Sec(20):0.00} + итог), касания {Prof.Sec(1):0.00}, охват и пр. {Prof.Sec(2):0.00}, удары {Prof.Sec(3):0.00}, стрельба {Prof.Sec(4):0.00} (тела и сетка {Prof.Sec(16):0.00}, пуск и полёт {Prof.Sec(17):0.00}; стрел {bt.Volleys.Sum(v => v.Arrows) + arrowsDone}, подшагов полёта {Prof.N[0]}, поисков тел {Prof.N[1]}, тел проверено {Prof.N[2]}, подборов прицела {Prof.N[3]}, тел в сетке за ход {Prof.N[4]}), раскладка {Prof.Sec(5):0.00}");
        Prof.Reset();
    }
    Console.WriteLine($"карта {geo.W:0} × {geo.H:0} м, {map.W * map.H} клеток; отрядов {bt.Movers.Count}, бойцов {men:0}; между линиями {gap:0} м; подготовка {setup.Elapsed.TotalSeconds:0.0} с");

    void OrderNearest()
    {
        bool Up(Mover m) => !m.Gone && !m.Fleeing && m.P.U.Status == "active" && m.P.U.Soldiers > 0;
        var busy = new HashSet<Mover>(bt.Fights.Where(f => !f.Over).SelectMany(f => new[] { f.A, f.B }));
        foreach (var m in bt.Movers)
        {
            if (!Up(m) || busy.Contains(m)) continue;
            Mover best = null; double bd = double.MaxValue;
            foreach (var e in bt.Movers)
            {
                if (!Up(e) || e.P.U.FactionId == m.P.U.FactionId) continue;
                double d = (e.P.X - m.P.X) * (e.P.X - m.P.X) + (e.P.Y - m.P.Y) * (e.P.Y - m.P.Y);
                if (d < bd) { bd = d; best = e; }
            }
            if (best != null && (m.Order == null || m.Order.Kind != OrderKind.Attack || m.Order.TargetId != best.P.U.Id))
                bt.Order(m, new MoveOrder { Kind = OrderKind.Attack, TargetId = best.P.U.Id });
        }
    }

    FlowField.StatBuilds = FlowField.StatBuildTicks = FlowField.StatSearchTicks = FlowField.StatSettled = FlowField.StatShared = FlowField.StatGrounds = 0;
    int gc2 = GC.CollectionCount(2);
    var total = System.Diagnostics.Stopwatch.StartNew();
    for (int turn = 1; turn <= 2; turn++)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        OrderNearest();
        bt.Turn(_ => { if (++rigK % 30 == 0) { rigSum += MenBodies.RigidMen; rigU += MenBodies.RigidUnits; rigN++; } });
        Console.WriteLine($"ход {turn} (k = {bt.BodyK}, тел {bt.Movers.Sum(m => m.Men.Count(x => x.Alive))}): {sw.Elapsed.TotalSeconds:0.00} с; схваток {bt.Fights.Count(f => !f.Over)}, бежит {bt.Movers.Count(m => m.Fleeing)}, бойцов {bt.Movers.Sum(m => m.P.U.Soldiers):0}; жёстких бойцов в среднем {(rigN > 0 ? rigSum / rigN : 0):0} из {bt.Movers.Sum(m => m.Men.Count(x => x.Alive))}, отрядов вдали {(rigN > 0 ? rigU / (double)rigN : 0):0.0} из {bt.Movers.Count}");
        rigSum = 0; rigN = 0; rigU = 0;
        PrintProf();
    }
    double tf = System.Diagnostics.Stopwatch.Frequency;
    Console.WriteLine($"всего счёта: {total.Elapsed.TotalSeconds:0.00} с");
    long nb = Math.Max(1, FlowField.StatBuilds);
    Console.WriteLine($"FlowField.Build: {FlowField.StatBuilds} вызовов, {FlowField.StatBuildTicks / tf:0.00} с, {FlowField.StatBuildTicks / tf * 1000 / nb:0.0} мс на вызов");
    // поиск цен ленивый — идёт и после Build, когда спрашивают цену клетки: его время — тоже в счёт путей
    Console.WriteLine($"поиск цен после Build: {FlowField.StatSearchTicks / tf:0.00} с; клеток осело {FlowField.StatSettled} — в среднем {FlowField.StatSettled / nb} на карту из {map.W * map.H}");
    Console.WriteLine($"пути всего (Build + поиск): {(FlowField.StatBuildTicks + FlowField.StatSearchTicks) / tf:0.00} с; поиск взят готовым {FlowField.StatShared} раз; местность считалась {FlowField.StatGrounds} раз; сборок мусора gen2 {GC.CollectionCount(2) - gc2}");
}

// ── прогон ──
int failed = 0;
var slow = new List<(string name, double sec)>();
var clock = System.Diagnostics.Stopwatch.StartNew();
// пробы и в обычном прогоне: какая из правок ломает тест
if (Environment.GetEnvironmentVariable("OCASC") != null) Rules.Base.Men.OrphansCascade = Environment.GetEnvironmentVariable("OCASC") == "1";
if (Environment.GetEnvironmentVariable("PAIRS") != null) Rules.Base.Men.Pairs = Environment.GetEnvironmentVariable("PAIRS") == "1";
if (Environment.GetEnvironmentVariable("RSFIGHT") != null) Rules.Base.Men.ReseatInFight = Environment.GetEnvironmentVariable("RSFIGHT") == "1";
if (Environment.GetEnvironmentVariable("CHORSE") != null) Rules.Base.Men.CascadeHorse = Environment.GetEnvironmentVariable("CHORSE") == "1";
string only = args.Length > 1 && args[0] == "only" ? args[1] : null;   // -- only <подстрока>: только тесты с ней в названии
foreach (var (name, run) in tests)
{
    if (only != null && !name.Contains(only)) continue;
    var sw = System.Diagnostics.Stopwatch.StartNew();
    try { run(); }
    catch (Exception e)
    {
        failed++;
        if (failed <= 20) Console.WriteLine($"✘ {name}\n    {e.Message}");
    }
    if (sw.Elapsed.TotalSeconds > 3) slow.Add((name, sw.Elapsed.TotalSeconds));
}
// долгие тесты — чтобы прогон не разрастался незаметно
foreach (var (name, sec) in slow.OrderByDescending(s => s.sec)) Console.WriteLine($"⏱ {sec:0.0} с — {name}");
Console.WriteLine($"\nтестов {tests.Count} · прошло {tests.Count - failed} · упало {failed} · {clock.Elapsed.TotalSeconds:0} с");
return failed == 0 ? 0 : 1;

// ── помощники ──
static string FindRoot()
{
    var d = new DirectoryInfo(AppContext.BaseDirectory);
    while (d != null && !Directory.Exists(Path.Combine(d.FullName, "shared", "golden"))) d = d.Parent;
    return d?.FullName ?? throw new Exception("не найдена папка shared/golden");
}

static int? IntOrNull(JsonElement e, string name) =>
    e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : (int?)null;
static double Num(JsonElement e, string name, double def = 0) =>
    e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : def;
static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
static string Str(JsonElement e, string name, string def) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : def;

static Unit UnitFromJson(JsonElement e) => new Unit
{
    Id = e.GetProperty("id").GetInt32(), Name = Str(e, "name", ""), Type = Str(e, "type", "infantry"), Weapon = Str(e, "weapon", "melee"),
    FactionId = IntOrNull(e, "factionId"), SubfactionId = IntOrNull(e, "subfactionId"), CommanderId = IntOrNull(e, "commanderId"),
    Soldiers = Num(e, "soldiers"), Initial = Num(e, "initial"), Discipline = Num(e, "discipline"), Morale = Num(e, "morale"),
    EqAtk = Num(e, "eqAtk"), EqDef = Num(e, "eqDef"), Exp = Num(e, "exp"), Mastery = Num(e, "mastery"), Fatigue = Num(e, "fatigue"),
    Status = Str(e, "status", "active"), TurnsActive = Num(e, "turnsActive"), FleeChecks = Num(e, "fleeChecks"),
    BreakGrace = Num(e, "breakGrace"), BreakPenalty = Num(e, "breakPenalty"), Broken = Bool(e, "broken"), Acted = Bool(e, "acted"),
    AttacksMade = Num(e, "attacksMade"), CountersMade = Num(e, "countersMade"), TotKilled = Num(e, "totKilled"), TotWounded = Num(e, "totWounded"),
    OnMap = Bool(e, "onMap"), MapX = Num(e, "mapX", 50), MapY = Num(e, "mapY", 50), Facing = Num(e, "facing"), TokenScale = Num(e, "tokenScale", 1),
};
static Commander CommanderFromJson(JsonElement e) => new Commander
{
    Id = e.GetProperty("id").GetInt32(), Name = Str(e, "name", ""), FactionId = IntOrNull(e, "factionId"),
    BuffMorale = Num(e, "buffMorale"), BuffDisc = Num(e, "buffDisc"), BuffDmg = Num(e, "buffDmg"), BuffDef = Num(e, "buffDef"),
};

static object JsonValue(JsonElement v) => v.ValueKind switch
{
    JsonValueKind.Number => v.GetDouble(),
    JsonValueKind.String => v.GetString(),
    JsonValueKind.True => true,
    JsonValueKind.False => false,
    _ => null,
};
static object FieldOf(Unit u, string name) => name switch
{
    "id" => (double)u.Id, "name" => u.Name, "type" => u.Type, "weapon" => u.Weapon,
    "factionId" => u.FactionId.HasValue ? (double)u.FactionId.Value : null,
    "subfactionId" => u.SubfactionId.HasValue ? (double)u.SubfactionId.Value : null,
    "commanderId" => u.CommanderId.HasValue ? (double)u.CommanderId.Value : null,
    "soldiers" => u.Soldiers, "initial" => u.Initial, "discipline" => u.Discipline, "morale" => u.Morale,
    "eqAtk" => u.EqAtk, "eqDef" => u.EqDef, "exp" => u.Exp, "mastery" => u.Mastery, "fatigue" => u.Fatigue,
    "status" => u.Status, "turnsActive" => u.TurnsActive, "fleeChecks" => u.FleeChecks, "breakGrace" => u.BreakGrace,
    "breakPenalty" => u.BreakPenalty, "broken" => u.Broken, "acted" => u.Acted, "attacksMade" => u.AttacksMade,
    "countersMade" => u.CountersMade, "totKilled" => u.TotKilled, "totWounded" => u.TotWounded, "onMap" => u.OnMap,
    "mapX" => u.MapX, "mapY" => u.MapY, "facing" => u.Facing, "tokenScale" => u.TokenScale,
    _ => throw new Exception($"поле эталона «{name}» не известно движку на C#"),
};
