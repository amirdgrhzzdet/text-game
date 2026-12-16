namespace TextGame.Core;

/// <summary>One choice the player can pick in a conversation.</summary>
public sealed record DialogueChoice(string Id, string Text);

/// <summary>What an NPC says, and the choices offered to the player.</summary>
public sealed record DialogueScene(Person Npc, string Opening, IReadOnlyList<DialogueChoice> Choices);

/// <summary>
/// Talking to villagers. Every choice has a concrete, visible consequence:
/// relationship, money, information, memory, a commitment, an NPC changing
/// a decision, or a village-level economic/political effect.
///
/// Like real life, some people ignore you. Whether an NPC listens comes
/// from their character and situation (greed, ambition, caution, how
/// social they are, how they feel about you), never from a blind dice
/// roll. When they ignore you, the game says so honestly, the choice
/// changes nothing, and they still remember that you asked.
/// </summary>
public static class Dialogue
{
    public static string JobLabel(Job job) => job switch
    {
        Job.Farmer => "کشاورز",
        Job.Baker => "نانوا",
        Job.Miner => "معدن‌کار",
        Job.Blacksmith => "آهنگر",
        Job.Trader => "تاجر",
        Job.Chief => "کدخدا",
        Job.ChiefSon => "پسر کدخدا",
        Job.Worker => "کارگر روزمزد",
        Job.Repairer => "تعمیرکار",
        Job.Unemployed => "بیکار",
        _ => "بازیکن",
    };

    public static DialogueScene Start(GameSession session, string npcId)
    {
        Person npc = session.PersonById(npcId);
        var choices = new List<DialogueChoice>
        {
            new("ask", "از حال‌وهوای خودش و روستا بپرس"),
            new("gift", "۵ سکه به او کمک کن"),
            new("request", RequestText(npc)),
        };

        // Extra, person-specific ways to actually get through to someone.
        switch (npc.Id)
        {
            case "bahram":
                choices.Add(new("compensate", "۸ سکه جبران بده تا گندمش را زودتر بفروشد"));
                break;
            case "michael":
                choices.Add(new("support", "از جاه‌طلبی‌اش حمایت کن و قول بده در بحران کنارش باشی"));
                break;
            case "farhad":
                choices.Add(new("contribute", "۱۵ سکه به صندوق بحران روستا کمک کن"));
                break;
            case "nader":
                choices.Add(new("buyinfo", "۳ سکه بده و خبر بازار را از او بخر"));
                break;
            case "yusuf" when session.Commitment is null:
                choices.Add(new("quest", "قول بده در چند روز آینده از نانوایی او خرید کنی"));
                break;
        }

        choices.Add(new("leave", "خداحافظی کن"));
        return new DialogueScene(npc, Opening(session, npc), choices);
    }

    public static string Choose(GameSession session, string npcId, string choiceId)
    {
        Person npc = session.PersonById(npcId);
        Person player = session.Player;
        int day = session.CurrentDay;
        double relationship = RelationshipSystem.Get(player, npc.Id);

        string result = choiceId switch
        {
            "leave" => $"{npc.Name} سر تکان داد و به کارش برگشت.",
            "ask" => Ask(session, npc, relationship),
            "gift" => Gift(session, npc),
            "request" => Request(session, npc, relationship),
            "compensate" => CompensateBahram(session, npc),
            "support" => SupportMichael(session, npc),
            "contribute" => ContributeToFund(session, npc),
            "buyinfo" => BuyInfo(session, npc),
            "quest" => AcceptQuest(session, npc),
            _ => "این انتخاب شناخته نشد.",
        };

        if (choiceId != "leave")
        {
            RelationshipSystem.Remember(player, day, $"با {npc.Name} صحبت کردم.");
            session.Log($"با {npc.Name} ({JobLabel(npc.Job)}) صحبت کردی.");
        }
        return result;
    }

    // ---------------------------------------------------------------- opening

