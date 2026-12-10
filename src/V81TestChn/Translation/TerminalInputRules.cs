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
        // Avoid 'hj' initial so 'hj' remains unambiguously 'loudhorn'.
        new("ping", "提示音|鸣笛|呼叫", "ti shi yin|ming di|hu jiao", EntryKind.Command, extraInitials: "tsy|md", autoInitials: false),
        new("flash", "闪光", "shan guang", EntryKind.Command),
        new("transmit", "发送|发报", "fa song|fa bao", EntryKind.Command),
        new("sigurd", "日志|西格德", "ri zhi|xi ge de", EntryKind.Command),

        // Store items, tools, kits & vehicle
        new("flashlight", "手电筒|手电|小手电", "shou dian tong|shou dian|xiao shou dian", EntryKind.Item),
        new("proflashlight", "专业手电筒|专业手电|强光手电筒|强光手电|大手电", "zhuan ye shou dian tong|zhuan ye shou dian|qiang guang shou dian tong|qiang guang shou dian|da shou dian", EntryKind.Item),
        new("walkietalkie", "对讲机|对讲", "dui jiang ji|dui jiang", EntryKind.Item),
        new("shovel", "铲子|铁铲", "chan zi|tie chan", EntryKind.Item),
        new("lockpicker", "开锁器|开锁", "kai suo qi|kai suo", EntryKind.Item),
        new("stungrenade", "眩晕手雷|震爆弹|震撼手雷|闪光弹|闪爆手雷|手雷", "xuan yun shou lei|zhen bao dan|zhen han shou lei|shan guang dan|shan bao shou lei|shou lei", EntryKind.Item),
        new("boombox", "音响|音箱", "yin xiang", EntryKind.Item),
        new("inhalant", "TZP 吸入剂|TZP吸入剂|吸入剂|TZP|笑气", "tzp xi ru ji|xi ru ji|tzp|xiao qi", EntryKind.Item, extraInitials: "xrj", autoInitials: false),
        new("zapgun", "电击枪|电枪", "dian ji qiang|dian qiang", EntryKind.Item),
        new("jetpack", "喷气背包|背包", "pen qi bei bao|bei bao", EntryKind.Item),
        new("extensionladder", "伸缩梯|延长梯|梯子", "shen suo ti|yan chang ti|ti zi", EntryKind.Item),
        new("radarbooster", "雷达信标|雷达增幅器|雷达增强器|雷达", "lei da xin biao|lei da zeng fu qi|lei da zeng qiang qi|lei da", EntryKind.Item, extraInitials: "ldxb|ldzfq|ldzqq", autoInitials: false),
        new("spraypaint", "喷漆罐|喷漆", "pen qi guan|pen qi", EntryKind.Item),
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
        new("inverseteleporter", "反向传送器|逆向传送器", "fan xiang chuan song qi|ni xiang chuan song qi", EntryKind.Furniture),
        new("signaltranslator", "信号翻译器|信号文本转换器|信号转换器", "xin hao fan yi qi|xin hao wen ben zhuan huan qi|xin hao zhuan huan qi", EntryKind.Furniture),
        new("loudhorn", "扬声喇叭|高音喇叭|高音号角|响亮喇叭|号角", "yang sheng la ba|gao yin la ba|gao yin hao jiao|xiang liang la ba|hao jiao", EntryKind.Furniture),
        new("table", "桌子|桌子家具", "zhuo zi|zhuo zi jia ju", EntryKind.Furniture),
        new("romantictable", "浪漫餐桌|浪漫桌|浪漫小桌", "lang man can zhuo|lang man zhuo|lang man xiao zhuo", EntryKind.Furniture),
        new("cozylights", "暖光灯串|温馨灯串|温馨灯光", "nuan guang deng chuan|wen xin deng chuan|wen xin deng guang", EntryKind.Furniture),
        new("shower", "淋浴间|淋浴器|淋浴设施|淋浴", "lin yu jian|lin yu qi|lin yu she shi|lin yu", EntryKind.Furniture),
        new("toilet", "马桶", "ma tong", EntryKind.Furniture),
        new("television", "电视机|电视", "dian shi ji|dian shi", EntryKind.Furniture),
        new("cupboard", "橱柜", "chu gui", EntryKind.Furniture),
        new("bunkbeds", "双层床|上下铺", "shuang ceng chuang|shang xia pu", EntryKind.Furniture),
        new("filecabinet", "文件柜", "wen jian gui", EntryKind.Furniture),
        new("light switch", "电灯开关|灯光开关", "dian deng kai guan|deng guang kai guan", EntryKind.Furniture),
        new("sofachair", "沙发椅", "sha fa yi", EntryKind.Furniture),
        new("recordplayer", "唱片机", "chang pian ji", EntryKind.Furniture),
        new("discoball", "迪斯科球", "di si ke qiu", EntryKind.Furniture),
        new("welcomemat", "欢迎地垫|门口地垫|迎宾垫", "huan ying di dian|men kou di dian|ying bin dian", EntryKind.Furniture),
        new("small rug", "小地毯", "xiao di tan", EntryKind.Furniture),
        new("jackolantern", "南瓜灯|万圣南瓜灯", "nan gua deng|wan sheng nan gua deng", EntryKind.Furniture),
        new("plushiepajamaman", "睡衣人玩偶|毛绒睡衣公仔|睡衣小人玩偶", "shui yi ren wan ou|mao rong shui yi gong zai|shui yi xiao ren wan ou", EntryKind.Furniture),
        new("goldfish", "金鱼|鱼缸", "jin yu|yu gang", EntryKind.Furniture),
        new("classicpainting", "经典油画|古典画", "jing dian you hua|gu dian hua", EntryKind.Furniture),
        new("doghouse", "狗屋", "gou wu", EntryKind.Furniture),
        new("electricchair", "电椅", "dian yi", EntryKind.Furniture),
        new("fridge", "冰箱", "bing xiang", EntryKind.Furniture),
        new("microwave", "微波炉", "wei bo lu", EntryKind.Furniture),

        // Bestiary entries (matched dynamically via live enemyFiles / info nouns)
        new("baboon hawk", "狒狒鹰", "fei fei ying", EntryKind.Bestiary),
        new("barber", "理发师|剪发师", "li fa shi|jian fa shi", EntryKind.Bestiary),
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
        new("forest keeper", "森林巨人|森林守卫|巨人", "sen lin ju ren|sen lin shou wei|ju ren", EntryKind.Bestiary),
        new("giant sapsucker", "巨型啄木鸟|巨型几维鸟|几维鸟", "ju xing zhuo mu niao|ju xing ji wei niao|ji wei niao", EntryKind.Bestiary),
        new("hoarding bug", "囤积虫|甲虫", "tun ji chong|jia chong", EntryKind.Bestiary),
        new("hygrodere", "史莱姆", "shi lai mu", EntryKind.Bestiary),
        new("jester", "八音盒|小丑|小丑盒", "ba yin he|xiao chou|xiao chou he", EntryKind.Bestiary),
        new("kidnapper fox", "绑架狐狸|灌丛狼|狐狸", "bang jia hu li|guan cong lang|hu li", EntryKind.Bestiary),
        new("lasso", "套索人|套索体", "tao suo ren|tao suo ti", EntryKind.Bestiary),
        new("maneater", "食人兽|食人幼体", "shi ren shou|shi ren you ti", EntryKind.Bestiary),
        new("manticoil", "四翼鸟|曼提线鸟", "si yi niao|man ti xian niao", EntryKind.Bestiary),
        new("masked", "面具人", "mian ju ren", EntryKind.Bestiary),
        new("nutcracker", "胡桃夹子", "hu tao jia zi", EntryKind.Bestiary),
        new("old birds", "老鸟|旧鸟|旧型飞行兵器", "lao niao|jiu niao|jiu xing fei xing bing qi", EntryKind.Bestiary),
        // Avoid 'hc' initial so 'hc' remains unambiguously 'cruiser'.
        new("roaming locusts", "游荡蝗群|温顺蝗蜂|蝗虫", "you dang huang qun|wen shun huang feng|huang chong", EntryKind.Bestiary, extraInitials: "ydhq|wshf", autoInitials: false),
        new("snare flea", "抱脸虫|缠网跳蚤", "bao lian chong|chan wang tiao zao", EntryKind.Bestiary),
        new("spore lizard", "孢子蜥蜴|蜥蜴", "bao zi xi yi|xi yi", EntryKind.Bestiary),
        new("stingray", "鳐鱼", "yao yu", EntryKind.Bestiary),
        new("thumper", "半身鱼|半身鱼群", "ban shen yu|ban shen yu qun", EntryKind.Bestiary),
        new("tulip snake", "郁金香蛇", "yu jin xiang she", EntryKind.Bestiary),
        new("vain shrouds", "虚荣荆棘|虚华帷幕|虚荣蔓藤", "xu rong jing ji|xu hua wei mu|xu rong man teng", EntryKind.Bestiary),
        new("backwater gunkfish", "黏滑鱼|死水泥鱼|死水臭鱼|黏液鱼", "nian hua yu|si shui ni yu|si shui chou yu|nian ye yu", EntryKind.Bestiary),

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
        new("embrion", "恩布里昂", "en bu li ang", EntryKind.Destination),
        new("liquidation", "利奎德申|44 利奎德申", "li kui de shen", EntryKind.Destination)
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
        ["redlocust"] = "circuit bees",
        ["redlocustbees"] = "circuit bees",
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
        ["radmech"] = "old birds",
        ["docilelocustbees"] = "roaming locusts",
        ["locusts"] = "roaming locusts",
        ["snarefleas"] = "snare flea",
        ["centipede"] = "snare flea",
        ["sporelizards"] = "spore lizard",
        ["puffer"] = "spore lizard",
        ["stingrays"] = "stingray",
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

    private static readonly Dictionary<string, string[]> RegionalChineseAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        // Commands
        ["help"] = new[] { "说明" },
        ["storage"] = new[] { "储藏室" },
        ["deny"] = new[] { "拒绝" },
        ["transmit"] = new[] { "传送" },
        ["info"] = new[] { "资讯", "查询" },
        ["view"] = new[] { "检视" },
        ["view monitor"] = new[] { "开关" },

        // Store items & ship upgrades
        ["stungrenade"] = new[] { "手榴弹", "眩晕手榴弹" },
        ["signaltranslator"] = new[] { "讯号翻译器" },

        // Bestiary community names (TW/HK/MO)
        ["bracken"] = new[] { "花男" },
        ["nutcracker"] = new[] { "胡桃钳" },
        ["coil-head"] = new[] { "线圈头" },
        ["earth leviathan"] = new[] { "地底巨虫" },
        ["circuit bees"] = new[] { "电路蜜蜂" },

        // Destinations (TW/HK/MO community names + Traditional transliterations)
        ["company"] = new[] { "戈迪恩" },
        ["experimentation"] = new[] { "实验星" },
        ["assurance"] = new[] { "保证星" },
        ["vow"] = new[] { "誓言星" },
        ["offense"] = new[] { "进攻星" },
        ["march"] = new[] { "行军星" },
        ["adamance"] = new[] { "坚定星" },
        ["rend"] = new[] { "撕裂星" },
        ["dine"] = new[] { "宴会星" },
        ["titan"] = new[] { "泰坦星" },
        ["artifice"] = new[] { "诡计星", "阿蒂菲斯" },
        ["embrion"] = new[] { "胚胎星", "恩布里翁" },
        ["liquidation"] = new[] { "清算星" }
    };

    private static readonly Dictionary<char, char> TraditionalToSimplifiedChars = new()
    {
        ['丟'] = '丢', ['乾'] = '干', ['亂'] = '乱', ['亞'] = '亚', ['併'] = '并', ['來'] = '来', ['侶'] = '侣', ['係'] = '系', ['倆'] = '俩',
        ['倉'] = '仓', ['個'] = '个', ['們'] = '们', ['倫'] = '伦', ['側'] = '侧', ['偽'] = '伪', ['備'] = '备', ['傭'] = '佣',
        ['傳'] = '传', ['債'] = '债', ['傷'] = '伤', ['僅'] = '仅', ['僕'] = '仆', ['價'] = '价', ['儀'] = '仪', ['儉'] = '俭',
        ['償'] = '偿', ['優'] = '优', ['儲'] = '储', ['兒'] = '儿', ['內'] = '内', ['兩'] = '两', ['凍'] = '冻', ['別'] = '别',
        ['則'] = '则', ['劃'] = '划', ['劍'] = '剑', ['劑'] = '剂', ['動'] = '动', ['務'] = '务', ['勝'] = '胜', ['勢'] = '势',
        ['區'] = '区', ['協'] = '协', ['厭'] = '厌', ['參'] = '参', ['叢'] = '丛', ['員'] = '员', ['問'] = '问', ['啓'] = '启',
        ['啟'] = '启', ['喚'] = '唤', ['單'] = '单', ['嗎'] = '吗', ['噴'] = '喷', ['嚇'] = '吓', ['嚴'] = '严', ['國'] = '国',
        ['圍'] = '围', ['園'] = '园', ['圓'] = '圆', ['圖'] = '图', ['團'] = '团', ['堅'] = '坚', ['報'] = '报', ['場'] = '场',
        ['塊'] = '块', ['塗'] = '涂', ['塵'] = '尘', ['墊'] = '垫', ['墜'] = '坠', ['墾'] = '垦', ['壓'] = '压', ['壞'] = '坏',
        ['壺'] = '壶', ['夠'] = '够', ['夢'] = '梦', ['奪'] = '夺', ['奧'] = '奥', ['媽'] = '妈', ['實'] = '实', ['審'] = '审', ['寫'] = '写',
        ['寬'] = '宽', ['寵'] = '宠', ['寶'] = '宝', ['將'] = '将', ['專'] = '专', ['尋'] = '寻', ['對'] = '对', ['導'] = '导',
        ['屍'] = '尸', ['層'] = '层', ['屬'] = '属', ['岡'] = '冈', ['島'] = '岛', ['嶺'] = '岭', ['嶼'] = '屿', ['帥'] = '帅',
        ['師'] = '师', ['帳'] = '帐', ['帶'] = '带', ['幟'] = '帜', ['幣'] = '币', ['幫'] = '帮', ['幹'] = '干', ['庫'] = '库',
        ['廁'] = '厕', ['廂'] = '厢', ['廟'] = '庙', ['廠'] = '厂', ['廢'] = '废', ['廣'] = '广', ['張'] = '张', ['強'] = '强',
        ['彈'] = '弹', ['彎'] = '弯', ['後'] = '后', ['徑'] = '径', ['從'] = '从', ['復'] = '复', ['恆'] = '恒', ['悶'] = '闷',
        ['惡'] = '恶', ['惱'] = '恼', ['愛'] = '爱', ['態'] = '态', ['慣'] = '惯', ['慮'] = '虑', ['憂'] = '忧', ['憑'] = '凭',
        ['憶'] = '忆', ['應'] = '应', ['懷'] = '怀', ['懸'] = '悬', ['懼'] = '惧', ['戰'] = '战', ['戲'] = '戏', ['戶'] = '户',
        ['掃'] = '扫', ['採'] = '采', ['揚'] = '扬', ['換'] = '换', ['損'] = '损', ['搖'] = '摇', ['搶'] = '抢', ['撈'] = '捞',
        ['撐'] = '撑', ['擊'] = '击', ['擋'] = '挡', ['據'] = '据', ['擠'] = '挤', ['擴'] = '扩', ['擺'] = '摆', ['攔'] = '拦',
        ['攝'] = '摄', ['攤'] = '摊', ['敵'] = '敌', ['數'] = '数', ['斬'] = '斩', ['斷'] = '断', ['時'] = '时', ['暈'] = '晕',
        ['暫'] = '暂', ['曉'] = '晓', ['曬'] = '晒', ['書'] = '书', ['會'] = '会', ['東'] = '东', ['柵'] = '栅', ['條'] = '条',
        ['棟'] = '栋', ['業'] = '业', ['榮'] = '荣', ['槍'] = '枪', ['樂'] = '乐', ['樑'] = '梁', ['樓'] = '楼', ['標'] = '标',
        ['樣'] = '样', ['樹'] = '树', ['橋'] = '桥', ['機'] = '机', ['橫'] = '横', ['檔'] = '档', ['檢'] = '检', ['檻'] = '槛',
        ['櫃'] = '柜', ['櫥'] = '橱', ['欄'] = '栏', ['權'] = '权', ['歡'] = '欢', ['歲'] = '岁', ['歸'] = '归', ['殘'] = '残',
        ['殺'] = '杀', ['毀'] = '毁', ['氣'] = '气', ['汙'] = '污', ['決'] = '决', ['沒'] = '没', ['沖'] = '冲', ['況'] = '况',
        ['洩'] = '泄', ['涼'] = '凉', ['淚'] = '泪', ['淨'] = '净', ['淺'] = '浅', ['減'] = '减', ['測'] = '测', ['渾'] = '浑',
        ['準'] = '准', ['溝'] = '沟', ['溫'] = '温', ['滅'] = '灭', ['滯'] = '滞', ['滾'] = '滚', ['滿'] = '满', ['潔'] = '洁',
        ['潤'] = '润', ['澀'] = '涩', ['澆'] = '浇', ['濁'] = '浊', ['濕'] = '湿', ['濱'] = '滨', ['濾'] = '滤', ['灘'] = '滩',
        ['灣'] = '湾', ['災'] = '灾', ['為'] = '为', ['無'] = '无', ['煉'] = '炼', ['煙'] = '烟', ['煩'] = '烦', ['熱'] = '热',
        ['燈'] = '灯', ['燉'] = '炖', ['燒'] = '烧', ['燙'] = '烫', ['營'] = '营', ['燦'] = '灿', ['爍'] = '烁', ['爐'] = '炉',
        ['爛'] = '烂', ['爭'] = '争', ['爲'] = '为', ['爺'] = '爷', ['爾'] = '尔', ['牆'] = '墙', ['獄'] = '狱', ['獅'] = '狮',
        ['獎'] = '奖', ['獨'] = '独', ['獲'] = '获', ['獵'] = '猎', ['獸'] = '兽', ['獻'] = '献', ['現'] = '现', ['瑪'] = '玛',
        ['環'] = '环', ['產'] = '产', ['畫'] = '画', ['異'] = '异', ['當'] = '当', ['疊'] = '叠', ['瘋'] = '疯', ['療'] = '疗',
        ['癒'] = '愈', ['癡'] = '痴', ['發'] = '发', ['盃'] = '杯', ['盜'] = '盗', ['盡'] = '尽', ['監'] = '监', ['盤'] = '盘',
        ['盧'] = '卢', ['盪'] = '荡', ['眾'] = '众', ['睜'] = '睁', ['瞞'] = '瞒', ['瞭'] = '了', ['確'] = '确', ['碼'] = '码',
        ['磚'] = '砖', ['礙'] = '碍', ['礦'] = '矿', ['禍'] = '祸', ['禦'] = '御', ['禮'] = '礼', ['稅'] = '税', ['種'] = '种',
        ['稱'] = '称', ['積'] = '积', ['穩'] = '稳', ['穫'] = '获', ['窮'] = '穷', ['窺'] = '窥', ['竄'] = '窜', ['竊'] = '窃',
        ['競'] = '竞', ['筆'] = '笔', ['節'] = '节', ['範'] = '范', ['築'] = '筑', ['簡'] = '简', ['簽'] = '签', ['籃'] = '篮',
        ['籠'] = '笼', ['約'] = '约', ['紋'] = '纹', ['納'] = '纳', ['紙'] = '纸', ['級'] = '级', ['紡'] = '纺', ['細'] = '细',
        ['終'] = '终', ['組'] = '组', ['結'] = '结', ['絕'] = '绝', ['給'] = '给', ['絨'] = '绒', ['統'] = '统', ['絲'] = '丝',
        ['綁'] = '绑', ['經'] = '经', ['綜'] = '综', ['綠'] = '绿', ['維'] = '维', ['綱'] = '纲', ['網'] = '网', ['緊'] = '紧',
        ['緒'] = '绪', ['線'] = '线', ['編'] = '编', ['緩'] = '缓', ['緬'] = '缅', ['緯'] = '纬', ['練'] = '练', ['緻'] = '致',
        ['縛'] = '缚', ['縣'] = '县', ['縫'] = '缝', ['縮'] = '缩', ['縱'] = '纵', ['總'] = '总', ['織'] = '织', ['繕'] = '缮',
        ['繞'] = '绕', ['繩'] = '绳', ['繪'] = '绘', ['繫'] = '系', ['繳'] = '缴', ['繼'] = '继', ['續'] = '续', ['纏'] = '缠',
        ['罰'] = '罚', ['罷'] = '罢', ['羅'] = '罗', ['羨'] = '羡', ['義'] = '义', ['習'] = '习', ['聖'] = '圣', ['聞'] = '闻',
        ['聯'] = '联', ['聰'] = '聪', ['聲'] = '声', ['職'] = '职', ['聽'] = '听', ['脫'] = '脱', ['腎'] = '肾', ['腦'] = '脑',
        ['腳'] = '脚', ['腸'] = '肠', ['臉'] = '脸', ['臘'] = '腊', ['臟'] = '脏', ['臨'] = '临', ['臺'] = '台', ['與'] = '与',
        ['興'] = '兴', ['舉'] = '举', ['舊'] = '旧', ['艙'] = '舱', ['艦'] = '舰', ['荊'] = '荆', ['莊'] = '庄', ['華'] = '华',
        ['萊'] = '莱', ['萬'] = '万', ['葉'] = '叶', ['著'] = '着', ['蓋'] = '盖', ['蓮'] = '莲', ['蕩'] = '荡', ['藍'] = '蓝',
        ['藥'] = '药', ['蘇'] = '苏', ['蘊'] = '蕴', ['蘭'] = '兰', ['處'] = '处', ['虛'] = '虚', ['號'] = '号', ['虧'] = '亏',
        ['蝕'] = '蚀', ['蝦'] = '虾', ['螞'] = '蚂', ['螢'] = '萤', ['蟲'] = '虫', ['蟻'] = '蚁', ['蠅'] = '蝇', ['蠍'] = '蝎',
        ['蠻'] = '蛮', ['術'] = '术', ['衛'] = '卫', ['衝'] = '冲', ['衞'] = '卫', ['裏'] = '里', ['補'] = '补', ['裝'] = '装',
        ['裡'] = '里', ['製'] = '制', ['複'] = '复', ['褲'] = '裤', ['襲'] = '袭', ['見'] = '见', ['規'] = '规', ['覓'] = '觅',
        ['視'] = '视', ['親'] = '亲', ['覺'] = '觉', ['覽'] = '览', ['觀'] = '观', ['觸'] = '触', ['訂'] = '订', ['計'] = '计',
        ['訊'] = '讯', ['討'] = '讨', ['訓'] = '训', ['託'] = '托', ['記'] = '记', ['訛'] = '讹', ['設'] = '设', ['許'] = '许',
        ['訴'] = '诉', ['診'] = '诊', ['註'] = '注', ['証'] = '证', ['評'] = '评', ['詞'] = '词', ['詢'] = '询', ['試'] = '试',
        ['詩'] = '诗', ['詭'] = '诡', ['話'] = '话', ['該'] = '该', ['詳'] = '详', ['誌'] = '志', ['認'] = '认', ['語'] = '语',
        ['誠'] = '诚', ['誤'] = '误', ['說'] = '说', ['誰'] = '谁', ['課'] = '课', ['誼'] = '谊', ['調'] = '调', ['談'] = '谈',
        ['請'] = '请', ['論'] = '论', ['諸'] = '诸', ['諾'] = '诺', ['謀'] = '谋', ['謂'] = '谓', ['謎'] = '谜', ['講'] = '讲',
        ['謝'] = '谢', ['謹'] = '谨', ['證'] = '证', ['識'] = '识', ['譜'] = '谱', ['譯'] = '译', ['議'] = '议', ['護'] = '护',
        ['譽'] = '誉', ['讀'] = '读', ['變'] = '变', ['讓'] = '让', ['讚'] = '赞', ['豎'] = '竖', ['豬'] = '猪', ['貓'] = '猫',
        ['貝'] = '贝', ['貞'] = '贞', ['負'] = '负', ['財'] = '财', ['貢'] = '贡', ['貧'] = '贫', ['貨'] = '货', ['販'] = '贩',
        ['貪'] = '贪', ['貫'] = '贯', ['責'] = '责', ['貯'] = '贮', ['貴'] = '贵', ['買'] = '买', ['貸'] = '贷', ['費'] = '费',
        ['貼'] = '贴', ['貿'] = '贸', ['賀'] = '贺', ['資'] = '资', ['賈'] = '贾', ['賊'] = '贼', ['賑'] = '赈', ['賓'] = '宾',
        ['賜'] = '赐', ['賞'] = '赏', ['賠'] = '赔', ['賢'] = '贤', ['賣'] = '卖', ['賤'] = '贱', ['質'] = '质', ['賬'] = '账',
        ['賴'] = '赖', ['賺'] = '赚', ['購'] = '购', ['賽'] = '赛', ['贈'] = '赠', ['贊'] = '赞', ['贏'] = '赢', ['趕'] = '赶',
        ['趙'] = '赵', ['趨'] = '趋', ['跡'] = '迹', ['躍'] = '跃', ['軀'] = '躯', ['車'] = '车', ['軌'] = '轨', ['軍'] = '军',
        ['軒'] = '轩', ['軟'] = '软', ['軸'] = '轴', ['較'] = '较', ['載'] = '载', ['輔'] = '辅', ['輕'] = '轻', ['輛'] = '辆',
        ['輝'] = '辉', ['輩'] = '辈', ['輪'] = '轮', ['輯'] = '辑', ['輸'] = '输', ['轉'] = '转', ['轎'] = '轿', ['轟'] = '轰',
        ['辦'] = '办', ['辭'] = '辞', ['農'] = '农', ['這'] = '这', ['連'] = '连', ['週'] = '周', ['進'] = '进', ['遊'] = '游',
        ['運'] = '运', ['過'] = '过', ['達'] = '达', ['違'] = '违', ['遞'] = '递', ['遠'] = '远', ['適'] = '适', ['遲'] = '迟',
        ['選'] = '选', ['遺'] = '遗', ['邁'] = '迈', ['還'] = '还', ['邊'] = '边', ['邏'] = '逻', ['郵'] = '邮', ['鄉'] = '乡',
        ['鄰'] = '邻', ['醫'] = '医', ['醬'] = '酱', ['釀'] = '酿', ['釋'] = '释', ['釘'] = '钉', ['針'] = '针', ['釣'] = '钓',
        ['鈍'] = '钝', ['鈔'] = '钞', ['鈕'] = '钮', ['鈴'] = '铃', ['鉗'] = '钳', ['銜'] = '衔', ['銷'] = '销', ['鋸'] = '锯',
        ['鋼'] = '钢', ['錄'] = '录', ['錘'] = '锤', ['錢'] = '钱', ['錦'] = '锦', ['錫'] = '锡', ['錯'] = '错', ['錶'] = '表',
        ['鍋'] = '锅', ['鍛'] = '锻', ['鍵'] = '键', ['鍾'] = '钟', ['鎖'] = '锁', ['鎚'] = '锤', ['鎮'] = '镇', ['鏈'] = '链',
        ['鏟'] = '铲', ['鏡'] = '镜', ['鏽'] = '锈', ['鐘'] = '钟', ['鐵'] = '铁', ['鑄'] = '铸', ['鑑'] = '鉴', ['鑒'] = '鉴',
        ['鑰'] = '钥', ['鑽'] = '钻', ['長'] = '长', ['門'] = '门', ['閃'] = '闪', ['閉'] = '闭', ['開'] = '开', ['閒'] = '闲',
        ['間'] = '间', ['閘'] = '闸', ['閣'] = '阁', ['閱'] = '阅', ['關'] = '关', ['闡'] = '阐', ['陳'] = '陈', ['陸'] = '陆',
        ['隊'] = '队', ['階'] = '阶', ['際'] = '际', ['隨'] = '随', ['險'] = '险', ['隱'] = '隐', ['隻'] = '只', ['雙'] = '双',
        ['雜'] = '杂', ['雞'] = '鸡', ['離'] = '离', ['難'] = '难', ['電'] = '电', ['霧'] = '雾', ['靈'] = '灵', ['靜'] = '静',
        ['響'] = '响', ['頁'] = '页', ['頂'] = '顶', ['項'] = '项', ['順'] = '顺', ['須'] = '须', ['預'] = '预', ['頗'] = '颇',
        ['領'] = '领', ['頭'] = '头', ['頸'] = '颈', ['頻'] = '频', ['顆'] = '颗', ['題'] = '题', ['額'] = '额', ['顏'] = '颜',
        ['願'] = '愿', ['顛'] = '颠', ['類'] = '类', ['顧'] = '顾', ['顫'] = '颤', ['顯'] = '显', ['風'] = '风', ['飄'] = '飘',
        ['飛'] = '飞', ['飢'] = '饥', ['飯'] = '饭', ['飲'] = '饮', ['飼'] = '饲', ['飽'] = '饱', ['飾'] = '饰', ['餅'] = '饼',
        ['養'] = '养', ['餓'] = '饿', ['餘'] = '余', ['館'] = '馆', ['馬'] = '马', ['駐'] = '驻', ['駕'] = '驾', ['駛'] = '驶',
        ['駝'] = '驼', ['駭'] = '骇', ['騎'] = '骑', ['騙'] = '骗', ['騰'] = '腾', ['騾'] = '骡', ['驅'] = '驱', ['驗'] = '验',
        ['驚'] = '惊', ['驢'] = '驴', ['髒'] = '脏', ['體'] = '体', ['髮'] = '发', ['鬥'] = '斗', ['鬧'] = '闹', ['鬱'] = '郁',
        ['魚'] = '鱼', ['魯'] = '鲁', ['鮮'] = '鲜', ['鯊'] = '鲨', ['鯨'] = '鲸', ['鰩'] = '鳐', ['鳥'] = '鸟', ['鳩'] = '鸠',
        ['鳳'] = '凤', ['鳴'] = '鸣', ['鴉'] = '鸦', ['鴨'] = '鸭', ['鴻'] = '鸿', ['鴿'] = '鸽', ['鵝'] = '鹅', ['鵲'] = '鹊',
        ['鶴'] = '鹤', ['鷲'] = '鹫', ['鷹'] = '鹰', ['鹹'] = '咸', ['麗'] = '丽', ['麥'] = '麦', ['麵'] = '面', ['黃'] = '黄',
        ['點'] = '点', ['黨'] = '党', ['黴'] = '霉', ['齊'] = '齐', ['齒'] = '齿', ['龍'] = '龙', ['龜'] = '龟',
        ['傢'] = '家', ['俱'] = '具', ['紹'] = '绍', ['閲'] = '阅', ['説'] = '说', ['幾'] = '几', ['鋪'] = '铺'
    };

    private static readonly Dictionary<string, string> PrimaryChineseOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bushwolf"] = "灌丛狼",
        ["cadavergrowth"] = "尸花",
        ["cadavergrowths"] = "尸花"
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
        ("资讯", "info", false),
        ("查询", "info", false),
        ("介绍", "info", false),
        ("查看", "view", false),
        ("阅读", "view", false),
        ("检视", "view", false),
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
        if (PrimaryChineseOverrides.TryGetValue(compact, out var overridden))
            return overridden;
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

    internal static IEnumerable<string> ChineseAliases(AliasDefinition definition)
    {
        var aliases = definition.Chinese.Split('|').AsEnumerable();
        if (RegionalChineseAliases.TryGetValue(definition.English, out var regional))
            aliases = aliases.Concat(regional);
        foreach (var alias in aliases)
        {
            yield return alias;
            var displayed = NormalizeTraditionalChineseInput(TraditionalChineseOutputAdapter.ConvertForActiveLocale(alias));
            if (displayed != alias) yield return displayed;
        }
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
        foreach (var alias in ChineseAliases(definition)) Add(_chinese, alias, target);
        foreach (var alias in definition.Pinyin.Split('|')) Add(_pinyin, alias, target);
        foreach (var initial in CollectInitials(definition)) Add(_initials, initial, target);
    }

    private void RegisterDestinationDefinition(string target, AliasDefinition definition)
    {
        _destinationAdapted.Add(target);
        _destinationProtected.Add(target);
        if (!target.Equals("route", StringComparison.OrdinalIgnoreCase)) _destinations.Add(target);
        foreach (var alias in ChineseAliases(definition)) Add(_destChinese, alias, target);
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

    internal static string NormalizeTraditionalChineseInput(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var changed = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c >= '\u3400' && TraditionalToSimplifiedChars.ContainsKey(c))
            {
                changed = true;
                break;
            }
        }
        if (!changed) return text;
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c >= '\u3400' && TraditionalToSimplifiedChars.TryGetValue(c, out var simplified))
                sb.Append(simplified);
            else
                sb.Append(c);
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
        var normalized = NormalizeTraditionalChineseInput(NormalizeFullWidth(source)).Trim();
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
        if (_keywords.Contains(normalized)) return source;
        if (!confirmation && words.Length > 1 && !_keywords.Contains(words[0]))
        {
            var leadingAliases = Aliases(words[0], chinese, pinyin);
            if (leadingAliases.Count == 1 && PayloadCommands.Contains(leadingAliases.Single()))
            {
                // Only the verb is a command. Names, punctuation and spacing belong to the player.
                // If the first separator after a Chinese verb is an IME full-width space,
                // normalize just that separator to ASCII space so the vanilla terminal splits it.
                int start = source.Length - source.TrimStart().Length;
                int end = start;
                while (end < source.Length && !char.IsWhiteSpace(source[end])) end++;
                var tail = end < source.Length && source[end] == '\u3000'
                    ? " " + source[(end + 1)..]
                    : source[end..];
                return source[..start] + leadingAliases.Single() + tail;
            }
        }
        if (words.Any(IsNativeProtected)) return source;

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
