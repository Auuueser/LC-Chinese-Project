using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace V81TestChn;

// Pure input rules. Targets are resolved against this terminal's live keywords;
// aliases never mutate TerminalKeyword assets or bypass its purchase/route flow.
internal sealed class TerminalInputRules
{
    internal enum ConfirmationKind
    {
        Generic,
        Purchase,
        Route
    }

    internal enum EntryKind
    {
        Command,
        Item,
        Suit,
        Furniture,
        Bestiary,
        StoryLog,
        Destination
    }

    internal readonly struct AliasDefinition
    {
        internal readonly string English;
        internal readonly string Chinese;
        internal readonly string Pinyin;
        internal readonly string ExtraInitials;
        internal readonly EntryKind Kind;
        internal readonly bool AutoInitials;

        internal AliasDefinition(
            string english,
            string chinese,
            string pinyin,
            EntryKind kind,
            string extraInitials = "",
            bool autoInitials = true)
        {
            English = english;
            Chinese = chinese;
            Pinyin = pinyin;
            ExtraInitials = extraInitials;
            Kind = kind;
            AutoInitials = autoInitials;
        }
    }

    // Spaced pinyin allows deterministic full-pinyin + initial-abbreviation generation
    // from one source of truth, eliminating drift between Chinese aliases and initials.
    internal static readonly AliasDefinition[] Definitions =
    {
        // Core commands
        new("help", "帮助|命令", "bang zhu|ming ling", EntryKind.Command),
        new("moons", "星球|卫星|目的地", "xing qiu|wei xing|mu di di", EntryKind.Command),
        new("store", "商店|商城", "shang dian|shang cheng", EntryKind.Command),
        new("bestiary", "图鉴|生物图鉴", "tu jian|sheng wu tu jian", EntryKind.Command),
        new("storage", "仓库|存储|储存", "cang ku|cun chu|chu cun", EntryKind.Command),
        new("other", "其他", "qi ta", EntryKind.Command),
        new("scan", "扫描", "sao miao", EntryKind.Command),
        new("view monitor", "监控|查看监控|开关监控|打开监控|关闭监控", "jian kong|cha kan jian kong|kai guan jian kong|da kai jian kong|guan bi jian kong", EntryKind.Command),
        new("buy", "购买|买|订购", "gou mai|mai|ding gou", EntryKind.Command),
        // Avoid registering 'xq' on info so bare 'xq' stays unambiguously 'moons'.
        new("info", "信息|详情|介绍", "xin xi|xiang qing|jie shao", EntryKind.Command, extraInitials: "xx|js", autoInitials: false),
        // Avoid registering 'ck' on view so bare 'ck' stays unambiguously 'storage'.
        new("view", "查看|阅读", "cha kan|yue du", EntryKind.Command, extraInitials: "yd", autoInitials: false),
        new("confirm", "确认|确定", "que ren|que ding", EntryKind.Command),
        new("deny", "取消|否认", "qu xiao|fou ren", EntryKind.Command),
        new("switch", "切换", "qie huan", EntryKind.Command),
        new("ping", "鸣笛", "ming di", EntryKind.Command),
        new("flash", "闪光", "shan guang", EntryKind.Command),
        new("transmit", "发送|发报", "fa song|fa bao", EntryKind.Command),
        new("sigurd", "日志|西格德", "ri zhi|xi ge de", EntryKind.Command),

        // Store items, tools, kits & vehicle
        new("flashlight", "手电筒|手电|小手电", "shou dian tong|shou dian|xiao shou dian", EntryKind.Item),
        new("proflashlight", "专业手电筒|专业手电|强光手电筒|强光手电|大手电", "zhuan ye shou dian tong|zhuan ye shou dian|qiang guang shou dian tong|qiang guang shou dian|da shou dian", EntryKind.Item),
        new("walkietalkie", "对讲机|对讲", "dui jiang ji|dui jiang", EntryKind.Item),
        new("shovel", "铲子|铁铲", "chan zi|tie chan", EntryKind.Item),
        new("lockpicker", "开锁器|开锁", "kai suo qi|kai suo", EntryKind.Item),
        new("stungrenade", "眩晕手雷|震撼手雷|闪光弹|闪爆手雷|手雷", "xuan yun shou lei|zhen han shou lei|shan guang dan|shan bao shou lei|shou lei", EntryKind.Item),
        new("boombox", "音响|音箱", "yin xiang", EntryKind.Item),
        new("inhalant", "吸入剂|TZP吸入剂|TZP|笑气", "xi ru ji|tzp xi ru ji|tzp|xiao qi", EntryKind.Item, extraInitials: "xrj", autoInitials: false),
        new("zapgun", "电击枪|电枪", "dian ji qiang|dian qiang", EntryKind.Item),
        new("jetpack", "喷气背包|背包", "pen qi bei bao|bei bao", EntryKind.Item),
        new("extensionladder", "伸缩梯|延长梯|梯子", "shen suo ti|yan chang ti|ti zi", EntryKind.Item),
        new("radarbooster", "雷达增幅器|雷达", "lei da zeng fu qi|lei da", EntryKind.Item, extraInitials: "ldzfq", autoInitials: false),
        new("spraypaint", "喷漆|喷漆罐", "pen qi|pen qi guan", EntryKind.Item),
        new("weedkiller", "除草剂|除草", "chu cao ji|chu cao", EntryKind.Item, extraInitials: "ccj", autoInitials: false),
        new("beltbag", "腰包", "yao bao", EntryKind.Item),
        new("cruiser", "巡航车|公司巡航车|巡洋车|货车", "xun hang che|gong si xun hang che|xun yang che|huo che", EntryKind.Item),
        new("survival kit", "生存套装", "sheng cun tao zhuang", EntryKind.Item),

        // Store suits
        new("green suit", "绿色套装|绿套装", "lv se tao zhuang|lu se tao zhuang|lv tao zhuang", EntryKind.Suit),
        new("hazard suit", "防危套装|防护套装", "fang wei tao zhuang|fang hu tao zhuang", EntryKind.Suit),
        new("pajama suit", "睡衣套装|睡衣", "shui yi tao zhuang|shui yi", EntryKind.Suit, extraInitials: "sytz", autoInitials: false),
        new("purple", "紫色套装|紫套装", "zi se tao zhuang|zi tao zhuang", EntryKind.Suit),
        new("bunny", "兔子套装|兔子装", "tu zi tao zhuang|tu zi zhuang", EntryKind.Suit),
        new("bee", "蜜蜂套装|蜂服", "mi feng tao zhuang|feng fu", EntryKind.Suit),

        // Ship upgrades & furniture
        new("teleporter", "传送器", "chuan song qi", EntryKind.Furniture),
        new("inverseteleporter", "逆向传送器|反向传送器", "ni xiang chuan song qi|fan xiang chuan song qi", EntryKind.Furniture),
        new("signaltranslator", "信号文本转换器|信号转换器|信号翻译器", "xin hao wen ben zhuan huan qi|xin hao zhuan huan qi|xin hao fan yi qi", EntryKind.Furniture),
        new("loudhorn", "扬声喇叭|高音号角|响亮喇叭|号角", "yang sheng la ba|gao yin hao jiao|xiang liang la ba|hao jiao", EntryKind.Furniture),
        new("table", "桌子家具|桌子", "zhuo zi jia ju|zhuo zi", EntryKind.Furniture),
        new("romantictable", "浪漫小桌|浪漫桌", "lang man xiao zhuo|lang man zhuo", EntryKind.Furniture),
        new("cozylights", "温馨灯串|暖光灯串|温馨灯光", "wen xin deng chuan|nuan guang deng chuan|wen xin deng guang", EntryKind.Furniture),
        new("shower", "淋浴器|淋浴设施|淋浴", "lin yu qi|lin yu she shi|lin yu", EntryKind.Furniture),
        new("toilet", "马桶", "ma tong", EntryKind.Furniture),
        new("television", "电视机|电视", "dian shi ji|dian shi", EntryKind.Furniture),
        new("cupboard", "橱柜", "chu gui", EntryKind.Furniture),
        new("bunkbeds", "上下铺|双层床", "shang xia pu|shuang ceng chuang", EntryKind.Furniture),
        new("filecabinet", "文件柜", "wen jian gui", EntryKind.Furniture),
        new("light switch", "电灯开关|灯光开关", "dian deng kai guan|deng guang kai guan", EntryKind.Furniture),
        new("sofachair", "沙发椅", "sha fa yi", EntryKind.Furniture),
        new("recordplayer", "唱片机", "chang pian ji", EntryKind.Furniture),
        new("discoball", "迪斯科球", "di si ke qiu", EntryKind.Furniture),
        new("welcomemat", "门口地垫|迎宾垫", "men kou di dian|ying bin dian", EntryKind.Furniture),
        new("jackolantern", "万圣南瓜灯|南瓜灯", "wan sheng nan gua deng|nan gua deng", EntryKind.Furniture),
        new("plushiepajamaman", "毛绒睡衣公仔|睡衣小人玩偶", "mao rong shui yi gong zai|shui yi xiao ren wan ou", EntryKind.Furniture),
        new("goldfish", "金鱼|鱼缸", "jin yu|yu gang", EntryKind.Furniture),
        new("classicpainting", "经典油画|古典画", "jing dian you hua|gu dian hua", EntryKind.Furniture),
        new("doghouse", "狗屋", "gou wu", EntryKind.Furniture),
        new("electricchair", "电椅", "dian yi", EntryKind.Furniture),
        new("fridge", "冰箱", "bing xiang", EntryKind.Furniture),
        new("microwave", "微波炉", "wei bo lu", EntryKind.Furniture),

        // Bestiary entries (matched dynamically via live enemyFiles / info nouns)
        new("baboon hawk", "狒狒鹰", "fei fei ying", EntryKind.Bestiary),
        new("barber", "剪发师", "jian fa shi", EntryKind.Bestiary),
        new("bracken", "布拉肯|花人", "bu la ken|hua ren", EntryKind.Bestiary),
        new("bunker spider", "地堡蜘蛛|蜘蛛", "di bao zhi zhu|zhi zhu", EntryKind.Bestiary, extraInitials: "dbzz", autoInitials: false),
        new("butler", "管家", "guan jia", EntryKind.Bestiary),
        // Avoid 'sst' initial so 'sst' remains unambiguously 'extension ladder'.
        new("cadaver bloom", "尸生体|尸花|尸体生长体|尸骸", "shi sheng ti|shi hua|shi ti sheng zhang ti|shi hai", EntryKind.Bestiary, extraInitials: "sh|stszt", autoInitials: false),
        new("circuit bees", "电路蜂|蜜蜂", "dian lu feng|mi feng", EntryKind.Bestiary, extraInitials: "dlf", autoInitials: false),
        new("coil-head", "弹簧头", "tan huang tou", EntryKind.Bestiary),
        new("earth leviathan", "大地利维坦|利维坦|沙虫", "da di li wei tan|li wei tan|sha chong", EntryKind.Bestiary, extraInitials: "ddlwt|lwt", autoInitials: false),
        new("eyeless dog", "无眼犬|盲犬", "wu yan quan|mang quan", EntryKind.Bestiary),
        new("feiopar", "黑豹", "hei bao", EntryKind.Bestiary),
        new("forest keeper", "森林守卫|森林巨人|巨人", "sen lin shou wei|sen lin ju ren|ju ren", EntryKind.Bestiary),
        new("giant sapsucker", "巨型几维鸟|几维鸟", "ju xing ji wei niao|ji wei niao", EntryKind.Bestiary),
        new("hoarding bug", "囤积虫|甲虫", "tun ji chong|jia chong", EntryKind.Bestiary),
        new("hygrodere", "史莱姆", "shi lai mu", EntryKind.Bestiary),
        new("jester", "八音盒|小丑盒", "ba yin he|xiao chou he", EntryKind.Bestiary),
        new("kidnapper fox", "绑架狐狸|狐狸", "bang jia hu li|hu li", EntryKind.Bestiary),
        new("lasso", "套索人|套索体", "tao suo ren|tao suo ti", EntryKind.Bestiary),
        new("maneater", "食人兽|食人幼体", "shi ren shou|shi ren you ti", EntryKind.Bestiary),
        new("manticoil", "曼提线鸟|四翼鸟", "man ti xian niao|si yi niao", EntryKind.Bestiary),
        new("masked", "面具人", "mian ju ren", EntryKind.Bestiary),
        new("nutcracker", "胡桃夹子", "hu tao jia zi", EntryKind.Bestiary),
        new("old birds", "旧鸟|老鸟|旧型飞行兵器", "jiu niao|lao niao|jiu xing fei xing bing qi", EntryKind.Bestiary),
        // Avoid 'hc' initial so 'hc' remains unambiguously 'cruiser'.
        new("roaming locusts", "游荡蝗群|温顺蝗蜂|蝗虫", "you dang huang qun|wen shun huang feng|huang chong", EntryKind.Bestiary, extraInitials: "ydhq|wshf", autoInitials: false),
        new("snare flea", "抱脸虫|缠网跳蚤", "bao lian chong|chan wang tiao zao", EntryKind.Bestiary),
        new("spore lizard", "孢子蜥蜴|蜥蜴", "bao zi xi yi|xi yi", EntryKind.Bestiary),
        new("thumper", "半身鱼|半身鱼群", "ban shen yu|ban shen yu qun", EntryKind.Bestiary),
        new("tulip snake", "郁金香蛇", "yu jin xiang she", EntryKind.Bestiary),
        new("vain shrouds", "虚华帷幕|虚荣蔓藤", "xu hua wei mu|xu rong man teng", EntryKind.Bestiary),
        new("backwater gunkfish", "死水泥鱼|死水臭鱼|黏液鱼", "si shui ni yu|si shui chou yu|nian ye yu", EntryKind.Bestiary),

        // Sigurd story logs (matched dynamically via live logEntryFiles / view nouns)
        new("first log", "第一篇日志", "di yi pian ri zhi", EntryKind.StoryLog),
        new("mummy", "木乃伊", "mu nai yi", EntryKind.StoryLog),
        new("swing of things", "事情上手了|上手了", "shi qing shang shou le|shang shou le", EntryKind.StoryLog),
        new("autopilot", "自动驾驶", "zi dong jia shi", EntryKind.StoryLog),
        // Avoid 'qh' initial so 'qh' remains unambiguously 'switch'.
        new("behind the wall", "墙后", "qiang hou", EntryKind.StoryLog, extraInitials: "", autoInitials: false),
        new("goodbye", "再见", "zai jian", EntryKind.StoryLog),
        new("screams", "尖叫", "jian jiao", EntryKind.StoryLog),
        new("golden planet", "黄金星球|黄金行星", "huang jin xing qiu|huang jin xing xing", EntryKind.StoryLog),
        new("idea", "想法", "xiang fa", EntryKind.StoryLog),
        new("nonsense", "胡言乱语", "hu yan luan yu", EntryKind.StoryLog),
        new("hiding", "躲藏", "duo cang", EntryKind.StoryLog),
        new("real job", "正式工作", "zheng shi gong zuo", EntryKind.StoryLog),
        new("desmond", "德斯蒙德", "de si meng de", EntryKind.StoryLog),
        new("team synergy", "团队协同", "tuan dui xie tong", EntryKind.StoryLog),
        new("letter of resignation", "辞职信", "ci zhi xin", EntryKind.StoryLog),
        new("work", "工作日志|工作", "gong zuo ri zhi|gong zuo", EntryKind.StoryLog),

        // Vanilla destinations & route verb (only active when EnableDestinations is true)
        new("route", "前往|飞往|去|航线", "qian wang|fei wang|qu|hang xian", EntryKind.Destination),
        new("company", "公司|公司大楼|戈尔迪昂", "gong si|gong si da lou|ge er di ang", EntryKind.Destination),
        new("experimentation", "埃克斯佩里门提昂|实验", "ai ke si pei li men ti ang|shi yan", EntryKind.Destination),
        new("assurance", "阿舒兰斯", "a shu lan si", EntryKind.Destination),
        new("vow", "瓦奥", "wa ao", EntryKind.Destination),
        new("offense", "奥芬斯", "ao fen si", EntryKind.Destination),
        new("march", "玛尔契", "ma er qi", EntryKind.Destination),
        new("adamance", "阿达曼斯", "a da man si", EntryKind.Destination),
        new("rend", "伦德", "lun de", EntryKind.Destination),
        new("dine", "戴因", "dai yin", EntryKind.Destination),
        new("titan", "泰坦", "tai tan", EntryKind.Destination),
        new("artifice", "阿尔提菲斯", "a er ti fei si", EntryKind.Destination),
        new("embrion", "恩布里昂", "en bu li ang", EntryKind.Destination)
    };

