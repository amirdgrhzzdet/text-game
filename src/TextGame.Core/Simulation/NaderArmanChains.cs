namespace TextGame.Core;

/// <summary>
/// Nader raises a man who is not Michael or Farhad: Arman, the strict
/// medieval-Christian farmer whose wife Maryam and daughter Dina do not
/// leave the house and who glares at women he calls faithless. Nader
/// does not believe a word of it; he funds a religious face because a
/// frightened, hungry village pays rent to whoever holds it, and he
/// himself stays out of sight. The thieves Arman gathers are never
/// called thieves — they are "servants of God" building a religious
/// rule. Arman may accept, refuse, or take the followers and split
/// from his patron. Separately, a squeezed Nader may spend real money
/// on mercenaries and thieves and attack the village outright.
/// Nothing here is scripted: every step is scored from character,
/// money, hunger, knowledge and the seed.
/// </summary>
public sealed partial class Simulation
{
    private Person Arman => _byId["arman"];

    /// <summary>0 none, 1 Nader-backed, 2 refused, 3 split/independent.</summary>
    internal int ArmanStance => (int)Arman.ProgressOf("arman-stance");
    internal double FaithFollowers => Arman.ProgressOf("faith-followers");
    internal double ServantsOfGod => Arman.ProgressOf("servants-of-god");
    internal double FaithPressure => Arman.ProgressOf("faith-pressure");

    public string NaderArmanStatusFa()
    {
        string raid = (int)Nader.ProgressOf("nader-raid-outcome") switch
        {
            1 => " آخرین حمله مزدورهای نادر دفع شد.",
            2 => " آخرین حمله مزدورها بازار را غارت کرد.",
            3 => " آخرین حمله مزدورها خانه کدخدا را گروگان گرفت و باج گرفت.",
            _ => "",
        };
        return ArmanStance switch
        {
            1 => $"آرمان با پول پنهانی نادر چهره دینی روستا شده: حدود {FaithFollowers:0} پیرو، " +
                 $"{ServantsOfGod:0} «بنده خدا» و فشار دینی {FaithPressure:0}. نادر خودش در چشم نیست.{raid}",
            2 => $"آرمان پول نادر را برای علم شدن رد کرد و هنوز کشاورز خودش است.{raid}",
            3 => $"آرمان از نادر جدا شد و پیروانش را نگه داشت: حدود {FaithFollowers:0} پیرو، " +
                 $"{ServantsOfGod:0} «بنده خدا» و فشار دینی {FaithPressure:0}.{raid}",
            _ => $"آرمان هنوز فقط کشاورز سخت‌گیر روستاست و کسی او را علم نکرده است.{raid}",
        };
    }

    /// <summary>Daily step of the Nader-Arman chain and the raid path.</summary>
    private void NaderArmanDecides(int day, bool drought, List<string> events)
    {
        if (!Arman.IsAlive || Arman.IsImprisoned
            || !Nader.IsAlive || Nader.IsImprisoned) return;

        if (ArmanStance is 1 or 3)
        {
            if (ArmanStance == 1 && day % 7 == 3) NaderFundsArman(day, events);
            if (day % 3 == 1) ArmanSermon(day, events);
            if (day % 5 == 2) ServantsOfGodAct(day, events);
            if (ArmanStance == 1) MaybeArmanSplits(day, events);
        }
        else if (day % 2 == 0 && day >= Nader.ProgressOf("nader-arman-cooldown"))
        {
            MaybeNaderRaisesArman(day, drought, events);
        }

        MaybeNaderRaidsVillage(day, drought, events);
    }

    // ------------------------------------------------------- raising Arman

    private void MaybeNaderRaisesArman(int day, bool drought, List<string> events)
    {
        // Nader raises a third man only when the two obvious ones are
        // not paying: crisis, hunger, an exposed or embargoed trader,
        // or a chief under pressure. In a calm village Arman is just
        // a strict farmer and not worth the money.
        double opportunity =
            (drought ? 0.35 : 0)
            + Math.Max(0, 58 - MeanVillageSatisfaction) / 40.0
            + Math.Min(0.3, Farhad.ProgressOf("pressure") * 0.06)
            + (Nader.ProgressOf("nader-evidence") >= 1 ? 0.25 : 0)
            + (NaderEmbargoActive ? 0.2 : 0)
            + (Michael.ProgressOf("plot-stage") == 1 ? 0.2 : 0);
        if (opportunity < 0.3 || Nader.Money < 25) return;
        double score = DecisionSystem.Utility(Nader,
            greed: 0.7, ambition: 0.5, corruptibility: 0.4, caution: -0.3,
            pressure: opportunity,
            relationship: RelationshipSystem.Get(Nader, "arman"));
        double chance = Math.Clamp((score - 0.85) * 0.45 + opportunity * 0.10, 0, 0.42);
        if (Uniform01() >= chance) return;
        NaderRaisesArman(day, events);
    }

