// ═══════════ Rules.cs — наборы правил (копия rules.js) ═══════════
// Каждое число формулы — здесь, а не в самой формуле (правило 6 в CLAUDE.md).
// Набор 1 («base») заморожен: он обязан отыграть эталон v29 строка в строку, как и трекер.
// Меняешь число в rules.js — меняешь его здесь, в том же коммите (правило 7).
using System.Collections.Generic;

namespace BattleCore
{
    public sealed class Rules
    {
        public string Id = "base";
        public string Name = "Набор 1 — наши формулы";

        public sealed class ActionsR { public double EliteDisc = 80; }
        public sealed class ModeDivR { public double MeleeForm = 50, RangedForm = 50, MeleeRough = 25, RangedRough = 25; }
        public sealed class CavalryR { public double ChargeMult = 1.5, NoChargeMult = 0.7; }
        public sealed class DefenseR
        {
            public double MeleeEqDiv = 20, MeleeDiscDiv = 10, RangedEqDiv = 10, MinDivisor = 1, RearEqMult = 0.5;
        }
        public sealed class LethalityR { public double Base = 10, Die = 60, ExpDiv = 20; }
        public sealed class MoraleLossR { public double PerCasualties = 15, Cap = 50, CrushingFrac = 0.5, CrushingLoss = 150; }
        public sealed class MoraleR
        {
            public double Max = 150, CheckAt = 40, CheckMult = 2, WaverFrom = 20, WaverTo = 40, ShakenBelow = 20;
        }
        public sealed class BreakdownR
        {
            public double DelayTurns = 3, DiscPenalty = 20, PassiveDiscLoss = 10;
            // [дисциплина от, ходов отсрочки]
            public double[][] Grace = { new double[] { 80, 3 }, new double[] { 70, 2 }, new double[] { 60, 1 } };
        }
        public sealed class FleeR { public double StandFastDisc = 60; }
        public sealed class FatigueR { public double Step = 10, Max = 100, Threshold = 4, EliteThreshold = 8, EliteDisc = 90; }
        public sealed class SectorsR { public double FrontMax = 45, RearMin = 135; }

        public ActionsR Actions = new ActionsR();
        public double RollFloorPerDisc = 5;
        public ModeDivR ModeDiv = new ModeDivR();
        public double ArcherMeleeMult = 0.5;
        public CavalryR Cavalry = new CavalryR();
        public double PikeCounterMult = 3;
        public DefenseR Defense = new DefenseR();
        public LethalityR Lethality = new LethalityR();
        public MoraleLossR MoraleLoss = new MoraleLossR();
        public MoraleR Morale = new MoraleR();
        public BreakdownR Breakdown = new BreakdownR();
        public FleeR Flee = new FleeR();
        public FatigueR Fatigue = new FatigueR();
        // Алекс 14.10.2026: усталость в поле (черновик до ГМа, поверх стола) — отдых снимает RestPerTurn за ход без боя; на пределе —
        // проверка на побег в конце хода (за столом бой редко длится 10 ходов, в игре — десятки: при 100 урон стола ×0, рубка вечная)
        public sealed class FieldFatigueR { public double RestPerTurn = 20; public bool ExhaustedFleeCheck = true; }
        public FieldFatigueR FieldFatigue = new FieldFatigueR();
        public SectorsR Sectors = new SectorsR();

        // ── Карта в метрах (черновик 6а) — пока перенесены строй и высота; остальное — вместе с battlemap.js ──
        public sealed class FormationR
        {
            public double PerMan, Ranks, RankDepth;
            public FormationR(double perMan, double ranks, double rankDepth) { PerMan = perMan; Ranks = ranks; RankDepth = rankDepth; }
        }
        public sealed class HeightR { public double DownhillMelee = 1.2, UphillMelee = 0.9, RangePerLevel = 0.1, ClimbCost = 1.5; }
        // Местность (К24): режим боя под целью ("form" / "rough"); движение ×[пехота, конница], null — непроходимо;
        // укрытие от стрел, % от итогового урона; усталость ×; натиск невозможен; Sight — сколько метров этой
        // местности пропускает взгляд (null — не мешает вовсе)
        public sealed class TerrainR
        {
            public string Mode;
            public double[] Move;
            public double Cover, Fatigue;
            public bool NoCharge;
            public double? Sight;
            public TerrainR(string mode, double[] move, double cover = 0, double fatigue = 0, bool noCharge = false, double? sight = null)
            { Mode = mode; Move = move; Cover = cover; Fatigue = fatigue; NoCharge = noCharge; Sight = sight; }
        }
        public sealed class SpeedR { public double Infantry = 100, Archer = 100, Pike = 80, Cavalry = 250, HorseArcher = 300; }
        public sealed class RangeR { public double Archer = 200, HorseArcher = 150, Other = 150; }
        public sealed class PanicR { public double Radius = 150, MoraleLoss = 100; }
        public sealed class MapR
        {
            public bool Draft = true;
            // строй (К21): метров по фронту на бойца, шеренг, метров на шеренгу вглубь
            public System.Collections.Generic.Dictionary<string, FormationR> Formation = new System.Collections.Generic.Dictionary<string, FormationR>
            {
                ["infantry"] = new FormationR(1, 8, 1),     // 1000 → 125 × 8 м
                ["pike"] = new FormationR(1, 10, 1),        // 1000 → 100 × 10 м
                ["archer"] = new FormationR(1, 5, 1),       // 1000 → 200 × 5 м
                ["cavalry"] = new FormationR(1.5, 5, 3),    // 1000 → 300 × 15 м
            };
            static double[] M(double inf, double cav) => new[] { inf, cav };
            public Dictionary<string, TerrainR> Terrain = new Dictionary<string, TerrainR>
            {
                ["field"] = new TerrainR("form", M(1, 1)),
                ["road"] = new TerrainR("form", M(0.7, 0.7)),
                ["sand"] = new TerrainR("form", M(1.5, 2), fatigue: 2),
                ["snow"] = new TerrainR("form", M(1.5, 1.5), fatigue: 1.5),
                ["shrub"] = new TerrainR("rough", M(1.5, 2), cover: 15),
                ["forest"] = new TerrainR("rough", M(2, 3), cover: 30, noCharge: true, sight: 100),
                ["water"] = new TerrainR("rough", null),
                ["ford"] = new TerrainR("rough", M(2, 2), noCharge: true),
                ["bridge"] = new TerrainR("form", M(1, 1)),
                ["swamp"] = new TerrainR("rough", M(3, 4), noCharge: true),
                ["rocks"] = new TerrainR("rough", null, sight: 0),
                ["wall"] = new TerrainR("rough", null, cover: 50, sight: 0),
                ["gate"] = new TerrainR("rough", null, cover: 50, sight: 0),
                ["tower"] = new TerrainR("rough", null, cover: 50, sight: 0),
                ["palisade"] = new TerrainR("rough", null, cover: 30),   // Г127 (отзыв Алекса 13.10.2026): непроходим, как стена — только ворота или пролом (было ход ×3/×4: входили сквозь и застревали)
                ["moat"] = new TerrainR("rough", M(3, 4)),
                ["trench"] = new TerrainR("rough", M(3, 4), cover: 30),
                ["building"] = new TerrainR("rough", null, cover: 50, sight: 0),
                ["pavement"] = new TerrainR("form", M(1, 1)),
                ["breach"] = new TerrainR("rough", M(3, 4)),
            };
            public HeightR Height = new HeightR();
            public SpeedR Speed = new SpeedR();     // движение за ход, м (К22)
            public RangeR Range = new RangeR();     // дальность стрельбы, м (К23)
            public double MeleeGap = 5;             // «вплотную» — края строя ближе одной клетки (К23)
            public double ChargeRunUp = 50;         // натиску нужен разбег по чистой местности (К29)
            public PanicR Panic = new PanicR();     // каскадная паника (К11, К25)
        }
        public MapR Map = new MapR();