    private static string Opening(GameSession session, Person npc)
    {
        double relationship = RelationshipSystem.Get(session.Player, npc.Id);
        string greeting = relationship switch
        {
            >= 15 => $"{npc.Name} با لبخند جلو آمد: «سلام رفیق!»",
            >= 5 => $"{npc.Name} سر تکان داد: «سلام.»",
            > -5 => $"{npc.Name} با کنجکاوی نگاهت کرد: «سلام، غریبه.»",
            _ => $"{npc.Name} اخم کرد: «باز تو؟»",
        };

        string situation = npc.Id switch
        {
            "yusuf" => $"در نانوایی {npc.Inventory[Good.Bread]:0.0} نان و {npc.Inventory[Good.Wheat]:0.0} واحد گندم دارد.",
            "bahram" => $"انبارش {npc.Inventory[Good.Wheat]:0.0} واحد گندم دارد و چشمش به قیمت‌هاست.",
            "sara" or "arman" => $"در مزرعه کار می‌کند و {npc.Inventory[Good.Wheat]:0.0} واحد گندم ذخیره دارد.",
            "farhad" => $"رضایت میانگین روستا {session.MeanSatisfaction:0.0} است و او نگران آینده است.",
            "michael" => "با غرور ایستاده و از مدیریت پدرش ناراضی به نظر می‌رسد.",
            "nader" => $"در مغازه‌اش {npc.Inventory[Good.Iron]:0.0} واحد آهن دارد و دنبال سود است.",
            "rostam" or "kaveh" => $"از معدن برگشته؛ سلامت ابزارش {npc.ToolHealth:0} از ۱۰۰ است.",
            "davud" => $"در آهنگری {npc.Inventory[Good.Iron]:0.0} واحد آهن و {npc.Inventory[Good.Tools]:0.0} ابزار دارد.",
            "amirhossein" => "دنبال کار می‌گردد و کمی نگران خرج روزانه‌اش است.",
            _ => $"رضایتش {npc.Satisfaction:0.0} از ۱۰۰ است.",
        };
        return $"{greeting}\n{situation}";
    }

    private static string RequestText(Person npc) => npc.Id switch
    {
        "bahram" => "از او بخواه در خشکسالی گندمش را احتکار نکند",
        "michael" => "از او بخواه در بحران از پدرش انتقاد نکند",
        "farhad" => "از او بخواه گندم بحران را زودتر وارد کند",
        "nader" => "از او خبر بازار و تخفیف بخواه",
        "yusuf" => "از او نان ارزان‌تر بخواه",
        "amirhossein" => "به او قول کار و کمک بده",
        _ => "از او راهنمایی و کمک بخواه",
    };

    // ---------------------------------------------------------------- choices

    private static string Ask(GameSession session, Person npc, double relationship)
    {
        // A reserved or miserable person may simply brush you off.
        if ((npc.Traits.Social < 45 && relationship < 10) || npc.Satisfaction < 35)
        {
            RelationshipSystem.Remember(npc, session.CurrentDay,
                "بازیکن از حالم پرسید؛ حوصله نداشتم و پشت گوش انداختم.");
            return $"{npc.Name} شانه بالا انداخت: «چیزی نیست، کار دارم.»\n" +
                   "(حرفت را پشت گوش انداخت؛ چیزی عوض نشد، ولی یادش ماند که پرسیدی.)";
        }

        RelationshipSystem.Adjust(session.Player, npc, 2);
        RelationshipSystem.Remember(npc, session.CurrentDay, "بازیکن از حالم پرسید و گوش داد.");
        string info = npc.Id switch
        {
            "yusuf" => $"«قیمت نان الان {session.Prices[Good.Bread]:0.00} سکه است. اگر گندم کم شود، نان گران‌تر می‌شود.»",
            "farhad" => $"«روستا {session.Stock(Good.Wheat):0.0} واحد گندم دارد. در بحران از بیرون گندم می‌آورم، ولی گران است.»",
            "michael" => "«پدرم پیر شده و تصمیم‌هایش کند است. روستا به مدیریت تازه نیاز دارد.»",
            "nader" => $"«آهن را {session.Prices[Good.Iron]:0.00} سکه می‌خرند. هر که زودتر بفهمد، سود می‌کند.»",
            "sara" => "«اگر باران نیاید، محصول ما نصف می‌شود. آن وقت نان هم گران می‌شود.»",
            "amirhossein" => "«کار ثابت ندارم؛ کدخدا برای کارهای عمومی مزد کمی می‌دهد.»",
            _ => $"«رضایتم {npc.Satisfaction:0.0} از ۱۰۰ است. زندگی روستا به نان و قیمتش گره خورده.»",
        };
        return $"{npc.Name} گفت: {info}\n(اطلاعات گرفتی؛ رابطه +۲)";
    }

