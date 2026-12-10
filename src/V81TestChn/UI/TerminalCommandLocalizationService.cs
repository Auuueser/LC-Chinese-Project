using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using UnityEngine;

namespace V81TestChn;

internal static class TerminalCommandLocalizationService
{
    private static ConfigEntry<bool>? _chinese;
    private static ConfigEntry<bool>? _pinyin;
    private static ConfigEntry<bool>? _guide;
    private static ConfigEntry<bool>? _initials;
    private static ConfigEntry<bool>? _destinations;
    private static readonly Dictionary<string, TerminalNode> GuideNodes = new(StringComparer.OrdinalIgnoreCase);
    private static TerminalNode? _searchGuideNode;
    private static Dictionary<string, string> _guidePages = TerminalHelpContent.BuildWithOptions(true, true, true, false);
    private static LocalizationLocale _guidePagesLocale = LocalizationLocale.ZhCN;

    private sealed class Rules
    {
        internal TerminalInputRules Input = null!;
        internal readonly TerminalRegistrationState State = new();
        internal string[]? PendingChoiceCommands;
        internal string? CurrentGuidePageKey;
    }

    private static ConditionalWeakTable<Terminal, Rules> _rules = new();
    [ThreadStatic] private static string? _original;
    [ThreadStatic] private static string? _resolved;
    [ThreadStatic] private static Terminal? _parsingTerminal;
    private static TerminalNode? _feedback;
    private static readonly (string Plain, string Styled)[] HelpHeadingStyles =
        new[] { "Moons", "Store", "Bestiary", "Storage", "Other" }
            .Select(name => ("〈" + name + "〉", "<color=#A0A0A0>〈" + name + "〉</color>"))
            .ToArray();

    internal static void Initialize(ConfigFile config)
    {
        const string section = "06 终端 - 中文输入";
        _chinese = config.Bind(section, "EnableChineseCommands", true, "允许输入中文命令与物品名称，例如：商店、购买 手电筒 2、买手电2。仍使用原版确认流程。");
        _pinyin = config.Bind(section, "EnablePinyinCommands", true, "允许输入已登记中文命令和名称的完整拼音，例如 shangdian、goumai shoudiantong 2。同音词显示编号候选，不自动猜测执行。");
        RemoveRetiredInputSetting(config, section);
        _initials = config.Bind(section, "EnablePinyinInitials", true, "允许拼音首字母，例如 gm sd 2（购买手电）、sd2、qh（切换监控目标）。同名缩写显示编号候选，可输入数字选择。");
        LiveConfigRegistration.RegisterBool(_initials);
        _destinations = config.Bind(section, "EnableDestinationCommands", false, "允许输入公司大楼与原版 11 颗星球的中文、拼音和首字母（如 公司、gs、泰坦、tt、前往 泰坦）。默认关闭；开启后仍走原版确认流程，不影响第三方模组星球。");
        LiveConfigRegistration.RegisterBool(_destinations);
        _guide = config.Bind(section, "ShowChineseCommandGuide", true, "在终端帮助页显示中文教程命令入口，输入 中文教程 或 zhhelp 查看独立教程页。关闭后仍可使用已启用的输入方式。");
        LiveConfigRegistration.RegisterBool(_chinese);
        LiveConfigRegistration.RegisterBool(_pinyin);
        LiveConfigRegistration.RegisterBool(_guide);
        _chinese.SettingChanged += RefreshGuidePages;
        _pinyin.SettingChanged += RefreshGuidePages;
        _initials.SettingChanged += RefreshGuidePages;
        _destinations.SettingChanged += RefreshGuidePages;
        LocaleService.LocaleChanged -= OnLocaleChanged;
        LocaleService.LocaleChanged += OnLocaleChanged;
        RefreshGuidePages(null, EventArgs.Empty);
    }

    private static void OnLocaleChanged(LocalizationLocale _)
    {
        _rules = new ConditionalWeakTable<Terminal, Rules>();
        RefreshGuidePages(null, EventArgs.Empty);
    }

    private static void EnsureGuidePagesCurrent()
    {
        if (_guidePagesLocale != LocaleService.CurrentLocale)
        {
            RefreshGuidePages(null, EventArgs.Empty);
        }
    }

