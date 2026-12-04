// ═══════════ Campaign.cs — тестовая кампания (Алекс 02.12.2026): несколько боёв подряд за одно войско ═══════════
// «Небольшая кампания за Вульфхартов — тестовая: тестеры играют, достигают особых целей и пишут полноценный отзыв».
// Три боя подряд против ИИ; уцелевшие переходят в следующий бой. У каждого боя — главная цель (без неё дальше не пройти)
// и две побочные. Цели проверяются по данным движка в конце хода; сам бой считает движок, здесь боевой математики нет.
// Лица и герб — по описанию Алекса (Конрад, Персей, Рейнхард; красное с золотом). ЧЕРНОВИК: числа отрядов, враг (Пикшарп), карты и тексты задач; перенос потерь
// (в строю остаются только уцелевшие, раненые не возвращаются) — до одобрения ГМом.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BattleCore;
using UnityEngine;
using Terrain = BattleCore.Terrain;

namespace Journal.Play
{
    [Serializable] public sealed class RosterUnit { public int Id; public string Tpl, Name; public double Men, Full; }
    [Serializable] public sealed class GoalResult { public string Text; public bool Main; public int State; }   // 1 — выполнена, −1 — провалена
    [Serializable] public sealed class MissionResult
    {
        public string Name; public bool Won; public int Turns, Attempts; public double MenStart, MenEnd, FoeStart, FoeEnd;
        public List<GoalResult> Goals = new List<GoalResult>();
    }
    [Serializable] public sealed class CampaignState
    {
        public int Index; public int Attempts;
        public List<RosterUnit> Roster = new List<RosterUnit>();
        public List<MissionResult> Results = new List<MissionResult>();
    }

    // обстановка для проверки цели: конец хода или конец боя (Final)
    public sealed class GoalCtx
    {
        public PlayController Pc; public bool Final;
        public BattleSession S => Pc.Session;
        public int Turn => Pc.Summaries.Count;                       // сколько ходов сыграно
        public List<Mover> Mine => Pc.SideUnits(Campaign.Side).ToList();
        public List<Mover> Foes => Pc.SideUnits(Campaign.Foe).ToList();
        public bool Won => S.Phase == Phase.Over && S.Winner == Campaign.Side;
        public bool Lost => S.Phase == Phase.Over && S.Winner == Campaign.Foe;
        public double Start(int side) => Pc.SideUnits(side).Sum(m => Pc.AtStart.TryGetValue(m, out var a) ? a.Men : 0);
        public double Now(int side) => Pc.SideUnits(side).Sum(m => m.P.U.Status == "destroyed" ? 0 : Math.Max(0, m.P.U.Soldiers));
        public double LostShare(int side) { double s = Start(side); return s <= 0 ? 0 : 1 - Now(side) / s; }
        public static bool Fights(Mover m) => PlayController.Present(m) && !m.Fleeing;
        public static bool Near(Mover m, double x, double y, double r) => (m.P.X - x) * (m.P.X - x) + (m.P.Y - y) * (m.P.Y - y) <= r * r;
    }

    public sealed class Goal
    {
        public string Text; public bool Main;
        public Func<GoalCtx, int> Check;   // 1 — выполнена, −1 — провалена, 0 — ещё решается
    }

    public sealed class Mission
    {
        public string Name, Brief; public int MaxTurns;
        public Func<List<RosterUnit>, PlayBattle> Make;
        public Goal[] Goals;
    }

    public static class Campaign
    {
        public const int Side = 1, Foe = 2;
        public const string Title = "Вульфхарты: тестовая кампания";
        public const string Intro =
            "«Честь, благородство, храбрость». Герцог Конрад Вульфхарт, глава дома, ведёт войско Волчьего Логова против Пикшарпа; с ним брат Персей с лучниками и стража кастеляна Рейнхарда.\n" +
            "Три боя подряд против ИИ. Уцелевшие бойцы переходят в следующий бой — раненые и павшие не возвращаются.\n" +
            "В каждом бою одна главная цель (без неё дальше не пройти) и две побочные. После третьего боя — анкета отзыва.\n" +
            "Это тест: состав войска, враги и карты — черновые.";

