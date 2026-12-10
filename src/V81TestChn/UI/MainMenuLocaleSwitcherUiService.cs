using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace V81TestChn;

internal static class MainMenuLocaleSwitcherUiService
{
    private const string RootObjectName = "__V81TestChn_MainMenuLocaleSwitcher";
    private const float ButtonSize = 58f;
    private const float CornerMargin = 24f;
    private const float DropdownGap = 6f;
    private const float DropdownWidth = 210f;
    private const float DropdownPadding = 6f;
    private const float RowHeight = 36f;
    private const float RowSpacing = 4f;
    private const float DividerHeight = 1f;
    private const float DividerMargin = 6f;
    private const float BorderThickness = 2f;

    private static readonly Color BorderNormalColor = new(0.95f, 0.45f, 0.14f, 0.95f);
    private static readonly Color BorderOpenColor = new(1.00f, 0.58f, 0.22f, 1.00f);
    private static readonly Color ButtonBgNormalColor = new(0.11f, 0.05f, 0.04f, 0.92f);
    private static readonly Color ButtonBgHoverColor = new(0.25f, 0.11f, 0.06f, 0.96f);
    private static readonly Color ButtonBgPressedColor = new(0.38f, 0.16f, 0.07f, 0.98f);
    private static readonly Color PanelBgColor = new(0.10f, 0.045f, 0.035f, 0.96f);
    private static readonly Color RowInactiveBgColor = new(0.14f, 0.06f, 0.045f, 0.86f);
    private static readonly Color RowActiveBgColor = new(0.30f, 0.13f, 0.05f, 0.96f);
    private static readonly Color RowHoverBgColor = new(0.42f, 0.18f, 0.07f, 0.98f);
    private static readonly Color RowPressedBgColor = new(0.55f, 0.24f, 0.09f, 1.00f);
    private static readonly Color AccentBarColor = new(0.98f, 0.50f, 0.16f, 1.00f);
    private static readonly Color BadgeTextColor = new(1.00f, 0.90f, 0.78f, 1.00f);
    private static readonly Color ArrowTextColor = new(0.95f, 0.52f, 0.18f, 0.95f);
    private static readonly Color RowActiveTextColor = new(1.00f, 0.93f, 0.84f, 1.00f);
    private static readonly Color RowInactiveTextColor = new(0.88f, 0.72f, 0.58f, 0.92f);
    private static readonly Color MarkerActiveColor = new(1.00f, 0.62f, 0.24f, 1.00f);
    private static readonly Color DividerColor = new(0.95f, 0.45f, 0.14f, 0.45f);
    private static readonly Color SpeechButtonBorderColor = new(0.95f, 0.48f, 0.16f, 0.92f);
    private static readonly Color SpeechButtonBgNormalColor = new(0.46f, 0.19f, 0.06f, 0.95f);
    private static readonly Color SpeechButtonBgHoverColor = new(0.64f, 0.27f, 0.08f, 0.98f);
    private static readonly Color SpeechButtonBgPressedColor = new(0.76f, 0.32f, 0.10f, 1.00f);

    private readonly struct LocaleOptionSpec
    {
        public LocaleOptionSpec(LocalizationLocale locale, string label, string shortBadge)
        {
            Locale = locale;
            Label = label;
            ShortBadge = shortBadge;
        }

        public LocalizationLocale Locale { get; }
        public string Label { get; }
        public string ShortBadge { get; }
    }

    // Top: Simplified Chinese (Mainland); below divider: 3 Traditional regions (HK / MO / TW).
    private static readonly LocaleOptionSpec[] LocaleOptions =
    {
        new(LocalizationLocale.ZhCN, "简体（中国大陆）", "简"),
        new(LocalizationLocale.ZhHK, "繁體（中國香港）", "港"),
        new(LocalizationLocale.ZhMO, "繁體（中國澳門）", "澳"),
        new(LocalizationLocale.ZhTW, "繁體（中國台灣）", "台")
    };

    private sealed class OptionRowUi
    {
        public LocalizationLocale Locale;
        public Button Button = null!;
        public Image Background = null!;
        public Image ActiveBorder = null!;
        public Image AccentBar = null!;
        public TextMeshProUGUI MarkerText = null!;
        public TextMeshProUGUI LabelText = null!;
    }