    internal static void Register(Terminal terminal)
    {
        if (terminal?.terminalNodes?.allKeywords == null) return;
        if (!_rules.TryGetValue(terminal, out var cached))
        {
            cached = new Rules();
            _rules.Add(terminal, cached);
        }
        if (!CaptureRegistrationState(terminal, cached.State) && cached.Input != null) return;
        cached.Input = null!;
        cached.PendingChoiceCommands = null;
        PrepareGuideNodes();
        var keywords = terminal.terminalNodes.allKeywords;
        var input = new TerminalInputRules(keywords.Where(k => k != null).Select(k => k.word));
        var seenBuyItems = new Dictionary<int, string>();
        var seenUnlockables = new Dictionary<int, string>();
        var seenCreatures = new Dictionary<int, string>();
        var seenLogs = new Dictionary<int, string>();
        foreach (var keyword in keywords)
            if (keyword != null && (keyword.accessTerminalObjects || TerminalInputRules.RetiredVanillaKeywords.Contains(keyword.word)))
                input.PreserveNativeKeyword(keyword.word);
        foreach (var verb in keywords)
        {
            if (verb?.compatibleNouns == null || verb.word is not ("buy" or "info" or "view" or "return" or "route")) continue;
            foreach (var noun in verb.compatibleNouns)
            {
                if (noun?.noun == null || noun.noun.accessTerminalObjects || noun.result == null) continue;
                var nounWord = noun.noun.word;
                if (TerminalInputRules.RetiredVanillaKeywords.Contains(nounWord))
                {
                    input.PreserveNativeKeyword(nounWord);
                    continue;
                }
                if (verb.word == "route" || noun.result.buyRerouteToMoon >= 0)
                {
                    input.RegisterDestination(nounWord);
                    continue;
                }
                if (verb.word.Equals("buy", StringComparison.OrdinalIgnoreCase)) input.RegisterPurchasable(nounWord);
                else if (verb.word.Equals("info", StringComparison.OrdinalIgnoreCase)) input.RegisterInfoTarget(nounWord);
                else if (verb.word.Equals("view", StringComparison.OrdinalIgnoreCase)) input.RegisterViewTarget(nounWord);
                RegisterNodeAliases(input, terminal, nounWord, noun.result, 0, seenBuyItems, seenUnlockables, seenCreatures, seenLogs);
            }
        }
        input.CompleteRegistration();
        cached.Input = input;
    }

    private static bool CaptureRegistrationState(Terminal terminal, TerminalRegistrationState state)
    {
        state.Begin();
        var keywords = terminal.terminalNodes.allKeywords;
        state.Observe(keywords, a: keywords.Length);
        foreach (var keyword in keywords)
        {
            state.Observe(keyword, keyword?.word, keyword != null && keyword.accessTerminalObjects ? 1 : 0);
            if (keyword == null || keyword.compatibleNouns == null || keyword.word is not ("buy" or "info" or "view" or "return" or "route")) continue;
            state.Observe(keyword.compatibleNouns, a: keyword.compatibleNouns.Length);
            foreach (var noun in keyword.compatibleNouns)
            {
                state.Observe(noun?.noun, noun?.noun?.word, noun?.noun != null && noun.noun.accessTerminalObjects ? 1 : 0);
                ObserveNode(state, noun?.result, 0);
            }
        }
        state.Observe(terminal.buyableItemsList);
        if (terminal.buyableItemsList != null)
            foreach (var item in terminal.buyableItemsList) state.Observe(item, item?.itemName);
        state.Observe(terminal.buyableVehicles);
        if (terminal.buyableVehicles != null)
            foreach (var vehicle in terminal.buyableVehicles) state.Observe(vehicle, vehicle?.vehicleDisplayName);
        state.Observe(terminal.enemyFiles);
        if (terminal.enemyFiles != null)
            foreach (var node in terminal.enemyFiles) state.Observe(node, node?.creatureName, node?.creatureFileID ?? -1);
        state.Observe(terminal.logEntryFiles);
        if (terminal.logEntryFiles != null)
            foreach (var node in terminal.logEntryFiles) state.Observe(node, node?.creatureName, node?.storyLogFileID ?? -1);
        var unlockables = StartOfRound.Instance?.unlockablesList?.unlockables;
        state.Observe(unlockables);
        if (unlockables != null)
            foreach (var item in unlockables) state.Observe(item, item?.unlockableName);
        return state.End();
    }

