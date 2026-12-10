using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace V81TestChn;

// Rebuilt only at initialization / configuration changes. Each rendered page is bounded.
internal static class TerminalHelpContent
{
    internal const string Header = "\n<color=#F2C14E>中文帮助";
    internal static string ActiveHeader => TraditionalChineseOutputAdapter.ConvertForActiveLocale(Header);
    private static string Input(string text) => "<color=#FF9E3D>" + text + "</color>";
    private static string Note(string text) => "<color=#A0A0A0>" + text + "</color>";
    private static string State(bool on) => on ? "<color=#91D18B>开启</color>" : "<color=#EF9A9A>关闭</color>";
    private static string Title(string title) => Header + " · " + title + "</color>\n\n";
    private static string Back => "\n" + Input("zhhelp") + " 返回中文帮助；" + Input("help") + " 返回主命令列表。\n\n";

    // Preserved 3-argument signature for callers & regression tests.
    internal static Dictionary<string, string> Build(bool chinese, bool pinyin, bool initials)
        => BuildWithOptions(chinese, pinyin, initials, destinations: false);

    internal static Dictionary<string, string> BuildWithOptions(bool chinese, bool pinyin, bool initials, bool destinations)
    {
        var pages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var nav = new StringBuilder();
        nav.Append(Title("使用导航"))
            .Append(Note("橙色：可输入内容；金色：标题；灰色：说明。\n"))
            .Append("中文 ").Append(State(chinese))
            .Append("  拼音 ").Append(State(pinyin))
            .Append("  首字母 ").Append(State(initials))
            .Append("  导航 ").Append(State(destinations)).Append("\n\n")
            .Append(Input("zhhelp rules")).Append("  输入规则与快速购买\n")
            .Append(Input("zhhelp commands")).Append("  中文命令、拼音与首字母词表\n")
            .Append(Input("zhhelp items")).Append("  商品与服装速查（分多页）\n")
            .Append(Input("zhhelp furniture")).Append("  家具与飞船设施（分多页）\n")
            .Append(Input("zhhelp bestiary")).Append("  生物图鉴查询词表（分多页）\n")
            .Append(Input("zhhelp logs")).Append("  西格德日志查询词表（分多页）\n");
        if (destinations)
            nav.Append(Input("zhhelp moons")).Append("  公司与星球导航词表（分多页）\n");
        nav.Append(Input("zhhelp 查 关键词")).Append("  快速搜索任意词条写法\n\n")
            .Append("快速开始：\n")
            .Append(Input("商店")).Append(" 查看商品；")
            .Append(Input("2 sd")).Append(" / ").Append(Input("sd 2")).Append(" / ").Append(Input("sd2")).Append(" / ").Append(Input("买手电2")).Append(" 买两支手电\n")
            .Append(Input("qr")).Append(" / ").Append(Input("qd")).Append(" / ").Append(Input("是")).Append(" 确认；")
            .Append(Input("qx")).Append(" / ").Append(Input("否")).Append(" 取消\n")
            .Append(Input("fs 消息")).Append(" / ").Append(Input("fasong 消息")).Append(" / ").Append(Input("发送 消息")).Append(" 发报\n\n")
            .Append(Note("设置：LethalConfig → 02 终端输入。\n查看分页时可直接输入 n / 下一页 或 p / 上一页 翻页。\n"))
            .Append(Back);
        pages[""] = nav.ToString();

        var rules = new StringBuilder();
        rules.Append(Title("输入规则"))
            .Append("1. 支持空格分隔或直接连写，支持中文数字与量词：\n")
            .Append(Input("购买 手电筒 2")).Append(" / ").Append(Input("买手电2")).Append(" / ").Append(Input("买两个手电")).Append("\n")
            .Append(Input("gm sd 2")).Append(" / ").Append(Input("gm sd2")).Append(" 均表示订购两支手电筒。\n\n")
            .Append("2. 快速购买可省略动词，数量 1–10：\n")
            .Append(Input("2 sd")).Append(" / ").Append(Input("sd 2")).Append(" / ").Append(Input("sd2")).Append(" / ").Append(Input("2sd")).Append("\n")
            .Append(Input("2 zysd")).Append(" / ").Append(Input("两把铲子")).Append(" 均只匹配当前可购商品，仍需确认。\n\n")
            .Append("3. 购物或航线确认页可输入 ").Append(Input("确认")).Append(" / ").Append(Input("qr")).Append(" / ").Append(Input("qd")).Append(" / ").Append(Input("是")).Append(" / ").Append(Input("y"))
            .Append("，或 ").Append(Input("取消")).Append(" / ").Append(Input("qx")).Append(" / ").Append(Input("否")).Append(" / ").Append(Input("n")).Append("（其他确认页仅认明确确认/取消）。\n")
            .Append("同缩写多个候选（如单独 ").Append(Input("sd")).Append("）会列出编号，直接输入 ").Append(Input("1")).Append(" / ").Append(Input("2")).Append(" 即可执行。\n\n")
            .Append("4. 发报：").Append(Input("fs 内容")).Append(" / ").Append(Input("发送 内容")).Append("；监控：").Append(Input("qh")).Append(" / ").Append(Input("qh 玩家名")).Append("。\n")
            .Append("支持中英混用（如 ").Append(Input("购买 flashlight 2")).Append("）；玩家名、正文、设施代码与第三方命令保持原样。\n");
        if (destinations)
            rules.Append("5. 已开启原版公司与星球导航（如 ").Append(Input("公司")).Append(" / ").Append(Input("gs")).Append(" / ").Append(Input("前往 泰坦")).Append("），仍需确认。\n");
        else
            rules.Append("目的地名称及航线输入默认沿用原版规则（可在 LethalConfig → 02 终端输入 中开启）。\n");
        rules.Append(Back);
        pages["rules"] = rules.ToString();

        var commands = TerminalInputRules.Definitions
            .Where(d => d.Kind == TerminalInputRules.EntryKind.Command)
            .ToArray();
        var items = TerminalInputRules.Definitions.Where(d => d.Kind is TerminalInputRules.EntryKind.Item or TerminalInputRules.EntryKind.Suit).ToArray();
        var furniture = TerminalInputRules.Definitions.Where(d => d.Kind == TerminalInputRules.EntryKind.Furniture).ToArray();
        var bestiary = TerminalInputRules.Definitions.Where(d => d.Kind == TerminalInputRules.EntryKind.Bestiary).ToArray();
        var logs = TerminalInputRules.Definitions.Where(d => d.Kind == TerminalInputRules.EntryKind.StoryLog).ToArray();

        AddPages(pages, "commands", "命令词表", commands);
        AddPages(pages, "items", "商品与服装词表", items);
        AddPages(pages, "furniture", "家具与飞船设施", furniture);
        AddPages(pages, "bestiary", "生物图鉴词表", bestiary);
        AddPages(pages, "logs", "西格德日志词表", logs);
        if (destinations)
        {
            var moons = TerminalInputRules.Definitions
                .Where(d => d.Kind == TerminalInputRules.EntryKind.Destination)
                .ToArray();
            AddPages(pages, "moons", "公司与星球导航", moons);
        }
        if (LocaleService.IsTraditionalChinese)
        {
            foreach (var pageKey in pages.Keys.ToArray())
            {
                pages[pageKey] = TraditionalChineseOutputAdapter.ConvertForActiveLocale(pages[pageKey]);
            }
        }
        return pages;
    }

