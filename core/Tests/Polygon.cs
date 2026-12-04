// ═══════════ Polygon.cs — полигон движения (Г55): показательные ходы для просмотра глазами ═══════════
// dotnet run --project Tests -- polygon → core/polygon/polygon.html (шаблон — Tests/polygon.html, данные — внутри файла).
// Сцены: марш и разгон, повороты (колесо, кругом, шаг вбок, назад), обход озера, леса и холма, река с бродом
// и мостом на сгенерированной карте. Запись — каждые 0,2 с: центр строя, курс, скорость нормы, все фигурки.
using System.Text.Json;
using BattleCore;

static class Polygon
{
    sealed class Scene
    {
        public string Name, Note;
        public Geo Geo;
        public int Turns;
        public List<(Mover M, MoveOrder O)> Units = new List<(Mover M, MoveOrder O)>();
        public Dictionary<Mover, string> Tpl = new Dictionary<Mover, string>();   // шаблон — облик бойцов на рисунке
        public void Add(string tpl, int id, string name, double x, double y, double facing, double tx, double ty, double tf, int faction = 1, double men = 1000)
        {
            var m = MoveTests.Unit(tpl, id, x, y, facing, men, faction);
            m.P.U.Name = name;
            Units.Add((m, new MoveOrder { X = tx, Y = ty, Facing = tf }));
            Tpl[m] = tpl;
        }
        // бой (БД1): отряды живут в Battle, приказы — через Battle.Order; ходы считает Battle.Turn
        public Battle Battle;
        public Action<int> Before;   // перед ходом i (с нуля): приказы между ходами (WEGO)
        public Mover Fighter(string tpl, int id, string name, double x, double y, double facing, int faction = 1, double men = 1000)
        {
            var t = Templates.Get(tpl);
            var m = Battle.Add(t.Make(id, name, men, faction), x, y, facing);
            Units.Add((m, null)); Tpl[m] = tpl;
            return m;
        }
        public void Order(Mover m, MoveOrder o)
        {
            Battle.Order(m, o);
            int i = Units.FindIndex(u => u.M == m); Units[i] = (m, o);
        }
        // стоит без приказа (Order = null)
        public void Stand(string tpl, int id, string name, double x, double y, double facing, int faction = 1)
        {
            var m = MoveTests.Unit(tpl, id, x, y, facing, faction: faction);
            m.P.U.Name = name;
            Units.Add((m, null));
            Tpl[m] = tpl;
        }
    }

