// ═══════════ ViewerScenes.cs — сцены смотрелки боя: те же, что в полигоне (core/Tests/Polygon.cs) ═══════════
// Сцена — карта, отряды и приказы. Считает её движок (BattleCore) прямо в Unity — BattleRecord.Run.
// Повторяет сцены полигона, чтобы картинки можно было сравнить; меняются сцены полигона — меняем и здесь.
using System;
using System.Collections.Generic;
using System.Linq;
using BattleCore;

namespace Journal.Viewer
{
    public sealed class SceneDef
    {
        public string Name, Note;
        public Geo Geo;
        public int Turns;
        public Battle Battle;                                    // бой (БД1–БД4); null — только движение (MoveSim)
        public readonly List<(Mover M, MoveOrder O)> Units = new List<(Mover, MoveOrder)>();
        public readonly Dictionary<Mover, string> Tpl = new Dictionary<Mover, string>();
        public Action<int> Before;                               // перед ходом i (с нуля): приказы между ходами
        public byte[] Image;                                     // картинка карты вместо земли по клеткам (сохранение трекера)
        public readonly Dictionary<Mover, string> Color = new Dictionary<Mover, string>();   // цвет отряда (#rrggbb); нет — оттенок стороны
        public readonly Dictionary<Mover, string> Style = new Dictionary<Mover, string>();   // стиль облика (В16); нет — западный
        public readonly Dictionary<int, string> SideNames = new Dictionary<int, string>();   // сторона → имя (сохранение — фракции через запятую)

        static Rules R => Rules.Base;
        public static Geo Open(double w, double h, string fill = "field")
        {
            var m = Terrain.Create(w, h, Terrain.Id(fill));
            return new Geo { Map = m, W = Terrain.WidthM(m), H = Terrain.HeightM(m) };
        }
        public static Geo Of(TerrainMap m) => new Geo { Map = m, W = Terrain.WidthM(m), H = Terrain.HeightM(m) };

        // движение без боя: отряд с приказом «иди туда, встань так»
        public Mover Add(string tpl, int id, string name, double x, double y, double facing, double tx, double ty, double tf, int faction = 1, double men = 1000)
        {
            var t = Templates.Get(tpl);
            var m = Mover.Place(t.Make(id, name, men, faction), x, y, facing, R);
            Units.Add((m, new MoveOrder { X = tx, Y = ty, Facing = tf }));
            Tpl[m] = tpl;
            return m;
        }
        // бой: отряды живут в Battle
        public Mover Fighter(string tpl, int id, string name, double x, double y, double facing, int faction = 1, double men = 1000, int ranks = 0, double weaponLen = 0, bool noShield = false)
        {
            var t = Templates.Get(tpl);
            var u = t.Make(id, name, men, faction); if (ranks > 0) u.Ranks = ranks;
            if (noShield) u.Shield = 0;   // Г138: облик без щита (двуручное) — движку: исход «на щит» не выпадает
            if (u.WeaponLen <= 0) u.WeaponLen = weaponLen > 0 ? weaponLen : Journal.Art.Kits.WeaponLenOf(tpl, u.Type);   // Г138 (Д6): дистанция пары — по длине оружия   // выбранная глубина строя (Г101)
            var m = Battle.Add(u, x, y, facing);
            Units.Add((m, null)); Tpl[m] = tpl;
            return m;
        }
        public void Order(Mover m, MoveOrder o)
        {
            Battle.Order(m, o);
            int i = Units.FindIndex(u => u.M == m); Units[i] = (m, o);
        }
    }

    // станция полигона (В21): подпись, середина и полуразмер кадра (м); Missing — чего не хватает, чтобы станция заработала
    // (в списке она серая, бойцов на ней нет); Staged — постановка, а не бой на движке
    public sealed class PolygonStation { public string Name, Missing; public float X, Y, R; public bool Staged; public int Hall; }

