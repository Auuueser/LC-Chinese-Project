using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BepInEx.Bootstrap;

namespace V81TestChn;

internal static class TerminalFormatterCompatibility
{
    private static FieldInfo? _lastReplacedNode;

    internal static void Initialize()
    {
        if (!Chainloader.PluginInfos.TryGetValue("TerminalFormatter", out var formatter)) return;
        var variables = formatter.Instance.GetType().Assembly.GetType("TerminalFormatter.Variables");
        var field = variables?.GetField("LastReplacedNode", BindingFlags.Public | BindingFlags.Static);
        if (field?.FieldType == typeof(TerminalNode)) _lastReplacedNode = field;
    }

    internal static bool OwnsPage(TerminalNode? node) =>
        _lastReplacedNode != null && node != null && ReferenceEquals(node, _lastReplacedNode.GetValue(null));

    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Bestiary"] = "生物图鉴", ["Company Store"] = "公司商店", ["Moons Catalogue"] = "卫星目录",
        ["Confirm Purchase"] = "确认购买", ["Confirm Route"] = "确认航线", ["Route Locked"] = "航线锁定",
        ["Success!"] = "成功！", ["Storage"] = "仓库", ["Scanner"] = "扫描仪",
        ["Scanning Ship"] = "正在扫描飞船", ["Scanning Moon"] = "正在扫描卫星",
        ["No data collected"] = "尚未收集数据", ["Scan creatures to unlock their data."] = "扫描生物即可解锁资料。",
        ["Welcome to the Bestiary!"] = "欢迎查阅生物图鉴！",
        ["Use INFO after creature name to learn more."] = "在生物名称后输入 INFO 查看详情。",
        ["Welcome to the Company store."] = "欢迎光临公司商店。",
        ["Use words BUY and INFO on any item."] = "输入 BUY 购买物品，输入 INFO 查看详情。",
        ["Order items in bulk by typing a number."] = "输入数量即可批量购买。",
        ["Welcome to the exomoons catalogue!"] = "欢迎查阅卫星目录！",
        ["Use ROUTE to to set the autopilot route."] = "输入 ROUTE 设置自动驾驶航线。",
        ["Use INFO to learn about any moon."] = "输入 INFO 查看卫星信息。",
        ["Welcome to the Storage!"] = "欢迎使用仓库！", ["No items stored."] = "仓库为空。",
        ["Type item's name to retrieve it."] = "输入物品名称即可取出。",
        ["To store items, use [X] while moving the object."] = "移动物品时按 [X] 存入仓库。",
        ["Please CONFIRM or DENY the purchase:"] = "输入 CONFIRM 确认购买，或输入 DENY 取消。",
        ["Please CONFIRM or DENY routing the autopilot:"] = "输入 CONFIRM 确认航线，或输入 DENY 取消。",
        ["Thank you for your purchase!"] = "感谢购买！", ["You're currently headed to:"] = "当前目的地为",
        ["Your unlockable is now available!"] = "已解锁，可以使用了！",
        ["You cannot afford this purchase!"] = "余额不足，无法购买！",
        ["You cannot currently route to the selected moon."] = "目前无法前往选中的卫星。",
        ["Name"] = "名称", ["Price"] = "价格", ["Owned"] = "已有", ["Two-handed?"] = "双手",
        ["[ITEMS]"] = "[物品]", ["[VEHICLES]"] = "[载具]", ["[UNLOCKABLES]"] = "[可解锁物品]",
        ["[SUITS]"] = "[服装]", ["[DECORATIONS]"] = "[装饰]",
        ["ITEM:"] = "物品：", ["PRICE:"] = "价格：", ["DISCOUNT:"] = "折扣：", ["AMOUNT:"] = "数量：",
        ["TOTAL:"] = "合计：", ["PLANET:"] = "卫星：", ["WEATHER:"] = "天气：",
        ["YOUR CREDITS:"] = "余额：", ["ITEMS:"] = "物品数：", ["VALUE:"] = "价值：",
        ["PREVIEW:"] = "预览：", ["SORT:"] = "排序：", ["FILTER:"] = "筛选：",
        ["Weather"] = "天气", ["Risk"] = "风险", ["Difficulty"] = "难度", ["None"] = "无",
        ["Clear"] = "晴朗", ["Default"] = "默认", ["All"] = "全部"
    };

    // Formatter mixes LF with the table library's CRLF. Preserve both, including blank rows.
    internal static string TranslatePage(string page)
    {
        var output = new StringBuilder(page.Length);
        for (int start = 0; start < page.Length;)
        {
            int end = start;
            while (end < page.Length && page[end] != '\r' && page[end] != '\n') end++;
            TranslateRow(page.Substring(start, end - start), output);
            while (end < page.Length && (page[end] == '\r' || page[end] == '\n')) output.Append(page[end++]);
            start = end;
        }
        return output.ToString();
    }

    private static void TranslateRow(string row, StringBuilder output)
    {
        // MrovLib separates table columns with at least two spaces. Box borders surround titles.
        for (int start = 0; start < row.Length;)
        {
            if (row[start] == ' ' || IsBorder(row[start]))
            {
                output.Append(row[start++]);
                continue;
            }
            int end = start + 1;
            while (end < row.Length && !IsBorder(row[end]) &&
                !(row[end] == ' ' && (end + 1 == row.Length || row[end + 1] == ' ' || IsBorder(row[end + 1])))) end++;
            var original = row.Substring(start, end - start);
            var localized = TranslateCell(original);
            output.Append(localized);
            int next = end;
            while (next < row.Length && row[next] == ' ') next++;
            int spaces = next - end;
            if (spaces > 0 && next < row.Length && original != localized)
                spaces = Math.Max(1, spaces + DisplayWidth(original) - DisplayWidth(localized));
            output.Append(' ', spaces);
            start = next;
        }
    }

    private static bool IsBorder(char value) => value == '|' || (value >= '─' && value <= '╿');

    private static int DisplayWidth(string value)
    {
        int width = 0;
        bool tag = false;
        foreach (char c in value)
        {
            if (c == '<') tag = true;
            if (!tag) width += c <= 127 ? 1 : 2;
            if (c == '>') tag = false;
        }
        return width;
    }

    private static string TranslateCell(string cell)
    {
        if (cell.Length == 0) return cell;
        if (Labels.TryGetValue(cell, out var label)) return label;
        if (cell.StartsWith("* ", StringComparison.Ordinal)) return "* " + TranslateCell(cell.Substring(2));
        if (cell.StartsWith("The Company // Buying at ", StringComparison.Ordinal))
            return TranslationService.FormatTerminalDestination("Company") + " // 收购率 " + cell.Substring("The Company // Buying at ".Length);
        if (cell.EndsWith(" after purchase)", StringComparison.Ordinal) || cell.EndsWith(" after routing)", StringComparison.Ordinal))
            return cell.Replace(" after purchase)", " 购买后余额)").Replace(" after routing)", " 设定航线后余额)");
        if (cell.StartsWith("Your item", StringComparison.Ordinal) && cell.EndsWith(" way!", StringComparison.Ordinal))
        {
            int begin = cell.IndexOf('('), split = cell.IndexOf(" x ", StringComparison.Ordinal), end = cell.LastIndexOf(')');
            if (begin >= 0 && split > begin && end > split + 3)
                return "订购的物品已在配送途中（" + cell.Substring(begin + 1, split - begin - 1) + " × " +
                    TranslateCell(cell.Substring(split + 3, end - split - 3)) + "）！";
        }

        int colon = cell.IndexOf(": ", StringComparison.Ordinal);
        if (colon >= 0 && Labels.TryGetValue(cell.Substring(0, colon + 1), out label))
            return label + TranslateCell(cell.Substring(colon + 2));
        if (cell.StartsWith("<size=70%>", StringComparison.Ordinal) && cell.EndsWith("</size>", StringComparison.Ordinal))
        {
            var values = cell.Substring(10, cell.Length - 17).Split(new[] { ", " }, StringSplitOptions.None);
            return "<size=70%>" + string.Join(", ", Array.ConvertAll(values, TranslateCell)) + "</size>";
        }
        // Keep existing formatted aliases and unknown mod names intact. For numbered moons look up only the name.
        var destination = TranslationService.FormatTerminalDestination(cell);
        if (destination != cell) return destination;
        int space = cell.IndexOf(' ');
        if (space > 0 && int.TryParse(cell.Substring(0, space), out _))
            return cell.Substring(0, space + 1) + TranslateCell(cell.Substring(space + 1));
        if (cell.IndexOf('<') >= 0 || !char.IsLetter(cell[0])) return cell;
        if (TranslationService.TryTranslateFastExact(cell, out var translated))
            return TranslationService.TerminalNameWithAlias(translated, cell);
        return cell;
    }
}