    // Map alternate English spellings (plural / internal asset names) to canonical Definitions.English.
    private static readonly Dictionary<string, string> EnglishNameEquivalents = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tzpinhalant"] = "inhalant",
        ["weedkillerbottle"] = "weedkiller",
        ["companycruiser"] = "cruiser",
        ["purplesuit"] = "purple",
        ["bunnysuit"] = "bunny",
        ["beesuit"] = "bee",
        ["baboonhawks"] = "baboon hawk",
        ["claysurgeon"] = "barber",
        ["brackens"] = "bracken",
        ["flowerman"] = "bracken",
        ["bunkerspiders"] = "bunker spider",
        ["butlers"] = "butler",
        ["cadaverblooms"] = "cadaver bloom",
        ["cadavergrowth"] = "cadaver bloom",
        ["cadavergrowths"] = "cadaver bloom",
        ["circuitbee"] = "circuit bees",
        ["coilheads"] = "coil-head",
        ["earthleviathans"] = "earth leviathan",
        ["eyelessdogs"] = "eyeless dog",
        ["mouthdog"] = "eyeless dog",
        ["feiopars"] = "feiopar",
        ["forestkeepers"] = "forest keeper",
        ["forestgiant"] = "forest keeper",
        ["giantsapsuckers"] = "giant sapsucker",
        ["giantkiwi"] = "giant sapsucker",
        ["gunkfish"] = "backwater gunkfish",
        ["hoardingbugs"] = "hoarding bug",
        ["blob"] = "hygrodere",
        ["hygroderes"] = "hygrodere",
        ["jesters"] = "jester",
        ["bushwolf"] = "kidnapper fox",
        ["lassoman"] = "lasso",
        ["maneaters"] = "maneater",
        ["manticoils"] = "manticoil",
        ["nutcrackers"] = "nutcracker",
        ["oldbird"] = "old birds",
        ["docilelocustbees"] = "roaming locusts",
        ["locusts"] = "roaming locusts",
        ["snarefleas"] = "snare flea",
        ["centipede"] = "snare flea",
        ["sporelizards"] = "spore lizard",
        ["thumpers"] = "thumper",
        ["crawler"] = "thumper",
        ["tulipsnakes"] = "tulip snake",
        ["vainshroud"] = "vain shrouds",
        ["companybuilding"] = "company",
        ["thecompanybuilding"] = "company",
        ["gordion"] = "company"
    };

    // Unreleased or broken vanilla keywords that must never receive Chinese/pinyin aliases
    // (e.g. 'mapper' is disabled in vanilla and erroneously points at Shovel's buyItemIndex=2).
    internal static readonly HashSet<string> RetiredVanillaKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "mapper",
        "purple suit"
    };

    private static readonly Dictionary<string, string[]> InitialsByChinese = BuildInitialsByChinese();
    private static readonly Dictionary<string, string> PrimaryChineseByCompactEnglish = BuildPrimaryChineseLookup();

    private static readonly (string ChineseVerb, string TargetVerb, bool RequiresDestinations)[] GluedChineseVerbPrefixes =
    {
        ("购买", "buy", false),
        ("订购", "buy", false),
        ("买", "buy", false),
        ("详情", "info", false),
        ("信息", "info", false),
        ("介绍", "info", false),
        ("查看", "view", false),
        ("阅读", "view", false),
        ("前往", "route", true),
        ("飞往", "route", true),
        ("航线", "route", true),
        ("去", "route", true)
    };

    private static readonly HashSet<char> MeasureWords = new("个支把根台套件颗瓶罐辆张只");

    // Casual yes/no shortcuts are allowed on purchase/route confirmations, never on eject/generic prompts.
    private static readonly Dictionary<string, string> CasualConfirmationChineseShortcuts = new(StringComparer.Ordinal)
    {
        ["是"] = "confirm",
        ["好"] = "confirm",
        ["好的"] = "confirm",
        ["行"] = "confirm",
        ["否"] = "deny",
        ["不"] = "deny",
        ["不要"] = "deny",
        ["算了"] = "deny"
    };

    // Purchase-only intent words must never confirm route or ship eject prompts.
    private static readonly Dictionary<string, string> PurchaseOnlyConfirmationChineseShortcuts = new(StringComparer.Ordinal)
    {
        ["买"] = "confirm",
        ["要"] = "confirm"
    };

    private static readonly Dictionary<string, string> ConfirmationAsciiShortcuts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["y"] = "confirm",
        ["yes"] = "confirm",
        ["n"] = "deny",
        ["no"] = "deny"
    };

    private static readonly Regex StoryLogDateSuffix = new(
        @"\s*-\s*(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)\w*\s+(?:\d{1,2}|\?\?)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(20));

    private static readonly Regex TrailingDigitsRegex = new(
        @"^(?<name>.+?)(?<count>\d{1,2})$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(20));

    private static readonly Regex LeadingDigitsRegex = new(
        @"^(?<count>\d{1,2})(?<name>[^\d].*)$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(20));

    internal bool EnableInitials { get; set; } = true;
    internal bool EnableDestinations { get; set; }
    internal ConfirmationKind ActiveConfirmationKind { get; set; } = ConfirmationKind.Generic;
    internal string[] LastAmbiguousCommands { get; private set; } = Array.Empty<string>();

    private readonly HashSet<string> _keywords;
    private readonly HashSet<string> _adaptedKeywords = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _destinationAdapted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _nativeOnly = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _destinationProtected = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _purchasable = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _infoTargets = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _viewTargets = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _destinations = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, HashSet<string>> _chinese = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _pinyin = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _initials = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, HashSet<string>> _destChinese = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _destPinyin = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _destInitials = new(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> PayloadCommands = new(StringComparer.OrdinalIgnoreCase)
        { "transmit", "switch", "ping", "flash", "lobby" };

    internal TerminalInputRules(IEnumerable<string> keywords)
    {
        _keywords = new HashSet<string>(
            keywords.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.ToLowerInvariant()),
            StringComparer.OrdinalIgnoreCase);
        foreach (var definition in Definitions)
        {
            var targets = _keywords
                .Where(k => !RetiredVanillaKeywords.Contains(k) && Compact(k) == Compact(definition.English))
                .ToArray();
            // 'view monitor' is a vanilla verb + noun command, not one keyword.
            if (definition.English == "view monitor" && _keywords.Contains("view") && _keywords.Contains("monitor"))
                targets = new[] { "view monitor" };
            // transmit is handled directly by the vanilla parser, even without a keyword asset.
            if (definition.English == "transmit") targets = new[] { "transmit" };
            foreach (var target in targets)
            {
                if (definition.Kind == EntryKind.Destination)
                {
                    RegisterDestinationDefinition(target, definition);
                }
                else
                {
                    RegisterDefinition(target, definition);
                }
            }
        }
    }

    internal void RegisterPurchasable(string keyword) => _purchasable.Add(keyword);
    internal void RegisterInfoTarget(string keyword) => _infoTargets.Add(keyword);
    internal void RegisterViewTarget(string keyword) => _viewTargets.Add(keyword);

    internal void RegisterDestination(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return;
        if (TryFindDefinition(keyword, out var def) && def.Kind == EntryKind.Destination)
        {
            RegisterDestinationDefinition(keyword, def);
        }
        else
        {
            PreserveNativeKeyword(keyword);
        }
    }

    internal void PreserveNativeKeyword(string word)
    {
        if (!string.IsNullOrWhiteSpace(word)) _nativeOnly.Add(word);
    }

    internal void CompleteRegistration()
    {
        foreach (var keyword in _keywords)
        {
            if (!_adaptedKeywords.Contains(keyword) && !_destinationAdapted.Contains(keyword))
                _nativeOnly.Add(keyword);
        }
    }

    internal static bool TryFindDefinition(string? name, out AliasDefinition definition)
    {
        definition = default;
        if (string.IsNullOrWhiteSpace(name)) return false;
        var stripped = StoryLogDateSuffix.Replace(name!.Trim(), "").Trim();
        var compact = Compact(stripped);
        if (compact.Length == 0) return false;
        if (EnglishNameEquivalents.TryGetValue(compact, out var canonical))
            compact = Compact(canonical);
        foreach (var candidate in Definitions)
        {
            if (Compact(candidate.English) == compact)
            {
                definition = candidate;
                return true;
            }
        }
        return false;
    }

    internal static string GetPrimaryChineseName(string englishKeyword)
    {
        if (string.IsNullOrWhiteSpace(englishKeyword)) return englishKeyword;
        var compact = Compact(englishKeyword);
        if (EnglishNameEquivalents.TryGetValue(compact, out var canonical))
            compact = Compact(canonical);
        return PrimaryChineseByCompactEnglish.TryGetValue(compact, out var chinese) ? chinese : string.Empty;
    }

    internal static string GetDisplayPinyin(AliasDefinition definition)
        => string.Join(" / ", definition.Pinyin.Split('|').Select(Compact).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));

    internal static string GetInitials(AliasDefinition definition)
        => string.Join(" / ", CollectInitials(definition));

    internal static string GetInitials(string chinese)
    {
        var results = new List<string>();
        foreach (var alias in chinese.Split('|'))
        {
            if (InitialsByChinese.TryGetValue(alias, out var list))
                foreach (var item in list)
                    if (!results.Contains(item, StringComparer.OrdinalIgnoreCase)) results.Add(item);
        }
        return string.Join(" / ", results);
    }

    internal void RegisterDefinition(string target, AliasDefinition definition)
    {
        if (RetiredVanillaKeywords.Contains(target)) return;
        if (definition.Kind == EntryKind.Destination)
        {
            RegisterDestinationDefinition(target, definition);
            return;
        }
        _adaptedKeywords.Add(target);
        foreach (var alias in definition.Chinese.Split('|')) Add(_chinese, alias, target);
        foreach (var alias in definition.Pinyin.Split('|')) Add(_pinyin, alias, target);
        foreach (var initial in CollectInitials(definition)) Add(_initials, initial, target);
    }

    private void RegisterDestinationDefinition(string target, AliasDefinition definition)
    {
        _destinationAdapted.Add(target);
        _destinationProtected.Add(target);
        if (!target.Equals("route", StringComparison.OrdinalIgnoreCase)) _destinations.Add(target);
        foreach (var alias in definition.Chinese.Split('|')) Add(_destChinese, alias, target);
        foreach (var alias in definition.Pinyin.Split('|')) Add(_destPinyin, alias, target);
        foreach (var initial in CollectInitials(definition)) Add(_destInitials, initial, target);
    }

    // Preserved signature for external callers & unit tests.
    internal void AddAliases(string target, string chinese, string pinyin = "")
    {
        _adaptedKeywords.Add(target);
        foreach (var alias in chinese.Split('|'))
        {
            Add(_chinese, alias, target);
            if (InitialsByChinese.TryGetValue(alias, out var initials))
                foreach (var shortName in initials) Add(_initials, shortName, target);
        }
        foreach (var alias in pinyin.Split('|'))
        {
            Add(_pinyin, alias, target);
            var derived = DeriveInitialFromSpacedPinyin(alias);
            if (derived.Length >= 2) Add(_initials, derived, target);
        }
    }

    private static IEnumerable<string> CollectInitials(AliasDefinition definition)
    {
        var results = new List<string>();
        if (definition.AutoInitials)
        {
            foreach (var phrase in definition.Pinyin.Split('|'))
            {
                var initial = DeriveInitialFromSpacedPinyin(phrase);
                if (initial.Length >= 2 && !results.Contains(initial, StringComparer.OrdinalIgnoreCase))
                    results.Add(initial);
            }
        }
        if (!string.IsNullOrEmpty(definition.ExtraInitials))
        {
            foreach (var extra in definition.ExtraInitials.Split('|'))
            {
                var key = Compact(extra);
                if (key.Length >= 2 && !results.Contains(key, StringComparer.OrdinalIgnoreCase))
                    results.Add(key);
            }
        }
        return results;
    }

    private static string DeriveInitialFromSpacedPinyin(string phrase)
    {
        var syllables = phrase.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (syllables.Length < 2) return string.Empty;
        var sb = new StringBuilder(syllables.Length);
        foreach (var s in syllables)
        {
            var c = char.ToLowerInvariant(s[0]);
            if (c < 'a' || c > 'z') return string.Empty;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static Dictionary<string, string[]> BuildInitialsByChinese()
    {
        var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var def in Definitions)
        {
            var chineseParts = def.Chinese.Split('|');
            var pinyinParts = def.Pinyin.Split('|');
            if (def.AutoInitials)
            {
                for (var i = 0; i < chineseParts.Length; i++)
                {
                    if (i >= pinyinParts.Length) break;
                    var initial = DeriveInitialFromSpacedPinyin(pinyinParts[i]);
                    if (initial.Length < 2) continue;
                    AddChineseInitial(map, chineseParts[i], initial);
                }
                // Keep common short 'sd' / 'zysd' / 'qgsd' discoverable via the primary Chinese name too.
                if (def.English == "flashlight") AddChineseInitial(map, "手电筒", "sd");
                if (def.English == "proflashlight")
                {
                    AddChineseInitial(map, "专业手电筒", "zysd");
                    AddChineseInitial(map, "强光手电筒", "qgsd");
                }
            }
            else if (!string.IsNullOrEmpty(def.ExtraInitials))
            {
                var extras = def.ExtraInitials.Split('|').Select(Compact).Where(s => s.Length >= 2).ToArray();
                if (extras.Length > 0 && chineseParts.Length > 0)
                    foreach (var extra in extras) AddChineseInitial(map, chineseParts[0], extra);
            }
        }
        return map.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.Ordinal);
    }

    private static void AddChineseInitial(Dictionary<string, List<string>> map, string chinese, string initial)
    {
        if (!map.TryGetValue(chinese, out var list)) map[chinese] = list = new List<string>();
        if (!list.Contains(initial, StringComparer.OrdinalIgnoreCase)) list.Add(initial);
    }

    private static Dictionary<string, string> BuildPrimaryChineseLookup()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in Definitions)
        {
            var key = Compact(def.English);
            var primary = def.Chinese.Split('|')[0];
            if (!map.ContainsKey(key)) map[key] = primary;
        }
        return map;
    }

    private static void Add(Dictionary<string, HashSet<string>> table, string alias, string target)
    {
        if (string.IsNullOrWhiteSpace(alias)) return;
        var key = Compact(alias);
        if (key.Length == 0) return;
        if (!table.TryGetValue(key, out var values))
            table[key] = values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        values.Add(target);
    }

    internal static string Compact(string text)
        => new string(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    internal static string NormalizeFullWidth(string text)
    {
        var changed = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\u3000' || (c >= '\uFF10' && c <= '\uFF19') ||
                (c >= '\uFF21' && c <= '\uFF3A') || (c >= '\uFF41' && c <= '\uFF5A'))
            {
                changed = true;
                break;
            }
        }
        if (!changed) return text;
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c == '\u3000') sb.Append(' ');
            else if (c >= '\uFF10' && c <= '\uFF19') sb.Append((char)('0' + (c - '\uFF10')));
            else if (c >= '\uFF21' && c <= '\uFF3A') sb.Append((char)('A' + (c - '\uFF21')));
            else if (c >= '\uFF41' && c <= '\uFF5A') sb.Append((char)('a' + (c - '\uFF41')));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private bool IsNativeProtected(string word)
        => _nativeOnly.Contains(word) || (!EnableDestinations && _destinationProtected.Contains(word));

    private bool IsAdapted(string word)
        => _adaptedKeywords.Contains(word) || (EnableDestinations && _destinationAdapted.Contains(word));

    internal string Resolve(string source, bool chinese, bool pinyin, bool confirmation, out string[] ambiguous)
    {
        ambiguous = Array.Empty<string>();
        LastAmbiguousCommands = Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(source) || source.Length > 256) return source;
        var normalized = NormalizeFullWidth(source).Trim();
        if (normalized.Length == 0) return source;
        var words = normalized.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return source;

        // Explicit English payload commands always keep their argument bytes untouched.
        if (PayloadCommands.Contains(words[0])) return source;
        if (words[0].Equals("route", StringComparison.OrdinalIgnoreCase))
        {
            if (!EnableDestinations) return source;
            return ResolveEnglishRoute(source, words, chinese, pinyin, out ambiguous);
        }
        if (IsNativeProtected(words[0]) ||
            (_keywords.Contains(words[0]) && !IsAdapted(words[0]) && !words[0].Equals("view", StringComparison.OrdinalIgnoreCase)))
            return source;
        if (_keywords.Contains(normalized) || words.Any(IsNativeProtected)) return source;

        if (confirmation)
        {
            return ResolveConfirmation(source, normalized, chinese, pinyin);
        }

        // 1. Two-token quick purchase: "2 sd", "sd 2", "两个 手电", "手电 2个".
        if (words.Length == 2 && _keywords.Contains("buy"))
        {
            if (TryResolveQuickPurchasePair(words[0], words[1], chinese, pinyin, out var quickCommand, out ambiguous))
            {
                return quickCommand ?? source;
            }
        }

        // 2. Whole-phrase match before tokenizing (Chinese names, spaced pinyin, "查看监控").
        var whole = Aliases(normalized, chinese, pinyin);
        if (whole.Count == 1) return whole.Single();
        if (whole.Count > 1) return SetAmbiguous(source, whole, "{0}", out ambiguous);

        // 3. Single-token glued inputs without spaces:
        //    - glued quantity: "sd2", "2sd", "手电筒2", "2手电", "两支手电", "手电两个"
        //    - glued Chinese verb + object (+ quantity): "买手电筒", "购买手电筒2", "买两个手电", "详情半身鱼", "前往泰坦"
        if (words.Length == 1)
        {
            if (TryResolveSingleTokenGlued(source, normalized, chinese, pinyin, out var gluedCommand, out ambiguous))
            {
                return gluedCommand ?? source;
            }
        }

        // 4. Multi-token verb + arguments ("gm sd 2", "gm sd2", "购买 手电筒2", "买 两个 手电", "xx bsy", "qw tt").
        if (words.Length >= 2)
        {
            if (TryResolveVerbPhrase(source, normalized, words, chinese, pinyin, out var verbCommand, out ambiguous))
            {
                return verbCommand ?? source;
            }
        }

        // 5. Fallback general token-by-token conversion for adapted leading keywords.
        if (!IsAdapted(words[0]) && !words[0].Equals("view", StringComparison.OrdinalIgnoreCase) &&
            Aliases(words[0], chinese, pinyin).Count == 0)
            return source;

        var output = new List<string>(words.Length);
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i];
            if (_keywords.Contains(word) || word.All(char.IsDigit)) { output.Add(word); continue; }
            var matches = Aliases(word, chinese, pinyin);
            if (i > 0 && output.Count > 0) FilterByVerbContext(output[0], matches);
            if (matches.Count > 1)
            {
                var prefix = output.Count > 0 ? string.Join(" ", output) + " " : "";
                var suffix = i + 1 < words.Length ? " " + string.Join(" ", words.Skip(i + 1)) : "";
                return SetAmbiguous(source, matches, prefix + "{0}" + suffix, out ambiguous);
            }
            if (matches.Count == 0) { output.Add(word); continue; }
            var target = matches.Single();
            output.Add(target);
            if (i == 0 && PayloadCommands.Contains(target))
            {
                var trimmedOriginal = source.Trim();
                var splitIndex = FindFirstWhitespaceIndex(trimmedOriginal);
                return splitIndex >= 0 ? target + trimmedOriginal[splitIndex..] : target;
            }
        }
        var resolved = string.Join(" ", output);
        return resolved == string.Join(" ", words) ? source : resolved;
    }

    private string ResolveEnglishRoute(string source, string[] words, bool chinese, bool pinyin, out string[] ambiguous)
    {
        ambiguous = Array.Empty<string>();
        if (words.Length < 2) return source;
        var rest = string.Join(" ", words.Skip(1));
        if (_keywords.Contains(rest) || words.Skip(1).Any(IsNativeProtected)) return source;
        var matches = DestinationAliases(rest, chinese, pinyin);
        if (matches.Count == 1) return "route " + matches.Single();
        if (matches.Count > 1) return SetAmbiguous(source, matches, "route {0}", out ambiguous);
        return source;
    }

    private string ResolveConfirmation(string source, string normalized, bool chinese, bool pinyin)
    {
        var matches = Aliases(normalized, chinese, pinyin).Where(k => k is "confirm" or "deny").ToArray();
        if (matches.Length == 1) return matches[0];
        if (ActiveConfirmationKind == ConfirmationKind.Generic) return source;
        if (chinese)
        {
            if (CasualConfirmationChineseShortcuts.TryGetValue(normalized, out var casualConfirm))
                return casualConfirm;
            if (ActiveConfirmationKind == ConfirmationKind.Purchase &&
                PurchaseOnlyConfirmationChineseShortcuts.TryGetValue(normalized, out var purchaseConfirm))
                return purchaseConfirm;
        }
        if ((chinese || pinyin || EnableInitials) && ConfirmationAsciiShortcuts.TryGetValue(normalized, out var asciiConfirm))
            return asciiConfirm;
        return source;
    }

    private bool TryResolveQuickPurchasePair(
        string first,
        string second,
        bool chinese,
        bool pinyin,
        out string? resolved,
        out string[] ambiguous)
    {
        resolved = null;
        ambiguous = Array.Empty<string>();
        int count;
        string itemToken;
        if (TryParseQuantityToken(first, chinese, out count))
        {
            itemToken = second;
        }
        else if (TryParseQuantityToken(second, chinese, out count))
        {
            itemToken = first;
        }
        else
        {
            return false;
        }

        var candidates = Aliases(itemToken, chinese, pinyin);
        candidates.IntersectWith(_purchasable);
        if (candidates.Count == 1)
        {
            resolved = "buy " + candidates.Single() + " " + count;
            return true;
        }
        if (candidates.Count > 1)
        {
            resolved = SetAmbiguous(string.Empty, candidates, "buy {0} " + count, out ambiguous);
            resolved = null;
            return true;
        }
        return false;
    }

    private bool TryResolveSingleTokenGlued(
        string source,
        string token,
        bool chinese,
        bool pinyin,
        out string? resolved,
        out string[] ambiguous)
    {
        resolved = null;
        ambiguous = Array.Empty<string>();

        // Try glued Chinese verb prefix first: "买手电筒", "购买手电筒2", "买两个手电", "详情半身鱼", "前往泰坦".
        if (chinese)
        {
            foreach (var (prefix, verb, requiresDest) in GluedChineseVerbPrefixes)
            {
                if (requiresDest && !EnableDestinations) continue;
                if (token.Length <= prefix.Length || !token.StartsWith(prefix, StringComparison.Ordinal)) continue;
                var rest = token.Substring(prefix.Length);
                if (verb == "buy" && _keywords.Contains("buy"))
                {
                    if (TrySplitGluedQuantity(rest, chinese, out var itemPart, out var count, out _))
                    {
                        var matches = ResolvePurchaseItem(itemPart, chinese, pinyin);
                        if (matches.Count == 1) { resolved = "buy " + matches.Single() + " " + count; return true; }
                        if (matches.Count > 1) { SetAmbiguous(source, matches, "buy {0} " + count, out ambiguous); return true; }
                    }
                    else
                    {
                        var matches = ResolvePurchaseItem(rest, chinese, pinyin);
                        if (matches.Count == 1) { resolved = "buy " + matches.Single(); return true; }
                        if (matches.Count > 1) { SetAmbiguous(source, matches, "buy {0}", out ambiguous); return true; }
                    }
                }
                else if (verb == "route" && EnableDestinations)
                {
                    var matches = DestinationAliases(rest, chinese, pinyin);
                    if (matches.Count == 1) { resolved = "route " + matches.Single(); return true; }
                    if (matches.Count > 1) { SetAmbiguous(source, matches, "route {0}", out ambiguous); return true; }
                }
                else if (verb is "info" or "view")
                {
                    var matches = Aliases(rest, chinese, pinyin);
                    FilterByVerbContext(verb, matches);
                    if (matches.Count == 1) { resolved = verb + " " + matches.Single(); return true; }
                    if (matches.Count > 1) { SetAmbiguous(source, matches, verb + " {0}", out ambiguous); return true; }
                }
            }
        }

        // Try glued quantity on item: "sd2", "2sd", "手电筒2", "2手电", "两支手电", "手电两个".
        if (TrySplitGluedQuantity(token, chinese, out var namePart, out var quantity, out var isSuffixAsciiDigits))
        {
            var rawMatches = Aliases(namePart, chinese, pinyin);
            if (rawMatches.Count == 0) return false;

            var purchasableMatches = new HashSet<string>(rawMatches, StringComparer.OrdinalIgnoreCase);
            if (_purchasable.Count > 0) purchasableMatches.IntersectWith(_purchasable);

            if (purchasableMatches.Count == 1)
            {
                var target = purchasableMatches.Single();
                // Preserve exact vanilla-style "<item> <count>" when an unambiguous suffix-digit form like "手电筒2" is entered,
                // and prepend "buy " when disambiguated from a non-item (e.g. "sd2") or prefix-count ("2sd" / "2手电" / "两支手电").
                var usePlainItemCount = isSuffixAsciiDigits && rawMatches.Count == 1;
                resolved = usePlainItemCount ? target + " " + quantity : "buy " + target + " " + quantity;
                return true;
            }
            if (purchasableMatches.Count > 1)
            {
                SetAmbiguous(source, purchasableMatches, "buy {0} " + quantity, out ambiguous);
                return true;
            }
        }

        return false;
    }

    private bool TryResolveVerbPhrase(
        string source,
        string normalized,
        string[] words,
        bool chinese,
        bool pinyin,
        out string? resolved,
        out string[] ambiguous)
    {
        resolved = null;
        ambiguous = Array.Empty<string>();

        string? verb = null;
        if (words[0].Equals("buy", StringComparison.OrdinalIgnoreCase) ||
            words[0].Equals("info", StringComparison.OrdinalIgnoreCase) ||
            words[0].Equals("view", StringComparison.OrdinalIgnoreCase))
        {
            verb = words[0].ToLowerInvariant();
        }
        else
        {
            var firstMatches = Aliases(words[0], chinese, pinyin);
            if (firstMatches.Count == 1)
            {
                var target = firstMatches.Single();
                if (PayloadCommands.Contains(target))
                {
                    var trimmedOriginal = source.Trim();
                    var splitIndex = FindFirstWhitespaceIndex(trimmedOriginal);
                    resolved = splitIndex >= 0 ? target + trimmedOriginal[splitIndex..] : target;
                    return true;
                }
                if (target is "buy" or "info" or "view" or "route") verb = target;
            }
            else if (firstMatches.Count > 1)
            {
                // Keep multi-word disambiguation for commands like "查看" if ever ambiguous.
                return false;
            }
        }

        if (verb == null) return false;

        if (verb == "route")
        {
            if (!EnableDestinations) return false;
            var destPhrase = string.Join(" ", words.Skip(1));
            if (_keywords.Contains(destPhrase)) { resolved = "route " + destPhrase; return true; }
            var destMatches = DestinationAliases(destPhrase, chinese, pinyin);
            if (destMatches.Count == 1) { resolved = "route " + destMatches.Single(); return true; }
            if (destMatches.Count > 1) { SetAmbiguous(source, destMatches, "route {0}", out ambiguous); return true; }
            return false;
        }

        if (verb == "buy")
        {
            var itemTokens = new List<string>();
            int? count = null;
            for (var i = 1; i < words.Length; i++)
            {
                var token = words[i];
                if (chinese && token.Length == 1 && MeasureWords.Contains(token[0]) && count.HasValue)
                    continue;
                if (!count.HasValue && TryParseQuantityToken(token, chinese, out var parsedCount))
                {
                    count = parsedCount;
                    continue;
                }
                if (!count.HasValue && TrySplitGluedQuantity(token, chinese, out var gluedName, out var gluedCount, out _))
                {
                    itemTokens.Add(gluedName);
                    count = gluedCount;
                    continue;
                }
                itemTokens.Add(token);
            }

            if (itemTokens.Count == 0) return false;
            var itemPhrase = string.Join(" ", itemTokens);
            if (_keywords.Contains(itemPhrase))
            {
                resolved = count.HasValue ? $"buy {itemPhrase} {count.Value}" : $"buy {itemPhrase}";
                return true;
            }
            var itemMatches = ResolvePurchaseItem(itemPhrase, chinese, pinyin);
            if (itemMatches.Count == 1)
            {
                resolved = count.HasValue ? $"buy {itemMatches.Single()} {count.Value}" : $"buy {itemMatches.Single()}";
                return true;
            }
            if (itemMatches.Count > 1)
            {
                var template = count.HasValue ? "buy {0} " + count.Value : "buy {0}";
                SetAmbiguous(source, itemMatches, template, out ambiguous);
                return true;
            }
            return false;
        }

        // verb is "info" or "view"
        var targetPhrase = string.Join(" ", words.Skip(1));
        if (_keywords.Contains(targetPhrase))
        {
            resolved = $"{verb} {targetPhrase}";
            return true;
        }
        var targetMatches = Aliases(targetPhrase, chinese, pinyin);
        FilterByVerbContext(verb, targetMatches);
        if (targetMatches.Count == 1)
        {
            resolved = $"{verb} {targetMatches.Single()}";
            return true;
        }
        if (targetMatches.Count > 1)
        {
            SetAmbiguous(source, targetMatches, verb + " {0}", out ambiguous);
            return true;
        }
        return false;
    }

    private HashSet<string> ResolvePurchaseItem(string text, bool chinese, bool pinyin)
    {
        var matches = Aliases(text, chinese, pinyin);
        FilterByVerbContext("buy", matches);
        return matches;
    }

    private void FilterByVerbContext(string verb, HashSet<string> matches)
    {
        if (matches.Count <= 1) return;
        if (verb.Equals("buy", StringComparison.OrdinalIgnoreCase))
        {
            if (_purchasable.Count > 0)
            {
                var filtered = new HashSet<string>(matches, StringComparer.OrdinalIgnoreCase);
                filtered.IntersectWith(_purchasable);
                if (filtered.Count > 0)
                {
                    matches.IntersectWith(_purchasable);
                    return;
                }
            }
            matches.RemoveWhere(k => k is "store" or "storage" or "help" or "moons" or "other" or "bestiary" or "sigurd" or "scan");
        }
        else if (verb.Equals("info", StringComparison.OrdinalIgnoreCase))
        {
            if (_infoTargets.Count > 0)
            {
                var filtered = new HashSet<string>(matches, StringComparer.OrdinalIgnoreCase);
                filtered.IntersectWith(_infoTargets);
                if (filtered.Count > 0) matches.IntersectWith(_infoTargets);
            }
        }
        else if (verb.Equals("view", StringComparison.OrdinalIgnoreCase))
        {
            if (_viewTargets.Count > 0)
            {
                var filtered = new HashSet<string>(matches, StringComparer.OrdinalIgnoreCase);
                filtered.IntersectWith(_viewTargets);
                if (filtered.Count > 0) matches.IntersectWith(_viewTargets);
            }
        }
        else if (verb.Equals("route", StringComparison.OrdinalIgnoreCase) && EnableDestinations)
        {
            if (_destinations.Count > 0) matches.IntersectWith(_destinations);
        }
    }

    private string SetAmbiguous(string source, IEnumerable<string> candidates, string template, out string[] ambiguous)
    {
        var ordered = candidates.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray();
        ambiguous = ordered;
        LastAmbiguousCommands = ordered.Select(k => template.Replace("{0}", k)).ToArray();
        return source;
    }

    private static int FindFirstWhitespaceIndex(string text)
    {
        for (var i = 0; i < text.Length; i++)
            if (char.IsWhiteSpace(text[i]) || text[i] == '\u3000') return i;
        return -1;
    }

    private static bool TryParseQuantityToken(string token, bool allowChinese, out int count)
    {
        count = 0;
        if (string.IsNullOrEmpty(token)) return false;

        // Strip one optional trailing Chinese measure word: "2个", "两个", "三把".
        var core = token;
        if (allowChinese && core.Length >= 2 && MeasureWords.Contains(core[core.Length - 1]))
            core = core.Substring(0, core.Length - 1);

        if (core.Length <= 2 && core.All(c => c >= '0' && c <= '9') &&
            int.TryParse(core, out var numeric) && numeric >= 1 && numeric <= 10)
        {
            count = numeric;
            return true;
        }

        if (allowChinese && TryParseChineseNumeral(core, out var chineseCount))
        {
            count = chineseCount;
            return true;
        }

        return false;
    }

    private static bool TrySplitGluedQuantity(
        string token,
        bool allowChinese,
        out string namePart,
        out int count,
        out bool isSuffixAsciiDigits)
    {
        namePart = string.Empty;
        count = 0;
        isSuffixAsciiDigits = false;
        if (string.IsNullOrEmpty(token) || token.Length < 2) return false;

        // Trailing ASCII digits: "sd2", "手电筒2", "手电2个".
        var trimmedMeasure = allowChinese && token.Length >= 3 && MeasureWords.Contains(token[token.Length - 1])
            ? token.Substring(0, token.Length - 1)
            : token;
        var trailing = TrailingDigitsRegex.Match(trimmedMeasure);
        if (trailing.Success && int.TryParse(trailing.Groups["count"].Value, out var tailCount) &&
            tailCount >= 1 && tailCount <= 10)
        {
            namePart = trailing.Groups["name"].Value;
            count = tailCount;
            isSuffixAsciiDigits = trimmedMeasure.Length == token.Length;
            return namePart.Length > 0;
        }

        // Leading ASCII digits: "2sd", "2手电", "2个手电", "2把铲子".
        var leading = LeadingDigitsRegex.Match(token);
        if (leading.Success && int.TryParse(leading.Groups["count"].Value, out var headCount) &&
            headCount >= 1 && headCount <= 10)
        {
            var rest = leading.Groups["name"].Value;
            if (allowChinese && rest.Length >= 2 && MeasureWords.Contains(rest[0]))
                rest = rest.Substring(1);
            if (rest.Length > 0)
            {
                namePart = rest;
                count = headCount;
                return true;
            }
        }

        if (!allowChinese) return false;

        // Leading Chinese numeral + optional measure word: "两手电", "两个手电", "两把铲子", "三支手电筒".
        if (TryParseChineseNumeral(token.Substring(0, 1), out var cnHeadCount))
        {
            var rest = token.Substring(1);
            if (rest.Length >= 2 && MeasureWords.Contains(rest[0])) rest = rest.Substring(1);
            if (rest.Length > 0)
            {
                namePart = rest;
                count = cnHeadCount;
                return true;
            }
        }

        // Trailing Chinese numeral (+ measure word): "手电两个", "手电两支".
        if (token.Length >= 3 && MeasureWords.Contains(token[token.Length - 1]) &&
            TryParseChineseNumeral(token.Substring(token.Length - 2, 1), out var cnTailCount))
        {
            namePart = token.Substring(0, token.Length - 2);
            count = cnTailCount;
            return namePart.Length > 0;
        }

        return false;
    }

    private static bool TryParseChineseNumeral(string text, out int count)
    {
        count = text switch
        {
            "一" => 1,
            "二" or "两" or "俩" => 2,
            "三" => 3,
            "四" => 4,
            "五" => 5,
            "六" => 6,
            "七" => 7,
            "八" => 8,
            "九" => 9,
            "十" => 10,
            _ => 0
        };
        return count > 0;
    }

    private HashSet<string> DestinationAliases(string text, bool chinese, bool pinyin)
    {
        var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!EnableDestinations || _nativeOnly.Contains(text)) return matches;
        var key = Compact(text);
        if (key.Length == 0) return matches;
        if (chinese && _destChinese.TryGetValue(key, out var cn)) matches.UnionWith(cn);
        if (pinyin && _destPinyin.TryGetValue(key, out var py)) matches.UnionWith(py);
        if (EnableInitials && _destInitials.TryGetValue(key, out var initials)) matches.UnionWith(initials);
        matches.Remove("route");
        matches.ExceptWith(_nativeOnly);
        return matches;
    }

    private HashSet<string> Aliases(string text, bool chinese, bool pinyin)
    {
        var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (IsNativeProtected(text)) return matches;
        var key = Compact(text);
        if (key.Length == 0) return matches;
        if (chinese && _chinese.TryGetValue(key, out var cn)) matches.UnionWith(cn);
        if (pinyin && _pinyin.TryGetValue(key, out var py)) matches.UnionWith(py);
        if (EnableInitials && _initials.TryGetValue(key, out var initials)) matches.UnionWith(initials);
        if (EnableDestinations)
        {
            if (chinese && _destChinese.TryGetValue(key, out var dcn)) matches.UnionWith(dcn);
            if (pinyin && _destPinyin.TryGetValue(key, out var dpy)) matches.UnionWith(dpy);
            if (EnableInitials && _destInitials.TryGetValue(key, out var di)) matches.UnionWith(di);
        }
        matches.ExceptWith(_nativeOnly);
        if (!EnableDestinations) matches.ExceptWith(_destinationProtected);
        return matches;
    }
}
