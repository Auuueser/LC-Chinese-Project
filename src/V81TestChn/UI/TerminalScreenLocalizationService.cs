using System;

namespace V81TestChn;

internal static class TerminalScreenLocalizationService
{
    private static int _lastProcessedNodeId;
    private static string? _lastProcessedOutput;

    public static void ApplyTextPostProcess(TerminalNode? node, ref string result)
    {
        if (TerminalCommandLocalizationService.IsGuideText(result))
        {
            _lastProcessedNodeId = node == null ? 0 : node.GetInstanceID();
            _lastProcessedOutput = result;
            return;
        }
        if (node != null) result = TranslationService.RestorePurchaseConfirmationName(OriginalResourceStateService.GetOriginalTerminalNodeDisplayText(node), result);
        var translated = TranslationService.TranslateTerminalOutputForNode(result, node != null && node.clearPreviousText);
        if (node != null) translated = TranslationService.RestorePurchaseConfirmationName(OriginalResourceStateService.GetOriginalTerminalNodeDisplayText(node), translated);
        if (StoryLogNameLocalizationService.IsLog(node)) translated = StoryLogNameLocalizationService.Normalize(translated);
        translated = TerminalCommandLocalizationService.AppendGuide(translated);
        translated = TerminalCommandLocalizationService.StyleHelp(translated);
        if (translated != result)
        {
            result = translated;
            Plugin.ReportTranslationHit();
        }

        _lastProcessedNodeId = node == null ? 0 : node.GetInstanceID();
        _lastProcessedOutput = result;
    }

    public static void ApplyScreenFallback(Terminal? terminal, string reason)
    {
        if (terminal?.screenText?.textComponent == null)
        {
            return;
        }

        var original = terminal.screenText.text ?? string.Empty;
        terminal.screenText.richText = true;
        terminal.screenText.textComponent.richText = true;
        if (WasJustProcessed(terminal, original))
        {
            _lastProcessedNodeId = 0;
            _lastProcessedOutput = null;
            FontFallbackService.ApplyFallback(terminal.screenText.textComponent, original);
            return;
        }

        string translated;
        if (TerminalFormatterCompatibility.OwnsPage(terminal.currentNode))
        {
            if (terminal.textAdded != 0) return;
            translated = TerminalFormatterCompatibility.TranslatePage(original);
        }
        else
        {
            var clearPreviousText = terminal.currentNode == null || terminal.currentNode.clearPreviousText;
            translated = TranslationService.TranslateTerminalOutputForNode(original, clearPreviousText);
            if (StoryLogNameLocalizationService.IsLog(terminal.currentNode)) translated = StoryLogNameLocalizationService.Normalize(translated);
            translated = TerminalCommandLocalizationService.StyleHelp(TerminalCommandLocalizationService.AppendGuide(translated));
        }
        if (!string.Equals(original, translated, StringComparison.Ordinal))
        {
            var canRestoreModifyingText = false;
            var previousModifyingText = false;
            try
            {
                previousModifyingText = terminal.modifyingText;
                terminal.modifyingText = true;
                canRestoreModifyingText = true;
            }
            catch (Exception)
            {
                // Keep terminal localization best-effort if a future game build changes this private field.
            }

            try
            {
                terminal.currentText = translated;
                terminal.textAdded = 0;
                terminal.screenText.text = translated;
                terminal.currentText = terminal.screenText.text;
                terminal.textAdded = 0;
            }
            finally
            {
                if (canRestoreModifyingText)
                {
                    try
                    {
                        terminal.modifyingText = previousModifyingText;
                    }
                    catch (Exception)
                    {
                        // Do not break terminal output during a game-version transition.
                    }
                }
            }

            Plugin.ReportTranslationHit();
        }

        terminal.screenText.richText = true;
        terminal.screenText.textComponent.richText = true;
        FontFallbackService.ApplyFallback(terminal.screenText.textComponent, terminal.screenText.text);
    }

    public static void ClearRuntimeCache()
    {
        _lastProcessedNodeId = 0;
        _lastProcessedOutput = null;
    }

    public static void ApplyFontFallback(Terminal? terminal)
    {
        if (terminal?.screenText?.textComponent == null)
        {
            return;
        }

        FontFallbackService.ApplyFallback(terminal.screenText.textComponent, terminal.screenText.text);
    }

    private static bool WasJustProcessed(Terminal terminal, string screenText)
    {
        if (string.IsNullOrEmpty(_lastProcessedOutput) ||
            terminal.currentNode == null ||
            terminal.currentNode.GetInstanceID() != _lastProcessedNodeId)
        {
            return false;
        }

        return string.Equals(screenText, _lastProcessedOutput, StringComparison.Ordinal) ||
               screenText.EndsWith(_lastProcessedOutput, StringComparison.Ordinal);
    }

}