        // ── Баллистика игры (Г33, Г37–Г41) — ЧЕРНОВИК, только для игры; трекер стрелы не считает ──
        // Лук: сила натяжения (Н) × длина натяжения (м) / 2 × КПД = энергия стрелы → скорость.
        // Ошибки — стандартные отклонения угла возвышения, направления (градусы) и силы выстрела (доля).
        // VolleyK — сколько стрел выпускает отряд на единицу урона формулы стола; подобран калибровкой
        // на опорной стычке (Г37: поле, 100 м, пехота в строю) — см. shared/calibration/ranged.md.
        public sealed class BowR
        {
            public string Name;
            public double DrawN, DrawM, ArrowKg, ArrowDiamM, Efficiency, Cd, SigmaElevDeg, SigmaAzDeg, SigmaSpeed, VolleyK;
            public BowR(string name, double drawN, double drawM, double arrowKg, double diamM, double eff, double cd,
                        double sElev, double sAz, double sSpeed, double volleyK)
            {
                Name = name; DrawN = drawN; DrawM = drawM; ArrowKg = arrowKg; ArrowDiamM = diamM; Efficiency = eff; Cd = cd;
                SigmaElevDeg = sElev; SigmaAzDeg = sAz; SigmaSpeed = sSpeed; VolleyK = volleyK;
            }
        }
        public sealed class RangedR
        {
            public double Gravity = 9.81, AirDensity = 1.225, Dt = 0.02;
            public double PartNorm = 0.763;   // нормировка PartLethality: на опорной стычке (лучники → пехота, 100 м) в среднем ×1 (Г39)
            public double LaunchHeight = 1.5, AimHeight = 1.1;         // стреляют с плеча, целятся в грудь (1,1 м)
            public double TargetSideM = 20;                            // стрелок бьёт по врагам перед собой: до 20 м вбок
            // Г75: живой строй ловит больше стрел, чем ровная сетка калибровки (ряды не стоят затылок в затылок — сквозных
            // коридоров нет): в бою стрел столько × это. Подгонка под стол на опорной стычке (Г33, Г37) — черновик ГМу
            public double LiveRanksK = 0.88;   // 100 боёв: без поправки +18% к столу, с ней +4,5%
            // сила выстрела, если на полной дуга не проходит над своими: ослабленный — круче (как у Iron Kings), потом навес
            public double[] SpeedSteps = { 1, 0.9, 0.8, 0.72, 0.66, 0.52, 0.40, 0.30 };
            // тело: пеший — цилиндр 0,5 м × 1,75 м; конный — конь (коробка) и всадник над ним
            public double BodyRadius = 0.25, BodyHeight = 1.75, HeadFrom = 1.45, TorsoFrom = 0.95;
            public double HorseLength = 2.2, HorseWidth = 0.7, HorseHeight = 1.6, RiderTop = 2.5, RiderHeadFrom = 2.2;
            // Г39: часть тела сдвигает долю убитых; нормируется так, чтобы на опорной стычке в среднем было ×1
            public Dictionary<string, double> PartLethality = new Dictionary<string, double>
            {
                ["head"] = 2, ["torso"] = 1, ["legs"] = 0.5, ["horse"] = 0.5,
            };
            public double MetersPerLevel = 5;                          // Г41: по умолчанию; у карты — своё
            public double CanopyHeight = 12, TreeBlockPerM = 0.02;     // лес: кроны 12 м, шанс удара о ветку на метр пути под кроной
            // Г103 (Алекс 09.10.2026: «чтобы стрелы с неким шансом не перелетали» постройки): постройка — сплошное тело своей высоты
            // над землёй клетки; стрела ниже верха втыкается в неё (End 5). «Шанс» даёт траектория: навесная перелетает, настильная
            // бьёт в стену. Окоп/вал — бруствер ParapetHeightM по краю клетки: стрела, входящая в клетку сбоку ниже него, бьёт в вал,
            // сверху и из соседнего окопа — свободно. Числа — черновик рисунка В19 (вместо черновика Г41) до ГМа; нет в списке — не держит
            public Dictionary<string, double> BuildingHeightM = new Dictionary<string, double>
            {
                ["wall"] = 9, ["tower"] = 11, ["gate"] = 9, ["palisade"] = 4, ["building"] = 6,
            };
            public double ParapetHeightM = 1.5;
            public Dictionary<string, BowR> Bows = new Dictionary<string, BowR>
            {
                // VolleyK подобран на опорной стычке шаблона: лучники / лучники ополчения / арбалетчики → пехота, 100 м, поле
                ["longbow"] = new BowR("Боевой лук", 450, 0.72, 0.070, 0.009, 0.70, 2.0, 1.0, 0.8, 0.03, 2.86),
                ["shortbow"] = new BowR("Простой лук", 280, 0.65, 0.050, 0.008, 0.65, 2.0, 1.6, 1.3, 0.05, 3.91),
                ["crossbow"] = new BowR("Арбалет", 2500, 0.15, 0.080, 0.012, 0.50, 1.2, 0.6, 0.6, 0.02, 2.00),
                ["horsebow"] = new BowR("Конный лук", 350, 0.70, 0.060, 0.008, 0.75, 2.0, 1.4, 1.2, 0.04, 2.86),   // как боевой — своего опорного шаблона пока нет
            };
        }
        public RangedR Ranged = new RangedR();

