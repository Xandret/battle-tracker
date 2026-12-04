// ═══════════ Battle.cs — бой в движении (И1, БД1, БД3, БД4; Г62–Г64, Г68–Г74, Г44, Г29, Г30) — ЧЕРНОВИК ДО ГМа ═══════════
// Один ход боя — то же движение (MoveSim.Step), а между его шагами — рукопашная. Схватка (Fight) — пара
// врагов, чьи фигурки коснулись (не дальше MeleeGap): обмены ударами по кругу в 15 с от касания (Г62) —
// сначала атаки того, кто начал (Г44), на каждую — ответ, если удар пришёл во фронт; потом атаки второго.
// Бой идёт через границу хода без перерыва. Урон течёт каждый шаг по формуле стола, как в MeleeSim; в конце
// окна — округление, летальность, БД. Бьют колонны фигурок, что касаются врага (Г27). Натиск (Г29) — всплеск
// в первые 2 с касания, цель в это время не отвечает: нужен приказ «натиск», конница и разбег ≥ 50 м по
// чистому (К29); пики во фронт его гасят. Павшие фигурки выпадают из строя, строй смыкается с краёв (Г30).
// Атакованный во фланг сам не поворачивается — ждёт приказа (Г63). Свисающие колонны огибают врага перед
// фронтом — во фланг и в тыл (Г68); колонны делятся между врагами, ответы — общие на круг (Г69).
// БД и бегство в ходу (БД4, Г70–Г74): после каждого удара с потерями — проверки, как подсказывает журнал стола;
// провал — толпа бежит прочь от врага на норме, свои рядом бросают проверку (каскадная паника); «сплотить» — бросок.
using System;
using System.Collections.Generic;
using System.Linq;

namespace BattleCore
{
    public sealed class Fight
    {
        public Mover A, B;                  // A начинает обмены (Г44)
        public double T0, LastTouch;        // когда коснулись; когда касались последний раз (часы боя)
        public double CycleEnd;             // конец текущего круга обменов
        public bool Over, Touching;         // Touching — касаются сейчас; SA, SB — как касались в последний раз
        public Side SA = new Side(), SB = new Side();
        public double LossA, LossB;         // потери за этот ход — для журнала (сколько бойцов выбыло, по шагам)
        public List<string> Notes = new List<string>();
        internal List<Win> Wins = new List<Win>();

        // Как отряд касается врага: доля бойцов в колоннах, что касаются (Г27), и куда приходится удар — во фронт,
        // фланг или тыл врага (доли от касающихся)
        public sealed class Side { public double Engaged, Front, Flank, Rear; }
        internal sealed class Win
        {
            public Mover Att, Def; public bool Counter, Charge;
            public double Extra = 1, Factor = 1, T0, T1, U, N0, Acc;
            public bool Open, Closed, Skipped;
            public bool Logged; public int Steps;   // журнал ГМа: расчёт окна записан (на первом шаге); шагов с уроном
        }
        public Side Of(Mover m) => m == A ? SA : SB;
        public Mover Other(Mover m) => m == A ? B : A;
    }

    public sealed partial class Battle
    {
        public Geo Geo; public Rules R; public EngineContext Ctx;
        public List<Mover> Movers = new List<Mover>();
        public List<Fight> Fights = new List<Fight>();
        public int WrapOpposite;             // Г111 п.4: сколько раз колонне в охвате дали место на противоположной стороне врага (должно быть 0)
        public double Clock;                 // часы боя, с — с начала первого хода
        public double MenPerFigure = 10;
        public int BodyK;                    // Г87: людей в бойце-теле; 0 — выбрать по численности на поле перед первым ходом
        bool bodyKFixed;
        public double BurstSec = 2, ContactEverySec = 0.5, FightEndSec = 2, ReplanSec = 1, ReplanMoveM = 5;
        public List<string> Details = new List<string>();
        // Журнал ГМа (Алекс 13.10.2026: «логи должны быть с формулами расчёта»): строки «ƒ …» в журнале хода — расчёт каждого окна удара
        // (схватка, натиск, ответ, залп) по формулам стола с броском и модификаторами того шага, итог окна, проверки БД и бегства, конец хода.
        // Пишется только уже посчитанное — кости ради журнала не бросаются, ход не расходится с эталоном. Игра показывает их в «Расчётах»
        public bool CalcLog = true;
        static readonly System.Text.RegularExpressions.Regex LongNum = new System.Text.RegularExpressions.Regex(@"\d+\.\d{3,}");   // бросок без округления — до десятых
        void Calc(string head, List<string> lines = null)
        {
            if (!CalcLog) return;
            events.Add("ƒ " + head);
            if (lines == null) return;
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                // заголовок «Отряд (бьёт):» без своих строк (Eff ничего не дописал) — не пишем
                if (l.EndsWith("):") && l.StartsWith("«") && (i + 1 == lines.Count || lines[i + 1].EndsWith("):") && lines[i + 1].StartsWith("«") || lines[i + 1].StartsWith("Бросок"))) continue;
                events.Add("ƒ   " + LongNum.Replace(l, mm => Js.Num(Js.R1(double.Parse(mm.Value, System.Globalization.CultureInfo.InvariantCulture)))));
            }
        }   // окна ударов этого хода: «8,2 с · A → B (натиск): −40»
        public bool MoraleChecks = true;     // БД4: проверки БД и на побег в ходу; сверка обмена ударами со столом — без них
        public bool PanicMoraleLoss;         // переключатель трекера «−100 БД вместе с проверкой» (по умолчанию выключен)
        readonly List<string> events = new List<string>();   // проверки, бегство, паника, «сплотить» — в журнал хода
        int eventsReported;                  // сколько из них уже ушло в журнал прошлого хода (остальные — из приказной фазы: ГМ, ИИ — в журнал этого)
        readonly Dictionary<Mover, int> chargesLeft = new Dictionary<Mover, int>();
        readonly Dictionary<Mover, (double x, double y)> aimed = new Dictionary<Mover, (double x, double y)>();

        public Battle(Geo geo, Rules r, EngineContext ctx) { Geo = geo; R = r; Ctx = ctx; Ctx.Rules = r; }

        // ── Г107: туман войны и засады ──
        // Кого видит сторона — пересчёт раз в Fog.EverySec; Sees — для записи и смотрелки (ГМ видит всё — не спрашивает)
        readonly Dictionary<int, HashSet<Mover>> seenBy = new Dictionary<int, HashSet<Mover>>();
        public readonly Dictionary<(int faction, int unitId), (double x, double y, double t)> LastSeen = new Dictionary<(int, int), (double, double, double)>();   // где и когда сторона видела чужой отряд в последний раз
        public bool Sees(int faction, Mover m)
        {
            if (m.P.U.FactionId == faction) return true;
            if (!seenBy.ContainsKey(faction)) UpdateFog(Clock);   // спросили до первого шага (приказы перед ходом) — считаем сейчас, иначе все были бы «невидимы»
            return seenBy.TryGetValue(faction, out var s) && s.Contains(m);
        }
        public IEnumerable<Mover> VisibleTo(int faction) => Movers.Where(m => Sees(faction, m));
        public bool HiddenFrom(int faction, Mover m) => !Sees(faction, m);
        int FactionOf(Mover m) => m.P.U.FactionId ?? 0;
        // обзор отряда o на отряд m: открытая местность OpenM, цель в лесу — не дальше ForestM, с холма — дальше за уровень
        public double SightM(Mover o, Mover m)
        {
            double s = R.Fog.OpenM;
            if (Geo?.Map != null)
            {
                var co = Terrain.CellAt(Geo.Map, o.P.X / Geo.W, o.P.Y / Geo.H); var cm = Terrain.CellAt(Geo.Map, m.P.X / Geo.W, m.P.Y / Geo.H);
                if (cm.T == Terrain.Id("forest")) s = Math.Min(s, R.Fog.ForestM);
                if (co.Z > cm.Z) s += R.Fog.HillPerLevelM * (co.Z - cm.Z);
            }
            return s;
        }
        // сетка видимых клеток стороны для рисунка тумана (клетки карты 5 м; считается блоками 5 × 5 клеток от ближайшего своего
        // отряда, раз в Fog.EverySec); null — карты нет или сторона ещё не считалась
        readonly Dictionary<int, bool[]> seenCells = new Dictionary<int, bool[]>();
        public bool[] SeenCells(int faction) => seenCells.TryGetValue(faction, out var v) ? v : null;
        void UpdateSeenCells(int F)
        {
            var map = Geo?.Map; if (map == null) return;
            if (!seenCells.TryGetValue(F, out var cells) || cells.Length != map.T.Length) seenCells[F] = cells = new bool[map.T.Length];
            Array.Clear(cells, 0, cells.Length);
            var own = Movers.Where(o => FactionOf(o) == F && Alive(o)).ToList();
            if (own.Count == 0) return;
            const int B = 5; byte forest = Terrain.Id("forest");
            for (int by = 0; by < map.H; by += B)
                for (int bx = 0; bx < map.W; bx += B)
                {
                    double cx = Math.Min(bx + B / 2.0, map.W) * Terrain.CellM, cy = Math.Min(by + B / 2.0, map.H) * Terrain.CellM;
                    var cc = Terrain.CellAt(map, cx / Geo.W, cy / Geo.H);
                    Mover near = null; double nd = double.MaxValue;
                    foreach (var o in own) { double d = JsMath.Hypot(o.P.X - cx, o.P.Y - cy); if (d < nd) { nd = d; near = o; } }
                    var co = Terrain.CellAt(map, near.P.X / Geo.W, near.P.Y / Geo.H);
                    double s = R.Fog.OpenM; if (cc.T == forest) s = Math.Min(s, R.Fog.ForestM); if (co.Z > cc.Z) s += R.Fog.HillPerLevelM * (co.Z - cc.Z);
                    if (nd > s) continue;
                    if (nd > 2 * B * Terrain.CellM && !Panic.LineOfSight(near.P.X, near.P.Y, co.Z, cx, cy, cc.Z, Geo, R).Ok) continue;
                    for (int y = by; y < Math.Min(map.H, by + B); y++) for (int x = bx; x < Math.Min(map.W, bx + B); x++) cells[y * map.W + x] = true;
                }
        }
        void UpdateFog(double t)
        {
            var factions = Movers.Where(OnField).Select(FactionOf).Distinct().ToList();
            foreach (int F in factions)
            {
                UpdateSeenCells(F);
                if (!seenBy.TryGetValue(F, out var set)) seenBy[F] = set = new HashSet<Mover>();
                set.Clear();
                foreach (var m in Movers)
                {
                    if (!OnField(m) || FactionOf(m) == F) continue;
                    bool seen = !double.IsNaN(m.LastActT) && t - m.LastActT < R.Fog.RevealSec;   // стрелял или бился — виден всем
                    if (!seen)
                    {
                        double zm = Geo?.Map != null ? Terrain.CellAt(Geo.Map, m.P.X / Geo.W, m.P.Y / Geo.H).Z : 0;
                        foreach (var o in Movers)
                        {
                            if (FactionOf(o) != F || !Alive(o)) continue;
                            if (JsMath.Hypot(o.P.X - m.P.X, o.P.Y - m.P.Y) > SightM(o, m)) continue;
                            double zo = Geo?.Map != null ? Terrain.CellAt(Geo.Map, o.P.X / Geo.W, o.P.Y / Geo.H).Z : 0;
                            if (!Panic.LineOfSight(o.P.X, o.P.Y, zo, m.P.X, m.P.Y, zm, Geo, R).Ok) continue;
                            seen = true; break;
                        }
                    }
                    if (seen) { set.Add(m); LastSeen[(F, m.P.U.Id)] = (m.P.X, m.P.Y, t); }
                }
            }
        }
        // засада: x ударил (коснулся или выстрелил) по y, будучи невидимым для стороны y, или по приказу, отданному из невидимости не
        // позже AmbushSec назад (вышел из леса и ударил, пока не опомнились) — y теряет AmbushMorale БД
        void Ambush(Mover x, Mover y, double t, string how)
        {
            bool armed = !double.IsNaN(x.AmbushFrom) && t - x.AmbushFrom <= R.Fog.AmbushSec;
            if (!(HiddenFrom(FactionOf(y), x) || armed) || x.LastActT > t - 1e-9 && !double.IsNaN(x.LastActT)) return;
            x.AmbushFrom = double.NaN;
            var u = y.P.U; double was = u.Morale;
            u.Morale = Math.Max(0, u.Morale - R.Fog.AmbushMorale);
            events.Add($"{At(t)} с · засада: «{x.P.U.Name}» {how} по «{u.Name}» из невидимого положения — БД {Js.Num(was)} → {Js.Num(u.Morale)}");
        }