    internal static string BuildSearchPage(string query, bool destinations)
    {
        var rawDisplay = TerminalInputRules.NormalizeFullWidth(query ?? string.Empty).Trim();
        var normalized = TerminalInputRules.NormalizeTraditionalChineseInput(rawDisplay);
        var compact = TerminalInputRules.Compact(normalized);
        var text = new StringBuilder(Title("词表搜索：" + (rawDisplay.Length > 24 ? rawDisplay.Substring(0, 24) : rawDisplay)));
        if (compact.Length == 0)
        {
            text.Append("请输入要查找的中文、拼音、首字母或英文，例如：").Append(Input("zhhelp 查 手电")).Append("\n").Append(Back);
            return TraditionalChineseOutputAdapter.ConvertForActiveLocale(text.ToString());
        }

        var matches = new List<TerminalInputRules.AliasDefinition>();
        foreach (var def in TerminalInputRules.Definitions)
        {
            if (def.Kind == TerminalInputRules.EntryKind.Destination && !destinations) continue;
            if (MatchesQuery(def, normalized, compact))
            {
                matches.Add(def);
                if (matches.Count >= 8) break;
            }
        }

        if (matches.Count == 0)
        {
            text.Append("未找到与“").Append(rawDisplay).Append("”匹配的词条。\n")
                .Append(Note("可尝试更短的关键词，或输入 zhhelp 查看分类目录。\n"))
                .Append(Back);
            return TraditionalChineseOutputAdapter.ConvertForActiveLocale(text.ToString());
        }

        foreach (var def in matches)
        {
            AppendDefinitionEntry(text, def);
        }
        text.Append(Note("最多显示前 8 条结果；仅当前游戏已登记的命令/商品可用。\n")).Append(Back);
        return TraditionalChineseOutputAdapter.ConvertForActiveLocale(text.ToString());
    }