    /// <summary>Nader offers real money; Arman decides for himself.</summary>
    internal void NaderRaisesArman(int day, List<string> events)
    {
        if (ArmanStance is 1 or 3) return;
        double amount = Math.Min(Nader.Money * 0.10, 12);
        if (amount < 3)
        {
            events.Add("نادر خواست آرمان را علم کند، ولی پول کافی برای خریدن یک چهره دینی نداشت");
            return;
        }
        Pay(Nader, Arman, amount);
        EventSystem.Teach(Nader, "nader-arman-funding", KnowledgeSource.Witnessed,
            1, day, "پول علم کردن آرمان را خودم دادم و خودم در چشم نیستم.");
        EventSystem.Teach(Arman, "nader-arman-funding", KnowledgeSource.Witnessed,
            1, day, "نادر پول داد تا حکومت دینی راه بیندازم؛ خودش می‌گوید سهمی نمی‌خواهد.");

        // Arman is almost incorruptible for himself, but faith, a
        // strict household and four mouths can make the same money
        // look like God's work instead of a bribe.
        double acceptScore = DecisionSystem.Utility(Arman,
            faith: 0.8, strictness: 0.5, idealism: 0.3,
            corruptibility: -0.6, caution: -0.3,
            pressure: DecisionSystem.NeedPressure(Arman) * 0.4
                      + (Arman.ProgressOf("church-cross-done") > 0 ? 0 : 0.15),
            relationship: RelationshipSystem.Get(Arman, "nader"));
        double acceptChance = Math.Clamp(0.30 + (acceptScore - 1.0) * 0.6, 0.15, 0.85);

        if (Uniform01() >= acceptChance)
        {
            Pay(Arman, Nader, amount); // the money goes back, untouched
            Arman.GoalProgressMutable["arman-stance"] = 2;
            Nader.GoalProgressMutable["nader-arman-cooldown"] = day + 14;
            RelationshipSystem.Adjust(Nader, Arman, -6);
            RelationshipSystem.Remember(Arman, day,
                "نادر خواست با پولش مرا علم کند؛ ایمان فروشی نیست و پولش را برگرداندم.");
            RelationshipSystem.Remember(Nader, day,
                "آرمان پولم را رد کرد؛ آدم مذهبی واقعی گران‌تر از آن است که فکر می‌کردم.");
            RecordEvent("arman-refuses-nader", day, "farm", "nader", "arman",
                "آرمان پول نادر را برای علم شدن رد کرد.", part: DayPart.Evening);
            events.Add("نادر خواست آرمان را با پولش چهره دینی روستا کند؛ آرمان پول را برگرداند و رد کرد");
            if (Uniform01() < 0.45)
            {
                EventSystem.Teach(Farhad, "nader-arman-funding",
                    KnowledgeSource.Told, 0.7, day,
                    "آرمان خبر آورد که نادر خواسته او را با پول علم کند.");
                Farhad.GoalProgressMutable["preparedness"] =
                    Farhad.ProgressOf("preparedness") + 1;
                events.Add("آرمان خبر پیشنهاد نادر را به فرهاد رساند؛ فرهاد آماده‌باشش را بیشتر کرد");
            }
            return;
        }

        Arman.GoalProgressMutable["arman-stance"] = 1;
        Arman.GoalProgressMutable["faith-followers"] = 4 + Uniform01() * 5;
        Arman.GoalProgressMutable["servants-of-god"] = 2 + Uniform01() * 3;
        Arman.GoalProgressMutable["faith-pressure"] = 25;
        Arman.Satisfaction = Clamp(Arman.Satisfaction + 4, 0, 100);
        RelationshipSystem.Adjust(Nader, Arman, 6);
        RelationshipSystem.Remember(Arman, day,
            "پول نادر را برای کار خدا گرفتم؛ مریم و دینا در خانه می‌مانند و روستا باید پاک شود.");
        RelationshipSystem.Remember(Nader, day,
            "آرمان را علم کردم؛ او از خدا می‌گوید و من از رانتش سود می‌برم، بی‌آنکه در چشم باشم.");
        // The preaching is public; who paid for it is not.
        RecordEvent("arman-preaching", day, "square", "arman", "farhad",
            "آرمان در میدان از حکومت دینی و پاک کردن روستا گفت و چند نفر دورش جمع شدند.",
            part: DayPart.Evening);
        events.Add($"آرمان در میدان علم شد: از حکومت دینی گفت، حدود {FaithFollowers:0} پیرو دورش جمع شد و «بندگان خدا» کنارش ایستادند؛ کسی نمی‌داند پولش از نادر است");
        Farhad.GoalProgressMutable["pressure"] = Farhad.ProgressOf("pressure") + 1;
        RelationshipSystem.Adjust(Arman, Michael, -3);
        EventSystem.Teach(Michael, "arman-preaching", KnowledgeSource.Rumor,
            0.6, day, "آرمان دارد برای خودش پیرو جمع می‌کند؛ رقیب تازه‌ای پیدا شده است.");
    }