    private static void ObserveNode(TerminalRegistrationState state, TerminalNode? node, int depth)
    {
        state.Observe(node, node?.creatureName, a: node?.buyItemIndex ?? -1, b: node?.creatureFileID ?? -1,
            c: node?.storyLogFileID ?? -1, d: node?.shipUnlockableID ?? -1);
        if (node == null) return;
        state.Observe(node.terminalOptions, a: node.buyRerouteToMoon, b: node.buyVehicleIndex);
        if (depth >= 2 || node.terminalOptions == null) return;
        foreach (var option in node.terminalOptions)
        {
            state.Observe(option?.noun, option?.noun?.word);
            if (option?.noun != null && option.noun.word == "confirm") ObserveNode(state, option.result, depth + 1);
        }
    }

    private static void RegisterNodeAliases(
        TerminalInputRules rules,
        Terminal terminal,
        string word,
        TerminalNode node,
        int depth,
        Dictionary<int, string> seenBuyItems,
        Dictionary<int, string> seenUnlockables,
        Dictionary<int, string> seenCreatures,
        Dictionary<int, string> seenLogs)
    {
        if (TerminalInputRules.RetiredVanillaKeywords.Contains(word)) return;
        if (node.buyRerouteToMoon >= 0)
        {
            rules.RegisterDestination(word);
            return;
        }
        string? name = null;
        var duplicateEntity = false;
        if (node.buyItemIndex >= 0 && terminal.buyableItemsList != null && node.buyItemIndex < terminal.buyableItemsList.Length)
        {
            if (IsDuplicateTarget(seenBuyItems, node.buyItemIndex, word)) duplicateEntity = true;
            else name = OriginalResourceStateService.GetOriginalItemName(terminal.buyableItemsList[node.buyItemIndex]);
        }
        else if (node.buyVehicleIndex >= 0 && terminal.buyableVehicles != null && node.buyVehicleIndex < terminal.buyableVehicles.Length)
        {
            name = terminal.buyableVehicles[node.buyVehicleIndex]?.vehicleDisplayName;
        }
        else if (node.creatureFileID >= 0 && terminal.enemyFiles != null)
        {
            if (IsDuplicateTarget(seenCreatures, node.creatureFileID, word)) duplicateEntity = true;
            else name = OriginalResourceStateService.GetOriginalTerminalNodeCreatureName(terminal.enemyFiles.FirstOrDefault(n => n != null && n.creatureFileID == node.creatureFileID));
        }
        else if (node.storyLogFileID >= 0 && terminal.logEntryFiles != null)
        {
            if (IsDuplicateTarget(seenLogs, node.storyLogFileID, word)) duplicateEntity = true;
            else name = OriginalResourceStateService.GetOriginalTerminalNodeCreatureName(terminal.logEntryFiles.FirstOrDefault(n => n != null && n.storyLogFileID == node.storyLogFileID));
        }
        else if (node.shipUnlockableID >= 0 && StartOfRound.Instance?.unlockablesList?.unlockables != null &&
                 node.shipUnlockableID < StartOfRound.Instance.unlockablesList.unlockables.Count)
        {
            if (IsDuplicateTarget(seenUnlockables, node.shipUnlockableID, word)) duplicateEntity = true;
            else name = StartOfRound.Instance.unlockablesList.unlockables[node.shipUnlockableID].unlockableName;
        }
        if (duplicateEntity) return;
        if (string.IsNullOrWhiteSpace(name))
            name = OriginalResourceStateService.GetOriginalTerminalNodeCreatureName(node);
        // Stop once the outer node already identified a known entity; vanilla starter
        // furniture (file cabinet, cupboard, bunkbeds) erroneously reuse ToiletBuyConfirm
        // on their confirm option, which would otherwise bind '马桶/mt' to all four.
        if (RegisterKnownName(rules, word, name)) return;
        if (depth >= 2 || node.terminalOptions == null) return;
        foreach (var option in node.terminalOptions)
            if (option?.result != null && option.noun != null && option.noun.word == "confirm")
                RegisterNodeAliases(rules, terminal, word, option.result, depth + 1, seenBuyItems, seenUnlockables, seenCreatures, seenLogs);
    }

    private static bool IsDuplicateTarget(Dictionary<int, string> seen, int id, string word)
    {
        if (seen.TryGetValue(id, out var existing))
            return !existing.Equals(word, StringComparison.OrdinalIgnoreCase);
        seen[id] = word;
        return false;
    }