        public static CampaignState State { get; private set; }
        public static bool Active { get; private set; }               // идёт бой кампании
        public static PlayBattle CurrentGame { get; private set; }
        public static bool Finished => State != null && State.Index >= Missions.Length;
        public static Mission Current => State != null && State.Index < Missions.Length ? Missions[State.Index] : null;

        static string SavePath => Path.Combine(PlayController.GameDir, "Saves", "campaign_wulfhart.json");
        public static bool HasSave => File.Exists(SavePath);
        public static void Load()
        {
            try { if (HasSave) State = JsonUtility.FromJson<CampaignState>(File.ReadAllText(SavePath)); } catch (Exception e) { Debug.LogWarning("Кампания: сохранение не прочитано — " + e.Message); State = null; }
            if (State == null || State.Roster == null || State.Roster.Count == 0 && State.Index < Missions.Length) State = null;
        }
        static void Save()
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(SavePath)); File.WriteAllText(SavePath, JsonUtility.ToJson(State, true)); }
            catch (Exception e) { Debug.LogWarning("Кампания: не сохранена — " + e.Message); }
        }
        public static void StartNew() { State = new CampaignState { Roster = StartRoster() }; Active = false; Save(); }
        public static void Leave() { Active = false; CurrentGame = null; }

        // бой текущей задачи: войско — по списку, враг — под ИИ
        public static PlayBattle MakeBattle()
        {
            var pb = Current.Make(State.Roster);
            pb.Session.MaxTurns = Current.MaxTurns;
            CurrentGame = pb; Active = true; latched = new int[Current.Goals.Length];
            return pb;
        }
        static int[] latched;
        public static void CountAttempt() { State.Attempts++; Save(); }

        public static int[] Check(PlayController pc, bool final)
        {
            var ctx = new GoalCtx { Pc = pc, Final = final };
            // решённая цель (выполнена или провалена) решена до конца боя: «перешёл ручей к 3-му ходу» не снимется, если отряд потом отступил
            if (latched == null || latched.Length != Current.Goals.Length) latched = new int[Current.Goals.Length];
            return Current.Goals.Select((g, i) => { if (latched[i] == 0) latched[i] = g.Check(ctx); return final && latched[i] == 0 ? -1 : latched[i]; }).ToArray();
        }

        // бой кончен: записать итог; при победе — уцелевшие переходят дальше
        public static MissionResult Finish(PlayController pc)
        {
            var ctx = new GoalCtx { Pc = pc, Final = true };
            var st = Check(pc, true);
            var r = new MissionResult { Name = Current.Name, Turns = ctx.Turn, Attempts = State.Attempts, MenStart = ctx.Start(Side), MenEnd = ctx.Now(Side), FoeStart = ctx.Start(Foe), FoeEnd = ctx.Now(Foe) };
            for (int i = 0; i < st.Length; i++) r.Goals.Add(new GoalResult { Text = Current.Goals[i].Text, Main = Current.Goals[i].Main, State = st[i] });
            r.Won = r.Goals.Where(g => g.Main).All(g => g.State > 0);
            Active = false;
            if (!r.Won) return r;
            var left = new List<RosterUnit>();
            foreach (var ru in State.Roster)
            {
                var m = pc.Battle.Movers.FirstOrDefault(x => x.P.U.Id == ru.Id);
                double men = m == null || m.P.U.Status == "destroyed" ? 0 : Math.Floor(m.P.U.Soldiers);
                if (men >= MinMen) { ru.Men = men; left.Add(ru); }
            }
            State.Roster = left; State.Results.Add(r); State.Index++; State.Attempts = 0; Save();
            return r;
        }
        public const double MinMen = 20;   // меньше — отряд распущен (черновик)

        // ── текст отзыва: итоги боёв + ответы тестера ──
        public static string Report(IEnumerable<(string q, string a)> answers, IEnumerable<(string q, int v)> marks)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"**Отзыв: {Title}** · игра {Application.version}");
            int i = 1;
            foreach (var r in State.Results)
            {
                sb.AppendLine($"Бой {i++} «{r.Name}»: ходов {r.Turns}, попыток {r.Attempts + 1}; свои {r.MenStart:0} → {r.MenEnd:0}, враг {r.FoeStart:0} → {r.FoeEnd:0}");
                foreach (var g in r.Goals) sb.AppendLine($"  {(g.State > 0 ? "✔" : "✘")} {(g.Main ? "главная" : "побочная")}: {g.Text}");
            }
            sb.AppendLine("Оценки (1–5): " + string.Join("; ", marks.Select(m => $"{m.q} — {m.v}")));
            foreach (var (q, a) in answers) { sb.AppendLine(); sb.AppendLine("**" + q + "**"); sb.AppendLine(string.IsNullOrWhiteSpace(a) ? "—" : a.Trim()); }
            return sb.ToString();
        }

        // ══════════ содержание (числа, враг и карты — черновик) ══════════
        static List<RosterUnit> StartRoster() => new List<RosterUnit>
        {
            U(1, "guard", "Стража Рейнхарда", 300), U(2, "infantry", "Пехота Вульфхартов", 600), U(3, "militia", "Ополчение Вульфхартов", 700),
            U(4, "pikemen", "Пикинёры Вульфхартов", 500), U(5, "archers", "Лучники Персея", 400), U(6, "knights", "Рыцари герцога Конрада", 200),
        };
        static RosterUnit U(int id, string tpl, string name, double men) => new RosterUnit { Id = id, Tpl = tpl, Name = name, Men = men, Full = men };

        static readonly Rules R = Rules.Base;
        static PlayBattle NewBattle(string name, string note, TerrainMap map, string foeName, uint seed)
        {
            var geo = new Geo { Map = map, W = Terrain.WidthM(map), H = Terrain.HeightM(map) };
            var pb = new PlayBattle { Name = name, Note = note, Geo = geo, Battle = new Battle(geo, R, new EngineContext { Rng = new Mulberry32(seed).Next }) };
            pb.Session = new BattleSession(pb.Battle);
            pb.Session.SideNames[Side] = "Вульфхарты"; pb.Session.SideNames[Foe] = foeName;
            return pb;
        }
        static Mover Add(PlayBattle pb, string tpl, int id, string name, double men, double x, double y, double facing, int side)
        {
            var u0 = Templates.Get(tpl).Make(id, name, men, side); if (u0.WeaponLen <= 0) u0.WeaponLen = Journal.Art.Kits.WeaponLenOf(tpl, u0.Type);
            var m = pb.Battle.Add(u0, x, y, facing);
            pb.Battle.Order(m, new MoveOrder { Kind = OrderKind.Hold });
            pb.Tpl[m] = tpl; pb.StartMen[m] = m.P.U.Soldiers; pb.Color[m] = side == Side ? "#b3261e" : "#3f5f8a";   // герб Вульфхартов — красное с золотом, чёрный волк; враг — синий
            return m;
        }
        // свои — в ряд у нижнего края, лицом на север (место поправит расстановка)
        static void Place(PlayBattle pb, List<RosterUnit> roster, double cx, double y)
        {
            double step = 150, x = cx - step * (roster.Count - 1) / 2;
            foreach (var ru in roster) { Add(pb, ru.Tpl, ru.Id, ru.Name, ru.Men, x, y, 0, Side); x += step; }
        }

        static Goal Main(string text, Func<GoalCtx, int> check) => new Goal { Text = text, Main = true, Check = check };
        static Goal Extra(string text, Func<GoalCtx, int> check) => new Goal { Text = text, Check = check };
        // условие победы задачи, не бой: враг бежит, уничтожен или потерял больше половины (черновик)
        static Goal Beat() => Main("Разбить врага: он бежит, уничтожен или потерял больше половины войска", c => c.Won || c.LostShare(Foe) >= 0.5 ? 1 : c.Lost || !c.Mine.Any(GoalCtx.Fights) ? -1 : 0);
        static Goal KeepMen(double share) => Extra($"Потерять не больше {share * 100:0}% войска", c => c.LostShare(Side) > share ? -1 : c.Final ? 1 : 0);

        const double FordY = 400, HillX = 500, HillY = 470, HillR = 110;
        public static readonly Mission[] Missions =
        {
            new Mission
            {
                Name = "Брод у Серой воды", MaxTurns = 12,
                Brief = "Враг встал за ручьём и держит оба брода. Перейди ручей и сбей его с берега. Он обороняется и сам через воду не пойдёт.",
                Make = roster =>
                {
                    var map = Terrain.Create(1000, 800, Terrain.Id("field"));
                    Terrain.PaintSegment(map, "t", 0, 80, 200, 80, 1, Terrain.Id("water"));
                    Terrain.PaintSegment(map, "t", 56, 80, 70, 80, 1, Terrain.Id("ford"));
                    Terrain.PaintSegment(map, "t", 130, 80, 144, 80, 1, Terrain.Id("ford"));
                    Terrain.PaintRect(map, "t", 0, 20, 30, 60, Terrain.Id("forest"));
                    var pb = NewBattle("Брод у Серой воды", "Ручей поперёк поля, два брода; враг обороняет дальний берег.", map, "Заслон Пикшарпа", 3101);
                    Place(pb, roster, 500, 620);
                    Add(pb, "infantry", 101, "Пехота Арнора", 400, 320, 250, 180, Foe);
                    Add(pb, "infantry", 102, "Пехота Арнора II", 400, 690, 250, 180, Foe);
                    Add(pb, "militia", 103, "Ополчение Пикшарпа", 400, 500, 180, 180, Foe);
                    Add(pb, "crossbowmen", 104, "Арбалетчики Пикшарпа", 250, 500, 290, 180, Foe);
                    pb.Battle.AssignSide(Foe, AiKind.Hold, 0);
                    return pb;
                },
                Goals = new[]
                {
                    Beat(),
                    Extra("К концу 3-го хода хотя бы один отряд — на том берегу", c => c.Mine.Any(m => GoalCtx.Fights(m) && m.P.Y < FordY - 15) ? 1 : c.Turn >= 3 || c.Final ? -1 : 0),
                    KeepMen(0.25),
                },
            },
            new Mission
            {
                Name = "Волчий холм", MaxTurns = 6,
                Brief = "Враг идёт на холм большим числом и с конницей. Удержи вершину шесть ходов: к концу шестого хода на вершине должен стоять твой отряд, который не бежит.",
                Make = roster =>
                {
                    var map = Terrain.Create(1000, 800, Terrain.Id("field"));
                    Terrain.PaintDisc(map, "z", (int)(HillX / 5), (int)(HillY / 5), (int)(HillR / 5), 1); Terrain.PaintDisc(map, "z", (int)(HillX / 5), (int)(HillY / 5), (int)(HillR / 10), 2);
                    Terrain.PaintRect(map, "t", 150, 30, 200, 80, Terrain.Id("forest"));
                    var pb = NewBattle("Волчий холм", "Холм в два уровня посреди поля; враг наступает с севера.", map, "Войско Пикшарпа", 3102);
                    Place(pb, roster, HillX, HillY + 15);
                    // враг на 140 м ближе к холму (Алекс 03.12.2026): прежде первые три хода из шести ничего не происходило
                    Add(pb, "infantry", 101, "Пехота Арнора", 700, 300, 370, 180, Foe);
                    Add(pb, "infantry", 102, "Пехота Арнора II", 700, 500, 370, 180, Foe);
                    Add(pb, "militia", 103, "Ополчение Арнора", 900, 700, 370, 180, Foe);
                    Add(pb, "crossbowmen", 104, "Арбалетчики Арнора", 300, 500, 310, 180, Foe);
                    Add(pb, "knights", 105, "Конница Арнора", 250, 150, 370, 180, Foe);   // на западном крыле, в поле: в лесу (750–1000 × 150–400) конница шла втрое медленнее
                    pb.Battle.AssignSide(Foe, AiKind.Flank, roster.Count > 0 ? roster[0].Id : 0);
                    return pb;
                },
                Goals = new[]
                {
                    Main("Удержать вершину холма до конца 6-го хода", c =>
                    {
                        if (c.Won) return 1;
                        if (!c.Final) return c.Mine.Any(GoalCtx.Fights) ? 0 : -1;
                        // вершина удержана: на холме (весь радиус) стоит твой отряд и не бежит. Врага рядом не считаем: линия боя проходит
                        // по самой вершине, и прежнее «врага на вершине нет» не выполнялось, даже когда строй устоял (прогон ботом 03.12.2026). Черновик
                        return c.Mine.Any(m => GoalCtx.Fights(m) && GoalCtx.Near(m, HillX, HillY, HillR)) ? 1 : -1;   // весь нарисованный холм (110 м): при 0,7 отряды стартовой линии стояли в 76,5 м при пороге 77 — черновик до ГМа
                    }),
                    Extra("Ни один твой отряд не бежал", c => c.Mine.Any(m => m.Fleeing || m.Gone || m.P.U.Status == "fled") ? -1 : c.Final ? 1 : 0),
                    Extra("Вражеская конница разбита: бежит или уничтожена", c => c.Foes.Where(m => m.P.U.Type == "cavalry").All(m => !GoalCtx.Fights(m)) ? 1 : c.Final ? -1 : 0),
                },
            },
            new Mission
            {
                Name = "Поле у Пикшарпа", MaxTurns = 14,
                Brief = "Решающий бой в поле — там, где Персей уже был разбит. У врага больше людей; у тебя — те, кто дошёл. Разбей его.",
                Make = roster =>
                {
                    var map = Terrain.Create(1000, 800, Terrain.Id("field"));
                    Terrain.PaintRect(map, "t", 0, 50, 36, 110, Terrain.Id("forest"));
                    Terrain.PaintDisc(map, "z", 160, 80, 16, 1);
                    var pb = NewBattle("Поле у Пикшарпа", "Открытое поле: лес слева, пологий холм справа.", map, "Войско Пикшарпа", 3103);
                    Place(pb, roster, 500, 620);
                    Add(pb, "guard", 101, "Гвардия Арнора", 200, 500, 180, 180, Foe);
                    Add(pb, "infantry", 102, "Пехота Арнора", 450, 320, 200, 180, Foe);
                    Add(pb, "infantry", 103, "Пехота Арнора II", 450, 680, 200, 180, Foe);
                    Add(pb, "pikemen", 104, "Пикинёры Арнора", 300, 150, 220, 180, Foe);
                    Add(pb, "archers", 105, "Лучники Арнора", 250, 500, 110, 180, Foe);
                    Add(pb, "knights", 106, "Конница Арнора", 120, 860, 190, 180, Foe);
                    pb.Battle.AssignSide(Foe, AiKind.Advance, roster.Count > 0 ? roster[0].Id : 0);
                    return pb;
                },
                Goals = new[]
                {
                    Beat(),
                    Extra("Управиться за 10 ходов", c => c.Turn > 10 ? -1 : c.Final ? 1 : 0),
                    Extra("Сохранить стражу Рейнхарда: в строю не меньше половины", c =>
                    {
                        var g = c.Mine.FirstOrDefault(m => m.P.U.Id == 1);
                        if (g == null) return -1;
                        double start = c.Pc.AtStart.TryGetValue(g, out var a) ? a.Men : 0;
                        return g.P.U.Status == "destroyed" || g.P.U.Soldiers < start * 0.5 ? -1 : c.Final ? 1 : 0;
                    }),
                },
            },
        };
    }
}
