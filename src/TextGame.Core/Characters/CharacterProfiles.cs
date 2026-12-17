namespace TextGame.Core;

/// <summary>
/// Who each villager is underneath the job: temperament, goals, needs,
/// family obligations and land. This is core data, not dialogue: the
/// daily decision scoring reads it, so the same drought makes Arman
/// store for his children, Bahram fill his secret cellar, Sara share,
/// Nader fund Michael and Farhad refuse a bribe. Ids are stable;
/// Persian labels are display text only.
/// </summary>
public static class CharacterProfiles
{
    public sealed record Profile(
        Temperament Temperament,
        string[] GoalIds,
        string[] NeedIds,
        Dependent[] Dependents,
        int HouseholdMouths,
        double LandFactor);

    private static readonly Dictionary<string, Profile> ById = new()
    {
        // Arman: cautious, responsible, fiercely protective of family and
        // his father's land, extreme medieval-Christian religiosity,
        // strict with his household. Wife Maryam, children Dina and
        // Daniel — dependents for now, not full NPCs. Goals: keep the
        // land, store wheat, feed his family, buy a church cross.
        ["arman"] = new(
            new Temperament(Pride: 70, Faith: 95, Strictness: 90, Idealism: 55,
                Talkative: 30, Corruptibility: 5, Loyalty: 85),
            ["keep-family-land", "feed-family", "church-cross", "wheat-reserve"],
            ["food", "tools", "water", "seed", "family-safety"],
            [new Dependent("مریم", "همسر"), new Dependent("دینا", "دختر"), new Dependent("دنیل", "پسر")],
            HouseholdMouths: 4, LandFactor: 0.96),

        // Sara: hardworking, social, idealist, talkative. Expanding her
        // farm, helping neighbours, and talking — news moves through her.
        ["sara"] = new(
            new Temperament(Pride: 45, Faith: 50, Strictness: 35, Idealism: 85,
                Talkative: 90, Corruptibility: 10, Loyalty: 75),
            ["expand-farm", "help-neighbours"],
            ["food", "tools", "seed"],
            [], HouseholdMouths: 1, LandFactor: 0.98),

        // Bahram: risk-taking, ambitious, greedy, a hoarder. Inherited
        // the village's largest farm and livestock from his father and
        // dug a secret cellar under his house that nobody knows about;
        // hoarded stock goes there. Wealth through hoarding and high
        // prices — theft and killing are not his way — but his money
        // can back one person or move against another.
        ["bahram"] = new(
            new Temperament(Pride: 65, Faith: 25, Strictness: 40, Idealism: 10,
                Talkative: 45, Corruptibility: 60, Loyalty: 30),
            ["get-rich", "hoard-in-cellar", "buy-influence"],
            ["food", "tools", "seed", "secrecy"],
            [], HouseholdMouths: 1, LandFactor: 1.12),

        // Yusuf: orderly and economical; keep the bakery alive and
        // profitable. No wheat, no bread — his whole life hangs on that.
        ["yusuf"] = new(
            new Temperament(Pride: 55, Faith: 45, Strictness: 70, Idealism: 35,
                Talkative: 40, Corruptibility: 25, Loyalty: 60),
            ["keep-bakery", "bakery-profit"],
            ["food", "wheat", "fuel", "baking-tools"],
            [], HouseholdMouths: 1, LandFactor: 1.0),

        // Rostam: hardworking, quiet, depends on a quality tool.
        ["rostam"] = new(
            new Temperament(Pride: 60, Faith: 40, Strictness: 55, Idealism: 40,
                Talkative: 15, Corruptibility: 15, Loyalty: 70),
            ["iron-reserve", "quality-tool"],
            ["food", "tools", "wages"],
            [], HouseholdMouths: 1, LandFactor: 1.0),

        // Kaveh: impatient, risk-taking, wants more income and a cheaper
        // tool. If tools get far too expensive, the pressure can turn
        // into betraying his friend and stealing Rostam's tool.
        ["kaveh"] = new(
            new Temperament(Pride: 55, Faith: 30, Strictness: 25, Idealism: 30,
                Talkative: 60, Corruptibility: 55, Loyalty: 35),
            ["more-income", "cheap-tool"],
            ["food", "tools"],
            [], HouseholdMouths: 1, LandFactor: 1.0),

        // Davud: precise perfectionist; quality tools, and when iron is
        // scarce his prices rise — which is exactly what squeezes Kaveh.
        ["davud"] = new(
            new Temperament(Pride: 75, Faith: 45, Strictness: 80, Idealism: 60,
                Talkative: 30, Corruptibility: 20, Loyalty: 55),
            ["quality-tools", "smithy-profit"],
            ["food", "iron", "fuel"],
            [], HouseholdMouths: 1, LandFactor: 1.0),

        // Nader: opportunist, clever, backstabbing, flatters power — not
        // only the village chief; he has contacts in several villages
        // and towns, comes and goes, and has made this village his
        // monopoly. He wants Farhad replaced by Michael, because
        // Michael is a rent-giver who will pay him back in favours.
        ["nader"] = new(
            new Temperament(Pride: 60, Faith: 15, Strictness: 30, Idealism: 5,
                Talkative: 75, Corruptibility: 90, Loyalty: 10),
            ["grow-capital", "village-monopoly", "install-michael"],
            ["food", "capital", "contacts"],
            [], HouseholdMouths: 1, LandFactor: 1.0),

        // Farhad: conservative, managerial, perfectionist, rule-bound,
        // religious, cannot tolerate corruption — but his hands are
        // being tied by Nader's pressure and the danger from his son.
        // He knows exactly what Michael wants.
        ["farhad"] = new(
            new Temperament(Pride: 70, Faith: 80, Strictness: 85, Idealism: 70,
                Talkative: 40, Corruptibility: 3, Loyalty: 80),
            ["village-peace", "stop-corruption", "contain-michael"],
            ["food", "people-satisfaction", "order"],
            [], HouseholdMouths: 1, LandFactor: 1.0),

        // Michael: pampered, very proud, decent at accounts and the
        // sword. Power transferred from father to himself at any price:
        // gathers people and soldiers, smears his father while polishing
        // himself, blames him in a crisis, hoards wealth, exaggerates a
        // crisis or helps one along.
        ["michael"] = new(
            new Temperament(Pride: 98, Faith: 20, Strictness: 35, Idealism: 5,
                Talkative: 65, Corruptibility: 85, Loyalty: 10),
            ["take-power", "gather-supporters", "smear-father", "hoard-wealth"],
            ["escape-fathers-shadow", "recognition", "food"],
            [], HouseholdMouths: 1, LandFactor: 1.0),

        // Mina: social, active day worker; work and savings, and she
        // will weigh even a risky job offer. Helps farming, carries
        // goods, friend of Esmail.
        ["mina"] = new(
            new Temperament(Pride: 40, Faith: 45, Strictness: 30, Idealism: 55,
                Talkative: 80, Corruptibility: 30, Loyalty: 70),
            ["find-work", "save-money"],
            ["food", "work"],
            [], HouseholdMouths: 1, LandFactor: 1.0),

        // Esmail: calm, experienced repairer; a stable life, light work,
        // simple repairs and carrying, less physical output at 60.
        ["esmail"] = new(
            new Temperament(Pride: 50, Faith: 65, Strictness: 50, Idealism: 60,
                Talkative: 55, Corruptibility: 10, Loyalty: 80),
            ["stable-life", "keep-tools-working"],
            ["food", "light-work"],
            [], HouseholdMouths: 1, LandFactor: 1.0),

        // Amirhossein: curious, ambitious, unemployed. A job and
        // financial independence; he may learn a skill or leave the
        // village. His interest in learning from Sara is one-sided.
        ["amirhossein"] = new(
            new Temperament(Pride: 55, Faith: 40, Strictness: 30, Idealism: 65,
                Talkative: 60, Corruptibility: 35, Loyalty: 45),
            ["find-job", "learn-from-sara", "independence"],
            ["food", "work", "skill"],
            [], HouseholdMouths: 1, LandFactor: 1.0),
    };