    internal static bool RegisterKnownName(TerminalInputRules rules, string word, string? name)
    {
        if (!TerminalInputRules.TryFindDefinition(name, out var definition)) return false;
        rules.RegisterDefinition(word, definition);
        return true;
    }

    internal static void ClearSessionState(Terminal? terminal)
    {
        if (terminal != null && _rules.TryGetValue(terminal, out var rules))
        {
            rules.PendingChoiceCommands = null;
            rules.CurrentGuidePageKey = null;
        }
    }

    internal static bool Prepare(Terminal terminal, ref TerminalNode result)
    {
        ClearParse();
        if (terminal?.screenText == null || terminal.textAdded <= 0) return true;
        var text = terminal.screenText.text;
        if (terminal.textAdded > text.Length) return true;
        var source = text.Substring(text.Length - terminal.textAdded);

        if (!_rules.TryGetValue(terminal, out var rules) || rules.Input == null)
        {
            Register(terminal);
            if (!_rules.TryGetValue(terminal, out rules) || rules.Input == null) return true;
        }

        // 1. Handle numbered choice follow-up ONLY while still viewing our disambiguation prompt.
        if (rules.PendingChoiceCommands != null)
        {
            var pending = rules.PendingChoiceCommands;
            rules.PendingChoiceCommands = null;
            if (ReferenceEquals(terminal.currentNode, _feedback) &&
                TryResolvePendingChoice(source, pending, out var chosenCommand))
            {
                _parsingTerminal = terminal;
                _original = source;
                _resolved = chosenCommand;
                return true;
            }
        }

        // 2. Handle quick next/prev page navigation while viewing a guide page.
        var isOverride = terminal.currentNode != null && terminal.currentNode.overrideOptions;
        if (!isOverride && rules.CurrentGuidePageKey != null)
        {
            var stillOnGuide = IsActiveGuideNode(terminal.currentNode);
            var activeKey = rules.CurrentGuidePageKey;
            if (!stillOnGuide)
            {
                rules.CurrentGuidePageKey = null;
            }
            else if (TryResolveGuideStep(source, activeKey, out var nextKey))
            {
                rules.CurrentGuidePageKey = nextKey;
                result = GetOrPrepareGuideNode(nextKey);
                return false;
            }
            else
            {
                rules.CurrentGuidePageKey = null;
            }
        }

        // 3. Handle zhhelp / 中文教程 (including search subcommand).
        if (!isOverride && (_guide?.Value ?? true) && IsGuideCommand(source))
        {
            // A registered external command has precedence over our optional help shortcut.
            var normalizedCommand = TerminalInputRules.NormalizeFullWidth(source).Trim().Split(' ')[0];
            if (terminal.terminalNodes?.allKeywords != null && terminal.terminalNodes.allKeywords.Any(k =>
                k != null && string.Equals(k.word, normalizedCommand, StringComparison.OrdinalIgnoreCase))) return true;

            if (TryGetGuideSearchQuery(source, out var searchQuery))
            {
                rules.CurrentGuidePageKey = null;
                result = GetSearchGuideNode(searchQuery, _destinations?.Value ?? false);
                return false;
            }

            var page = GetGuidePageKey(source);
            rules.CurrentGuidePageKey = page;
            result = GetOrPrepareGuideNode(page);
            return false;
        }

        rules.Input.EnableInitials = _initials?.Value ?? true;
        rules.Input.EnableDestinations = _destinations?.Value ?? false;
        rules.Input.ActiveConfirmationKind = isOverride
            ? ClassifyConfirmationNode(terminal.currentNode)
            : TerminalInputRules.ConfirmationKind.Generic;
        var resolved = rules.Input.Resolve(source, _chinese?.Value ?? true, _pinyin?.Value ?? true, isOverride, out var ambiguous);
        if (ambiguous.Length > 0)
        {
            var count = Math.Min(ambiguous.Length, 12);
            var shownCandidates = ambiguous.Take(count).ToArray();
            var shownCommands = rules.Input.LastAmbiguousCommands.Length >= count
                ? rules.Input.LastAmbiguousCommands.Take(count).ToArray()
                : shownCandidates;
            rules.PendingChoiceCommands = shownCommands;
            if (_feedback == null)
            {
                _feedback = ScriptableObject.CreateInstance<TerminalNode>();
                _feedback.hideFlags = HideFlags.HideAndDontSave;
                _feedback.clearPreviousText = true;
            }
            _feedback.displayText = BuildAmbiguousFeedbackText(shownCandidates);
            result = _feedback;
            return false;
        }
        _parsingTerminal = terminal;
        _original = source;
        _resolved = resolved;
        return true;
    }