    public static class ViewerScenes
    {
        // ── полигон анимаций (В21, Алекс 01.12.2026): станции — маленькие настоящие бои, сеткой 5 × 4 через 90 × 80 м ──
        // a, b — шаблоны сторон и сколько бойцов; gap — просвет между ними; r — полуширина кадра станции; кто атакует и кто идёт натиском
        static readonly (string name, string a, int na, string b, int nb, double gap, double r, bool aAtk, bool bAtk, bool aCh, bool bCh, string missing, bool staged)[] PolyDefs =
        {
            ("Двое: меч и щит", "infantry", 2, "infantry", 2, 5, 2.5, true, true, false, false, null, false),
            ("Пятеро на пятеро", "infantry", 5, "infantry", 5, 6, 3.5, true, true, false, false, null, false),
            ("Гвардия: десять на десять", "guard", 10, "guard", 10, 6, 4.5, true, true, false, false, null, false),
            ("Двуручная секира", "guard", 3, "infantry", 3, 5, 3, true, true, false, false, null, false),
            ("Булава сверху по щиту", "guard", 3, "infantry", 3, 5, 3, true, true, false, false, null, false),
            ("Гвардия против ополчения", "guard", 20, "militia", 40, 8, 5, true, true, false, false, null, false),
            ("Пехота: шестьдесят на шестьдесят", "infantry", 60, "infantry", 60, 10, 6, true, true, false, false, null, false),
            ("Стена пик против пехоты", "pikemen", 80, "infantry", 80, 30, 7, false, true, false, false, null, false),
            ("Потери: раненые и убитые", "militia", 400, "guard", 300, 12, 7, true, true, false, false, null, false),
            ("Командир и свита", "infantry", 200, "infantry", 200, 40, 8, true, true, false, false, null, false),
            ("Натиск конницы на пехоту", "knights", 30, "infantry", 80, 100, 9, true, false, true, false, null, false),
            ("Копьё ломается — меч", "knights", 6, "infantry", 20, 80, 6, true, false, true, false, null, false),
            ("Конница против конницы", "knights", 30, "knights", 30, 100, 9, true, true, true, true, null, false),
            ("Бегство и брошенное оружие", "militia", 200, "knights", 100, 90, 14, false, true, false, true, null, false),
            ("Лучники: залп и щиты над головой", "archers", 60, "infantry", 80, 80, 50, true, false, false, false, null, false),
            ("Арбалет: выстрел и взвод", "crossbowmen", 40, "militia", 80, 70, 44, true, false, false, false, null, false),
            ("Брод и мост", null, 0, null, 0, 8, 6, false, false, false, false, "нужна местность на полигоне", false),
            ("Стена и ворота", null, 0, null, 0, 8, 6, false, false, false, false, "нужна местность на полигоне", false),
            ("Стрелы в постройку и в лес", null, 0, null, 0, 8, 6, false, false, false, false, "нужна местность на полигоне", false),
            ("Метание топора и дротика", null, 0, null, 0, 8, 6, false, false, false, false, "постановка — шаг 5; движок не умеет", true),
            ("Кружение пары, удар щитом, финт", null, 0, null, 0, 8, 6, false, false, false, false, "постановка — шаг 5; движок не умеет", true),
            ("Стрелки в рукопашной: лук — клинок", "archers", 40, "infantry", 40, 30, 22, false, true, false, false, null, false),   // Г138: запасное оружие стрелка
        };
        // Два зала (одному бою — одни правила): 0 — «пары» (первые PolyPairs станций: 2–10 бойцов в один ряд, без командира и свиты,
        // потери замедлены сильнее — у малого отряда в бой вступают все, урон по столу не делится на долю вступивших);
        // 1 — «строи» (остальные станции, сеткой 5 в ряд)
        public const int PolyPairs = 5;
        // оружие станции (только облик, движок оружия не знает): своим — это оружие; noShield — без щита (двуручное)
        static readonly Dictionary<string, (string w, bool noShield)> PolyWeapon = new Dictionary<string, (string, bool)>
        { ["Двуручная секира"] = ("daneaxe", true), ["Булава сверху по щиту"] = ("mace", false) };
        // по номеру отряда полигона (100 + 2·станция — свои)
        public static readonly Dictionary<int, (string w, bool noShield)> PolyKit = PolyDefs.Select((d, i) => (d, i)).Where(x => PolyWeapon.ContainsKey(x.d.name))
            .ToDictionary(x => 100 + 2 * x.i, x => PolyWeapon[x.d.name]);
        const double PolyX0 = 80, PolyY0 = 90, PolyDx = 120, PolyDy = 130; const int PolyCols = 5;
        public const double PolyLossK = 0.04, PolyPairLossK = 0.008;   // Rules.Men.ShowLossK: потери рукопашной замедлены для показа
        static (double x, double y) PolyAt(int i) => i < PolyPairs ? (30 + i * 30, 30) : (PolyX0 + (i - PolyPairs) % PolyCols * PolyDx, PolyY0 + (i - PolyPairs) / PolyCols * PolyDy);
        public static readonly List<PolygonStation> PolygonStations = PolyDefs.Select((d, i) => new PolygonStation
        {
            Name = d.name, Missing = d.missing, Staged = d.staged, Hall = i < PolyPairs ? 0 : 1,
            X = (float)PolyAt(i).x, Y = (float)PolyAt(i).y, R = (float)d.r,
        }).ToList();
        public static SceneDef Polygon(int hall)
        {
            int rows = (PolyDefs.Length - PolyPairs + PolyCols - 1) / PolyCols;
            var sc = new SceneDef { Name = hall == 0 ? "Полигон: пары" : "Полигон: строи", Turns = 2,
                Geo = hall == 0 ? SceneDef.Open(60 + (PolyPairs - 1) * 30, 60) : SceneDef.Open(2 * PolyX0 + (PolyCols - 1) * PolyDx, 2 * PolyY0 + (rows - 1) * PolyDy),
                Note = "В21. Станции — маленькие настоящие бои на движке; запись идёт по кругу. Потери рукопашной замедлены для показа." };
            var rules = new Rules(); rules.Men.ShowLossK = hall == 0 ? PolyPairLossK : PolyLossK;
            if (hall == 0) rules.Command.UnitLeader = false;
            sc.Battle = NewBattle(sc.Geo, 21, rules);
            for (int i = 0; i < PolyDefs.Length; i++)
            {
                var d = PolyDefs[i]; if (d.a == null || (i < PolyPairs ? 0 : 1) != hall) continue;
                var (cx, cy) = PolyAt(i);
                int ia = 100 + 2 * i, ib = 101 + 2 * i, ranks = hall == 0 ? (d.na > 6 ? 2 : 1) : 0;
                var a = sc.Fighter(d.a, ia, d.name + " — свои", cx, cy - d.gap / 2, 180, faction: 1, men: d.na, ranks: ranks, weaponLen: PolyWeapon.TryGetValue(d.name, out var pw) && pw.w == "daneaxe" ? 1.5 : 0, noShield: PolyWeapon.TryGetValue(d.name, out var pw2) && pw2.noShield);
                var b = sc.Fighter(d.b, ib, d.name + " — враг", cx, cy + d.gap / 2, 0, faction: 2, men: d.nb, ranks: d.name.StartsWith("Стена пик") ? 10 : ranks);   // Алекс 01.12.2026: фронт пехоты — по ширине пик (10 шеренг по 8), без охвата с флангов
                if (d.aAtk) sc.Order(a, new MoveOrder { Kind = OrderKind.Attack, TargetId = ib, Charge = d.aCh });
                if (d.bAtk) sc.Order(b, new MoveOrder { Kind = OrderKind.Attack, TargetId = ia, Charge = d.bCh });
            }
            return sc;
        }

