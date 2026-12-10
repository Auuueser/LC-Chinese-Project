using System.Text.RegularExpressions;

namespace V81TestChn;

internal static partial class TranslationService
{
    internal static class TerminalDynamicTranslator
    {
        public static bool CanHandleCheap(string? source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            var trimmed = source.Trim();
            var looksLikeOrderedConfirmation =
                trimmed.StartsWith("Ordered ", System.StringComparison.OrdinalIgnoreCase) &&
                (trimmed.IndexOf("new balance", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 trimmed.IndexOf("\u65b0\u4f59\u989d", System.StringComparison.Ordinal) >= 0 ||
                 trimmed.IndexOf("\u65b0\u9918\u984d", System.StringComparison.Ordinal) >= 0);
            return trimmed.StartsWith("You have requested to order ", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("Do you want to buy ", System.StringComparison.OrdinalIgnoreCase) ||
                   looksLikeOrderedConfirmation ||
                   trimmed.StartsWith("The Company is buying", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.IndexOf(" OFF!", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   trimmed.IndexOf(" UP!", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   trimmed.EndsWith(" purchased vehicle on route.", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.EndsWith(" purchased vehicles on route.", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.EndsWith(" purchased item on route.", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.EndsWith(" purchased items on route.", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("You can't afford ", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("You need at least ", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("Amount:", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("Waiting for crew", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("Waiting for Client", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("You have been kicked", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("Cancelled order.", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("Entered broadcast code.", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("Can only be used while in Orbit", System.StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("You have cancelled the order.", System.StringComparison.OrdinalIgnoreCase);
        }

        public static bool Translate(DynamicTextDomain domain, string? source, out string translated)
        {
            translated = source ?? string.Empty;
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            return TryTranslateTerminalMoney(source, out translated) ||
                   TranslateOrderRequest(source, out translated) ||
                   TranslateOrderedItemConfirmation(source, out translated) ||
                   TranslateTerminalStatus(source, out translated) ||
                   TranslateCompanyBuyingStatus(source, out translated) ||
                   TryTranslateMapScreenDescription(source, out translated);
        }

        public static bool TranslateTerminalStatus(string source, out string translated)
        {
            translated = source;
            var trimmed = source.Trim();
            if (trimmed.Equals("Cancelled order.", System.StringComparison.OrdinalIgnoreCase))
            {
                translated = "\u5df2\u53d6\u6d88\u8ba2\u5355\u3002";
                return true;
            }

            if (trimmed.Equals("You have cancelled the order.", System.StringComparison.OrdinalIgnoreCase))
            {
                translated = "\u4f60\u5df2\u53d6\u6d88\u8ba2\u5355\u3002";
                return true;
            }

            if (trimmed.Equals("Entered broadcast code.", System.StringComparison.OrdinalIgnoreCase))
            {
                translated = "\u5df2\u8f93\u5165\u5e7f\u64ad\u4ee3\u7801\u3002";
                return true;
            }

            if (trimmed.Equals("Can only be used while in Orbit", System.StringComparison.OrdinalIgnoreCase))
            {
                translated = source.EndsWith("\n\n", System.StringComparison.Ordinal)
                    ? "\u53ea\u80fd\u5728\u8f68\u9053\u4e2d\u4f7f\u7528\n\n"
                    : "\u53ea\u80fd\u5728\u8f68\u9053\u4e2d\u4f7f\u7528";
                return true;
            }

            var buyMatch = SafeRegexMatch(
                trimmed,
                @"^Do\s+you\s+want\s+to\s+buy\s+(?<item>.+?)\s+for\s+a\s+total\s+cost\s+of\s+(?<cost>.+?)\.?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (buyMatch.Success)
            {
                translated = $"\u662f\u5426\u4ee5 {NormalizeTransactionCost(buyMatch.Groups["cost"].Value)} \u7684\u603b\u4ef7\u8d2d\u4e70 {BuildTerminalLocalizedItemName(buyMatch.Groups["item"].Value.Trim())}\uff1f";
                return true;
            }

            var saleMatch = SafeRegexMatch(
                trimmed,
                @"^(?<item>.+?)\s+\$(?<price>[0-9.]+)\s+\((?<amount>.+?)\s+(?<direction>OFF|UP)!\)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (saleMatch.Success)
            {
                var item = BuildTerminalLocalizedItemName(saleMatch.Groups["item"].Value.Trim());
                var direction = saleMatch.Groups["direction"].Value.Equals("OFF", System.StringComparison.OrdinalIgnoreCase)
                    ? "\u964d\u4ef7"
                    : "\u6da8\u4ef7";
                translated = $"{item} ${saleMatch.Groups["price"].Value}\uff08{direction} {saleMatch.Groups["amount"].Value.Trim()}\uff01\uff09";
                return true;
            }

            var purchasedMatch = SafeRegexMatch(
                trimmed,
                @"^(?<count>\d+)\s+purchased\s+(?<kind>vehicles?|items?)\s+on\s+route\.$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (purchasedMatch.Success)
            {
                var count = purchasedMatch.Groups["count"].Value;
                translated = purchasedMatch.Groups["kind"].Value.StartsWith("vehicle", System.StringComparison.OrdinalIgnoreCase)
                    ? $"\u6709 {count} \u8f86\u5df2\u8d2d\u8f7d\u5177\u6b63\u5728\u914d\u9001\u3002"
                    : $"\u6709 {count} \u4ef6\u5df2\u8d2d\u7269\u54c1\u6b63\u5728\u914d\u9001\u3002";
                return true;
            }

            var affordMatch = SafeRegexMatch(
                trimmed,
                @"^You\s+can't\s+afford\s+(?<value>.+?)\.?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (affordMatch.Success)
            {
                translated = $"\u4f60\u4e70\u4e0d\u8d77 {affordMatch.Groups["value"].Value.Trim()}\u3002";
                return true;
            }

            var needMatch = SafeRegexMatch(
                trimmed,
                @"^You\s+need\s+at\s+least\s+(?<value>.+?)\.?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (needMatch.Success)
            {
                translated = $"\u81f3\u5c11\u9700\u8981 {needMatch.Groups["value"].Value.Trim()}\u3002";
                return true;
            }

            var amountMatch = SafeRegexMatch(
                trimmed,
                @"^Amount\s*:\s*(?<amount>\d{1,2})\.$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (amountMatch.Success)
            {
                translated = $"\u6570\u91cf\uff1a{amountMatch.Groups["amount"].Value}\u3002";
                return true;
            }

            var kickedMatch = SafeRegexMatch(
                source.Trim(),
                @"^You\s+have\s+been\s+kicked\r?\nReason:\s*(?<reason>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (kickedMatch.Success)
            {
                translated = $"\u4f60\u5df2\u88ab\u8e22\u51fa\n\u539f\u56e0\uff1a{kickedMatch.Groups["reason"].Value.Trim()}";
                return true;
            }

            var waitMatch = SafeRegexMatch(
                source.Trim(),
                @"^Waiting\s+for\s+(?<kind>crew|Client)\.\.\.\r?\n\r?\nPlayers\s+loaded:\s*(?<current>\d+)\s*/\s*(?<total>\d+)(?<tail>[\s\S]*)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (waitMatch.Success)
            {
                var waiting = waitMatch.Groups["kind"].Value.Equals("crew", System.StringComparison.OrdinalIgnoreCase)
                    ? "\u6b63\u5728\u7b49\u5f85\u8239\u5458\u2026\u2026"
                    : "\u6b63\u5728\u7b49\u5f85\u5ba2\u6237\u7aef\u2026\u2026";
                translated = $"{waiting}\n\n\u73a9\u5bb6\u52a0\u8f7d\uff1a{waitMatch.Groups["current"].Value}/{waitMatch.Groups["total"].Value}{waitMatch.Groups["tail"].Value}";
                return true;
            }

            return false;
        }

        public static bool TranslateWelcomeLine(string source, out string translated)
        {
            translated = source;
            var trimmed = source.Trim();
            if (trimmed.Equals("BG IG, A System-Act Ally", System.StringComparison.OrdinalIgnoreCase))
            {
                translated = "BG IG，System-Act 盟友";
                return true;
            }

            if (trimmed.Equals("Courtesy of the Company.", System.StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Courtesy of the Company", System.StringComparison.OrdinalIgnoreCase))
            {
                translated = "由公司提供。";
                return true;
            }

            var copyrightMatch = SafeRegexMatch(
                trimmed,
                @"^Copyright\s+\(C\)\s+(?<years>[^,]+),\s*(?<owner>.+?)\.?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (copyrightMatch.Success)
            {
                translated = $"版权所有 (C) {copyrightMatch.Groups["years"].Value.Trim()}，{copyrightMatch.Groups["owner"].Value.Trim().TrimEnd('.')}";
                return true;
            }

            var biosMatch = SafeRegexMatch(
                trimmed,
                @"^Bios\s+for\s+(?<system>.+?)\s+SYSTEM$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (biosMatch.Success)
            {
                translated = $"{biosMatch.Groups["system"].Value.Trim()} 系统 BIOS";
                return true;
            }

            var dateMatch = SafeRegexMatch(
                trimmed,
                @"^Current\s+date\s+is\s+(?<weekday>[A-Za-z]+)\s+(?<date>.+?)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (dateMatch.Success)
            {
                translated = $"当前日期：{LocalizeWelcomeWeekday(dateMatch.Groups["weekday"].Value)} {dateMatch.Groups["date"].Value.Trim()}";
                return true;
            }

            var localizedTimeMatch = SafeRegexMatch(
                trimmed,
                @"^当前时间\s*[:：]\s*(?<time>\d{1,2})[:：](?<minute>\d{2})[:：](?<second>\d{2}(?:\.\d+)?)$",
                RegexOptions.CultureInvariant);
            if (localizedTimeMatch.Success)
            {
                translated = $"当前时间：{localizedTimeMatch.Groups["time"].Value}时{localizedTimeMatch.Groups["minute"].Value}分{localizedTimeMatch.Groups["second"].Value}秒";
                return true;
            }

            var timeMatch = SafeRegexMatch(
                trimmed,
                @"^Current\s+time\s+is\s+(?<time>.+?)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (timeMatch.Success)
            {
                var timeValue = timeMatch.Groups["time"].Value.Trim();
                var clockMatch = SafeRegexMatch(
                    timeValue,
                    @"^(?<hour>\d{1,2}):(?<minute>\d{2}):(?<second>\d{2}(?:\.\d+)?)$",
                    RegexOptions.CultureInvariant);
                translated = clockMatch.Success
                    ? $"当前时间：{clockMatch.Groups["hour"].Value}时{clockMatch.Groups["minute"].Value}分{clockMatch.Groups["second"].Value}秒"
                    : $"当前时间：{timeValue}";
                return true;
            }

            var animalMatch = SafeRegexMatch(
                trimmed,
                @"^Please\s+enter\s+favorite\s+animal\s*:\s*(?<answer>.*)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (animalMatch.Success)
            {
                translated = $"请输入你最喜欢的动物：{animalMatch.Groups["answer"].Value}";
                return true;
            }

            var roleMatch = SafeRegexMatch(
                trimmed,
                @"^Please\s+describe\s+your\s+role\s+in\s+a\s+team\s+dynamic\s*:\s*(?<answer>.*)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (roleMatch.Success)
            {
                translated = $"请描述你在团队中的角色：{roleMatch.Groups["answer"].Value}";
                return true;
            }

            return false;
        }

        private static string LocalizeWelcomeWeekday(string weekday)
        {
            return weekday.Trim().ToLowerInvariant() switch
            {
                "sun" or "sunday" => "星期日",
                "mon" or "monday" => "星期一",
                "tue" or "tues" or "tuesday" => "星期二",
                "wed" or "wednesday" => "星期三",
                "thu" or "thur" or "thurs" or "thursday" => "星期四",
                "fri" or "friday" => "星期五",
                "sat" or "saturday" => "星期六",
                _ => weekday.Trim()
            };
        }

        public static bool TranslateCompanyBuyingStatus(string source, out string translated)
        {
            translated = source;
            var normalized = source.Replace("\r\n", "\n").Trim();
            var routeMatch = SafeRegexMatch(
                normalized,
                @"^The Company is buying at (?<percent>.+?)\.\s*Do you want to route the autopilot to the Company building\?\s*Please CONFIRM or DENY\.?\s*$",
                RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (routeMatch.Success)
            {
                translated = $"\u516c\u53f8\u5f53\u524d\u6536\u8d2d\u4ef7\u4e3a {routeMatch.Groups["percent"].Value.Trim()}\u3002\u662f\u5426\u5c06\u81ea\u52a8\u9a7e\u9a76\u822a\u7ebf\u8bbe\u4e3a\u516c\u53f8\u5927\u697c\uff1f\n\u8bf7\u8f93\u5165 CONFIRM \u6216 DENY\u3002";
                return true;
            }

            var standaloneMatch = SafeRegexMatch(
                normalized,
                @"^The Company is buying(?: your goods)? at (?<percent>.+?)\.$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!standaloneMatch.Success)
            {
                return false;
            }

            translated = $"\u516c\u53f8\u5f53\u524d\u6536\u8d2d\u4ef7\u4e3a {standaloneMatch.Groups["percent"].Value.Trim()}\u3002";
            return true;
        }

        public static bool TranslateOrderRequest(string source, out string translated)
        {
            translated = source;
            var normalized = source.Replace("\r\n", "\n").Trim();

            var fullOrderMatch = SafeRegexMatch(
                normalized,
                @"^You have requested to order (?<item>[^.\r\n]+?)\.(?:\s*Amount:\s*(?<amount>\d+)\.)?\s*(?<warranty>You have a free warranty!\s*)?(?:(?:Total cost(?: of items?)?|商品总价)\s*:?\s*(?<cost>.+?)\.)\s*Please CONFIRM or DENY\.?\s*$",
                RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (fullOrderMatch.Success)
            {
                var item = BuildTerminalLocalizedItemName(ToSingularTerminalItem(fullOrderMatch.Groups["item"].Value));
                var amount = fullOrderMatch.Groups["amount"].Success
                    ? $"\u6570\u91cf\uff1a{fullOrderMatch.Groups["amount"].Value}\u3002"
                    : string.Empty;
                var warranty = fullOrderMatch.Groups["warranty"].Success ? "\n\u4f60\u4eab\u6709\u514d\u8d39\u4fdd\u4fee\uff01" : string.Empty;
                var cost = NormalizeTransactionCost(fullOrderMatch.Groups["cost"].Value);
                translated = $"\n\n你已请求订购 {item}。{amount}{warranty}\n总价：{cost}。\n\n请输入 CONFIRM 或 DENY。\n\n";
                return true;
            }

            var localizedFullOrderMatch = SafeRegexMatch(
                normalized,
                @"^(?:您|你)\s*(?:已)?请求订购\s*(?<item>[^。.\r\n]+?)[。.](?:\s*数量\s*[:：]\s*(?<amount>\d+)[。.]?)?\s*(?<warranty>你享有免费保修！\s*)?(?:商品总价|物品总价|单件总价|总价)\s*[:：.\s]*(?<cost>\$?\s*[+-]?\d+(?:\.\d+)?)(?:[\s:：.。]*)\s*请输入\s+CONFIRM\s+或\s+DENY[。.]?\s*$",
                RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (localizedFullOrderMatch.Success)
            {
                var item = BuildTerminalLocalizedItemName(ToSingularTerminalItem(localizedFullOrderMatch.Groups["item"].Value));
                var amount = localizedFullOrderMatch.Groups["amount"].Success
                    ? $"数量：{localizedFullOrderMatch.Groups["amount"].Value}。"
                    : string.Empty;
                var warranty = localizedFullOrderMatch.Groups["warranty"].Success ? "\n你享有免费保修！" : string.Empty;
                var cost = NormalizeTransactionCost(localizedFullOrderMatch.Groups["cost"].Value);
                translated = $"\n\n你已请求订购 {item}。{amount}{warranty}\n总价：{cost}。\n\n请输入 CONFIRM 或 DENY。\n\n";
                return true;
            }

            var warrantyCostMatch = SafeRegexMatch(
                normalized,
                @"^You have a free warranty!\s+(?:(?:Total cost(?: of items?)?|商品总价|总价)\s*:?\s*(?<cost>.+?)\.)\s*$",
                RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (warrantyCostMatch.Success)
            {
                translated = $"你享有免费保修！\n总价：{NormalizeTransactionCost(warrantyCostMatch.Groups["cost"].Value)}。";
                return true;
            }

            var englishLineMatch = SafeRegexMatch(
                normalized,
                @"^You have requested to order (?<item>.+?)\.\s*$",
                RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (englishLineMatch.Success)
            {
                translated = $"\u4f60\u5df2\u8bf7\u6c42\u8ba2\u8d2d {BuildTerminalLocalizedItemName(englishLineMatch.Groups["item"].Value)}\u3002";
                return true;
            }

            var mixedChineseLineMatch = SafeRegexMatch(
                normalized,
                @"^(?:您|你)已请求订购\s+(?<item>.+?)[。.]?\s*$",
                RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (mixedChineseLineMatch.Success)
            {
                translated = $"\u4f60\u5df2\u8bf7\u6c42\u8ba2\u8d2d {BuildTerminalLocalizedItemName(mixedChineseLineMatch.Groups["item"].Value)}\u3002";
                return true;
            }

            if (string.Equals(normalized, "You have a free warranty!", System.StringComparison.OrdinalIgnoreCase))
            {
                translated = "\u4f60\u4eab\u6709\u514d\u8d39\u4fdd\u4fee\uff01";
                return true;
            }

            var totalCostMatch = SafeRegexMatch(
                normalized,
                @"^(?:Total cost(?: of items?)?|商品总价|总价)(?:[ \t]*[:：][ \t]*|[ \t]+|(?=\$|[+-]?\d|\[totalCost\]))(?<cost>[^\s:：.。][^\r\n]*?)[.。]?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (totalCostMatch.Success)
            {
                translated = $"总价：{NormalizeTransactionCost(totalCostMatch.Groups["cost"].Value)}。";
                return true;
            }

            if (SafeRegexMatch(
                    normalized,
                    @"^Please\s+CONFIRM\s+or\s+DENY\.?$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Success)
            {
                translated = "\u8bf7\u8f93\u5165 CONFIRM \u6216 DENY\u3002";
                return true;
            }

            return false;
        }

        public static string NormalizeTransactionCost(string cost)
        {
            var normalized = SafeRegexReplace(cost ?? string.Empty, @"\s+", " ", RegexOptions.CultureInvariant).Trim();
            var match = SafeRegexMatch(
                normalized,
                @"(?<cost>\$?\s*[+-]?\d+(?:\.\d+)?)",
                RegexOptions.CultureInvariant);
            return match.Success
                ? SafeRegexReplace(match.Groups["cost"].Value, @"\s+", string.Empty, RegexOptions.CultureInvariant)
                : normalized.Trim(' ', '.', ':', '\uff1a', '\u3002');
        }

        public static bool TranslateOrderedItemConfirmation(string source, out string translated)
        {
            translated = source;
            if (!TrySafeRegexMatch(OrderedTerminalItemConfirmationRegex, source, out var match) || !match.Success)
            {
                return false;
            }

            var item = BuildTerminalLocalizedItemName(match.Groups["item"].Value.Trim());
            var credits = match.Groups["credits"].Value.Trim();
            var rest = match.Groups["rest"].Value.Trim();
            if (rest.Length == 0)
            {
                translated = $"\u5df2\u8ba2\u8d2d {item}\u3002\n\u4f60\u7684\u65b0\u4f59\u989d\u4e3a {credits}\u3002";
                return true;
            }

            var normalizedRest = TranslateOrderDetail(rest);
            translated = $"\u5df2\u8ba2\u8d2d {item}\u3002\n\u4f60\u7684\u65b0\u4f59\u989d\u4e3a {credits}\u3002\n\n{normalizedRest}";
            return true;
        }

        public static string StandardizeCruiserWarrantyText(string source)
        {
            if (string.IsNullOrEmpty(source) ||
                (!source.Contains("warranty", System.StringComparison.OrdinalIgnoreCase) &&
                 !source.Contains("Cruiser", System.StringComparison.OrdinalIgnoreCase)))
            {
                return source;
            }

            return SafeRegexReplace(TerminalCruiserWarrantyRegex, source, TerminalCruiserWarrantyLocalizedText);
        }

        public static string TranslateOrderDetail(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return string.Empty;
            }

            var normalized = SafeRegexReplace(source, @"\s+", " ").Trim();
            var warranty = StandardizeCruiserWarrantyText(normalized);
            if (!string.Equals(warranty, normalized, System.StringComparison.Ordinal))
            {
                return SanitizeTranslatedText(warranty);
            }

            // Translate complete instructions before generic patterns can consume their opening words.
            var translated = TranslateTerminalOutputBody(TranslateOrderDetailPhrases(normalized));
            translated = TranslateOrderDetailPhrases(translated);
            translated = StandardizeCruiserWarrantyText(translated);
            return SanitizeTranslatedText(translated);
        }

        public static string TranslateOrderDetailPhrases(string source)
        {
            var translated = source;
            translated = ReplaceIgnoreCase(translated, "comes with a complementary glass bowl", "附送一个玻璃鱼缸");
            translated = ReplaceIgnoreCase(translated, "will make everyone feel at home", "让每个人都有宾至如归的感觉");
            translated = ReplaceIgnoreCase(
                translated,
                "Press [B] to rearrange objects in your ship and [V] to confirm.",
                "按 [B] 调整飞船内物品位置，按 [V] 确认。");
            translated = ReplaceIgnoreCase(
                translated,
                "Press [B] to rearrange fish in your ship and [V] to confirm.",
                "按 [B] 调整飞船里的金鱼位置，按 [V] 确认。");
            translated = ReplaceIgnoreCase(
                translated,
                "Press the button to activate the teleporter. It will teleport whoever is currently being monitored on the ship's radar. You will not be able to keep any of your held items through the teleport. It takes about 10 seconds to recharge.",
                "按下按钮即可启动传送器。它会传送当前在飞船雷达监视中的目标。传送过程中将无法保留手持物品。冷却时间约 10 秒。");
            translated = ReplaceIgnoreCase(
                translated,
                "Press the button and step onto the inverse teleporter while it activates.",
                "按下按钮，并在反向传送器启动时站上去。");
            translated = ReplaceIgnoreCase(
                translated,
                "Use the light switch to enable cozy lights.",
                "使用灯光开关即可开启暖光灯串。");
            translated = ReplaceIgnoreCase(
                translated,
                "Use the light switch to enable the disco.",
                "使用灯光开关即可开启迪斯科球。");
            translated = ReplaceIgnoreCase(
                translated,
                "Your electric chair can be activated by any powerful source of voltage!",
                "你的电椅可由任何强大电压源激活！");
            translated = ReplaceIgnoreCase(
                translated,
                "Hold the cord to activate the loud horn.",
                "拉住绳索即可鸣响扬声喇叭。");
            translated = TranslateSignalTransmitterInstructions(translated, out var signalTranslated)
                ? signalTranslated
                : translated;
            return translated;
        }

        public static bool TranslateSignalTransmitterInstructions(string source, out string translated)
        {
            translated = SafeRegexReplace(
                SignalTransmitterInstructionsRegex,
                source,
                "\u4fe1\u53f7\u7ffb\u8bd1\u5668\u53ef\u901a\u8fc7 \"transmit\" \u547d\u4ee4\u6fc0\u6d3b\uff0c\u540e\u63a5\u4e0d\u8d85\u8fc7 10 \u4e2a\u5b57\u7b26\u7684\u6d88\u606f\u3002");
            return !string.Equals(translated, source, System.StringComparison.Ordinal);
        }
    }
}