    static List<Scene> Scenes()
    {
        var list = new List<Scene>();

        var march = new Scene { Name = "Марш и разгон", Turns = 4, Geo = MoveTests.Open(1000, 700),
            Note = "Норма за ход — как за столом: пехота 100 м, пикинёры 80, конница 250. С места — разгон (пехота 1 с, пикинёры 1,5, конница 3), " +
                   "к концу хода — ровно норма; не дошёл — идёт дальше, не тормозя (Г53). У цели — торможение." };
        march.Add("infantry", 1, "Пехота", 150, 620, 0, 150, 270, 0);
        march.Add("pikemen", 2, "Пикинёры", 340, 620, 0, 340, 380, 0);
        march.Add("knights", 3, "Конные рыцари", 700, 640, 0, 700, 80, 0);
        list.Add(march);

        var turns = new Scene { Name = "Повороты", Turns = 3, Geo = MoveTests.Open(1200, 900),
            Note = "Колесо: строй поворачивается вокруг центра, фланги идут втрое быстрее марша — 90° у 1000 пехоты ≈ 5 с; последние 20° — на ходу (Г52). " +
                   "Кругом (больше 135°): каждый на месте за 1 с, задняя шеренга становится передней. Ближе трети нормы — без поворота: боком и назад на половине скорости (Г54)." };
        turns.Add("infantry", 1, "Колесо", 200, 250, 0, 500, 250, 90);
        turns.Add("infantry", 2, "Кругом и марш", 850, 200, 0, 850, 450, 180);
        turns.Add("infantry", 3, "Шаг вбок", 200, 650, 0, 175, 650, 0);
        turns.Add("infantry", 4, "Пятится", 500, 650, 0, 500, 675, 0);
        turns.Add("infantry", 5, "Кругом на месте", 900, 760, 0, 900, 760, 180);
        list.Add(turns);

        var ground = new Scene { Name = "Озеро, лес, холм", Turns = 6, Geo = MoveTests.Open(1000, 800),
            Note = "Путь — по карте направлений (дейкстра по клеткам 5 м, та же цена, что у зоны трекера), натянутый как нить. " +
                   "Озеро — обход; лес ×2 для пехоты и ×3 для конницы — конница обходит; подъём ×1,5 за уровень. " +
                   "Фигурка, которой путь к месту закрыт, идёт по карте направлений отряда; место в воде — встаёт у берега." };
        var g = ground.Geo.Map;
        Terrain.PaintDisc(g, "t", 100, 80, 15, Terrain.Id("water"));             // озеро 150 м
        Terrain.PaintRect(g, "t", 135, 25, 185, 75, Terrain.Id("forest"));       // лес 250 × 250 м
        Terrain.PaintDisc(g, "z", 40, 55, 22, 1); Terrain.PaintDisc(g, "z", 40, 55, 11, 2);   // холм в два уровня
        Terrain.PaintSegment(g, "t", 0, 140, 200, 140, 1, Terrain.Id("road"));
        ground.Add("infantry", 1, "Пехота у озера", 500, 680, 0, 500, 120, 0);
        ground.Add("knights", 2, "Конница у леса", 800, 720, 0, 800, 60, 0);
        ground.Add("infantry", 3, "Пехота на холм", 150, 700, 0, 200, 150, 0);
        list.Add(ground);

        var map = MapGen.Generate("river", new Dictionary<string, object> { ["widthM"] = 1200.0, ["depthM"] = 900.0, ["fords"] = 1.0, ["bridges"] = 1.0 }, 7);
        var river = new Scene { Name = "Река: брод и мост", Turns = 6, Geo = new Geo { Map = map, W = Terrain.WidthM(map), H = Terrain.HeightM(map) },
            Note = "Сгенерированная карта «Река», зерно 7. Глубокая вода непроходима; брод ×2; мост — как поле. Каждый ищет свою переправу по своей карте направлений." };
        river.Add("infantry", 1, "Пехота", 350, 820, 0, 350, 80, 0);
        river.Add("knights", 2, "Конница", 850, 830, 0, 850, 60, 0);
        list.Add(river);

        var jam = new Scene { Name = "Пробки и проход сквозь своих", Turns = 3, Geo = MoveTests.Open(1100, 850),
            Note = "Шаг 2: фигурки — твёрдые тела. Перекрёсток: «Первые» подошли раньше и идут, «Вторые» ждут и пропускают (Г57). " +
                   "Сквозь своих стоящих не проходят — «Идут» встают за «Стоят». Лучники отходят сквозь свою пехоту на половине скорости (Г56). Пробка — в журнале." };
        jam.Add("infantry", 1, "Первые", 300, 300, 90, 750, 300, 90);
        jam.Add("infantry", 2, "Вторые", 420, 470, 0, 420, 100, 0);
        jam.Stand("infantry", 3, "Стоят", 850, 560, 0);
        jam.Add("infantry", 4, "Идут", 850, 780, 0, 850, 400, 0);
        jam.Stand("infantry", 5, "Пехота", 150, 680, 0);
        jam.Add("archers", 6, "Лучники", 150, 620, 0, 150, 770, 0);
        list.Add(jam);

        var clash = new Scene { Name = "Встреча с врагом", Turns = 3, Geo = MoveTests.Open(1100, 750),
            Note = "Г58: тела упираются в контакте, никто никого не теснит — как за столом; стоящего врага не сдвигают. " +
                   "Рукопашной здесь ещё нет: бой и движение сойдутся в одном ходу отдельным шагом. Враги — с пометкой в имени." };
        clash.Add("infantry", 1, "Пехота", 150, 600, 0, 150, 120, 0);
        clash.Stand("infantry", 2, "Враг: пехота", 150, 300, 180, faction: 2);
        clash.Add("infantry", 3, "Идут навстречу", 480, 640, 0, 480, 100, 0);
        clash.Add("infantry", 4, "Враг: навстречу", 480, 110, 180, 480, 660, 180, faction: 2);
        clash.Add("knights", 5, "Рыцари", 820, 690, 0, 820, 60, 0);
        clash.Stand("pikemen", 6, "Враг: пикинёры", 820, 330, 180, faction: 2);
        list.Add(clash);

        var narrows = new Scene { Name = "Узости: мост и ворота", Turns = 10, Geo = MoveTests.Open(1200, 900),
            Note = "Шаг 3 (Г59, Г60): где проход уже строя, строй заранее складывается в колонну и за узостью разворачивается обратно; " +
                   "пока перестраивается — идёт вдвое медленнее. Между двумя близкими воротами колонна не разворачивается — взгляд вперёд. " +
                   "Слева — река с мостом 15 м, справа — две стены с воротами 10 м в 35 м друг от друга." };
        var nm = narrows.Geo.Map;
        Terrain.PaintRect(nm, "t", 0, 70, 119, 77, Terrain.Id("water"));
        Terrain.PaintRect(nm, "t", 59, 70, 61, 77, Terrain.Id("bridge"));
        foreach (int row in new[] { 70, 78 })
        {
            Terrain.PaintRect(nm, "t", 120, row, 239, row, Terrain.Id("wall"));
            Terrain.PaintRect(nm, "t", 179, row, 180, row, Terrain.Id("field"));
        }
        Terrain.PaintRect(nm, "t", 120, 71, 239, 77, Terrain.Id("water"));   // за стенами — ров: обойти нельзя
        Terrain.PaintRect(nm, "t", 179, 71, 180, 77, Terrain.Id("field"));
        narrows.Add("infantry", 1, "Через мост", 300, 780, 0, 300, 120, 0);
        narrows.Add("infantry", 2, "Через ворота", 900, 800, 0, 900, 110, 0);
        list.Add(narrows);

        var around = new Scene { Name = "Обход: дом и свои", Turns = 8, Geo = MoveTests.Open(1100, 800),
            Note = "Шаг 3 (Г59, Г61): дом на пути строй не обходит — фигурки огибают его с двух сторон и смыкаются за ним. " +
                   "Свой стоит на пути — ждут 3 с, вдруг пройдёт, и обходят. Встречные свои лоб в лоб — обходит тот, кто уступает по очереди (Г57)." };
        Terrain.PaintRect(around.Geo.Map, "t", 39, 79, 40, 80, Terrain.Id("building"));
        around.Add("infantry", 1, "Мимо дома", 200, 650, 0, 200, 100, 0);
        around.Stand("infantry", 2, "Стоят", 550, 400, 0);
        around.Add("infantry", 3, "Идут", 550, 650, 0, 550, 100, 0);
        around.Add("infantry", 4, "Север", 900, 650, 0, 900, 120, 0);
        around.Add("infantry", 5, "Юг", 900, 150, 180, 900, 680, 180);
        list.Add(around);

        // Облик (Г32): по отряду каждого шаблона, по 200 человек — приблизь, чтобы разглядеть бойцов
        var parade = new Scene { Name = "Рода войск", Turns = 3, Geo = MoveTests.Open(1100, 600),
            Note = "Облик фигурок (Г32): фигурка 5 × 2 — десять человечков сверху; щит, капюшон или попона — цвет отряда. " +
                   "Пикинёры опускают пики в первых четырёх шеренгах, задние держат стоймя. Издали фигурка снова плашка. Рисунки свои (Г10)." };
        string[][] kinds = {
            new[] { "militia", "Ополчение" }, new[] { "infantry", "Пехота" }, new[] { "guard", "Гвардия" }, new[] { "pikemen", "Пикинёры" },
            new[] { "archers", "Лучники" }, new[] { "crossbowmen", "Арбалетчики" }, new[] { "knights", "Конные рыцари" }, new[] { "elite_cavalry", "Элитная конница" },
        };
        for (int k = 0; k < kinds.Length; k++)
        {
            double x = 80 + k * 130;
            parade.Add(kinds[k][0], k + 1, kinds[k][1], x, 500, 0, x, 300, 0, men: 200);
        }
        list.Add(parade);
        // Облик земли и построек (В1–В3): сгенерированные крепости — стены, башни, ворота, дома, ров, рощи, холм
        var cm = MapGen.Generate("concentric", new Dictionary<string, object> { ["hill"] = true, ["moat"] = true, ["gates"] = 2.0 }, 11);
        var castle = new Scene { Name = "Облик: замок", Turns = 2, Geo = new Geo { Map = cm, W = Terrain.WidthM(cm), H = Terrain.HeightM(cm) },
            Note = "В1–В5: земля с неровными краями по клеткам 5 м, светотень холма и горизонтали, рощи кронами, ров с тёмной кромкой. " +
                   "Стены — каменная лента с зубцами, башни — с конусом крыши, донжон, ворота створками; тени ложатся влево вниз. " +
                   "Стороны — своими цветами. Сгенерированный концентрический замок на холме, зерно 11. Рисунки свои (Г10)." };
        castle.Add("infantry", 1, "Пехота", 230, 560, 0, 230, 480, 0, men: 400);
        castle.Add("archers", 2, "Лучники", 360, 570, 0, 360, 500, 0, men: 300);
        castle.Add("knights", 3, "Рыцари", 500, 570, 0, 480, 490, 0, men: 300);
        castle.Stand("pikemen", 4, "Враг: вылазка", 350, 100, 180, faction: 2);
        list.Add(castle);
        var pm = MapGen.Generate("palisade", new Dictionary<string, object> { ["moat"] = false }, 5);
        var ostrog = new Scene { Name = "Облик: острог", Turns = 2, Geo = new Geo { Map = pm, W = Terrain.WidthM(pm), H = Terrain.HeightM(pm) },
            Note = "Частокол — ряд брёвен торцами, вышки и избы под соломой и тёсом, дорога к воротам. Сгенерированный острог, зерно 5." };
        ostrog.Add("militia", 1, "Ополчение", 90, 340, 0, 90, 290, 0, men: 300);
        ostrog.Stand("infantry", 2, "Враг: пехота", 420, 70, 180, faction: 2);
        list.Add(ostrog);
        // ── бой в движении (БД1) ──
        var hit = new Scene { Name = "Бой: натиск и стычки", Turns = 3, Geo = MoveTests.Open(1100, 800),
            Note = "БД1 (Г62, Г29, К29): касание — обмен ударами по формуле стола, бой идёт через границу хода без перерыва. " +
                   "Рыцари с разбега 150 м — натиск: всплеск урона в первые 2 с, пехота в это время не отвечает. По пикам во фронт натиска нет, " +
                   "а ответ пик по коннице ×3. Пехота сходится с пехотой посреди хода. Павшие фигурки — серые крестики, строй смыкается с краёв (Г30)." };
        hit.Battle = new Battle(hit.Geo, R0, new EngineContext { Rng = new Mulberry32(5).Next });
        hit.Fighter("infantry", 2, "Враг: пехота", 200, 520, 0, faction: 2);
        var k1 = hit.Fighter("knights", 1, "Рыцари", 200, 520 - (4 + 150 + 7.5), 180);
        hit.Fighter("pikemen", 4, "Враг: пикинёры", 650, 520, 0, faction: 2);
        var k2 = hit.Fighter("knights", 3, "Рыцари на пики", 650, 520 - (5 + 150 + 7.5), 180);
        hit.Fighter("infantry", 6, "Враг: пехота Б", 980, 520, 0, faction: 2);
        var i1 = hit.Fighter("infantry", 5, "Пехота", 980, 520 - (4 + 60 + 4), 180);
        hit.Order(k1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2, Charge = true });
        hit.Order(k2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4, Charge = true });
        hit.Order(i1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 6 });
        list.Add(hit);

        var flank = new Scene { Name = "Бой: фланг и потери", Turns = 3, Geo = MoveTests.Open(1000, 700),
            Note = "Г63: атакованный во фланг сам не поворачивается — ждёт приказа, удар во фланг глушит его ответ. " +
                   "Г44: начинает атакующий. Гвардия (дисциплина 80+: 2 удара за круг) рубит ополчение — фигурки падают, фронт сужается как у фишки трекера (Г30)." };
        flank.Battle = new Battle(flank.Geo, R0, new EngineContext { Rng = new Mulberry32(7).Next });
        flank.Fighter("infantry", 2, "Враг: стоят", 300, 400, 0, faction: 2);
        var fl = flank.Fighter("infantry", 1, "Во фланг", 300 - 62.5 - 4 - 40, 400, 90);
        flank.Fighter("militia", 4, "Враг: ополчение", 750, 400, 0, faction: 2);
        var gd = flank.Fighter("guard", 3, "Гвардия", 750, 400 - (4 + 30 + 4), 180);
        flank.Order(fl, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
        flank.Order(gd, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4 });
        list.Add(flank);

        var shoot = new Scene { Name = "Бой: стрельба", Turns = 3, Geo = MoveTests.Open(1300, 800),
            Note = "БД2 (Г65, Г66, Г67): стрелки бьют только по приказу и отвечают, если по ним стреляют. Каждая стрела летит сама и задевает того, " +
                   "кого встретит; бойцы идут вместе со своими фигурками. По идущей цели — с упреждением и ошибкой. Павшие остаются лежать, под ними — кровь, " +
                   "брызги — по направлению удара. Слева — лучники по стоящей пехоте, посередине — перестрелка, справа — лучники встречают наступающую пехоту." };
        shoot.Battle = new Battle(shoot.Geo, R0, new EngineContext { Rng = new Mulberry32(9).Next });
        shoot.Fighter("infantry", 2, "Враг: пехота", 220, 520, 0, faction: 2);
        var s1 = shoot.Fighter("archers", 1, "Лучники", 220, 520 - (4 + 100 + 2.5), 180);
        shoot.Fighter("archers", 4, "Враг: стрелки", 650, 520, 0, faction: 2);
        var s2 = shoot.Fighter("archers", 3, "Стрелки", 650, 520 - (2.5 + 120 + 2.5), 180);
        var s3 = shoot.Fighter("archers", 5, "Лучники Б", 1080, 330, 0);
        var foe = shoot.Fighter("infantry", 6, "Враг: наступают", 1080, 330 - (2.5 + 190 + 4), 180, faction: 2);
        shoot.Order(s1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
        shoot.Order(s2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4 });
        shoot.Order(s3, new MoveOrder { Kind = OrderKind.Attack, TargetId = 6 });
        shoot.Order(foe, new MoveOrder { Kind = OrderKind.Attack, TargetId = 5 });
        list.Add(shoot);

        var wrap = new Scene { Name = "Бой: охват и двое на одного", Turns = 3, Geo = MoveTests.Open(1100, 800),
            Note = "БД3 (Г68, Г69). Слева — рыцари шире пехоты: свисающие колонны сами огибают её углы и бьют во фланг и в тыл, " +
                   "колонна идёт целиком, голова — к врагу; мест не хватило — встают второй линией. Справа — двое на одного: " +
                   "колонны «Стоят» делятся между врагами (каждая бьёт того, кого касается), ответ — один на круг на всех: " +
                   "первый ударивший его получает, второй — нет; удар во фланг ответа не даёт вовсе." };
        wrap.Battle = new Battle(wrap.Geo, R0, new EngineContext { Rng = new Mulberry32(11).Next });
        wrap.Fighter("infantry", 2, "Враг: пехота", 260, 450, 0, faction: 2);
        var kn = wrap.Fighter("knights", 1, "Рыцари", 260, 450 - (4 + 40 + 7.5), 180);
        wrap.Fighter("infantry", 5, "Враг: стоят", 780, 450, 0, faction: 2);
        var w1 = wrap.Fighter("infantry", 3, "В лоб", 780, 450 - (4 + 40 + 4), 180, men: 500);
        var w2 = wrap.Fighter("infantry", 4, "Во фланг", 780 + 62.5 + 4 + 60, 450, 270, men: 500);
        wrap.Order(kn, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
        wrap.Order(w1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 5 });
        wrap.Order(w2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 5 });
        list.Add(wrap);

        var flee = new Scene { Name = "Бой: бегство и паника", Turns = 4, Geo = MoveTests.Open(1800, 1100),
            Note = "БД4 (Г70, Г71, Г73, Г74). После каждого удара с потерями — проверки, как подсказывает журнал стола: БД ≤ 40 — проверка БД, " +
                   "БД на нуле — на побег. Провал — отряд бежит толпой прочь от врага на норме хода, сквозь своих, и уходит за край карты. " +
                   "Слева гвардия ломает ополчение — сосед в 60 м видит бегство и тоже бежит (каскадная паника), дальние в 320 м не бросают. " +
                   "Справа рыцари ломают пехоту и рубят бегущих — те не отвечают; кого обняли с трёх сторон, разбегается в открытую сторону." };
        flee.Battle = new Battle(flee.Geo, R0, new EngineContext { Rng = new Mulberry32(3).Next });
        Mover Weak(string tpl, int id, string name, double x, double y, double disc, double morale, int faction = 2)
        {
            var m = flee.Fighter(tpl, id, name, x, y, 0, faction: faction);
            m.P.U.Discipline = disc; m.P.U.Morale = morale; return m;
        }
        Weak("militia", 2, "Враг: ополчение", 450, 560, 1, 70);
        Weak("militia", 3, "Враг: сосед", 450 - 125 - 60, 560, 1, 70);
        Weak("militia", 4, "Враг: дальние", 450 + 125 + 320, 560, 1, 70);
        var fg = flee.Fighter("guard", 1, "Гвардия", 450, 560 - (4 + 0.5 + 4), 180);
        Weak("infantry", 6, "Враг: пехота", 1450, 420, 1, 30);
        var fk = flee.Fighter("knights", 5, "Рыцари", 1450, 420 - (4 + 0.5 + 7.5), 180);
        flee.Order(fg, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
        flee.Order(fk, new MoveOrder { Kind = OrderKind.Attack, TargetId = 6 });
        list.Add(flee);

        var rally = new Scene { Name = "Бой: сплотить", Turns = 7, Geo = MoveTests.Open(1000, 760),
            Note = "БД4 (Г72): приказ «сплотить» бегущим. Пока враг ближе 150 м — ждут и бегут дальше; отошли — бросок d100 ≤ дисциплина: " +
                   "успех — БД 40 и снова в строю там, где основная толпа, лицом к врагу; провал — бегут дальше. Иных приказов бегущий не слышит. " +
                   "Пехота ломает новобранцев в упор и после первого хода встаёт. Слева новобранцам (дисциплина 55) каждый ход приказывают сплотиться — " +
                   "бросок раз в ход, пока не выйдет; справа (дисциплина 20) приказа нет: бегут до края карты и уходят с поля." };
        rally.Battle = new Battle(rally.Geo, R0, new EngineContext { Rng = new Mulberry32(11).Next });
        Mover Recruits(int id, string name, double x, double disc)
        {
            var m = rally.Fighter("infantry", id, name, x, 330, 0, faction: 2);
            m.P.U.Discipline = disc; m.P.U.Morale = 12; return m;
        }
        var rec1 = Recruits(2, "Новобранцы", 270, 55);
        Recruits(4, "Новобранцы Б", 730, 20);
        var r1 = rally.Fighter("infantry", 1, "Пехота", 270, 330 - (4 + 0.5 + 4), 180, men: 500);
        var r2 = rally.Fighter("infantry", 3, "Пехота Б", 730, 330 - (4 + 0.5 + 4), 180, men: 500);
        rally.Order(r1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
        rally.Order(r2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4 });
        rally.Before = turn =>
        {
            if (turn < 1) return;
            if (turn == 1) { rally.Order(r1, new MoveOrder { Kind = OrderKind.Hold }); rally.Order(r2, new MoveOrder { Kind = OrderKind.Hold }); }
            if (rec1.Fleeing) rally.Battle.Order(rec1, new MoveOrder { Kind = OrderKind.Rally });   // игрок приказывает каждый ход, пока бегут
        };
        list.Add(rally);

        // Облик (В13): анимации пачки 1 — древки к бою, взвод арбалета, аллюры коня, удары, павшие и раненые
        var anim = new Scene { Name = "Облик: анимации", Turns = 3, Geo = MoveTests.Open(1300, 800),
            Note = "В13. Слева пикинёры идут на пехоту с пиками стоймя и опускают их, когда до врага 30 м, — передние первыми. " +
                   "Дальше арбалетчики бьют по пехоте и взводят арбалеты через стремя. Пехота рубит ополчение: удары сбоку и сверху, " +
                   "уколы, щит навстречу удару, вспышка в миг удара. Справа рыцари шагом и рысью выходят на 40 м и встают — кони переступают " +
                   "и машут хвостами. Павший сначала качнётся от удара, потом падает; раненые (доля — по итогам удара стола, Г39) " +
                   "ползут прочь от врага, оставляя кровавый след, или корчатся на месте и через 4–12 с затихают." };
        anim.Battle = new Battle(anim.Geo, R0, new EngineContext { Rng = new Mulberry32(13).Next });
        anim.Fighter("infantry", 2, "Враг: пехота", 190, 420, 0, faction: 2, men: 400);
        var apk = anim.Fighter("pikemen", 1, "Пикинёры", 190, 420 - 170, 180, men: 400);
        anim.Fighter("infantry", 4, "Враг: пехота Б", 520, 420, 0, faction: 2, men: 400);
        var axb = anim.Fighter("crossbowmen", 3, "Арбалетчики", 520, 420 - 115, 180, men: 300);
        anim.Fighter("militia", 6, "Враг: ополчение", 850, 420, 0, faction: 2, men: 400);
        var ain = anim.Fighter("infantry", 5, "Пехота", 850, 420 - (4 + 0.5 + 4), 180, men: 400);
        var akn = anim.Fighter("knights", 7, "Рыцари", 1150, 640, 0, men: 200);
        anim.Order(apk, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 });
        anim.Order(axb, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4 });
        anim.Order(ain, new MoveOrder { Kind = OrderKind.Attack, TargetId = 6 });
        anim.Order(akn, new MoveOrder { X = 1150, Y = 600, Facing = 0 });
        list.Add(anim);

        // Б1 (Г82, Г85, Г92): бойцы — тела, фигурка — колонна во всю глубину строя за якорем (переключатель MenBodies)
        var RB = MenBodyTests.RB;
        var b1 = new Scene { Name = "Б1: бойцы — тела", Turns = 4, Geo = MoveTests.Open(1300, 900),
            Note = "Б1, новый режим за переключателем (Г92). Каждый боец — тело: толкается, уступает, упирается сам; фигурка — колонна во всю глубину " +
                   "строя (Г85), её ведёт якорь, а для боя она — середина своих бойцов (Г91). Слева вверху свои идут встречным курсом — пропускают по " +
                   "очереди (Г57). Справа вверху пехота сходится с пехотой — стена о стену, сквозь врага не проходят (Г89). Слева внизу стрелки проходят " +
                   "сквозь свою пехоту (Г56). Справа внизу рыцари с разбега бьют пехоту." };
        b1.Battle = new Battle(b1.Geo, RB, new EngineContext { Rng = new Mulberry32(17).Next });
        var ba = b1.Fighter("infantry", 1, "Свои: на восток", 150, 220, 90, men: 400);
        var bb = b1.Fighter("infantry", 2, "Свои: на запад", 560, 220, 270, men: 400);
        b1.Order(ba, new MoveOrder { X = 560, Y = 220, Facing = 90 }); b1.Order(bb, new MoveOrder { X = 150, Y = 220, Facing = 270 });
        b1.Fighter("infantry", 4, "Враг: пехота", 950, 340, 0, faction: 2, men: 600);
        var bc = b1.Fighter("infantry", 3, "Пехота", 950, 140, 180, men: 600);
        b1.Order(bc, new MoveOrder { Kind = OrderKind.Attack, TargetId = 4 });
        b1.Fighter("infantry", 5, "Пехота стоит", 300, 640, 0, men: 600);
        var bd = b1.Fighter("archers", 6, "Стрелки сквозь своих", 300, 730, 0, men: 300);
        b1.Order(bd, new MoveOrder { X = 300, Y = 560, Facing = 0 });
        b1.Fighter("infantry", 8, "Враг: под натиск", 1000, 760, 180, faction: 2, men: 500);
        var be = b1.Fighter("knights", 7, "Рыцари", 1000, 760 - (4 + 150 + 7.5), 180, men: 200);
        b1.Order(be, new MoveOrder { Kind = OrderKind.Attack, TargetId = 8, Charge = true });
        list.Add(b1);

        var rmap = MapGen.Generate("river", new Dictionary<string, object> { ["widthM"] = 1200.0, ["depthM"] = 900.0, ["fords"] = 1.0, ["bridges"] = 1.0 }, 7);
        var b1r = new Scene { Name = "Б1: переправа", Turns = 8, Geo = new Geo { Map = rmap, W = Terrain.WidthM(rmap), H = Terrain.HeightM(rmap) },
            Note = "Б1, новый режим: та же карта, что «Река: брод и мост». Строй складывается в колонну перед мостом и бродом (Г59), бойцы, которым " +
                   "к месту напрямик мешает вода, идут по карте направлений отряда; колонна не дёргается между шириной в 6 и 7 рядов." };
        b1r.Battle = new Battle(b1r.Geo, RB, new EngineContext { Rng = new Mulberry32(19).Next });
        var ri = b1r.Fighter("infantry", 1, "Пехота", 350, 820, 0);
        var rk = b1r.Fighter("knights", 2, "Конница", 850, 830, 0, men: 300);
        b1r.Order(ri, new MoveOrder { X = 350, Y = 80, Facing = 0 }); b1r.Order(rk, new MoveOrder { X = 850, Y = 60, Facing = 0 });
        list.Add(b1r);

        // Г123: узость, дом, узость + дом — пехота и конница, под мерилом Г118
        Scene G123(string name, int turns, Action<TerrainMap> paint, string note)
        {
            var sc = new Scene { Name = name, Turns = turns, Geo = MoveTests.Open(1000, 1000), Note = note };
            paint(sc.Geo.Map);
            sc.Add("infantry", 1, "Пехота", 300, 900, 0, 300, 80, 0);
            sc.Add("knights", 2, "Конница", 700, 920, 0, 700, 60, 0, men: 400);
            return sc;
        }
        void Narrows(TerrainMap g, int row)   // стена поперёк поля с проходами 20 м против каждого отряда
        {
            Terrain.PaintRect(g, "t", 0, row, 199, row + 1, Terrain.Id("wall"));
            Terrain.PaintRect(g, "t", 58, row, 61, row + 1, Terrain.Id("field"));
            Terrain.PaintRect(g, "t", 138, row, 141, row + 1, Terrain.Id("field"));
        }
        void Houses(TerrainMap g, int row)   // дом 20 × 15 м на оси каждого отряда
        {
            Terrain.PaintRect(g, "t", 58, row, 61, row + 2, Terrain.Id("building"));
            Terrain.PaintRect(g, "t", 138, row, 141, row + 2, Terrain.Id("building"));
        }
        list.Add(G123("Г123: узость", 8, g => Narrows(g, 100), "Стена с проходом 20 м: строй сужается с подхода, за проходом расходится постепенно."));
        list.Add(G123("Г123: дом", 8, g => Houses(g, 100), "Дом 20 × 15 м на оси: строй обходит его согласованными дугами — внутренний у стены, остальные шире."));
        list.Add(G123("Г123: узость + дом", 9, g => { Narrows(g, 120); Houses(g, 90); }, "Проход 20 м, за ним в 135 м дом: сперва проход, потом дом; между ними строй не расходится зря."));
        {
            // Г144, правило 4 (Алекс 29.11.2026 по ролику Iron Kings; кадр графики 0.3.22: стороны перемешаны полосой в 15 м)
            var sc = new Scene { Name = "Г144: пехота на пехоту", Turns = 4, Geo = MoveTests.Open(600, 600), Note = "Две линии пехоты по 1000 сходятся в лоб: бьются на дистанции оружия, строи не перемешиваются." };
            sc.Battle = new Battle(sc.Geo, R0, new EngineContext { Rng = new Mulberry32(2030).Next });
            var pa1 = sc.Fighter("infantry", 1, "Синие", 300, 380, 0, faction: 1); var pb1 = sc.Fighter("infantry", 2, "Красные", 300, 220, 180, faction: 2);
            sc.Order(pa1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 }); sc.Order(pb1, new MoveOrder { Kind = OrderKind.Attack, TargetId = 1 });
            list.Add(sc);
        }
        {
            // Г138 (30.11.2026): учебное поле, 285-я с — «Пехота Арнора» стоит боком к идущей на неё «Пехоте Дарлтонов» (87° от курса, 140 м)
            var sc = new Scene { Name = "Г138: встреча углом", Turns = 2, Geo = MoveTests.Open(800, 800), Note = "Линия пехоты атакует врага, что идёт на неё сбоку под прямым углом: успевает довернуться фронтом, бьётся всей линией, а не концом." };
            sc.Battle = new Battle(sc.Geo, R0, new EngineContext { Rng = new Mulberry32(2031).Next });
            var pa2 = sc.Fighter("infantry", 1, "Синие", 488, 401, 34, faction: 1); var pb2 = sc.Fighter("infantry", 2, "Красные", 375, 316, 139, faction: 2);
            sc.Order(pa2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2 }); sc.Order(pb2, new MoveOrder { Kind = OrderKind.Attack, TargetId = 1 });
            list.Add(sc);
        }
        {
            // Г138 (01.12.2026): учебное поле — «Королевская стража» (1000 коней, фронт 300 м) бьёт галопом в голову колонны: 85 колонн из 100
            // врага перед собой не имеют и сбиваются в кучу
            var sc = new Scene { Name = "Г138: натиск в узкую цель", Turns = 2, Geo = MoveTests.Open(900, 700), Note = "1000 рыцарей с натиском бьют 150 рыцарей (цель в шесть раз у́же): колонны без врага впереди придерживают коней и заходят во фланг строем, кони не сбиваются в кучу." };
            sc.Battle = new Battle(sc.Geo, R0, new EngineContext { Rng = new Mulberry32(2032).Next });
            var pa3 = sc.Fighter("knights", 1, "Синие", 450, 500, 0, faction: 1); var pb3 = sc.Fighter("knights", 2, "Красные", 450, 250, 180, faction: 2, men: 150);
            sc.Order(pa3, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2, Charge = true }); sc.Order(pb3, new MoveOrder { Kind = OrderKind.Hold });
            list.Add(sc);
        }
        {
            // Г144 (29.11.2026): на учебном поле конница после рубки шла через брод и сбивалась в кучу — 885 пар коней в одной точке
            var sc = new Scene { Name = "Г144: конница через брод", Turns = 5, Geo = MoveTests.Open(1000, 1000), Note = "Ручей поперёк поля, брод 80 м: 800 рыцарей и 1000 пехоты переходят его — сужаются, идут очередью, не сбиваются в кучу." };
            Terrain.PaintRect(sc.Geo.Map, "t", 0, 100, 199, 102, Terrain.Id("water"));
            Terrain.PaintRect(sc.Geo.Map, "t", 132, 100, 147, 102, Terrain.Id("ford"));
            Terrain.PaintRect(sc.Geo.Map, "t", 52, 100, 67, 102, Terrain.Id("ford"));
            sc.Add("knights", 1, "Конница", 700, 800, 0, 700, 250, 0, men: 800);
            sc.Add("infantry", 2, "Пехота", 300, 650, 0, 300, 380, 0);
            list.Add(sc);
        }
        // Алекс 13.10.2026: конница на конницу — кони проходили сквозь коней, атакующий уезжал за цель
        Scene CavCav(string name, bool both, string note, bool away = false)
        {
            var sc = new Scene { Name = name, Turns = 4, Geo = MoveTests.Open(1200, 800), Note = note };
            sc.Battle = new Battle(sc.Geo, R0, new EngineContext { Rng = new Mulberry32(11).Next });
            var g = sc.Fighter("knights", 2, "Стража", 350, 400, 90, faction: 2, men: 400);
            var d = sc.Fighter("knights", 1, "Дарлтоны", 800, 400, 270, men: 400);
            sc.Order(d, new MoveOrder { Kind = OrderKind.Attack, TargetId = 2, Charge = true });
            if (both) sc.Order(g, new MoveOrder { Kind = OrderKind.Attack, TargetId = 1, Charge = true });
            if (away) sc.Order(g, new MoveOrder { X = 60, Y = 400, Facing = 270 });
            return sc;
        }
        list.Add(CavCav("Конница на стоящую конницу", false, "Натиск конницы на стоящую конницу: кони не проходят сквозь коней, атакующий не уезжает за цель."));
        list.Add(CavCav("Конница на конницу", true, "Встречный натиск двух конниц."));
        list.Add(CavCav("Конница вдогон", false, "Цель уходит налево, конница догоняет её и бьёт в тыл.", away: true));
        {
            // учебное поле игры (PlayScenarios.Training, Графика: замер Г118 в показе) — обе стороны под ИИ: Дарлтоны обходят, Пикшарп наступает на их конницу
            var tmap = Terrain.Create(1600, 1100, Terrain.Id("field"));
            Terrain.PaintDisc(tmap, "z", 230, 64, 26, 1); Terrain.PaintDisc(tmap, "z", 230, 64, 13, 2);
            Terrain.PaintRect(tmap, "t", 40, 40, 90, 90, Terrain.Id("forest"));
            Terrain.PaintSegment(tmap, "t", 0, 116, 320, 104, 1, Terrain.Id("water"));
            Terrain.PaintSegment(tmap, "t", 140, 111, 156, 110, 1, Terrain.Id("ford"));
            Terrain.PaintSegment(tmap, "t", 236, 107, 252, 106, 1, Terrain.Id("ford"));
            var sc = new Scene { Name = "Учебное поле под ИИ", Turns = 7, Geo = new Geo { Map = tmap, W = Terrain.WidthM(tmap), H = Terrain.HeightM(tmap) }, Note = "Учебное поле игры: обе стороны под ИИ (Дарлтоны обходят, Пикшарп наступает на их конницу)." };
            sc.Battle = new Battle(sc.Geo, R0, new EngineContext { Rng = new Mulberry32(uint.Parse(Environment.GetEnvironmentVariable("TSEED") ?? "2026")).Next });
            var T = new List<Mover>();
            void Put(string tpl, int id, string name, double x, double y, double f, int side) { var m = sc.Fighter(tpl, id, name, x, y, f, faction: side); sc.Order(m, new MoveOrder { Kind = OrderKind.Hold }); T.Add(m); }
            Put("infantry", 1, "Пехота Арнора", 620, 900, 0, 1); Put("infantry", 2, "Пехота Арнора II", 820, 900, 0, 1); Put("archers", 3, "Лучники Арнора", 720, 990, 0, 1);
            Put("knights", 4, "Королевская стража", 1150, 930, 0, 1); Put("pikemen", 5, "Пикинёры", 380, 930, 0, 1);
            Put("infantry", 11, "Пехота Дарлтонов", 700, 260, 180, 2); Put("infantry", 12, "Пехота Тосавы", 920, 260, 180, 2); Put("militia", 13, "Ополчение Вульфхартов", 540, 380, 180, 2);
            Put("knights", 14, "Конница Дарлтонов", 1180, 300, 180, 2); Put("crossbowmen", 15, "Арбалетчики Берга", 820, 160, 180, 2);
            sc.Battle.AssignSide(2, AiKind.Flank, 1); sc.Battle.AssignSide(1, AiKind.Advance, 14);
            var bt = sc.Battle; sc.Before = turn => bt.AiOrders();
            list.Add(sc);
        }
        {
            // Г136, графика 29.11.2026 (0.3.19): конница, перестраиваясь в клин на ходу, съезжалась на места боком и за два хода не заканчивала
            var sc = new Scene { Name = "Г136: клин на ходу", Turns = 3, Geo = MoveTests.Open(1000, 1000), Note = "Приказ «идти клином»: конница и пехота перестраиваются на ходу — кони доезжают до мест, поворачивая по ходу, а не боком." };
            sc.Battle = new Battle(sc.Geo, R0, new EngineContext { Rng = new Mulberry32(2029).Next });
            var k = sc.Fighter("knights", 1, "Конница", 700, 900, 0, men: 500); var f = sc.Fighter("infantry", 2, "Пехота", 300, 900, 0);
            sc.Order(k, new MoveOrder { X = 700, Y = 300, Facing = 0, Shape = "wedge" });
            sc.Order(f, new MoveOrder { X = 300, Y = 650, Facing = 0, Shape = "wedge" });
            list.Add(sc);
        }
        return list;
    }
    // зонд: конница на конницу — по секундам: центры, кони врагов внутри друг друга, сколько атакующих за тылом цели
    public static void CavProbe(string name)
    {
        var R = Rules.Base; var sc = Scenes().First(s => s.Name == name); var ms = sc.Units.Select(u => u.M).ToList();
        double L = R.Ranged.HorseLength, Wd = R.Ranged.HorseWidth, clock = 0, last = -1;
        for (int turn = 0; turn < sc.Turns; turn++)
        {
            sc.Before?.Invoke(turn);
            Action<double> rec = t =>
            {
                double now = clock + t; if (now - last < 1 - 1e-6) return; last = now;
                var all = ms.SelectMany(m => m.Men.Where(x => x.Alive).Select(x => (m, x))).ToList();
                int own = 0, foe = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    var a = all[i].x; double h = a.Facing * Math.PI / 180, fx = Math.Sin(h), fy = -Math.Cos(h);
                    for (int j = i + 1; j < all.Count; j++)
                    {
                        var b = all[j].x; double ex = b.X - a.X, ey = b.Y - a.Y; if (Math.Abs(ex) > 4 || Math.Abs(ey) > 4) continue;
                        double along = Math.Abs(ex * fx + ey * fy), side = Math.Abs(-ex * fy + ey * fx);
                        if (along < L * 0.8 && side < Wd * 0.8) { if (all[i].m == all[j].m) own++; else foe++; }
                    }
                }
                var line = string.Join("; ", ms.Select(m => $"«{m.P.U.Name}» ({m.P.X:0},{m.P.Y:0}) курс {m.P.Facing:0} {(m.Done ? "дошёл" : $"v {m.Vs:0.0}")}{(m.Held ? " упёрся" : "")}{(m.InMelee ? " в бою" : "")} люди x {m.Men.Where(x => x.Alive).Min(x => x.X):0}…{m.Men.Where(x => x.Alive).Max(x => x.X):0} ({m.Men.Count(x => x.Alive)}, в схватке {m.Men.Count(x => x.Alive && x.Foe != null)})"));
                Console.WriteLine($"{now,5:0} с  внутри: своих {own}, врагов {foe} | {line}");
            };
            sc.Battle.Turn(rec); clock += R.Move.TurnSec;
        }
    }
    static readonly Rules R0 = Rules.Base;

    // Прыжки (жалоба Алекса 02.10.2026: «фигурки телепортируются, упёршись»): тело (по ссылке) или фигурка в кадре
    // полигона (по номеру тела) сдвинулись за шаг дальше, чем за шаг можно пройти (45 м/с). Возвращает строки прыжков.
    // При бойцах-телах (Г92) тела — бойцы: проверяются они; колонна — середина своих живых бойцов, при павших и пересадке
    // она смещается скачком, это не тело (бойцы в кадре полигона записаны смещением от неё — на рисунке стоят где стояли)
    public static List<string> Jumps(params string[] only)
    {
        var R = Rules.Base; var found = new List<string>();
        double lim = 30 * R.Move.Dt * 1.5;
        bool menMode = R.Move.MenBodies; var prevMan = new Dictionary<Man, (double x, double y)>();
        foreach (var sc in Scenes())
        {
            if (only.Length > 0 && !only.Contains(sc.Name)) continue;
            var ms = sc.Units.Select(u => u.M).ToList();
            if (sc.Battle == null) foreach (var (m, o) in sc.Units) if (o != null) MoveSim.Give(m, o, sc.Geo, R);
            var prev = new Dictionary<FigState, (double x, double y)>();
            double?[][] was = Snap(ms); double clock = 0;
            for (int turn = 0; turn < sc.Turns; turn++)
            {
                sc.Before?.Invoke(turn);
                Action<double> rec = t =>
                {
                    if (menMode)
                    {
                        foreach (var m in ms)
                            foreach (var man in m.Men)
                            {
                                if (!man.Alive) { prevMan.Remove(man); continue; }
                                if (prevMan.TryGetValue(man, out var p) && JsMath.Hypot(man.X - p.x, man.Y - p.y) > lim)
                                {
                                    int cell = (int)(man.Y / Terrain.CellM) * sc.Geo.Map.W + (int)(man.X / Terrain.CellM);
                                    found.Add($"{sc.Name}, {clock + t:0.00} с: боец «{m.P.U.Name}» №{man.Id} — {JsMath.Hypot(man.X - p.x, man.Y - p.y):0.0} м за шаг (клетка {Terrain.NameOf(sc.Geo.Map.T[cell])}, жёсткий={man.WasRigid}, пересадка={man.Reseat}, лежит={man.DownLeft > 0}, ряд {man.Row}, из ({p.x:0.0},{p.y:0.0}) в ({man.X:0.0},{man.Y:0.0}))");
                                }
                                prevMan[man] = (man.X, man.Y);
                            }
                        return;
                    }
                    foreach (var m in ms)
                        foreach (var s in m.Figs)
                        {
                            if (prev.TryGetValue(s, out var p) && JsMath.Hypot(s.X - p.x, s.Y - p.y) > lim)
                                found.Add($"{sc.Name}, {clock + t:0.00} с: тело «{m.P.U.Name}» №{s.Id} — {JsMath.Hypot(s.X - p.x, s.Y - p.y):0.0} м за шаг");
                            prev[s] = (s.X, s.Y);
                        }
                    var now = Snap(ms);
                    for (int u = 0; u < now.Length; u++)
                        for (int k = 4; k + 1 < Math.Min(now[u].Length, was[u].Length); k += 2)
                            if (now[u][k].HasValue && was[u][k].HasValue && JsMath.Hypot(now[u][k].Value - was[u][k].Value, now[u][k + 1].Value - was[u][k + 1].Value) > lim + 0.2)
                                found.Add($"{sc.Name}, {clock + t:0.00} с: в кадре «{ms[u].P.U.Name}» №{(k - 4) / 2} прыгнула");
                    was = now;
                };
                if (sc.Battle != null) sc.Battle.Turn(rec); else MoveSim.Turn(ms, sc.Geo, R, rec);
                clock += R.Move.TurnSec;
            }
        }
        return found;
    }

    // Г118: мерило гладкого движения по записи — по каждому бойцу, кадр показа Smooth.SampleSec: скорость не выше своей наибольшей
    // (+VmaxK), конь не едет задом и вбок быстрее шага, курс тела не быстрее предела, скорость меняется не быстрее разгона и
    // торможения. Боец в касании с врагом (Foe), сбитый или в поединке — не считается: остановка о врага и толкотня — не движение.
    // Возвращает нарушения (строки) и счёт по видам и сценам
    public sealed class SmoothReport
    {
        public readonly List<string> Lines = new List<string>();
        public readonly Dictionary<string, int> ByKind = new Dictionary<string, int>();
        public readonly Dictionary<string, int> ByScene = new Dictionary<string, int>();
        public readonly Dictionary<string, double> Worst = new Dictionary<string, double>();
        public readonly List<(string scene, string kind, string unit, double t, double val, double lim, string line)> Recs = new List<(string, string, string, double, double, double, string)>();
        public int Samples;
        public int Count => Lines.Count;
        public long HorsePairs, HorseFrames, HorsePairsMelee;
        public readonly Dictionary<string, int> BodyJumps = new Dictionary<string, int>();
        public int HorsePairsWorst; public string HorsePairsAt = "";   // Г122: кони вплотную   // BodyJumps — рисуемый курс тела коня (BodyFacing) прыгнул > 45° за кадр: «отряд, секунда» → сколько коней
        public readonly Dictionary<string, long> HorseByScene = new Dictionary<string, long>();
        // разбивка пар «кони вплотную» по отрядам и отрезкам в 15 с: сколько пар и что отряд в это время делал (приказ, в схватке, «к бою», колонн, ход рамки)
        public readonly Dictionary<(string scene, string unit, int slot), (long n, string what)> HorseByUnit = new Dictionary<(string, string, int), (long, string)>();
        public readonly Dictionary<string, (double sum, double shifted, double far, int n)> ReseatByUnit = new Dictionary<string, (double, double, double, int)>();   // сколько бойцов отряда в пересадке, пока он в схватке
        public readonly Dictionary<string, int> AccWhy = new Dictionary<string, int>();   // «разгон» — по обстоятельствам шага
        public readonly Dictionary<(string unit, int slot), (int n, string what)> AccByUnit = new Dictionary<(string, int), (int, string)>();
        public readonly Dictionary<string, int> SideWhy = new Dictionary<string, int>();   // «конь вбок» — по обстоятельствам шага
    }
    public static string TraceUnit; public static int TraceMan; public static bool TraceCol; public static double TraceNear; public static string DumpFile; public static double DumpEvery, DumpFrom, DumpTo = 1e9;   // след одного бойца по кадрам (зонд smooth --trace [--col])
    // Г122: два своих коня вплотную (капсулы в осях курса пересекаются) — мерило считает пары за кадр
    [ThreadStatic] static SmoothReport curRep;
    // выгрузка: колонна бойца и её состояние — «колонна;ряд;охват;бьётся;есть противник;сдвинут;пересажен»
    static string DumpFig(Mover m, Man man)
    {
        var st = man.Fig; int k = st == null ? -1 : m.Figs.IndexOf(st);
        var fg = k >= 0 && k < m.P.Figs.Count ? m.P.Figs[k] : null;
        return $"{(fg == null ? -1 : fg.File)};{(fg == null ? -1 : fg.Rank)};{(st != null && st.Wrap ? 1 : 0)};{(st != null && st.Fighting ? 1 : 0)};{(man.Foe != null ? 1 : 0)};{(man.Shifted ? 1 : 0)};{(man.Reseat ? 1 : 0)}";
    }
    static void HorseOverlaps(string scene, Mover m, double now)
    {
        var R = Rules.Base; double L = R.Ranged.HorseLength, Wd = R.Ranged.HorseWidth;
        var men = m.Men.Where(x => x.Alive && x.DownLeft <= 0).ToList();   // в схватке — тоже (Алекс 13.10.2026: кони сквозь коней в рубке), счёт отдельно
        var grid = new Dictionary<long, List<Man>>();
        long Key(double x, double y) => ((long)Math.Floor(x / 3) << 32) ^ (uint)(int)Math.Floor(y / 3);
        foreach (var x in men) { var k = Key(x.X, x.Y); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<Man>(); l.Add(x); }
        int n = 0, nm = 0;
        foreach (var a in men)
        {
            double h = a.Facing * Math.PI / 180, fx = Math.Sin(h), fy = -Math.Cos(h);
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
            {
                if (!grid.TryGetValue(Key(a.X + dx * 3, a.Y + dy * 3), out var l)) continue;
                foreach (var b in l)
                {
                    if (b.Id <= a.Id) continue;
                    double ex = b.X - a.X, ey = b.Y - a.Y, along = Math.Abs(ex * fx + ey * fy), side = Math.Abs(-ex * fy + ey * fx);
                    if (along < L * 0.8 && side < Wd * 0.8) { if (a.Foe == null && b.Foe == null) n++; else nm++; }   // глубоко внутри друг друга (капсулы с запасом)
                }
            }
        }
        if (n > 0 && curRep != null)
        {
            var hk = (scene, m.P.U.Name, (int)(now / 15));
            curRep.HorseByUnit.TryGetValue(hk, out var hv);
            string what = hv.what ?? $"{(m.Order == null ? "нет" : m.Order.Kind + (m.Order.Kind == OrderKind.Attack ? " на " + m.Order.TargetId + (m.Order.Charge ? " натиск" : "") + (m.Order.Deploy ? " через точку" : "") : ""))}{(m.InMelee ? ", в схватке" : "")}{(m.Hurry ? ", к бою" : "")}{(m.Fleeing ? ", бежит" : "")}{(m.Gallop ? ", галоп" : "")}, колонн {m.Cols}/{m.NominalCols}, ход {m.Vs:0.0}";
            curRep.HorseByUnit[hk] = (hv.n + n, what);
        }
        if (n > 0 && curRep != null) { curRep.HorsePairs += n; curRep.HorseByScene[scene] = (curRep.HorseByScene.TryGetValue(scene, out var v) ? v : 0) + n; if (n > curRep.HorsePairsWorst) { curRep.HorsePairsWorst = n; curRep.HorsePairsAt = $"{scene}, {now:0.0} с «{m.P.U.Name}»"; } }
        if (curRep != null) { curRep.HorseFrames++; curRep.HorsePairsMelee += nm; }
    }
    public static SmoothReport Smooth(params string[] only)
    {
        var R = Rules.Base; var S = R.Smooth; var rep = new SmoothReport(); curRep = rep;
        var prev = new Dictionary<Man, (double x, double y, double vx, double vy, double head, double t, bool contact)>();
        var prevBody = new Dictionary<Man, double>();
        var prevC = new Dictionary<Mover, (double x, double y, double t)>();   // опорная точка отряда (m.P) — по ней знамёна и таблички (Графика, Г118 п.а)
        void Add(string scene, string kind, double val, string what, string unit = "", double t = 0, double lim = 0)
        {
            rep.Recs.Add((scene, kind, unit, t, val, lim, $"{scene}: {kind} — {what}"));
            rep.ByKind[kind] = (rep.ByKind.TryGetValue(kind, out var c) ? c : 0) + 1;
            rep.ByScene[scene] = (rep.ByScene.TryGetValue(scene, out var d) ? d : 0) + 1;
            if (!rep.Worst.TryGetValue(kind, out var w) || val > w) rep.Worst[kind] = val;
            rep.Lines.Add($"{scene}: {kind} — {what}");
        }
        foreach (var sc in Scenes())
        {
            if (only.Length > 0 && !only.Contains(sc.Name)) continue;
            var ms = sc.Units.Select(u => u.M).ToList();
            if (sc.Battle == null) foreach (var (m, o) in sc.Units) if (o != null) MoveSim.Give(m, o, sc.Geo, R);
            prev.Clear(); prevC.Clear(); double clock = 0, last = double.NegativeInfinity;
            if (DumpFile != null && sc.Geo?.Map != null)
                using (var w = System.IO.File.AppendText(DumpFile))
                {
                    var gm = sc.Geo.Map; double cw = sc.Geo.W / gm.W, ch = sc.Geo.H / gm.H;
                    for (int c = 0; c < gm.T.Length; c++)
                    {
                        var key = Terrain.ById.TryGetValue(gm.T[c], out var tt) ? tt.Key : "";
                        if (key != "water" && key != "ford" && key != "bridge" && key != "wall" && key != "building" && key != "forest") continue;
                        double x0 = (c % gm.W) * cw, y0 = (c / gm.W) * ch;
                        w.WriteLine(FormattableString.Invariant($"#;{key};{x0:0.0};{y0:0.0};{x0 + cw:0.0};{y0 + ch:0.0}"));
                    }
                }
            for (int turn = 0; turn < sc.Turns; turn++)
            {
                sc.Before?.Invoke(turn);
                last = double.NegativeInfinity;
                Action<double> rec = t =>
                {
                    if (t - last < S.SampleSec - 1e-6) return;
                    last = t; double now = clock + t;
                    if (DumpEvery > 0 && DumpFile != null && Math.Abs(now - Math.Round(now / DumpEvery) * DumpEvery) < 0.099 && now >= DumpFrom && now <= DumpTo)
                        using (var w = System.IO.File.AppendText(DumpFile))
                        {
                            foreach (var m in ms) w.WriteLine(FormattableString.Invariant($"#;{now:0.0};{m.P.U.Name};{m.P.X:0};{m.P.Y:0};курс {m.P.Facing:0};приказ {(m.Order == null ? "нет" : m.Order.Kind + " цель " + m.Order.TargetId + " → " + m.Order.X.ToString("0") + "," + m.Order.Y.ToString("0"))};в схватке {(m.InMelee ? 1 : 0)};колонн {m.Cols}/{m.NominalCols};id {m.P.U.Id};бежит {(m.Fleeing ? 1 : 0)}"));
                            foreach (var m in ms) foreach (var man in m.Men.Where(x => x.Alive))
                            { var h = Soldiers.HomeOf(m, man); w.WriteLine(FormattableString.Invariant($"{now:0.0};{m.P.U.Name};{man.Id};{man.X:0.00};{man.Y:0.00};{man.Facing:0};{h.x:0.00};{h.y:0.00};{(man.WasRigid ? 1 : 0)};{DumpFig(m, man)}")); }
                        }
                    foreach (var m in ms)
                    {
                        var u = m.P.U; bool horse = BattleMap.IsHorse(u);
                        double top = MoveSim.BodyTop(m, R), vmax = top * S.VmaxK;
                        // рамка (m.P.X/Y): не быстрее нормы + ход фланга при повороте (колесо вокруг фланга несёт центр на полфронта × ω)
                        if (prevC.TryGetValue(m, out var pc) && !m.Fleeing && !m.Gone)
                        {
                            double dtc = now - pc.t, vc = dtc > 1e-9 ? JsMath.Hypot(m.P.X - pc.x, m.P.Y - pc.y) / dtc : 0;
                            double wheelMps = MoveSim.WheelRate(m, R) * Math.PI / 180 * m.P.Fp.Front / 2;
                            if (vc > ((m.Gallop ? R.Gait.HorseGallop : MoveSim.TopSpeed(u, R)) + wheelMps) * S.VmaxK) Add(sc.Name, "рамка", vc, $"{now:0.0} с «{u.Name}»: опорная точка {vc:0.0} м/с ({JsMath.Hypot(m.P.X - pc.x, m.P.Y - pc.y):0.0} м за кадр) при норме {top:0.0} + колесо {wheelMps:0.0}", u.Name, now, (top + wheelMps) * S.VmaxK);
                        }
                        prevC[m] = (m.P.X, m.P.Y, now);
                        if (horse && S.HorseOverlap) HorseOverlaps(sc.Name, m, now);
                        if (m.InMelee && !m.Fleeing)
                        {
                            int rs = 0, sh = 0, fr = 0;
                            foreach (var man in m.Men) { if (!man.Alive) continue; if (man.Reseat || man.Shifted) rs++; if (man.Shifted) sh++; var hm = Soldiers.HomeOf(m, man); if (JsMath.Hypot(hm.x - man.X, hm.y - man.Y) > 3) fr++; }
                            rep.ReseatByUnit.TryGetValue(u.Name, out var rv); rep.ReseatByUnit[u.Name] = (rv.sum + rs, rv.shifted + sh, rv.far + fr, rv.n + 1);
                        }
                        double acc = MoveSim.FigAccel(m, R) / R.Move.FigureAccelK * S.AccelK * S.TolK, turnMax = (horse ? S.HorseTurnDegPerSec : S.FootTurnDegPerSec) * S.TolK;
                        foreach (var man in m.Men)
                        {
                            if (!man.Alive) { prev.Remove(man); continue; }
                            if (horse)
                            {
                                if (prevBody.TryGetValue(man, out var pbf) && Math.Abs(MoveSim.AngleDiff(pbf, man.BodyFacing)) > 45)
                                { string key = $"{sc.Name} · «{u.Name}» · {now:0.0} с"; rep.BodyJumps[key] = (rep.BodyJumps.TryGetValue(key, out var bj) ? bj : 0) + 1; }
                                prevBody[man] = man.BodyFacing;
                            }
                            bool contact = man.Foe != null || man.DownLeft > 0 || man.InDuel || !double.IsNaN(man.PostX);
                            if (TraceUnit != null && u.Name == TraceUnit && man.Id == TraceMan && prev.TryGetValue(man, out var tp))
                            {
                                double tvx = (man.X - tp.x) / S.SampleSec, tvy = (man.Y - tp.y) / S.SampleSec; var hm = Soldiers.HomeOf(m, man);
                                if (TraceCol && man.Fig != null)
                                {
                                    var s0 = man.Fig; double hh = s0.Hd * Math.PI / 180, fx0 = Math.Sin(hh), fy0 = -Math.Cos(hh);
                                    var col = m.Men.Where(x => x.Alive && x.Fig == s0).OrderBy(x => x.Row).Select(x => $"р{x.Row}:{((x.X - s0.AX) * fx0 + (x.Y - s0.AY) * fy0):+0.0;-0.0}/{JsMath.Hypot(x.LastVx, x.LastVy):0.0}[ф{x.LastFlag} у{x.LastBlocked}]{(x.WasRigid ? "ж" : "")}{((x.LastFlag & 2) != 0 ? "п" : "")}{((x.LastFlag & 8) != 0 ? "с" : "")}{((x.LastFlag & 128) != 0 ? "ж?" : "")}{(x.LastBlocked != 0 ? $"у{x.LastBlocked}" : "")}{(x.Reseat ? "R" : "")}");
                                    Console.WriteLine($"  {now,6:0.0} с колонна: якорь v {JsMath.Hypot(s0.AVx, s0.AVy):0.0}, центроид {((s0.X - s0.AX) * fx0 + (s0.Y - s0.AY) * fy0):+0.0;-0.0}; бойцы (вперёд от якоря / v): {string.Join(" ", col)}");
                                }
                                if (TraceNear > 0 && Math.Abs(now - TraceNear) < 0.11)
                                    foreach (var o in ms.SelectMany(q => q.Men.Where(x => x.Alive && x != man && JsMath.Hypot(x.X - man.X, x.Y - man.Y) < 6).Select(x => (q, x))))
                                    { var oh = Soldiers.HomeOf(o.q, o.x); Console.WriteLine($"      рядом «{o.q.P.U.Name}» №{o.x.Id}: ({o.x.X - man.X:+0.0;-0.0},{o.x.Y - man.Y:+0.0;-0.0}) v {JsMath.Hypot(o.x.LastVx, o.x.LastVy):0.0} курс {o.x.Facing:0}° до места {JsMath.Hypot(oh.x - o.x.X, oh.y - o.x.Y):0.0} ряд {o.x.Row}{(o.x.WasRigid ? " ж" : "")} ф{o.x.LastFlag}"); }
                                Console.WriteLine($"  {now,6:0.0} с ({man.X:0.0},{man.Y:0.0}) v {JsMath.Hypot(tvx, tvy):0.0} ход {MoveSim.HeadingOf(tvx, tvy):0}° курс {man.Facing:0}° колонна {man.Fig?.Hd:0}° якорь v {JsMath.Hypot(man.Fig?.AVx ?? 0, man.Fig?.AVy ?? 0):0.0} до места {JsMath.Hypot(hm.x - man.X, hm.y - man.Y):0.0} ряд {man.Row}{(man.WasRigid ? " жёсткий" : "")}{(man.Reseat ? " пересадка" : "")}{(man.Fig != null && man.Fig.Wrap ? " охват" : "")}{(m.Held ? " упёрся" : "")}{(double.IsNaN(man.ViaX) ? "" : " в обход")} отряд v {m.Vs:0.0} курс {m.P.Facing:0}° рамка ({m.P.X:0.0},{m.P.Y:0.0}) колонн {m.Cols}{(m.InMelee ? " в бою" : "")}{(m.Order != null ? " " + m.Order.Kind : "")}{(m.Done ? " дошёл" : "")}{(m.OnSpot ? " на месте" : "")}{(man.Fig != null && man.Fig.Moving ? "" : " колонна стоит")}");
                            }
                            if (prev.TryGetValue(man, out var p) && !p.contact && !contact)
                            {
                                double dt = now - p.t; if (dt <= 1e-9) continue;
                                double vx = (man.X - p.x) / dt, vy = (man.Y - p.y) / dt, v = JsMath.Hypot(vx, vy);
                                rep.Samples++;
                                string who = $"{now:0.0} с «{u.Name}» №{man.Id}{(man.WasRigid ? " (жёсткий)" : "")}{(man.Reseat ? " (пересадка)" : "")}{(m.Held ? " (упёрся)" : "")}";
                                if (v > vmax) Add(sc.Name, "скорость", v, $"{who}: {v:0.0} м/с при наибольшей {top:0.0}", u.Name, now, top);
                                if (horse && v > 0.5)
                                {
                                    double h = man.Facing * Math.PI / 180, fx = Math.Sin(h), fy = -Math.Cos(h);   // курс тела, что рисуется (Г94)
                                    double along = vx * fx + vy * fy, side = Math.Abs(-vx * fy + vy * fx);
                                    if (-along > S.HorseBackMps) Add(sc.Name, "конь задом", -along, $"{who}: назад {-along:0.0} м/с", u.Name, now, S.HorseBackMps);
                                    if (side > S.HorseSideMps && -along <= S.HorseBackMps)
                                    {
                                        // разбор причины: что было с конём на этом шаге
                                        var fg = man.Fig; string why = (fg != null && fg.Wrap ? "охват" : fg != null && fg.Returning ? "из охвата" : fg != null && fg.Fighting ? "колонна бьётся" : m.InMelee ? "отряд в схватке" : "вне схватки")
                                            + (man.Foe != null ? ", свой противник" : "") + ((man.LastFlag & 16) != 0 ? ", натиск" : "")
                                            + (man.LastPush == 2 ? ", толкнул чужой" : man.LastPush == 1 ? (man.LastPushBy == 1 ? ", толкнул сосед по колонне" : man.LastPushBy == 2 ? ", толкнула другая колонна в охвате" : ", толкнула колонна в строю") : ", без толчка") + (man.WasRigid ? ", жёсткий" : "");
                                        rep.SideWhy[why] = (rep.SideWhy.TryGetValue(why, out var sw) ? sw : 0) + 1;
                                    }
                                    else if (side > S.HorseSideMps) { }
                                    if (-along > S.HorseBackMps) { } else if (side > S.HorseSideMps) Add(sc.Name, "конь вбок", side, $"{who}: вбок {side:0.0} м/с (курс {man.Facing:0}°, ход {MoveSim.HeadingOf(vx, vy):0}°)", u.Name, now, S.HorseSideMps);
                                }
                                double dh = Math.Abs(MoveSim.AngleDiff(p.head, man.Facing)) / dt;
                                if (dh > turnMax && (v > 0.5 || p.vx * p.vx + p.vy * p.vy > 0.25)) Add(sc.Name, "курс", dh, $"{who}: поворот {dh:0}°/с", u.Name, now, turnMax);
                                double dv = Math.Abs(v - JsMath.Hypot(p.vx, p.vy)) / dt;
                                if (dv > acc)
                                {
                                    var fg = man.Fig; double v0 = JsMath.Hypot(p.vx, p.vy);
                                    string why = (u.Type == "cavalry" ? "конь" : "пеший") + ", " + (v > v0 ? "разгон" : "торможение") + ", "
                                        + (m.Fleeing ? "бежит" : fg != null && fg.Wrap ? "охват" : fg != null && fg.Fighting ? "колонна бьётся" : m.InMelee ? "отряд в схватке" : "вне схватки")
                                        + (man.Foe != null ? ", свой противник" : "") + ((man.LastFlag & 16) != 0 ? ", натиск" : "") + (man.Reseat ? ", пересадка" : "") + (!double.IsNaN(man.StT0) && now < man.StT2 + 0.3 ? ", удар" : "")
                                        + (man.LastPush == 2 ? ", толкнул чужой" : man.LastPush == 1 ? ", толкнул свой" : "") + (man.DownLeft > 0 ? ", сбит" : "");
                                    rep.AccWhy[why] = (rep.AccWhy.TryGetValue(why, out var aw) ? aw : 0) + 1;
                                    var ak = (u.Name, (int)(now / 15)); rep.AccByUnit.TryGetValue(ak, out var av);
                                    rep.AccByUnit[ak] = (av.n + 1, $"{(m.Order == null ? "нет приказа" : m.Order.Kind.ToString())}{(m.InMelee ? ", в схватке" : "")}{(m.Fleeing ? ", бежит" : "")}, колонн {m.Cols}/{m.NominalCols}");
                                }
                                if (dv > acc) Add(sc.Name, "разгон", dv, $"{who}: {JsMath.Hypot(p.vx, p.vy):0.0} → {v:0.0} м/с за {dt:0.0} с (предел {acc:0.0} м/с²)", u.Name, now, acc);
                                prev[man] = (man.X, man.Y, vx, vy, man.Facing, now, contact);
                            }
                            else prev[man] = (man.X, man.Y, 0, 0, man.Facing, now, contact);
                        }
                    }
                };
                if (sc.Battle != null) sc.Battle.Turn(rec); else MoveSim.Turn(ms, sc.Geo, R, rec);
                clock += R.Move.TurnSec;
                if (TraceUnit != null)
                    foreach (var m in ms)
                    {
                        var fars = m.Men.Where(x => x.Alive).Select(x => { var h = Soldiers.HomeOf(m, x); return JsMath.Hypot(h.x - x.X, h.y - x.Y); }).ToList();
                        Console.WriteLine($"  конец хода {turn + 1} «{m.P.U.Name}»: центр ({m.P.X:0},{m.P.Y:0}) курс {m.P.Facing:0}° {(m.Done ? "дошёл" : $"идёт, v {m.Vs:0.0}")}{(m.Note != null ? $" «{m.Note}»" : "")}; до мест: в среднем {(fars.Count > 0 ? fars.Average() : 0):0.0} м, дальше 10 м — {fars.Count(f => f > 10)} из {fars.Count}, самый дальний {(fars.Count > 0 ? fars.Max() : 0):0} м (№{m.Men.Where(x => x.Alive).OrderByDescending(x => { var h = Soldiers.HomeOf(m, x); return JsMath.Hypot(h.x - x.X, h.y - x.Y); }).Select(x => x.Id).FirstOrDefault()}); колонн {m.Cols} из {m.NominalCols}");
                    }
            }
        }
        return rep;
    }

    public static void Write(string root)
    {
        var R = Rules.Base;
        var scenes = new List<object>();
        foreach (var sc in Scenes())
        {
            var ms = sc.Units.Select(u => u.M).ToList();
            if (sc.Battle == null) foreach (var (m, o) in sc.Units) if (o != null) MoveSim.Give(m, o, sc.Geo, R);
            var frames = new List<double?[][]> { Snap(ms) };
            var heads = new List<List<double[]>> { Heads(ms) };   // фигурки, развёрнутые не по строю (охват, Г68)
            // каким отряд был до первого хода — численность, строй, фигурки (в бою они меняются, Г30)
            var start = ms.Select(m => new
            {
                men = m.P.U.Soldiers, front = m.P.Fp.Front, depth = m.P.Fp.Depth,
                figs = m.P.Figs.Select(f => new[] { f.Width, f.Depth, f.Men, f.Rank }).ToList(),
            }).ToList();
            // бой (БД1): численность по кадрам и где упали фигурки — [x, y, номер кадра]
            var soldiers = new List<double[]> { ms.Select(m => Math.Round(m.P.U.Soldiers)).ToArray() };
            var fallen = ms.Select(_ => new List<double[]>()).ToList();
            // павшие поимённо (Г67): [x, y, кадр, отряд, куда смотрел, откуда удар, часть тела 0 голова 1 корпус 2 ноги 3 конь,
            // номер бойца, убит 1 / ранен 0 (Г39, В13)]
            var dead = new List<double[]>();
            var idx = ms.Select((m, i) => (m.P.U.Id, i)).ToDictionary(p => p.Id, p => p.i);
            int seenDead = 0;
            // для анимации (В6, В8): полёты стрел и пары отрядов, что сейчас в рукопашной, — по кадрам [a, b, a, b, …]
            if (sc.Battle != null) sc.Battle.ArrowLog = new List<ArrowTrace>();
            var fights = new List<int[]> { new int[0] };
            var logs = new List<List<string>>();
            var stats = new List<object>();
            // состояние отряда (БД4): плоский список смен [кадр, код, …]; 0 в строю, 1 бежит, 2 ушёл с поля весь,
            // 3 бежит с приказом «сплотить» (ждёт, пока враг дальше 150 м), 4 сплотился
            int State(Mover m) => m.Gone ? 2 : m.Fleeing ? (m.RallyPending ? 3 : 1) : m.Rallied ? 4 : 0;
            var states = ms.Select(m => new List<int> { 0, State(m) }).ToList();
            var menLog = new List<byte[][]> { MenFrame(ms) };   // бойцы (Г75) — раз в MenEvery кадров
            for (int turn = 0; turn < sc.Turns; turn++)
            {
                sc.Before?.Invoke(turn);
                for (int i = 0; i < ms.Count; i++) if (states[i][states[i].Count - 1] != State(ms[i])) { states[i].Add(frames.Count - 1); states[i].Add(State(ms[i])); }
                int k = 0;
                Action<double> rec = t =>
                {
                    if (++k % 4 != 0) return;
                    frames.Add(Snap(ms));
                    heads.Add(Heads(ms));
                    if ((frames.Count - 1) % MenEvery == 0) menLog.Add(MenFrame(ms));
                    for (int i = 0; i < ms.Count; i++) if (states[i][states[i].Count - 1] != State(ms[i])) { states[i].Add(frames.Count - 1); states[i].Add(State(ms[i])); }
                    soldiers.Add(ms.Select(m => Math.Round(m.P.U.Soldiers)).ToArray());
                    if (sc.Battle != null)
                        fights.Add(sc.Battle.Fights.Where(f => !f.Over && f.Touching).SelectMany(f => new[] { idx[f.A.P.U.Id], idx[f.B.P.U.Id] }).ToArray());
                    if (sc.Battle != null)
                        for (; seenDead < sc.Battle.Deaths.Count; seenDead++)
                        {
                            var d = sc.Battle.Deaths[seenDead];
                            int part = d.Part == "head" ? 0 : d.Part == "legs" ? 2 : d.Part == "horse" ? 3 : 1;
                            dead.Add(new[] { Math.Round(d.X, 2), Math.Round(d.Y, 2), frames.Count - 1, idx[d.UnitId], Math.Round(d.Facing), Math.Round(d.Dir), part, d.ManId, d.Killed ? 1 : 0 });
                        }
                    for (int i = 0; i < ms.Count; i++)
                        while (fallen[i].Count < ms[i].Fallen.Count)
                        {
                            var p = ms[i].Fallen[fallen[i].Count];
                            fallen[i].Add(new[] { Math.Round(p.x, 1), Math.Round(p.y, 1), frames.Count - 1 });
                        }
                };
                logs.Add(sc.Battle != null ? sc.Battle.Turn(rec) : MoveSim.Turn(ms, sc.Geo, R, rec));
                stats.Add(ms.Select(m => new { spent = Math.Round(m.Spent, 1), moved = Math.Round(m.Moved, 1), wheel = Math.Round(m.WheelSec, 2), about = Math.Round(m.AboutSec, 2), done = m.Done }).ToList());
            }
            var gm = sc.Geo.Map;
            scenes.Add(new
            {
                name = sc.Name, note = sc.Note, w = sc.Geo.W, h = sc.Geo.H, cols = gm.W, rows = gm.H,
                t = Terrain.EncodeLayer(gm.T), z = Terrain.EncodeLayer(gm.Z),
                dt = 0.2, turnSec = R.Move.TurnSec, turns = sc.Turns,
                units = sc.Units.Select((u, ui) => new
                {
                    id = u.M.P.U.Id, name = u.M.P.U.Name, type = u.M.P.U.Type, men = start[ui].men, tpl = sc.Tpl[u.M],
                    faction = u.M.P.U.FactionId ?? 1,   // цвет стороны на рисунке (В4)
                    norm = BattleMap.UnitSpeed(u.M.P.U, R), front = start[ui].front, depth = start[ui].depth,
                    // фигурка: ширина, глубина, бойцов, ряд квадратиков (0 — передний); шаг бойца в строю — pm × rd
                    figs = start[ui].figs,
                    pm = FormationOf(u.M.P.U, R).PerMan, rd = FormationOf(u.M.P.U, R).RankDepth,
                    order = u.O == null ? null : new[] { u.O.X, u.O.Y, u.O.Facing },
                    route = u.M.Track?.Points.Select(p => new[] { Math.Round(p.x, 1), Math.Round(p.y, 1) }).ToList(),
                    flow = Flow(u.M.Field), note = u.M.Note,
                }).ToList(),
                frames, logs, stats,
                soldiers = sc.Battle != null ? soldiers : null, fallen = sc.Battle != null ? fallen : null, dead = sc.Battle != null ? dead : null,
                heads = sc.Battle != null ? heads : null,
                fights = sc.Battle != null ? fights : null,
                // стрела: [вылет t, x, y, z, vx, vy, vz, конец t, x, y, z, отряд стрелка, чем кончилась (ArrowTrace.End)]
                arrows = sc.Battle?.ArrowLog.Where(a => a.T1 > a.T0).OrderBy(a => a.T0).Select(a => new[]
                {
                    Math.Round(a.T0, 2), Math.Round(a.X0, 1), Math.Round(a.Y0, 1), Math.Round(a.Z0, 1), Math.Round(a.VX, 1), Math.Round(a.VY, 1), Math.Round(a.VZ, 1),
                    Math.Round(a.T1, 2), Math.Round(a.X1, 1), Math.Round(a.Y1, 1), Math.Round(a.Z1, 1), idx[a.UnitId], a.End,
                }).ToList(),
                states = sc.Battle != null ? states : null,
                men = PackMen(menLog),
            });
        }
        var json = JsonSerializer.Serialize(new { scenes, made = DateTime.Now.ToString("dd.MM.yyyy HH:mm") },
            new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var tpl = File.ReadAllText(Path.Combine(root, "core", "Tests", "polygon.html"));
        // бойцы, стрелы и павшие (В5–В9) — отдельный файл рядом с шаблоном; в собранную страницу вставляется целиком
        var men = File.ReadAllText(Path.Combine(root, "core", "Tests", "polygon-men.js"));
        tpl = tpl.Replace("<script src=\"polygon-men.js\"></script>", "<script>\n" + men + "\n</script>");
        var dir = Path.Combine(root, "core", "polygon");
        Directory.CreateDirectory(dir);
        var outp = Path.Combine(dir, "polygon.html");
        File.WriteAllText(outp, tpl.Replace("/*DATA*/null", json.Replace("</", "<\\/")));
        Console.WriteLine($"полигон: {scenes.Count} сцен → {outp} ({new FileInfo(outp).Length / 1024} КБ)");
    }

    static Rules.FormationR FormationOf(Unit u, Rules r) =>
        r.Map.Formation.TryGetValue(u.Type, out var f) ? f : r.Map.Formation["infantry"];

    // Кадр: по отряду [x, y, курс, скорость нормы, тело₀ x, y, тело₁ x, y, …], до 0,1 м. Тела — по постоянному номеру
    // (FigState.Id), а не по месту в строю: места меняются (обмены, потери), а рисовать надо то же тело — иначе фигурка
    // «прыгает» через строй. Выбывшее тело — null
    static double?[][] Snap(List<Mover> ms) => ms.Select(m =>
    {
        var a = new double?[4 + 2 * m.NextFigId];
        a[0] = Math.Round(m.P.X, 1); a[1] = Math.Round(m.P.Y, 1); a[2] = Math.Round(m.P.Facing, 1); a[3] = Math.Round(m.Vs, 2);
        foreach (var s in m.Figs) { a[4 + 2 * s.Id] = Math.Round(s.X, 1); a[5 + 2 * s.Id] = Math.Round(s.Y, 1); }
        return a;
    }).ToArray();

    // Бойцы (Г75) по кадрам: каждый MenEvery-й кадр, по отряду, по номеру бойца 1…n — MenBytes = 7 байт: номер тела
    // (uint16 LE, 65535 — бойца нет: пал, ушёл или ещё не было), смещение от тела в его осях dx (вправо вдоль фронта),
    // dy (назад) — int16 LE по 0,05 м (до ±1600 м: бегущая толпа растягивается), курс бойца минус курс тела — int8 по 2°. Всё подряд (кадр → отряд → боец); каждый кадр, кроме
    // первого, — разница с прошлым побайтно (b − b_прошл) mod 256: стоящие бойцы дают нули, gzip их почти не хранит.
    // Сжато gzip, base64. n — сколько номеров у отряда; курс тела — как у фигурки на рисунке (по строю или из heads)
    const int MenEvery = 2, MenBytes = 7;
    static byte[][] MenFrame(List<Mover> ms) => ms.Select(m =>
    {
        var a = new byte[MenBytes * m.NextManId];
        for (int i = 0; i < m.NextManId; i++) { a[MenBytes * i] = 0xFF; a[MenBytes * i + 1] = 0xFF; }
        foreach (var man in m.Men)
        {
            if (!man.Alive || man.Fig == null || man.Id < 1 || man.Id > m.NextManId) continue;
            var s = man.Fig; double h = Soldiers.FigHeading(m, s), hr = h * Math.PI / 180;
            double wx = man.X - s.X, wy = man.Y - s.Y;
            double lx = wx * Math.Cos(hr) + wy * Math.Sin(hr), ly = -(wx * Math.Sin(hr) - wy * Math.Cos(hr));
            sbyte Q(double v) => (sbyte)Math.Max(-127, Math.Min(127, Math.Round(v)));
            short W(double v) => (short)Math.Max(-32767, Math.Min(32767, Math.Round(v)));
            int o = MenBytes * (man.Id - 1);
            a[o] = (byte)(s.Id & 0xFF); a[o + 1] = (byte)((s.Id >> 8) & 0xFF);
            short qx = W(lx * 20), qy = W(ly * 20);
            a[o + 2] = (byte)(qx & 0xFF); a[o + 3] = (byte)((qx >> 8) & 0xFF); a[o + 4] = (byte)(qy & 0xFF); a[o + 5] = (byte)((qy >> 8) & 0xFF);
            a[o + 6] = (byte)Q(MoveSim.AngleDiff(h, man.Facing) / 2);
        }
        return a;
    }).ToArray();
    static object PackMen(List<byte[][]> men)
    {
        if (men.Count == 0 || men[0].Length == 0) return null;
        int units = men[0].Length;
        var n = Enumerable.Range(0, units).Select(u => men.Max(f => f[u].Length / MenBytes)).ToArray();
        if (n.All(v => v == 0)) return null;
        using var raw = new MemoryStream();
        var prev = Enumerable.Range(0, units).Select(u => new byte[MenBytes * n[u]]).ToArray();
        using (var gz = new System.IO.Compression.GZipStream(raw, System.IO.Compression.CompressionLevel.Optimal, true))
            for (int fi = 0; fi < men.Count; fi++)
                for (int u = 0; u < units; u++)
                {
                    var cur = new byte[MenBytes * n[u]];
                    Array.Copy(men[fi][u], cur, men[fi][u].Length);
                    for (int i = men[fi][u].Length / MenBytes; i < n[u]; i++) { cur[MenBytes * i] = 0xFF; cur[MenBytes * i + 1] = 0xFF; }
                    var outb = new byte[cur.Length];
                    for (int b = 0; b < cur.Length; b++) outb[b] = fi == 0 ? cur[b] : (byte)(cur[b] - prev[u][b]);
                    gz.Write(outb, 0, outb.Length);
                    prev[u] = cur;
                }
        return new { every = MenEvery, bytes = MenBytes, n, frames = men.Count, delta = true, z = Convert.ToBase64String(raw.ToArray()) };
    }

    // Курсы фигурок, развёрнутых не по строю (охват, Г68; бегство своим курсом, Г70): [отряд, номер тела, курс°] —
    // ось тела, повёрнутая в ту сторону, куда фигурка смотрит (к врагу в охвате, своим курсом в бегстве, по строю — когда возвращается)
    static List<double[]> Heads(List<Mover> ms)
    {
        var list = new List<double[]>();
        for (int i = 0; i < ms.Count; i++)
            for (int k = 0; k < ms[i].Figs.Count; k++)
            {
                var s = ms[i].Figs[k];
                if (!s.Turned) continue;
                double want = s.Wrap ? s.WH : ms[i].Fleeing && !double.IsNaN(s.FleeH) ? s.FleeH : ms[i].P.Facing, a = s.Axis;
                if (Math.Abs(MoveSim.AngleDiff(a, want)) > 90) a += 180;
                list.Add(new[] { i, s.Id, Math.Round(MoveSim.Norm(a), 1) });
            }
        return list;
    }

    // Карта направлений строкой: на клетку — номер соседа 0…7 (как в FlowField), «T» — цель, «.» — не дойти
    static string Flow(FlowField f)
    {
        if (f == null) return null;
        var sb = new System.Text.StringBuilder(f.W * f.H);
        for (int i = 0; i < f.W * f.H; i++)
        {
            if (i == f.Target) { sb.Append('T'); continue; }
            int j = f.Next(i);
            if (j < 0) { sb.Append('.'); continue; }
            int dx = j % f.W - i % f.W, dy = j / f.W - i / f.W;
            sb.Append((char)('0' + (dy + 1) * 3 + (dx + 1) - ((dy + 1) * 3 + (dx + 1) > 4 ? 1 : 0)));
        }
        return sb.ToString();
    }
}