    internal static TerminalInputRules.ConfirmationKind ClassifyConfirmationNode(TerminalNode? node)
    {
        if (node == null || !node.overrideOptions) return TerminalInputRules.ConfirmationKind.Generic;
        var direct = ClassifyConfirmationFields(node.buyItemIndex, node.buyVehicleIndex, node.shipUnlockableID, node.buyRerouteToMoon);
        if (direct != TerminalInputRules.ConfirmationKind.Generic) return direct;
        if (node.terminalOptions != null)
        {
            foreach (var option in node.terminalOptions)
            {
                if (option?.noun == null || option.result == null) continue;
                if (!option.noun.word.Equals("confirm", StringComparison.OrdinalIgnoreCase)) continue;
                var nested = ClassifyConfirmationFields(
                    option.result.buyItemIndex,
                    option.result.buyVehicleIndex,
                    option.result.shipUnlockableID,
                    option.result.buyRerouteToMoon);
                if (nested != TerminalInputRules.ConfirmationKind.Generic) return nested;
            }
        }
        return TerminalInputRules.ConfirmationKind.Generic;
    }

    internal static TerminalInputRules.ConfirmationKind ClassifyConfirmationFields(
        int buyItemIndex,
        int buyVehicleIndex,
        int shipUnlockableID,
        int buyRerouteToMoon)
    {
        if (buyItemIndex >= 0 || buyItemIndex == -7 || buyVehicleIndex >= 0 || shipUnlockableID >= 0)
            return TerminalInputRules.ConfirmationKind.Purchase;
        if (buyRerouteToMoon >= 0 || buyRerouteToMoon == -2)
            return TerminalInputRules.ConfirmationKind.Route;
        return TerminalInputRules.ConfirmationKind.Generic;
    }

    internal static bool TryResolvePendingChoice(string source, string[] commands, out string chosen)
    {
        chosen = string.Empty;
        if (commands == null || commands.Length == 0 || string.IsNullOrWhiteSpace(source)) return false;
        var normalized = TerminalInputRules.NormalizeFullWidth(source).Trim();
        if (normalized.Length == 0 || !normalized.All(c => c >= '0' && c <= '9')) return false;
        if (!int.TryParse(normalized, out var index) || index < 1 || index > commands.Length) return false;
        chosen = commands[index - 1];
        return true;
    }

    internal static string BuildAmbiguousFeedbackText(string[] candidates)
    {
        var lines = new List<string>(candidates.Length);
        for (var i = 0; i < candidates.Length; i++)
        {
            var key = candidates[i];
            var display = FormatCandidateName(key);
            lines.Add($"{i + 1}. {display} <color=#A0A0A0>({key})</color>");
        }
        var range = candidates.Length == 1 ? "1" : $"1-{candidates.Length}";
        var feedback = "\n输入有多个匹配项，请输入编号选择，或重新输入更完整的名称：\n\n" +
            string.Join("\n", lines) +
            $"\n\n输入 {range} 执行对应命令，输入其他内容取消。\n";
        return TraditionalChineseOutputAdapter.ConvertForActiveLocale(feedback);
    }

    private static string FormatCandidateName(string keyword)
    {
        var primary = TerminalInputRules.GetPrimaryChineseName(keyword);
        if (!string.IsNullOrEmpty(primary)) return primary;
        var localized = TranslationService.BuildTerminalLocalizedItemName(keyword);
        return !string.IsNullOrWhiteSpace(localized) ? localized : keyword;
    }

    internal static void RewriteParserInput(Terminal terminal, ref string source)
    {
        // Vanilla shortens unknown words until a prefix matches; "cancel" reaches the "c" in "confirm".
        if (source.Trim().Equals("cancel", StringComparison.OrdinalIgnoreCase) &&
            terminal.currentNode is { overrideOptions: true, terminalOptions: { } options } &&
            options.Any(option => option?.noun?.word == "confirm" && option.result?.terminalEvent == "ejectPlayers"))
        {
            source = "deny";
            return;
        }
        if (ReferenceEquals(terminal, _parsingTerminal) && source == _original && _resolved != null) source = _resolved;
    }

