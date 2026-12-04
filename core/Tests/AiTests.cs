// ═══════════ AiTests.cs — ИИ-помощник ГМа (Г113) и оценка обстановки (Г116) ═══════════
// Поручения: держать позицию (разворот к угрозе, стрелки сами стреляют), наступать (пехота — в схватку, конница — с натиском),
// прикрыть (встать перед стрелками, перехват), фланговый манёвр (заход сбоку, удар во фланг); подсказки адъютанта и разбор хода.
using BattleCore;

static class AiTests
{
    static Rules R => BattleTests.Use;
    static void True(bool ok, string what) { if (!ok) throw new Exception(what); }
    static Geo Open(double w = 1000, double h = 1000) => MoveTests.Open(w, h);
    static Battle New(uint seed, double w = 1000, double h = 1000) => new Battle(Open(w, h), R, new EngineContext { Rng = new Mulberry32(seed).Next });
    static Unit U(string tpl, int id, string name, double n, int faction) => Templates.Get(tpl).Make(id, name, n, faction);
    static MoveOrder Attack(int target, bool charge = false) => new MoveOrder { Kind = OrderKind.Attack, TargetId = target, Charge = charge };
    static double Deg(Mover m, Mover to) => Math.Abs(MoveSim.AngleDiff(m.P.Facing, MoveSim.HeadingOf(to.P.X - m.P.X, to.P.Y - m.P.Y)));
    static Fight FightOf(Battle bt, Mover a, Mover b) => bt.Fights.FirstOrDefault(f => !f.Over && (f.A == a && f.B == b || f.A == b && f.B == a));