    /// <summary>Applies the profile to a freshly created person.</summary>
    public static void Apply(Person person)
    {
        if (!ById.TryGetValue(person.Id, out Profile? profile)) return;
        person.Temperament = profile.Temperament;
        person.GoalIds = profile.GoalIds;
        person.NeedIds = profile.NeedIds;
        person.Dependents = profile.Dependents;
        person.HouseholdMouths = profile.HouseholdMouths;
        person.LandFactor = profile.LandFactor;
    }

    /// <summary>Short Persian label for a goal id, for display only.</summary>
    public static string GoalLabelFa(string goalId) => goalId switch
    {
        "keep-family-land" => "حفظ زمین پدری و خانواده",
        "feed-family" => "سیر کردن زن و بچه‌ها",
        "church-cross" => "خرید صلیب کلیسا",
        "wheat-reserve" => "ذخیره گندم",
        "expand-farm" => "توسعه مزرعه",
        "help-neighbours" => "کمک به همسایه‌ها",
        "get-rich" => "ثروتمند شدن",
        "hoard-in-cellar" => "احتکار پنهانی",
        "buy-influence" => "خریدن نفوذ با پول",
        "keep-bakery" => "حفظ نانوایی",
        "bakery-profit" => "سود نانوایی",
        "iron-reserve" => "ذخیره آهن",
        "quality-tool" => "ابزار باکیفیت",
        "more-income" => "درآمد بیشتر",
        "cheap-tool" => "ابزار ارزان‌تر",
        "quality-tools" => "ابزار باکیفیت",
        "smithy-profit" => "سود آهنگری",
        "grow-capital" => "افزایش سرمایه",
        "village-monopoly" => "انحصار روستا",
        "install-michael" => "نشاندن مایکل جای فرهاد",
        "village-peace" => "حفظ آرامش روستا",
        "stop-corruption" => "جلوگیری از فساد",
        "contain-michael" => "مهار مایکل",
        "take-power" => "گرفتن قدرت از پدر",
        "gather-supporters" => "جمع کردن آدم و سرباز",
        "smear-father" => "بدنام کردن پدر",
        "hoard-wealth" => "مال‌اندوزی",
        "find-work" => "پیدا کردن کار",
        "save-money" => "پس‌انداز",
        "stable-life" => "زندگی باثبات",
        "keep-tools-working" => "سالم نگه داشتن ابزارها",
        "find-job" => "پیدا کردن شغل",
        "learn-from-sara" => "یادگیری از سارا",
        "independence" => "استقلال مالی",
        _ => goalId,
    };
}