    internal static int GetInputLimit(int original)
        => (_chinese?.Value ?? true) || (_pinyin?.Value ?? true) || (_initials?.Value ?? true) || (_destinations?.Value ?? false)
            ? Math.Max(original, 128)
            : original;

    internal static void ClearParse() { _parsingTerminal = null; _original = null; _resolved = null; }

    internal static string AppendGuide(string text)
    {
        if (!(_guide?.Value ?? true) || text.Contains(">中文教程", StringComparison.Ordinal) ||
            !(text.Contains("〈Moons〉", StringComparison.Ordinal) && text.Contains("〈Store〉", StringComparison.Ordinal) && text.Contains("〈Storage〉", StringComparison.Ordinal))) return text;
        var entry = "\n\n>中文教程 <color=#A0A0A0>（zhhelp）</color>\n输入“中文教程”查看中文、拼音与首字母输入规则。\n\n";
        return text.TrimEnd() + TraditionalChineseOutputAdapter.ConvertForActiveLocale(entry);
    }

    internal static bool IsGuideCommand(string source)
    {
        var normalized = TerminalInputRules.NormalizeTraditionalChineseInput(TerminalInputRules.NormalizeFullWidth(source)).Trim();
        var words = normalized.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return false;
        var head = words[0].ToLowerInvariant();
        if (head is not ("中文教程" or "中文帮助" or "zhhelp" or "zhongwenjiaocheng" or "zwjc")) return false;
        if (words.Length <= 2) return true;
        var sub = words[1].ToLowerInvariant();
        return sub is "查" or "搜" or "搜索" or "搜寻" or "find" or "search" or "?";
    }

    internal static bool TryGetGuideSearchQuery(string source, out string query)
    {
        query = string.Empty;
        var rawWords = TerminalInputRules.NormalizeFullWidth(source).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (rawWords.Length < 2) return false;
        var sub = TerminalInputRules.NormalizeTraditionalChineseInput(rawWords[1]).ToLowerInvariant();
        if (sub is not ("查" or "搜" or "搜索" or "搜寻" or "find" or "search" or "?")) return false;
        query = rawWords.Length > 2 ? string.Join(" ", rawWords.Skip(2)) : string.Empty;
        return true;
    }

    internal static bool TryResolveGuideStep(string source, string currentKey, out string nextKey)
    {
        nextKey = string.Empty;
        EnsureGuidePagesCurrent();
        var normalized = TerminalInputRules.NormalizeTraditionalChineseInput(TerminalInputRules.NormalizeFullWidth(source)).Trim().ToLowerInvariant();
        var delta = normalized switch
        {
            "n" or "next" or "下一页" or "下页" => 1,
            "p" or "prev" or "上一页" or "上页" => -1,
            _ => 0
        };
        if (delta == 0) return false;
        return TerminalHelpContent.TryGetAdjacentPageKey(_guidePages, currentKey, delta, out nextKey);
    }

    internal static string GetGuidePageKey(string source)
    {
        EnsureGuidePagesCurrent();
        var words = TerminalInputRules.NormalizeTraditionalChineseInput(TerminalInputRules.NormalizeFullWidth(source))
            .Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var key = words.Length == 2 ? words[1].ToLowerInvariant() : "";
        if (key == "规则") key = "rules";
        if (key.StartsWith("命令", StringComparison.Ordinal)) key = "commands" + key.Substring(2);
        if (key.StartsWith("家具", StringComparison.Ordinal)) key = "furniture" + key.Substring(2);
        if (key.StartsWith("商品", StringComparison.Ordinal)) key = "items" + key.Substring(2);
        if (key.StartsWith("服装", StringComparison.Ordinal)) key = "items" + key.Substring(2);
        if (key.StartsWith("图鉴", StringComparison.Ordinal)) key = "bestiary" + key.Substring(2);
        if (key.StartsWith("生物", StringComparison.Ordinal)) key = "bestiary" + key.Substring(2);
        if (key.StartsWith("日志", StringComparison.Ordinal)) key = "logs" + key.Substring(2);
        if (key.StartsWith("卫星", StringComparison.Ordinal)) key = "moons" + key.Substring(2);
        if (key.StartsWith("星球", StringComparison.Ordinal)) key = "moons" + key.Substring(2);
        if (key.StartsWith("导航", StringComparison.Ordinal)) key = "moons" + key.Substring(2);
        return _guidePages.ContainsKey(key) ? key : "";
    }