    internal static bool TryGetAdjacentPageKey(Dictionary<string, string> pages, string currentKey, int delta, out string nextKey)
    {
        nextKey = string.Empty;
        if (string.IsNullOrEmpty(currentKey) || currentKey == "rules" || delta == 0) return false;
        var digitStart = currentKey.Length;
        while (digitStart > 0 && char.IsDigit(currentKey[digitStart - 1])) digitStart--;
        var prefix = currentKey.Substring(0, digitStart);
        var page = digitStart < currentKey.Length && int.TryParse(currentKey.Substring(digitStart), out var parsed) ? parsed : 1;
        var targetPage = page + delta;
        if (targetPage < 1) return false;
        var candidate = targetPage == 1 ? prefix : prefix + targetPage;
        if (!pages.ContainsKey(candidate)) return false;
        nextKey = candidate;
        return true;
    }

    private static bool MatchesQuery(TerminalInputRules.AliasDefinition def, string raw, string compact)
    {
        if (def.English.IndexOf(raw, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (TerminalInputRules.Compact(def.English).Contains(compact, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var alias in TerminalInputRules.ChineseAliases(def))
            if (alias.IndexOf(raw, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        foreach (var py in def.Pinyin.Split('|'))
            if (TerminalInputRules.Compact(py).Contains(compact, StringComparison.OrdinalIgnoreCase)) return true;
        var initials = TerminalInputRules.GetInitials(def);
        if (initials.Length > 0 && initials.IndexOf(compact, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static void AddPages(
        Dictionary<string, string> pages,
        string key,
        string title,
        TerminalInputRules.AliasDefinition[] definitions)
    {
        const int pageSize = 6;
        var count = Math.Max(1, (definitions.Length + pageSize - 1) / pageSize);
        string PageKey(int page) => page == 1 ? key : key + page;
        for (var page = 1; page <= count; page++)
        {
            var text = new StringBuilder(Title(title + " " + page + "/" + count));
            if (key == "furniture")
            {
                text.Append("直接输入名称，购买或从仓库取回由原版状态决定。\n")
                    .Append(Input("yslb")).Append(" / ").Append(Input("yangshenglaba")).Append(" / ").Append(Input("扬声喇叭")).Append("\n")
                    .Append(Input("info xhfyq")).Append(" / ").Append(Input("xx xhfyq")).Append(" 查看详情。\n\n");
            }
            else if (key == "bestiary")
            {
                text.Append("输入生物名称或 ").Append(Input("info 名称")).Append(" / ").Append(Input("xx 缩写")).Append(" 查看已扫描图鉴。\n\n");
            }
            else if (key == "logs")
            {
                text.Append("输入日志名称或 ").Append(Input("查看 名称")).Append(" / ").Append(Input("view 名称")).Append(" 阅读已收集日志。\n\n");
            }
            foreach (var definition in definitions.Skip((page - 1) * pageSize).Take(pageSize))
            {
                AppendDefinitionEntry(text, definition);
            }
            if (page > 1) text.Append(Input("p")).Append(" / ").Append(Input("上一页")).Append("（").Append(Note("zhhelp " + PageKey(page - 1))).Append("）\n");
            if (page < count) text.Append(Input("n")).Append(" / ").Append(Input("下一页")).Append("（").Append(Note("zhhelp " + PageKey(page + 1))).Append("）\n");
            text.Append(Note("仅当前游戏已登记的命令/商品可用。\n")).Append(Back);
            pages[PageKey(page)] = text.ToString();
        }
    }

    private static void AppendDefinitionEntry(StringBuilder text, TerminalInputRules.AliasDefinition definition)
    {
        text.Append(Input(definition.Chinese.Replace("|", " / "))).Append(" ").Append(Note("(" + definition.English + ")")).Append("\n")
            .Append("拼音 ").Append(Input(TerminalInputRules.GetDisplayPinyin(definition)));
        var initials = TerminalInputRules.GetInitials(definition);
        if (initials.Length > 0) text.Append("；首字母 ").Append(Input(initials));
        text.Append("\n\n");
    }
}