    private void NaderFundsArman(int day, List<string> events)
    {
        double amount = Math.Min(5, Nader.Money * 0.04);
        if (amount < 0.5)
        {
            // A patron who stops paying is a patron Arman can leave.
            Arman.GoalProgressMutable["arman-split-pressure"] =
                Arman.ProgressOf("arman-split-pressure") + 1;
            return;
        }
        Pay(Nader, Arman, amount);
        Arman.GoalProgressMutable["faith-followers"] =
            Math.Min(30, FaithFollowers + 0.4);
    }

    // ------------------------------------------------- preaching and pressure

    private void ArmanSermon(int day, List<string> events)
    {
        double hunger = Math.Max(0, 58 - MeanVillageSatisfaction) / 25.0;
        double growth = hunger - FaithPressure / 70.0 + (Uniform01() - 0.45);
        double followers = Math.Clamp(FaithFollowers + growth, 0, 30);
        Arman.GoalProgressMutable["faith-followers"] = followers;
        double pressure = Math.Clamp(
            FaithPressure + followers * 0.22 - 1.6, 0, 100);
        Arman.GoalProgressMutable["faith-pressure"] = pressure;

        // The strict household becomes a public rule: Maryam and Dina
        // stay home, and women who do not keep his faith get the glare.
        PopulationGroup families = Population.Group("families");
        PopulationGroup weavers = Population.Group("weavers");
        PopulationGroup laborers = Population.Group("laborers");
        families.Satisfaction = Clamp(families.Satisfaction - pressure / 45.0, 0, 100);
        weavers.Satisfaction = Clamp(weavers.Satisfaction - pressure / 55.0, 0, 100);
        laborers.Satisfaction = Clamp(
            laborers.Satisfaction + (followers > 6 ? 0.3 : -0.2), 0, 100);
        Farhad.GoalProgressMutable["pressure"] =
            Farhad.ProgressOf("pressure") + followers / 25.0;
        RelationshipSystem.Adjust(Arman, _byId["sara"], -1);
        if (followers > 10)
        {
            Michael.GoalProgressMutable["supporters"] =
                Math.Max(0, Michael.ProgressOf("supporters") - 0.2);
            RelationshipSystem.Adjust(Arman, Michael, -2);
        }

        RecordEvent("arman-preaching", day, "square", "arman", "farhad",
            $"آرمان موعظه کرد؛ حدود {followers:0} پیرو دارد و فشار دینی روستا {pressure:0} است.",
            part: DayPart.Evening);
        events.Add(pressure > 55
            ? $"موعظه آرمان تند شد: زن‌های بی‌توجه به دین را با چشم‌غره راند و فشار دینی به {pressure:0} رسید؛ حدود {followers:0} پیرو دارد"
            : $"آرمان در میدان موعظه کرد و حدود {followers:0} پیرو دورش جمع شدند");
        if (Uniform01() < 0.35)
        {
            RecordEvent("sara-answers-arman", day, "square", "sara", "arman",
                "سارا جلوی مردم جواب آرمان را داد و گفت ایمان با زور نمی‌شود.",
                part: DayPart.Evening);
            events.Add("سارا جلوی مردم جواب موعظه آرمان را داد؛ میدان دو دسته شد");
            RelationshipSystem.Adjust(_byId["sara"], Arman, -4);
            Arman.GoalProgressMutable["faith-pressure"] =
                Math.Max(0, pressure - 3);
        }
    }