        static Rules R => Rules.Base;
        static Battle NewBattle(Geo geo, uint seed, Rules r = null) => new Battle(geo, r ?? R, new EngineContext { Rng = new Mulberry32(seed).Next });

        // Имена — для списка в смотрелке; сцена строится заново при каждом выборе (в фоне, не в кадре)
        public static readonly (string Name, Func<SceneDef> Make)[] All = Builtin()
            .Concat(SaveScene.Find().Select(f => (SaveScene.Label(f), (Func<SceneDef>)(() => SaveScene.Make(f))))).ToArray();
        static (string Name, Func<SceneDef> Make)[] Builtin() => new (string, Func<SceneDef>)[]
        {
            ("Бой: стрельба", Shoot),
            ("Бой: натиск и стычки", Hit),
            ("Бой: фланг и потери", Flank),
            ("Бой: охват и двое на одного", Wrap),
            ("Бой: бегство и паника", Flee),
            ("Бой: сплотить", Rally),
            ("Река: брод и мост", River),
            ("Рода войск", Parade),
            ("Облик: анимации", () => Anim()),
            ("Бойцы: рукопашная (Б2)", () => Anim(true)),
            ("Облик: стили", StylesShow),
            ("Крепость: замок", () => Fort("castle", "Крепость: замок", 5, true)),
            ("Крепость: два кольца", () => Fort("concentric", "Крепость: два кольца", 3, false)),
            ("Крепость: острог", () => Fort("palisade", "Крепость: острог", 4, false)),
        };