        // ── Движение фигурками (Г31, Г52–Г54) — ЧЕРНОВИК, только для игры; в трекере фигурок нет ──
        // Норма хода — Map.Speed (как за столом), местность — Map.Terrain. Здесь — как строй её проходит.
        // Г126 (Алекс 13.10.2026, Г135 шаг 0): реальные скорости. Ход стола — TurnSec = 60 с боя (было 15); нормы стола (К22) не меняются,
        // отряд идёт свою норму за ход ровно — рыцари 250 м / 60 с ≈ 4,2 м/с (рысь), пехота 100 м ≈ 1,7 м/с (шаг). Аллюры, м/с — ЧЕРНОВИК до ГМа:
        // конь — шаг, рысь, кентер, галоп; пеший — походный шаг, скорый, бег. Кентер и бег — запас бойца, чтобы догнать своё место в строю
        // (отряд быстрее нормы не идёт); галоп — только последний разбег натиска: ближе GallopRunM к цели, разгон до галопа за GallopAccelSec.
        // Мерило гладкости (Г118) берёт пределы скорости отсюда (MoveSim.BodyTop)
        public sealed class GaitR
        {
            public double HorseWalk = 1.7, HorseTrot = 4, HorseCanter = 6, HorseGallop = 12;
            public double FootMarch = 1.4, FootQuick = 2, FootRun = 4;
            public bool ChargeGallop = true; public double GallopRunM = 60, GallopAccelSec = 3;
            public double FootAccel = 4, HorseAccel = 3;   // разгон и тормоз бойца и колонны, м/с² (человек с места ~4, конь ~3) — не медленнее разгона отряда; отсюда и предел разгона у мерила
        }
        public GaitR Gait = new GaitR();
        public sealed class MoveR
        {
            public double TurnSec = 60, Dt = 0.05;
            public double NarrowTolShare = 0;   // Г144 (проба): сужение меньше этой доли фронта строй не перестраивает (0 — как было)
            public double FigTurnEndMps = 0;   // Г144 (проба): колонна в охвате поворачивается так, чтобы её крайний боец шёл вбок не быстрее этого (0 — FigTurnDegPerSec, как было)
            public bool BrakeAll = true;   // Г144: рамка всегда тормозит не слабее своих бойцов (три зерна учебного поля: нарушений 723 → 621 тыс., коней вплотную 805 → 360 тыс.; только перед поворотом — хуже, 1 043 тыс.)
            public double KeepSpeedDeg = 90;   // Г144: новый приказ уводит в сторону не круче — рамка тормозит, а не встаёт разом (0 — как было до 29.11.2026)
            public double FrameBlendK = 0.35;   // Г144: рамка, унесённая с линии пути поворотом вокруг фланга, возвращается на неё плавно — не быстрее этой доли пройденного
            // Г53: разгон и торможение, с — от места до полной скорости и обратно
            public double AccelInfantry = 1, AccelArcher = 1, AccelPike = 1.5, AccelCavalry = 3, AccelHorseArcher = 2;
            // Г52: поворот колесом — фланги идут во столько раз быстрее марша; кругом — каждый на месте
            // Г111 п.3 (Алекс 10.10.2026: «повороты строем, как на учении»): фланг не быстрее WheelK марша (было 3), не быстрее
            // WheelMaxDegPerSec (было 180; конница — WheelMaxDegPerSecHorse); цель сбоку — заход вокруг ближнего фланга (WheelPivotFlank:
            // ближний фланг стоит, дальний идёт дугой), сзади — разворот кругом через центр (AboutFaceDeg). Числа — черновик до ГМа
            public double WheelK = 1, WheelMaxDegPerSec = 45, WheelMaxDegPerSecHorse = 30; public bool WheelPivotFlank = true;   // Г118: фланг не быстрее марша (было 2 — тела бежали вдвое быстрее своей наибольшей)
            // Г138 (Алекс 30.11.2026: «быстрый поворот вне боя»): видимый враг ближе HurryWheelNearM (край до края), отряд не в схватке — поворот
            // не «как на учении», а «к бою»: вокруг середины строя, фланги бегом. Линия в 125 м: 0,76 → 2,75 °/с. Числа — черновик до ГМа
            public bool HurryWheel = true; public double HurryWheelNearM = 150, HurryWheelFootMps = 3, HurryWheelHorseMps = 5;
            public double AboutFaceDeg = 135, AboutFaceSec = 1;
            public double MarchAlignDeg = 20;     // курс разошёлся с путём сильнее — стоп и поворот колесом
            // Г54: цель ближе этой доли нормы — без поворота: боком и назад — на доле скорости
            public double CloseShare = 1.0 / 3, SideSpeed = 0.5, ForwardConeDeg = 45;
            // Фигурка догоняет своё место в строю: быстрее марша, резвее отряда, отставание выбирает за SlotTau с
            public double FigureCatchUp = 1.05, FigureAccelK = 1, SlotTau = 1.0;   // Г118: якорь колонны разгоняется как отряд (FigureAccelK 2 → 1: тела отставали на старте на 15–30 м и толпились); догон колонны — не быстрее наибольшей +5 % (было 1,3; мерило даёт +10 %); подтяжка якоря к месту мягче (SlotTau 0,5 → 1: якорь метался 1…22 м/с на изломе пути)
            public double TurnSlowK = 1.0, TurnMinShare = 0.3;   // Г118: доворот на марше — центр не быстрее нормы × TurnSlowK − ω × полфронта (внешний фланг не быстрее нормы), но не медленнее TurnMinShare нормы
            // Шаг 2 — тела (Г56–Г58): фигурка — капсула размером с квадратик; перекрытие меньше BodyTol не считается
            public double BodyTol = 0.05, LookAheadSec = 0.6, YieldMargin = 0.5;
            // Г111 п.2 (Алекс 10.10.2026: «конница заезжает в чужой строй»): враги твёрдые — у касания с врагом ход к нему гасится разом,
            // а перекрытие с врагом разводится целиком, не по кэпу PushMaxMps (кэп 0,45 м за шаг почти равен шагу коня — конь полз в строй);
            // натиск (Г90) — по-прежнему вламывается. HorseBodyOwnCourse — капсула коня по его курсу, не по колонне (пока выключено:
            // разворот длинных тел в строю раскидывает соседей — Г94 кони пятятся, охват рыцарей хуже)
            public bool EnemySolid = true, HorseBodyOwnCourse = false, HorseBodyOwnCourseInMelee = true;
            // Алекс 13.10.2026 (скрин: в рубке кони стоят друг в друге): HorseBodyOwnCourseInMelee включено — только в схватке с конницей (замер — SPEC)
            // (с пехотой — по колонне, как было: иначе натиск не вламывается в строй и охват рыцарей слабее, Г68, Г90). В схватке конь разворачивается
            // к врагу, а капсула оставалась вдоль колонны: нарисованные кони налезали. Замер по полигону: кони вплотную в схватке
            // 30 114 → 23 682, вне схватки 463 723 → 433 227; нарушений мерила Г118 741 650 → 759 939 (+2,5 %)
            // Г111 п.2 (меняет Г56–Г57, как у Iron Kings): свои мягкие — идущий отряд проходит сквозь стоящий свой: бойцы просачиваются
            // (на PassThroughSpeed), строй стоящего прогибается (его бойцы уступают целиком) и возвращается на места; оба отряда
            // в беспорядке, пока идёт проход и DisorderSec после — удар по ним опаснее в DisorderDmgK (черновик ГМу). Два идущих
            // навстречу — по-прежнему очередь (Г57)
            public bool FriendSoft = true; public double DisorderSec = 2, DisorderDmgK = 1.25;   // …InMelee — то же только в схватке; тоже выключено (охват рыцарей −7 %, кони пятятся, рывки +15 %). Рисунок берёт Man.BodyFacing — курс капсулы
            public double EnemyLookAheadSec = 0.1;     // врагу уступают в последний миг: врезаются с разгона и упираются (Г58, Г29)
            public double PassThroughSpeed = 0.5;      // Г56: стрелки и свои сквозь друг друга
            public double TieSec = 0.5;                // Г57: «одновременно» — разница прихода меньше этого
            public double RightsForgetSec = 2;         // очередь забывается, если отряды разошлись
            // упёрлась доля HeldShare фигурок — центр строя встаёт; трогается, когда упираются меньше HeldKeepShare
            // (не меньше 2 фигурок) HoldSec подряд — иначе строй дёргается: тронулся, упёрся, тронулся
            public double HeldShare = 0.05, HeldKeepShare = 0.02, HoldSec = 0.5;
            public double ReassignEverySec = 1, ReassignGain = 0.1;   // м: обмен местами, только если в сумме ближе
            // Шаг 3 — узости и обход (Г59–Г61)
            public double SmallObstacleM = 20;      // непроходимое пятно не больше этого — мелкое: фигурки огибают, строй не обходит
            public double ClearancePenalty = 2;     // путь ближе полфронта к крупному препятствию — до ×(1 + это) дороже (только выбор пути)
            public double NarrowMarginM = 1;        // зазор строя до края прохода с каждой стороны
            public double NarrowSlack = 0.1;        // проход уже строя меньше чем на эту долю — не сужается: крайние прижмутся
            public double NarrowAheadM = 60;        // колонна должна сложиться за столько до узости (Г118: якорь не быстрее нормы +5 % — складываться дольше; было 30)
            // Г120: разворот к бою — атакующий за DeployM до строя врага (с фронта или с тыла) выходит в точку перед ним на оси его центра, лицом
            // к нему, разворачивается в линию во всю ширину (узость позади — расширяется сразу) и идёт в сшибку всем фронтом; ближе DeployMinM
            // при приказе — сразу в атаку; с фланга (сбоку от его строя) — как есть, колонна остаётся колонной. Числа — черновик до ГМа
            public double DeployM = 80, DeployMinM = 30; public bool DeployWide = true;
            public double NoNarrowFoeM = 0, NoNarrowMinShare = 0.5;   // проба (выключена): враг ближе — строй не сужается вовсе
            public bool NarrowToFoe = false; public double NarrowToFoePadM = 0;   // проба (выключена): проход меряется только до ближайшего врага на пути
            public double NoNarrowChargeM = 120;   // на разбеге в натиск, цель ближе (край до края) — строй не сужается
            public bool NoReformInMelee = true, NoWidenNearFoe = true; public double NoWidenFoeM = 200;   // враг ближе (край до края) — колонна не разворачивается; подбор на учебном поле, три зерна: 60, 120, 200 м — пар «кони вплотную» поровну, нарушений меньше всего при 200   // Г138: в схватке число колонн не меняется (кроме убыли от потерь)
            public bool NarrowStopAtFoe = false;   // Г138 (проба, выключено): в атаке проход меряется не дальше линии врага. Сжатие перед ударом убирает, но на учебном поле пар «кони вплотную» 256 → 286 тыс., нарушений 645 → 851 тыс. — см. SPEC
            public double DeployViaMinM = 30, DeployViaMaxDeg = 45;   // Г138: точка разворота ближе этого к атакующему или дальше этого в сторону от прямой на цель — не нужна (0 — как было)
            // Г123: перестроение в узость и обратно — места колонн едут к новым не быстрее SlotMorphK хода отряда (не медленнее SlotMorphMin
            // м/с), упреждение узости растёт на этот путь: строй готовится с подхода, соседи сходятся по косой, за проходом расходятся постепенно
            public double SlotMorphK = 0.35, SlotMorphMin = 1.5; public bool SlotMorphHorse = false;
            // Г123: постройка внутри фронта — строй расступается половинами (SplitAround): у стены с SplitMarginM, не шире 2 × SplitMaxM
            public double SlotMorphAccK = 0;   // Г123: место разгоняется к новому и тормозит у него не резче этой доли разгона отряда (0 — разом). 13.10.2026: 0,5 вернул грубые рывки коней вбок в сшибке (учебное поле под ИИ, 4 зерна: 347 → 843) — выключено
            public bool TrailColumns = false;   // Алекс 13.10.2026: суженный строй на ходу — колонна по следу головы, а не жёсткая рамка (поворачивалась доской, голова въезжала в берег)
            public bool NarrowLeadHorse = false;   // Алекс 13.10.2026 («врезаются в берег, потом поворачивают»): конница решает сужаться за путь, нужный, чтобы съехаться (как пехота, Г123), места — разом
            public bool SplitAround = true; public double SplitMarginM = 1.5, SplitMaxM = 20;
            // Г123 (Г135, шаг 0): обход — согласованными дугами: место отходит в сторону по своему положению вдоль пути (шеренга за
            // шеренгой, след в след), а не вся половина строя разом; дуга — SplitRampK × сдвиг / SlotMorphK метров до постройки и столько же за ней;
            // постройки ближе SplitJoinM друг за другом — одна; постройки на пути ищутся заново раз в SplitRescan вызовов
            public bool SplitArcs = true; public double SplitRampK = 1.5, SplitJoinM = 10; public int SplitRescan = 200;
            // Г111 п.5: ширина прохода — по всему фронту, центрированному на оси пути: 2 × меньшее плечо (NarrowCentered; было l + r — строй
            // у берега «умещался», но половина его лезла в воду); стенки прохода — и медленная местность (брод, лес) дороже оси в CorridorSlowK раз
            public bool NarrowCentered = false; public double CorridorSlowK = 0; public bool ViaToHome = true;   // ViaToHome — обходящий боец идёт к своему месту (поиск в окне), не к цели отряда
            public double NarrowCheckSec = 0.5;
            public double RegroupLagM = 3, RegroupShare = 0.2, RegroupSpeed = 0.5;   // Г60: перестраиваются — вдвое медленнее
            public double FrameWaitM = 8, StuckMps = 0.5; public bool KeepTogether = false;   // Г123: колонны отстали по ходу (хоть и идут) — рамка вдвое медленнее
            public bool MoatImpassable = true;   // Г105 (Алекс 10.10.2026: «солдаты спокойно заходят на ров»): в бою ров непроходим, как вода (стол даёт ему цену — вопрос ГМу)
            public bool PalisadeImpassable = true;   // Г105: и частокол в бою — стена (стол: цена 3; перелезть — приступ, И5)
            // Г101 (Алекс 09.10.2026, «стоит добавить возможность выбора построения»): глубина строя — на выбор игрока, не глубже RanksMax
            // шеренг; наборы для кнопок — RanksPresets (доли от глубины стола: цепь ½, линия 1, глубокий строй 2, колонна 4)
            public int RanksMax = 50; public double[] RanksPresets = { 0.5, 1, 2, 4 };
            // Г106 (Г34, Алекс 10.10.2026 через чат облика: строи сейчас): разомкнутые ряды — шаг ×OpenK, глубина шеренги ×OpenDepthK;
            // клин — глубина вдвое, ряды от острия к основанию; полумесяц — рога вперёд на CrescentBulge фронта; каре и круг —
            // кольцо толщиной в половину глубины стола, колонны смотрят наружу. Числа — черновик до ГМа (Г42: поправки, где геометрия врёт)
            public double OpenK = 2, OpenDepthK = 1.5, CrescentBulge = 0.25;   // Б5: доля RegroupShare колонн отстала от мест дальше FrameWaitM и движется медленнее StuckMps (застряла) — рамка отряда стоит и ждёт
            public double DetourWaitSec = 3, DetourCooldownSec = 10;                 // Г61: ждёт 3 с, потом обходит своего
            public double PushSpeedK = 1.5;         // расталкивание двигает фигурку за шаг не дальше её предела скорости × это: в давке у моста не протаскивает рывком
            public double FigTurnDegPerSec = 45;    // Г68: фигурка в охвате разворачивается к врагу не быстрее — капсула не сметает соседей
            // Г70, Г71: бегство — толпой прочь от врага на норме отряда; фигурки бегут каждая сама, разбегаясь веером
            public double FleeSpreadDeg = 12;       // разброс курса фигурок в толпе, ±
            public double FleeSpeedJitter = 0.1;    // фигурка бежит на норме ± половина этого — толпа растягивается, в среднем ровно норма
            public double FleeLookM = 400;          // от кого бежать: враги ближе этого (от центра до центра)
            public double FleeEdgeM = 3;            // фигурка у края карты ближе этого — отряд ушёл с поля боя
            // Г100 (Алекс 09.10.2026: бегущий отряд занимал пятую часть карты): уклонение от врага на пути бегства — мягкое. Было 25 м,
            // ±70°, сворот на 90°: колонны бежали поперёк, толпа 1000 пехоты растягивалась до 400 × 230 м и крутилась у преследующей
            // конницы (выживало 309); стало — толпа 121 × 83 м при строе 125 м, выживает 584
            public double FleeBlockM = 15, FleeBlockDeg = 30;   // враг ближе этого и в пределах ± этого от курса — путь перекрыт: бежит прочь от него
            public double FleeDodgeDeg = 30;   // на сколько сворачивает колонна, обходя врага на пути бегства (Г70)
            // Б1 (Г82, Г85, Г92): бойцы — тела. Фигурка — колонна во всю глубину строя (около 10 человек), у неё якорь —
            // куда её ведут строй, узости, охват и бегство; толкаются, уступают и упираются бойцы поштучно; положение
            // колонны для боя — середина её живых бойцов. С 03.10.2026 (Г92, Г97) — умолчание. Выключено — по-старому:
            // фигурки-капсулы и живые бойцы внутри них (Г56–Г58, Г75–Г78) — набор `Rules.Figures`, до удаления (Г97)
            public bool MenBodies = true;
            public double AnchorLeadM = 1.5;        // якорь уходит от середины своих бойцов не дальше: упёрлись — встаёт и он
            // тело конного — капсула вдоль курса: полудлина — эта доля глубины шеренги. 0,25: при шеренге 3 м и ширине 1,5 м капсула
            // 2,85 × 1,35 м — кони в строю не внахлёст (при 0,4 было 3,75 м: строй всё время расталкивал сам себя)
            public double HorseHalfShare = 0.25;
            public double NarrowWidenSec = 2;       // после перестроения в узости шире — не раньше
            // Б5 (Iron Kings: «сквозь другие отряды — сужают ряды»): проход между стоящими своими — тоже узость, если в него
            // помещается не меньше FriendGapCols колонн; уже — ждут и обходят, как раньше (Г61)
            public int FriendGapCols = 2; public double FriendGapMarginM = 0.5, FriendGapShare = 0.2;   // 13.10.2026: и не меньше пятой части строя (у пехоты в 125 колонн проход 30 м — проход, у конницы в 40 — не меньше 8 колонн)
            public double MenYieldM = 0.25;
            public double FriendYieldShare = 0.8;   // свои разных отрядов перекрылись — уступающий отходит на эту долю, идущий первым — на остаток         // взгляд вперёд бойца: ближе этого к чужому через LookAheadSec — уступает
        }
        public MoveR Move = new MoveR();