    private static string Gift(GameSession session, Person npc)
    {
        if (!session.Simulation.TryPlayerGiveMoney(npc, 5))
            return "پولت برای کمک ۵ سکه‌ای کافی نیست. (هیچ تغییری نکرد.)";

        double gain = npc.Traits.Greed >= 70 ? 8 : npc.Traits.Social >= 70 ? 6 : 4;
        npc.Satisfaction = Math.Clamp(npc.Satisfaction + 1, 0, 100);
        RelationshipSystem.Adjust(session.Player, npc, gain);
        RelationshipSystem.Remember(npc, session.CurrentDay, "بازیکن ۵ سکه به من کمک کرد؛ یادم می‌ماند.");
        session.Log($"به {npc.Name} ۵ سکه کمک کردی.");
        return $"{npc.Name} پول را گرفت و تشکر کرد. حالا {session.Player.Money:0.00} سکه داری.\n" +
               $"(پول -۵؛ رابطه +{gain:0})";
    }

    private static string Request(GameSession session, Person npc, double relationship)
    {
        int day = session.CurrentDay;
        switch (npc.Id)
        {
            // Greedy: a plain request changes nothing. He hears, and ignores.
            case "bahram" when relationship < 25:
                RelationshipSystem.Adjust(session.Player, npc, -1);
                RelationshipSystem.Remember(npc, day,
                    "بازیکن گفت گندم را احتکار نکنم؛ گوش ندادم، سود خودم مهم‌تر است.");
                return "بهرام خندید: «گندم خودم است؛ هر وقت گران‌تر شد می‌فروشم.»\n" +
                       "(پشت گوش انداخت؛ تصمیمش عوض نشد و رابطه -۱ شد، ولی حرفت یادش ماند.)";
            case "bahram":
                session.Simulation.PersuadeBahramToSellMore();
                RelationshipSystem.Remember(npc, day, "به خاطر بازیکن قبول کردم گندم را زودتر بفروشم.");
                return "بهرام مکث کرد: «چون تو می‌گویی، باشد؛ کمتر نگه می‌دارم.»\n" +
                       "(تصمیمش عوض شد: در خشکسالی گندم بیشتری به نانوا می‌فروشد.)";

            // Ambitious: criticism is his ladder; words alone do not stop him.
            case "michael" when relationship < 20:
                RelationshipSystem.Remember(npc, day,
                    "بازیکن گفت از پدرم انتقاد نکنم؛ پشت گوش انداختم.");
                return "مایکل با غرور گفت: «کسی جلوی حرف حق را نمی‌گیرد.»\n" +
                       "(پشت گوش انداخت؛ در بحران باز هم از پدرش انتقاد می‌کند. فقط یادش ماند که گفتی.)";
            case "michael":
                session.Simulation.CalmMichaelUntil(day + 10);
                RelationshipSystem.Remember(npc, day, "به خاطر بازیکن مدتی انتقاد علنی نمی‌کنم.");
                return "مایکل آرام‌تر شد: «باشد، مدتی صبر می‌کنم.»\n" +
                       "(تصمیمش عوض شد: تا ۱۰ روز آینده در بحران انتقاد علنی نمی‌کند.)";

            // Cautious chief: polite words, no action, unless you help fund it.
            case "farhad":
                RelationshipSystem.Remember(npc, day,
                    "بازیکن خواست گندم بحران را زودتر بیاورم؛ گفتم صبر کنیم.");
                return "فرهاد آرام گفت: «عجله نکنیم؛ ببینیم باران چه می‌شود.»\n" +
                       "(حرفت را شنید ولی کاری نکرد؛ تصمیمش عوض نشد، فقط یادش ماند.)";

            // Greedy trader: information has a price.
            case "nader" when relationship < 15:
                RelationshipSystem.Remember(npc, day,
                    "بازیکن خبر بازار خواست؛ مجانی نمی‌دهم.");
                return "نادر لبخند زد: «خبر خوب مجانی نیست، رفیق.»\n" +
                       "(پشت گوش انداخت؛ چیزی نگفت و چیزی عوض نشد، ولی یادش ماند.)";
            case "nader":
                RelationshipSystem.Remember(npc, day, "به بازیکن خبر بازار دادم.");
                return $"نادر آهسته گفت: «موجودی گندم روستا {session.Stock(Good.Wheat):0.0} واحد است؛ " +
                       "اگر کم شود، اول من می‌خرم.»\n(اطلاعات گرفتی.)";

            case "yusuf" when relationship < 15:
                RelationshipSystem.Remember(npc, day, "بازیکن نان ارزان‌تر خواست؛ قبول نکردم.");
                return "یوسف گفت: «قیمت نان دست من نیست؛ گندم گران است.»\n" +
                       "(قبول نکرد؛ چیزی عوض نشد، ولی یادش ماند.)";
            case "yusuf" when npc.Inventory[Good.Bread] >= 1:
                npc.Inventory[Good.Bread] -= 1;
                session.Player.Inventory[Good.Bread] += 1;
                RelationshipSystem.Remember(npc, day, "به بازیکن یک نان مهمان کردم.");
                return "یوسف یک نان به تو داد: «این یکی مهمان من.»\n(یک نان گرفتی.)";
            case "yusuf":
                return "یوسف گفت: «نانم تمام شده؛ فردا بیا.» (چیزی عوض نشد.)";

            case "amirhossein":
                RelationshipSystem.Adjust(session.Player, npc, 5);
                npc.Satisfaction = Math.Clamp(npc.Satisfaction + 2, 0, 100);
                RelationshipSystem.Remember(npc, day, "بازیکن قول کمک و کار داد؛ امیدوار شدم.");
                return "امیرحسین امیدوار شد: «ممنون؛ اگر کاری بود خبرم کن.»\n(رابطه +۵؛ رضایت او بیشتر شد.)";

            default:
                if (npc.Traits.Social >= 60 || relationship >= 10)
                {
                    RelationshipSystem.Adjust(session.Player, npc, 3);
                    RelationshipSystem.Remember(npc, day, "بازیکن از من راهنمایی خواست و گوش داد.");
                    return $"{npc.Name} راهنمایی‌ات کرد: «مراقب قیمت نان باش؛ همه‌چیز از آن شروع می‌شود.»\n(اطلاعات گرفتی؛ رابطه +۳)";
                }
                RelationshipSystem.Remember(npc, day, "بازیکن کمک خواست؛ حوصله نداشتم.");
                return $"{npc.Name} گفت: «الان وقت ندارم.»\n(پشت گوش انداخت؛ چیزی عوض نشد، ولی یادش ماند.)";
        }
    }