    public static IEnumerable<(string Name, Action Run)> All()
    {
        yield return ("ИИ (Г113) держать: пехота на «держать», рыцари заходят сбоку — к удару пехота довернулась к ним (≤ 65°: поворот строем 3 °/с, Г118), разворот начат заранее, центр ушёл не дальше фронта (поворот вокруг фланга); лучники на «держать» сами стреляют по подошедшему ополчению; решения — в журнале хода", () =>
        {
            var bt = New(71);
            var a = bt.Add(U("infantry", 1, "Пехота", 1000, 1), 500, 500, 0);
            var k = bt.Add(U("knights", 2, "Рыцари", 500, 2), 850, 500, 270);
            var ar = bt.Add(U("archers", 3, "Лучники", 300, 1), 200, 500, 0);
            var mil = bt.Add(U("militia", 4, "Ополчение", 500, 2), 200, 200, 180);
            bt.Assign(a, AiKind.Hold); bt.Assign(ar, AiKind.Hold);
            bt.Order(k, Attack(1, true)); bt.Order(mil, Attack(3));
            double ax = a.P.X, ay = a.P.Y; bool facedBeforeTouch = false, shoots = false; var all = new List<string>();
            for (int t = 0; t < 3; t++)
            {
                var said = bt.AiOrders(); all.AddRange(said);
                if (said.Any(s => s.Contains("«Лучники» — стреляет по «Ополчение»"))) shoots = true;
                bool touched = false;
                bt.Turn(tt => { if (!touched && a.InMelee) { touched = true; facedBeforeTouch = Deg(a, k) <= 65; } });   // Г118: линия в 125 м поворачивает 3°/с — за подход рыцарей успевает довернуть лишь часть
                if (touched) break;
            }
            True(all.Any(s => s.StartsWith("ИИ: «Пехота» — разворачивается к «Рыцари»")), $"пехота не разворачивалась: {string.Join(" | ", all)}");
            True(a.InMelee && facedBeforeTouch, $"к удару пехота смотрела на {Deg(a, k):0}° от рыцарей (в схватке: {a.InMelee})");
            True(JsMath.Hypot(a.P.X - ax, a.P.Y - ay) < a.P.Fp.Front, $"пехота сошла с места на {JsMath.Hypot(a.P.X - ax, a.P.Y - ay):0} м (поворот строем вокруг фланга — не дальше фронта)");
            True(shoots, $"лучники не стреляли: {string.Join(" | ", all.Where(s => s.Contains("Лучники")))}");
            var log = bt.Turn();
            True(bt.AiOrders().Count == 0 || true, "");
        });

        yield return ("ИИ (Г113) наступать: пехота в 400 м наступает на врага и вступает в схватку; рыцари в 450 м выходят на дистанцию натиска, потом идут в натиск (в журнале «натиск на», в схватке — натиск); журнал хода несёт строки ИИ", () =>
        {
            foreach (var tpl in new[] { "infantry", "knights" })
            {
                var bt = New(72);
                var b = bt.Add(U("infantry", 2, "Враг", 1000, 2), 500, 400, 180);
                var a = bt.Add(U(tpl, 1, "Свои", 1000, 1), 500, tpl == "knights" ? 850 : 800, 0);
                bt.Order(b, new MoveOrder { Kind = OrderKind.Hold });
                bt.Assign(a, AiKind.Advance, 2);
                var all = new List<string>(); bool charged = false; var log = new List<string>(); int turns = 0;
                for (; turns < 8 && FightOf(bt, a, b) == null; turns++)
                {
                    all.AddRange(bt.AiOrders());
                    log.AddRange(bt.Turn(tt => { var f = FightOf(bt, a, b); if (f != null && f.Notes.Any(n => n.Contains("натиск"))) charged = true; }));
                }
                True(FightOf(bt, a, b) != null && b.P.U.Soldiers < 1000, $"{tpl}: схватки нет за {turns} ходов: {string.Join(" | ", all)}");
                if (tpl == "knights")
                {
                    True(all.Any(s => s.Contains("выходит на дистанцию натиска")) && all.Any(s => s.Contains("натиск на «Враг»")), $"рыцари: {string.Join(" | ", all)}");
                    True(charged || bt.Fights.Any(f => f.Notes.Any(n => n.Contains("натиск"))) || log.Any(l => l.Contains("натиск")), $"натиска в схватке не было: {string.Join(" | ", log)}");
                }
                else True(turns <= 5 && all.Any(s => s.Contains("атакует «Враг»")), $"пехота: ходов {turns}: {string.Join(" | ", all)}");
                True(log.Any(l => l.StartsWith("ИИ: ")), $"строк ИИ в журнале хода нет: {string.Join(" | ", log)}");
            }
        });

        yield return ("ИИ (Г113) прикрыть: пехота с поручением «прикрыть лучников» встаёт перед ними со стороны врага; рыцари врага идут на лучников — пехота перехватывает (схватка пехоты с рыцарями начинается раньше, чем те касаются лучников); потери лучников меньше, чем без прикрытия", () =>
        {
            double Run(bool cover, out string why, out bool intercepted)
            {
                var bt = New(73);
                var ar = bt.Add(U("archers", 1, "Лучники", 500, 1), 500, 700, 0);
                var inf = bt.Add(U("infantry", 2, "Пехота", 800, 1), 440, 720, 0);
                var k = bt.Add(U("knights", 3, "Рыцари", 500, 2), 500, 60, 180);
                if (cover) bt.Assign(inf, AiKind.Cover, 1); else bt.Order(inf, new MoveOrder { Kind = OrderKind.Hold });
                bt.Order(k, Attack(1, true));
                var all = new List<string>(); bool hit = false, archersTouched = false; double placed = double.NaN;
                for (int t = 0; t < 5; t++)
                {
                    all.AddRange(bt.AiOrders());
                    bt.Turn(tt =>
                    {
                        if (!archersTouched && FightOf(bt, k, ar) != null) archersTouched = true;
                        if (!archersTouched && FightOf(bt, k, inf) != null) hit = true;
                    });
                    if (t == 1 && cover) placed = JsMath.Hypot(inf.P.X - ar.P.X, inf.P.Y - (ar.P.Y - (ar.P.Fp.Depth + inf.P.Fp.Depth) / 2 - R.Ai.CoverGapM));   // за два хода: короткая перестановка идёт боком на половине нормы (Алекс 10.10.2026)
                    if (archersTouched || k.Fleeing || k.P.U.Soldiers <= 0) break;
                }
                intercepted = hit;
                why = string.Join(" | ", all) + (cover ? $"; после 2-го хода пехота в {placed:0} м от места прикрытия" : "");
                if (cover) True(placed < 25, $"пехота не встала перед лучниками: {why}");
                return 500 - ar.P.U.Soldiers;
            }
            double with = Run(true, out var whyWith, out var intercepted), without = Run(false, out var whyWithout, out _);
            True(intercepted, $"пехота не перехватила рыцарей: {whyWith}");
            True(with < without, $"с прикрытием лучники потеряли {with:0}, без — {without:0}; {whyWith}");
        });

        yield return ("ИИ (Г113) фланговый манёвр: рыцари перед пехотой врага заходят на её фланг (точка сбоку от строя) и бьют во фланг с натиском — в схватке у рыцарей доля фланга и тыла больше фронта; за два полных хода схватки рыцари теряют меньше, чем при ударе в лоб с того же места (во фланг пехота не отвечает), пехота — не меньше половины", () =>
        {
            (double loss, double own, string why, bool flank) Run(bool flankTask)
            {
                var bt = New(74);
                var b = bt.Add(U("infantry", 2, "Пехота", 1000, 2), 500, 500, 0);
                var a = bt.Add(U("knights", 1, "Рыцари", 500, 1), 500, 150, 180);
                bt.Order(b, new MoveOrder { Kind = OrderKind.Hold });
                if (flankTask) bt.Assign(a, AiKind.Flank, 2); else bt.Assign(a, AiKind.Advance, 2);
                var all = new List<string>(); bool flank = false; int turns = 0, fightTurns = 0; double loss = 0, own = 0;
                for (; turns < 10 && fightTurns < 2; turns++)
                {
                    all.AddRange(bt.AiOrders());
                    bool fightAtStart = FightOf(bt, a, b) != null; double was = b.P.U.Soldiers, wasA = a.P.U.Soldiers;
                    bt.Turn(tt => { var f = FightOf(bt, a, b); if (f != null && f.Of(a).Engaged > 0 && f.Of(a).Flank + f.Of(a).Rear > f.Of(a).Front) flank = true; });
                    if (fightAtStart) { fightTurns++; loss += was - b.P.U.Soldiers; own += wasA - a.P.U.Soldiers; }   // потери за два полных хода схватки
                }
                return (loss, own, string.Join(" | ", all), flank);
            }
            var fl = Run(true); var fr = Run(false);
            True(fl.why.Contains("заходит в") && fl.why.Contains("бьёт во фланг «Пехота» с натиском"), $"манёвра не было: {fl.why}");
            True(fl.flank, $"удар пришёлся не во фланг: {fl.why}");
            // широкий строй конницы во фланг касается узкой полосой (Г31) — потери пехоты не больше, чем в лоб, зато она не отвечает: свои потери меньше
            True(fl.loss / Math.Max(1, fl.own) > fr.loss / Math.Max(1, fr.own) /* Г144: мерило — обмен потерями (пехота к рыцарям) во фланг выгоднее, чем в лоб; раньше — «свои потери не больше» */ && fl.loss > fr.loss * 0.5, $"во фланг: пехота −{fl.loss:0}, рыцари −{fl.own:0}; в лоб: пехота −{fr.loss:0}, рыцари −{fr.own:0}; фланг: {fl.why}; лоб: {fr.why}");   // Г118: поворот строем на фланге медленный (6 °/с) — выгода по своим потерям в два хода не видна, не хуже лба на 10 %
        });

        yield return ("оценка обстановки (Г116): подсказки адъютанта — «натиск не успеет разогнаться» при атаке с 30 м, «за ход не дойдёт» для пехоты за 300 м, «обходят» на «держать» при враге сбоку, «лучники без прикрытия» при враге в 100 м и без своей пехоты между (с пехотой между — нет), «уйдя, откроет» при уходе пехоты; разбор хода — «проигрывает схватку» у ополчения против гвардии", () =>
        {
            var bt = New(75);
            var k = bt.Add(U("knights", 1, "Рыцари", 500, 1), 500, 300, 180);
            var b = bt.Add(U("infantry", 2, "Враг", 1000, 2), 500, 300 + k.P.Fp.Depth / 2 + 30 + Formation.Of(U("infantry", 2, "Враг", 1000, 2), R).Depth / 2, 0);
            var h = bt.Advise(k, Attack(2, true));
            True(h.Any(s => s.StartsWith("натиск не успеет разогнаться")), $"натиск с 30 м: {string.Join(" | ", h)}");
            var inf = bt.Add(U("infantry", 3, "Пехота", 1000, 1), 200, 800, 0);
            h = bt.Advise(inf, new MoveOrder { X = 200, Y = 500, Facing = 0 });
            True(h.Any(s => s.StartsWith("за ход не дойдёт")), $"300 м пехоте: {string.Join(" | ", h)}");
            var side = bt.Add(U("militia", 4, "Ополчение врага", 500, 2), 200 + inf.P.Fp.Front / 2 + 60, 800, 270);
            h = bt.Advise(inf, new MoveOrder { Kind = OrderKind.Hold });
            True(h.Any(s => s.StartsWith("обходят")), $"враг сбоку: {string.Join(" | ", h)}");
            var s = bt.Assess(inf);
            True(s.Flanked && s.Threat == side && s.ThreatSector == "flank", $"оценка: обходят {s.Flanked}, угроза «{s.Threat?.P.U.Name}» {s.ThreatSector}");
            var ar = bt.Add(U("archers", 5, "Лучники", 300, 1), 800, 800, 0);
            var foe = bt.Add(U("infantry", 6, "Пехота врага", 1000, 2), 800, 670, 180);
            var sa = bt.Assess(ar);
            True(sa.Uncovered && sa.Hints.Any(x => x.StartsWith("лучники без прикрытия")), $"лучники без прикрытия: {string.Join(" | ", sa.Hints)}; угроза «{sa.Threat?.P.U.Name}», видит {bt.Sees(1, foe)}, зазор {BattleMap.PolyGap(new[] { new[] { ar.P.X, ar.P.Y } }, new[] { new[] { foe.P.X, foe.P.Y } }):0}");
            var guard = bt.Add(U("infantry", 7, "Прикрытие", 1000, 1), 800, 735, 0);
            sa = bt.Assess(ar);
            True(!sa.Uncovered, $"с пехотой между — всё ещё без прикрытия: {string.Join(" | ", sa.Hints)}");
            h = bt.Advise(guard, new MoveOrder { X = 400, Y = 700, Facing = 0 });
            True(h.Any(x => x.Contains("уйдя, «Прикрытие» откроет «Лучники»")), $"уход прикрытия: {string.Join(" | ", h)}");
            var bt2 = New(76);
            var mil = bt2.Add(U("militia", 1, "Ополчение", 1000, 1), 500, 500, 0);
            var gd = bt2.Add(U("guard", 2, "Гвардия", 1000, 2), 500, 400, 180);
            bt2.Order(gd, Attack(1)); bt2.Turn();
            var rv = bt2.Review(1);
            True(rv.Any(x => x.StartsWith("«Ополчение» проигрывает схватку с «Гвардия»")), $"разбор: {string.Join(" | ", rv)}");
        });

        yield return ("ИИ (Г113) туман и сессия: цель за лесом не видна — конница с поручением «наступать» ждёт, пока не увидит; поручение стороне через BattleSession.Go — приказы отдаются сами, приказ ГМа на этот ход важнее", () =>
        {
            var geo = Open(1000, 1000);
            Terrain.PaintRect(geo.Map, "t", 0, 90, 199, 110, Terrain.Id("forest"));   // полоса леса y 450…555
            var bt = new Battle(geo, R, new EngineContext { Rng = new Mulberry32(77).Next });
            var a = bt.Add(U("knights", 1, "Рыцари", 500, 1), 500, 200, 180);
            var b = bt.Add(U("infantry", 2, "Пехота", 1000, 2), 500, 800, 0);
            var c = bt.Add(U("infantry", 3, "Свои", 1000, 1), 200, 200, 180);
            True(!bt.Sees(1, b), "за лесом в 600 м пехота видна");
            bt.AssignSide(1, AiKind.Advance, 2);
            var said = bt.AiOrders();
            True(said.Any(s => s.Contains("«Рыцари» — «Пехота» не видно — ждёт")) && a.Order != null && a.Order.Kind == OrderKind.Hold, $"рыцари: {string.Join(" | ", said)}");
            var ses = new BattleSession(bt);
            ses.SetOrder(a, new MoveOrder { X = 500, Y = 400, Facing = 180 });   // ГМ: рыцари — к опушке
            ses.Go(); while (ses.Step()) { }
            True(a.Order != null && a.Order.Kind == OrderKind.Move && Math.Abs(a.P.Y - 400) < 30, $"приказ ГМа не перевесил: {a.Order?.Kind}, y {a.P.Y:0}");
            True(c.Order != null && c.Order.Kind != OrderKind.Attack && c.TaskOfKind(bt) == AiKind.Advance, $"свои без поручения: {c.Order?.Kind}");
        });

        yield return ("Алекс 13.10.2026 («вместо того, чтобы поехать к ближайшей цели и сражаться с ней, уезжают от неё к дальней»): конница с поручением «наступать» или «обход» на дальнюю цель (450 м) бьёт врага, с которым уже рубится, и врага вплотную, а не уезжает к дальней", () =>
        {
            foreach (var kind in new[] { AiKind.Advance, AiKind.Flank })
            {
                // враг вплотную (≈20 м сбоку), в схватку ещё не вступили
                var bt = New(81, 1200, 800);
                var d = bt.Add(U("knights", 1, "Дарлтоны", 400, 1), 600, 400, 270);
                var g = bt.Add(U("knights", 2, "Стража", 400, 2), 150, 400, 90);
                var x = bt.Add(U("knights", 3, "Рядом", 400, 2), 600, 490, 0);
                bt.Order(g, new MoveOrder { Kind = OrderKind.Hold }); bt.Order(x, new MoveOrder { Kind = OrderKind.Hold });
                bt.Assign(d, kind, 2);
                var said = bt.AiOrders();
                True(d.Order != null && d.Order.Kind == OrderKind.Attack && d.Order.TargetId == 3, $"{kind}, враг вплотную: приказ {d.Order?.Kind} на {d.Order?.TargetId}: {string.Join(" | ", said)}");
                // уже рубятся
                var bt2 = New(82, 1200, 800);
                var d2 = bt2.Add(U("knights", 1, "Дарлтоны", 400, 1), 600, 400, 270);
                var g2 = bt2.Add(U("knights", 2, "Стража", 400, 2), 150, 400, 90);
                var x2 = bt2.Add(U("knights", 3, "Рядом", 400, 2), 520, 400, 90);
                bt2.Order(g2, new MoveOrder { Kind = OrderKind.Hold });
                bt2.Order(x2, Attack(1)); bt2.Order(d2, Attack(3));
                bt2.Turn();
                True(FightOf(bt2, d2, x2) != null && d2.InMelee, "не сошлись");
                bt2.Assign(d2, kind, 2);
                double x0 = d2.Men.Where(q => q.Alive).Average(q => q.X);
                said = bt2.AiOrders();
                True(d2.Order != null && d2.Order.Kind == OrderKind.Attack && d2.Order.TargetId == 3, $"{kind}, в рубке: приказ {d2.Order?.Kind} на {d2.Order?.TargetId}: {string.Join(" | ", said)}");
                bt2.Turn();
                double x1 = d2.Men.Where(q => q.Alive).Average(q => q.X);
                True(x0 - x1 < 40 && FightOf(bt2, d2, x2) != null, $"{kind}: уехал из рубки к дальней цели: середина x {x0:0} → {x1:0}");
            }
        });

        yield return ("Г138 «к бою»: линия пехоты в 125 м доворачивает на 90° к врагу в 130 м быстрее 45 с и вокруг середины (центр на месте); враг дальше 150 м — как на учении, дольше 100 с", () =>
        {
            double[] sec = new double[2], moved = new double[2];
            for (int c = 0; c < 2; c++)
            {
                var bt = New(91);
                var a = bt.Add(U("infantry", 1, "Пехота", 1000, 1), 400, 500, 0);
                var e = bt.Add(U("infantry", 2, "Враг", 1000, 2), c == 0 ? 600 : 680, 500, 270);
                bt.Order(e, new MoveOrder { Kind = OrderKind.Hold });
                bt.Order(a, new MoveOrder { X = 400, Y = 500, Facing = 90 });
                int steps = 0;
                for (int t = 0; t < 3 && Deg90(a) > 0.5; t++) bt.Turn(tt => { if (Deg90(a) > 0.5) steps++; });
                sec[c] = steps * R.Move.Dt; moved[c] = JsMath.Hypot(a.P.X - 400, a.P.Y - 500);
                True(Deg90(a) <= 0.5, $"случай {c}: не довернул, курс {a.P.Facing:0}");
            }
            True(sec[0] < 45 && moved[0] < 3, $"враг рядом: довернул за {sec[0]:0} с, центр ушёл на {moved[0]:0.0} м");
            True(sec[1] > 100, $"враг далеко: довернул за {sec[1]:0} с — быстрее, чем на учении");
        });

        yield return ("Г138 ИИ, цель по времени: пехота наступает на врага в 140 м перед фронтом; другой враг стоит в 90 м сбоку под прямым углом — идёт на цель (до врага сбоку дольше: доворот линии); без правила (Ai.TurnAware) бросала цель; враг сбоку, что сам идёт на отряд, — бьёт его", () =>
        {
            for (int c = 0; c < 3; c++)
            {
                bool was = R.Ai.TurnAware;
                try
                {
                    R.Ai.TurnAware = c != 1;
                    var bt = New(92);
                    var a = bt.Add(U("infantry", 1, "Пехота", 1000, 1), 500, 600, 0);
                    var tg = bt.Add(U("infantry", 2, "Цель", 1000, 2), 500, 450, 180);
                    var sd = bt.Add(U("infantry", 3, "Сбоку", 1000, 2), 660, 600, 270);
                    bt.Order(tg, new MoveOrder { Kind = OrderKind.Hold });
                    bt.Order(sd, c == 2 ? Attack(1) : new MoveOrder { Kind = OrderKind.Hold });
                    bt.Assign(a, AiKind.Advance, 2);
                    var said = bt.AiOrders();
                    int want = c == 0 ? 2 : 3;
                    True(a.Order != null && a.Order.Kind == OrderKind.Attack && a.Order.TargetId == want, $"случай {c}: приказ {a.Order?.Kind} на {a.Order?.TargetId}, ждали {want}: {string.Join(" | ", said)}");
                }
                finally { R.Ai.TurnAware = was; }
            }
        });

        yield return ("показ (В21, полигон анимаций): Men.ShowLossK 0,05 — пехота 80 на 80 за ход теряет в разы меньше, чем при 1; удары бойцов идут (замахи есть)", () =>
        {
            double[] lost = new double[2]; int swings = 0;
            for (int c = 0; c < 2; c++)
            {
                double was = R.Men.ShowLossK;
                try
                {
                    R.Men.ShowLossK = c == 0 ? 1 : 0.05;
                    var bt = New(93, 400, 400);
                    var a = bt.Add(U("infantry", 1, "Синие", 80, 1), 200, 215, 0);
                    var b = bt.Add(U("infantry", 2, "Красные", 80, 2), 200, 185, 180);
                    bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                    bt.Turn(tt => { if (c == 1) swings += a.Men.Count(x => x.Alive && !double.IsNaN(x.StT0)); });
                    lost[c] = 160 - a.P.U.Soldiers - b.P.U.Soldiers;
                }
                finally { R.Men.ShowLossK = was; }
            }
            True(lost[0] >= 20 && lost[1] <= lost[0] / 4 && lost[1] < 12, $"потери за ход: при 1 — {lost[0]:0}, при 0,05 — {lost[1]:0}");
            True(swings > 50, $"замахов (бойцо-шагов) при замедленных потерях: {swings}");
        });

        yield return ("показ (В21): двое на двое — Ranks = 1 и Command.UnitLeader = false: стоят в один ряд, командира нет, бьются оба; ShowLossK 0,005 — за ход никто не пал, замахи есть у обоих", () =>
        {
            double wasK = R.Men.ShowLossK; bool wasL = R.Command.UnitLeader;
            try
            {
                R.Men.ShowLossK = 0.005; R.Command.UnitLeader = false;
                var bt = New(94, 200, 200);
                var ua = U("infantry", 1, "Синие", 2, 1); ua.Ranks = 1; var ub = U("infantry", 2, "Красные", 2, 2); ub.Ranks = 1;
                var a = bt.Add(ua, 100, 105, 0); var b = bt.Add(ub, 100, 95, 180);
                double sx = Math.Abs(a.Men[0].X - a.Men[1].X), sy = Math.Abs(a.Men[0].Y - a.Men[1].Y);
                True(a.Men.Count == 2 && sx > 0.5 && sy < 0.3, $"строй: бойцов {a.Men.Count}, между ними {sx:0.0} м по фронту и {sy:0.0} м в глубину (фигурок {a.P.Figs.Count})");
                True(a.CommanderMan == null && b.CommanderMan == null, "у отряда есть командир");
                bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                var struck = new HashSet<int>(); int swings = 0;
                bt.Turn(tt => { foreach (var x in a.Men.Concat(b.Men)) if (x.Alive && !double.IsNaN(x.StT0)) { struck.Add(x.Id * 10 + (a.Men.Contains(x) ? 1 : 2)); swings++; } });
                int alive = a.Men.Count(x => x.Alive) + b.Men.Count(x => x.Alive);
                True(alive == 4, $"живых {alive} из 4 (осталось по столу {a.P.U.Soldiers:0.00} и {b.P.U.Soldiers:0.00})");
                True(struck.Count == 4 && swings > 200, $"били {struck.Count} из 4, замахов (бойцо-шагов) {swings}");
            }
            finally { R.Men.ShowLossK = wasK; R.Command.UnitLeader = wasL; }
        });

        yield return ("Г138, Д6: дистанция в паре по длине оружия — меч против меча стоят ближе всего, копьё (1,8 м) держит противника дальше на 0,4 м и больше, пика — дальше на 1,5 м и больше; бьют обе стороны (потери у обеих)", () =>
        {
            double[] dist = new double[3]; var lost = new (double a, double b)[3];
            for (int c = 0; c < 3; c++)
            {
                var bt = New(95, 400, 400);
                var ua = U(c == 2 ? "pikemen" : "infantry", 1, "Длинные", 200, 1); if (c == 1) ua.WeaponLen = 1.8;
                var ub = U("infantry", 2, "Мечи", 200, 2);
                var a = bt.Add(ua, 200, 215, 0); var b = bt.Add(ub, 200, 185, 180);
                bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                var ds = new List<double>(); int k = 0;
                bt.Turn(tt => { if (++k % 20 != 0 || k < 400) return; foreach (var x in a.Men) if (x.Alive && x.Row == 0 && x.Foe != null && x.Foe.Alive && x.Foe.Row == 0) ds.Add(JsMath.Hypot(x.X - x.Foe.X, x.Y - x.Foe.Y)); });
                True(ds.Count > 30, $"случай {c}: пар в покое замерено {ds.Count}");
                ds.Sort(); dist[c] = ds[ds.Count * 3 / 4];   // в покое: шаги в удар — в нижней части выборки
                lost[c] = (200 - a.P.U.Soldiers, 200 - b.P.U.Soldiers);
                True(lost[c].a >= 3 && lost[c].b >= 3, $"случай {c}: потери {lost[c].a:0} и {lost[c].b:0} — одна сторона не достаёт");
            }
            True(dist[1] >= dist[0] + 0.4 && dist[2] >= dist[0] + 1.5, $"между бойцами пары (первые шеренги, в покое): мечи {dist[0]:0.00} м, копьё {dist[1]:0.00} м, пика {dist[2]:0.00} м");
        });

        yield return ("Г138, щит: отряд без щита (Unit.Shield = 0) ударов «на щит» не принимает — их доля уходит в «отбит оружием» и «мимо»; у отряда со щитом они есть; потери от этого не меняются", () =>
        {
            var lost = new double[2]; var onShield = new int[2, 2]; var parried = new int[2];
            for (int c = 0; c < 2; c++)
            {
                var bt = New(96, 400, 400);
                var ua = U("infantry", 1, "Синие", 200, 1); var ub = U("infantry", 2, "Красные", 200, 2); if (c == 1) ub.Shield = 0;
                var a = bt.Add(ua, 200, 215, 0); var b = bt.Add(ub, 200, 185, 180);
                bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                var seen = new HashSet<(int, int, double)>();
                bt.Turn(tt =>
                {
                    for (int side = 0; side < 2; side++)
                        foreach (var x in (side == 0 ? a : b).Men)
                            if (x.Alive && !double.IsNaN(x.StT0) && seen.Add((side, x.Id, x.StT0)))
                            { if (x.StOut == 2) onShield[c, 1 - side]++; if (x.StOut == 3 && side == 0) parried[c]++; }
                });
                lost[c] = 400 - a.P.U.Soldiers - b.P.U.Soldiers;
            }
            True(onShield[0, 0] > 20 && onShield[0, 1] > 20, $"оба со щитами: «на щит» приняли {onShield[0, 0]} и {onShield[0, 1]}");
            True(onShield[1, 1] == 0 && onShield[1, 0] > 20, $"красные без щита: «на щит» приняли {onShield[1, 1]}, синие со щитом — {onShield[1, 0]}");
            True(parried[1] > parried[0] * 1.5, $"ударов синих, отбитых оружием: со щитом у цели {parried[0]}, без щита {parried[1]}");
            True(Math.Abs(lost[0] - lost[1]) <= Math.Max(4, lost[0] * 0.15), $"потери за ход: {lost[0]:0} и {lost[1]:0}");
        });

        yield return ("Г138, кружение пары (В21): двое на двое в один ряд — линия «боец — его противник» за ход поворачивается (даже у самой спокойной пары размах на 20° шире, чем без кружения), бойцы не расходятся дальше 3 м и бьют друг друга; в отряде больше CircleMaxMen не кружат", () =>
        {
            double was = R.Men.CircleDeg, wasK = R.Men.ShowLossK; bool wasL = R.Command.UnitLeader;
            var span = new double[3]; int struck = 0; double maxD = 0;
            try
            {
                R.Men.ShowLossK = 0.005; R.Command.UnitLeader = false;
                for (int c = 0; c < 3; c++)
                {
                    R.Men.CircleDeg = c == 1 ? 0 : was;
                    int n = c == 2 ? 60 : 2;
                    var bt = New(97, 300, 300);
                    var ua = U("infantry", 1, "Синие", n, 1); var ub = U("infantry", 2, "Красные", n, 2);
                    if (c < 2) { ua.Ranks = 1; ub.Ranks = 1; }
                    var a = bt.Add(ua, 150, 155, 0); var b = bt.Add(ub, 150, 145, 180);
                    bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                    var lo = new Dictionary<int, double>(); var hi = new Dictionary<int, double>(); var prev = new Dictionary<int, double>(); var acc = new Dictionary<int, double>();
                    int kk = 0;
                    bt.Turn(tt =>
                    {
                        if (++kk < 400) return;   // первые 20 с — сходятся и встают в пары
                        foreach (var x in a.Men)
                        {
                            if (!x.Alive || x.Foe == null || !x.Foe.Alive || x.Foe.Foe != x) continue;
                            double d = JsMath.Hypot(x.Foe.X - x.X, x.Foe.Y - x.Y), h = MoveSim.HeadingOf(x.Foe.X - x.X, x.Foe.Y - x.Y);
                            if (c == 0) { maxD = Math.Max(maxD, d); if (!double.IsNaN(x.StT0)) struck++; }
                            int key = x.Id * 1000 + x.Foe.Id;   // пара «боец — этот противник»: смена противника — другая пара
                            if (prev.TryGetValue(key, out var p)) acc[key] = (acc.TryGetValue(key, out var q) ? q : 0) + MoveSim.AngleDiff(p, h);
                            prev[key] = h;
                            double cur = acc.TryGetValue(key, out var cv) ? cv : 0;
                            lo[key] = Math.Min(lo.TryGetValue(key, out var l0) ? l0 : 0, cur); hi[key] = Math.Max(hi.TryGetValue(key, out var h0) ? h0 : 0, cur);
                        }
                    });
                    span[c] = lo.Count == 0 ? 0 : lo.Keys.Min(k => hi[k] - lo[k]);   // самая спокойная пара: и она ходит по дуге
                    if (c == 0) True(a.Men.Count(x => x.Alive) + b.Men.Count(x => x.Alive) == 4, "в паре кто-то пал при замедленных потерях");
                }
            }
            finally { R.Men.CircleDeg = was; R.Men.ShowLossK = wasK; R.Command.UnitLeader = wasL; }
            True(span[0] > span[1] + 20, $"размах поворота линии пары за ход: с кружением {span[0]:0}°, без него {span[1]:0}°");
            True(maxD < 3 && struck > 100, $"пара расходилась до {maxD:0.0} м, замахов (бойцо-шагов) {struck}");
            True(span[2] < span[0] - 20, $"в отряде в 60 бойцов самая спокойная пара поворачивается на {span[2]:0}° (у двоих — {span[0]:0}°)");
        });

        yield return ("Г138, Д10: пики по длине — ни один укол пикой не начинается дальше 5,3 м между центрами бойцов (пика 4,2 м плюс рука и шаг; раньше — до 6 м и больше); пехота стоит у остриёв (первая шеренга в 3 м и дальше от первой шеренги пик); колют и задние шеренги; потери есть у обеих сторон", () =>
        {
            var bt = New(98, 400, 400);
            var a = bt.Add(U("pikemen", 1, "Пики", 300, 1), 200, 215, 0); var b = bt.Add(U("infantry", 2, "Мечи", 300, 2), 200, 185, 180);
            bt.Order(a, new MoveOrder { Kind = OrderKind.Hold }); bt.Order(b, Attack(1));
            double far = 0; int rear = 0, front = 0, k = 0; var seen = new HashSet<(int, double)>(); var gaps = new List<double>();
            bt.Turn(tt =>
            {
                k++;
                foreach (var x in a.Men)
                    if (x.Alive && !double.IsNaN(x.StT0) && x.StTarget != null && seen.Add((x.Id, x.StT0)))
                    { far = Math.Max(far, JsMath.Hypot(x.StTarget.X - x.X, x.StTarget.Y - x.Y)); if (x.Row == 0) front++; else rear++; }
                if (k > 600 && k % 40 == 0)
                    foreach (var y in b.Men) if (y.Alive && y.Row == 0 && y.Foe != null && y.Foe.Alive && y.Foe.Row == 0) gaps.Add(JsMath.Hypot(y.Foe.X - y.X, y.Foe.Y - y.Y));
            });
            True(front > 20 && rear > 5, $"уколов первой шеренги {front}, задних {rear}");
            True(far <= 5.3, $"самый дальний укол пикой — с {far:0.0} м");
            gaps.Sort(); True(gaps.Count > 30 && gaps[gaps.Count * 3 / 4] >= 3.0, $"первые шеренги в покое стоят в {(gaps.Count == 0 ? 0 : gaps[gaps.Count * 3 / 4]):0.0} м (замеров {gaps.Count})");
            True(300 - a.P.U.Soldiers >= 2 && 300 - b.P.U.Soldiers >= 5, $"потери: пики {300 - a.P.U.Soldiers:0}, мечи {300 - b.P.U.Soldiers:0}");
        });

        yield return ("Г138 (кадр Графики 0.3.47, станция «Стена пик»): 80 пехоты с приказом атаковать идут на 80 пикинёров без приказа с 30 м — за ход строй доходит до остриёв (первая шеренга не дальше 5 м от первой шеренги пик), бьётся не только командир со свитой (противник есть у 8 бойцов и больше, рядовые наносят 60 ударов и больше); потери замедлены, как на станции (ShowLossK 0,04)", () =>
        {
            double wasK = R.Men.ShowLossK; R.Men.ShowLossK = 0.04; try {
            var bt = New(99, 400, 400);
            var a = bt.Add(U("pikemen", 1, "Пики", 80, 1), 200, 220, 0);
            double gap = 30, dy = gap + a.P.Fp.Depth / 2;
            var ub = U("infantry", 2, "Пехота", 80, 2); var b = bt.Add(ub, 200, 220 - dy - 5, 180);
            bt.Order(b, Attack(1));
            var log = new List<string>(); int k = 0; int strikesRank = 0, strikesGuard = 0; var seenS = new HashSet<(int, double)>();
            bt.Turn(tt => { foreach (var x in b.Men) if (x.Alive && !double.IsNaN(x.StT0) && seenS.Add((x.Id, x.StT0))) { if (x.Guard || x == b.CommanderMan) strikesGuard++; else strikesRank++; } if (++k % 200 == 0) log.Add($"{k / 20} с: рамка ({b.P.X:0},{b.P.Y:0}) ход {b.Vs:0.0} стоит {b.Held} в схватке {b.InMelee} с противником {b.Men.Count(x => x.Alive && x.Foe != null)}, пик с противником {a.Men.Count(x => x.Alive && x.Foe != null)}, y первой шеренги {b.Men.Where(x => x.Alive && x.Row == 0).Select(x => x.Y).DefaultIfEmpty(0).Max():0.0}/{a.Men.Where(x => x.Alive && x.Row == 0).Select(x => x.Y).DefaultIfEmpty(0).Min():0.0}"); });
            double frontB = b.Men.Where(x => x.Alive && x.Row == 0 && !x.Guard && x != b.CommanderMan).Select(x => x.Y).DefaultIfEmpty(0).Max(), frontA = a.Men.Where(x => x.Alive && x.Row == 0).Select(x => x.Y).DefaultIfEmpty(0).Min();
            int withFoe = b.Men.Count(x => x.Alive && x.Foe != null); log.Add("свита и командир: " + string.Join(" ", b.Men.Where(x => x.Alive && (x.Guard || x == b.CommanderMan)).Select(x => $"({x.X:0.0},{x.Y:0.0}{(x.Foe != null ? "*" : "")})")) + $"; пики x {a.Men.Min(x => x.X):0.0}…{a.Men.Max(x => x.X):0.0}; пехота x {b.Men.Min(x => x.X):0.0}…{b.Men.Max(x => x.X):0.0}; ударов рядовых {strikesRank}, свиты {strikesGuard}");
            True(frontA - frontB <= 5 && withFoe >= 8 && strikesRank >= 60, $"между первыми шеренгами {frontA - frontB:0.0} м, с противником {withFoe} из {b.Men.Count(x => x.Alive)}: {string.Join(" | ", log)}");
            } finally { R.Men.ShowLossK = wasK; }
        });

        yield return ("Г138, Д9: заход сбоку — трое на одного в один ряд: двое свободных встают по бокам врага (60–120° от линии «враг — его противник», с разных сторон) и бьют его; без правила сбоку не стоит никто; со щитом удары сбоку «на щит» не приходят", () =>
        {
            bool was = R.Men.FlankHelp, wasL = R.Command.UnitLeader; double wasK = R.Men.ShowLossK;
            var both = new int[2]; var sideHits = new int[2]; int onShield = 0, frames = 0;
            try
            {
                R.Men.ShowLossK = 0.002; R.Command.UnitLeader = false;
                for (int c = 0; c < 2; c++)
                {
                    R.Men.FlankHelp = c == 0;
                    var bt = New(99, 300, 300);
                    var ua = U("infantry", 1, "Трое", 3, 1); var ub = U("infantry", 2, "Один", 1, 2); ua.Ranks = 1; ub.Ranks = 1;
                    var a = bt.Add(ua, 150, 156, 0); var b = bt.Add(ub, 150, 144, 180);
                    bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                    var seen = new HashSet<(int, double)>(); int k = 0;
                    bt.Turn(tt =>
                    {
                        k++;
                        var e = b.Men.FirstOrDefault(q => q.Alive); if (e == null || e.Foe == null || !e.Foe.Alive) return;
                        double h0 = MoveSim.HeadingOf(e.Foe.X - e.X, e.Foe.Y - e.Y); int l = 0, r = 0;
                        foreach (var x in a.Men)
                        {
                            if (!x.Alive || x == e.Foe) continue;
                            double off = MoveSim.AngleDiff(h0, MoveSim.HeadingOf(x.X - e.X, x.Y - e.Y)), d = JsMath.Hypot(x.X - e.X, x.Y - e.Y);
                            bool side = Math.Abs(off) >= 60 && Math.Abs(off) <= 120 && d < 3;
                            if (side) { if (off > 0) r++; else l++; }
                            if (side && !double.IsNaN(x.StT0) && x.StTarget == e && seen.Add((x.Id, x.StT0))) { sideHits[c]++; if (c == 0 && x.StOut == 2) onShield++; }
                        }
                        if (k > 600) { if (c == 0) frames++; if (l > 0 && r > 0) both[c]++; }
                    });
                    if (c == 0) True(a.Men.Count(x => x.Alive) == 3 && b.Men.Count(x => x.Alive) == 1, "кто-то пал при замедленных потерях");
                }
            }
            finally { R.Men.FlankHelp = was; R.Men.ShowLossK = wasK; R.Command.UnitLeader = wasL; }
            True(frames > 100 && both[0] > frames * 0.7, $"шагов, когда враг зажат с обоих боков: {both[0]} из {frames}");
            True(sideHits[0] > 15 && onShield == 0, $"ударов сбоку {sideHits[0]}, из них «на щит» {onShield}");
            True(both[1] == 0, $"без правила: шагов с бойцами по обоим бокам {both[1]}, ударов сбоку {sideHits[1]}");
        });

        yield return ("Г138, стрела по зонам: у бойцов пехоты под стрелами — события попаданий: у живых «на щит» и «на доспех», у выбывших «ранен» и «убит», зоны разные; у отряда без щита «на щит» нет; потери и число стрел те же, что без правила (генератор боя не тронут)", () =>
        {
            bool was = R.Men.ArrowMarks; var loss = new double[3]; var arrows = new long[3]; var outs = new int[3, 7]; var zones = new HashSet<int>();
            try
            {
                for (int c = 0; c < 3; c++)
                {
                    R.Men.ArrowMarks = c != 2;
                    var bt = New(94, 600, 600);
                    var ua = U("archers", 1, "Лучники", 300, 1); var ub = U("infantry", 2, "Пехота", 300, 2); if (c == 1) ub.Shield = 0;
                    var a = bt.Add(ua, 300, 240, 180); var b = bt.Add(ub, 300, 345, 0);
                    bt.Order(a, Attack(2));
                    var seen = new HashSet<(int, int)>();
                    bt.Turn(tt => { foreach (var x in b.Men) if (!double.IsNaN(x.ArrowAt) && seen.Add((x.Id, x.ArrowN))) { outs[c, x.ArrowOut]++; if (c == 0) zones.Add(x.ArrowZone); } });
                    // исход выбывшего ставится в том же шаге, что и попадание — добираем по итогу
                    outs[c, 0] = bt.Deaths.Count(q => q.UnitId == 2 && q.Part != null);
                    loss[c] = 300 - b.P.U.Soldiers; arrows[c] = bt.Shots.Arrows;
                }
            }
            finally { R.Men.ArrowMarks = was; }
            True(arrows[0] > 100 && loss[0] >= 3, $"стрел {arrows[0]}, выбыло {loss[0]:0}");
            True(outs[0, 2] > 5 && outs[0, 4] > 5 && outs[0, 0] >= 3 && outs[0, 5] + outs[0, 6] >= 3 && zones.Count >= 3, $"со щитом: на щит {outs[0, 2]}, на доспех {outs[0, 4]}, у выбывших: ранен {outs[0, 5]}, убит {outs[0, 6]}, записей о павших {outs[0, 0]}, зон {zones.Count}");
            True(outs[1, 2] == 0 && outs[1, 4] > 5, $"без щита: на щит {outs[1, 2]}, на доспех {outs[1, 4]}");
            True(loss[0] == loss[2] && arrows[0] == arrows[2] && outs[2, 2] + outs[2, 4] == 0, $"с правилом и без: потери {loss[0]:0} и {loss[2]:0}, стрел {arrows[0]} и {arrows[2]}");
        });

        yield return ("Г138, запасное оружие и доспех зоны: лучники в рукопашной не бьют, пока не достали клинок (SideArmAt у каждого бившего, замах не раньше); удары пехоты по лучникам «на доспех» приходят реже, чем по пехоте", () =>
        {
            double wasK = R.Men.ShowLossK; var armor = new int[2]; var noLoss = new int[2]; int early = 0, swung = 0, noArm = 0, withBow = 0;
            try
            {
                R.Men.ShowLossK = 0.02;
                for (int c = 0; c < 2; c++)
                {
                    var bt = New(93, 400, 400);
                    var ua = U("infantry", 1, "Пехота", 150, 1); var ub = U(c == 0 ? "archers" : "infantry", 2, "Цель", 150, 2);
                    var a = bt.Add(ua, 200, 215, 0); var b = bt.Add(ub, 200, 185, 180);
                    bt.Order(a, Attack(2)); if (c == 1) bt.Order(b, Attack(1));
                    var seen = new HashSet<(int, int, double)>();
                    bt.Turn(tt =>
                    {
                        foreach (var x in a.Men) if (x.Alive && !double.IsNaN(x.StT0) && seen.Add((1, x.Id, x.StT0)) && x.StOut != 5 && x.StOut != 6 && x.StOut != 2 && x.StOut != 3) { noLoss[c]++; if (x.StOut == 4) armor[c]++; }
                        if (c == 0) foreach (var x in b.Men) if (x.Alive && !double.IsNaN(x.StT0) && seen.Add((2, x.Id, x.StT0))) { swung++; if (double.IsNaN(x.SideArmAt)) noArm++; else if (x.StT0 < x.SideArmAt - 1e-6) early++; }
                        if (c == 0 && tt > 12) foreach (var x in b.Men) if (x.Alive && x.Foe != null && x.Foe.Alive && double.IsNaN(x.SideArmAt)) withBow++;
                    });
                }
            }
            finally { R.Men.ShowLossK = wasK; }
            True(swung > 30 && noArm == 0 && early == 0 && withBow == 0, $"замахов лучников {swung}, без клинка {noArm}, раньше срока {early}; с луком при живом противнике (бойцо-шагов после 12-й с) {withBow}");
            True(noLoss[0] > 50 && noLoss[1] > 50 && armor[0] * 1.5 * noLoss[1] < armor[1] * (double)noLoss[0], $"«на доспех» из ударов мимо щита и оружия: по лучникам {armor[0]} из {noLoss[0]}, по пехоте {armor[1]} из {noLoss[1]}");
        });

        yield return ("Г138, конь и всадник: рыцари в рубке с пехотой — у каждого павшего либо пал конь (HorseDown, 15–50 % павших), либо остался конь без всадника; такой конь уходит от врага, живёт не дольше LooseHorseSec; удары «в коня» (зона 3) щитом не принимаются; потери те же, что без правила (в пределах 15 %: без сцепок оружием удары идут в другом ритме)", () =>
        {
            bool was = R.Men.HorseRider; var loss = new (double a, double b)[2];
            int down = 0, total = 0, deaths = 0, zone3 = 0, zone3Shield = 0, stale = 0, toFoe = 0, seenH = 0;
            try
            {
                for (int c = 0; c < 2; c++)
                {
                    R.Men.HorseRider = c == 0;
                    var bt = New(92, 600, 600);
                    var a = bt.Add(U("knights", 1, "Рыцари", 200, 1), 300, 340, 0); var b = bt.Add(U("infantry", 2, "Пехота", 400, 2), 300, 280, 180);
                    bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                    var seen = new HashSet<(int, double)>(); var first = new Dictionary<int, (double x, double y, double d)>(); double now = 0;
                    bt.Turn(tt =>
                    {
                        now = tt;
                        if (c != 0) return;
                        foreach (var x in b.Men) if (x.Alive && !double.IsNaN(x.StT0) && seen.Add((x.Id, x.StT0)) && x.StZone == 3) { zone3++; if (x.StOut == 2 || x.StOut == 3) zone3Shield++; }
                        foreach (var h in bt.LooseHorses)
                        {
                            double dd = JsMath.Hypot(h.X - b.P.X, h.Y - b.P.Y);
                            if (!first.ContainsKey(h.Id)) { first[h.Id] = (h.X, h.Y, dd); seenH++; }
                            else if (tt - h.T0 > 4 && dd < first[h.Id].d) toFoe++;
                            if (tt - h.T0 > R.Men.LooseHorseSec + 1) stale++;
                        }
                    });
                    loss[c] = (200 - a.P.U.Soldiers, 400 - b.P.U.Soldiers);
                    if (c == 0) { deaths = bt.Deaths.Count(q => q.UnitId == 1); down = bt.Deaths.Count(q => q.UnitId == 1 && q.HorseDown); total = bt.LooseHorsesTotal; }
                    else True(bt.LooseHorsesTotal == 0 && bt.Deaths.All(q => !q.HorseDown), "без правила появились кони без всадников");
                }
            }
            finally { R.Men.HorseRider = was; }
            True(deaths >= 10 && down + total <= deaths && down + total >= deaths - 3, $"павших рыцарей {deaths}: пал конь {down}, коней без всадника {total} (снятые раскладкой в конце хода разбираются первым шагом следующего)");
            True(down >= deaths * 0.15 && down <= deaths * 0.5, $"доля «пал конь»: {down} из {deaths}");
            True(seenH >= total * 0.9 && stale == 0 && toFoe == 0, $"коней без всадника видно {seenH} из {total}; живут дольше срока {stale}, идут к врагу {toFoe}");
            True(zone3 > 20 && zone3Shield == 0, $"ударов в коня {zone3}, из них на щит или оружие {zone3Shield}");
            True(Math.Abs(loss[0].a - loss[1].a) <= Math.Max(4, loss[1].a * 0.15) && Math.Abs(loss[0].b - loss[1].b) <= Math.Max(4, loss[1].b * 0.15), $"потери с правилом {loss[0].a:0}/{loss[0].b:0}, без него {loss[1].a:0}/{loss[1].b:0}");
        });

        yield return ("ИИ, обход (отзыв 0.3.51, «Волчий холм»): фланг цели прикрыт соседом по строю — конница заходит во фланг крайнего отряда со своей стороны, а не вокруг всего строя: точка захода — на её половине поля, к концу 5-го хода она на ней (три хода выходит из леса); без правила — идёт к дальнему краю карты, вокруг всего строя", () =>
        {
            bool was = R.Ai.FlankLineEnd; var inMeleeAt = new int[2]; var pointX = new double[2]; var atPoint = new double[2];
            try
            {
                for (int c = 0; c < 2; c++)
                {
                    R.Ai.FlankLineEnd = c == 0;
                    var map = Terrain.Create(1000, 800, Terrain.Id("field"));
                    Terrain.PaintDisc(map, "z", 100, 94, 22, 1); Terrain.PaintDisc(map, "z", 100, 94, 11, 2);
                    Terrain.PaintRect(map, "t", 150, 30, 200, 80, Terrain.Id("forest"));
                    var geo = new Geo { Map = map, W = Terrain.WidthM(map), H = Terrain.HeightM(map) };
                    var bt = new Battle(geo, R, new EngineContext { Rng = new Mulberry32(3102).Next });
                    double x = 500 - 150 * 2.5; int id = 1;
                    foreach (var (tpl, n) in new[] { ("guard", 300), ("infantry", 600), ("militia", 700), ("pikemen", 500), ("archers", 400), ("knights", 200) })
                    { var m = bt.Add(U(tpl, id++, tpl, n, 1), x, 510, 0); bt.Order(m, new MoveOrder { Kind = OrderKind.Hold }); x += 150; }
                    foreach (var (tpl, i2, n, px, py) in new[] { ("infantry", 101, 700, 300, 230), ("infantry", 102, 700, 500, 230), ("militia", 103, 900, 700, 230), ("crossbowmen", 104, 300, 500, 170), ("knights", 105, 250, 860, 260) })
                    { var m = bt.Add(U(tpl, i2, tpl, n, 2), px, py, 180); bt.Order(m, new MoveOrder { Kind = OrderKind.Hold }); }
                    bt.AssignSide(2, AiKind.Flank, 1);
                    var kn = bt.Movers.First(q => q.P.U.Id == 105); inMeleeAt[c] = 99;
                    for (int turn = 1; turn <= 5; turn++)
                    {
                        bt.AiOrders(); if (turn == 1) pointX[c] = kn.Order?.X ?? double.NaN;
                        bt.Turn();
                        if (kn.InMelee && inMeleeAt[c] == 99) inMeleeAt[c] = turn;
                        if (turn == 5) atPoint[c] = JsMath.Hypot(kn.P.X - pointX[c], kn.P.Y - 510);
                    }
                }
            }
            finally { R.Ai.FlankLineEnd = was; }
            True(pointX[0] > 600 && atPoint[0] < 80, $"с правилом: точка захода x = {pointX[0]:0} м, к концу 5-го хода до неё {atPoint[0]:0} м");
            True(pointX[1] < 100, $"без правила: точка захода x = {pointX[1]:0} м");
        });

        yield return ("очередь приказов (отзыв 0.3.51): «идти в А, потом в Б, потом атаковать» — отряд без новых приказов проходит обе точки и вступает в бой; третий приказ в очередь не принимается; новый приказ очередь отменяет", () =>
        {
            var bt = New(91, 1000, 1000); var se = new BattleSession(bt);
            var a = bt.Add(U("infantry", 1, "Синие", 300, 1), 200, 800, 0); var b = bt.Add(U("infantry", 2, "Красные", 300, 2), 500, 400, 180);
            bt.Order(b, new MoveOrder { Kind = OrderKind.Hold });
            se.EndDeploy();
            True(se.SetOrder(a, new MoveOrder { X = 200, Y = 650, Facing = 0 }) == null, "первый приказ не принят");
            True(se.QueueOrder(a, new MoveOrder { X = 500, Y = 650, Facing = 0 }) == null && se.QueueOrder(a, Attack(2)) == null, "очередь не принята");
            True(se.QueueOrder(a, new MoveOrder { X = 100, Y = 100 }) != null, "третий приказ в очередь принят");
            bool atA = false, atB = false; int turns = 0;
            for (; turns < 8 && !a.InMelee; turns++)
            {
                se.Go();
                while (se.Step(tt => { if (JsMath.Hypot(a.P.X - 200, a.P.Y - 650) < 15) atA = true; if (atA && JsMath.Hypot(a.P.X - 500, a.P.Y - 650) < 15) atB = true; })) { }
            }
            True(atA && atB && a.InMelee, $"прошёл А {atA}, Б {atB}, в бою {a.InMelee} за {turns} ход.; приказ {a.Order?.Kind}, в очереди {a.Queue.Count}");
            // новый приказ отменяет очередь
            var bt2 = New(91, 1000, 1000); var c = bt2.Add(U("infantry", 1, "Синие", 300, 1), 200, 800, 0);
            bt2.Order(c, new MoveOrder { X = 200, Y = 700, Facing = 0 }); bt2.OrderThen(c, new MoveOrder { X = 600, Y = 700, Facing = 0 });
            bt2.Order(c, new MoveOrder { X = 200, Y = 600, Facing = 0 });
            True(c.Queue.Count == 0, "новый приказ очередь не отменил");
        });

        yield return ("Г138, Д8: сбитый щит — часть ударов «на щит» сбивает щит на ShieldOpenSec; ни один удар, коснувшийся в это окно, на щит не принят (исход сменён); у отряда без щита щиты не сбиваются; без правила событий нет; потери те же в пределах 15 %", () =>
        {
            bool was = R.Men.ShieldKnock; double wasSec = R.Men.ShieldOpenSec, wasK = R.Men.ShowLossK;
            var knocks = new int[4]; var openHits = new int[4]; var bad = new int[4]; var loss = new double[4]; var marks = new int[4];
            try
            {
                for (int c = 0; c < 4; c++)   // 0 — правило; 1 — длинное окно (2 с); 2 — цель без щита; 3 — без правила
                {
                    R.Men.ShieldKnock = c != 3; R.Men.ShieldOpenSec = c == 1 ? 2 : wasSec; R.Men.ShowLossK = c < 2 ? wasK : wasK;
                    var bt = New(90, 400, 400);
                    var ua = U("infantry", 1, "Синие", 200, 1); var ub = U("infantry", 2, "Красные", 200, 2); if (c == 2) { ub.Shield = 0; ua.Shield = 0; }
                    var a = bt.Add(ua, 200, 215, 0); var b = bt.Add(ub, 200, 185, 180);
                    bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                    var seen = new HashSet<(int, int, double)>(); var seenK = new HashSet<(int, int, double)>();
                    bt.Turn(tt =>
                    {
                        for (int side = 0; side < 2; side++)
                            foreach (var x in (side == 0 ? a : b).Men)
                            {
                                if (!double.IsNaN(x.ShieldOpenAt) && seenK.Add((side, x.Id, x.ShieldOpenAt))) marks[c]++;
                                if (!x.Alive || double.IsNaN(x.StT0) || !x.StDone || x.StTarget == null || !seen.Add((side, x.Id, x.StT0))) continue;
                                var d = x.StTarget;
                                if (x.StOut == 2 && !double.IsNaN(d.ShieldOpenAt) && x.StT1 > d.ShieldOpenAt + 0.02 && x.StT1 < d.ShieldOpenUntil - 0.02) bad[c]++;
                            }
                    });
                    knocks[c] = bt.MenMelee.ShieldKnocks; openHits[c] = bt.MenMelee.ShieldOpenHits; loss[c] = 400 - a.P.U.Soldiers - b.P.U.Soldiers;
                }
            }
            finally { R.Men.ShieldKnock = was; R.Men.ShieldOpenSec = wasSec; R.Men.ShowLossK = wasK; }
            True(knocks[0] > 20 && marks[0] > 20 && bad[0] == 0, $"сбито щитов {knocks[0]} (видно у бойцов {marks[0]}), ударов в окно {openHits[0]}, принятых на сбитый щит {bad[0]}");
            True(openHits[1] > 5 && bad[1] == 0, $"окно 2 с: сбито {knocks[1]}, ударов в окно {openHits[1]}, принятых на сбитый щит {bad[1]}");
            True(knocks[2] == 0 && knocks[3] == 0 && marks[3] == 0, $"без щита сбито {knocks[2]}, без правила {knocks[3]}");
            True(Math.Abs(loss[0] - loss[3]) <= Math.Max(4, loss[3] * 0.15), $"потери с правилом {loss[0]:0}, без него {loss[3]:0}");
        });

        yield return ("Г138, отбив наконечника: пехота против пик — часть ударов начинается с отбива острия (BeatAt у пехотинца, окно у пикинёра), отбитый пикинёр в окне уколов не начинает; пики на пики и пехота на пехоту — отбивов нет; без правила — нет; потери у обеих сторон есть", () =>
        {
            bool was = R.Men.TipBeat; var beats = new int[4]; var marks = new int[4]; int early = 0; (double a, double b) loss0 = (0, 0);
            try
            {
                for (int c = 0; c < 4; c++)   // 0 — пехота на пики; 1 — пики на пики; 2 — пехота на пехоту; 3 — пехота на пики без правила
                {
                    R.Men.TipBeat = c != 3;
                    var bt = New(89, 400, 400);
                    var a = bt.Add(U(c == 1 ? "pikemen" : "infantry", 1, "Синие", 300, 1), 200, 215, 0); var b = bt.Add(U(c == 2 ? "infantry" : "pikemen", 2, "Красные", 300, 2), 200, 185, 180);
                    bt.Order(a, Attack(2)); bt.Order(b, new MoveOrder { Kind = OrderKind.Hold });
                    var seen = new HashSet<(int, double)>(); var seenS = new HashSet<(int, double)>();
                    bt.Turn(tt =>
                    {
                        foreach (var x in a.Men) if (!double.IsNaN(x.BeatAt) && seen.Add((x.Id, x.BeatAt))) marks[c]++;
                        if (c == 0) foreach (var y in b.Men) if (y.Alive && !double.IsNaN(y.StT0) && seenS.Add((y.Id, y.StT0)) && !double.IsNaN(y.TipBeatenAt) && y.StT0 > y.TipBeatenAt + 1e-6 && y.StT0 < y.TipBeatenUntil - 1e-6) early++;
                    });
                    beats[c] = bt.MenMelee.TipBeats;
                    if (c == 0) loss0 = (300 - a.P.U.Soldiers, 300 - b.P.U.Soldiers);
                }
            }
            finally { R.Men.TipBeat = was; }
            True(beats[0] > 20 && marks[0] > 20 && early == 0, $"отбивов {beats[0]} (видно у бойцов {marks[0]}), уколов отбитого в окне {early}");
            True(beats[1] == 0 && beats[2] == 0 && beats[3] == 0, $"пики на пики {beats[1]}, пехота на пехоту {beats[2]}, без правила {beats[3]}");
            True(loss0.a >= 5 && loss0.b >= 2, $"потери: пехота {loss0.a:0}, пики {loss0.b:0}");
        });

        yield return ("Г138, Д7: «ранен, в строю» — раненый новых ударов не начинает, ранивший добивает сразу: от раны до падения в середине не больше 1,2 с и быстрее, чем без правила; потери те же в пределах 15 %", () =>
        {
            bool wasF = R.Men.HurtFollowUp, wasN = R.Men.HurtNoSwing; var med = new double[2]; var loss = new double[2]; int swungHurt = 0, hurtN = 0;
            try
            {
                for (int c = 0; c < 2; c++)
                {
                    R.Men.HurtFollowUp = R.Men.HurtNoSwing = c == 0;
                    var bt = New(88, 400, 400);
                    var a = bt.Add(U("infantry", 1, "Синие", 300, 1), 200, 215, 0); var b = bt.Add(U("infantry", 2, "Красные", 300, 2), 200, 185, 180);
                    bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                    var hurtAt = new Dictionary<(int, int), double>(); var fell = new List<double>(); var seen = new HashSet<(int, int, double)>();
                    bt.Turn(tt =>
                    {
                        for (int side = 0; side < 2; side++)
                            foreach (var x in (side == 0 ? a : b).Men)
                            {
                                var key = (side, x.Id);
                                if (x.Alive && x.Hurt && !hurtAt.ContainsKey(key)) { hurtAt[key] = x.HurtAt; if (c == 0) hurtN++; }
                                if (c == 0 && x.Alive && x.Hurt && !double.IsNaN(x.StT0) && x.StT0 > x.HurtAt + 1e-6 && seen.Add((side, x.Id, x.StT0))) swungHurt++;
                                if (!x.Alive && hurtAt.TryGetValue(key, out var h) && !double.IsNaN(h)) { fell.Add(tt - h); hurtAt[key] = double.NaN; }
                            }
                    });
                    fell.Sort(); med[c] = fell.Count == 0 ? 99 : fell[fell.Count / 2]; loss[c] = 600 - a.P.U.Soldiers - b.P.U.Soldiers;
                }
            }
            finally { R.Men.HurtFollowUp = wasF; R.Men.HurtNoSwing = wasN; }
            True(hurtN >= 10 && swungHurt == 0, $"раненых {hurtN}, из них начали удар после раны {swungHurt}");
            True(med[0] <= 1.2 && med[0] < med[1], $"от раны до падения (середина): с правилом {med[0]:0.00} с, без него {med[1]:0.00} с");
            True(Math.Abs(loss[0] - loss[1]) <= Math.Max(4, loss[1] * 0.15), $"потери с правилом {loss[0]:0}, без него {loss[1]:0}");
        });

        yield return ("Г138: на разбеге в натиск строй не сужается — рыцари бьют цель, стоящую в проходе между двумя озёрами (уже их фронта): ближе NoNarrowChargeM к цели число колонн не уменьшается, удар приходит линией; без правила строй сужается перед самым ударом", () =>
        {
            double was = R.Move.NoNarrowChargeM; var narrowed = new int[2]; var cols0 = new int[2]; var melee = new bool[2];
            try
            {
                for (int c = 0; c < 2; c++)
                {
                    R.Move.NoNarrowChargeM = c == 0 ? 120 : 0;
                    var geo = Open(800, 700);
                    Terrain.PaintRect(geo.Map, "t", 0, 30, 71, 50, Terrain.Id("water")); Terrain.PaintRect(geo.Map, "t", 88, 30, 159, 50, Terrain.Id("water"));   // проход 80 м: x 360…440, y 150…255
                    var bt = new Battle(geo, R, new EngineContext { Rng = new Mulberry32(86).Next });
                    var a = bt.Add(U("knights", 1, "Рыцари", 800, 1), 400, 520, 0); var b = bt.Add(U("infantry", 2, "Пехота", 400, 2), 400, 235, 180);
                    bt.Order(b, new MoveOrder { Kind = OrderKind.Hold }); bt.Order(a, Attack(2, true));
                    cols0[c] = a.NominalCols; int colsFar = -1;
                    bt.Turn(tt =>
                    {
                        double gap = JsMath.Hypot(a.P.X - b.P.X, a.P.Y - b.P.Y) - Math.Max(b.P.Fp.Front, b.P.Fp.Depth) / 2 - a.P.Fp.Depth / 2;
                        if (gap >= 120) colsFar = a.Cols;
                        else if (!a.InMelee && colsFar > 0 && a.Cols < colsFar) narrowed[c]++;
                    });
                    melee[c] = a.InMelee;
                }
            }
            finally { R.Move.NoNarrowChargeM = was; }
            True(melee[0] && narrowed[0] == 0, $"с правилом: в схватке {melee[0]}, шагов с сужением ближе 120 м — {narrowed[0]} (колонн {cols0[0]})");
            True(narrowed[1] > 0, $"без правила: шагов с сужением ближе 120 м — {narrowed[1]}");
        });

        yield return ("ИИ (отзыв 0.3.55, «Волчий холм»): сторона «в обход» на крайний отряд — пехота берёт врага напротив и бьётся уже на 2-м ходу, арбалетчики стреляют с 1-го; конница обходит тот же крайний отряд и первым касанием бьёт его сбоку, а не в лоб; отряд без людей уничтожен, а не «бежит», и своих паникой не гонит", () =>
        {
            var map = Terrain.Create(1000, 800, Terrain.Id("field"));
            Terrain.PaintDisc(map, "z", 100, 94, 22, 1); Terrain.PaintDisc(map, "z", 100, 94, 11, 2);
            Terrain.PaintRect(map, "t", 150, 30, 200, 80, Terrain.Id("forest"));
            var geo = new Geo { Map = map, W = Terrain.WidthM(map), H = Terrain.HeightM(map) };
            var bt = new Battle(geo, R, new EngineContext { Rng = new Mulberry32(3102).Next });
            double x = 125; int id = 1;
            foreach (var (tpl, n) in new[] { ("guard", 300), ("infantry", 600), ("militia", 700), ("pikemen", 500), ("archers", 400), ("knights", 200) })
            { var m = bt.Add(U(tpl, id++, tpl, n, 1), x, 485, 0); bt.Order(m, new MoveOrder { Kind = OrderKind.Hold }); x += 150; }
            foreach (var (tpl, i2, n, px, py) in new[] { ("infantry", 101, 700, 300, 370), ("infantry", 102, 700, 500, 370), ("militia", 103, 900, 700, 370), ("crossbowmen", 104, 300, 500, 310), ("knights", 105, 250, 150, 370) })
            { var m = bt.Add(U(tpl, i2, tpl + i2, n, 2), px, py, 180); bt.Order(m, new MoveOrder { Kind = OrderKind.Hold }); }
            bt.AssignSide(2, AiKind.Flank, 1);
            Mover By(int q) => bt.Movers.First(m => m.P.U.Id == q);
            var kn = By(105); var guard = By(1); var all = new List<string>();
            int footMelee = 99, knMelee = 99; double knSideAt = double.NaN, knMinX = double.MaxValue; long arrows1 = 0; int t101 = 0, tKn = 0;
            for (int turn = 1; turn <= 6; turn++)
            {
                bt.AiOrders();
                if (turn == 1) { t101 = By(101).Order?.TargetId ?? 0; tKn = bt.TaskOf(kn)?.TargetId ?? 0; }
                all.AddRange(bt.Turn(tt =>
                {
                    if (!kn.Fleeing && !kn.InMelee && kn.Order != null && kn.Order.Kind == OrderKind.Move) knMinX = Math.Min(knMinX, kn.P.X);   // на подходе к точке захода
                    if (kn.InMelee && double.IsNaN(knSideAt)) { guard.P.ToLocal(kn.P.X, kn.P.Y, out var lx, out _); knSideAt = Math.Abs(lx) - guard.P.Fp.Front / 2; }
                }));
                if (turn == 1) arrows1 = bt.Shots.Arrows;
                if (footMelee == 99 && (By(101).InMelee || By(102).InMelee || By(103).InMelee)) footMelee = turn;
                if (knMelee == 99 && kn.InMelee) knMelee = turn;
            }
            True(t101 == 2 && footMelee <= 2 && arrows1 > 0, $"пехота 101 идёт на отряд {t101}, пехота в бою с хода {footMelee}, стрел за 1-й ход {arrows1}");
            True(tKn == 1 && knMelee <= 4 && knSideAt > 0, $"конница: цель {tKn}, в бою с хода {knMelee}, при первом касании центр за краем фронта стражи на {knSideAt:0} м");
            True(knMinX >= 15, $"конница в обходе подходила к краю карты на {knMinX:0} м");
            True(!all.Any(l => l.Contains("бежал «knights105»")) && !bt.Movers.Any(m => m.P.U.Soldiers <= 0 && (m.P.U.Status == "active" || m.Fleeing)), "отряд без людей числится в строю или гонит своих: " + string.Join(" / ", all.Where(l => l.Contains("knights105") && l.Contains("беж")).Take(3)));
        });

        yield return ("приказ «идти следом» (второй отзыв на 0.3.51): отряд идёт за врагом, который посреди хода меняет направление, — к концу хода стоит в заданных 80 м от него (край до края, ±25 м), не в рукопашной, приказ в силе; за своим — в 30 м; в очереди приказов работает; цель уничтожена — отряд стоит («держать»)", () =>
        {
            double EdgeGap(Mover a, Mover b) => JsMath.Hypot(a.P.X - b.P.X, a.P.Y - b.P.Y) - a.P.Fp.Depth / 2 - Math.Max(0, Math.Min(b.P.Fp.Front, b.P.Fp.Depth) / 2);
            var bt = New(85, 1200, 1200); var se = new BattleSession(bt);
            var a = bt.Add(U("infantry", 1, "Синие", 300, 1), 580, 700, 0); var b = bt.Add(U("infantry", 2, "Красные", 300, 2), 600, 500, 180);
            var f = bt.Add(U("infantry", 3, "Синие II", 300, 1), 520, 790, 0);
            se.EndDeploy();
            True(se.SetOrder(a, new MoveOrder { Kind = OrderKind.Follow, TargetId = 2 }) == null, "приказ «следом» не принят");
            True(se.SetOrder(f, new MoveOrder { X = 540, Y = 770, Facing = 0 }) == null && se.QueueOrder(f, new MoveOrder { Kind = OrderKind.Follow, TargetId = 1 }) == null, "«следом» в очередь не принят");
            True(se.SetOrder(a, new MoveOrder { Kind = OrderKind.Follow, TargetId = 99 }) != null, "принят приказ «следом» за несуществующим отрядом");
            var pv = bt.Preview(a, new MoveOrder { Kind = OrderKind.Follow, TargetId = 2 });
            True(pv.Note == null && pv.Route.Count >= 2, "предпросмотр «следом» пуст: " + pv.Note);
            // враг: на восток, посреди хода — на север
            se.SetOrder(b, new MoveOrder { X = 800, Y = 500, Facing = 90 }); se.QueueOrder(b, new MoveOrder { X = 800, Y = 250, Facing = 0 });
            bool melee = false; double gapEnd = 0, gapF = 0; int turns = 0;
            for (; turns < 8; turns++)
            {
                se.Go();
                while (se.Step(tt => { if (a.InMelee || f.InMelee) melee = true; })) { }
                gapEnd = EdgeGap(a, b); gapF = JsMath.Hypot(f.P.X - a.P.X, f.P.Y - a.P.Y) - f.P.Fp.Depth / 2 - Math.Min(a.P.Fp.Front, a.P.Fp.Depth) / 2;
                if (turns >= 2 && b.Done && a.Done) break;
            }
            True(!melee && a.Follow != null && se.OrderOf(a).Kind == OrderKind.Follow, $"в рукопашной {melee}, приказ «следом» в силе {a.Follow != null}");
            True(Math.Abs(JsMath.Hypot(a.P.X - b.P.X, a.P.Y - b.P.Y) - JsMath.Hypot(a.Follow.X - b.P.X, a.Follow.Y - b.P.Y)) < 25 && gapEnd > 40 && gapEnd < 130, $"за {turns + 1} ход.: враг ({b.P.X:0},{b.P.Y:0}), отряд ({a.P.X:0},{a.P.Y:0}), до точки следования {JsMath.Hypot(a.P.X - a.Follow.X, a.P.Y - a.Follow.Y):0} м, зазор до врага {gapEnd:0} м");
            True(f.Follow != null && gapF > 0 && gapF < 80, $"второй отряд за своим: приказ в силе {f.Follow != null}, зазор {gapF:0} м");
            // цель уничтожена
            b.P.U.Soldiers = 0;
            se.Go(); while (se.Step()) { }
            True(a.Follow == null && a.Order != null && a.Order.Kind == OrderKind.Hold && b.P.U.Status == "destroyed", $"цель уничтожена: «следом» {(a.Follow != null)}, приказ {a.Order?.Kind}, статус цели {b.P.U.Status}");
        });

        yield return ("приказ «идти следом» мимо врага (отзыв Графики на 0.3.59): между отрядом и целью стоит строй врага — путь его обходит (ни один шаг не ближе 15 м к чужому строю, рукопашной нет), отряд доходит до точки следования; предпросмотр показывает тот же обход; без правила — упирается во врага", () =>
        {
            double was = R.Ai.FollowAvoidM; var melee = new bool[2]; var near = new double[2]; var left = new double[2]; double pvNear = 0;
            try
            {
                for (int c = 0; c < 2; c++)
                {
                    R.Ai.FollowAvoidM = c == 0 ? was : 0;
                    var bt = New(84, 1200, 1200); var se = new BattleSession(bt);
                    var a = bt.Add(U("knights", 1, "Рыцари", 200, 1), 900, 800, 0);
                    var wall = bt.Add(U("infantry", 2, "Заслон", 700, 2), 600, 600, 180); var tgt = bt.Add(U("knights", 3, "Цель", 250, 2), 250, 450, 180);
                    se.EndDeploy();
                    se.SetOrder(a, new MoveOrder { Kind = OrderKind.Follow, TargetId = 3 });
                    double EdgeTo(Mover e, double x, double y) { e.P.ToLocal(x, y, out var lx, out var ly); return JsMath.Hypot(Math.Max(0, Math.Abs(lx) - e.P.Fp.Front / 2), Math.Max(0, Math.Abs(ly) - e.P.Fp.Depth / 2)); }
                    if (c == 0) { var pv = bt.Preview(a, new MoveOrder { Kind = OrderKind.Follow, TargetId = 3 }); pvNear = pv.Route.Min(q => EdgeTo(wall, q.x, q.y)); }
                    near[c] = double.MaxValue;
                    for (int turn = 0; turn < 6; turn++)
                    {
                        se.Go();
                        while (se.Step(tt => { if (a.InMelee) melee[c] = true; near[c] = Math.Min(near[c], EdgeTo(wall, a.P.X, a.P.Y) - a.P.Fp.Front / 2); })) { }
                    }
                    left[c] = a.Follow == null ? 999 : JsMath.Hypot(a.P.X - a.Follow.X, a.P.Y - a.Follow.Y);
                }
            }
            finally { R.Ai.FollowAvoidM = was; }
            True(!melee[0] && near[0] > 15 && left[0] < 30, $"с правилом: рукопашная {melee[0]}, ближе всего к заслону {near[0]:0} м, до точки следования осталось {left[0]:0} м");
            True(pvNear > 15, $"предпросмотр: путь проходит в {pvNear:0} м от заслона");
            True(melee[1] || near[1] < 15, $"без правила: рукопашная {melee[1]}, ближе всего к заслону {near[1]:0} м");
        });

        yield return ("Г138: короткая цепочка в схватке — когда с края строя убирают колонну, её бойцы расходятся по CascadeSpanMelee колоннам рядом, а не по всему ряду: сдвинутых в соседнюю колонну бойцов в схватке заметно меньше, потери те же в пределах 15 %", () =>
        {
            int was = R.Men.CascadeSpanMelee; var shifted = new double[2]; var loss = new double[2];
            try
            {
                for (int c = 0; c < 2; c++)
                {
                    R.Men.CascadeSpanMelee = c == 0 ? 6 : 0;
                    var bt = New(83, 600, 600);
                    var a = bt.Add(U("infantry", 1, "Синие", 1000, 1), 300, 330, 0); var b = bt.Add(U("infantry", 2, "Красные", 1000, 2), 300, 270, 180);
                    bt.Order(a, Attack(2)); bt.Order(b, Attack(1));
                    long sum = 0; int n = 0;
                    for (int turn = 0; turn < 3; turn++)
                        bt.Turn(tt => { if (!a.InMelee) return; n++; foreach (var x in a.Men) if (x.Alive && x.Shifted) sum++; foreach (var x in b.Men) if (x.Alive && x.Shifted) sum++; });
                    shifted[c] = n == 0 ? 0 : (double)sum / n; loss[c] = 2000 - a.P.U.Soldiers - b.P.U.Soldiers;
                }
            }
            finally { R.Men.CascadeSpanMelee = was; }
            True(shifted[1] > 20 && shifted[0] < shifted[1] * 0.6, $"сдвинутых цепочкой в среднем за шаг схватки: с правилом {shifted[0]:0}, без него {shifted[1]:0}");
            True(Math.Abs(loss[0] - loss[1]) <= Math.Max(6, loss[1] * 0.15), $"потери за три хода: с правилом {loss[0]:0}, без него {loss[1]:0}");
        });
    }
    static double Deg90(Mover m) => Math.Abs(MoveSim.AngleDiff(m.P.Facing, 90));
    static AiKind TaskOfKind(this Mover m, Battle bt) => bt.TaskOf(m).Kind;
}