        // Г75–Г78: живые бойцы внутри фигурок — ЧЕРНОВИК ДО ГМа (на правила боя не влияют, только на вид и на то, куда летят стрелы)
        public sealed class MenR
        {
            public double Tau = 0.5;          // Г76: боец догоняет своё место за ~Tau с — строй «дышит» на поворотах и в давке
            public double SpeedK = 1.4, WalkMin = 2;   // предел скорости бойца — скорость фигурки (не меньше WalkMin) × SpeedK
            public double BodyAccelBusyK = 12; public bool HorseKeepPush = false; public int HorseKeepPushMode = 1;   // Г123: разгон тела в лесу, на пересадке и сквозь своих — во столько раз резвее нормы (было без предела: срывы 1 → 22 м/с за кадр)
            public double HorseGapM = 0.4; public bool HorseFrontStrict = true;
            public double BodyAxisTurnDegPerSec = 0;   // 14.10.2026: капсула тела (Man.BodyFacing) доворачивается к нужной оси не быстрее (0 — разом). Проба 90 °/с: учебное поле, 4 зерна — грубых «вбок» −19 %, но нарушений +7,6 % — выключено
            // Проба (Алекс 13.10.2026): конь заранее расходится со своими по скоростям (взаимное избегание) — на HorseAvoidSec вперёд, своя доля
            // HorseAvoidShare, зазор HorseAvoidGapM; поправка не больше HorseAvoidMaxK своего хода (не меньше 1 м/с). Выключено до замера
            // Г144, второй заход (проба за переключателями): свои вне боя толкаются мягко — сдвиг от толчков не больше SoftPushMps за секунду,
            // скорость тела толчок не переписывает; OwnAvoid — заранее расходятся и пешие (как HorseAvoid у коней)
            public bool SoftOwnPush = true, SoftOwnPushInMelee = false, OwnAvoid = false; public double SoftPushMps = 0.5, SoftDeepM = 99;
            // правило сближения со своими (Г144): зазор OwnGapM, протискивание вплотную не быстрее OwnPassMps
            public double RearAccelK = 0; public bool RearAccelHorseOnly = false;   // Г138, проба (выключена): задние ряды без противника в схватке — разгон не резче стольких норм; при 1 рубка конницы с пехотой медленнее на четверть
            public double MeleeAccelK = 2;   // Г144, третий заход: предел разгона бойца в схватке — столько норм разгона (0 — без предела, как было до 29.11.2026); натиск (вламывающийся конь) — без предела
            public double WrapEverySec = 1;   // …по WrapWaveCols колонн раз в столько секунд, «поездом» (0 — ждать, пока прежние встанут)
            public int WrapWaveCols = 0;   // проба Г144: в пути в охват разом не больше стольких колонн отряда (0 — все сразу); выключено — охват замедляется и бой расходится со столом
            public bool NoWrapInColumn = true;   // Г144: отряд, застигнутый в походной колонне, не охватывает
            public bool WrapSeekExclusive = true;   // Г144: колонна в охвате не выбирает бойца врага, которого уже выбрала другая
            public bool WrapStayIfFull = false;   // проба Г144: колонна, которой не досталось свободного места у врага, остаётся в линии, а не встаёт в очередь за чужое
            public bool WrapQueueLines = true;   // Г144: лишние колонны в охвате встают линиями друг за другом, а не все на одно место второй линии
            public bool WrapInnerStand = true, WrapInnerStandHorseOnly = false;   // Г138: колонна против фронта врага, что не бьётся, стоит на своём месте в линии — в охват поодиночке не идёт (HorseOnly — только конница)
            public bool WrapWindPassable = true;   // Г138: место колонны крыла у врага непроходимо (вода, стена) — она и все дальше по крылу стоят в линии
            public bool WrapWindFold = true; public bool WrapWindCap = true; public double WrapWindRearShare = 0.5;   // Г138: крыло охвата — не дальше своего фланга и половины тыла врага (там встречает другое крыло); колонна, что уже в охвате и осталась без места (строй врага сузился), встаёт вторым рядом за своим крылом (WrapWindFold); ещё не ходившая — стоит в линии
            public bool WrapWind = true, WrapWindOnly = false; public double WrapWindSpeedK = 2;   // проба Г144: охват крылом — свисающие колонны заходят во фланг вместе, как дверь на петле
            public bool WrapTrail = false;   // проба Г144: колонна в охвате идёт след в след за своей головой (змейкой), а не целиком поворачивается к месту
            public bool WrapEdgeOnly = false;   // проба Г144: в охват идут только колонны с края строя (сплошной ряд от фланга), середина стоит
            public bool SoftWrapBoth = false;   // проба Г144: мягко толкаются только бойцы двух разных колонн, идущих в охват (или из него)
            public bool SoftWrapPush = false;   // проба Г144: бойцов колонны в охвате (и идущей из него) свои толкают мягко и в схватке
            public bool EnemyStopBack = false;   // проба Г144: наткнулся на врага — отводится назад по своему шагу, а не вбок по линии касания
            public bool WrapOff = false;   // проба Г144: охват (Г68) выключен
            public double HorseFoeFaceDeg = 0;   // Г144 (проба): конь поворачивается к своему противнику не дальше стольких градусов от курса колонны (0 — как было, к противнику)
            // Г144, правило 4 (проба): дистанция удара — зазор между телами врагов не меньше EnemyStandM (0 — выключено); с EnemyStandM +
            // EnemyStandSlowM ход к врагу сбавляется от EnemyStandMps до нуля
            public double EnemyStandM = 0, EnemyStandSlowM = 0.8, EnemyStandMps = 1.5;
            public double FightLeadM = -1;   // Г144 (проба): якорь колонны, упёршейся во врага, впереди бойцов не дальше этого (−1 — как на марше, AnchorLeadM)
            public double PressWaitSec = 0, PressMinM = 0.01;   // Г144 (проба): упёрся — постой: столько секунд не давит туда, откуда оттолкнули (0 — выключено)
            // у непроходимого (ближе NearWallM: брод, проход в стене, угол дома) свои толкаются по-старому; OwnBrakeNarrow — и встают в очередь
            public double NearWallM = 0; public bool OwnBrakeNarrow = false;
            public bool OwnBrake = false, OwnBrakeMelee = false; public double OwnGapM = 0.1, OwnPassMps = 0.5; public bool SoftThaw = true;
            public bool HorseAvoid = false; public double HorseAvoidSec = 0.6, HorseAvoidShare = 0.5, HorseAvoidGapM = 0.2, HorseAvoidMaxK = 0.5, HorseAvoidRelMax = 6, HorseAvoidSideK = 0.3, HorseAvoidMaxMps = 2;     // Г122: зазор, с которым конь держится за своим передним (подравнивает ход загодя, не толкается)
            public double BodyMaxK = 1.05;    // Г118: и никогда не быстрее своей наибольшей (норма отряда после разгона, в натиске × Cavalry.ChargeMult) × BodyMaxK (мерило даёт 1,1)
            public double AccelK = 1.0;       // Г118: разгон и тормоз бойца — ровно как у его отряда (FigureAccelK 1 × 1; было 1,5 × 2 — втрое резвее нормы) (иначе всадник пролетает мимо остановившейся фигурки)
            public double MaxLagM = 2.5;      // дальше этого от своего места боец не отстаёт и не вылетает
            public double Jitter = 0.15;      // личное смещение места — доля шага в строю
            public double BodyShare = 0.45;   // Г77: радиус тела — доля шага в строю; ближе — расходятся (с любым бойцом)
            public double PushShare = 0.5;    // перекрытие убирается за шаг на эту долю
            public double LungeM = 0.4, LungeAmpM = 0.35, LungeSec = 1.4;   // Г78: передние в схватке — шаг к врагу и выпады
            public double FleeSpread = 1.6, FleeWanderM = 0.5;               // бегущая толпа: места шире, бойцы виляют
            // В14: новое место дальше ReseatM — боец идёт к нему шагом: не быстрее ReseatMps сверх хода своей фигурки и без
            // подтягивания MaxLagM (иначе дальний перескакивал бы)
            public double ReseatM = 1.2, ReseatMps = 1.4;
            public bool ReseatInFight = true;   // Г144: конь, переданный цепочкой (Cascade) в соседнюю колонну, идёт туда шагом и в схватке, а не бегом (пехоте — нет: стол Г62)
            public double ReseatRunM = 6, ReseatRunMps = 4;   // отстал от места дальше ReseatRunM — догоняет трусцой; бегущая толпа бежит как бежала
            // В14: смыкание между фигурками — раз в BalanceSec каждая фигурка, где излишек (бойцов сверх раскладки стола) меньше,
            // чем у соседки, на BalanceDiff и больше, берёт у неё одного ближнего бойца; одна потеря строй не дёргает
            public double BalanceSec = 1.0; public int BalanceDiff = 2; public bool BalanceSettledFirst = false, BalanceWaitArrive = true;
            public int CascadeSpanMelee = 6; public bool CascadeSpanHorseOnly = false, NoCascadeHorseMelee = false, NoCascadeMelee = false;   // пробы: цепочка в схватке — только по стольким колоннам вокруг излишка; конница в схватке — без цепочки
            public bool NoBalanceNarrowMelee = false, NoCascadeNarrowMelee = false, NarrowMeleeHorseOnly = false;   // пробы: колонна (строй сужен) в схватке — без смыкания между колоннами, без цепочки
            // Б2 (Г83): рукопашная по бойцам при MenBodies. Касается врага — зазор между телами не больше ReachM; пикинёр
            // достаёт из PikeRanks шеренг (вперёд, не шире FrontMax от своего курса). Бьёт раз в SwingSec, у каждого свой
            // ритм ±25%. Удар — попадание, если у врага есть неотданные потери окна стола; иначе принят на щит, и ударенный
            // отшатывается со скоростью RecoilMps
            public double ReachM = 1.0, SwingSec = 1.6, RecoilMps = 0.6; public int PikeRanks = 5;   // Д10: опущены пики пяти шеренг (было 4)
            // Г138, бой двоих (Г145; образец — docs/combat-reference.md, Д1–Д5, Д11; числа — черновик до ГМа). Pairs: удар планируется в
            // начале замаха (цель, вид, сторона, зона, исход) и лежит у бьющего до конца возврата: замах WindupSec до касания, оружие
            // «на цели» HoldMinSec…HoldMaxSec, возврат RecoverSec. Пока противник замахивается на бойца или держит оружие на нём, боец
            // свой удар не начинает (очередь в паре). Исход «пал» закрепляется за целью с начала замаха (Man.Doomed) — двое одного не
            // «убивают». Раненый (WoundFirstShare; только рисунок, счёт стола прежний): первое попадание — «ранен», стоит; пал — от
            // следующего. Без потерь по столу: на щит ShieldShare, отбит оружием WeaponShare (после — сцепка до конца удержания, оба ждут),
            // на доспех ArmorShare, остальное мимо. Отброса тела при приёме удара нет
            public double ShowLossK = 1;   // только для показа (полигон анимаций, В21): множитель урона рукопашной по столу — 0,02–0,05, и малый отряд бьётся минуту-две; в игре и тестах 1 (сверка со столом)
            public bool Pairs = true;
            // зазор в паре между ударами (между телами; тело 0,9 м — центры в двух ширинах), шаг в удар и отход (Д5)
            public int SpearLowRanks = 2;   // копьё опущено у стольких передних шеренг (пика — у PikeRanks)
            public double DrawSwordSec = 1.0, LanceBackSec = 5;   // всадник достаёт меч; копьё снова — столько вне боя
            public bool GallopNoStand = false;   // проба: конь на скаку у врага не встаёт — на учебном поле пар «кони вплотную» 178 → 309 тыс., выключено; натиску (Г90) не нужно
            // Г138, Д6 (Алекс 01.12.2026: «оружие проходит сквозь противника»): дистанция в паре — по длине оружия. Зазор между телами =
            // PairGapM + PairGapLenK × (длина − WeaponLenFoot); пара стоит на зазоре того, у кого оружие длиннее. Боец с коротким на
            // свой удар шагает под длинное (шаг длиннее на разницу зазоров, не быстрее StepInMaxMps) и отходит (StepBackMps).
            // Длины — вперёд от руки: меч 0,9, копьё 1,8 (задаёт отряд, Unit.WeaponLen), пика 4,2. Черновик до ГМа
            // Г138: щит — признак снаряжения отряда (Unit.Shield; по типу: пехота и конница со щитом, пикинёры и стрелки без). Бойцу без
            // щита исход «на щит» не выпадает: доля NoShieldToWeapon уходит в «отбит оружием», остальное — в «мимо». На потери не влияет
            public bool ShieldFoot = true, ShieldPike = false, ShieldArcher = false, ShieldHorse = true; public double NoShieldToWeapon = 0.6;
            // Г138, кружение пары (В21, Алекс 01.12.2026: бойцы «динамично двигаются в момент боя»): двое пеших, что бьются друг с другом
            // (каждый — противник другого), ходят по дуге вокруг общей середины: место каждого поворачивается вокруг неё на один и
            // тот же угол, до CircleDeg в каждую сторону по месту (сам боец отстаёт — выходит около половины), с периодом CircleSec ± 30 % (у каждой пары свой ритм). Только в малых
            // отрядах (не больше CircleMaxMen бойцов; 0 — у всех): в плотной линии соседям тесно. На удары и потери не влияет
            public double CircleDeg = 55, CircleSec = 7; public int CircleMaxMen = 40;
            // Г138, Д10 — пики по длине (PikeByLength): пика достаёт на свою длину от своего бойца, а не до общей линии остриёв. Раньше
            // задним шеренгам досягаемость прибавлялась по ряду (PikeTipM + ряд × шаг), а с Д6 сверху легла ещё и дистанция пары —
            // первая шеренга «доставала» на 6,2 м при пике в 4,2. Теперь у каждой из PikeRanks шеренг досягаемость одна — зазор пары
            // плюс шаг (3,7 м между телами): врага, что стоит у остриёв (3,2 м от первой шеренги), колет первая шеренга; того, кто
            // шагнул под пики на свой удар, достают и задние — на вошедшего сходятся 3–4 пики. Пика бьёт только вперёд, не дальше
            // PikeConeDeg от курса строя. Натиск конницы — по-прежнему у остриёв (PikeTipM): правило Г90 не тронуто
            public bool PikeByLength = true; public double PikeConeDeg = 20;
            // Г138, Д9 — заход сбоку (FlankHelp): пеший боец малого отряда (не больше FlankMaxMen бойцов; 0 — у всех), у которого нет
            // своего противника, идёт к ближайшему (не дальше FlankSeekM) врагу, занятому боем с его товарищем, и встаёт сбоку от него —
            // под прямым углом к линии «враг — его противник», на дистанции своего оружия; с каждого бока — по одному (FlankPerSide).
            // Оттуда бьёт: враг смотрит на своего противника и ему не отвечает. Место сбоку должно быть свободно от других врагов
            // (в сомкнутой линии сбоку стоит сосед — заходят только к крайним). Удар сбоку щитом не принять (FlankNoShield): доля
            // «на щит» уходит как у бойца без щита. На потери не влияет — их по-прежнему даёт стол
            public bool FlankHelp = true, FlankNoShield = true; public double FlankSeekM = 8; public int FlankMaxMen = 40, FlankPerSide = 1;
            // Г138, боёвка по зонам (Алекс 03.12.2026). Счёт потерь — стола; меняется рисунок: куда попало и чем кончилось.
            // Доспех зоны (ZoneArmor): 0…1 по роду войск — голова, корпус, ноги (Unit.ZoneArmor — своё у отряда; конструктора Г137 ещё
            // нет). Удар без потерь, не принятый щитом и оружием: «на доспех» — с долей доспех зоны × ArmorHitK, иначе мимо. Удар с
            // потерей: «сперва ранен» — с долей WoundFirstShare × (WoundArmorBase + WoundArmorK × доспех зоны), иначе пал сразу
            public bool ZoneArmor = true; public double ArmorHitK = 0.6, WoundArmorBase = 0.4, WoundArmorK = 0.75;   // 0,4 + 0,75 × доспех: корпус пехоты (0,8) — прежняя доля; больше нельзя — раненые ждут второго удара, потери отстают от стола (Г62)
            public double[] ArmorFoot = { 0.7, 0.8, 0.3 }, ArmorPike = { 0.7, 0.7, 0.3 }, ArmorArcher = { 0.3, 0.3, 0.1 }, ArmorHorse = { 0.9, 0.9, 0.7 };
            // Стрела по зонам (ArrowMarks): у бойца, в которого попала стрела, — событие Man.ArrowAt (время), ArrowZone (0 голова,
            // 1 корпус, 2 ноги, 3 конь), ArrowRel (откуда прилетела, градусы от курса тела, плюс — справа), ArrowOut (2 на щит,
            // 4 на доспех, 5 ранен и выбыл, 6 убит), ArrowN (счётчик). Выбыл или нет, убит или ранен — решает стол, как было;
            // «на щит» у не выбывшего — если щит есть, стрела спереди (не дальше ArrowShieldDeg от курса) и выпала доля зоны
            // ArrowShield (голова, корпус, ноги), иначе «на доспех». Жребий — хешем, генератор боя не тратится
            public bool ArrowMarks = true; public double ArrowShieldDeg = 75; public double[] ArrowShield = { 0.35, 0.65, 0.2 };
            // Запасное оружие стрелка (SideArm): в рукопашной стрелок убирает лук и достаёт клинок за DrawSideArmSec — до
            // Man.SideArmAt не бьёт; лук снова в руках, когда отряд простоял вне боя BowBackSec (SideArmAt = NaN)
            public bool SideArm = true; public double DrawSideArmSec = 1.2, BowBackSec = 3;
            // Г138, конь и всадник — два тела (Г125; Алекс 03.12.2026: «бери коня»). Счёт потерь — стола: выбыл один человек.
            // Удар в рукопашной по конному приходит в коня с долей HorseHitShare (зона 3; щитом и оружием не принять, «на доспех» —
            // HorseBodyArmor × ArmorHitK); у стрелы зона «конь» — по геометрии, как была. Пал конь — всадник выбывает с ним
            // (Death.HorseDown, Part «horse»). Пал всадник — конь без всадника (Battle.LooseHorses) уходит прочь от ближайшего врага
            // рысью LooseHorseMps и через LooseHorseSec исчезает: в бою не участвует, никого не толкает, мишенью не служит
            public bool HorseRider = true; public double HorseHitShare = 0.3, HorseBodyArmor = 0.4, LooseHorseMps = 6, LooseHorseAccel = 3, LooseHorseSec = 10;
            // Г138, Д8 — сбитый щит (ShieldKnock; Алекс 03.12.2026: «бери сбитый щит»): удар, принятый на щит, с долей ShieldKnockShare
            // (удар сверху — × ShieldKnockOverK) сбивает щит в сторону: ShieldOpenSec боец открыт (Man.ShieldOpenAt … ShieldOpenUntil).
            // Удар без потерь, что касается его в это окно, щитом не принять: исход «на щит» в момент касания меняется на «отбит
            // оружием» (доля NoShieldToWeapon), «на доспех» (по доспеху зоны) или «мимо»; стрела в это окно — «на доспех».
            // На потери не влияет — их даёт стол
            public bool ShieldKnock = true; public double ShieldKnockShare = 0.25, ShieldKnockOverK = 2, ShieldOpenSec = 0.3;
            // Г138 — отбив наконечника (TipBeat; Алекс 03.12.2026: «бери отбив наконечника пики»): пеший с коротким оружием, начиная
            // удар по противнику с длинным (пика, копьё: его дистанция больше на 0,3 м и больше), с долей TipBeatShare сперва отбивает
            // его наконечник в сторону — взмах TipBeatSec в начале замаха (Man.BeatAt, BeatTarget), потом шаг внутрь и удар. Отбитый
            // (Man.TipBeatenAt … TipBeatenUntil, TipBeatHoldSec) нового укола не начинает, пока не вернёт остриё. На потери не влияет
            // Г138, Д7 — «ранен, в строю» (Алекс 03.12.2026: «делай пока как думаешь лучше»): отдельного исхода с новой формулой нет —
            // это прежний «сперва ранен» (WoundFirstShare; один долг стола на оба удара), доведённый до образца: ранивший добивает
            // сразу (HurtFollowUp: оружие на цели не дольше HurtFollowHoldSec, возврат вдвое короче, следующий замах — без паузы:
            // второй удар через 0,7–0,9 с), а раненый новых ударов не начинает (HurtNoSwing). На потери не влияет
            public bool HurtFollowUp = true, HurtNoSwing = true; public double HurtFollowHoldSec = 0.12;
            public bool TipBeat = true; public double TipBeatShare = 0.6, TipBeatSec = 0.18, TipBeatHoldSec = 0.8;
            public bool PairByWeapon = true; public double WeaponLenFoot = 0.9, WeaponLenPike = 4.2, WeaponLenHorse = 0.9, PairGapLenK = 0.7, StepInMaxMps = 4, StepBackMps = 2.5;
            public double PairReachM = 1.4;   // достаёт с шагом в удар: зазор PairGapM + шаг StepInM (вместо ReachM)
            public double PairGapM = 0.9, StepInM = 0.4, StepInSec = 0.25, StepBackSec = 0.75;   // прежние выпады по синусоиде (Г78, LungeAmpM) в парах выключены
            public double WindupSec = 0.6, HoldMinSec = 0.17, HoldMaxSec = 0.73, RecoverSec = 0.45;
            public double HurtMaxSec = 3, PairDebtSec = 3;   // раненый ждёт второго удара не дольше — потом его снимает раскладка
            public double WoundFirstShare = 0.5, ShieldShare = 0.5, WeaponShare = 0.2, ArmorShare = 0.15;
            // Г87 (Б4): укрупнение — людей на поле больше BodyThresholdMen → одно тело (боец) = k человек одного ряда в глубину,
            // k = ⌈всего на поле / порог⌉, одно на всю битву (Г24); фронт и строй в метрах те же, тело — капсула вдоль колонны.
            // Потери стол считает людьми: тело «ранится» и падает после k потерь. Мишень для стрел — коробка длиной в его ряды
            // (та же площадь, что у k одиночных мишеней), тело бьёт за своих людей (ритм ударов × k)
            public int BodyThresholdMen = 40000;
            // Схватка без рывков (08.10.2026, по замеру чата облика: кони в схватке «телепортируются вперёд-назад»): отряд в касании
            // с врагом — его колонны в охвате идут к местам у врага не быстрее WrapFight*Mps (в схватке не скачут); колонна, что
            // билась меньше WrapRetargetSec назад, нового врага не ищет (иначе цель прыгает между бойцами врага и колонна мечется);
            // конь не выпадает всем телом — выпад коня HorseLungeK от пешего
            public double WrapFightHorseMps = 3, WrapFightFootMps = 2, WrapRetargetSec = 1.0, HorseLungeK = 0.3;
            public double WrapSpeedK = 1.0, WrapMenSpeedK = 1.0;   // …и бойцы колонны в охвате — не быстрее якоря × WrapMenSpeedK (вместо SpeedK: иначе люди обгоняли якорь вскачь)   // Г111 п.7 (остаток): колонна в охвате вне схватки идёт не быстрее WrapSpeedK × нормы отряда (было FigureCatchUp 1,3 × норма ÷ местность — конница 27 м/с, сдвиги до 7 м за 0,2 с)
            public bool WrapNoOppositeEdge = true;   // Г111 п.4: колонна в охвате берёт место только на своей или соседней стороне врага, за его спиной на другой край не уходит — иначе второй линией
            public bool WrapSeekSticky = true, LagMajorityHold = false;   // колонна держится за выбранного бойца врага; якорь не быстрее отставшего большинства (выключено: −3…5 % потерь в контакте; застрявших держит рамка, FrameWaitM)
            public double LagCrawlMps = 0.5;   // …но не медленнее этого (ждать-то надо, а стоять намертво — нет); прыжок якоря назад к бойцам пробовали — хуже
            public double WrapSeekHoldSec = 2.0;   // …но не дольше этого без касания: не достать — ищет другого
            public double WrapFightSlope = 1.0;
            public bool WrapStandoffTouch = true, BalanceStillOnly = true;
            // Б5 (Г84, Iron Kings): густой лес — деревья как неподвижные тела: в каждой клетке леса (5 м) TreesPerCell стволов радиусом
            // TreeRadiusM, по квадрантам клетки со сдвигом до TreeJitterM (хеш клетки — движок и рисунок считают одинаково). Бойцы
            // обходят стволы поштучно — строй рассыпается между деревьями и смыкается за лесом; жёстких (Г86) в лесу нет
            public int TreesPerCell = 3; public double TreeRadiusM = 0.35, TreeJitterM = 0.5;   // 4 и 0,7 — пехота проходит, конница вязнет у опушки
            public double TreeLookSec = 0.2;
            public bool TreesStopHorses = false;   // конь обходит стволы взглядом, но не упирается в них телом: капсула 2,4 м между стволами с шагом 2,5 м вязла намертво (отряд не входил в лес за 8 ходов)   // на ствол смотрят лишь на шаг вперёд: взгляд на 10 м (конь на галопе) видел бы стволы во всех направлениях разом и вставал   // место охвата — касание, не давление; смыкание не трогает колонны в манёвре (переключатели на время подбора)    // планка скорости у места охвата растёт на столько м/с за метр до места (далеко — идёт как шла)
            // Г94 (Алекс): у бойца свой курс тела — поворачивается не быстрее TurnDegPerSec; вбок и назад относительно курса — не
            // быстрее Side/Back (конь назад почти не ходит — сперва развернётся). Дальше FaceMoveM от места или быстрее FaceMoveMps —
            // лицом по ходу; у места — по колонне; в схватке — на противника; бегущий — по ходу
            public double FootTurnDegPerSec = 180, HorseTurnDegPerSec = 90;   // Г118: пеший ~180 °/с, конь ~90 °/с (было 360 и 120)
            public double FootSideMps = 1.5, FootBackMps = 1.0, HorseSideMps = 0.5, HorseBackMps = 0.3;
            public double FaceMoveM = 1.5, FaceMoveMps = 1.5;
            // колонна стоит, боец ближе StandShuffleM к месту — держит курс строя и подтягивается на место шагом (конь вбок как пеший,
            // назад до StandBackMps): колонна пришла сжатой (ряды — вразнобой), разворачиваться к месту в сжатой колонне — столкновения
            public double StandShuffleM = 5, StandBackMps = 1.0;
            // колонна встала (не в схватке), а кто-то дальше SettleFarM от места (пришли вразнобой): места колонны раздаются заново —
            // каждому ближайшее свободное, если общий путь до мест короче не меньше чем на SettleGainM; никто не бежит через строй
            public double SettleFarM = 0.75, SettleGainM = 0.3;
            // Б5 (Iron Kings: «места не закреплены — боец занимает свободное, если строю так удобнее»): стоящие соседние колонны
            // меняют бойцов местами парами, если обоим в сумме ближе не меньше чем на SwapGainM; колонны в манёвре не трогаем
            public double SwapGainM = 1.0;
            // Г104: осиротевшие при перераскладке бойцы — сначала в ближайшую колонну с недобором; колонна с недобором берёт бойца
            // из ближайшей с избытком по всему строю, не только у соседки (иначе линия в 3 шеренги растёт хвостом с края) — не в схватке
            public bool OrphansToLacking = true, BalanceAcross = true;
            // проба Г144: сироты убранных колонн — в ближайшую колонну с недобором и в схватке, и у конницы; сверх нормы колонна берёт не больше OrphansOverN
            public bool OrphansSpread = false; public int OrphansOverN = 2;
            // Г144: излишек края уходит по строю цепочкой (каждый — на одну колонну вбок, Soldiers.Cascade); TrimBothEdges — колонны
            // убираются с обоих краёв поочерёдно (а не все с правого, после чего весь строй съезжал на полколонны)
            public bool TrimPairs = true, TrimPairsMeleeOnly = false;   // Г138: фронт сужается парами колонн, по одной с каждого края — места оставшихся не уезжают вбок
            public bool OrphansCascade = true, CascadeHorse = true, TrimBothEdges = false; public double CascadeLinkK = 25;
            // Г86 (Б4): отряд вдали от врага (дальше FarEnemyM от его строя) и от других своих (дальше FarFriendM), не под стрелами
            // (UnderFireSec после последней стрелы по отряду), не бегущий — его бойцы, что у своих мест (ближе RigidSnapM), не в
            // схватке и не в охвате, идут одним телом с якорем: замораживаются там, где стоят (сдвиг от якоря), ни на кого не
            // смотрят и не толкаются между собой; для обычных бойцов рядом они — неподвижные тела. Иначе — поштучно
            public double FarEnemyM = 60, FarFriendM = 20, RigidSnapM = 0.3, UnderFireSec = 2;   // Г144: RigidSnapM 1,0 → 0,3 — боец застывал «одним телом» в метре от своего места, почти на месте соседа, и шёл так весь марш
            public double RigidSnapMps = 0.3, RigidTurnDegPerSec = 1;   // Г118: одним телом — только идя со скоростью якоря (разница не больше) и пока колонна не поворачивает быстрее
            public double PushMaxMps = 6;
            // Г90 (Б3): натиск телами. Конь с разбега (натиск готов —
            // Mover.ChargeReady) пешему врагу не уступает: тот сбит с ног на DownSecMin…DownSecMax с и отброшен, конь теряет ChargeLoss
            // своего хода на каждом сбитом; медленнее ChargeMinMps — натиск его кончился, дальше стена (Г89). Убивает только стол (К29).
            // Пики во фронт: острия на PikeTipM впереди первой шеренги — конь встаёт у острия, пики достают из PikeRanks шеренг
            public double ChargeMinMps = 3, ChargeLoss = 0.3, DownSecMin = 1, DownSecMax = 2, PikeTipM = 2.5;
            public int ChargeKnocks = 2;   // конь за натиск сбивает не больше стольких — вламывается на 1–2 шеренги
            // Старт волной (Iron Kings): колонна тронулась с места — передний ряд первым, каждый следующий через WaveRowSec
            public double WaveRowSec = 0.1, WaveAfterStopSec = 1;   // волна — только после стоянки не короче WaveAfterStopSec (не на каждом рывке)
            // Г84: бегство рассыпается за FleeScatterMin…Max с (свой срок по хешу): задний ряд бежит сразу, передний — последним;
            // до своего срока боец стоит, где стоял, потом места толпы расходятся за FleeScatterRampSec
            public double FleeScatterMin = 2, FleeScatterMax = 4, FleeScatterRampSec = 1.5;   // Г94: толкотня двигает бойца не быстрее этого — без рывков
        }
        public MenR Men = new MenR();
        public GarrisonR Garrison = new GarrisonR();
        public FogR Fog = new FogR();
        public DuelR Duel = new DuelR();
        // Г113 — ИИ-помощник ГМа и оценка обстановки (Г116). Все числа — черновик до ГМа
        public sealed class AiR
        {
            public double ThreatM = 150;       // враг ближе этого (край до края) — «под угрозой»; он же «рядом» для «врагов больше»
            public double ThreatTurns = 1;     // или идущий на отряд, что дойдёт за столько ходов
            public double FlankDeg = 60;       // враг дальше этого от курса — заходит сбоку («обходят»); за Sectors.RearMin — в тыл
            public double HoldFaceDeg = 30;    // «держать»: угроза дальше этого от курса — довернуться на месте
            public double HoldOffM = 5;        // «держать»: отнесло дальше — вернуться на позицию
            public bool TurnAware = true; public double SwitchK = 1.3;   // Г138: выбор врага «рядом» — по времени до встречи фронтом (путь и доворот), а не по расстоянию; взятая цель меняется при выигрыше в SwitchK раз
            public double EngageM = 100;       // «наступать» к точке: враг ближе — рубящий атакует его
            public double ChargeFromM = 120;   // конница: дистанция, с которой идёт в натиск (больше разбега ChargeRunUp), и место захода с фланга
            // Очередь приказов (отзыв 0.3.51, Алекс 03.12.2026: «делать», не больше двух в очереди): «после этого приказа — следующий».
            // Приказ из очереди отдаётся сам, когда прежний выполнен: «идти» и «отойти» — дошёл и встал; «атаковать» — цель разбита,
            // бежит или ушла, а отряд не в схватке; «держать» — сразу. Новый приказ отряду очередь отменяет. Бегущему и в поединке — ждёт
            // Приказ «идти следом» (OrderKind.Follow; второй отзыв тестера на 0.3.51, Алекс 03.12.2026: приказы посреди хода не давать,
            // дать приказ, что сам следит за целью). Отряд держится в Gap метрах от цели (край до края; по умолчанию FollowFoeM за
            // врагом — вне рукопашной и натиска пехоты, FollowFriendM за своим), с той стороны, где стоит, лицом к цели; точка
            // пересчитывается на каждом касании, новый путь — если она ушла дальше FollowRetargetM. Сам рукопашную не начинает,
            // напали — отвечает. Цель уничтожена, ушла с поля или не видна стороне — встаёт и держит
            public double FollowFoeM = 80, FollowFriendM = 30, FollowRetargetM = 10;
            // отзыв Графики на 0.3.59: путь «следом» шёл по прямой сквозь строй врага — отряд упирался в него и стоял в бою до конца.
            // Теперь путь обходит всех видимых врагов не ближе FollowAvoidM от их строя (кроме тех, у кого отряд уже стоит ближе)
            // и перекладывается не реже раза в FollowRerouteSec — враги ходят
            public double FollowAvoidM = 40, FollowRerouteSec = 5;
            public int OrderQueueMax = 2;
            // Боевой дух врага — грубо (отзыв 0.3.51, Алекс 03.12.2026): числа БД чужого отряда игрок не видит, только слово —
            // «держится» (БД от WaverMorale), «колеблется» (от LowMorale), «дрогнет» (ниже); бегущий — «бежит»
            public double WaverMorale = 70;
            public bool SweepDead = true;      // отзыв 0.3.55: отряд без людей — уничтожен (не «бежит» и не пугает своих)
            public bool FlankRetarget = true;  // отзыв 0.3.55: цель обхода разбита или бежит — обход ближайшего врага
            public bool SideSpread = true;     // отзыв 0.3.55: поручение стороне «на цель» — каждый отряд берёт ближайшего по времени врага
            public double FlankEdgeK = 1;      // обход: точка захода не ближе стольких полуразмеров отряда к краю карты (0 — до самого края)
            public bool FlankVia = true; public double FlankViaAheadM = 60, FlankViaNearM = 150;   // обход: стоя перед фронтом цели — сперва вбок (не ближе стольких метров к её фронту), потом к точке захода
            public bool FlankLineEnd = true;   // отзыв 0.3.51: ближний фланг цели прикрыт соседом — заход во фланг крайнего отряда строя врага со своей стороны, а не вокруг всего строя
            public double FlankGapM = 40;      // пешие: заход с фланга — на столько от строя врага
            public double RetargetM = 150;     // Алекс 13.10.2026: цель разбита — ближайший не бегущий враг ближе этого (край до края) атакуется сам, иначе стоит лицом к врагу
            public double BlockerM = 30;       // Алекс 13.10.2026: «обход» — враг ближе этого (или в схватке с отрядом) бьётся первым, потом цель
            public double CoverGapM = 30;      // «прикрыть»: встать на столько перед прикрываемым со стороны врага; и полоса, в которой свой считается прикрытием
            public double CoverReactM = 120;   // «прикрыть»: враг ближе этого к прикрываемому — перехват
            public double OutnumberK = 1.5;    // врагов рядом во столько раз больше своих — «врагов больше»
            public double LowMorale = 40;      // БД ниже — «дрогнет» (как Morale.CheckAt)
            public double LoseK = 1.5, LoseMinMen = 1;   // разбор: потери за ход во столько раз больше, чем у врага, и не меньше LoseMinMen бойцов — «проигрывает схватку»
            public bool Journal = true;        // решения ИИ — строкой в журнал хода
        }
        public AiR Ai = new AiR();
        // Г118 — мерило гладкого движения (по записи боя, по каждому бойцу, кадр показа SampleSec). Числа — черновик, уточняются по ощущению Алекса
        public sealed class SmoothR
        {
            public double SampleSec = 0.2;          // кадр показа
            public double VmaxK = 1.1;              // скорость — не выше своей наибольшей (норма отряда после разгона; в натиске × Cavalry.ChargeMult) больше чем на столько
            public double HorseBackMps = 2, HorseSideMps = 2;   // конь не едет назад и вбок быстрее шага
            public double HorseTurnDegPerSec = 90, FootTurnDegPerSec = 180;   // курс тела меняется не быстрее
            public double AccelK = 1.0;             // скорость меняется не быстрее разгона своего рода войск (TopSpeed / AccelSec) × AccelK — и в торможении
            public double TolK = 1.05;              // допуск мерила на округление кадра к пределам курса и разгона
            public double GrossK = 4, MaxShare = 0.04, MaxGrossShare = 0.003;
            public bool HorseOverlap = true;        // Г122: считать своих коней вплотную (пары за кадр) — в зонде smooth   // планка-трещотка теста: доля нарушений среди замеров и доля грубых (> GrossK пределов) — пока столько, снижать по мере починки
        }
        public SmoothR Smooth = new SmoothR();
        // Г112 п.4 (панель ГМа, таблица этапа 3 — Q5): готовые модификаторы БД; ключ, название, значение. Применяет ГМ (Battle.ApplyMorale),
        // сам — только «гибель полководца» (поединок, Г108)
        public (string key, string name, double value)[] MoraleMods =
        {
            ("speech", "Речь командира", 20), ("traditions", "Традиции", 20), ("motivation", "Мотивация", 50), ("allies", "Союзники", 5),
            ("legitimacy", "Легитимность", 10), ("popularity", "Популярность полководца", 30), ("divided", "Разделённость", -20),
            ("famousEnemy", "Именитый враг", -20), ("outnumbered", "Врагов больше", -40), ("enemyReputation", "Репутация врага", -40),
            ("hunger", "Голод", -70), ("supplies", "Нехватка припасов", -30), ("commanderDead", "Гибель полководца", -30),
        };
        // Г108 (Алекс 10.10.2026 через чат облика: поединки командиров как в Three Kingdoms): вызов по кнопке, ответ в фазу приказов,
        // отказ — своему войску −RefuseMorale. Командиры выходят на середину между отрядами, бойцы держат круг CircleR; раунд
        // в RoundSec: d20 + доблесть у каждого, кто выше — ранит; WoundsToLose ран — проигравший ранен или убит (KillPct).
        // Победителю и его стороне +, проигравшему и его стороне −, отряду проигравшего — проверка на побег. Числа — черновик до ГМа
        // Г136 (опрос Алекса 29.11.2026, ролик Iron Kings про строи): строи с командиром — ЧЕРНОВИК до ГМа.
        // Место командира по строю: клин — на острие; колонна — во главе; каре и круг — в середине; стрелки — за строем; линия — в центре
        // первой шеренги у конницы и дружины, за строем у ополчения (дисциплина не выше MilitiaDisc). Остальные места — вокруг него: свита
        // (Г121) занимает ближайшие. Вне мест строя (за строем, в середине кольца) командир стоит в BehindGapM за последней шеренгой, свита —
        // кольцом вокруг него с шагом GuardRingM. Командир далеко от своего места (дальше FarM: строй сузился в колонну, развернулся кругом,
        // перестроился) — отряд идёт вполсилы (SlowK хода), пока тот не обгонит строй и не встанет на место; стоя не ждёт.
        // Командир дерётся как боец; удар по нему с долей GuardTakeShare принимает ближайший свитский (не дальше GuardTakeM), иначе с долей
        // ArmorSave спасает лучший доспех — падает сосед. Число потерь — по-прежнему стол (Г88), меняется только то, кто упал
        public sealed class CommandR
        {
            public bool On = true;
            // Алекс 29.11.2026: свой командир — у каждого отряда; свита отрядного командира — LeaderGuardN, но не больше LeaderGuardShare отряда
            public bool UnitLeader = true; public int LeaderGuardN = 6; public double LeaderGuardShare = 0.03;
            public double MilitiaDisc = 45, BehindGapM = 3, GuardRingM = 1.2;
            public double FarM = 6, FarBackK = 1, SlowK = 0.4, PassM = 1.5, GuardFarM = 12;   // PassM — командир или свитский дальше от своего места: свои перед ним расступаются
            public double GuardTakeShare = 0.6, GuardTakeM = 6, ArmorSave = 0.5;
            // перестроение на ходу: пока дальше AwayM от своих мест больше ReshapeShare бойцов — отряд в беспорядке (как Г111 п.2)
            public double AwayM = 2, ReshapeShare = 0.1;
        }
        public CommandR Command = new CommandR();
        public sealed class DuelR
        {
            public double RangeM = 80, CircleR = 6, WalkMps = 2, RoundSec = 2, Die = 20, KillPct = 50;
            public int WoundsToLose = 3, GuardN = 12;   // стража — ближайшие к полководцу, по стольку с каждой стороны держат кольцо
            public double RefuseMorale = 10, WinMorale = 10, WinSideMorale = 5, LoseMorale = 15, LoseSideMorale = 5;
        }
        // Г107 (Г18, Алекс 10.10.2026 через чат облика: туман войны и засады): сторона видит чужой отряд, если хоть один её отряд
        // в строю не дальше обзора и между ними прямая видимость (холм выше обоих закрывает, лес пропускает взгляд на 100 м, стены
        // и дома — нет). Обзор OpenM; отряд в лесу виден только ближе ForestM; с холма — на HillPerLevelM дальше за уровень.
        // Стреляющий или бьющийся виден всем RevealSec. Засада: удар из невидимого положения — цели −AmbushMorale БД. Числа — черновик до ГМа
        public sealed class FogR
        {
            public double OpenM = 1000, ForestM = 100, HillPerLevelM = 100, EverySec = 1, RevealSec = 60, AmbushMorale = 15;   // Г126: RevealSec — один ход (было 15 с)
            public double AmbushSec = 360;   // приказ «атаковать» отдан из невидимости — удар в этот срок считается засадой (выстрел из невидимости — всегда)
        }
        // Г104 (Алекс 09.10.2026: «занимаемся гарнизоном… возможностью разместить на стенах отряды»): стены и башни проходимы для пехоты
        // стороны-хозяина (Battle.FortOwner), врагу — нет (до приступа); ворота — свои проходят всегда, враг — только открытые.
        // Боец на стене стоит на её верху (Man.Z): толкотня, касания и удары — только между теми, кто на одной высоте (разница не больше
        // StepM), стрела с земли достаёт того, кто над парапетом. Числа — черновик до ГМа
        public sealed class GarrisonR
        {
            public double WalkMult = 0.7;   // шаг по боевому ходу и в воротах — как по пересечённой
            public double StepM = 1.5;      // больше этого перепада — не достать ни рукой, ни плечом
            public double EdgeM = 0.5;      // передняя шеренга гарнизона — на столько от наружного края стены
            public double SeekM = 60;       // «поставить на стену»: стена ищется не дальше этого от точки
            public double MerlonShare = 0.5; // зубцы: стрела, прошедшая сбоку над бруствером стены, с этим шансом бьёт в зубец (укрытие стола К16 — 50 %)
            public bool AutoShoot = true;    // стрелки гарнизона без приказа «атаковать» сами бьют по ближайшему врагу в дальности (стена отстреливается)
            public double GateHitPerSwing = 0.0125;   // Г126: ход — 60 с (было 15), ударов за ход вчетверо больше — за удар вчетверо меньше (было 0,05): ворота держатся столько же ходов   // Г105: боец врага у закрытых ворот рубит их — столько прочности за удар на человека (деревянные 40, окованные 80: Siege.Hp)
            public int GateFaceMen = 7;             // …и к створке в клетке 5 м встают не больше стольких (ближайшие), сколько бы ни толпилось: 2 клетки ворот — 14 рубящих, окованные ~13 ходов, деревянные ~6
            public double RowPickM = 7.5;    // «на стену»: среди клеток стены не дальше ближайшей + столько берётся та, через которую ряд длиннее (край башни 3 × 3 — не ряд; на дальнюю стену не уводит)
        }