    private static string CompensateBahram(GameSession session, Person npc)
    {
        if (session.HasDone("compensate-bahram"))
            return "بهرام گفت: «قرارمان همان بود؛ دیگر جبران نمی‌خواهد.» (چیزی عوض نشد.)";
        if (!session.Simulation.TryPlayerGiveMoney(npc, 8))
            return "پولت برای جبران ۸ سکه‌ای کافی نیست. (هیچ تغییری نکرد.)";
        session.MarkDone("compensate-bahram");
        session.Simulation.PersuadeBahramToSellMore();
        RelationshipSystem.Adjust(session.Player, npc, 3);
        RelationshipSystem.Remember(npc, session.CurrentDay,
            "بازیکن جبران داد؛ قبول کردم گندم را زودتر بفروشم.");
        session.Log("به بهرام ۸ سکه جبران دادی تا گندمش را زودتر بفروشد.");
        return "بهرام پول را شمرد: «این شد حرف حساب. کمتر نگه می‌دارم.»\n" +
               "(پول -۸؛ رابطه +۳؛ تصمیمش عوض شد: در خشکسالی گندم بیشتری به نانوا می‌فروشد و فشار روی قیمت نان کمتر می‌شود.)";
    }

    private static string SupportMichael(GameSession session, Person npc)
    {
        if (session.HasDone("support-michael"))
            return "مایکل گفت: «حمایتت یادم هست؛ همان قول کافی است.» (چیزی عوض نشد.)";
        session.MarkDone("support-michael");
        session.Simulation.CalmMichaelUntil(session.CurrentDay + 10);
        RelationshipSystem.Adjust(session.Player, npc, 8);
        RelationshipSystem.Adjust(session.Player, session.PersonById("farhad"), -2);
        RelationshipSystem.Remember(npc, session.CurrentDay,
            "بازیکن از من حمایت کرد؛ مدتی انتقاد علنی نمی‌کنم.");
        session.Log("از مایکل حمایت کردی و قول دادی در بحران کنارش باشی.");
        return "مایکل خوشحال شد: «پس تو طرف منی. مدتی صبر می‌کنم و حرف نمی‌زنم.»\n" +
               "(رابطه با مایکل +۸؛ فرهاد این حمایت را شنید و رابطه‌اش با تو -۲ شد؛ " +
               "مایکل تا ۱۰ روز آینده در بحران انتقاد علنی نمی‌کند.)";
    }