        // ── Г104: стены и ворота по стороне ──
        // Чьи стены: пехота этой фракции ходит по стенам и башням и сквозь ворота; остальным стены непроходимы, ворота — только открытые.
        // null — ничьи (как раньше: постройки непроходимы для всех). Задать до расстановки; Garrison ставит сам, если не задано
        public int? FortOwner { get => fortOwner; set { fortOwner = value; RefreshPass(); } }
        int? fortOwner; bool started;
        readonly BattleMap.PassRules ownerPass = new BattleMap.PassRules { Walls = true }, enemyPass = new BattleMap.PassRules();
        readonly HashSet<int> openGates = new HashSet<int>();   // клетки открытых ворот; остальные ворота закрыты
        public bool IsOwner(Unit u) => fortOwner.HasValue && u.FactionId == fortOwner;
        BattleMap.PassRules PassOf(Unit u) => IsOwner(u) ? ownerPass : enemyPass;
        void RefreshPass()
        {
            var map = Geo?.Map;
            if (map != null)
            {
                byte gate = Terrain.Id("gate"); bool any = false;
                var blocked = new bool[map.T.Length];
                for (int i = 0; i < map.T.Length; i++) if (map.T[i] == gate) { any = true; blocked[i] = !openGates.Contains(i); }
                enemyPass.Gates = any; enemyPass.Blocked = any ? blocked : null;
            }
            foreach (var m in Movers)
            {
                var p = PassOf(m.P.U);
                if (m.Pass == p && p != enemyPass) continue;
                m.Pass = p;
                if (!MenMode || map == null) continue;
                // карта проходимости заново: до первого хода — к себе; на ходу — приказ заново (путь с учётом ворот)
                if (!started || m.Order == null) m.Field = FlowField.Build(Geo, R, BattleMap.IsHorse(m.P.U), m.P.X, m.P.Y, 0, null, p);
                else if (!m.Fleeing && m.Follow != null) FollowUpdate(m, true);
                else if (!m.Fleeing && (m.Order.Kind == OrderKind.Move || m.Order.Kind == OrderKind.Attack)) Order(m, m.Order);   // и дошедший до закрытых ворот — теперь путь есть
            }
        }
        // ворота у точки (x, y): открыть или закрыть всю связную группу клеток ворот; враг идёт только в открытые. false — ворот там нет
        public bool SetGate(double x, double y, bool open)
        {
            var cells = GateAt(x, y); if (cells == null) return false;
            bool changed = false;
            foreach (int c in cells) changed |= open ? openGates.Add(c) : openGates.Remove(c);
            if (changed) { RefreshPass(); events.Add($"ворота ({x:0}, {y:0}): {(open ? "открыты" : "закрыты")}"); }
            return true;
        }
        public bool GateOpen(double x, double y) { var cells = GateAt(x, y); return cells != null && openGates.Contains(cells[0]); }
        List<int> GateAt(double x, double y)
        {
            var map = Geo?.Map; if (map == null) return null;
            byte gate = Terrain.Id("gate"); int W = map.W, H = map.H;
            int best = -1; double bd = Terrain.CellM * 2;
            for (int i = 0; i < map.T.Length; i++)
            {
                if (map.T[i] != gate) continue;
                double d = JsMath.Hypot((i % W + 0.5) * Terrain.CellM - x, (i / W + 0.5) * Terrain.CellM - y);
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0) return null;
            var seen = new List<int> { best }; var q = new Queue<int>(); q.Enqueue(best);
            while (q.Count > 0)
            {
                int c = q.Dequeue(); int cx = c % W, cy = c / W;
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = cx + dx, ny = cy + dy; if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    int n = ny * W + nx; if (map.T[n] != gate || seen.Contains(n)) continue;
                    seen.Add(n); q.Enqueue(n);
                }
            }
            return seen;
        }
        // на чём стоят в точке: верх стены или башни над землёй клетки (0 — земля)
        public double StandZ(double x, double y)
        {
            var map = Geo?.Map; if (map == null) return 0;
            R.Ranged.BuildingHeightM.TryGetValue("wall", out var w); R.Ranged.BuildingHeightM.TryGetValue("tower", out var t);
            return Terrain.StandTop(map, x, y, w, t);
        }

        // Б5: весь строй отряда на проходимом (дома, стены, вода — нельзя), точки через 2,5 м по рамке строя; pass — чем отряду можно
        // пройти сверх местности (Г104: стены хозяина, открытые ворота), null — по стороне отряда
        public bool Fits(Unit u, double x, double y, double facing, BattleMap.PassRules pass = null)
        {
            if (Geo?.Map == null) return true;
            pass = pass ?? PassOf(u);
            var fp = Formation.Of(u, R); double h = facing * Math.PI / 180, rx = Math.Cos(h), ry = Math.Sin(h), fx = Math.Sin(h), fy = -Math.Cos(h);
            bool horse = BattleMap.IsHorse(u);
            for (double a = -fp.Front / 2; a <= fp.Front / 2 + 1e-9; a += 2.5)
                for (double b = -fp.Depth / 2; b <= fp.Depth / 2 + 1e-9; b += 2.5)
                {
                    double px = x + a * rx + b * fx, py = y + a * ry + b * fy;
                    if (px < 0 || py < 0 || px >= Geo.W || py >= Geo.H) return false;
                    int c = (int)(py / Terrain.CellM) * Geo.Map.W + (int)(px / Terrain.CellM);
                    if (BattleMap.MoveMult(Geo.Map, c, horse, R, pass) == null) return false;
                }
            return true;
        }
        // ближайшее место не дальше maxM, где строй помещается (кольцами по 2,5 м); null — нет такого
        public (double x, double y)? NearestFit(Unit u, double x, double y, double facing, double maxM = 60, BattleMap.PassRules pass = null)
        {
            if (Fits(u, x, y, facing, pass)) return (x, y);
            for (double rr = 2.5; rr <= maxM; rr += 2.5)
            {
                int n = Math.Max(8, (int)(2 * Math.PI * rr / 2.5));
                for (int i = 0; i < n; i++)
                {
                    double a = 2 * Math.PI * i / n, px = x + rr * Math.Cos(a), py = y + rr * Math.Sin(a);
                    if (Fits(u, px, py, facing, pass)) return (px, py);
                }
            }
            return null;
        }

        public Mover Add(Unit u, double x, double y, double facing)
        {
            var pass = PassOf(u);
            // Б5: отряд нельзя поставить на дом, стену или воду (Алекс 08.10.2026) — рамка сдвигается в ближайшее место, где строй помещается
            if (MenMode && !Fits(u, x, y, facing, pass)) { var p = NearestFit(u, x, y, facing, 60, pass); if (p != null) { events.Add($"«{u.Name}»: поставлен на непроходимое — сдвинут на {JsMath.Hypot(p.Value.x - x, p.Value.y - y):0} м"); (x, y) = p.Value; } }
            var m = Mover.Place(u, x, y, facing, R, MenPerFigure);
            m.Pass = pass;
            Movers.Add(m);
            if (bodyKFixed) ApplyBodyK(m);
            // Б5: карта проходимости есть у отряда с первого шага (цель — он сам, дорогой поиск не идёт): отряд, поставленный на дом,
            // стену или воду, сходит с них — якоря колонн к ближайшей проходимой клетке, тела в непроходимое не ступают
            if (MenMode && m.Field == null && Geo?.Map != null) m.Field = FlowField.Build(Geo, R, BattleMap.IsHorse(u), x, y, 0, null, pass);
            foreach (var man in m.Men) man.Z = StandZ(man.X, man.Y);
            if (started) chargesLeft[m] = (int)Units.AttackLimit(u, R);   // Г112 п.3: подкрепление посреди битвы — как все, с лимитом натисков хода
            seenBy.Clear();   // Г113: кого видит сторона — заново при первом вопросе (новый отряд до хода иначе невидим)
            return m;
        }
        // Г104: переставить отряд до первого хода — строй, колонны и бойцы заново на новом месте; на непроходимом — сдвиг, как в Add.
        // false — ход уже был, или места нет
        public bool Relocate(Mover m, double x, double y, double facing)
        {
            if (started || TurnRunning || m.Gone || !Movers.Contains(m)) return false;
            var u = m.P.U; var pass = PassOf(u);
            if (MenMode && !Fits(u, x, y, facing, pass))
            {
                var p = NearestFit(u, x, y, facing, 60, pass); if (p == null) return false;
                events.Add($"«{u.Name}»: переставлен на непроходимое — сдвинут на {JsMath.Hypot(p.Value.x - x, p.Value.y - y):0} м"); (x, y) = p.Value;
            }
            m.Replace(x, y, facing, R, MenPerFigure);
            m.Pass = pass;
            if (bodyKFixed) ApplyBodyK(m);
            if (MenMode && Geo?.Map != null) m.Field = FlowField.Build(Geo, R, BattleMap.IsHorse(u), x, y, 0, null, pass);
            foreach (var man in m.Men) man.Z = StandZ(man.X, man.Y);
            return true;
        }
        // Г104: поставить отряд на стену — вдоль прямого ряда клеток стены и башен через ближайшую к (x, y), фронтом наружу (от точки,
        // куда ставят: она во дворе), колонн — сколько входит в длину ряда, глубина — остальное: передние шеренги на боевом ходе,
        // что не влезло — во дворе за стеной. До первого хода — переставляет, на ходу — даёт приказ идти. Конница на стену не идёт.
        // Хозяин стен, если не задан, — фракция этого отряда. false — стены рядом нет, отряд не хозяин, места нет
        public bool Garrison(Mover m, double x, double y)
        {
            var map = Geo?.Map; var u = m.P.U;
            if (map == null || m.Gone || m.Fleeing || BattleMap.IsHorse(u) || u.Soldiers <= 0) return false;
            byte wall = Terrain.Id("wall"), tower = Terrain.Id("tower"); int W = map.W, H = map.H;
            bool Walk(int i) => map.T[i] == wall || map.T[i] == tower;
            // ближайшие клетки стены и башен — среди тех, что не дальше ближайшей + RowPickM, берётся та, через которую прямой ряд длиннее
            // (ближайшая может быть краем башни 3 × 3: ряд через неё — три клетки, и строй встал бы колонной во двор; а дальше
            // RowPickM не смотрим, чтобы не увести отряд на другую, более длинную стену; чат облика, 10.10.2026)
            var near = new List<(double d, int i)>();
            for (int i = 0; i < map.T.Length; i++)
            {
                if (!Walk(i)) continue;
                double d = JsMath.Hypot((i % W + 0.5) * Terrain.CellM - x, (i / W + 0.5) * Terrain.CellM - y);
                if (d < R.Garrison.SeekM) near.Add((d, i));
            }
            if (near.Count == 0) return false;
            if (!fortOwner.HasValue && u.FactionId.HasValue && u.FactionId != 0) FortOwner = u.FactionId;
            if (!IsOwner(u)) return false;
            near.Sort((p, q) => p.d.CompareTo(q.d));
            int bx = 0, by = 0;
            int Run(int dx, int dy, out int lo)
            {
                int hi = 0; lo = 0;
                for (int k = 1; bx + dx * k >= 0 && by + dy * k >= 0 && bx + dx * k < W && by + dy * k < H && Walk((by + dy * k) * W + bx + dx * k); k++) hi = k;
                for (int k = 1; bx - dx * k >= 0 && by - dy * k >= 0 && bx - dx * k < W && by - dy * k < H && Walk((by - dy * k) * W + bx - dx * k); k++) lo = k;
                return lo + hi + 1;
            }
            int best = -1, bestLen = 0;
            for (int c = 0; c < near.Count && near[c].d <= near[0].d + R.Garrison.RowPickM; c++)
            {
                bx = near[c].i % W; by = near[c].i / W;
                int len = Math.Max(Run(1, 0, out _), Run(0, 1, out _));
                if (len > bestLen) { bestLen = len; best = near[c].i; }
            }
            // прямой ряд через выбранную клетку: вдоль x или вдоль y — что длиннее
            bx = best % W; by = best / W;
            int nx = Run(1, 0, out int xlo), ny = Run(0, 1, out int ylo);
            double dx, dy, lenM, cxM, cyM;
            if (nx >= ny) { dx = 1; dy = 0; lenM = nx * Terrain.CellM; cxM = (bx - xlo + nx / 2.0) * Terrain.CellM; cyM = (by + 0.5) * Terrain.CellM; }
            else { dx = 0; dy = 1; lenM = ny * Terrain.CellM; cxM = (bx + 0.5) * Terrain.CellM; cyM = (by - ylo + ny / 2.0) * Terrain.CellM; }
            // наружу — от точки, куда ставят; точка на самой стене — от середины всех стен карты
            double px = -dy, py = dx, side = (x - cxM) * px + (y - cyM) * py;
            if (Math.Abs(side) < Terrain.CellM / 2)
            {
                double gx = 0, gy = 0; int gn = 0;
                for (int i = 0; i < map.T.Length; i++) if (Walk(i)) { gx += i % W + 0.5; gy += i / W + 0.5; gn++; }
                side = (gx / gn * Terrain.CellM - cxM) * px + (gy / gn * Terrain.CellM - cyM) * py;
            }
            if (side > 0) { px = -px; py = -py; }
            // строй: колонн — сколько входит в ряд с отступом от краёв, глубина — остальное (Г101)
            var f = R.Map.Formation.TryGetValue(u.Type, out var ff) ? ff : R.Map.Formation["infantry"];
            int n = (int)Math.Max(1, Js.Round(u.Soldiers)), cols = Math.Max(1, (int)((lenM - 2 * R.Garrison.EdgeM) / f.PerMan));
            u.Ranks = Math.Min(R.Move.RanksMax, Math.Max(1, (int)Math.Ceiling((double)n / cols)));
            var fp = Formation.Of(u, R);
            double ox = cxM + px * Terrain.CellM / 2, oy = cyM + py * Terrain.CellM / 2;   // наружный край ряда
            double ux = ox - px * (R.Garrison.EdgeM + fp.Depth / 2), uy = oy - py * (R.Garrison.EdgeM + fp.Depth / 2);
            double facing = Math.Atan2(px, -py) * 180 / Math.PI;
            if (!started) { if (!Relocate(m, ux, uy, facing)) return false; }
            else { m.LaidMen = -1; Relayout(m); Order(m, new MoveOrder { X = ux, Y = uy, Facing = facing }); }
            m.Garrisoned = true;
            int onWall = m.Men.Count(mm => StandZ(mm.X, mm.Y) > 0);
            events.Add(started ? $"«{u.Name}»: на стену — идёт, строй {fp.Front:0} × {fp.Depth:0} м" : $"«{u.Name}»: гарнизон — {onWall} на стене, {m.Men.Count - onWall} во дворе, строй {fp.Front:0} × {fp.Depth:0} м");
            return true;
        }
        // Г87: одно тело = k человек, k = ⌈всего людей на поле / Men.BodyThresholdMen⌉ — одно на битву, решается перед первым
        // ходом по всем добавленным отрядам (или задано BodyK); отряд, добавленный позже, получает то же k
        void FixBodyK()
        {
            bodyKFixed = true;
            if (!MenMode) return;
            if (BodyK <= 0) BodyK = Math.Max(1, (int)Math.Ceiling(Movers.Sum(m => Math.Max(0, m.P.U.Soldiers)) / Math.Max(1, R.Men.BodyThresholdMen)));
            foreach (var m in Movers) ApplyBodyK(m);
        }
        void ApplyBodyK(Mover m)
        {
            if (m.BodyK == BodyK || BodyK <= 0) return;
            m.BodyK = BodyK;
            Soldiers.Assign(m, R, spawn: true);
        }
        public Mover ById(int id) => Movers.FirstOrDefault(m => m.P.U.Id == id);
        static bool Enemies(Unit a, Unit b) => !(a.FactionId.HasValue && a.FactionId.Value != 0 && a.FactionId == b.FactionId);
        static bool Alive(Mover m) => m.P.U.Status == "active" && m.P.U.Soldiers > 0 && m.P.Figs.Count > 0;
        // на поле: в строю или бежит — бегущего можно догнать и рубить, он не отвечает (Г70, как преследование за столом)
        static bool OnField(Mover m) => (m.P.U.Status == "active" || m.P.U.Status == "fled") && m.P.U.Soldiers > 0 && m.P.Figs.Count > 0 && !m.Gone;
        // начинает обмен (Г44) тот, у кого приказ «атаковать» или кто идёт; «держать позицию» и стоящий — отвечают
        static bool Attacking(Mover m) => m.Order != null && (m.Order.Kind == OrderKind.Attack || m.Order.Kind == OrderKind.Move && !m.Done && m.Follow == null);   // идущий следом боя не начинает
        Fight FightOf(Mover x, Mover y) => Fights.FirstOrDefault(f => !f.Over && (f.A == x && f.B == y || f.A == y && f.B == x));

        // ── приказы (Г15) ──
        // Очередь приказов: поставить приказ следом за текущим. null — принят, иначе — почему нет
        public string OrderThen(Mover m, MoveOrder o)
        {
            if (o == null || o.Kind == OrderKind.Rally) return "в очередь — только «идти», «атаковать», «держать», «отойти»";
            if (m.Queue.Count >= R.Ai.OrderQueueMax) return $"в очереди уже {m.Queue.Count} — больше нельзя";
            m.Queue.Add(o); return null;
        }
        public void ClearQueue(Mover m) => m.Queue.Clear();
        bool queueIssuing, followIssuing;
        // «Идти следом»: где отряду встать сейчас — в Gap метрах от цели (край до края) с той стороны, где он стоит, лицом к ней.
        // false — цели нет: уничтожена, ушла с поля, не видна стороне отряда
        public bool FollowPoint(Mover m, MoveOrder o, out double x, out double y, out double facing)
        {
            x = m.P.X; y = m.P.Y; facing = m.P.Facing;
            var t = ById(o.TargetId);
            if (t == null || t == m || !OnField(t) || t.Gone) return false;
            bool foe = Enemies(m.P.U, t.P.U);
            if (foe && !Sees(FactionOf(m), t)) return false;
            double gap = double.IsNaN(o.Gap) ? (foe ? R.Ai.FollowFoeM : R.Ai.FollowFriendM) : Math.Max(0, o.Gap);
            double dx = m.P.X - t.P.X, dy = m.P.Y - t.P.Y, dl = JsMath.Hypot(dx, dy);
            if (dl < 1e-6) { double h = (t.P.Facing + 180) * Math.PI / 180; dx = Math.Sin(h); dy = -Math.Cos(h); dl = 1; }
            dx /= dl; dy /= dl;
            // край цели в эту сторону: проекция её рамки на луч
            double th = t.P.Facing * Math.PI / 180, fx = Math.Sin(th), fy = -Math.Cos(th);
            double along = Math.Abs(dx * fx + dy * fy), across = Math.Abs(-dx * fy + dy * fx);
            double dist = gap + along * t.P.Fp.Depth / 2 + across * t.P.Fp.Front / 2 + m.P.Fp.Depth / 2;
            x = t.P.X + dx * dist; y = t.P.Y + dy * dist;
            if (Geo != null) { x = Math.Max(1, Math.Min(Geo.W - 1, x)); y = Math.Max(1, Math.Min(Geo.H - 1, y)); }
            facing = MoveSim.HeadingOf(t.P.X - x, t.P.Y - y);
            return true;
        }
        // клетки у строя видимых врагов (ближе Ai.FollowAvoidM) — путь «следом» их обходит. Враг, у которого отряд уже стоит
        // вплотную, не считается: иначе отряд заперт в запретной зоне и пути нет вовсе
        public bool[] FollowAvoid(Mover m)
        {
            var map = Geo?.Map; if (map == null || R.Ai.FollowAvoidM <= 0) return null;
            double cw = Geo.W / map.W, ch = Geo.H / map.H, mg = R.Ai.FollowAvoidM; int f = FactionOf(m);
            bool[] mask = null;
            foreach (var e in Movers)
            {
                if (e == m || !OnField(e) || !Enemies(m.P.U, e.P.U) || !Sees(f, e)) continue;
                var B = e.P; double hx = B.Fp.Front / 2 + mg, hy = B.Fp.Depth / 2 + mg, reach = JsMath.Hypot(hx, hy);
                B.ToLocal(m.P.X, m.P.Y, out var mx, out var my);
                if (Math.Abs(mx) <= hx && Math.Abs(my) <= hy) continue;
                mask ??= new bool[map.W * map.H];
                int x0 = (int)Math.Floor((B.X - reach) / cw), x1 = (int)Math.Floor((B.X + reach) / cw), y0 = (int)Math.Floor((B.Y - reach) / ch), y1 = (int)Math.Floor((B.Y + reach) / ch);
                for (int y = Math.Max(0, y0); y <= Math.Min(map.H - 1, y1); y++)
                    for (int x = Math.Max(0, x0); x <= Math.Min(map.W - 1, x1); x++)
                    {
                        B.ToLocal((x + 0.5) * cw, (y + 0.5) * ch, out var lx, out var ly);
                        if (Math.Abs(lx) <= hx && Math.Abs(ly) <= hy) mask[y * map.W + x] = true;
                    }
            }
            return mask;
        }
        void FollowUpdate(Mover m, bool force)
        {
            var o = m.Follow;
            if (!FollowPoint(m, o, out var x, out var y, out var facing))
            {
                m.Follow = null;
                followIssuing = queueIssuing = true;
                try { Order(m, new MoveOrder { Kind = OrderKind.Hold }); } finally { followIssuing = queueIssuing = false; }
                events.Add($"«{m.P.U.Name}»: цели, за которой шёл следом, больше нет — стоит");
                return;
            }
            o.X = x; o.Y = y; o.Facing = facing;
            if (m.InMelee) return;   // напали — отвечает, путь не меняет
            var c = m.Order;
            bool stale = !m.Done && Clock + curT - m.FollowAt >= R.Ai.FollowRerouteSec;   // враги ходят — путь мимо них перекладывается
            if (!force && !stale && c != null && c.Kind == OrderKind.Move && JsMath.Hypot(c.X - x, c.Y - y) <= R.Ai.FollowRetargetM) return;
            if (!force && JsMath.Hypot(m.P.X - x, m.P.Y - y) <= R.Ai.FollowRetargetM && (c == null || m.Done)) return;   // уже на месте
            m.FollowAt = Clock + curT;
            followIssuing = queueIssuing = true;
            try { Order(m, new MoveOrder { X = x, Y = y, Facing = facing, NormCap = o.NormCap, Avoid = FollowAvoid(m) }); } finally { followIssuing = queueIssuing = false; }
        }
        void FollowStep()
        {
            foreach (var m in Movers)
            {
                if (m.Follow == null) continue;
                if (m.Gone || m.Fleeing || !Alive(m)) { m.Follow = null; continue; }
                FollowUpdate(m, false);
            }
        }
        // прежний приказ выполнен — отдать следующий из очереди (раз в касание)
        void QueueStep()
        {
            foreach (var m in Movers)
            {
                if (m.Queue.Count == 0) continue;
                if (m.Gone || !Alive(m)) { m.Queue.Clear(); continue; }
                if (m.Fleeing || InDuel(m) || m.InMelee) continue;
                var c = m.Order; bool done;
                if (m.Follow != null) done = false;   // идёт следом — пока цель на поле
                else if (c == null || c.Kind == OrderKind.Hold) done = true;
                else if (c.Kind == OrderKind.Attack) { var t = ById(c.TargetId); done = t == null || !OnField(t) || t.Fleeing; }
                else done = m.Done;
                if (!done) continue;
                var o = m.Queue[0]; m.Queue.RemoveAt(0);
                if (o.Kind == OrderKind.Attack) { var t = ById(o.TargetId); if (t == null || !OnField(t)) continue; }   // цели уже нет — следующий
                queueIssuing = true;
                try { Order(m, o); } finally { queueIssuing = false; }
                events.Add($"«{m.P.U.Name}»: прежний приказ выполнен — следующий из очереди");
            }
        }
        public void Order(Mover m, MoveOrder o)
        {
            if (!queueIssuing) m.Queue.Clear();   // новый приказ отменяет очередь
            if (!followIssuing) m.Follow = null;
            if (o.Kind == OrderKind.Follow)
            {
                if (m.Fleeing || InDuel(m)) return;
                if (!FollowPoint(m, o, out _, out _, out _)) { Order(m, new MoveOrder { Kind = OrderKind.Hold }); return; }
                m.Follow = o; FollowUpdate(m, true);
                return;
            }
            if (m.Fleeing) { if (o.Kind == OrderKind.Rally) m.RallyPending = true; return; }   // бегущий слышит только «сплотить» (Г72)
            if (o.Kind == OrderKind.Rally) return;
            if (InDuel(m)) return;   // Г108: во время поединка отряд стоит, приказов не слушает
            if (o.Shape != null && MenMode) SetShape(m, o.Shape);   // Г136: перестроение на ходу — места занимаются сразу, с приказа, а не у точки
            aimed.Remove(m);
            if (o.Kind == OrderKind.Move || o.Kind == OrderKind.Retreat || o.Kind == OrderKind.Attack && !Shooter(m)) m.Garrisoned = false;   // Г104: уходит со стены
            if (o.Kind == OrderKind.Retreat)
            {
                // Г81: пятится лицом туда же, куда смотрел; точки нет — прямо назад на полнормы
                if (double.IsNaN(o.X) || double.IsNaN(o.Y)) (o.X, o.Y) = RetreatPoint(m);
                o.Facing = m.P.Facing;
                MoveSim.Give(m, o, Geo, R);
                return;
            }
            if (o.Kind == OrderKind.Hold) { m.Order = o; m.Track = null; m.Done = true; m.Vs = 0; return; }
            if (o.Kind == OrderKind.Attack)
            {
                if (o.Charge && !Units.IsCav(m.P.U)) o.Charge = false;   // Алекс 10.10.2026: натиск — только конница (арбалетчики в игре шли «с натиском»; бой его и так не считал, но в приказе и журнале он оставался)
                var t = ById(o.TargetId);
                if (t != null)
                {
                    m.AmbushFrom = HiddenFrom(FactionOf(t), m) ? Clock : double.NaN;   // Г107: атака из невидимости — засада, если ударит в срок
                    if (Shooter(m)) AimShoot(m, o, t); else Aim(m, o, t);
                }
                return;
            }
            MoveSim.Give(m, o, Geo, R);
        }
        // идти на цель: в её центр, лицом к ней; у её строя остановят тела (Г58). Г120: издали с фронта или с тыла — сперва в точку
        // разворота перед её строем (DeployM), оттуда — в сшибку всем фронтом
        void Aim(Mover m, MoveOrder o, Mover t)
        {
            o.ViaX = o.ViaY = double.NaN; o.Deploy = false;
            var dp = !m.InMelee && FightOf(m, t) == null ? DeployPoint(m, t) : null;
            if (dp != null) { o.ViaX = dp.Value.x; o.ViaY = dp.Value.y; }
            o.X = t.P.X; o.Y = t.P.Y; o.Facing = MoveSim.HeadingOf(t.P.X - m.P.X, t.P.Y - m.P.Y);
            MoveSim.Give(m, o, Geo, R);
            o.Deploy = !double.IsNaN(o.ViaX);
            aimed[m] = (t.P.X, t.P.Y);
        }
        // Г120: точка разворота перед строем цели — на оси её центра, в DeployM от её строя с той стороны, откуда идём (фронт или тыл);
        // null — сбоку от её строя (удар во фланг колонной), уже ближе DeployMinM или разворот выключен
        (double x, double y)? DeployPoint(Mover m, Mover t)
        {
            var M = R.Move;
            if (M.DeployM <= 0 || Shooter(m) || m.Fleeing) return null;
            t.P.ToLocal(m.P.X, m.P.Y, out var lx, out var ly);
            if (Math.Abs(lx) > t.P.Fp.Front / 2) return null;   // сбоку — во фланг, как есть
            double gap = Gap(m, t);
            if (gap < M.DeployMinM) return null;
            double side = ly < 0 ? -1 : 1, d = t.P.Fp.Depth / 2 + m.P.Fp.Depth / 2 + Math.Min(M.DeployM, Math.Max(M.DeployMinM, gap - 1));
            t.P.ToWorld(0, side * d, out var px, out var py);
            px = Math.Max(1, Math.Min(Geo.W - 1, px)); py = Math.Max(1, Math.Min(Geo.H - 1, py));
            // Г138: атакующий уже ближе DeployM — точка разворота оказывалась у него под ногами (в gap − 1 от строя цели, то есть в шаге
            // впереди), а чуть в стороне от оси цели — сбоку от него: первый отрезок пути смотрел куда попало, и линия перед самой сшибкой
            // отворачивала от врага (учебное поле: «Пехота Дарлтонов» 139° → 99° при враге на 127°). Точка ближе DeployViaMinM или дальше
            // DeployViaMaxDeg в сторону от прямой на цель — не нужна: прямо на цель
            if (M.DeployViaMinM > 0 && !t.Garrisoned)   // цель на стене (Г104): её центр за стеной, идти можно только в точку перед ней
            {
                double vx = px - m.P.X, vy = py - m.P.Y;
                if (JsMath.Hypot(vx, vy) < M.DeployViaMinM) return null;
                if (Math.Abs(MoveSim.AngleDiff(MoveSim.HeadingOf(vx, vy), MoveSim.HeadingOf(t.P.X - m.P.X, t.P.Y - m.P.Y))) > M.DeployViaMaxDeg) return null;
            }
            return (px, py);
        }
        // Логика целей (Алекс 13.10.2026, разбор «ход 5»: цель разбита — десять отрядов конницы «дошли» и стояли рядом с живыми врагами):
        // цели больше нет на поле — ближайший видимый не бегущий враг ближе Ai.RetargetM (край до края) — атаковать его; нет такого —
        // стоять, развернувшись к ближайшему врагу. Черновик до ГМа
        void Retarget(Mover m, Mover old)
        {
            int f = FactionOf(m); Mover best = null, near = null; double bg = R.Ai.RetargetM, nd = double.MaxValue;
            foreach (var e in Movers)
            {
                if (e == m || !OnField(e) || !Alive(e) || !Enemies(m.P.U, e.P.U) || !Sees(f, e)) continue;
                double g = Gap(m, e);
                if (g < nd) { nd = g; near = e; }
                if (!e.Fleeing && g < bg) { bg = g; best = e; }
            }
            string was = old != null ? $"«{old.P.U.Name}»" : "цели";
            string at = At(turnStart + StepTime);
            if (best != null)
            {
                Order(m, new MoveOrder { Kind = OrderKind.Attack, TargetId = best.P.U.Id });
                events.Add($"{at} с · «{m.P.U.Name}»: {was} больше нет — атакует ближайшего «{best.P.U.Name}» ({Js.Num(Js.Round(bg))} м)");
                return;
            }
            Order(m, new MoveOrder { Kind = OrderKind.Hold });
            if (near != null) MoveSim.TurnInPlace(m, new MoveOrder { X = m.P.X, Y = m.P.Y, Facing = MoveSim.HeadingOf(near.P.X - m.P.X, near.P.Y - m.P.Y) });
            events.Add($"{at} с · «{m.P.U.Name}»: {was} больше нет — врага ближе {Js.Num(R.Ai.RetargetM)} м нет, стоит{(near != null ? $" лицом к «{near.P.U.Name}»" : "")}");
        }
        // цель ушла дальше ReplanMoveM — путь заново (раз в ReplanSec); в схватке с ней — не дёргаемся
        void Replan(Mover m)
        {
            if (m.Order == null || m.Order.Kind != OrderKind.Attack || !Alive(m)) return;
            var t = ById(m.Order.TargetId);
            if (t == null || !OnField(t)) { Retarget(m, t); return; }   // бегущего — преследует
            if (Shooter(m)) { ReplanShoot(m, t); return; }
            var f = FightOf(m, t);
            if (f != null && f.Of(m).Engaged > 0 && !t.Fleeing) return;   // бегущего — догоняет (Г70)
            // Алекс 10.10.2026: цель сплотилась после бегства (или встала), а преследователь дошёл до точки прицела и стоял, не касаясь
            // её, — цель сдвинулась меньше ReplanMoveM, и прицел не обновлялся. Дошёл, стоит, цели не касается — прицел заново
            if (m.Done && !t.Fleeing && (f == null || f.Over || f.Of(m).Engaged <= 0) && Bodies.MinGap(m, t) > R.Map.MeleeGap) { Aim(m, m.Order, t); return; }
            if (aimed.TryGetValue(m, out var a) && JsMath.Hypot(a.x - t.P.X, a.y - t.P.Y) < ReplanMoveM) return;
            Aim(m, m.Order, t);
        }

        // ── ход ──
        // Целиком (тесты, полигон) или по шагам (игра, Г43: ход считается во время показа): BeginTurn — Step, пока
        // не вернёт false, — EndTurn. StepTime — секунды хода, отсчитанные к этому шагу
        public List<string> Turn(Action<double> frame = null)
        {
            BeginTurn();
            while (Step(frame)) { }
            return EndTurn();
        }
        int stepK = -1, stepsInTurn;
        double turnStart;
        List<Volley> shotThisTurn = new List<Volley>();
        public bool TurnRunning => stepK >= 0 && stepK < stepsInTurn;
        public double StepTime => Math.Max(0, stepK) * R.Move.Dt;
        public void BeginTurn()
        {
            started = true;
            if (!bodyKFixed) FixBodyK();
            stepsInTurn = MoveSim.StepsPerTurn(R);
            turnStart = Clock;
            MoveSim.BeginTurn(Movers);
            Details.Clear(); events.RemoveRange(0, Math.Min(eventsReported, events.Count)); eventsReported = 0;
            foreach (var f in Fights) { f.LossA = f.LossB = 0; f.Notes.Clear(); }
            foreach (var v in Volleys) { v.LossA = v.LossB = v.Friendly = 0; v.Arrows = 0; }
            Shots = new ShotStats();
            shotThisTurn = new List<Volley>();
            foreach (var m in Movers) chargesLeft[m] = (int)Units.AttackLimit(m.P.U, R);   // Г29: 1 натиск за ход, 2 при дисциплине
            if (MenMode) foreach (var m in Movers) if (OnField(m) && !m.Fleeing) PickCommander(m);   // Г121: полководец и свита — состав раз в ход 80+
            stepK = 0;
        }
        // Г138: «к бою» — видимый враг ближе Move.HurryWheelNearM, а отряд ещё не бьётся: поворот быстрый (MoveSim.WheelRate)
        void HurryCheck()
        {
            var M = R.Move;
            foreach (var m in Movers)
            {
                // уже «к бою» — держится, пока враг не дальше ещё на полфронта: сам поворот линии отодвигает её край от врага
                double near = M.HurryWheelNearM + (m.Hurry ? m.P.Fp.Front / 2 : 0);
                m.Hurry = false;
                if (!M.HurryWheel || !MenMode || !OnField(m) || m.Fleeing || m.InMelee) continue;
                if ((BattleMap.IsHorse(m.P.U) ? M.HurryWheelHorseMps : M.HurryWheelFootMps) <= 0) continue;   // 0 — этому роду быстрый поворот выключен
                int f = FactionOf(m); double reach = near + m.P.Fp.Front / 2 + m.P.Fp.Depth / 2;
                foreach (var e in Movers)
                {
                    if (e == m || !OnField(e) || e.Fleeing || !Enemies(m.P.U, e.P.U)) continue;
                    if (JsMath.Hypot(e.P.X - m.P.X, e.P.Y - m.P.Y) > reach + e.P.Fp.Front / 2 + e.P.Fp.Depth / 2) continue;
                    if (Sees(f, e) && Gap(m, e) <= near) { m.Hurry = true; break; }
                }
            }
        }
        // Один шаг Dt; false — ход кончился (шагов больше нет)
        public bool Step(Action<double> frame = null)
        {
            if (stepK < 0 || stepK >= stepsInTurn) return false;
            var M = R.Move; double dt = M.Dt; int k = stepK;
            int contactEvery = Math.Max(1, (int)Math.Round(ContactEverySec / dt)), replanEvery = Math.Max(1, (int)Math.Round(ReplanSec / dt));
            double t = turnStart + k * dt;
            if (k % replanEvery == 0) foreach (var m in Movers) Replan(m);
            if (k % Math.Max(1, (int)Math.Round(R.Fog.EverySec / dt)) == 0) UpdateFog(t);   // Г107
            var before = Movers.Select(m => (m.P.X, m.P.Y, m.WheelSec, m.Held && m.LastBlockerEnemy)).ToList();
            foreach (var m in Movers) { m.PairGap = Soldiers.PairGapOf(m.P.U, R); m.AliveMen = (int)Math.Max(0, Js.Round(m.P.U.Soldiers)); m.Now = t; m.ChargeReady = MenMode && ChargeReadyOf(m); m.FightsHorse = false; }
            foreach (var f in Fights) if (!f.Over) { if (BattleMap.IsHorse(f.B.P.U)) f.A.FightsHorse = true; if (BattleMap.IsHorse(f.A.P.U)) f.B.FightsHorse = true; }   // Г90: натиск телами
            long pb = Prof.Now();
            DuelStep(t, dt);   // Г108: поединки — круги в препятствия бойцов, раунды
            MoveSim.Step(Movers, Geo, R, k);
            Prof.Add(0, ref pb);
            for (int i = 0; i < Movers.Count; i++) RunUp(Movers[i], before[i]);
            if (MenMode && R.Command.On && k % contactEvery == 0)
                foreach (var m in Movers)
                {
                    if (!OnField(m) || m.Fleeing) continue;
                    // Г136: строй сменился (колонна, разворот, форма) — командир и свита идут на свои места по новому строю
                    // (перепроверка — каждые полсекунды: колонны на ходу доезжают до новых мест не сразу, ближайшее к точке место меняется)
                    // свита пересаживается целиком раз в 10 с (и при каждой пересадке командира)
                    if (m.CommanderMan != null) SeatCommander(m, k % (contactEvery * 20) == 0);
                    // перестроение на ходу: пока заметная доля бойцов далеко от своих мест — отряд в беспорядке (Г111 п.2)
                    if (m.Reshaping)
                    {
                        if (m.AwayN > R.Command.ReshapeShare * Math.Max(1, m.Men.Count)) m.DisorderUntil = Math.Max(m.DisorderUntil, m.Steps + contactEvery + 1);
                        else if (m.Steps > m.ReshapeFrom + contactEvery) m.Reshaping = false;
                    }
                    else m.ReshapeFrom = m.Steps;
                }
            foreach (var m in Movers) if (m.Fleeing) EdgeCheck(m, t + dt);
            if (k % contactEvery == 0) HurryCheck();
            if (k % contactEvery == 0) FollowStep();
            if (k % contactEvery == 0) QueueStep();
            if (k % contactEvery == 0 && R.Ai.SweepDead) SweepDead();
            if (k % contactEvery == 0) { Contacts(t); Prof.Add(1, ref pb); Envelop(); TryRally(t); foreach (var m in Movers) if (m.Fleeing) OwnFleeCourses(m); }
            Prof.Add(2, ref pb);
            Strike(t, dt);
            if (MenMode) MenSwings(t, dt);   // Б2: павшие — от ударов бойцов
            Prof.Add(3, ref pb);
            Shoot(t, dt);
            Prof.Add(4, ref pb);
            foreach (var v in Volleys) if (!shotThisTurn.Contains(v)) shotThisTurn.Add(v);
            if ((k + 1) % contactEvery == 0) foreach (var m in Movers) Relayout(m);
            HorsesStep(t, dt);   // Г138: кони без всадников
            Prof.Add(5, ref pb);
            stepK = k + 1;
            frame?.Invoke(stepK * dt);
            return stepK < stepsInTurn;
        }
        bool flushDebt;
        public List<string> EndTurn()
        {
            var M = R.Move;
            while (Step()) { }   // недосчитанные шаги — досчитать (ход всегда целиком)
            if (MenMode && R.Men.Pairs) { flushDebt = true; foreach (var m in Movers) Relayout(m); flushDebt = false; }   // Г138: к концу хода долг стола отдан весь — счёт и бойцы сходятся
            stepK = -1;
            EndOfTurnTable(turnStart + M.TurnSec);
            Clock = turnStart + M.TurnSec;
            var L = MoveSim.EndTurn(Movers, R);
            foreach (var f in Fights)
            {
                if (f.LossA == 0 && f.LossB == 0 && f.Notes.Count == 0) continue;
                string since = f.T0 >= turnStart ? $" (с {Js.Num(Js.R1(f.T0 - turnStart))} с)" : "";
                var parts = new List<string> { $"«{f.A.P.U.Name}» −{Js.Num(Js.Round(f.LossA))}", $"«{f.B.P.U.Name}» −{Js.Num(Js.Round(f.LossB))}" };
                parts.AddRange(f.Notes);
                L.Add($"Схватка «{f.A.P.U.Name}» и «{f.B.P.U.Name}»{since}: {string.Join("; ", parts)}");
            }
            foreach (var v in shotThisTurn)
            {
                if (v.Arrows == 0 && v.LossA == 0 && v.LossB == 0) continue;
                var parts = new List<string> { $"стрел {v.Arrows}", $"«{v.B.P.U.Name}» −{Js.Num(v.LossB)}" };
                if (v.LossA > 0) parts.Add($"ответом «{v.A.P.U.Name}» −{Js.Num(v.LossA)}");
                if (v.Friendly > 0) parts.Add($"по своим −{Js.Num(v.Friendly)}");
                L.Add($"Стрельба «{v.A.P.U.Name}» по «{v.B.P.U.Name}»: {string.Join("; ", parts)}");
            }
            L.AddRange(events); eventsReported = events.Count;
            foreach (var m in Movers)
                if (m.Fleeing && OnField(m)) L.Add($"«{m.P.U.Name}» бежит: прошёл {Js.Num(Js.R1(m.Moved))} м{(m.RallyPending ? ", ждёт, чтобы сплотиться (враг ближе " + Js.Num(R.Rally.FreeM) + " м)" : "")}");
            Fights.RemoveAll(f => f.Over);
            return L;
        }

        // Разбег для натиска (К29): метры по прямой по чистому (без леса, болота, брода, непроходимого).
        // Сбрасывается на повороте колесом и когда встал сам; упёрся во врага — разбег замер (им и бьёт).
        void RunUp(Mover m, (double x, double y, double wheel, bool enemyHeld) before)
        {
            var u = m.P.U;
            double d = JsMath.Hypot(m.P.X - before.x, m.P.Y - before.y);
            if (before.enemyHeld || m.Held && m.LastBlockerEnemy) return;
            if (d <= 1e-9 || m.WheelSec > before.wheel || !ChargeGround(m.P.X, m.P.Y)) { u.RunUpM = 0; return; }
            u.RunUpM += d;
        }
        Rules.TerrainR GroundOf(double x, double y)
        {
            var map = Geo?.Map;
            if (map == null) return null;
            var c = Terrain.CellAt(map, x / Geo.W, y / Geo.H);
            return c.T != 0 && Terrain.ById.TryGetValue(c.T, out var t) && R.Map.Terrain.TryGetValue(t.Key, out var tr) ? tr : null;
        }
        bool ChargeGround(double x, double y) { var tr = GroundOf(x, y); return tr == null || !tr.NoCharge && tr.Move != null; }
        int LevelOf(Mover m) => Geo?.Map == null ? 0 : Terrain.CellAt(Geo.Map, m.P.X / Geo.W, m.P.Y / Geo.H).Z;
        // режим боя — по местности под тем, по кому бьют (К24)
        string ModeAt(Mover def) => GroundOf(def.P.X, def.P.Y)?.Mode == "rough" ? Modes.MeleeRough : Modes.MeleeForm;

        // ── касание (Г27): колонна бьёт, если хоть одна её фигурка не дальше MeleeGap от фигурки врага ──
        readonly Dictionary<Mover, (List<int> figs, Mover foe)> frontFigs = new Dictionary<Mover, (List<int> figs, Mover foe)>();
        // Касания этого полушага: x → y, по фигуркам x; и чья колонна кому досталась (Г69)
        readonly Dictionary<(Mover x, Mover y), (int ky, double d)[]> touches = new Dictionary<(Mover x, Mover y), (int ky, double d)[]>();
        readonly Dictionary<Mover, Dictionary<int, (Mover foe, double d)>> colFoe = new Dictionary<Mover, Dictionary<int, (Mover foe, double d)>>();
        Fight.Side SideOf(Mover x, Mover y)
        {
            if (!touches.TryGetValue((x, y), out var touch)) return new Fight.Side();
            var mine = colFoe.TryGetValue(x, out var cf) ? cf : new Dictionary<int, (Mover foe, double d)>();
            var touching = new List<int>();
            for (int k = 0; k < touch.Length; k++) if (touch[k].ky >= 0) touching.Add(k);
            if (touching.Count > 0) frontFigs[x] = (touching, y);
            double total = 0;
            var colMen = new Dictionary<int, double>();
            var colSector = new Dictionary<int, (double d, string s)>();
            // Б2: доли сектора колонны — по её касающимся бойцам (сколько стоят перед строем врага, сбоку, сзади)
            var colCount = new Dictionary<int, (double front, double flank, double rear)>();
            menSec.TryGetValue((x, y), out var msec);
            for (int k = 0; k < x.P.Figs.Count; k++)
            {
                var f = x.P.Figs[k];
                total += f.Men;
                colMen[f.File] = (colMen.TryGetValue(f.File, out var c) ? c : 0) + f.Men;
                if (touch[k].ky < 0) continue;
                if (!mine.TryGetValue(f.File, out var own) || own.foe != y) continue;   // колонна бьёт ближайшего врага (Г69)
                if (msec != null && k < msec.Length)
                {
                    var was = colCount.TryGetValue(f.File, out var cc) ? cc : (0, 0, 0);
                    colCount[f.File] = (was.front + msec[k].front, was.flank + msec[k].flank, was.rear + msec[k].rear);
                    continue;
                }
                // сектор — по тому, где фигурка стоит относительно строя врага: прямо перед ним — фронт, прямо за — тыл
                y.P.ToLocal(x.Figs[k].X, x.Figs[k].Y, out var lx, out var ly);
                double ex = Math.Abs(lx) - y.P.Fp.Front / 2;
                string sec = ex <= 0 ? (ly < 0 ? "front" : "rear") : "flank";
                if (!colSector.TryGetValue(f.File, out var cs) || touch[k].d < cs.d) colSector[f.File] = (touch[k].d, sec);
            }
            double eng = 0, front = 0, flank = 0, rear = 0;
            foreach (var kv in colCount)
            {
                double men = colMen[kv.Key], all = kv.Value.front + kv.Value.flank + kv.Value.rear;
                if (all <= 0) continue;
                eng += men;
                front += men * kv.Value.front / all; flank += men * kv.Value.flank / all; rear += men * kv.Value.rear / all;
            }
            foreach (var kv in colSector)
            {
                double men = colMen[kv.Key];
                eng += men;
                if (kv.Value.s == "front") front += men; else if (kv.Value.s == "flank") flank += men; else rear += men;
            }
            return eng <= 0 || total <= 0 ? new Fight.Side()
                : new Fight.Side { Engaged = eng / total, Front = front / eng, Flank = flank / eng, Rear = rear / eng };
        }

        void Contacts(double t)
        {
            frontFigs.Clear(); touches.Clear(); colFoe.Clear();
            foreach (var m in Movers) foreach (var s in m.Figs) s.Fighting = false;
            // 1) касания фигурок у всех пар врагов поблизости; при бойцах-телах — касания бойцов (Б2)
            if (MenMode) { MenTouches(); GateStrikes(t, R.Move.Dt); }
            else for (int i = 0; i < Movers.Count; i++)
                for (int j = i + 1; j < Movers.Count; j++)
                {
                    Mover x = Movers[i], y = Movers[j];
                    if (!(OnField(x) && OnField(y) && (Alive(x) || Alive(y)) && Enemies(x.P.U, y.P.U)) || InDuel(x, y)) continue;
                    double reach = (JsMath.Hypot(x.P.Fp.Front, x.P.Fp.Depth) + JsMath.Hypot(y.P.Fp.Front, y.P.Fp.Depth)) / 2 + R.Map.MeleeGap + 10 + WrapReach(x) + WrapReach(y);
                    if (JsMath.Hypot(x.P.X - y.P.X, x.P.Y - y.P.Y) > reach) continue;
                    touches[(x, y)] = Bodies.Touch(x, y, R.Map.MeleeGap);
                    touches[(y, x)] = Bodies.Touch(y, x, R.Map.MeleeGap);
                }
            // 2) колонна — тому врагу, которого касается ближе всех (Г69): сила отряда делится, а не растёт
            foreach (var kv in touches)
            {
                var (x, y) = kv.Key;
                if (Alive(x))
                    for (int k = 0; k < kv.Value.Length && k < x.Figs.Count; k++)
                    {
                        int ky = kv.Value[k].ky;
                        if (ky < 0 || ky >= y.Figs.Count) continue;
                        var s = x.Figs[k]; var q = y.Figs[ky];
                        double dx = q.X - s.X, dy = q.Y - s.Y, d = JsMath.Hypot(dx, dy);
                        if (d < 1e-9) continue;
                        s.Fighting = true; s.FightX = dx / d; s.FightY = dy / d; s.FoeX = q.X; s.FoeY = q.Y; s.FoeId = y.P.U.Id; s.FightT = t;   // для выпадов передних бойцов (Г78)
                    }
                if (!colFoe.TryGetValue(x, out var cf)) colFoe[x] = cf = new Dictionary<int, (Mover foe, double d)>();
                for (int k = 0; k < kv.Value.Length; k++)
                {
                    if (kv.Value[k].ky < 0) continue;
                    int file = x.P.Figs[k].File;
                    if (!cf.TryGetValue(file, out var o) || kv.Value[k].d < o.d) cf[file] = (y, kv.Value[k].d);
                }
            }
            // 3) схватки пар
            for (int i = 0; i < Movers.Count; i++)
                for (int j = i + 1; j < Movers.Count; j++)
                {
                    Mover x = Movers[i], y = Movers[j];
                    var f = FightOf(x, y);
                    bool can = OnField(x) && OnField(y) && (Alive(x) || Alive(y)) && Enemies(x.P.U, y.P.U);
                    var sx = can ? SideOf(x, y) : new Fight.Side();
                    var sy = can ? SideOf(y, x) : new Fight.Side();
                    bool touch = sx.Engaged > 0 || sy.Engaged > 0;
                    if (touch)
                    {
                        if (f == null) Start(x, y, sx, sy, t);
                        else { if (f.A == x) { f.SA = sx; f.SB = sy; } else { f.SA = sy; f.SB = sx; } f.LastTouch = t; f.Touching = true; x.LastActT = t; y.LastActT = t; }
                    }
                    else if (f != null)
                    {
                        // касание пропало: удары не текут, но как касались — помним (ответ на удар не теряется
                        // из-за того, что фигурки на миг разошлись); разошлись надолго — схватка кончилась
                        f.Touching = false;
                        if (!can || t - f.LastTouch > FightEndSec) End(f);
                    }
                }
        }

        // Схватка началась (Г44): начинает атакующий; атакуют оба или никто — выше дисциплина, поровну — бросок
        void Start(Mover x, Mover y, Fight.Side sx, Fight.Side sy, double t)
        {
            bool ax = Attacking(x), ay = Attacking(y);
            Mover A = ax != ay ? (ax ? x : y)
                    : x.P.U.Discipline != y.P.U.Discipline ? (x.P.U.Discipline > y.P.U.Discipline ? x : y)
                    : (Ctx.Rng() < 0.5 ? x : y);
            Mover B = A == x ? y : x;
            Ambush(x, y, t, "ударил"); Ambush(y, x, t, "ударил");   // Г107: кто из них был невидим для другого — тот из засады
            x.LastActT = t; y.LastActT = t;
            var f = new Fight { A = A, B = B, T0 = t, LastTouch = t, Touching = true, SA = A == x ? sx : sy, SB = A == x ? sy : sx };
            // натиск (Г29, К29)
            bool burst = false;
            if (A.Order != null && A.Order.Charge && Units.IsCav(A.P.U))
            {
                string why = null;
                var gB = GroundOf(B.P.X, B.P.Y);
                if (chargesLeft.TryGetValue(A, out var left) && left <= 0) why = "натиск в этом ходу уже был";
                else if (BattleMap.RunUpBlock(A.P.U, R) is string run) why = run;
                else if (gB != null && gB.NoCharge) why = "под целью местность без натиска";
                else if (Units.IsPike(B.P.U) && f.SA.Front > 0) why = "пики во фронт гасят натиск";
                if (why == null) { burst = true; chargesLeft[A] = left - 1; f.Notes.Add($"натиск «{A.P.U.Name}»"); }
                else f.Notes.Add($"«{A.P.U.Name}» без натиска: {why}");
            }
            if (burst) f.Wins.Add(new Fight.Win { Att = A, Def = B, Charge = true, T0 = t, T1 = t + BurstSec });
            Schedule(f, burst ? t + BurstSec : t, burst ? 1 : 0, R.Move.TurnSec - (burst ? BurstSec : 0));
            Fights.Add(f);
        }

        // Круг обменов (Г62): атаки A, потом атаки B, за len секунд; ответы — на круг, как за ход стола
        void Schedule(Fight f, double start, int burstUsed, double len)
        {
            var ex = new List<(Mover x, Mover y)>();
            int atkA = (int)Units.AttackLimit(f.A.P.U, R) - burstUsed, atkB = (int)Units.AttackLimit(f.B.P.U, R);
            for (int i = 0; i < atkA; i++) ex.Add((f.A, f.B));
            for (int i = 0; i < atkB; i++) ex.Add((f.B, f.A));
            double w = len / Math.Max(1, ex.Count);
            for (int j = 0; j < ex.Count; j++) f.Wins.Add(new Fight.Win { Att = ex[j].x, Def = ex[j].y, T0 = start + j * w, T1 = start + (j + 1) * w });
            f.CycleEnd = start + len;
            Budget(f.A, start); Budget(f.B, start);
        }
        // Ответные удары — общий запас отряда на все его схватки и перестрелки за круг в 15 с (Г69), как за ход стола
        readonly Dictionary<Mover, (int left, double since)> counters = new Dictionary<Mover, (int left, double since)>();
        internal void Budget(Mover m, double t)
        {
            if (!counters.TryGetValue(m, out var c) || t - c.since >= R.Move.TurnSec - 1e-6) counters[m] = ((int)Units.CounterLimit(m.P.U, R), t);
        }
        internal bool TakeCounter(Mover m)
        {
            if (!counters.TryGetValue(m, out var c) || c.left <= 0) return false;
            counters[m] = (c.left - 1, c.since);
            return true;
        }

        void End(Fight f)
        {
            f.Over = true;
            foreach (var w in f.Wins) if (w.Open && !w.Closed) Close(f, w, Clock);
        }

        // ── удары: урон течёт каждый шаг, в конце окна — потери и БД, как после удара за столом ──
        void Strike(double t, double dt)
        {
            double t1 = t + dt;
            foreach (var f in Fights)
            {
                if (f.Over) continue;
                // круг кончился, а схватка идёт — следующий круг (Г62: бой идёт без перерыва)
                if (t1 > f.CycleEnd + 1e-9 && t - f.LastTouch <= FightEndSec) Schedule(f, f.CycleEnd, 0, R.Move.TurnSec);
                // открываем окна; на удар во фронт — ответ (удар во фланг и тыл глушит ответ, Г17)
                foreach (var w in f.Wins.ToList())
                {
                    if (w.Open || w.Skipped || w.T0 >= t1 - 1e-9) continue;
                    if (w.Att.P.U.Status != "active" || w.Def.P.U.Status == "destroyed" || w.Def.P.U.Soldiers <= 0) { w.Skipped = true; continue; }
                    if (w.Counter && w.Att.P.U.Morale < R.Morale.ShakenBelow) { w.Skipped = true; continue; }   // дрогнувший не отвечает
                    w.Open = true; w.Att.P.U.Acted = true;   // «походил» — для усталости в конце хода (стол)
                    w.U = MeleeSim.Fortune(w.Att.P.U, ModeAt(w.Def), Ctx);
                    w.N0 = w.Att.P.U.Soldiers;
                    if (!w.Counter && !w.Charge)
                    {
                        var sa = f.Of(w.Att);
                        if (w.Def.P.U.Status == "active" && f.Of(w.Def).Engaged > 0 && sa.Front > 0 && TakeCounter(w.Def))
                        {
                            bool pikeStop = Units.IsCav(w.Att.P.U) && Units.IsPike(w.Def.P.U);
                            var c = new Fight.Win
                            {
                                Att = w.Def, Def = w.Att, Counter = true, Factor = sa.Front, T0 = w.T0, T1 = w.T1,
                                Extra = pikeStop ? R.PikeCounterMult : 1, Open = true, N0 = w.Def.P.U.Soldiers,
                            };
                            c.U = MeleeSim.Fortune(c.Att.P.U, ModeAt(c.Def), Ctx);
                            f.Wins.Add(c);
                        }
                    }
                }
                // урон за шаг — от состояния на начало шага, обе стороны одновременно
                f.A.P.Level = LevelOf(f.A); f.B.P.Level = LevelOf(f.B);
                double toA = 0, toB = 0;
                var inc = new double[f.Wins.Count];
                for (int i = 0; i < f.Wins.Count; i++)
                {
                    var w = f.Wins[i];
                    if (!w.Open || w.Closed) continue;
                    double portion = Math.Max(0, Math.Min(w.T1, t1) - Math.Max(w.T0, t)) / (w.T1 - w.T0);
                    if (portion <= 0 || w.Att.P.U.Soldiers <= 0) continue;
                    var sa = f.Of(w.Att);
                    if (!f.Touching || sa.Engaged <= 0) continue;   // разошлись — не бьют
                    string mode = ModeAt(w.Def);
                    var CL = CalcLog && !w.Logged ? new List<string>() : null;   // журнал ГМа — расчёт окна на первом его шаге
                    CL?.Add($"«{w.Att.P.U.Name}» (бьёт):");
                    var At = Combat.Eff(w.Att.P.U, mode, CL, Ctx);
                    CL?.Add($"«{w.Def.P.U.Name}» (принимает):");
                    var Df = Combat.Eff(w.Def.P.U, mode, CL, Ctx);
                    var opts = new BattleRequest { Mode = mode, FatigueMode = "percent" };
                    var H = R.Map.Height;
                    StrikeMod mod = w.Att.P.Level > w.Def.P.Level ? new StrikeMod { Mult = H.DownhillMelee }
                                  : w.Att.P.Level < w.Def.P.Level ? new StrikeMod { Mult = H.UphillMelee } : null;
                    double roll = w.U * w.N0 * sa.Engaged, dmg = 0;
                    CL?.Add($"Бросок окна: удача {Js.Num(Math.Round(w.U, 2))} × бойцов в начале окна {Js.Num(Js.Round(w.N0))} × вступило {Js.Num(Js.Round(sa.Engaged * 100))} % = {Js.Num(Js.R1(roll))}");
                    if (w.Counter) { CL?.Add($"Ответ: доля фронтальных касаний {Js.Num(Js.Round(w.Factor * 100))} %{(w.Extra != 1 ? $", пики против конницы ×{Js.Num(w.Extra)}" : "")}"); dmg = Combat.StrikeDamage(w.Att.P.U, w.Def.P.U, At, Df, opts, CL, Ctx, false, w.Extra, "", "front", mod, roll * w.Factor); }
                    else
                    {
                        if (sa.Front > 0) { CL?.Add($"Фронт — доля {Js.Num(Js.Round(sa.Front * 100))} %:"); dmg += sa.Front * Combat.StrikeDamage(w.Att.P.U, w.Def.P.U, At, Df, opts, CL, Ctx, w.Charge, 1, "", "front", mod, roll); }
                        if (sa.Flank > 0) { CL?.Add($"Фланг — доля {Js.Num(Js.Round(sa.Flank * 100))} %:"); dmg += sa.Flank * Combat.StrikeDamage(w.Att.P.U, w.Def.P.U, At, Df, opts, CL, Ctx, w.Charge, 1, "", "flank", mod, roll); }
                        if (sa.Rear > 0) { CL?.Add($"Тыл — доля {Js.Num(Js.Round(sa.Rear * 100))} %:"); dmg += sa.Rear * Combat.StrikeDamage(w.Att.P.U, w.Def.P.U, At, Df, opts, CL, Ctx, w.Charge, 1, "", "rear", mod, roll); }
                    }
                    if (w.Def.Disordered) { dmg *= R.Move.DisorderDmgK; CL?.Add($"Строй «{w.Def.P.U.Name}» в беспорядке: ×{Js.Num(R.Move.DisorderDmgK)}"); }   // Г111 п.2: строй в беспорядке (свои прошли сквозь) — удар по нему опаснее (черновик ГМу)
                    if (R.Men.ShowLossK != 1) { dmg *= R.Men.ShowLossK; CL?.Add($"Потери замедлены для показа: ×{Js.Num(R.Men.ShowLossK)}"); }   // полигон анимаций (В21): в игре и тестах — 1
                    if (CL != null)
                    {
                        CL.Add($"Урон окна: {Js.Num(Js.R1(Math.Max(0, dmg)))} — раскладывается по шагам окна ({Js.Num(Js.R1(w.T0 - Clock))}…{Js.Num(Js.R1(w.T1 - Clock))} с) по мере касания");
                        Calc($"⚔ «{w.Att.P.U.Name}» → «{w.Def.P.U.Name}», {Js.Num(Js.R1(t - Clock))} с{(w.Charge ? ", натиск" : w.Counter ? ", ответ" : "")}, {mode}", CL);
                        w.Logged = true;
                    }
                    w.Steps++;
                    inc[i] = Math.Max(0, dmg) * portion;
                    if (w.Def == f.A) toA += inc[i]; else toB += inc[i];
                }
                double kA = toA > f.A.P.U.Soldiers && toA > 0 ? f.A.P.U.Soldiers / toA : 1;
                double kB = toB > f.B.P.U.Soldiers && toB > 0 ? f.B.P.U.Soldiers / toB : 1;
                for (int i = 0; i < inc.Length; i++)
                {
                    if (inc[i] <= 0) continue;
                    var w = f.Wins[i];
                    double take = inc[i] * (w.Def == f.A ? kA : kB);
                    w.Acc += take; w.Def.P.U.Soldiers -= take;
                    if (w.Def == f.A) f.LossA += take; else f.LossB += take;
                }
                foreach (var w in f.Wins) if (w.Open && !w.Closed && w.T1 <= t1 + 1e-9) Close(f, w, t1);
                f.Wins.RemoveAll(w => w.Closed || w.Skipped);
            }
        }

        // Конец окна: округление до солдат, летальность и штраф БД — как после удара за столом
        void Close(Fight f, Fight.Win w, double t)
        {
            w.Closed = true;
            var def = w.Def.P.U;
            double before = def.Soldiers + w.Acc;
            double cas = Math.Min(Js.Round(w.Acc), Math.Floor(before + 1e-9));
            var clone = def.Clone(); clone.Soldiers = before;
            var CL = CalcLog ? new List<string>() : null;
            var res = Combat.Casualties(clone, cas, CL, Ctx);
            var patch = Combat.CasualtyPatch(clone, res, CL ?? new List<string>(), Ctx, out _);
            patch.ApplyTo(def);
            if (CL != null) Calc($"итог окна «{w.Att.P.U.Name}» → «{def.Name}»{(w.Charge ? " (натиск)" : w.Counter ? " (ответ)" : "")}, {Js.Num(Js.R1(t - Clock))} с: шагов {w.Steps}, урон Σ = {Js.Num(Js.R1(w.Acc))} → потери {Js.Num(cas)}", CL);
            double whole = Math.Round(def.Soldiers);
            if (Math.Abs(def.Soldiers - whole) < 1e-6) def.Soldiers = whole;
            Details.Add($"{Js.Num(Js.R1(t - (Clock)))} с · {w.Att.P.U.Name} → {def.Name}{(w.Charge ? " (натиск)" : w.Counter ? " (ответ)" : "")}: −{Js.Num(cas)}");
            if (cas > 0) AfterLoss(w.Def, t);
        }

        // ── БД и бегство в ходу (БД4, Г70–Г74) — ЧЕРНОВИК ДО ГМа ──
        string At(double t) => Js.Num(Js.R1(t - Clock));
        // Г74: после каждого удара с потерями — проверки, как подсказывает журнал стола: БД ≤ 40 — проверка БД
        // (провал роняет БД до нуля); БД на нуле — проверка на побег («стоять насмерть» гасит первый бросок)
        internal void AfterLoss(Mover m, double t)
        {
            var u = m.P.U;
            if (u.Soldiers <= 0) { m.Fleeing = false; m.RallyPending = false; return; }
            if (!MoraleChecks || u.Status != "active" || u.Soldiers <= 0 || m.Gone) return;
            if (u.Morale > 0 && u.Morale <= R.Morale.CheckAt) Check(t, MoraleRules.MoraleCheck(u, Ctx), u);
            if (u.Morale > 0 || u.Status != "active") return;
            Check(t, MoraleRules.FleeCheck(u, Ctx), u);
            if (u.Status == "fled") { Flee(m, t, "провалил проверку на побег"); PanicFrom(m, t); }
        }
        void Check(double t, ActionResult r, Unit u)
        {
            r.Patch.ApplyTo(u);
            events.Add($"{At(t)} с · {r.Title}: {string.Join("; ", r.Lines.Where(l => !l.Contains("требуется")))}");
            Calc($"🎲 {At(t)} с · {r.Title}", r.Lines);
        }

        // Г70, Г71: побежал — толпой прочь от врага (от тех, кто ближе FleeLookM: чем ближе, тем сильнее; никого —
        // назад от своего фронта) к краю карты, на норме; строй рассыпается, приказов не слушает, свои пропускают
        void Flee(Mover m, double t, string why)
        {
            if (m.Fleeing || m.Gone) return;
            var u = m.P.U; u.Status = "fled";
            double vx = 0, vy = 0;
            foreach (var e in Movers)
            {
                if (e == m || !OnField(e) || !Enemies(u, e.P.U)) continue;
                double dx = m.P.X - e.P.X, dy = m.P.Y - e.P.Y, d = JsMath.Hypot(dx, dy);
                if (d > R.Move.FleeLookM || d < 1e-9) continue;
                double w = 1 / Math.Max(d, 10);
                vx += dx / d * w; vy += dy / d * w;
            }
            double head = JsMath.Hypot(vx, vy) > 1e-12 ? MoveSim.HeadingOf(vx, vy) : MoveSim.Norm(m.P.Facing + 180);
            double hx = Math.Sin(head * Math.PI / 180), hy = -Math.Cos(head * Math.PI / 180), inset = 1, run = 1e9;
            if (hx > 1e-9) run = Math.Min(run, (Geo.W - inset - m.P.X) / hx); else if (hx < -1e-9) run = Math.Min(run, (inset - m.P.X) / hx);
            if (hy > 1e-9) run = Math.Min(run, (Geo.H - inset - m.P.Y) / hy); else if (hy < -1e-9) run = Math.Min(run, (inset - m.P.Y) / hy);
            run = Math.Max(0, run);
            m.FleeX = Math.Max(inset, Math.Min(Geo.W - inset, m.P.X + hx * run));
            m.FleeY = Math.Max(inset, Math.Min(Geo.H - inset, m.P.Y + hy * run));
            m.FleeHeading = head; m.Fleeing = true; m.FleeSince = t; m.RallyPending = false; m.Rallied = false;
            m.Order = null; m.Track = null; m.Done = false; m.Held = false; m.HoldLeft = 0; m.Vs = 0; aimed.Remove(m);
            m.Field = FleeField(m);
            foreach (var s in m.Figs)
            {
                if (!s.Turned) { s.Turned = true; s.Axis = m.P.Facing; }
                s.Wrap = false; s.WFoe = null; s.Returning = false; s.FleeH = double.NaN;
            }
            m.P.Facing = head;
            OwnFleeCourses(m);
            events.Add($"{At(t)} с · 🏃 «{u.Name}» бежит ({why}) — толпой прочь от врага, к краю карты");
        }

        // Г127 (отзыв Алекса 13.10.2026: «бегущие упираются в склон или холм и остаются»): край по курсу бегства может быть в
        // непроходимом (скалы, вода) или за ним, недостижимо — поле пути тогда пустое, и толпа бежала напрямик, пока не упрётся.
        // Цель — ближайшая к той точке клетка края, проходимая и достижимая (до FleeEdgeTries построек поля)
        FlowField FleeField(Mover m)
        {
            bool horse = BattleMap.IsHorse(m.P.U);
            var F = FlowField.Build(Geo, R, horse, m.FleeX, m.FleeY, 0, null, m.Pass);
            // цель поля — на краю карты (поле переносит цель из непроходимого в ближайшую проходимую клетку — та бывает у скал, а не у края)
            bool Ok(FlowField f)
            {
                if (f.Target < 0) return false;
                int tx = f.Target % f.W, ty = f.Target / f.W;
                if (tx > 0 && ty > 0 && tx < f.W - 1 && ty < f.H - 1) return false;
                int me = f.CellOf(m.P.X, m.P.Y); return me == f.Target || f.Next(me) >= 0;
            }
            if (Ok(F)) return F;
            // клетки края — по удалению от точки бегства
            var edge = new List<int>(); int W = F.W, H = F.H;
            for (int x = 0; x < W; x++) { edge.Add(x); edge.Add((H - 1) * W + x); }
            for (int y = 1; y < H - 1; y++) { edge.Add(y * W); edge.Add(y * W + W - 1); }
            int tries = 0; var failed = new List<(double x, double y)>();
            foreach (int c in edge.Where(F.Passable).OrderBy(c => { var p = F.CenterOf(c); return JsMath.Hypot(p.x - m.FleeX, p.y - m.FleeY); }))
            {
                var p = F.CenterOf(c);
                if (failed.Exists(q => JsMath.Hypot(q.x - p.x, q.y - p.y) < FleeEdgeStepM)) continue;   // рядом с неудачной — та же беда
                failed.Add(p);
                var G = FlowField.Build(Geo, R, horse, p.x, p.y, 0, null, m.Pass);
                if (Ok(G)) { m.FleeX = p.x; m.FleeY = p.y; return G; }
                if (++tries >= FleeEdgeTries) break;
            }
            return F;
        }
        const int FleeEdgeTries = 6; const double FleeEdgeStepM = 60;

        // Г73: каскадная паника — волна целиком в миг бегства, как за столом (Panic.Wave трекера): свои и союзники
        // в 150 м от края до края, первое кольцо — только кто видел; побежавший тянет соседей; каждый — раз за волну
        void PanicFrom(Mover src, double t)
        {
            var live = Movers.Where(m => m == src || OnField(m)).ToList();
            foreach (var m in live) { var u = m.P.U; u.OnMap = true; u.MapX = m.P.X / Geo.W * 100; u.MapY = m.P.Y / Geo.H * 100; u.Facing = m.P.Facing; }
            var r = Panic.Wave(live.Select(m => m.P.U).ToList(), src.P.U.Id, Geo, Ctx, PanicMoraleLoss);
            foreach (var p in r.Patches) { var m = ById(p.Id); if (m != null) p.Patch.ApplyTo(m.P.U); }
            if (r.Lines.Count > 0) events.Add($"{At(t)} с · 🏳 каскадная паника от «{src.P.U.Name}»: {string.Join("; ", r.Lines)}");
            foreach (int id in r.Fled) { var m = ById(id); if (m != null) Flee(m, t, $"паника — бежал «{src.P.U.Name}»"); }
        }

        // Г70: толпа дошла до края карты — отряд ушёл с поля боя (жив, но в этой битве его нет; вернуть — ГМ после боя)
        void EdgeCheck(Mover m, double t)
        {
            if (!m.Fleeing || m.Gone) return;
            double e = R.Move.FleeEdgeM; int left = 0;
            for (int k = m.Figs.Count - 1; k >= 0; k--)
            {
                var s = m.Figs[k];
                // у бойцов-тел колонна там, где её якорь: середина бойцов отстаёт от него на полколонны и края не достаёт
                double px = MenMode ? s.AX : s.X, py = MenMode ? s.AY : s.Y;
                // …или середина её бойцов уже у края (Г144: якорь вставал в 4 м от края у точки бегства, двое последних стояли на самом краю — отряд не уходил с поля)
                bool menOut = MenMode && s.MenN > 0 && (s.X < e || s.Y < e || s.X > Geo.W - e || s.Y > Geo.H - e);
                if (!(px < e || py < e || px > Geo.W - e || py > Geo.H - e) && !menOut) continue;
                m.LeftMen += (int)m.P.Figs[k].Men; m.LaidMen -= (int)m.P.Figs[k].Men; left++;
                m.Men.RemoveAll(x => x.Fig == s); m.MenVersion++;
                m.Figs.RemoveAt(k); m.P.Figs.RemoveAt(k);
            }
            if (m.Figs.Count > 0) return;
            if (left == 0) { m.Fleeing = false; m.RallyPending = false; return; }   // никто не ушёл за край — вымерли на бегу
            m.Gone = true; m.Fleeing = false; m.RallyPending = false; m.Field = null; m.Vs = 0;
            events.Add($"{At(t)} с · «{m.P.U.Name}» бежал с поля боя ({Js.Num(Js.Round(m.P.U.Soldiers))} бойцов)");
        }
        // Потери бегущей толпы: строй заново не собирается — падают фигурки, что ближе всех к врагу (их и рубят)
        void RelayoutCrowd(Mover m)
        {
            int n = (int)Math.Max(0, Js.Round(m.P.U.Soldiers)) - m.LeftMen;
            if (n >= m.LaidMen) return;
            int melee = Math.Max(0, m.LaidMen - n - m.ShotDown - m.StruckDown);
            m.ShotDown = 0; m.StruckDown = 0;
            if (melee > 0) MeleeDeaths(m, melee);
            m.LaidMen = n;
            int keep = n <= 0 ? 0 : (int)Math.Ceiling(n / MenPerFigure);
            // Б3: у бойцов-тел колонна вмещает не MenPerFigure, а сколько её раскладка (пехота — 8): иначе колонн остаётся мало,
            // бойцы убранных набиваются в оставшиеся, и хвост колонны тянется назад к врагу
            if (MenMode && n > 0 && m.P.Figs.Count > 0) keep = (int)Math.Ceiling(n / Math.Max(1, m.P.Figs.Average(f => f.Men)));
            var foes = Movers.Where(e => e != m && OnField(e) && Enemies(m.P.U, e.P.U)).ToList();
            double Danger(FigState s) => foes.Count == 0 ? 0 : -foes.Min(e => JsMath.Hypot(e.P.X - s.X, e.P.Y - s.Y));
            while (m.Figs.Count > keep)
            {
                int k = Enumerable.Range(0, m.Figs.Count).OrderByDescending(i => Danger(m.Figs[i])).ThenBy(i => m.Figs[i].Id).First();
                m.Fallen.Add((m.Figs[k].X, m.Figs[k].Y));
                m.Figs.RemoveAt(k); m.P.Figs.RemoveAt(k);
            }
            Soldiers.Assign(m, R);
        }

        // Окружённые (Г70): фигурка, которой общий путь толпы перекрывает враг (ближе FleeBlockM, в пределах
        // ±FleeBlockDeg от курса), обходит его сбоку — к тому краю вражеского строя, что ближе к ней (курс толпы ± 90°);
        // путь чист — снова в общем потоке. Раз в ContactEverySec
        void OwnFleeCourses(Mover m)
        {
            var M = R.Move;
            double hx = Math.Sin(m.FleeHeading * Math.PI / 180), hy = -Math.Cos(m.FleeHeading * Math.PI / 180);
            foreach (var s in m.Figs)
            {
                Mover by = null; double wd = double.MaxValue;
                foreach (var e in Movers)
                {
                    if (e == m || !OnField(e) || !Enemies(m.P.U, e.P.U)) continue;
                    if (JsMath.Hypot(e.P.X - s.X, e.P.Y - s.Y) > M.FleeBlockM + e.P.Fp.Front) continue;
                    foreach (var q in e.Figs)
                    {
                        double d = JsMath.Hypot(q.X - s.X, q.Y - s.Y);
                        if (d > M.FleeBlockM || d >= wd) continue;
                        if (Math.Abs(MoveSim.AngleDiff(m.FleeHeading, MoveSim.HeadingOf(q.X - s.X, q.Y - s.Y))) > M.FleeBlockDeg) continue;
                        wd = d; by = e;
                    }
                }
                if (by == null) { s.FleeH = double.NaN; continue; }
                if (!double.IsNaN(s.FleeH)) continue;   // уже обходит — в ту же сторону, не мечется
                double side = (s.X - by.P.X) * hy - (s.Y - by.P.Y) * hx;   // справа (+) или слева (−) от середины врага по ходу бегства
                s.FleeH = MoveSim.Norm(m.FleeHeading + (side >= 0 ? -M.FleeDodgeDeg : M.FleeDodgeDeg));
                if (!s.Turned) { s.Turned = true; s.Axis = m.P.Facing; }   // тело разворачивается к своему курсу постепенно
            }
        }

        // Г72: «сплотить» — бегущий с этим приказом, у которого врага нет ближе Rally.FreeM (от края до края), бросает
        // d100 ≤ дисциплина, один раз на приказ: успех — БД не ниже Rally.Morale, снова в строю лицом к ближайшему врагу
        // (как «воспрял духом» за столом); провал — бежит дальше. Враг рядом — приказ ждёт
        void TryRally(double t)
        {
            foreach (var m in Movers)
            {
                if (!m.Fleeing || m.Gone || !m.RallyPending || m.Figs.Count == 0) continue;
                Mover near = null; double gap = double.MaxValue, far = double.MaxValue;
                foreach (var e in Movers)
                {
                    if (e == m || !Alive(e) || !Enemies(m.P.U, e.P.U)) continue;
                    double g = Bodies.MinGap(m, e);
                    if (g < gap) gap = g;
                    double c = JsMath.Hypot(e.P.X - m.P.X, e.P.Y - m.P.Y);
                    if (c < far) { far = c; near = e; }
                }
                if (gap <= R.Rally.FreeM) continue;
                m.RallyPending = false;
                var u = m.P.U; double roll = Dice.Roll(Ctx.Rng, 100);
                if (roll > u.Discipline) { events.Add($"{At(t)} с · «{u.Name}» сплотить не вышло: d100 = {Js.Num(roll)} > {Js.Num(u.Discipline)} (дисциплина) — бежит дальше"); continue; }
                u.Status = "active"; u.Broken = false; u.BreakGrace = 0; u.Morale = Math.Max(u.Morale, R.Rally.Morale);
                m.Fleeing = false; m.Rallied = true;
                if (m.LeftMen > 0) { events.Add($"{At(t)} с · «{u.Name}»: {m.LeftMen} бойцов ушли за край карты — в этой битве их нет"); u.Soldiers -= m.LeftMen; m.LeftMen = 0; }
                m.LaidMen = -1; Relayout(m);
                Reform(m, near != null ? MoveSim.HeadingOf(near.P.X - m.P.X, near.P.Y - m.P.Y) : MoveSim.Norm(m.FleeHeading + 180));
                events.Add($"{At(t)} с · ✦ «{u.Name}» сплотили: d100 = {Js.Num(roll)} ≤ {Js.Num(u.Discipline)} — БД {Js.Num(u.Morale)}, снова в строю");
            }
        }
        // Сплотились: строй заново там, где основная толпа (отбившиеся своим курсом — подходят), лицом к face;
        // места — ближайшим фигуркам спереди назад
        void Reform(Mover m, double face)
        {
            var P = m.P;
            if (m.Cols != m.NominalCols && m.NominalCols > 0) MoveSim.SetCols(m, m.NominalCols);
            var main = m.Figs.Where(s => double.IsNaN(s.FleeH)).ToList();
            if (main.Count == 0) main = m.Figs;
            P.X = main.Average(s => s.X); P.Y = main.Average(s => s.Y);
            foreach (var s in m.Figs) s.FleeH = double.NaN;
            foreach (var s in m.Figs) if (!s.Turned) { s.Turned = true; s.Axis = P.Facing; }
            P.Facing = MoveSim.Norm(face);
            var free = Enumerable.Range(0, m.Figs.Count).ToList();
            var bodies = new FigState[P.Figs.Count];
            foreach (int k in Enumerable.Range(0, P.Figs.Count).OrderBy(i => P.Figs[i].Y).ThenBy(i => P.Figs[i].X))
            {
                P.ToWorld(P.Figs[k].X, P.Figs[k].Y, out var wx, out var wy);
                int best = -1; double bd = double.MaxValue;
                for (int q = 0; q < free.Count; q++)
                {
                    var s = m.Figs[free[q]];
                    double d = (s.X - wx) * (s.X - wx) + (s.Y - wy) * (s.Y - wy);
                    if (d < bd) { bd = d; best = q; }
                }
                if (best >= 0) { bodies[k] = m.Figs[free[best]]; free.RemoveAt(best); }
                else bodies[k] = new FigState { Id = m.NextFigId++, X = wx, Y = wy, AX = wx, AY = wy };
            }
            m.Figs = bodies.ToList();
            // отбившиеся подходят к строю в обход врага: карта направлений к месту сбора, клетки под вражескими строями закрыты
            var F0 = m.Field;
            m.Field = F0 == null ? null : FlowField.Build(Geo, R, BattleMap.IsHorse(P.U), P.X, P.Y, 0, EnemyCells(m, F0), m.Pass);
            m.Track = null; m.Vs = 0;
            m.Order = new MoveOrder { Kind = OrderKind.Hold, X = P.X, Y = P.Y, Facing = P.Facing }; m.Done = true;
        }
        // Клетки под строями врагов (с запасом в полклетки) — для пути в обход них
        bool[] EnemyCells(Mover m, FlowField F)
        {
            var extra = new bool[F.W * F.H];
            foreach (var e in Movers)
            {
                if (e == m || !OnField(e) || !Enemies(m.P.U, e.P.U)) continue;
                var B = e.P;
                double hx = B.Fp.Front / 2 + F.CellW / 2, hy = B.Fp.Depth / 2 + F.CellH / 2, reach = JsMath.Hypot(hx, hy);
                int x0 = (int)Math.Floor((B.X - reach) / F.CellW), x1 = (int)Math.Floor((B.X + reach) / F.CellW);
                int y0 = (int)Math.Floor((B.Y - reach) / F.CellH), y1 = (int)Math.Floor((B.Y + reach) / F.CellH);
                for (int y = Math.Max(0, y0); y <= Math.Min(F.H - 1, y1); y++)
                    for (int x = Math.Max(0, x0); x <= Math.Min(F.W - 1, x1); x++)
                    {
                        var (cx, cy) = F.CenterOf(y * F.W + x);
                        B.ToLocal(cx, cy, out var lx, out var ly);
                        if (Math.Abs(lx) <= hx && Math.Abs(ly) <= hy) extra[y * F.W + x] = true;
                    }
            }
            return extra;
        }

        // Конец хода стола (turn.js): усталость у тех, кто бился 4 хода подряд (элита — 8); сломленный (БД 0) теряет
        // дисциплину, иссякла — бежит без броска (и тянет соседей паникой)
        // Алекс 14.10.2026 (разбор «Учебное поле, ход 38»: пять отрядов десятки ходов в рубке, у всех усталость 100 — урон стола ×0, никто
        // никого не ранит). Черновик до ГМа, поверх стола (набор 1 не тронут): отдых — отряд, что целый ход не бился и не стрелял, не в
        // схватке и не бежит, снимает FieldFatigue.RestPerTurn усталости, счёт ходов в деле — заново; измотанный (усталость на пределе) в
        // конце хода бросает проверку на побег — провал: бежит, тупик рассыпается
        void FieldFatigue(double t, List<bool> acted)
        {
            var FF = R.FieldFatigue; var F = R.Fatigue;
            for (int i = 0; i < Movers.Count; i++)
            {
                var m = Movers[i]; var u = m.P.U;
                if (!OnField(m) || u.Status != "active" || m.Fleeing) continue;
                if (FF.RestPerTurn > 0 && !acted[i] && !m.InMelee && u.Fatigue > 0)
                {
                    double was = u.Fatigue; u.Fatigue = Math.Max(0, u.Fatigue - FF.RestPerTurn); u.TurnsActive = 0;
                    events.Add($"конец хода · {u.Name}: отдых — усталость −{Js.Num(was - u.Fatigue)} → {Js.Num(u.Fatigue)} (черновик)");
                    Calc($"🕐 {u.Name}: отдых — ход без боя, усталость {Js.Num(was)} − {Js.Num(FF.RestPerTurn)} = {Js.Num(u.Fatigue)}");
                    continue;
                }
                if (FF.ExhaustedFleeCheck && MoraleChecks && u.Fatigue >= F.Max)
                {
                    Check(t, MoraleRules.FleeCheck(u, Ctx), u);
                    if (u.Status == "fled") { Flee(m, t, "измотан — усталость на пределе"); PanicFrom(m, t); }
                }
            }
        }
        // Отзыв 0.3.55: отряд без людей оставался «в строю» (Status active, 0 человек): в конце хода стол снимал с него дисциплину,
        // он «бежал», и от его «бегства» каскадной паникой бежала вся побеждавшая пехота. Нет людей — отряд уничтожен
        void SweepDead()
        {
            foreach (var m in Movers)
            {
                var u = m.P.U;
                if (u.Soldiers > 0 || u.Status == "destroyed") continue;
                if (u.Status != "active" && u.Status != "fled") continue;
                u.Status = "destroyed"; u.Soldiers = 0; m.Fleeing = false; m.RallyPending = false; m.Queue.Clear();
                events.Add($"☠ «{u.Name}» уничтожен");
            }
        }
        void EndOfTurnTable(double t)
        {
            if (R.Ai.SweepDead) SweepDead();
            var units = Movers.Select(m => m.P.U).ToList();
            var acted = units.Select(u => u.Acted).ToList();   // до стола: стол сбрасывает «походил»
            var res = BattleCore.Turn.EndTurn(units, Ctx);
            for (int i = 0; i < units.Count; i++)
            {
                Unit u = units[i], n = res.Units[i];
                u.AttacksMade = n.AttacksMade; u.CountersMade = n.CountersMade; u.Acted = n.Acted; u.TurnsActive = n.TurnsActive; u.Fatigue = n.Fatigue;
                u.BreakPenalty = n.BreakPenalty; u.BreakGrace = n.BreakGrace; u.Discipline = n.Discipline;
                if (n.Status == "fled" && u.Status == "active")
                {
                    u.Status = "fled";
                    if (MoraleChecks) { Flee(Movers[i], t, "дисциплина иссякла"); PanicFrom(Movers[i], t); }
                }
            }
            foreach (var l in res.Lines) events.Add($"конец хода · {l}");
            FieldFatigue(t, acted);
            if (res.Lines.Count > 0) Calc("🕐 конец хода (усталость, дисциплина, бегство — по формулам стола)", res.Lines);
        }

        // Павшие в рукопашной (Г67): точного места нет — падают у переднего края схватки, в случайной точке
        // касающихся фигурок, лицом к врагу, кровь брызжет назад (от удара). Случайность — своя, только для рисунка.
        // Г39, В13: кто из павших убит, а кто ранен — по итогам удара стола: доля убитых среди потерь отряда с прошлого раза.
        // Численность в схватке тает по ходу окна удара, а убитые и раненые пишутся, когда окно закрылось, — пока итогов
        // нет, доля ожидаемая: летальность стола со средним броском (Base + (Die + 1)/2 ÷ (опыт ÷ ExpDiv)).
        // Только для рисунка (раненый ползёт): численность и правила не меняются
        readonly Dictionary<Mover, (double k, double w, double share)> meleeSeen = new Dictionary<Mover, (double k, double w, double share)>();
        // Доля убитых среди павших: по итогам последнего закрытого окна (прирост убитых и раненых отряда); итогов ещё
        // не было — ожидаемая летальность стола
        double KilledShare(Mover m)
        {
            var mu = m.P.U; var Lt = R.Lethality;
            if (!meleeSeen.TryGetValue(m, out var seen))
                seen = (0, 0, Js.Clamp(Lt.Base + (Lt.Die + 1) / 2.0 / (Math.Max(1, mu.Exp) / Lt.ExpDiv), 0, 100) / 100);
            double dk = mu.TotKilled - seen.k, dw = mu.TotWounded - seen.w;
            if (dk + dw > 1e-9) seen = (mu.TotKilled, mu.TotWounded, Math.Max(0, Math.Min(1, dk / (dk + dw))));
            meleeSeen[m] = seen;
            return seen.share;
        }
        void MeleeDeaths(Mover m, int n)
        {
            double killedShare = KilledShare(m);
            // Г78: падают те, кто у врага — бойцы касающихся фигурок, ближние к фигурке врага (по тому, где стоят, а не по
            // месту в строю: пересаженный вперёд ещё идёт), чуть вперемешку (хешем); никто не касается — ближайшие к врагу
            var alive = m.Men.Where(x => x.Alive && x.Fig != null).ToList();
            if (alive.Count == 0) return;
            Mover foe = frontFigs.TryGetValue(m, out var fr) ? fr.foe : null;
            if (foe == null)
            {
                double best = double.MaxValue;
                foreach (var e in Movers)
                {
                    if (e == m || !OnField(e) || !Enemies(m.P.U, e.P.U)) continue;
                    double d = JsMath.Hypot(e.P.X - m.P.X, e.P.Y - m.P.Y);
                    if (d < best) { best = d; foe = e; }
                }
            }
            // Б2: ударов не хватило — первыми те, кого бьют, потом касающиеся врага
            var hit = MenMode ? StruckAt(m) : null;
            if (MenMode) MenMelee.Fallback += n;
            double Score(Man x)
            {
                double jit = MoveSim.Hash01(m.P.U.Id, x.Id, 15) * 1.5;
                if (hit != null)
                {
                    // Г138: раненый, что не дождался второго удара, — первым; тех, на кого удар уже идёт (или ранен недавно), раскладка обходит
                    if (R.Men.Pairs && x.Hurt && curT - x.HurtAt >= R.Men.HurtMaxSec) return -10 + jit;
                    if (R.Men.Pairs && x.Doomed) return 500 + jit;
                    if (hit.Contains(x)) return jit;
                    if (x.Foe != null && x.Foe.Alive) return 10 + jit;
                }
                if (x.Fig.Fighting) return JsMath.Hypot(x.X - x.Fig.FoeX, x.Y - x.Fig.FoeY) + jit;
                return 1000 + (foe == null ? 0 : JsMath.Hypot(x.X - foe.P.X, x.Y - foe.P.Y)) + jit;
            }
            int left = n;
            foreach (var x in alive.OrderBy(Score).ThenBy(x => x.Id))
            {
                if (left <= 0) break;
                // Г87: тело из k человек принимает потери по одной, пока не падёт; каждая — павший на месте тела
                while (left > 0 && x.Alive)
                {
                    var v = Shielded(m, x);   // Г136: удар по командиру принимает свита или держит доспех
                    v.Wound(); left--;
                    double dir = foe != null ? Math.Atan2(v.Y - foe.P.Y, v.X - foe.P.X) * 180 / Math.PI : (v.Facing + 90);   // от врага — за спину
                    double u = look();
                    Deaths.Add(new Death
                    {
                        X = v.X, Y = v.Y, T = curT, Facing = v.Facing + (look() - 0.5) * 60, Dir = dir + (look() - 0.5) * 50,
                        UnitId = m.P.U.Id, ManId = v.Id, Part = u < 0.25 ? "head" : u < 0.8 ? "torso" : "legs",
                        Killed = MoveSim.Hash01(m.P.U.Id, v.Id, 16) < killedShare,
                    });
                    if (v != x) break;
                }
            }
        }

        // ── охват (Г68): свободные колонны огибают врага — на свободные места по его обводу: фланги, тыл, фронт ──
        // Колонна идёт целиком: голова — к врагу, остальные — за ней наружу; кто из фигурок колонны ближе к месту,
        // та и голова. Угол огибают через точки снаружи, а не сквозь врага. Место за колонной держится, пока она
        // к нему идёт и пока бьётся; мест не хватило — встаёт второй линией за своим. Кому охватывать нечего —
        // идут на свои места в строю.
        double WrapReach(Mover m) => m.P.Fp.Front;
        readonly HashSet<Mover> wrapFrontOnly = new HashSet<Mover>();   // Г144: отряды, чьи одиночные колонны берут место только на той стороне врага, где уже стоят
        void Envelop()
        {
            if (R.Men.WrapOff) return;   // проба Г144: без охвата — сколько дрожи в рубке даёт он
            var was = new HashSet<FigState>(Movers.SelectMany(m => m.Figs).Where(s => s.Wrap));
            wrapFrontOnly.Clear();
            // колонны каждого отряда в схватке: обернувшиеся, что уже бьются, держат место у врага (kept),
            // свободные (не бьются) — к ближайшему из врагов (free)
            var plan = new Dictionary<(Mover x, Mover y), (List<List<int>> kept, List<List<int>> free)>();
            (List<List<int>> kept, List<List<int>> free) Plan(Mover x, Mover y)
            {
                if (!plan.TryGetValue((x, y), out var p)) plan[(x, y)] = p = (new List<List<int>>(), new List<List<int>>());
                return p;
            }
            foreach (var x in Movers)
            {
                var foes = Fights.Where(f => !f.Over && f.Touching && (f.A == x || f.B == x)).Select(f => f.Other(x)).ToList();
                x.InMelee = foes.Count > 0;
                // Г81: отступающий не охватывает и кольца не держит — колонны к своим местам, иначе (при бойцах-телах, где
                // бьющаяся колонна держит место у врага) отряд не оторвался бы от врага
                bool leaving = x.Order != null && x.Order.Kind == OrderKind.Retreat && !x.Done;
                // Г144: застигнутый в походной колонне (строй сложен в узость) не охватывает — его колонны, разворачиваясь каждая к своему
                // противнику внутри узкого строя, накладывались друг на друга (ком в 2–3 слоя)
                bool inColumn = R.Men.NoWrapInColumn && x.Cols < x.NominalCols && !x.NarrowFriend;   // строй сложен в узость местностью (колонны стоят в несколько рядов); сужение между стоящими своими — не в счёт
                if (foes.Count == 0 || leaving || inColumn || x.P.Figs.Count == 0 || !Alive(x) || Formation.IsRing(x.P.U))   // бегущий никого не охватывает (Г70); каре и круг не охватывают (Г106)
                {
                    foreach (var s in x.Figs) { s.Wrap = false; s.WFoe = null; }
                    continue;
                }
                var engaged = colFoe.TryGetValue(x, out var cf) ? cf : new Dictionary<int, (Mover foe, double d)>();
                // огибают только того, кто перед фронтом: атакованный во фланг или в тыл сам не поворачивается (Г63)
                var ahead = foes.Where(q => Alive(q) && Math.Abs(MoveSim.AngleDiff(x.P.Facing, MoveSim.HeadingOf(q.P.X - x.P.X, q.P.Y - x.P.Y))) <= R.Sectors.FrontMax).ToList();
                // Г144, охват крылом (Men.WrapWind): колонны, свисающие за фланг врага, заходят ему во фланг и в тыл не поодиночке (каждая
                // сама поворачивалась на месте — длинные тела соседних колонн проходили друг сквозь друга), а целым крылом, как дверь
                // на петле: продолжение фронта за углом строя врага поворачивается вокруг угла, пока не ляжет вдоль фланга; что длиннее
                // фланга — дальше вокруг заднего угла, вдоль тыла, и так до дальнего фланга. Соседние колонны при этом не меняют
                // взаимного положения. Угол — WindPhi (рад, растёт не быстрее хода крайней колонны в охвате)
                Dictionary<int, double> inner = null;   // колонны против стороны врага: где они вдоль неё (оси стороны)
                Dictionary<int, (double r, int sg)> wind = null; HashSet<int> windHold = null; Dictionary<int, int> windLayer = null; double fDw = 0; Mover wy = null; int wside = 0; double wT = 0, wN = 0, wOff = 0;
                if (R.Men.WrapWind && MenMode && ahead.Count > 0)
                {
                    wy = ahead.OrderBy(q => JsMath.Hypot(q.P.X - x.P.X, q.P.Y - x.P.Y)).First();
                    var WQ = wy.P; double wF = WQ.Fp.Front / 2, wD = WQ.Fp.Depth / 2;
                    WQ.ToLocal(x.P.X, x.P.Y, out var ux, out var uy);
                    wside = uy < -wD ? 0 : uy > wD ? 1 : ux < 0 ? 2 : 3;
                    wT = wside < 2 ? wF : wD; wN = wside < 2 ? wD : wF;
                    var fxm = R.Map.Formation.TryGetValue(x.P.U.Type, out var fxx) ? fxx : R.Map.Formation["infantry"];
                    double fD = x.P.Figs.Max(q => q.Depth), fW = x.P.Figs.Max(q => q.Width); fDw = fD;
                    wOff = fD / 2 - fxm.RankDepth / 2 - Soldiers.BodyHalf(x, R, 1) + R.Men.BodyShare * Math.Min(fxm.PerMan, fxm.RankDepth) + R.Men.ReachM / 2;
                    if (x.WindFoe != wy.P.U.Id || x.WindSide != wside) { x.WindFoe = wy.P.U.Id; x.WindSide = wside; x.WindPhiP = x.WindPhiN = 0; }
                    wind = new Dictionary<int, (double r, int sg)>(); inner = new Dictionary<int, double>();
                    double maxP = 0, maxN = 0;
                    foreach (var g in Enumerable.Range(0, x.P.Figs.Count).GroupBy(k => x.P.Figs[k].File))
                    {
                        var f0 = x.P.Figs[g.First()];
                        x.P.ToWorld(f0.X, f0.Y, out var fwx, out var fwy); WQ.ToLocal(fwx, fwy, out var qlx, out var qly);
                        double a = wside == 0 ? qlx : wside == 1 ? -qlx : wside == 2 ? -qly : qly;   // вдоль стороны врага, с которой бьётся отряд
                        double rr = Math.Abs(a) - wT;
                        if (rr < fW / 2) { inner[g.Key] = a; continue; }   // против фронта врага — в линии
                        int sg = a > 0 ? 1 : -1;
                        // Г138: крыло заходит не дальше своего фланга и половины тыла врага (там встречает другое крыло); колонны дальше
                        // стоят в линии и ждут. Раньше крыло в 130 м наматывалось на отряд с обводом в 120 м целиком, и второе — поверх
                        // него: 1000 коней в три слоя вокруг 150 (учебное поле, «Королевская стража» у брода)
                        double capW = 2 * wN + 2 * wT * R.Men.WrapWindRearShare;
                        if (R.Men.WrapWindCap && rr > capW + fW / 2)
                        {
                            // уже в охвате этого врага (его строй сузился, и места не стало) — встаёт вторым рядом за своим же крылом:
                            // крыло складывается назад вдоль тыла; ещё не ходила — стоит в линии
                            var hs = x.Figs[g.First()];
                            if (R.Men.WrapWindFold && hs.Wrap && hs.WFoe == wy && rr <= 2 * capW) { rr = Math.Max(fW / 2, 2 * capW - rr); (windLayer ??= new Dictionary<int, int>())[g.Key] = 1; }
                            else { (windHold ??= new HashSet<int>()).Add(g.Key); continue; }
                        }
                        wind[g.Key] = (rr, sg);
                        if (sg > 0) maxP = Math.Max(maxP, rr); else maxN = Math.Max(maxN, rr);
                    }
                    // Г138: место колонны у врага (где она встанет, когда крыло ляжет вдоль его сторон) непроходимо — вода, стена, край
                    // поля: эта колонна и все дальше неё по крылу в охват не идут, стоят в линии. Раньше шли к месту в реке и сбивались
                    // у берега (учебное поле: «Королевская стража» бьёт голову колонны, стоящей в броде)
                    if (R.Men.WrapWindPassable && x.Field != null && wind.Count > 0)
                    {
                        foreach (int sgn in new[] { 1, -1 })
                        {
                            double cut = double.PositiveInfinity;
                            foreach (var kv in wind.Where(q => q.Value.sg == sgn).OrderBy(q => q.Value.r))
                            {
                                var at = WindAt(kv.Value.r, sgn, 3 * Math.PI / 2, 0);
                                if (!MoveSim.Free(x.Field, at.wx, at.wy)) { cut = kv.Value.r; break; }
                            }
                            if (double.IsPositiveInfinity(cut)) continue;
                            foreach (int key in wind.Where(q => q.Value.sg == sgn && q.Value.r >= cut - 1e-9).Select(q => q.Key).ToList()) { wind.Remove(key); (windHold ??= new HashSet<int>()).Add(key); }
                            double mx = 0; foreach (var q in wind.Values) if (q.sg == sgn) mx = Math.Max(mx, q.r);
                            if (sgn > 0) maxP = mx; else maxN = mx;
                        }
                    }
                    // угол растёт так, чтобы самая дальняя на вращающемся луче колонна шла не быстрее хода в охват
                    double vW = Math.Min(BattleMap.IsHorse(x.P.U) ? R.Men.WrapFightHorseMps : R.Men.WrapFightFootMps, MoveSim.TopSpeed(x.P.U, R)) * R.Men.WrapWindSpeedK, dtW = ContactEverySec;
                    double[] L = { 0, 2 * wN, 2 * wT, 2 * wN };
                    double Adv(double phi, double maxR)
                    {
                        if (maxR <= 0) return 0;
                        int kk = Math.Min(2, (int)(phi / (Math.PI / 2))); double sk = 0; for (int q = 1; q <= kk; q++) sk += L[q];
                        double rad = maxR - sk;
                        if (rad <= 0) return phi;   // всё крыло уже лежит вдоль пройденных сторон
                        return Math.Min(3 * Math.PI / 2, phi + vW * dtW / Math.Max(rad, 4));
                    }
                    x.WindPhiP = Adv(x.WindPhiP, maxP); x.WindPhiN = Adv(x.WindPhiN, maxN);
                    if (wind.Count == 0) wind = null;
                }
                else { x.WindFoe = 0; x.WindPhiP = x.WindPhiN = 0; }
                // место колонны крыла: r — на сколько она свисает за угол, sg — с какого конца стороны
                void WindPlace(List<int> col, double r0, int sg)
                {
                    var at = WindAt(r0, sg, sg > 0 ? x.WindPhiP : x.WindPhiN, windLayer != null && col.Count > 0 && windLayer.TryGetValue(x.P.Figs[col[0]].File, out var wl) ? wl : 0);
                    foreach (int k in col)
                    {
                        var s = x.Figs[k];
                        if (s.WFoe != wy) s.WSeekMan = null;
                        s.Wrap = true; s.WFoe = wy; s.WSlotX = at.lx; s.WSlotY = at.ly; s.WNx = at.nx; s.WNy = at.ny; s.WBehind = 0;
                        if (SeekHolds(s)) continue;   // сама держится за выбранного бойца врага — место у рамки её не перебивает
                        s.WX = at.wx; s.WY = at.wy; s.WH = at.face;
                    }
                }
                // где стоит колонна крыла при угле phi: в осях врага (lx, ly, нормаль наружу nx, ny) и в мире (wx, wy, курс face)
                (double lx, double ly, double nx, double ny, double wx, double wy, double face) WindAt(double r0, int sg, double phi, int layer)
                {
                    var WQ = wy.P;
                    double[] L = { 0, 2 * wN, 2 * wT, 2 * wN };
                    int kk = Math.Min(2, (int)(phi / (Math.PI / 2))); double ph = phi - kk * Math.PI / 2;
                    (double x, double y) Rot(double vx, double vy, double al) => (vx * Math.Cos(al) - vy * Math.Sin(al), vx * Math.Sin(al) + vy * Math.Cos(al));
                    double cx = sg * wT, cy = -wN, sAcc = 0, px = 0, py = 0, nx = 0, ny = -1; bool done = false;
                    for (int q = 1; q <= kk && !done; q++)
                    {
                        var d = Rot(sg, 0, sg * q * Math.PI / 2); var nn = Rot(0, -1, sg * q * Math.PI / 2);
                        if (r0 <= sAcc + L[q]) { px = cx + d.x * (r0 - sAcc); py = cy + d.y * (r0 - sAcc); nx = nn.x; ny = nn.y; done = true; break; }
                        cx += d.x * L[q]; cy += d.y * L[q]; sAcc += L[q];
                    }
                    if (!done)
                    {
                        double al = sg * (kk * Math.PI / 2 + ph); var d = Rot(sg, 0, al); var nn = Rot(0, -1, al);
                        px = cx + d.x * (r0 - sAcc); py = cy + d.y * (r0 - sAcc); nx = nn.x; ny = nn.y;
                    }
                    px += nx * (wOff + layer * (fDw + 0.5)); py += ny * (wOff + layer * (fDw + 0.5));   // середина колонны — снаружи от края врага на полглубины с касанием (как у мест охвата)
                    // из осей стороны — в оси врага
                    (double x, double y) Loc(double a, double b) => wside == 0 ? (a, b) : wside == 1 ? (-a, -b) : wside == 2 ? (b, -a) : (-b, a);
                    var pl = Loc(px, py); var nl = Loc(nx, ny);
                    WQ.ToWorld(pl.x, pl.y, out var wx, out var wyy); WQ.ToWorld(pl.x - nl.x, pl.y - nl.y, out var ix, out var iy);
                    return (pl.x, pl.y, nl.x, nl.y, wx, wyy, MoveSim.Norm(MoveSim.HeadingOf(ix - wx, iy - wyy)));
                }
                // Г144: в охват идут только колонны с края строя — сплошной ряд не бьющихся колонн от фланга до первой, что бьётся в линии.
                // Свободные колонны в середине строя стоят на местах: раньше они шли к флангу вдоль фронта сквозь свои ряды, их
                // расталкивали соседи (97 % «коней вбок» в рубке)
                HashSet<int> edge = null;
                if (R.Men.WrapEdgeOnly)
                {
                    var files = Enumerable.Range(0, x.P.Figs.Count).GroupBy(k => x.P.Figs[k].File).OrderBy(q => q.Key).ToList();
                    bool InLine(IGrouping<int, int> q) => engaged.ContainsKey(q.Key) && !q.Any(k => x.Figs[k].Wrap);
                    edge = new HashSet<int>();
                    foreach (var q in files) { if (InLine(q)) break; edge.Add(q.Key); }
                    for (int qi = files.Count - 1; qi >= 0; qi--) { if (InLine(files[qi])) break; edge.Add(files[qi].Key); }
                    if (edge.Count == files.Count) edge.Clear();   // в линии никто не бьётся — некого и охватывать с края
                }
                // Г144 (проба): в охват — волнами: в пути к месту у врага разом не больше WrapWaveCols колонн отряда, остальные ждут на
                // местах, пока те не встанут; первыми идут крайние. Раньше все свисающие колонны шли к одному углу сразу и толкались
                int wave = R.Men.WrapWaveCols, inTransit = 0;
                // WrapEverySec > 0 — «поездом»: новые колонны уходят по wave штук раз в WrapEverySec, прежних не дожидаясь (ждать, пока
                // встанут, — слишком медленно: бой терял сверку со столом, потери 92 при 206)
                bool train = wave > 0 && R.Men.WrapEverySec > 0; int admitted = 0;
                if (train) inTransit = curT - x.WrapAdmitT < R.Men.WrapEverySec - 1e-9 ? wave : 0;
                else if (wave > 0) inTransit = x.Figs.Count(s => was.Contains(s) && !s.Fighting && JsMath.Hypot(s.WX - (MenMode ? s.AX : s.X), s.WY - (MenMode ? s.AY : s.Y)) > 3);
                double midFile = x.P.Figs.Count == 0 ? 0 : (x.P.Figs.Min(q => q.File) + x.P.Figs.Max(q => q.File)) / 2.0;
                foreach (var g in Enumerable.Range(0, x.P.Figs.Count).GroupBy(k => x.P.Figs[k].File).OrderByDescending(q => wave > 0 ? Math.Abs(q.Key - midFile) : 0))
                {
                    var col = g.ToList();
                    var head = x.Figs[col[0]];
                    if (wind != null && wind.TryGetValue(g.Key, out var wr)) { WindPlace(col, wr.r, wr.sg); continue; }
                    if (windHold != null && windHold.Contains(g.Key) && !engaged.ContainsKey(g.Key)) { foreach (int k in col) { x.Figs[k].Wrap = false; x.Figs[k].WFoe = null; } continue; }
                    if (engaged.ContainsKey(g.Key))
                    {
                        if (col.Any(k => x.Figs[k].Wrap) && head.WFoe != null && foes.Contains(head.WFoe))
                        {
                            // враг побежал — колонна стоит, где стояла, и держит кольцо, пока касается (окружённым не уйти)
                            if (Alive(head.WFoe)) Plan(x, head.WFoe).kept.Add(col);
                            continue;
                        }
                        foreach (int k in col) { x.Figs[k].Wrap = false; x.Figs[k].WFoe = null; }
                        continue;
                    }
                    foreach (int k in col) x.Figs[k].Wrap = false;
                    if (ahead.Count == 0 || edge != null && !edge.Contains(g.Key)) { foreach (int k in col) x.Figs[k].WFoe = null; continue; }
                    // Г138: колонна против фронта врага, что не бьётся, остаётся на своём месте в линии — в охват поодиночке не идёт
                    if (wy != null && R.Men.WrapInnerStand && inner != null && inner.ContainsKey(g.Key) && (!R.Men.WrapInnerStandHorseOnly || BattleMap.IsHorse(x.P.U))) { foreach (int k in col) x.Figs[k].WFoe = null; continue; }
                    // охват крылом: колонна против фронта врага, что не бьётся, подступает к его фронту, но вокруг поодиночке не идёт (WrapWindOnly)
                    if (wy != null && R.Men.WrapWindOnly && inner != null && inner.TryGetValue(g.Key, out var ia))
                    {
                        // прямо вперёд, к стороне врага напротив себя: без перебора мест вдоль фронта (соседи менялись местами и толкались)
                        var WQ2 = wy.P; double ipx = ia, ipy = -wN - wOff;
                        var il = wside == 0 ? (ipx, ipy) : wside == 1 ? (-ipx, -ipy) : wside == 2 ? (ipy, -ipx) : (-ipy, ipx);
                        var inn = wside == 0 ? (0.0, -1.0) : wside == 1 ? (0.0, 1.0) : wside == 2 ? (-1.0, 0.0) : (1.0, 0.0);
                        WQ2.ToWorld(il.Item1, il.Item2, out var iwx, out var iwy); WQ2.ToWorld(il.Item1 - inn.Item1, il.Item2 - inn.Item2, out var iix, out var iiy);
                        foreach (int k in col)
                        {
                            var s = x.Figs[k];
                            if (s.WFoe != wy) s.WSeekMan = null;
                            s.Wrap = true; s.WFoe = wy; s.WSlotX = il.Item1; s.WSlotY = il.Item2; s.WNx = inn.Item1; s.WNy = inn.Item2; s.WBehind = 0;
                            if (SeekHolds(s)) continue;
                            s.WX = iwx; s.WY = iwy; s.WH = MoveSim.Norm(MoveSim.HeadingOf(iix - iwx, iiy - iwy));
                        }
                        continue;
                    }
                    if (wave > 0 && !was.Contains(head))
                    {
                        if (inTransit >= wave) { foreach (int k in col) x.Figs[k].WFoe = null; continue; }   // ждёт своей очереди
                        inTransit += train ? 1 : col.Count; admitted++;
                    }
                    var y = ahead.OrderBy(q => JsMath.Hypot(q.P.X - head.X, q.P.Y - head.Y)).First();
                    Plan(x, y).free.Add(col);
                }
                if (train && admitted > 0) x.WrapAdmitT = curT;
            }
            foreach (var kv in plan) WrapAround(kv.Key.x, kv.Key.y, kv.Value.kept, kv.Value.free);
            if (MenMode) WrapToFoes();
            // отпущенные из охвата идут на свои места сквозь свой строй (Returning), пока не дойдут
            foreach (var m in Movers)
                for (int k = 0; k < m.Figs.Count; k++)
                {
                    var s = m.Figs[k];
                    if (s.Wrap) { s.Returning = false; continue; }
                    if (was.Contains(s)) s.Returning = true;
                    if (!s.Returning) continue;
                    m.P.ToWorld(m.P.Figs[k].X, m.P.Figs[k].Y, out var sx, out var sy);
                    // у бойцов-тел место держит якорь (середина неполной колонны смещена)
                    double px = MenMode ? s.AX : s.X, py = MenMode ? s.AY : s.Y;
                    if (JsMath.Hypot(px - sx, py - sy) < ReturnedM) s.Returning = false;
                }
        }
        const double ReturnedM = 1;   // дошла до своего места в строю — снова твёрдая для своих

        // Б3: колонна бойцов в охвате дошла до своего места у врага, а врага там нет (его фронт сузился — крайние колонны
        // убраны, Г30): место привязано к рамке врага, а бьются бойцы с бойцами. Такая колонна подходит к ближнему живому врагу
        // (не дальше WrapSeekM) — встаёт головой к нему, стена остановит (Г89). Фигурки касались за 5 м и этого не замечали
        const double WrapSeekM = 8;
        // колонна в охвате держится за выбранного бойца врага (WrapToFoes), пока он жив и не дальше WrapSeekM + 2 м от якоря
        bool SeekHolds(FigState s) => R.Men.WrapSeekSticky && s.WSeekMan != null && s.WSeekMan.Alive && s.Wrap && JsMath.Hypot(s.WSeekMan.X - s.AX, s.WSeekMan.Y - s.AY) <= WrapSeekM + 2
                                      && curT - Math.Max(s.WSeekT, s.FightT) < R.Men.WrapSeekHoldSec;
        void WrapToFoes()
        {
            // Г144: один боец врага — одна колонна: раньше несколько колонн выбирали одного и того же ближайшего бойца и вставали друг на
            // друга (ком в 2–3 слоя у окружённого отряда)
            HashSet<Man> sought = null;
            if (R.Men.WrapSeekExclusive)
            {
                sought = new HashSet<Man>();
                foreach (var x0 in Movers) foreach (var s0 in x0.Figs) if (s0.Wrap && s0.WSeekMan != null && SeekHolds(s0)) sought.Add(s0.WSeekMan);
            }
            foreach (var x in Movers)
            {
                if (!Alive(x) || x.P.Figs.Count == 0 || Formation.IsRing(x.P.U)) continue;
                var f = R.Map.Formation.TryGetValue(x.P.U.Type, out var ff) ? ff : R.Map.Formation["infantry"];
                double rad = R.Men.BodyShare * Math.Min(f.PerMan, f.RankDepth) + Soldiers.BodyHalf(x, R);   // Г87: голова капсулы
                for (int k = 0; k < x.Figs.Count && k < x.P.Figs.Count; k++)
                {
                    var s = x.Figs[k];
                    if (!s.Wrap || s.Fighting || s.WFoe == null || s.MenN == 0 || JsMath.Hypot(s.WX - s.AX, s.WY - s.AY) > 1.5) continue;
                    if (curT - s.FightT < R.Men.WrapRetargetSec) continue;   // только что билась — касание вернётся само, нового врага не ищет
                    if (SeekHolds(s)) continue;   // выбранный боец врага жив и рядом — цель та же (иначе колонна мечется между бойцами врага)
                    Man best = null; double bd = WrapSeekM;
                    foreach (var e in s.WFoe.Men)
                    {
                        if (!e.Alive || Math.Abs(e.X - s.X) > bd || Math.Abs(e.Y - s.Y) > bd || sought != null && sought.Contains(e)) continue;
                        double d = JsMath.Hypot(e.X - s.X, e.Y - s.Y);
                        if (d < bd) { bd = d; best = e; }
                    }
                    if (best == null) continue;
                    sought?.Add(best);
                    double ux = (best.X - s.AX) / Math.Max(1e-9, JsMath.Hypot(best.X - s.AX, best.Y - s.AY)), uy = (best.Y - s.AY) / Math.Max(1e-9, JsMath.Hypot(best.X - s.AX, best.Y - s.AY));
                    double back = x.P.Figs[k].Depth / 2 + 2 * rad + 0.2;   // голова колонны — вплотную к врагу
                    s.WX = best.X - ux * back; s.WY = best.Y - uy * back; s.WH = MoveSim.HeadingOf(ux, uy); s.WSeekT = curT; s.WSeekMan = best;
                }
            }
        }

        // Места по всему обводу врага, снаружи, лицом к нему: обернувшиеся, что бьются, — при своих; кто шёл —
        // к своему (или соседнему, если строй врага сузился); остальные — по близости к врагу, ближайшее к голове
        void WrapAround(Mover x, Mover y, List<List<int>> kept, List<List<int>> cols)
        {
            var P = x.P; var Q = y.P;
            double figW = P.Figs.Max(q => q.Width), figD = P.Figs.Max(q => q.Depth), mg = 0.5;
            double F = Q.Fp.Front / 2, D = Q.Fp.Depth / 2, off = figD / 2 + mg;
            // Б2: колонна бойцов бьётся, только касаясь врага. Место — чтобы передний боец колонны касался врага, а не давил в него
            // (08.10.2026: место на метр внутри строя врага тянуло переднего коня пружиной в стену, стена выталкивала — кони качались
            // туда-сюда раз в 4 с): середина колонны от края врага = полглубины − полшеренги (до середины переднего бойца) − полудлина
            // капсулы коня (она тянется к врагу; у тела из k человек — то же, его середина глубже ровно на столько же) + радиус тела
            // + полдосягаемости
            if (MenMode && !R.Men.WrapStandoffTouch) off = figD / 2 - R.Men.ReachM;
            else if (MenMode)
            {
                var fx = R.Map.Formation.TryGetValue(x.P.U.Type, out var fxx) ? fxx : R.Map.Formation["infantry"];
                off = figD / 2 - fx.RankDepth / 2 - Soldiers.BodyHalf(x, R, 1) + R.Men.BodyShare * Math.Min(fx.PerMan, fx.RankDepth) + R.Men.ReachM / 2;
            }
            var slots = new List<(double lx, double ly, double nx, double ny, double face)>();
            void Edge(bool alongX, double fixedV, double half, double nx, double ny, double face)
            {
                if (2 * half <= figW) { slots.Add(alongX ? (0, fixedV, nx, ny, face) : (fixedV, 0, nx, ny, face)); return; }
                for (double v = -half + figW / 2; v <= half - figW / 2 + 1e-9; v += figW)
                    slots.Add(alongX ? (v, fixedV, nx, ny, face) : (fixedV, v, nx, ny, face));
            }
            Edge(true, -D - off, F, 0, -1, Q.Facing + 180);    // фронт врага
            Edge(true, D + off, F, 0, 1, Q.Facing);            // тыл
            Edge(false, -F - off, D, -1, 0, Q.Facing + 90);    // левый фланг
            Edge(false, F + off, D, 1, 0, Q.Facing - 90);      // правый фланг
            int Nearest(IEnumerable<int> from, double lx, double ly) =>
                from.OrderBy(i => JsMath.Hypot(slots[i].lx - lx, slots[i].ly - ly)).ThenBy(i => i).DefaultIfEmpty(-1).First();
            // занято: у места стоит чья-то фигурка (кроме самого врага и колонн, что здесь раздаются) —
            // каждая занимает одно место, ближайшее к себе
            var mine = new HashSet<FigState>(kept.Concat(cols).SelectMany(c => c.Select(k => x.Figs[k])));
            var busy = new bool[slots.Count];
            double ox = F + off + figW, oy = D + off + figW;
            foreach (var m in Movers)
            {
                if (m == y) continue;
                foreach (var s in m.Figs)
                {
                    if (mine.Contains(s)) continue;
                    Q.ToLocal(s.X, s.Y, out var lx, out var ly);
                    if (Math.Abs(lx) > ox || Math.Abs(ly) > oy) continue;   // вне обвода с запасом в фигурку — ни одного места не занимает
                    int i = Nearest(Enumerable.Range(0, slots.Count), lx, ly);
                    if (i >= 0 && JsMath.Hypot(slots[i].lx - lx, slots[i].ly - ly) < figW * 0.75) busy[i] = true;
                }
            }
            var free = Enumerable.Range(0, slots.Count).Where(i => !busy[i]).ToList();
            void Take(List<int> col, int si, int behind, bool fresh = false)
            {
                var sl = slots[si];
                if (R.Men.WrapNoOppositeEdge && fresh)   // старое место держится (враг развернулся — сторона в его осях та же), считаем только новые
                {
                    // счёт нарушений правила сектора (Г111 п.4) — для тестов: место на противоположной стороне от головы колонны
                    var h0 = x.Figs[col[0]]; Q.ToLocal(MenMode ? h0.AX : h0.X, MenMode ? h0.AY : h0.Y, out var qx, out var qy);
                    int pe = qy < -D ? 0 : qy > D ? 1 : (qx < 0 ? 2 : 3), se = sl.ny < 0 ? 0 : sl.ny > 0 ? 1 : sl.nx < 0 ? 2 : 3;
                    if (pe == 0 && se == 1 || pe == 1 && se == 0 || pe == 2 && se == 3 || pe == 3 && se == 2) WrapOpposite++;
                }
                foreach (int k in col)
                {
                    var s = x.Figs[k];
                    if (s.WFoe != y) s.WSeekMan = null;   // другой враг — прежняя цель-боец не в счёт
                    s.Wrap = true; s.WFoe = y; s.WSlotX = sl.lx; s.WSlotY = sl.ly; s.WNx = sl.nx; s.WNy = sl.ny; s.WBehind = behind; s.WH = MoveSim.Norm(sl.face);
                }
                Route(x, col, figW, figD, mg);
            }
            // 1) бьются — при своём месте (ближайшем к прежнему: строй врага сужается и места сдвигаются)
            foreach (var col in kept)
            {
                var head = x.Figs[col[0]];
                int si = Nearest(free, head.WSlotX, head.WSlotY);
                if (si >= 0 && JsMath.Hypot(slots[si].lx - head.WSlotX, slots[si].ly - head.WSlotY) < figW) { free.Remove(si); Take(col, si, head.WBehind); }
                else Route(x, col, figW, figD, mg);
            }
            // 2) кто шёл к своему месту — держит его; 3) остальные — по близости к врагу
            var order = cols.OrderBy(c => x.Figs[c[0]].WFoe == y ? 0 : 1)
                            .ThenBy(c => JsMath.Hypot(x.Figs[c[0]].X - Q.X, x.Figs[c[0]].Y - Q.Y)).ToList();
            // сперва те, чьё прежнее место ещё свободно, — остаются на нём (иначе соседи меняются местами каждые полсекунды)
            var later = new List<List<int>>(); var queued = new Dictionary<int, int>();   // сколько колонн уже стоит линиями за местом
            foreach (var col in order)
            {
                var head = x.Figs[col[0]];
                if (head.WFoe != y) { later.Add(col); continue; }
                int same = Nearest(free, head.WSlotX, head.WSlotY);
                if (same >= 0 && JsMath.Hypot(slots[same].lx - head.WSlotX, slots[same].ly - head.WSlotY) < figW * 0.5) { free.Remove(same); Take(col, same, 0); }
                else later.Add(col);
            }
            // Г111 п.4: сторона врага, где колонна сейчас (0 фронт, 1 тыл, 2 левый фланг, 3 правый); место — не на противоположной:
            // за спиной строя на другой край не уходят, если там мест нет — встают второй линией за своими
            int EdgeOf(double lx, double ly) => ly < -D ? 0 : ly > D ? 1 : (lx < 0 ? 2 : 3);   // впереди переднего края — фронт (и нависающие шире строя), позади заднего — тыл, между — фланги
            int EdgeOfSlot(int i) => slots[i].ny < 0 ? 0 : slots[i].ny > 0 ? 1 : slots[i].nx < 0 ? 2 : 3;
            int Opposite(int e) => e == 0 ? 1 : e == 1 ? 0 : e == 2 ? 3 : 2;
            foreach (var col in later)
            {
                var head = x.Figs[col[0]];
                bool had = head.WFoe == y;
                double lx = head.WSlotX, ly = head.WSlotY;
                if (!had) Q.ToLocal(head.X, head.Y, out lx, out ly);
                Q.ToLocal(MenMode ? head.AX : head.X, MenMode ? head.AY : head.Y, out var hx, out var hy);   // где голова колонны (якорь; середина бойцов растянутой колонны врёт)
                int forbid = R.Men.WrapNoOppositeEdge ? Opposite(EdgeOf(hx, hy)) : -1;
                bool sameEdge = wrapFrontOnly.Contains(x); int myEdge = EdgeOf(hx, hy);
                int si = Nearest(free.Where(i => EdgeOfSlot(i) != forbid && (!sameEdge || EdgeOfSlot(i) == myEdge)), lx, ly);
                if (si >= 0) { free.Remove(si); Take(col, si, 0, true); }
                else if (sameEdge || R.Men.WrapStayIfFull && !had) foreach (int k in col) x.Figs[k].WFoe = null;   // мест нет — стоит на своём месте в линии (резерв), а не уходит в очередь за чужое место
                else if (had || R.Men.WrapNoOppositeEdge)
                {
                    // мест нет — второй линией за своим; Г144: следующая такая колонна — третьей, и так далее (раньше все лишние колонны
                    // получали одно и то же место второй линии и вставали друг на друга — «ком в 2–3 слоя» у окружённого отряда)
                    int s2 = Nearest(Enumerable.Range(0, slots.Count).Where(i => EdgeOfSlot(i) != forbid), lx, ly);
                    int depth = 1;
                    if (R.Men.WrapQueueLines && s2 >= 0) { queued.TryGetValue(s2, out depth); queued[s2] = ++depth; }
                    Take(col, s2, depth * col.Count, true);
                }   // мест нет — второй линией за своим
                else foreach (int k in col) x.Figs[k].WFoe = null;
            }
        }

        // Колонна у своего места: голова — та фигурка, что ближе к врагу (по нормали места), остальные — за ней
        // наружу; каждой — первая точка пути в обход строя врага
        void Route(Mover x, List<int> col, double figW, double figD, double mg)
        {
            var h = x.Figs[col[0]]; var Q = h.WFoe.P;
            double sx = h.WSlotX, sy = h.WSlotY, nx = h.WNx, ny = h.WNy; int behind = h.WBehind;
            var byDepth = col.OrderBy(k =>
            {
                Q.ToLocal(x.Figs[k].X, x.Figs[k].Y, out var lx, out var ly);
                return (lx - sx) * nx + (ly - sy) * ny;
            }).ThenBy(k => k).ToList();
            for (int r = 0; r < byDepth.Count; r++)
            {
                var s = x.Figs[byDepth[r]];
                if (SeekHolds(s)) continue;   // сама выбрала бойца врага целью, он жив и рядом — место у рамки её не перебивает (иначе цель прыгает туда-сюда)
                double tx = sx + nx * (behind + r) * figD, ty = sy + ny * (behind + r) * figD;
                var (gx, gy) = AroundCorner(Q, s, tx, ty, figW, figD, mg);
                Q.ToWorld(gx, gy, out var wx, out var wy);
                s.WX = wx; s.WY = wy;
            }
        }

        // Путь к месту у врага в обход его строя: кратчайший путь по углам снаружи (граф видимости: где стоит
        // фигурка, четыре угла, место), берём первую точку. Прямо видно место — сразу к нему; дошла до угла —
        // дальше к следующему углу или к месту, а не снова к тому же углу
        static (double x, double y) AroundCorner(Placed Q, FigState s, double tx, double ty, double figW, double figD, double mg)
        {
            double F = Q.Fp.Front / 2, D = Q.Fp.Depth / 2, a = figD / 2;
            Q.ToLocal(s.X, s.Y, out var cx, out var cy);
            if (Math.Abs(cx) < F + a && Math.Abs(cy) < D + a) return (tx, ty);   // уже вплотную — напрямую
            if (!SegHitsBox(cx, cy, tx, ty, F + a, D + a)) return (tx, ty);
            double c = Math.Max(figW, figD) / 2 + mg, ox = F + c, oy = D + c;
            var pt = new[] { (cx, cy), (-ox, -oy), (ox, -oy), (ox, oy), (-ox, oy), (tx, ty) };
            int n = pt.Length;
            var dist = new double[n]; var prev = new int[n]; var done = new bool[n];
            for (int i = 0; i < n; i++) { dist[i] = double.MaxValue; prev[i] = -1; }
            dist[0] = 0;
            for (int it = 0; it < n; it++)
            {
                int u = -1;
                for (int i = 0; i < n; i++) if (!done[i] && dist[i] < double.MaxValue && (u < 0 || dist[i] < dist[u])) u = i;
                if (u < 0 || u == n - 1) break;
                done[u] = true;
                for (int v = 1; v < n; v++)
                {
                    if (done[v] || SegHitsBox(pt[u].Item1, pt[u].Item2, pt[v].Item1, pt[v].Item2, F + a, D + a)) continue;
                    double w = dist[u] + JsMath.Hypot(pt[v].Item1 - pt[u].Item1, pt[v].Item2 - pt[u].Item2);
                    if (w < dist[v]) { dist[v] = w; prev[v] = u; }
                }
            }
            if (prev[n - 1] < 0) return (tx, ty);
            int k = n - 1;
            while (prev[k] != 0) k = prev[k];
            return pt[k];
        }
        // Пересекает ли отрезок прямоугольник |x| < hx, |y| < hy (Лян — Барски)
        static bool SegHitsBox(double x0, double y0, double x1, double y1, double hx, double hy)
        {
            double t0 = 0, t1 = 1, dx = x1 - x0, dy = y1 - y0;
            bool Clip(double p, double q)
            {
                if (Math.Abs(p) < 1e-12) return q > 0;
                double r = q / p;
                if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
                else { if (r < t0) return false; if (r < t1) t1 = r; }
                return true;
            }
            return Clip(-dx, x0 + hx) && Clip(dx, hx - x0) && Clip(-dy, y0 + hy) && Clip(dy, hy - y0) && t1 - t0 > 1e-9;
        }

        // ── потери — фигурками (Г30): раскладка по нынешней численности, фронт сужается с краёв, как фишка
        // трекера; лишние фигурки падают на месте. Строй развёрнут — место в строю (колонна, шеренга) остаётся за
        // той же фигуркой: колонна не рвётся, даже если ушла в охват (Г68) далеко от своего места. Остальные места
        // (и всё в походной колонне) — ближайшим фигуркам спереди назад ──
        // Г101: перестроиться — глубина строя в шеренгах (0 — по столу). Строй переразмечается на месте, бойцы идут на новые места
        // шагом (В14); бегущий не перестраивается. Возвращает false, если нечего менять
        public bool SetRanks(Mover m, int ranks)
        {
            ranks = Math.Max(0, Math.Min(ranks, R.Move.RanksMax));
            if (m.Gone || m.Fleeing || m.P.Figs.Count == 0 || m.P.U.Ranks == ranks) return false;
            var was = Formation.Of(m.P.U, R);
            m.P.U.Ranks = ranks;
            var now = Formation.Of(m.P.U, R);
            if (Math.Abs(was.Depth - now.Depth) < 1e-9 && Math.Abs(was.Front - now.Front) < 1e-9) return false;
            m.LaidMen = -1;   // раскладка заново, потерь не было
            Relayout(m);
            m.Reshaping = true;   // Г136: перестроение на ходу — в беспорядке, пока бойцы меняются местами
            m.Reforming = true;   // пока бойцы идут на новые места — без жёстких (Г86) и вполсилы на ходу (Г60)
            events.Add($"«{m.P.U.Name}»: перестроение — {RanksName(m.P.U)} ({now.Front:0} × {now.Depth:0} м)");
            return true;
        }
        // Г106: форма строя — line (линия, глубина по SetRanks), wedge (клин), crescent (полумесяц), square (каре), circle (круг);
        // open / close — разомкнуть или сомкнуть ряды. Перестроение на месте, бойцы идут на новые места шагом (как SetRanks)
        public bool SetShape(Mover m, string shape)
        {
            if (ShapeWhy(m, shape) != null) return false;
            shape = shape.Trim().ToLowerInvariant();
            if (shape == "open" || shape == "close") return SetOpen(m, shape == "open");
            var u = m.P.U;
            u.Shape = shape == "line" ? "" : shape;
            m.LaidMen = -1; Relayout(m); m.Reforming = true; m.Reshaping = true;
            var fp = m.P.Fp;
            events.Add($"«{u.Name}»: перестроение — {ShapeName(u)} ({fp.Front:0} × {fp.Depth:0} м)");
            return true;
        }
        // почему нельзя перестроиться (для подсказки), null — можно
        public string ShapeWhy(Mover m, string shape)
        {
            shape = (shape ?? "").Trim().ToLowerInvariant();
            if (!(shape == "line" || shape == "wedge" || shape == "crescent" || shape == "square" || shape == "circle" || shape == "open" || shape == "close")) return "такого строя нет";
            var u = m.P.U;
            if (m.Gone || m.P.Figs.Count == 0) return "отряда на поле нет";
            if (m.Fleeing) return "бежит";
            if (m.InMelee) return "в схватке не перестроиться";
            if (m.Garrisoned && shape != "open" && shape != "close" && shape != "line") return "на стене — только линия";
            if (BattleMap.IsHorse(u) && (shape == "square" || shape == "circle" || shape == "crescent")) return "конница каре, круг и полумесяц не строит";
            if (shape == "open" && u.Open || shape == "close" && !u.Open) return u.Open ? "ряды уже разомкнуты" : "ряды уже сомкнуты";
            if (shape != "open" && shape != "close" && Formation.FormKey(Formation.FormOf(u)) == shape) return "уже так стоит";
            return null;
        }
        public bool SetOpen(Mover m, bool open)
        {
            if (m.Gone || m.Fleeing || m.P.Figs.Count == 0 || m.P.U.Open == open) return false;
            m.P.U.Open = open;
            m.LaidMen = -1; Relayout(m); m.Reforming = true; m.Reshaping = true;
            events.Add($"«{m.P.U.Name}»: ряды {(open ? "разомкнуты" : "сомкнуты")} ({m.P.Fp.Front:0} × {m.P.Fp.Depth:0} м)");
            return true;
        }
        public string ShapeKey(Unit u) => Formation.FormKey(Formation.FormOf(u));
        public string ShapeName(Unit u)
        {
            string s = Formation.FormOf(u) switch { Form.Wedge => "клин", Form.Crescent => "полумесяц", Form.Square => "каре", Form.Circle => "круг", _ => RanksName(u) };
            return u.Open ? s + ", ряды разомкнуты" : s;
        }
        // контур строя для рамки-призрака: (x, y) в метрах от центра по курсу, shape — какой строй примерить (null — текущий)
        public double[] Outline(Unit u, string shape = null) => Formation.Outline(u, R, shape);
        public string RanksName(Unit u)
        {
            var f = R.Map.Formation.TryGetValue(u.Type, out var ff) ? ff : R.Map.Formation["infantry"];
            double k = u.Ranks <= 0 ? 1 : u.Ranks / f.Ranks;
            return k < 0.75 ? "цепь" : k < 1.5 ? "линия" : k < 3 ? "глубокий строй" : "колонна";
        }

        public void Relayout(Mover m)
        {
            if (m.Gone) return;   // ушёл с поля — раскладывать некого
            if (m.Fleeing) { RelayoutCrowd(m); return; }
            var P = m.P;
            int n = (int)Math.Max(0, Js.Round(P.U.Soldiers));
            if (n == m.LaidMen) return;
            // Г138: на кого уже идёт смертельный удар (замах начат) или кто ранен и ждёт второго — тех раскладка не снимает: упадут
            // от удара. Долг стола за ними остаётся (LaidMen больше числа по столу на этих бойцов). Раненый ждёт не дольше HurtMaxSec
            int pending = 0;
            if (MenMode && R.Men.Pairs && m.LaidMen >= 0 && !flushDebt)
                foreach (var x in m.Men) if (x.Alive && x.Doomed && (!x.Hurt || curT - x.HurtAt < R.Men.HurtMaxSec)) pending++;
            int debt = Math.Max(0, m.LaidMen - n - m.ShotDown - m.StruckDown);
            pending = Math.Min(pending, debt);
            // остаток долга раскладка тоже не снимает сразу: его отдадут ближайшие удары (не больше, чем бойцов врага бьёт отряд);
            // не отдали за PairDebtSec — снимает, как раньше
            int carry = 0;
            if (MenMode && R.Men.Pairs && m.LaidMen >= 0 && debt > pending && !flushDebt)
            {
                int att = 0; foreach (var (_, sa, sdm) in strikers) if (sdm == m && sa.Alive && sa.Foe != null && sa.Foe.Alive) att++;
                if (double.IsNaN(m.DebtSince)) m.DebtSince = curT;
                if (curT - m.DebtSince < R.Men.PairDebtSec) carry = Math.Min(debt - pending, att);
            }
            if (carry == 0) m.DebtSince = double.NaN;
            pending += carry;
            int melee = debt - pending;
            m.ShotDown = 0; m.StruckDown = 0;
            if (melee > 0) MeleeDeaths(m, melee);
            m.LaidMen = n + pending;
            int oldCols = m.Cols, oldNominal = m.NominalCols;
            var figs = Formation.Layout(P.U, MenPerFigure, R);
            // Г138: фронт сужается парами колонн — по одной с каждого края. Раскладка убирала колонну с правого края и центрировала строй
            // заново: места всех оставшихся колонн уезжали на полколонны вбок (за рубку до 16 м), колонны, что бьются, оставались при
            // противниках, остальные ехали за местами и вставали на соседей. Теперь при нечётной убыли лишняя колонна остаётся (чуть
            // реже), пока не уйдёт вторая: середина строя и места оставшихся колонн не двигаются, линии лицом друг к другу тают
            // одинаково с обоих концов и остаются друг против друга
            int pairShift = -1; Footprint pairFp = null;
            if (R.Men.TrimPairs && MenMode && Formation.FormOf(P.U) == Form.Line && oldCols == oldNominal && figs.Count > 0 && (!R.Men.TrimPairsMeleeOnly || m.InMelee)
                && Math.Abs(P.Fp.Depth - Formation.Of(P.U, R).Depth) < 1e-9)   // только убыль от потерь: смена глубины строя (Г101) — новая раскладка целиком
            {
                int nc = figs.Max(f => f.File) + 1, diff0 = oldNominal - nc;
                if (diff0 > 0 && diff0 % 2 == 1)
                {
                    // наименьшая численность, при которой колонн на одну больше
                    var fm = Formation.For(P.U, R); var (fwM, _) = Formation.Shape(P.U, MenPerFigure, R);
                    int n0 = (int)Math.Max(0, Js.Round(P.U.Soldiers)), rk = (int)Math.Min(fm.Ranks, n0);
                    var uc = P.U.Clone(); uc.Soldiers = (double)nc * fwM * rk + 1;
                    var figs2 = Formation.Layout(uc, MenPerFigure, R);
                    if (figs2.Count > 0 && figs2.Max(f => f.File) + 1 == nc + 1) { figs = figs2; pairFp = Formation.Of(uc, R); nc++; }
                }
                if (oldNominal > nc && (oldNominal - nc) % 2 == 0) pairShift = (oldNominal - nc) / 2;
            }
            var free = Enumerable.Range(0, m.Figs.Count).ToList();
            var bodies = new FigState[figs.Count];
            // колонны — по номеру файла и ряда (раскладка убирает файлы с края, остальные остаются своими), даже если колонн стало
            // меньше: по ближайшему телу широкие фигурки (2–3 файла) при сдвиге строя к центру цеплялись за соседние, и бойцы
            // сползали к краю (Г104, гарнизон в 3 шеренги). Сужен в колонну (Г59) — файлы другие, тогда по ближайшему
            if (oldCols == oldNominal)
            {
                var had = new Dictionary<(int file, int rank), int>();
                for (int q = 0; q < P.Figs.Count; q++) had[(P.Figs[q].File, P.Figs[q].Rank)] = q;
                int shift = 0, newCols = figs.Count == 0 ? 0 : figs.Max(f => f.File) + 1;
                if (pairShift >= 0) shift = pairShift;
                else if (R.Men.TrimBothEdges && MenMode && Formation.FormOf(P.U) == Form.Line && oldNominal > newCols)
                {
                    int diff = oldNominal - newCols; shift = diff / 2 + (diff % 2 == 1 && m.TrimFlip ? 1 : 0);
                    if (diff % 2 == 1) m.TrimFlip = !m.TrimFlip;
                }
                for (int k = 0; k < figs.Count; k++)
                    if (had.TryGetValue((figs[k].File + shift, figs[k].Rank), out var q)) { bodies[k] = m.Figs[q]; free.Remove(q); }
            }
            foreach (int k in Enumerable.Range(0, figs.Count).OrderBy(i => figs[i].Y).ThenBy(i => figs[i].X))
            {
                if (bodies[k] != null) continue;
                P.ToWorld(figs[k].X, figs[k].Y, out var wx, out var wy);
                int best = -1; double bd = double.MaxValue;
                for (int q = 0; q < free.Count; q++)
                {
                    var s = m.Figs[free[q]];
                    double d = (s.X - wx) * (s.X - wx) + (s.Y - wy) * (s.Y - wy);
                    if (d < bd) { bd = d; best = q; }
                }
                if (best >= 0) { bodies[k] = m.Figs[free[best]]; free.RemoveAt(best); }
                else bodies[k] = new FigState { Id = m.NextFigId++, X = wx, Y = wy, AX = wx, AY = wy };
            }
            for (int k = 0; k < figs.Count; k++) bodies[k].Face = figs[k].Face;   // Г106
            foreach (int q in free) m.Fallen.Add((m.Figs[q].X, m.Figs[q].Y));
            P.Figs = figs; P.Fp = pairFp ?? Formation.Of(P.U, R);
            m.Figs = bodies.ToList();
            m.Nominal = figs.Select(f => (f.X, f.Y, f.Rank, f.File)).ToList();
            m.NominalFp = new Footprint { Front = P.Fp.Front, Depth = P.Fp.Depth };
            m.NominalCols = m.Cols = figs.Count == 0 ? 0 : figs.Max(f => f.File) + 1;
            if (oldCols < oldNominal && m.NominalCols > 0) MoveSim.SetCols(m, Math.Min(oldCols, m.NominalCols));   // был в колонне — остаётся
            Soldiers.Assign(m, R);   // бойцы — на места новой раскладки: задние выходят вперёд (Г30, Г75)
            if (MenMode) PickCommander(m);   // Г108: полководец телом; пал — место занимает ближайший
        }
    }
}