        // Г72: приказ «сплотить» — в игре (за столом решает мастер кнопкой «воспрял духом»). ЧЕРНОВИК ДО ГМа
        public sealed class RallyR { public double FreeM = 150, Morale = 40; }   // врага нет ближе FreeM (от края до края) — бросок d100 ≤ дисциплина; успех — БД не ниже Morale
        public RallyR Rally = new RallyR();

        // ── Штурм (этап 6б, Г46–Г51) — ЧЕРНОВИК ДО ГМа; как siege в rules.js ──
        public sealed class SiegeR
        {
            public bool Draft = true;
            public double SectionM = 25;   // стена режется на участки не длиннее (Г46, Ш1)
            public double BreachM = 10;    // пролом за каждое обнуление прочности участка (Г46, Ш2)
            // прочность участка (Г46): частокол, каменная стена, ворота деревянные / окованные, башня
            public Dictionary<string, double> Hp = new Dictionary<string, double>
            {
                ["palisade"] = 30, ["wall"] = 100, ["gateWood"] = 40, ["gateIron"] = 80, ["tower"] = 150,
            };

            // Орудия (Ш3, Г47, Г49) — как siege.engines в rules.js; смысл полей — там же.
            public double SkillK = 0.2, HitMin = 5, HitMax = 95;
            public Dictionary<string, EngineR> Engines = new Dictionary<string, EngineR>
            {
                ["ballista"] = new EngineR("Баллиста", 3, 1, 1, 60, 0, 0, 350, 80, 45, 60, 25, 3, 30, 20),
                ["catapult"] = new EngineR("Катапульта (онагр)", 6, 2, 1, 40, 0, 50, 300, 65, 30, 45, 15, 10, 40, 30) { Indirect = true },
                ["trebuchet"] = new EngineR("Требушет", 12, 4, 2, 0, 0, 100, 350, 60, 30, 35, 10, 25, 80, 50) { Indirect = true },
                ["bombard"] = new EngineR("Бомбарда", 10, 2, 3, 15, 1, 30, 400, 75, 40, 35, 10, 40, 60, 60) { Burst = 3, Shock = 15 },
                ["cannon"] = new EngineR("Пушка", 6, 2, 2, 50, 0, 0, 500, 70, 40, 55, 20, 15, 80, 40) { Burst = 2, Shock = 10 },
                ["mortar"] = new EngineR("Мортира", 6, 2, 2, 20, 1, 50, 300, 55, 25, 40, 15, 10, 60, 50) { Burst = 2, Shock = 15, Indirect = true },
                ["ribauldequin"] = new EngineR("Рибодекин", 4, 1, 3, 80, 0, 0, 150, 70, 40, 75, 35, 1, 150, 25) { Burst = 3, Shock = 10 },
                ["magic"] = new EngineR("Маг-пушка", 3, 1, 2, 60, 1, 0, 600, 85, 45, 85, 45, 50, 0, 40) { Magic = true },
                ["ram"] = new EngineR("Таран", 12, 4, 1, 40, 0, 0, 10, 0, 0, 0, 0, 25, 0, 60) { Ram = true },   // от центра фишки: таран ~10 м длиной
                ["tower"] = new EngineR("Осадная башня", 20, 8, 0, 25, 0, 0, 0, 0, 0, 0, 0, 0, 0, 80) { Tower = true, Capacity = 40 },
            };
            public MagicR Magic = new MagicR();
            public double RamWallK = 0.25;   // таран по камню (стене, башне); ворота и частокол — полным уроном
            public AssaultR Assault = new AssaultR();
        }
        // Приступ на стену (Г48, Г50, Ш10–Ш14) — как siege.assault в rules.js
        public sealed class AssaultR
        {
            public double LaddersPer = 50, PerLadder = 10, ReachM = 10, PushPct = 15, FallMen = 5,
                          TowerReachM = 10, MaxUnits = 2, BreachPerUnitM = 10, DefenderReachM = 5;
        }
        public sealed class EngineR
        {
            public string Name;
            public double Crew, MinCrew, Reload, Move, Deploy, Wall, Die, Hp, Burst, Shock, Capacity;
            public double[] Range, HitWall, HitTroops;
            public bool Indirect, Magic, Ram, Tower;
            public EngineR(string name, double crew, double minCrew, double reload, double move, double deploy, double r0, double r1,
                           double wallNear, double wallFar, double troopsNear, double troopsFar, double wall, double die, double hp)
            {
                Name = name; Crew = crew; MinCrew = minCrew; Reload = reload; Move = move; Deploy = deploy;
                Range = new[] { r0, r1 }; HitWall = new[] { wallNear, wallFar }; HitTroops = new[] { troopsNear, troopsFar };
                Wall = wall; Die = die; Hp = hp;
            }
        }
        // Маг-батарея (SPEC 6б): как siege.magic в rules.js
        public sealed class MagicR
        {
            public double SkillK = 3, ArmorCap = 0.15, ArmorDiv = 1000, SplashM = 30, ExplodeM = 40;
            public double[] KillPct = { 70, 100 }, SplashPct = { 5, 15 }, ExplodePct = { 20, 50 };
        }
        public SiegeR Siege = new SiegeR();