    private static string ContributeToFund(GameSession session, Person npc)
    {
        if (session.HasDone("contribute-fund"))
            return "فرهاد گفت: «کمکت رسید و صندوق آماده است؛ دیگر لازم نیست.» (چیزی عوض نشد.)";
        if (!session.Simulation.TryPlayerGiveMoney(npc, 15))
            return "پولت برای کمک ۱۵ سکه‌ای کافی نیست. (هیچ تغییری نکرد.)";
        session.MarkDone("contribute-fund");
        session.Simulation.ChiefImportsEarlier();
        RelationshipSystem.Adjust(session.Player, npc, 8);
        RelationshipSystem.Remember(npc, session.CurrentDay,
            "بازیکن ۱۵ سکه به صندوق بحران داد؛ گندم را زودتر وارد می‌کنم.");
        session.Log("۱۵ سکه به صندوق بحران روستا کمک کردی.");
        return "فرهاد جدی شد: «با این کمک، در خشکسالی زودتر گندم وارد می‌کنم.»\n" +
               "(پول -۱۵؛ رابطه +۸؛ اثر اقتصادی و سیاسی: واردات گندم بحران زودتر شروع می‌شود.)";
    }

    private static string BuyInfo(GameSession session, Person npc)
    {
        if (!session.Simulation.TryPlayerGiveMoney(npc, 3))
            return "پولت برای خرید خبر کافی نیست. (هیچ تغییری نکرد.)";
        RelationshipSystem.Adjust(session.Player, npc, 2);
        RelationshipSystem.Remember(npc, session.CurrentDay, "بازیکن خبر بازار را از من خرید.");
        session.Log("از نادر خبر بازار خریدی.");
        return $"نادر گفت: «گندم روستا {session.Stock(Good.Wheat):0.0} واحد است و قیمت نان {session.Prices[Good.Bread]:0.00} سکه. " +
               "در خشکسالی اول گندم کم می‌شود، بعد نان گران.»\n(پول -۳؛ اطلاعات گرفتی؛ رابطه +۲)";
    }

    private static string AcceptQuest(GameSession session, Person npc)
    {
        int deadline = session.CurrentDay + 4;
        session.StartCommitment(new Commitment
        {
            GiverId = npc.Id,
            Title = "خرید ۴ نان از نانوایی یوسف",
            Description = "یوسف نگران فروش نانوایی است؛ قول دادی در چند روز آینده مجموعاً ۴ نان از او بخری.",
            Target = 4,
            DeadlineDay = deadline,
        });
        RelationshipSystem.Adjust(session.Player, npc, 3);
        RelationshipSystem.Remember(npc, session.CurrentDay,
            $"بازیکن قول داد تا پایان روز {deadline} چهار نان از من بخرد.");
        return $"یوسف خوشحال شد: «قولت را یادم می‌ماند؛ تا پایان روز {deadline} چهار نان از من بخر.»\n" +
               "(تعهد ثبت شد؛ پیشرفت و نتیجه‌اش را در دفتر اقدامات می‌بینی. رابطه +۳)";
    }
}