    /// <summary>The "servants of God" take grain and call it justice.</summary>
    private void ServantsOfGodAct(int day, List<string> events)
    {
        if (ServantsOfGod < 1 || Uniform01() >= 0.55) return;
        Person bahram = _byId["bahram"];
        // They take from the hoarder if there is anything hidden,
        // otherwise from the chief's emergency reserve.
        double qty;
        string sourceFa;
        if (bahram.HiddenWheat > 1)
        {
            qty = Math.Min(3, bahram.HiddenWheat);
            bahram.HiddenWheat -= qty;
            sourceFa = "انبار پنهان بهرام";
            RelationshipSystem.Adjust(Arman, bahram, -8);
        }
        else if (Farhad.InventoryMutable[Good.Wheat] > 2)
        {
            qty = Math.Min(3, Farhad.InventoryMutable[Good.Wheat]);
            Farhad.InventoryMutable[Good.Wheat] -= qty;
            sourceFa = "انبار اضطراری کدخدا";
            Farhad.GoalProgressMutable["pressure"] =
                Farhad.ProgressOf("pressure") + 1.5;
        }
        else return;

        PopulationGroup families = Population.Group("families");
        families.InventoryMutable[Good.Wheat] += qty;
        families.Satisfaction = Clamp(families.Satisfaction + 3, 0, 100);
        Arman.GoalProgressMutable["faith-followers"] =
            Math.Min(30, FaithFollowers + 1);
        Arman.GoalProgressMutable["servants-of-god"] =
            Math.Min(10, ServantsOfGod + 0.3);
        RecordEvent("servants-of-god-seize", day, "square", "arman", "farhad",
            $"«بندگان خدا» {qty:0.0} واحد گندم از {sourceFa} برداشتند و بین خانواده‌ها پخش کردند.",
            part: DayPart.Evening);
        events.Add($"«بندگان خدا»ی آرمان {qty:0.0} واحد گندم از {sourceFa} برداشتند و بین خانواده‌ها پخش کردند؛ کسی اسمش را دزدی نگذاشت");
        EventSystem.Teach(Farhad, "servants-of-god", KnowledgeSource.Told,
            0.8, day, "آدم‌های آرمان گندم برداشتند و اسمش را عدالت گذاشتند.");
        RelationshipSystem.Remember(Arman, day,
            "بندگان خدا گندم را از محتکر گرفتند و به گرسنه‌ها دادند؛ این دزدی نیست.");
    }

    /// <summary>Arman may keep the followers and leave the patron.</summary>
    private void MaybeArmanSplits(int day, List<string> events)
    {
        double splitPressure = Arman.ProgressOf("arman-split-pressure")
            + Math.Max(0, FaithFollowers - 12) * 0.06
            + (Nader.ProgressOf("nader-evidence") >= 1 ? 0.25 : 0)
            + Math.Max(0, -RelationshipSystem.Get(Arman, "nader")) / 60.0;
        if (splitPressure < 0.35 || Uniform01() >= splitPressure * 0.35) return;

        Arman.GoalProgressMutable["arman-stance"] = 3;
        Arman.GoalProgressMutable["arman-split-pressure"] = 0;
        RelationshipSystem.Adjust(Nader, Arman, -25);
        Nader.GoalProgressMutable["nader-evidence"] = 1;
        foreach (string id in new[] { "farhad", "sara" })
            EventSystem.Teach(_byId[id], "nader-arman-funding",
                KnowledgeSource.Told, 0.85, day,
                "آرمان گفت پول علم شدنش از نادر بوده و حالا از او جدا شده است.");
        RecordEvent("arman-splits-nader", day, "square", "arman", "nader",
            "آرمان از نادر جدا شد و گفت پول تاجر را دیگر نمی‌خواهد.",
            part: DayPart.Evening);
        events.Add("آرمان از نادر جدا شد: پیروان و «بندگان خدا» را نگه داشت و گفت پول تاجر طماع را دیگر نمی‌خواهد؛ راز تأمین مالی‌اش هم لو رفت");
        RelationshipSystem.Remember(Arman, day,
            "از نادر جدا شدم؛ کار خدا را با پول رانت نمی‌چرخانم.");
        RelationshipSystem.Remember(Nader, day,
            "آرمان را علم کردم و حالا خودش صاحب پیرو شده و مرا لو داد؛ این ضرر را جبران می‌کنم.");
        Nader.GoalProgressMutable["nader-arman-cooldown"] = day + 20;
    }