        static SceneDef Shoot()
        {
            var sc = new SceneDef { Name = "Бой: стрельба", Turns = 3, Geo = SceneDef.Open(1300, 800),
                Note = "Слева — лучники по стоящей пехоте, посередине — перестрелка, справа — лучники встречают наступающую пехоту." };
            sc.Battle = NewBattle(sc.Geo, 9);
            sc.Fighter("infantry", 2, "Враг: пехота", 220, 520, 0, faction: 2);
            var s1 = sc.Fighter("archers", 1, "Лучники", 220, 520 - (4 + 100 + 2.5), 180);
            sc.Fighter("archers", 4, "Враг: стрелки", 650, 520, 0, faction: 2);
            var s2 = sc.Fighter("archers", 3, "Стрелки", 650, 520 - (2.5 + 120 + 2.5), 180);
            var s3 = sc.Fighter("archers", 5, "Лучники Б", 1080, 330, 0);
            var foe = sc.Fighter("infantry", 6, "Враг: наступают", 1080, 330 - (2.5 + 190 + 4), 180, faction: 2);
            sc.Order(s1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
            sc.Order(s2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4 });
            sc.Order(s3, new MoveOrder { Kind = OrderKind.Attack, TargetId = 6 });
            sc.Order(foe, new MoveOrder { Kind = OrderKind.Attack, TargetId = 5 });
            return sc;
        }
        static SceneDef Hit()
        {
            var sc = new SceneDef { Name = "Бой: натиск и стычки", Turns = 3, Geo = SceneDef.Open(1100, 800),
                Note = "Рыцари с разбега 150 м — натиск; по пикам во фронт натиска нет. Пехота сходится с пехотой посреди хода." };
            sc.Battle = NewBattle(sc.Geo, 5);
            sc.Fighter("infantry", 2, "Враг: пехота", 200, 520, 0, faction: 2);
            var k1 = sc.Fighter("knights", 1, "Рыцари", 200, 520 - (4 + 150 + 7.5), 180);
            sc.Fighter("pikemen", 4, "Враг: пикинёры", 650, 520, 0, faction: 2);
            var k2 = sc.Fighter("knights", 3, "Рыцари на пики", 650, 520 - (5 + 150 + 7.5), 180);
            sc.Fighter("infantry", 6, "Враг: пехота Б", 980, 520, 0, faction: 2);
            var i1 = sc.Fighter("infantry", 5, "Пехота", 980, 520 - (4 + 60 + 4), 180);
            sc.Order(k1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2, Charge = true });
            sc.Order(k2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4, Charge = true });
            sc.Order(i1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 6 });
            return sc;
        }
        static SceneDef Flank()
        {
            var sc = new SceneDef { Name = "Бой: фланг и потери", Turns = 3, Geo = SceneDef.Open(1000, 700),
                Note = "Атакованный во фланг сам не поворачивается. Гвардия рубит ополчение — фигурки падают, фронт сужается." };
            sc.Battle = NewBattle(sc.Geo, 7);
            sc.Fighter("infantry", 2, "Враг: стоят", 300, 400, 0, faction: 2);
            var fl = sc.Fighter("infantry", 1, "Во фланг", 300 - 62.5 - 4 - 40, 400, 90);
            sc.Fighter("militia", 4, "Враг: ополчение", 750, 400, 0, faction: 2);
            var gd = sc.Fighter("guard", 3, "Гвардия", 750, 400 - (4 + 30 + 4), 180);
            sc.Order(fl, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
            sc.Order(gd, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4 });
            return sc;
        }
        static SceneDef Wrap()
        {
            var sc = new SceneDef { Name = "Бой: охват и двое на одного", Turns = 3, Geo = SceneDef.Open(1100, 800),
                Note = "Слева рыцари шире пехоты — свисающие колонны огибают её. Справа двое на одного." };
            sc.Battle = NewBattle(sc.Geo, 11);
            sc.Fighter("infantry", 2, "Враг: пехота", 260, 450, 0, faction: 2);
            var kn = sc.Fighter("knights", 1, "Рыцари", 260, 450 - (4 + 40 + 7.5), 180);
            sc.Fighter("infantry", 5, "Враг: стоят", 780, 450, 0, faction: 2);
            var w1 = sc.Fighter("infantry", 3, "В лоб", 780, 450 - (4 + 40 + 4), 180, men: 500);
            var w2 = sc.Fighter("infantry", 4, "Во фланг", 780 + 62.5 + 4 + 60, 450, 270, men: 500);
            sc.Order(kn, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
            sc.Order(w1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 5 });
            sc.Order(w2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 5 });
            return sc;
        }
        static SceneDef Flee()
        {
            var sc = new SceneDef { Name = "Бой: бегство и паника", Turns = 4, Geo = SceneDef.Open(1800, 1100),
                Note = "Гвардия ломает ополчение — сосед видит бегство и тоже бежит. Рыцари ломают пехоту и рубят бегущих." };
            sc.Battle = NewBattle(sc.Geo, 3);
            Mover Weak(string tpl, int id, string name, double x, double y, double disc, double morale)
            {
                var m = sc.Fighter(tpl, id, name, x, y, 0, faction: 2);
                m.P.U.Discipline = disc; m.P.U.Morale = morale; return m;
            }
            Weak("militia", 2, "Враг: ополчение", 450, 560, 1, 70);
            Weak("militia", 3, "Враг: сосед", 450 - 125 - 60, 560, 1, 70);
            Weak("militia", 4, "Враг: дальние", 450 + 125 + 320, 560, 1, 70);
            var fg = sc.Fighter("guard", 1, "Гвардия", 450, 560 - (4 + 0.5 + 4), 180);
            Weak("infantry", 6, "Враг: пехота", 1450, 420, 1, 30);
            var fk = sc.Fighter("knights", 5, "Рыцари", 1450, 420 - (4 + 0.5 + 7.5), 180);
            sc.Order(fg, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
            sc.Order(fk, new MoveOrder { Kind = OrderKind.Attack, TargetId = 6 });
            return sc;
        }
        static SceneDef Rally()
        {
            var sc = new SceneDef { Name = "Бой: сплотить", Turns = 7, Geo = SceneDef.Open(1000, 760),
                Note = "Новобранцам слева каждый ход приказывают сплотиться; справа приказа нет — бегут за край." };
            sc.Battle = NewBattle(sc.Geo, 11);
            Mover Recruits(int id, string name, double x, double disc)
            {
                var m = sc.Fighter("infantry", id, name, x, 330, 0, faction: 2);
                m.P.U.Discipline = disc; m.P.U.Morale = 12; return m;
            }
            var rec1 = Recruits(2, "Новобранцы", 270, 55);
            Recruits(4, "Новобранцы Б", 730, 20);
            var r1 = sc.Fighter("infantry", 1, "Пехота", 270, 330 - (4 + 0.5 + 4), 180, men: 500);
            var r2 = sc.Fighter("infantry", 3, "Пехота Б", 730, 330 - (4 + 0.5 + 4), 180, men: 500);
            sc.Order(r1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
            sc.Order(r2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4 });
            sc.Before = turn =>
            {
                if (turn < 1) return;
                if (turn == 1) { sc.Order(r1, new MoveOrder { Kind = OrderKind.Hold }); sc.Order(r2, new MoveOrder { Kind = OrderKind.Hold }); }
                if (rec1.Fleeing) sc.Battle.Order(rec1, new MoveOrder { Kind = OrderKind.Rally });
            };
            return sc;
        }
        // Крепость (В19): карта из генератора — стены, башни, ворота из клеток рисует FortView; гарнизон во дворе, штурм
        // подходит с юга. breach — пролом в восточной стене (2 клетки), чтобы видеть обломки
        static SceneDef Fort(string id, string name, uint seed, bool breach)
        {
            var map = MapGen.Generate(id, null, seed);
            byte wall = Terrain.Id("wall"), tower = Terrain.Id("tower"), gate = Terrain.Id("gate"), pal = Terrain.Id("palisade");
            double sx = 0, sy = 0, n = 0, maxY = 0; int ex = -1;
            for (int y = 0; y < map.H; y++)
                for (int x = 0; x < map.W; x++)
                {
                    byte k = map.T[y * map.W + x];
                    if (k != wall && k != tower && k != gate && k != pal) continue;
                    sx += (x + 0.5) * map.Cell; sy += (y + 0.5) * map.Cell; n++; maxY = Math.Max(maxY, (y + 1) * map.Cell); if (k == wall) ex = Math.Max(ex, x);
                }
            double cx = n > 0 ? sx / n : Terrain.WidthM(map) / 2, cy = n > 0 ? sy / n : Terrain.HeightM(map) / 2;
            if (breach && ex >= 0)
            {
                int cyc = (int)(cy / map.Cell), hit = 0;
                for (int y = cyc; y < map.H && hit < 2; y++) if (map.T[y * map.W + ex] == wall) { map.T[y * map.W + ex] = Terrain.Id("breach"); hit++; }
            }
            var sc = new SceneDef { Name = name, Turns = 2, Geo = SceneDef.Of(map),
                Note = "В19. Укрепления из клеток карты: стены лентой 5 м с зубцами наружу, башни, ворота, " + (breach ? "пролом, " : "") + "тени по высоте — рисунок пробы build-flat.html." };
            sc.Add("infantry", 1, "Гарнизон", cx, cy + 24, Math.PI, cx, cy + 24, Math.PI, faction: 1, men: 300);   // во дворе, южнее донжона
            sc.Add("infantry", 2, "Штурм", cx, maxY + 90, 0, cx, maxY + 45, 0, faction: 2, men: 600);
            return sc;
        }
        static SceneDef River()
        {
            var map = MapGen.Generate("river", new Dictionary<string, object> { ["widthM"] = 1200.0, ["depthM"] = 900.0, ["fords"] = 1.0, ["bridges"] = 1.0 }, 7);
            var sc = new SceneDef { Name = "Река: брод и мост", Turns = 6, Geo = SceneDef.Of(map),
                Note = "Сгенерированная карта «Река», зерно 7. Каждый ищет свою переправу." };
            sc.Add("infantry", 1, "Пехота", 350, 820, 0, 350, 80, 0);
            sc.Add("knights", 2, "Конница", 850, 830, 0, 850, 60, 0);
            return sc;
        }
        // Облик (В13): анимации пачки 1 — как сцена «Облик: анимации» полигона (core/Tests/Polygon.cs)
        // menBodies — те же отряды при рукопашной по бойцам (Б2, переключатель MenBodies, черновик чата механики): у каждого бойца
        // свой противник, удар в своём ритме, падает тот, кого ударили, — смотрелка играет удары и щит по движку
        static SceneDef Anim(bool menBodies = false)
        {
            var sc = new SceneDef { Name = menBodies ? "Бойцы: рукопашная (Б2)" : "Облик: анимации", Turns = 3, Geo = SceneDef.Open(1300, 800),
                Note = menBodies ? "Б2. Рукопашная по бойцам: каждый бьётся со своим противником — удар в миг удара в движке, ударенный падает тогда же; " +
                       "не попал в потери — принял на щит и отшатнулся." :
                       "В13. Пикинёры опускают пики в 30 м от врага; арбалетчики взводят через стремя; пехота рубит ополчение — " +
                       "удары сбоку и сверху, щит навстречу, вспышки; рыцари шагом и рысью выходят на 40 м и встают; раненые ползут." };
            Rules r = null;
            if (menBodies) { r = new Rules(); r.Move.MenBodies = true; }
            sc.Battle = NewBattle(sc.Geo, 13, r);
            sc.Fighter("infantry", 2, "Враг: пехота", 190, 420, 0, faction: 2, men: 400);
            var pk = sc.Fighter("pikemen", 1, "Пикинёры", 190, 420 - 170, 180, men: 400);
            sc.Fighter("infantry", 4, "Враг: пехота Б", 520, 420, 0, faction: 2, men: 400);
            var xb = sc.Fighter("crossbowmen", 3, "Арбалетчики", 520, 420 - 115, 180, men: 300);
            sc.Fighter("militia", 6, "Враг: ополчение", 850, 420, 0, faction: 2, men: 400);
            var inf = sc.Fighter("infantry", 5, "Пехота", 850, 420 - (4 + 0.5 + 4), 180, men: 400);
            var kn = sc.Fighter("knights", 7, "Рыцари", 1150, 640, 0, men: 200);
            sc.Order(pk, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
            sc.Order(xb, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4 });
            sc.Order(inf, new MoveOrder { Kind = OrderKind.Attack, TargetId = 6 });
            sc.Order(kn, new MoveOrder { X = 1150, Y = 600, Facing = 0 });
            return sc;
        }

        // облик по стилям (В16, В18): строки — стили, столбцы — наборы; отряды по 12 человек, тесно, шагают на юг 6 м —
        // при ~18 px/м весь ряд стиля в кадре
        static SceneDef StylesShow()
        {
            var sc = new SceneDef { Name = "Облик: стили", Turns = 2, Geo = SceneDef.Open(200, 160),
                Note = "В16, В18. Строки — стили: западный, северный, восточный, южный, дальневосточный; столбцы — ополчение, пехота, гвардия, пикинёры, лучники, рыцари." };
            string[] styles = { "west", "north", "east", "south", "fareast" }, tpls = { "militia", "infantry", "guard", "pikemen", "archers", "knights" };
            for (int r = 0; r < styles.Length; r++)
                for (int k = 0; k < tpls.Length; k++)
                {
                    double x = 40 + k * 13, y = 40 + r * 16;
                    var m = sc.Add(tpls[k], r * 10 + k + 1, tpls[k], x, y, 180, x, y + 6, 180, faction: r % 2 + 1, men: 12);
                    sc.Style[m] = styles[r];
                }
            return sc;
        }

        static SceneDef Parade()
        {
            var sc = new SceneDef { Name = "Рода войск", Turns = 3, Geo = SceneDef.Open(1100, 600),
                Note = "По отряду каждого шаблона, по 200 человек." };
            string[][] kinds =
            {
                new[] { "militia", "Ополчение" }, new[] { "infantry", "Пехота" }, new[] { "guard", "Гвардия" }, new[] { "pikemen", "Пикинёры" },
                new[] { "archers", "Лучники" }, new[] { "crossbowmen", "Арбалетчики" }, new[] { "knights", "Конные рыцари" }, new[] { "elite_cavalry", "Элитная конница" },
            };
            for (int k = 0; k < kinds.Length; k++) { double x = 80 + k * 130; sc.Add(kinds[k][0], k + 1, kinds[k][1], x, 500, 0, x, 300, 0, men: 200); }
            return sc;
        }
    }
}