        public double ModeDivFor(string mode)
        {
            switch (mode)
            {
                case Modes.MeleeForm: return ModeDiv.MeleeForm;
                case Modes.RangedForm: return ModeDiv.RangedForm;
                case Modes.MeleeRough: return ModeDiv.MeleeRough;
                default: return ModeDiv.RangedRough;
            }
        }

        public static readonly Rules Base = new Rules();
        // старая модель тел — фигурки-капсулы (Г56–Г58, Г75–Г78): только для сравнений и тестов старого режима, пока его код не убран (Г97)
        public static readonly Rules Figures = MakeFigures();
        static Rules MakeFigures()
        {
            var r = new Rules(); r.Move.MenBodies = false;
            r.Move.WheelK = 3; r.Move.WheelMaxDegPerSec = 180; r.Move.WheelMaxDegPerSecHorse = 180; r.Move.WheelPivotFlank = false;   // старый режим фигурок — повороты
            r.Move.FigureCatchUp = 1.3; r.Move.FigureAccelK = 2; r.Move.SlotTau = 0.5; r.Move.TurnSlowK = 0;   // старый режим фигурок — догон и подтяжка до Г118 Г52 как были (Г111 п.3 — для бойцов-тел)
            return r;
        }
        public static Rules Get(string id) => Base;   // наборы 2 и 3 — после согласования с ГМом
    }
}