    private static MenuManager? _menu;
    private static int _attachedMenuId;
    private static GameObject? _rootObject;
    private static GameObject? _clickCatcherObject;
    private static GameObject? _dropdownPanelObject;
    private static Image? _buttonBorderImage;
    private static TextMeshProUGUI? _badgeText;
    private static TextMeshProUGUI? _arrowText;
    private static OptionRowUi[]? _optionRows;
    private static TextMeshProUGUI? _speechInstallButtonText;
    private static MainMenuLocaleSwitcherDriver? _driver;
    private static bool _dropdownOpen;
    private static Button? _toggle;
    private static MainMenuLanguageEntry? _entryLink;
    private static readonly List<Button> DropdownButtons = new();
    private static bool _subscribedLocaleChanged;

    internal static bool IsDropdownOpen => _dropdownOpen;

    internal static void AttachToMenuManager(MenuManager? menu)
    {
        if (Plugin.IsRuntimeShuttingDown || menu == null || menu.isInitScene)
        {
            return;
        }

        var menuId = menu.GetInstanceID();
        if (_rootObject != null && _attachedMenuId == menuId)
        {
            _menu = menu;
            RefreshVisualState(LocaleService.CurrentLocale);
            return;
        }

        DestroyUi();

        var canvas = ResolveTargetCanvas(menu);
        if (canvas == null)
        {
            return;
        }

        if (canvas.GetComponent<GraphicRaycaster>() == null)
        {
            canvas.gameObject.AddComponent<GraphicRaycaster>();
        }

        // Remove any leftover duplicate switcher under the same canvas.
        var existing = canvas.transform.Find(RootObjectName);
        if (existing != null)
        {
            UnityEngine.Object.Destroy(existing.gameObject);
        }

        try
        {
            BuildUi(menu, canvas);
            _menu = menu;
            _attachedMenuId = menuId;
            EnsureLocaleSubscription();
            RefreshVisualState(LocaleService.CurrentLocale);
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"MainMenuLocaleSwitcherUiService attach failed: {ex.GetType().Name}: {ex.Message}");
            DestroyUi();
        }
    }

    internal static void Shutdown()
    {
        UnsubscribeLocaleChanged();
        DestroyUi();
        _menu = null;
        _attachedMenuId = 0;
        _dropdownOpen = false;
    }

    internal static void CloseDropdown()
    {
        if (!_dropdownOpen)
        {
            return;
        }

        SetDropdownOpen(false);
    }

    internal static void OnDriverDestroyed(MainMenuLocaleSwitcherDriver driver)
    {
        if (!ReferenceEquals(_driver, driver))
        {
            return;
        }
        ReleaseNavigation();

        _driver = null;
        _rootObject = null;
        _clickCatcherObject = null;
        _dropdownPanelObject = null;
        _buttonBorderImage = null;
        _badgeText = null;
        _arrowText = null;
        _optionRows = null;
        _speechInstallButtonText = null;
        _menu = null;
        _attachedMenuId = 0;
        _dropdownOpen = false;
    }

    private static Canvas? ResolveTargetCanvas(MenuManager menu)
    {
        var anchorSource = menu.menuButtons != null ? menu.menuButtons : menu.gameObject;
        var canvas = anchorSource.GetComponentInParent<Canvas>(true);
        if (canvas == null)
        {
            canvas = menu.GetComponentInChildren<Canvas>(true);
        }

        if (canvas != null && canvas.rootCanvas != null)
        {
            canvas = canvas.rootCanvas;
        }

        return canvas;
    }

    private static TMP_Text? ResolveTemplateText(MenuManager menu)
    {
        if (menu.versionNumberText != null)
        {
            return menu.versionNumberText;
        }

        if (menu.menuNotificationText != null)
        {
            return menu.menuNotificationText;
        }

        if (menu.settingsBackButton != null)
        {
            return menu.settingsBackButton;
        }

        if (menu.loadingText != null)
        {
            return menu.loadingText;
        }

        return menu.GetComponentInChildren<TMP_Text>(true);
    }

    private static float ComputeUiScale(Canvas canvas)
    {
        var referenceHeight = 0f;
        if (canvas.TryGetComponent<CanvasScaler>(out var scaler) &&
            scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize &&
            scaler.referenceResolution.y > 1f)
        {
            referenceHeight = scaler.referenceResolution.y;
        }
        else if (canvas.transform is RectTransform canvasRect && canvasRect.rect.height > 1f)
        {
            referenceHeight = canvasRect.rect.height;
        }

        if (referenceHeight <= 1f)
        {
            return 1f;
        }

        return Mathf.Clamp(referenceHeight / 1080f, 0.68f, 1.15f);
    }

    private static void BuildUi(MenuManager menu, Canvas canvas)
    {
        var templateText = ResolveTemplateText(menu);
        var uiScale = ComputeUiScale(canvas);

        // Full-stretch transparent root container so click-catcher sits behind button + dropdown.
        var root = CreateUiObject(RootObjectName, canvas.transform);
        var rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;
        root.transform.SetAsLastSibling();

        // 1. Transparent full-screen click-catcher behind dropdown when open.
        var clickCatcher = CreateUiObject("ClickCatcher", root.transform);
        var catcherRect = clickCatcher.GetComponent<RectTransform>();
        catcherRect.anchorMin = Vector2.zero;
        catcherRect.anchorMax = Vector2.one;
        catcherRect.offsetMin = Vector2.zero;
        catcherRect.offsetMax = Vector2.zero;

        var catcherImage = clickCatcher.AddComponent<Image>();
        catcherImage.color = new Color(0f, 0f, 0f, 0f);
        catcherImage.raycastTarget = true;

        var catcherButton = clickCatcher.AddComponent<Button>();
        catcherButton.transition = Selectable.Transition.None;
        catcherButton.navigation = new Navigation { mode = Navigation.Mode.None };
        catcherButton.onClick.AddListener(CloseDropdown);
        clickCatcher.SetActive(false);

        // 2. Top-right scaled anchor container.
        var anchor = CreateUiObject("TopRightAnchor", root.transform);
        var anchorRect = anchor.GetComponent<RectTransform>();
        anchorRect.anchorMin = new Vector2(1f, 1f);
        anchorRect.anchorMax = new Vector2(1f, 1f);
        anchorRect.pivot = new Vector2(1f, 1f);
        anchorRect.anchoredPosition = new Vector2(-CornerMargin * uiScale, -CornerMargin * uiScale);
        anchorRect.sizeDelta = new Vector2(ButtonSize, ButtonSize);
        anchorRect.localScale = new Vector3(uiScale, uiScale, 1f);

        // 3. Square region selector button.
        var squareBorder = CreateUiObject("RegionButtonBorder", anchor.transform);
        var squareBorderRect = squareBorder.GetComponent<RectTransform>();
        squareBorderRect.anchorMin = new Vector2(1f, 1f);
        squareBorderRect.anchorMax = new Vector2(1f, 1f);
        squareBorderRect.pivot = new Vector2(1f, 1f);
        squareBorderRect.anchoredPosition = Vector2.zero;
        squareBorderRect.sizeDelta = new Vector2(ButtonSize, ButtonSize);

        var borderImage = squareBorder.AddComponent<Image>();
        borderImage.color = BorderNormalColor;
        borderImage.raycastTarget = false;

        var squareFill = CreateUiObject("RegionButton", squareBorder.transform);
        var squareFillRect = squareFill.GetComponent<RectTransform>();
        squareFillRect.anchorMin = Vector2.zero;
        squareFillRect.anchorMax = Vector2.one;
        squareFillRect.offsetMin = new Vector2(BorderThickness, BorderThickness);
        squareFillRect.offsetMax = new Vector2(-BorderThickness, -BorderThickness);

        var fillImage = squareFill.AddComponent<Image>();
        fillImage.color = Color.white;
        fillImage.raycastTarget = true;

        var toggleButton = squareFill.AddComponent<Button>();
        MenuButtonVisual.Attach(toggleButton, fillImage, ButtonBgNormalColor, ButtonBgHoverColor, ButtonBgPressedColor, ButtonBgNormalColor);
        toggleButton.navigation = new Navigation { mode = Navigation.Mode.Explicit,
            selectOnLeft = menu.startHostButton, selectOnDown = menu.startHostButton };
        toggleButton.onClick.AddListener(OnToggleButtonClicked);

        var badgeText = CreateProtectedTmpText(
            "RegionBadge",
            squareFill.transform,
            templateText,
            fontSize: 23f,
            color: BadgeTextColor,
            alignment: TextAlignmentOptions.Center,
            bold: true);
        var badgeRect = badgeText.rectTransform;
        badgeRect.anchorMin = new Vector2(0f, 0.30f);
        badgeRect.anchorMax = new Vector2(1f, 0.96f);
        badgeRect.offsetMin = Vector2.zero;
        badgeRect.offsetMax = Vector2.zero;

        var arrowText = CreateProtectedTmpText(
            "DropdownArrow",
            squareFill.transform,
            templateText,
            fontSize: 10f,
            color: ArrowTextColor,
            alignment: TextAlignmentOptions.Center,
            bold: false);
        var arrowRect = arrowText.rectTransform;
        arrowRect.anchorMin = new Vector2(0f, 0.04f);
        arrowRect.anchorMax = new Vector2(1f, 0.34f);
        arrowRect.offsetMin = Vector2.zero;
        arrowRect.offsetMax = Vector2.zero;

        // 4. Dropdown panel anchored directly beneath the square button (top-right aligned).
        var localeRowsHeight =
            LocaleOptions.Length * RowHeight +
            (LocaleOptions.Length - 1) * RowSpacing;
        var speechSectionOffset = DropdownPadding + localeRowsHeight + DividerMargin;
        var speechButtonTopOffset = speechSectionOffset + DividerHeight + DividerMargin;
        var dropdownHeight =
            BorderThickness * 2f +
            speechButtonTopOffset +
            RowHeight +
            DropdownPadding;

        var dropdownOuter = CreateUiObject("LocaleDropdownPanel", anchor.transform);
        var dropdownOuterRect = dropdownOuter.GetComponent<RectTransform>();
        dropdownOuterRect.anchorMin = new Vector2(1f, 1f);
        dropdownOuterRect.anchorMax = new Vector2(1f, 1f);
        dropdownOuterRect.pivot = new Vector2(1f, 1f);
        dropdownOuterRect.anchoredPosition = new Vector2(0f, -(ButtonSize + DropdownGap));
        dropdownOuterRect.sizeDelta = new Vector2(DropdownWidth, dropdownHeight);

        var dropdownBorderImage = dropdownOuter.AddComponent<Image>();
        dropdownBorderImage.color = BorderNormalColor;
        dropdownBorderImage.raycastTarget = true;

        var dropdownInner = CreateUiObject("InnerPanel", dropdownOuter.transform);
        var dropdownInnerRect = dropdownInner.GetComponent<RectTransform>();
        dropdownInnerRect.anchorMin = Vector2.zero;
        dropdownInnerRect.anchorMax = Vector2.one;
        dropdownInnerRect.offsetMin = new Vector2(BorderThickness, BorderThickness);
        dropdownInnerRect.offsetMax = new Vector2(-BorderThickness, -BorderThickness);

        var dropdownInnerImage = dropdownInner.AddComponent<Image>();
        dropdownInnerImage.color = PanelBgColor;
        dropdownInnerImage.raycastTarget = true;

        var rows = new OptionRowUi[LocaleOptions.Length];
        for (var i = 0; i < LocaleOptions.Length; i++)
        {
            rows[i] = BuildOptionRow(dropdownInner.transform, LocaleOptions[i], i, templateText);
        }

        // Divider + bottom speech-pack install button.
        var rowWidth = DropdownWidth - BorderThickness * 2f - DropdownPadding * 2f;
        var dividerObj = CreateUiObject("SpeechDivider", dropdownInner.transform);
        var dividerRect = dividerObj.GetComponent<RectTransform>();
        dividerRect.anchorMin = new Vector2(0.5f, 1f);
        dividerRect.anchorMax = new Vector2(0.5f, 1f);
        dividerRect.pivot = new Vector2(0.5f, 1f);
        dividerRect.anchoredPosition = new Vector2(0f, -speechSectionOffset);
        dividerRect.sizeDelta = new Vector2(rowWidth, DividerHeight);
        var dividerImage = dividerObj.AddComponent<Image>();
        dividerImage.color = DividerColor;
        dividerImage.raycastTarget = false;

        var speechButtonLabel = BuildSpeechInstallRow(dropdownInner.transform, speechButtonTopOffset, rowWidth, templateText);
        _toggle = toggleButton;
        DropdownButtons.Clear();
        foreach (var row in rows) DropdownButtons.Add(row.Button);
        DropdownButtons.Add(speechButtonLabel.GetComponentInParent<Button>());
        foreach (var button in DropdownButtons) button.gameObject.AddComponent<MenuCancelAction>().Cancel = CloseDropdown;
        MenuButtonNavigation.SetLoop(DropdownButtons);
        if (menu.startHostButton != null)
        {
            _entryLink = menu.startHostButton.gameObject.AddComponent<MainMenuLanguageEntry>();
            _entryLink.Target = toggleButton;
        }

        dropdownOuter.SetActive(false);

        var driver = root.AddComponent<MainMenuLocaleSwitcherDriver>();

        _rootObject = root;
        _clickCatcherObject = clickCatcher;
        _dropdownPanelObject = dropdownOuter;
        _buttonBorderImage = borderImage;
        _badgeText = badgeText;
        _arrowText = arrowText;
        _optionRows = rows;
        _speechInstallButtonText = speechButtonLabel;
        _driver = driver;
        _dropdownOpen = false;
    }

    private static OptionRowUi BuildOptionRow(
        Transform parent,
        LocaleOptionSpec spec,
        int index,
        TMP_Text? templateText)
    {
        var topOffset = DropdownPadding + index * (RowHeight + RowSpacing);
        var rowWidth = DropdownWidth - BorderThickness * 2f - DropdownPadding * 2f;

        var rowRoot = CreateUiObject($"Option_{spec.Locale}", parent);
        var rowRect = rowRoot.GetComponent<RectTransform>();
        rowRect.anchorMin = new Vector2(0.5f, 1f);
        rowRect.anchorMax = new Vector2(0.5f, 1f);
        rowRect.pivot = new Vector2(0.5f, 1f);
        rowRect.anchoredPosition = new Vector2(0f, -topOffset);
        rowRect.sizeDelta = new Vector2(rowWidth, RowHeight);

        var activeBorder = rowRoot.AddComponent<Image>();
        activeBorder.color = BorderNormalColor;
        activeBorder.enabled = false;
        activeBorder.raycastTarget = false;

        var rowBgObj = CreateUiObject("Background", rowRoot.transform);
        var rowBgRect = rowBgObj.GetComponent<RectTransform>();
        rowBgRect.anchorMin = Vector2.zero;
        rowBgRect.anchorMax = Vector2.one;
        rowBgRect.offsetMin = new Vector2(1f, 1f);
        rowBgRect.offsetMax = new Vector2(-1f, -1f);

        var rowBgImage = rowBgObj.AddComponent<Image>();
        rowBgImage.color = Color.white;
        rowBgImage.raycastTarget = true;

        var button = rowBgObj.AddComponent<Button>();
        MenuButtonVisual.Attach(button, rowBgImage, RowInactiveBgColor, RowHoverBgColor, RowPressedBgColor, RowInactiveBgColor);
        button.navigation = new Navigation { mode = Navigation.Mode.None };

        var targetLocale = spec.Locale;
        button.onClick.AddListener(() => OnLocaleOptionSelected(targetLocale));

        var accentBarObj = CreateUiObject("AccentBar", rowBgObj.transform);
        var accentBarRect = accentBarObj.GetComponent<RectTransform>();
        accentBarRect.anchorMin = new Vector2(0f, 0f);
        accentBarRect.anchorMax = new Vector2(0f, 1f);
        accentBarRect.pivot = new Vector2(0f, 0.5f);
        accentBarRect.anchoredPosition = Vector2.zero;
        accentBarRect.sizeDelta = new Vector2(4f, 0f);

        var accentBarImage = accentBarObj.AddComponent<Image>();
        accentBarImage.color = AccentBarColor;
        accentBarImage.raycastTarget = false;
        accentBarImage.enabled = false;

        var markerText = CreateProtectedTmpText(
            "Marker",
            rowBgObj.transform,
            templateText,
            fontSize: 12f,
            color: MarkerActiveColor,
            alignment: TextAlignmentOptions.Center,
            bold: false);
        var markerRect = markerText.rectTransform;
        markerRect.anchorMin = new Vector2(0f, 0f);
        markerRect.anchorMax = new Vector2(0f, 1f);
        markerRect.pivot = new Vector2(0f, 0.5f);
        markerRect.anchoredPosition = new Vector2(8f, 0f);
        markerRect.sizeDelta = new Vector2(18f, 0f);
        SetProtectedText(markerText, string.Empty);

        var labelText = CreateProtectedTmpText(
            "Label",
            rowBgObj.transform,
            templateText,
            fontSize: 16f,
            color: RowInactiveTextColor,
            alignment: TextAlignmentOptions.MidlineLeft,
            bold: false);
        var labelRect = labelText.rectTransform;
        labelRect.anchorMin = new Vector2(0f, 0f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.offsetMin = new Vector2(28f, 0f);
        labelRect.offsetMax = new Vector2(-8f, 0f);
        SetProtectedText(labelText, spec.Label);

        return new OptionRowUi
        {
            Locale = spec.Locale,
            Button = button,
            Background = rowBgImage,
            ActiveBorder = activeBorder,
            AccentBar = accentBarImage,
            MarkerText = markerText,
            LabelText = labelText
        };
    }

    private static TextMeshProUGUI BuildSpeechInstallRow(
        Transform parent,
        float topOffset,
        float rowWidth,
        TMP_Text? templateText)
    {
        var rowRoot = CreateUiObject("Option_SpeechPackInstall", parent);
        var rowRect = rowRoot.GetComponent<RectTransform>();
        rowRect.anchorMin = new Vector2(0.5f, 1f);
        rowRect.anchorMax = new Vector2(0.5f, 1f);
        rowRect.pivot = new Vector2(0.5f, 1f);
        rowRect.anchoredPosition = new Vector2(0f, -topOffset);
        rowRect.sizeDelta = new Vector2(rowWidth, RowHeight);

        var border = rowRoot.AddComponent<Image>();
        border.color = SpeechButtonBorderColor;
        border.raycastTarget = false;

        var rowBgObj = CreateUiObject("Background", rowRoot.transform);
        var rowBgRect = rowBgObj.GetComponent<RectTransform>();
        rowBgRect.anchorMin = Vector2.zero;
        rowBgRect.anchorMax = Vector2.one;
        rowBgRect.offsetMin = new Vector2(1.5f, 1.5f);
        rowBgRect.offsetMax = new Vector2(-1.5f, -1.5f);

        var rowBgImage = rowBgObj.AddComponent<Image>();
        rowBgImage.color = Color.white;
        rowBgImage.raycastTarget = true;

        var button = rowBgObj.AddComponent<Button>();
        MenuButtonVisual.Attach(button, rowBgImage, SpeechButtonBgNormalColor, SpeechButtonBgHoverColor, SpeechButtonBgPressedColor, SpeechButtonBgNormalColor);
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(OnSpeechInstallButtonClicked);

        var labelText = CreateProtectedTmpText(
            "Label",
            rowBgObj.transform,
            templateText,
            fontSize: 15.5f,
            color: RowActiveTextColor,
            alignment: TextAlignmentOptions.Center,
            bold: true);
        var labelRect = labelText.rectTransform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(6f, 0f);
        labelRect.offsetMax = new Vector2(-6f, 0f);
        SetProtectedText(labelText, GetSpeechInstallButtonLabel());
        return labelText;
    }

    private static void OnSpeechInstallButtonClicked()
    {
        PlayConfirmSfxSafe();
        SetDropdownOpen(false);
        SpeechPackPromptUiService.ShowManualPrompt(_menu);
    }

    private static string GetSpeechInstallButtonLabel()
    {
        string label;
        if (SpeechPackManagerService.PendingRestartAfterInstall)
        {
            label = "语音包（需重启）";
        }
        else if (SpeechPackManagerService.IsBusy)
        {
            label = "语音包处理中...";
        }
        else if (SpeechPackManagerService.IsInstalled)
        {
            label = "语音包（已安装）";
        }
        else if (SpeechPackManagerService.HasOutdatedCachedSpeechPack)
        {
            label = "语音包（可更新）";
        }
        else
        {
            label = "安装语音包";
        }

        return LocaleService.IsTraditionalChinese
            ? TraditionalChineseOutputAdapter.ConvertForActiveLocale(label)
            : label;
    }

    private static void OnToggleButtonClicked()
    {
        PlayConfirmSfxSafe();
        SetDropdownOpen(!_dropdownOpen);
    }

    private static void OnLocaleOptionSelected(LocalizationLocale targetLocale)
    {
        PlayConfirmSfxSafe();
        LocaleService.SetLocalePreference(targetLocale);
        RefreshVisualState(LocaleService.CurrentLocale);
        SetDropdownOpen(false);
    }

    private static void SetDropdownOpen(bool open)
    {
        _dropdownOpen = open;
        if (_rootObject != null && open)
        {
            _rootObject.transform.SetAsLastSibling();
        }

        if (_clickCatcherObject != null)
        {
            _clickCatcherObject.SetActive(open);
        }

        if (_dropdownPanelObject != null)
        {
            _dropdownPanelObject.SetActive(open);
        }

        if (_buttonBorderImage != null)
        {
            _buttonBorderImage.color = open ? BorderOpenColor : BorderNormalColor;
        }

        if (_arrowText != null)
        {
            SetProtectedText(_arrowText, open ? "▲" : "▼");
        }

        if (open)
        {
            RefreshVisualState(LocaleService.CurrentLocale);
            if (_optionRows != null)
                foreach (var row in _optionRows)
                    if (row.Locale == LocaleService.CurrentLocale)
                        EventSystem.current?.SetSelectedGameObject(row.Button.gameObject);
        }
        else if (MenuButtonNavigation.CanFocus(_toggle)) EventSystem.current?.SetSelectedGameObject(_toggle!.gameObject);
    }

    private static void RefreshVisualState(LocalizationLocale activeLocale)
    {
        if (_rootObject == null)
        {
            return;
        }

        if (_badgeText != null)
        {
            SetProtectedText(_badgeText, GetShortBadge(activeLocale));
        }

        if (_arrowText != null)
        {
            SetProtectedText(_arrowText, _dropdownOpen ? "▲" : "▼");
        }

        if (_optionRows == null)
        {
            return;
        }

        for (var i = 0; i < _optionRows.Length; i++)
        {
            var row = _optionRows[i];
            var isActive = row.Locale == activeLocale;

            if (row.ActiveBorder != null)
            {
                row.ActiveBorder.enabled = isActive;
            }

            if (row.AccentBar != null)
            {
                row.AccentBar.enabled = isActive;
            }

            if (row.Button != null)
            {
                var normalColor = isActive ? RowActiveBgColor : RowInactiveBgColor;
                row.Button.GetComponent<MenuButtonVisual>()?.SetPalette(
                    normalColor,
                    RowHoverBgColor,
                    RowPressedBgColor,
                    normalColor);
            }

            if (row.MarkerText != null)
            {
                SetProtectedText(row.MarkerText, isActive ? "●" : string.Empty);
            }

            if (row.LabelText != null)
            {
                row.LabelText.color = isActive ? RowActiveTextColor : RowInactiveTextColor;
                row.LabelText.fontStyle = isActive ? FontStyles.Bold : FontStyles.Normal;
                FontFallbackService.ApplyFallback(row.LabelText, row.LabelText.text, candidateContainsEastAsianGlyph: true);
                if (row.LabelText.isActiveAndEnabled)
                {
                    row.LabelText.ForceMeshUpdate(true, true);
                }
            }
        }

        if (_speechInstallButtonText != null)
        {
            SetProtectedText(_speechInstallButtonText, GetSpeechInstallButtonLabel());
        }
    }

    private static string GetShortBadge(LocalizationLocale locale)
    {
        for (var i = 0; i < LocaleOptions.Length; i++)
        {
            if (LocaleOptions[i].Locale == locale)
            {
                return LocaleOptions[i].ShortBadge;
            }
        }

        return "简";
    }

    private static void EnsureLocaleSubscription()
    {
        if (_subscribedLocaleChanged)
        {
            return;
        }

        LocaleService.LocaleChanged += OnLocaleChanged;
        _subscribedLocaleChanged = true;
    }

    private static void UnsubscribeLocaleChanged()
    {
        if (!_subscribedLocaleChanged)
        {
            return;
        }

        LocaleService.LocaleChanged -= OnLocaleChanged;
        _subscribedLocaleChanged = false;
    }

    private static void OnLocaleChanged(LocalizationLocale locale)
    {
        RefreshVisualState(locale);
    }

    private static void PlayConfirmSfxSafe()
    {
        try
        {
            if (_menu != null)
            {
                _menu.PlayConfirmSFX();
            }
        }
        catch
        {
            // Audio playback is best-effort only.
        }
    }

    internal static void HandleTab() => MenuButtonNavigation.HandleTab(DropdownButtons);

    private static void DestroyUi()
    {
        ReleaseNavigation();
        var root = _rootObject;
        _rootObject = null;
        _clickCatcherObject = null;
        _dropdownPanelObject = null;
        _buttonBorderImage = null;
        _badgeText = null;
        _arrowText = null;
        _optionRows = null;
        _speechInstallButtonText = null;
        _driver = null;
        _dropdownOpen = false;

        if (root != null)
        {
            UnityEngine.Object.Destroy(root);
        }
    }

    private static void ReleaseNavigation()
    {
        if (_entryLink != null)
        {
            _entryLink.Target = null;
            UnityEngine.Object.Destroy(_entryLink);
        }
        _entryLink = null;
        _toggle = null;
        DropdownButtons.Clear();
    }

    private static GameObject CreateUiObject(string name, Transform parent)
    {
        var obj = new GameObject(name, typeof(RectTransform));
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);
        return obj;
    }

    private static TextMeshProUGUI CreateProtectedTmpText(
        string name,
        Transform parent,
        TMP_Text? templateText,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment,
        bool bold)
    {
        var obj = CreateUiObject(name, parent);
        var text = obj.AddComponent<TextMeshProUGUI>();
        UiTextRoleRegistry.Preserve(text);

        if (templateText != null && templateText.font != null)
        {
            text.font = templateText.font;
            if (templateText.fontSharedMaterial != null)
            {
                text.fontSharedMaterial = templateText.fontSharedMaterial;
            }
        }
        else if (TMP_Settings.defaultFontAsset != null)
        {
            text.font = TMP_Settings.defaultFontAsset;
        }

        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.enableAutoSizing = false;
        text.raycastTarget = false;
        return text;
    }

    private static void SetProtectedText(TextMeshProUGUI text, string value)
    {
        UiTextRoleRegistry.Preserve(text);
        if (!string.Equals(text.text, value, StringComparison.Ordinal))
        {
            text.text = value;
        }

        if (!string.IsNullOrEmpty(value))
        {
            FontFallbackService.ApplyFallback(text, value, candidateContainsEastAsianGlyph: true);
        }

        if (text.isActiveAndEnabled)
        {
            text.ForceMeshUpdate(true, true);
        }
    }
}

internal sealed class MainMenuLocaleSwitcherDriver : MonoBehaviour
{
    private void Update()
    {
        if (!MainMenuLocaleSwitcherUiService.IsDropdownOpen)
        {
            return;
        }
        MainMenuLocaleSwitcherUiService.HandleTab();

        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            MainMenuLocaleSwitcherUiService.CloseDropdown();
        }
    }

    private void OnDisable()
    {
        MainMenuLocaleSwitcherUiService.CloseDropdown();
    }

    private void OnDestroy()
    {
        MainMenuLocaleSwitcherUiService.OnDriverDestroyed(this);
    }
}