    // ------------------------------------------------------------- the raid

    private void MaybeNaderRaidsVillage(int day, bool drought, List<string> events)
    {
        if (day % 3 != 0 || day < Nader.ProgressOf("nader-raid-cooldown")) return;
        double grievance =
            (NaderEmbargoActive ? 0.3 : 0)
            + (Nader.ProgressOf("nader-evidence") >= 1 ? 0.3 : 0)
            + (ArmanStance == 3 ? 0.25 : 0)
            + (Player is not null
                ? Math.Max(0, -RelationshipSystem.Get(Nader, "player")) / 60.0 : 0)
            + (drought ? 0.15 : 0);
        if (grievance < 0.35 || Nader.Money < 60) return;
        double score = DecisionSystem.Utility(Nader,
            greed: 0.7, risk: 0.5, ambition: 0.5, caution: -0.4,
            pressure: grievance);
        double chance = Math.Clamp((score - 0.9) * 0.25 + grievance * 0.06, 0, 0.22);
        if (Uniform01() >= chance) return;
        NaderRaidsVillage(day, events);
    }

    /// <summary>Real money out, real defence, three different endings.</summary>
    internal void NaderRaidsVillage(int day, List<string> events)
    {
        double cost = Math.Min(35, Nader.Money * 0.25);
        if (cost < 8)
        {
            events.Add("نادر خواست مزدور و دزد به روستا بفرستد، ولی پول حمله را نداشت");
            return;
        }
        Nader.Money -= cost;
        _externalMoneyOut += cost;
        Nader.GoalProgressMutable["nader-raid-cooldown"] = day + 21;
        Nader.GoalProgressMutable["nader-mercenary"] =
            Nader.ProgressOf("nader-mercenary") + 1;

        double attack = cost / 4.0 + Uniform01() * 4
                        + (ArmanStance == 1 ? ServantsOfGod * 0.7 : 0);
        PopulationGroup farhadSoldiers = Population.Group("farhad-soldiers");
        PopulationGroup michaelSoldiers = Population.Group("michael-soldiers");
        double defence = farhadSoldiers.Count * farhadSoldiers.LoyaltyFarhad / 30.0
                         + michaelSoldiers.Count * michaelSoldiers.LoyaltyMichael / 45.0
                         + Farhad.ProgressOf("preparedness")
                         + MeanVillageSatisfaction / 25.0
                         + (ArmanStance == 3 ? ServantsOfGod * 0.8 : 0);

        int outcome;
        if (attack < defence * 0.85)
        {
            outcome = 1; // repelled
            if (farhadSoldiers.Count > 3) farhadSoldiers.Count--;
            foreach (PopulationGroup g in Population.Groups)
                g.Satisfaction = Clamp(g.Satisfaction - 2, 0, 100);
            RecordEvent("village-raid-repelled", day, "square", "nader", "farhad",
                "مزدورها و دزدها به روستا حمله کردند و سربازها دفعشان کردند.",
                part: DayPart.Evening);
            events.Add("مزدورها و دزدها شبانه به روستا حمله کردند؛ سربازهای فرهاد و مایکل دفعشان کردند، ولی یک سرباز کم شد");
            if (Uniform01() < 0.55)
            {
                EventSystem.Teach(Farhad, "nader-raid", KnowledgeSource.Told,
                    0.8, day, "اسیر حمله گفت پولشان را نادر داده است.");
                Nader.GoalProgressMutable["nader-evidence"] = 1;
                events.Add("یک اسیر حمله حرف زد: پول مزدورها را نادر داده بود؛ فسادش دوباره لو رفت");
            }
            else
            {
                EventSystem.Teach(Farhad, "nader-raid", KnowledgeSource.Suspected,
                    0.55, day, "به نادر بدگمانم که حمله کار او بوده است.");
            }
        }
        else if (attack < defence * 1.35)
        {
            outcome = 2; // looted
            double loot = 0;
            foreach (Person victim in new[] { Farhad, _byId["yusuf"], _byId["bahram"] })
            {
                double taken = Math.Min(victim.Money * 0.15, 8);
                victim.Money -= taken;
                loot += taken;
            }
            _externalMoneyOut += loot * 0.6;      // thieves keep their share
            Nader.Money += loot * 0.4;            // and Nader takes his
            _externalMoneyIn += loot * 0.4;
            double wheat = Math.Min(6, Farhad.InventoryMutable[Good.Wheat]);
            Farhad.InventoryMutable[Good.Wheat] -= wheat;
            _exported[Good.Wheat] += wheat;
            foreach (PopulationGroup g in Population.Groups)
                g.Satisfaction = Clamp(g.Satisfaction - 6, 0, 100);
            if (farhadSoldiers.Count > 3) farhadSoldiers.Count--;
            if (Player is not null)
                Player.Health = Clamp(Player.Health - 3, 0, 100);
            RecordEvent("village-raid-looted", day, "market", "nader", "farhad",
                $"مزدورها بازار را غارت کردند: {loot:0} سکه و {wheat:0.0} واحد گندم رفت.",
                part: DayPart.Evening);
            events.Add($"حمله مزدورها و دزدها بازار را غارت کرد: {loot:0} سکه و {wheat:0.0} واحد گندم از روستا رفت و رضایت مردم افتاد");
            EventSystem.Teach(Farhad, "nader-raid", KnowledgeSource.Suspected,
                0.6, day, "غارت بازار بوی پول نادر را می‌دهد، ولی مدرکی نیست.");
        }
        else
        {
            outcome = 3; // chief's house held for ransom
            double ransom = Math.Min(Farhad.Money * 0.3, 25);
            Farhad.Money -= ransom;
            _externalMoneyOut += ransom * 0.5;
            Nader.Money += ransom * 0.5;
            _externalMoneyIn += ransom * 0.5;
            Farhad.Health = Clamp(Farhad.Health - 8, 0, 100);
            Farhad.GoalProgressMutable["pressure"] =
                Farhad.ProgressOf("pressure") + 3;
            Michael.GoalProgressMutable["supporters"] =
                Math.Min(16, Michael.ProgressOf("supporters") + 0.6);
            foreach (PopulationGroup g in Population.Groups)
                g.Satisfaction = Clamp(g.Satisfaction - 10, 0, 100);
            RecordEvent("village-raid-hostage", day, "chief-house", "nader", "farhad",
                $"مزدورها خانه کدخدا را گرفتند و {ransom:0} سکه باج گرفتند.",
                part: DayPart.Evening);
            events.Add($"مزدورها خانه کدخدا را گروگان گرفتند و {ransom:0} سکه باج گرفتند؛ فرهاد زخمی و تحقیر شد و مایکل از ضعف پدرش سود برد");
            EventSystem.Teach(Farhad, "nader-raid", KnowledgeSource.Suspected,
                0.65, day, "باج‌گیرها را کسی از داخل روستا خریده بود؛ به نادر بدگمانم.");
            EventSystem.Teach(Michael, "nader-raid", KnowledgeSource.Rumor,
                0.5, day, "می‌گویند حمله به خانه پدرم کار پول نادر بوده است.");
        }
        Nader.GoalProgressMutable["nader-raid-outcome"] = outcome;
        foreach (PopulationGroup g in Population.Groups)
            g.KnownFactsMutable.Add("village-raid");
        RelationshipSystem.Remember(Nader, day,
            "مزدور و دزد به روستا فرستادم؛ سود و فشارش را حساب کرده بودم.");
    }

    // ------------------------------------------------------- dialogue entry

    /// <summary>Dialogue effects for this chain; text lives in the
    /// nader.txt / arman.txt content files.</summary>
    internal void NaderArmanDialogueEffect(string key, int day)
    {
        var events = new List<string>();
        switch (key)
        {
            case "علم-کردن-آرمان":
                NaderRaisesArman(day, events);
                break;
            case "حمله-مزدور":
                NaderRaidsVillage(day, events);
                break;
            case "هشدار-آرمان":
                // The player tells Arman he is being used; a strict,
                // faithful man may split from his patron on the spot.
                EventSystem.Teach(Arman, "nader-arman-funding",
                    KnowledgeSource.Told, 0.8, day,
                    "بازیکن گفت نادر مرا برای رانت خودش علم کرده است.");
                Arman.GoalProgressMutable["arman-split-pressure"] =
                    Arman.ProgressOf("arman-split-pressure") + 1.2;
                if (Player is not null)
                    RelationshipSystem.Adjust(Player, Arman, 4);
                if (ArmanStance == 1) MaybeArmanSplits(day, events);
                break;
        }
        foreach (string ev in events)
            RelationshipSystem.Remember(Nader, day, ev);
    }
}