    internal static bool IsGuideText(string text)
        => text.StartsWith(TerminalHelpContent.Header, StringComparison.Ordinal) ||
           text.StartsWith(TerminalHelpContent.ActiveHeader, StringComparison.Ordinal);
    internal static string BuildGuide() { EnsureGuidePagesCurrent(); return _guidePages[""]; }
    internal static string GetGuidePage(string key) { EnsureGuidePagesCurrent(); return _guidePages[key]; }

    private static bool IsActiveGuideNode(TerminalNode? node)
    {
        if (node == null) return false;
        foreach (var guideNode in GuideNodes.Values)
            if (ReferenceEquals(guideNode, node)) return true;
        return false;
    }

    private static TerminalNode GetOrPrepareGuideNode(string page)
    {
        EnsureGuidePagesCurrent();
        if (!GuideNodes.TryGetValue(page, out var guideNode))
        {
            PrepareGuideNodes();
            guideNode = GuideNodes[page];
        }
        guideNode.displayText = _guidePages[page];
        return guideNode;
    }

    private static TerminalNode GetSearchGuideNode(string query, bool destinations)
    {
        if (_searchGuideNode == null)
        {
            _searchGuideNode = ScriptableObject.CreateInstance<TerminalNode>();
            _searchGuideNode.hideFlags = HideFlags.HideAndDontSave;
            _searchGuideNode.clearPreviousText = true;
        }
        _searchGuideNode.displayText = TerminalHelpContent.BuildSearchPage(query, destinations);
        return _searchGuideNode;
    }

    private static void RefreshGuidePages(object? sender, EventArgs args)
    {
        _guidePagesLocale = LocaleService.CurrentLocale;
        _guidePages = TerminalHelpContent.BuildWithOptions(
            _chinese?.Value ?? true,
            _pinyin?.Value ?? true,
            _initials?.Value ?? true,
            _destinations?.Value ?? false);
    }

    private static void PrepareGuideNodes()
    {
        EnsureGuidePagesCurrent();
        foreach (var pair in _guidePages)
        {
            if (!GuideNodes.TryGetValue(pair.Key, out var node))
            {
                node = ScriptableObject.CreateInstance<TerminalNode>();
                node.hideFlags = HideFlags.HideAndDontSave;
                node.clearPreviousText = true;
                GuideNodes.Add(pair.Key, node);
            }
            node.displayText = pair.Value;
        }
    }

    private static void RemoveRetiredInputSetting(ConfigFile config, string section)
    {
        var definition = new ConfigDefinition(section, "EnableFuzzyCommands");
        var changed = config.Remove(definition);
        var property = typeof(ConfigFile).GetProperty("OrphanedEntries", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (property?.GetValue(config) is System.Collections.IDictionary entries && entries.Contains(definition))
        {
            entries.Remove(definition);
            changed = true;
        }
        if (changed) config.Save();
    }

    internal static string UnstyleHelp(string text)
    {
        foreach (var heading in HelpHeadingStyles)
        {
            text = text.Replace(heading.Styled, heading.Plain);
        }
        return text;
    }

    internal static string StyleHelp(string text)
    {
        // Fixed headings only; never style payloads, arbitrary names, or nested tags.
        foreach (var heading in HelpHeadingStyles)
        {
            text = text.Replace(heading.Styled, heading.Plain).Replace(heading.Plain, heading.Styled);
        }
        return text;
    }

    internal static void Shutdown()
    {
        ClearParse();
        _rules = new ConditionalWeakTable<Terminal, Rules>();
        if (_feedback != null) UnityEngine.Object.Destroy(_feedback);
        _feedback = null;
        if (_searchGuideNode != null) UnityEngine.Object.Destroy(_searchGuideNode);
        _searchGuideNode = null;
        foreach (var node in GuideNodes.Values) if (node != null) UnityEngine.Object.Destroy(node);
        GuideNodes.Clear();
        LocaleService.LocaleChanged -= OnLocaleChanged;
        if (_chinese != null) _chinese.SettingChanged -= RefreshGuidePages;
        if (_pinyin != null) _pinyin.SettingChanged -= RefreshGuidePages;
        if (_initials != null) _initials.SettingChanged -= RefreshGuidePages;
        if (_destinations != null) _destinations.SettingChanged -= RefreshGuidePages;
    }
}
