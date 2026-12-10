using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace V81TestChn;

// Compact modal for installing or managing the optional offline speech pack.
internal static class SpeechPackPromptUiService
{
    private const string ModalCanvasName = "__V81_SpeechPackPromptCanvas";
    private const float ReferenceWidth = 1280f;
    private const float ReferenceHeight = 720f;
    private const float CardWidth = 540f;
    private const float CompactCardHeight = 160f;
    private const float ExpandedCardHeight = 256f;
    private const float AutoPromptInitialDelaySeconds = 0.35f;
    private const float BlockingPanelPollIntervalSeconds = 0.25f;
    private const int ModalCanvasSortingOrder = 50;

    private static readonly Color BackdropColor = new(0f, 0f, 0f, 0.72f);
    private static readonly Color ShadowColor = new(0f, 0f, 0f, 0.55f);
    private static readonly Color BorderOrangeColor = new(0.95f, 0.42f, 0.12f, 1f);
    private static readonly Color CardBackgroundColor = new(0.11f, 0.04f, 0.03f, 0.97f);
    private static readonly Color TitleTextColor = new(1f, 0.91f, 0.78f, 1f);
    private static readonly Color StatusBoxBorderColor = new(0.48f, 0.23f, 0.10f, 0.70f);
    private static readonly Color StatusBoxFillColor = new(0.08f, 0.03f, 0.02f, 0.92f);
    private static readonly Color HintTextColor = new(0.84f, 0.75f, 0.67f, 0.96f);
    private static readonly Color ActiveStatusTextColor = new(1f, 0.84f, 0.62f, 1f);
    private static readonly Color SuccessTextColor = new(0.45f, 1f, 0.62f, 1f);
    private static readonly Color ErrorTextColor = new(1f, 0.46f, 0.36f, 1f);
    private static readonly Color ProgressTrackBorderColor = new(0.78f, 0.36f, 0.12f, 0.92f);
    private static readonly Color ProgressTrackFillColor = new(0.17f, 0.07f, 0.04f, 1f);
    private static readonly Color ProgressBarOrangeColor = new(0.95f, 0.46f, 0.14f, 1f);
    private static readonly Color ProgressBarGreenColor = new(0.30f, 0.86f, 0.48f, 1f);
    private static readonly Color PrimaryButtonBorderColor = new(1f, 0.58f, 0.24f, 1f);
    private static readonly Color PrimaryButtonNormalColor = new(0.82f, 0.33f, 0.08f, 1f);
    private static readonly Color PrimaryButtonHoverColor = new(1.00f, 0.56f, 0.20f, 1f);
    private static readonly Color PrimaryButtonPressedColor = new(0.66f, 0.24f, 0.05f, 1f);
    private static readonly Color PrimaryButtonDisabledColor = new(0.38f, 0.20f, 0.12f, 0.85f);
    private static readonly Color PrimaryButtonSuccessColor = new(0.18f, 0.58f, 0.32f, 1f);
    private static readonly Color PrimaryButtonSuccessHoverColor = new(0.28f, 0.80f, 0.46f, 1f);
    private static readonly Color SecondaryButtonBorderColor = new(0.70f, 0.35f, 0.16f, 0.90f);
    private static readonly Color SecondaryButtonNormalColor = new(0.20f, 0.08f, 0.06f, 1f);
    private static readonly Color SecondaryButtonHoverColor = new(0.38f, 0.16f, 0.10f, 1f);
    private static readonly Color SecondaryButtonPressedColor = new(0.14f, 0.05f, 0.04f, 1f);
    private static readonly Color DangerButtonBorderColor = new(0.82f, 0.30f, 0.22f, 0.90f);
    private static readonly Color DangerButtonNormalColor = new(0.28f, 0.08f, 0.07f, 1f);
    private static readonly Color DangerButtonHoverColor = new(0.48f, 0.14f, 0.11f, 1f);
    private static readonly Color DangerButtonPressedColor = new(0.20f, 0.05f, 0.05f, 1f);
    private static readonly Color ButtonTextColor = new(1f, 0.96f, 0.90f, 1f);
    private static readonly Color CheckboxBoxBorderColor = new(0.88f, 0.44f, 0.16f, 0.95f);
    private static readonly Color CheckboxBoxFillColor = new(0.16f, 0.06f, 0.04f, 1f);
    private static readonly Color CheckboxLabelColor = new(0.90f, 0.80f, 0.72f, 1f);
    private static readonly Color CheckboxAreaNormalColor = new(1f, 1f, 1f, 0.001f);
    private static readonly Color CheckboxAreaHoverColor = new(0.32f, 0.13f, 0.09f, 0.55f);
    private static readonly Color CheckboxAreaPressedColor = new(0.45f, 0.18f, 0.09f, 0.72f);

    private static readonly object StateLock = new();
    private static readonly List<TMP_Text> ProtectedModalTexts = new(8);
    private static readonly MenuModalFocus ModalFocus = new();
    private static Button?[] _modalButtons = Array.Empty<Button?>();

    private static bool _eventsSubscribed;
    private static bool _hasAutoPromptedThisSession;
    private static int _mainThreadId;

    private static MenuManager? _activeMenu;
    private static SpeechPackPromptDriver? _driver;
    private static GameObject? _modalRoot;
    private static RectTransform? _cardShadowRect;
    private static RectTransform? _cardBorderRect;

    private static TextMeshProUGUI? _titleText;
    private static GameObject? _statusRoot;
    private static TextMeshProUGUI? _statusText;
    private static TextMeshProUGUI? _progressDetailText;
    private static GameObject? _progressTrackRoot;
    private static RectTransform? _progressFillRect;
    private static Image? _progressFillImage;
    private static GameObject? _checkboxRoot;
    private static GameObject? _checkboxCheckMark;
    private static TextMeshProUGUI? _checkboxLabelText;
    private static Button? _uninstallButton;
    private static TextMeshProUGUI? _uninstallButtonText;
    private static Button? _primaryButton;
    private static TextMeshProUGUI? _primaryButtonText;
    private static Button? _secondaryButton;
    private static TextMeshProUGUI? _secondaryButtonText;

    private static bool _pendingAutoPrompt;
    private static float _autoPromptDelayRemaining;
    private static float _blockingPanelPollAccumulator;

    private static SpeechPackProgressSnapshot _latestSnapshot;
    private static bool _hasPendingSnapshot;
    private static bool _manualPromptPending;
    private static bool _localeDirty;
    private static bool _dontAskAgainChecked;

    internal static void TryShowOnMenuManager(MenuManager? menu)
    {
        if (Plugin.IsRuntimeShuttingDown || menu == null || menu.isInitScene)
        {
            return;
        }

        _mainThreadId = Thread.CurrentThread.ManagedThreadId;
        EnsureEventsSubscribed();
        AttachToMenu(menu);

        if (_manualPromptPending || SpeechPackManagerService.ConsumePendingManualPrompt())
        {
            _manualPromptPending = false;
            ShowManualPrompt(menu);
            return;
        }

        if (_hasAutoPromptedThisSession || !CanAutoPromptNow())
        {
            return;
        }

        _pendingAutoPrompt = true;
        _autoPromptDelayRemaining = AutoPromptInitialDelaySeconds;
        _blockingPanelPollAccumulator = BlockingPanelPollIntervalSeconds;
        if (_driver != null)
        {
            _driver.enabled = true;
        }
    }

    internal static void ShowManualPrompt(MenuManager? menu)
    {
        if (Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        _mainThreadId = Thread.CurrentThread.ManagedThreadId;
        EnsureEventsSubscribed();

        var targetMenu = menu != null && !menu.isInitScene ? menu : ResolveActiveMenu();
        if (targetMenu == null || targetMenu.isInitScene)
        {
            _manualPromptPending = true;
            return;
        }

        AttachToMenu(targetMenu);
        _pendingAutoPrompt = false;
        _manualPromptPending = false;
        _ = SpeechPackManagerService.ConsumePendingManualPrompt();
        ShowModal(targetMenu);
    }

    internal static void Shutdown()
    {
        UnsubscribeEvents();
        DestroyModal();

        if (_driver != null)
        {
            _driver.enabled = false;
            Object.Destroy(_driver);
            _driver = null;
        }

        _activeMenu = null;
        _pendingAutoPrompt = false;
        _autoPromptDelayRemaining = 0f;
        _blockingPanelPollAccumulator = 0f;
        _hasAutoPromptedThisSession = false;
        _dontAskAgainChecked = false;
        _mainThreadId = 0;

        lock (StateLock)
        {
            _latestSnapshot = default;
            _hasPendingSnapshot = false;
            _manualPromptPending = false;
            _localeDirty = false;
        }
    }

    internal static void TickDriver(SpeechPackPromptDriver driver, float unscaledDeltaTime)
    {
        if (Plugin.IsRuntimeShuttingDown || !ReferenceEquals(_driver, driver))
        {
            driver.enabled = false;
            return;
        }

        var menu = _activeMenu;
        if (menu == null || menu.isInitScene)
        {
            DestroyModal();
            _pendingAutoPrompt = false;
            driver.enabled = false;
            return;
        }

        var shouldOpenManual = false;
        var hasSnapshot = false;
        SpeechPackProgressSnapshot snapshot = default;
        var localeDirty = false;

        lock (StateLock)
        {
            if (_manualPromptPending)
            {
                _manualPromptPending = false;
                shouldOpenManual = true;
            }

            if (_hasPendingSnapshot)
            {
                _hasPendingSnapshot = false;
                hasSnapshot = true;
                snapshot = _latestSnapshot;
            }

            if (_localeDirty)
            {
                _localeDirty = false;
                localeDirty = true;
            }
        }

        if (shouldOpenManual)
        {
            _pendingAutoPrompt = false;
            ShowModal(menu);
            hasSnapshot = false;
            localeDirty = false;
        }

        if (_pendingAutoPrompt)
        {
            if (_hasAutoPromptedThisSession || !CanAutoPromptNow())
            {
                _pendingAutoPrompt = false;
            }
            else
            {
                var dt = Mathf.Clamp(unscaledDeltaTime, 0f, 0.25f);
                if (_autoPromptDelayRemaining > 0f)
                {
                    _autoPromptDelayRemaining -= dt;
                }
                else
                {
                    _blockingPanelPollAccumulator += dt;
                    if (_blockingPanelPollAccumulator >= BlockingPanelPollIntervalSeconds)
                    {
                        _blockingPanelPollAccumulator = 0f;
                        if (!IsBlockingVanillaPanelOpen(menu))
                        {
                            _pendingAutoPrompt = false;
                            _hasAutoPromptedThisSession = true;
                            ShowModal(menu);
                            hasSnapshot = false;
                            localeDirty = false;
                        }
                    }
                }
            }
        }

        var isModalOpen = _modalRoot != null && _modalRoot.activeSelf;
        if (isModalOpen)
        {
            if (localeDirty)
            {
                RefreshAllLocalizedTexts(hasSnapshot ? snapshot : SpeechPackManagerService.GetProgressSnapshot());
                hasSnapshot = false;
            }

            if (hasSnapshot)
            {
                ApplyProgressSnapshot(snapshot);
            }

            ModalFocus.Refresh(_modalButtons);
            ModalFocus.HandleTab();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                CancelModal();
                isModalOpen = _modalRoot != null && _modalRoot.activeSelf;
            }
        }

        if (!isModalOpen && !_pendingAutoPrompt && !_manualPromptPending)
        {
            driver.enabled = false;
        }
    }

    internal static void OnDriverDestroyed(SpeechPackPromptDriver driver)
    {
        if (!ReferenceEquals(_driver, driver))
        {
            return;
        }

        _driver = null;
        _activeMenu = null;
        _pendingAutoPrompt = false;
        DestroyModal();
    }

    internal static void OnDriverDisabled(SpeechPackPromptDriver driver)
    {
        if (ReferenceEquals(_driver, driver) && _modalRoot != null && _modalRoot.activeSelf) CloseModal();
    }

    private static void EnsureEventsSubscribed()
    {
        if (_eventsSubscribed)
        {
            return;
        }

        SpeechPackManagerService.ProgressChanged += OnProgressChanged;
        SpeechPackManagerService.ManualPromptRequested += OnManualPromptRequested;
        LocaleService.LocaleChanged += OnLocaleChanged;
        _eventsSubscribed = true;
    }

    private static void UnsubscribeEvents()
    {
        if (!_eventsSubscribed)
        {
            return;
        }

        SpeechPackManagerService.ProgressChanged -= OnProgressChanged;
        SpeechPackManagerService.ManualPromptRequested -= OnManualPromptRequested;
        LocaleService.LocaleChanged -= OnLocaleChanged;
        _eventsSubscribed = false;
    }

    private static void OnProgressChanged(SpeechPackProgressSnapshot snapshot)
    {
        if (Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        lock (StateLock)
        {
            _latestSnapshot = snapshot;
            _hasPendingSnapshot = true;
        }

        if (IsOnMainThread() && _modalRoot != null && _modalRoot.activeSelf)
        {
            lock (StateLock)
            {
                _hasPendingSnapshot = false;
            }

            ApplyProgressSnapshot(snapshot);
        }
    }

    private static void OnManualPromptRequested()
    {
        if (Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        if (IsOnMainThread())
        {
            var menu = ResolveActiveMenu();
            if (menu != null && !menu.isInitScene)
            {
                ShowManualPrompt(menu);
                return;
            }
        }

        lock (StateLock)
        {
            _manualPromptPending = true;
        }
    }

    private static void OnLocaleChanged(LocalizationLocale _)
    {
        if (Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        if (IsOnMainThread() && _modalRoot != null && _modalRoot.activeSelf)
        {
            RefreshAllLocalizedTexts(SpeechPackManagerService.GetProgressSnapshot());
            return;
        }

        lock (StateLock)
        {
            _localeDirty = true;
        }
    }

    private static bool IsOnMainThread()
    {
        return _mainThreadId != 0 && Thread.CurrentThread.ManagedThreadId == _mainThreadId;
    }

    private static bool CanAutoPromptNow()
    {
        return !SpeechPackManagerService.IsInstalled &&
               SpeechPackManagerService.ShouldPromptOnStartup &&
               !SpeechPackManagerService.PendingRestartAfterInstall;
    }

    private static bool IsBlockingVanillaPanelOpen(MenuManager menu)
    {
        return (menu.NewsPanel != null && menu.NewsPanel.activeInHierarchy) ||
               (menu.menuNotification != null && menu.menuNotification.activeInHierarchy) ||
               (menu.lanWarningContainer != null && menu.lanWarningContainer.activeInHierarchy);
    }

    private static MenuManager? ResolveActiveMenu()
    {
        if (_activeMenu != null && !_activeMenu.isInitScene)
        {
            return _activeMenu;
        }

        var found = Object.FindObjectOfType<MenuManager>();
        return found != null && !found.isInitScene ? found : null;
    }

    private static void AttachToMenu(MenuManager menu)
    {
        if (!ReferenceEquals(_activeMenu, menu))
        {
            DestroyModal();
            if (_driver != null && _driver.gameObject != menu.gameObject)
            {
                _driver.enabled = false;
            }

            _activeMenu = menu;
        }

        _driver = menu.GetComponent<SpeechPackPromptDriver>() ?? menu.gameObject.AddComponent<SpeechPackPromptDriver>();
    }

    private static void ShowModal(MenuManager menu)
    {
        if (menu == null || menu.isInitScene || Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        if (_modalRoot == null)
        {
            BuildModal(menu);
        }

        if (_modalRoot == null)
        {
            return;
        }

        _dontAskAgainChecked = !SpeechPackManagerService.PromptOnStartupEnabled;

        var snapshot = SpeechPackManagerService.GetProgressSnapshot();
        lock (StateLock)
        {
            _hasPendingSnapshot = false;
            _localeDirty = false;
        }

        RefreshAllLocalizedTexts(snapshot);
        MainMenuLocaleSwitcherUiService.CloseDropdown();
        var background = (menu.menuButtons != null ? menu.menuButtons : menu.gameObject).GetComponentInParent<Canvas>(true);
        ModalFocus.Open(_modalRoot, background, menu.startHostButton);
        _modalRoot.SetActive(true);
        _modalRoot.transform.SetAsLastSibling();
        ModalFocus.Refresh(_modalButtons);

        if (_driver != null)
        {
            _driver.enabled = true;
        }
    }

    private static void CloseModal()
    {
        if (_modalRoot != null && _modalRoot.activeSelf)
        {
            _modalRoot.SetActive(false);
        }
        ModalFocus.Close();

        if (_driver != null && !_pendingAutoPrompt && !_manualPromptPending)
        {
            _driver.enabled = false;
        }
    }

    private static void DestroyModal()
    {
        if (_modalRoot != null) _modalRoot.SetActive(false);
        ModalFocus.Close();
        _modalButtons = Array.Empty<Button?>();
        for (var i = 0; i < ProtectedModalTexts.Count; i++)
        {
            var text = ProtectedModalTexts[i];
            if (text != null)
            {
                UiTextRoleRegistry.Release(text);
            }
        }

        ProtectedModalTexts.Clear();

        if (_modalRoot != null)
        {
            Object.Destroy(_modalRoot);
            _modalRoot = null;
        }

        _cardShadowRect = null;
        _cardBorderRect = null;
        _titleText = null;
        _statusRoot = null;
        _statusText = null;
        _progressDetailText = null;
        _progressTrackRoot = null;
        _progressFillRect = null;
        _progressFillImage = null;
        _checkboxRoot = null;
        _checkboxCheckMark = null;
        _checkboxLabelText = null;
        _uninstallButton = null;
        _uninstallButtonText = null;
        _primaryButton = null;
        _primaryButtonText = null;
        _secondaryButton = null;
        _secondaryButtonText = null;
    }

    private static void BuildModal(MenuManager menu)
    {
        var templateFont = ResolveMenuFont(menu);

        var canvasObject = new GameObject(
            ModalCanvasName,
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = ModalCanvasSortingOrder;

        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Dimmed full-screen modal backdrop with raycast blocker so clicks do not bleed into menu buttons.
        var backdrop = CreatePanelObject("Backdrop", canvasObject.transform, BackdropColor, raycastTarget: true);
        StretchFull(backdrop.rectTransform);

        // Soft outer drop shadow behind the card.
        var shadow = CreatePanelObject("CardShadow", backdrop.transform, ShadowColor, raycastTarget: false);
        _cardShadowRect = shadow.rectTransform;
        CenterFixed(_cardShadowRect, CardWidth + 12f, CompactCardHeight + 12f, new Vector2(0f, -4f));

        // Iconic Lethal Company fiery orange outer border frame.
        var cardBorder = CreatePanelObject("CardBorder", backdrop.transform, BorderOrangeColor, raycastTarget: true);
        _cardBorderRect = cardBorder.rectTransform;
        CenterFixed(_cardBorderRect, CardWidth, CompactCardHeight, Vector2.zero);

        // Warm dark crimson-black inner terminal card.
        var cardInner = CreatePanelObject("CardInner", cardBorder.transform, CardBackgroundColor, raycastTarget: false);
        StretchInset(cardInner.rectTransform, 3f, 3f, 3f, 3f);

        // Clean modal title.
        _titleText = CreateProtectedText(
            "Title",
            cardInner.transform,
            templateFont,
            23f,
            FontStyles.Bold,
            TitleTextColor,
            TextAlignmentOptions.MidlineLeft,
            wordWrap: false);
        AnchorTopStretch(_titleText.rectTransform, 26f, 36f, 24f, 24f);

        // Progress / Status container (hidden when idle & not installed; expands cleanly during download/extract/status).
        var statusBorder = CreatePanelObject("StatusBorder", cardInner.transform, StatusBoxBorderColor, raycastTarget: false);
        AnchorTopStretch(statusBorder.rectTransform, 76f, 84f, 24f, 24f);
        _statusRoot = statusBorder.gameObject;

        var statusInner = CreatePanelObject("StatusInner", statusBorder.transform, StatusBoxFillColor, raycastTarget: false);
        StretchInset(statusInner.rectTransform, 1.5f, 1.5f, 1.5f, 1.5f);

        _statusText = CreateProtectedText(
            "StatusText",
            statusInner.transform,
            templateFont,
            14f,
            FontStyles.Normal,
            HintTextColor,
            TextAlignmentOptions.MidlineLeft,
            wordWrap: true);
        _statusText.lineSpacing = 2f;
        StretchInset(_statusText.rectTransform, 14f, 8f, 14f, 8f);

        _progressDetailText = CreateProtectedText(
            "ProgressDetailText",
            statusInner.transform,
            templateFont,
            13.5f,
            FontStyles.Bold,
            ActiveStatusTextColor,
            TextAlignmentOptions.MidlineRight,
            wordWrap: false);
        AnchorTopStretch(_progressDetailText.rectTransform, 6f, 42f, 250f, 14f);
        _progressDetailText.gameObject.SetActive(false);

        // Visual progress bar track inside the status box.
        var trackBorder = CreatePanelObject("ProgressTrackBorder", statusInner.transform, ProgressTrackBorderColor, raycastTarget: false);
        AnchorBottomStretch(trackBorder.rectTransform, 12f, 18f, 14f, 14f);
        _progressTrackRoot = trackBorder.gameObject;

        var trackFill = CreatePanelObject("ProgressTrackBg", trackBorder.transform, ProgressTrackFillColor, raycastTarget: false);
        StretchInset(trackFill.rectTransform, 1.5f, 1.5f, 1.5f, 1.5f);

        var barFill = CreatePanelObject("ProgressBarFill", trackFill.transform, ProgressBarOrangeColor, raycastTarget: false);
        _progressFillRect = barFill.rectTransform;
        _progressFillImage = barFill;
        _progressFillRect.anchorMin = Vector2.zero;
        _progressFillRect.anchorMax = new Vector2(0f, 1f);
        _progressFillRect.offsetMin = Vector2.zero;
        _progressFillRect.offsetMax = Vector2.zero;
        _progressTrackRoot.SetActive(false);
        _statusRoot.SetActive(false);

        // Footer Controls Row anchored cleanly to bottom of card.
        var footerRow = new GameObject("FooterRow", typeof(RectTransform));
        footerRow.transform.SetParent(cardInner.transform, false);
        var footerRect = (RectTransform)footerRow.transform;
        AnchorBottomStretch(footerRect, 22f, 44f, 24f, 24f);

        // Left slot option A: Checkbox [ ] 不再询问
        BuildCheckbox(footerRect, templateFont);

        // Left slot option B: Uninstall button when speech pack is already installed
        BuildLeftActionButton(
            "UninstallButton",
            footerRect,
            templateFont,
            width: 132f,
            borderColor: DangerButtonBorderColor,
            normalColor: DangerButtonNormalColor,
            hoverColor: DangerButtonHoverColor,
            pressedColor: DangerButtonPressedColor,
            disabledColor: PrimaryButtonDisabledColor,
            onClick: OnUninstallButtonClicked,
            out _uninstallButton,
            out _uninstallButtonText);
        SetUninstallButtonState(L("卸载语音包"), visible: false, interactable: false);

        // Secondary Button: [ 暂时不需要 ] / [ 关闭 ]
        BuildActionButton(
            "SecondaryButton",
            footerRect,
            templateFont,
            width: 136f,
            rightOffset: 168f,
            borderColor: SecondaryButtonBorderColor,
            normalColor: SecondaryButtonNormalColor,
            hoverColor: SecondaryButtonHoverColor,
            pressedColor: SecondaryButtonPressedColor,
            disabledColor: PrimaryButtonDisabledColor,
            onClick: OnSecondaryButtonClicked,
            out _secondaryButton,
            out _secondaryButtonText);

        // Primary Button: [ 立即安装 ] / [ 取消下载 ] / [ 重试安装 ] / [ 知道了（稍后重启） ]
        BuildActionButton(
            "PrimaryButton",
            footerRect,
            templateFont,
            width: 156f,
            rightOffset: 0f,
            borderColor: PrimaryButtonBorderColor,
            normalColor: PrimaryButtonNormalColor,
            hoverColor: PrimaryButtonHoverColor,
            pressedColor: PrimaryButtonPressedColor,
            disabledColor: PrimaryButtonDisabledColor,
            onClick: OnPrimaryButtonClicked,
            out _primaryButton,
            out _primaryButtonText);

        _modalRoot = canvasObject;
        // Prefer the non-destructive dismiss button when focus first enters.
        _modalButtons = new[] { _secondaryButton, _primaryButton, _uninstallButton, _checkboxRoot?.GetComponent<Button>() };
        foreach (var button in _modalButtons)
            if (button != null) button.gameObject.AddComponent<MenuCancelAction>().Cancel = CancelModal;
        canvasObject.AddComponent<MenuCancelAction>().Cancel = CancelModal;
        _modalRoot.SetActive(false);
    }

    private static void BuildCheckbox(RectTransform footerRect, TMP_FontAsset? templateFont)
    {
        var checkboxObj = new GameObject("DontAskCheckbox", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        checkboxObj.transform.SetParent(footerRect, false);
        var checkboxRect = (RectTransform)checkboxObj.transform;
        checkboxRect.anchorMin = new Vector2(0f, 0.5f);
        checkboxRect.anchorMax = new Vector2(0f, 0.5f);
        checkboxRect.pivot = new Vector2(0f, 0.5f);
        checkboxRect.sizeDelta = new Vector2(150f, 36f);
        checkboxRect.anchoredPosition = Vector2.zero;

        var hitArea = checkboxObj.GetComponent<Image>();
        hitArea.color = CheckboxAreaNormalColor;
        hitArea.raycastTarget = true;

        var boxBorder = CreatePanelObject("BoxBorder", checkboxObj.transform, CheckboxBoxBorderColor, raycastTarget: false);
        var boxBorderRect = boxBorder.rectTransform;
        boxBorderRect.anchorMin = new Vector2(0f, 0.5f);
        boxBorderRect.anchorMax = new Vector2(0f, 0.5f);
        boxBorderRect.pivot = new Vector2(0f, 0.5f);
        boxBorderRect.sizeDelta = new Vector2(20f, 20f);
        boxBorderRect.anchoredPosition = new Vector2(0f, 0f);

        var boxInner = CreatePanelObject("BoxInner", boxBorder.transform, CheckboxBoxFillColor, raycastTarget: false);
        StretchInset(boxInner.rectTransform, 2f, 2f, 2f, 2f);

        var checkMark = CreatePanelObject("CheckMark", boxInner.transform, BorderOrangeColor, raycastTarget: false);
        StretchInset(checkMark.rectTransform, 3f, 3f, 3f, 3f);

        _checkboxLabelText = CreateProtectedText(
            "CheckboxLabel",
            checkboxObj.transform,
            templateFont,
            15f,
            FontStyles.Normal,
            CheckboxLabelColor,
            TextAlignmentOptions.MidlineLeft,
            wordWrap: false);
        StretchInset(_checkboxLabelText.rectTransform, 30f, 0f, 0f, 0f);

        var button = checkboxObj.GetComponent<Button>();
        MenuButtonVisual.Attach(
            button,
            hitArea,
            CheckboxAreaNormalColor,
            CheckboxAreaHoverColor,
            CheckboxAreaPressedColor,
            CheckboxAreaNormalColor);
        button.onClick.AddListener(OnCheckboxToggled);

        _checkboxRoot = checkboxObj;
        _checkboxCheckMark = checkMark.gameObject;
    }

    private static void BuildLeftActionButton(
        string name,
        RectTransform footerRect,
        TMP_FontAsset? templateFont,
        float width,
        Color borderColor,
        Color normalColor,
        Color hoverColor,
        Color pressedColor,
        Color disabledColor,
        UnityEngine.Events.UnityAction onClick,
        out Button button,
        out TextMeshProUGUI labelText)
    {
        var border = CreatePanelObject(name + "Border", footerRect, borderColor, raycastTarget: false);
        var borderRect = border.rectTransform;
        borderRect.anchorMin = new Vector2(0f, 0.5f);
        borderRect.anchorMax = new Vector2(0f, 0.5f);
        borderRect.pivot = new Vector2(0f, 0.5f);
        borderRect.sizeDelta = new Vector2(width, 40f);
        borderRect.anchoredPosition = Vector2.zero;

        var buttonObj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObj.transform.SetParent(border.transform, false);
        var buttonRect = (RectTransform)buttonObj.transform;
        StretchInset(buttonRect, 2f, 2f, 2f, 2f);

        var backgroundImage = buttonObj.GetComponent<Image>();
        backgroundImage.color = Color.white;
        backgroundImage.raycastTarget = true;

        button = buttonObj.GetComponent<Button>();
        MenuButtonVisual.Attach(button, backgroundImage, normalColor, hoverColor, pressedColor, disabledColor);
        button.onClick.AddListener(onClick);

        labelText = CreateProtectedText(
            name + "Label",
            buttonObj.transform,
            templateFont,
            15f,
            FontStyles.Bold,
            ButtonTextColor,
            TextAlignmentOptions.Center,
            wordWrap: false);
        StretchInset(labelText.rectTransform, 6f, 2f, 6f, 2f);
    }

    private static void BuildActionButton(
        string name,
        RectTransform footerRect,
        TMP_FontAsset? templateFont,
        float width,
        float rightOffset,
        Color borderColor,
        Color normalColor,
        Color hoverColor,
        Color pressedColor,
        Color disabledColor,
        UnityEngine.Events.UnityAction onClick,
        out Button button,
        out TextMeshProUGUI labelText)
    {
        var border = CreatePanelObject(name + "Border", footerRect, borderColor, raycastTarget: false);
        var borderRect = border.rectTransform;
        borderRect.anchorMin = new Vector2(1f, 0.5f);
        borderRect.anchorMax = new Vector2(1f, 0.5f);
        borderRect.pivot = new Vector2(1f, 0.5f);
        borderRect.sizeDelta = new Vector2(width, 40f);
        borderRect.anchoredPosition = new Vector2(-rightOffset, 0f);

        var buttonObj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObj.transform.SetParent(border.transform, false);
        var buttonRect = (RectTransform)buttonObj.transform;
        StretchInset(buttonRect, 2f, 2f, 2f, 2f);

        var backgroundImage = buttonObj.GetComponent<Image>();
        backgroundImage.color = Color.white;
        backgroundImage.raycastTarget = true;

        button = buttonObj.GetComponent<Button>();
        MenuButtonVisual.Attach(button, backgroundImage, normalColor, hoverColor, pressedColor, disabledColor);
        button.onClick.AddListener(onClick);

        labelText = CreateProtectedText(
            name + "Label",
            buttonObj.transform,
            templateFont,
            15.5f,
            FontStyles.Bold,
            ButtonTextColor,
            TextAlignmentOptions.Center,
            wordWrap: false);
        StretchInset(labelText.rectTransform, 6f, 2f, 6f, 2f);
    }

    private static void OnCheckboxToggled()
    {
        _dontAskAgainChecked = !_dontAskAgainChecked;
        SpeechPackManagerService.SetPromptOnStartup(!_dontAskAgainChecked);
        PlayMenuSfx(confirm: true);
        UpdateCheckboxVisual();
    }

    private static void OnUninstallButtonClicked()
    {
        if (SpeechPackManagerService.IsBusy)
        {
            return;
        }

        PlayMenuSfx(confirm: true);
        _ = SpeechPackManagerService.StartUninstallAsync();
        ApplyProgressSnapshot(SpeechPackManagerService.GetProgressSnapshot());
    }

    private static void CancelModal()
    {
        if (_modalRoot == null || !_modalRoot.activeSelf) return;
        var state = ResolveEffectiveState(SpeechPackManagerService.GetProgressSnapshot());
        if (state is SpeechPackOperationState.Extracting or SpeechPackOperationState.Uninstalling) return;
        PlayMenuSfx(confirm: false);
        CloseModal();
    }

    private static void OnPrimaryButtonClicked()
    {
        var snapshot = SpeechPackManagerService.GetProgressSnapshot();
        var state = ResolveEffectiveState(snapshot);

        switch (state)
        {
            case SpeechPackOperationState.Downloading:
                PlayMenuSfx(confirm: false);
                SpeechPackManagerService.CancelInstall();
                ApplyProgressSnapshot(SpeechPackManagerService.GetProgressSnapshot());
                return;

            case SpeechPackOperationState.CompletedNeedsRestart:
                PlayMenuSfx(confirm: true);
                CloseModal();
                return;

            case SpeechPackOperationState.Extracting:
            case SpeechPackOperationState.Uninstalling:
                return;

            default:
                PlayMenuSfx(confirm: true);
                _ = SpeechPackManagerService.StartInstallAsync();
                ApplyProgressSnapshot(SpeechPackManagerService.GetProgressSnapshot());
                return;
        }
    }

    private static void OnSecondaryButtonClicked()
    {
        var snapshot = SpeechPackManagerService.GetProgressSnapshot();
        var state = ResolveEffectiveState(snapshot);
        if (state == SpeechPackOperationState.Extracting || state == SpeechPackOperationState.Uninstalling)
        {
            return;
        }

        PlayMenuSfx(confirm: false);
        CloseModal();
    }

    private static void RefreshAllLocalizedTexts(SpeechPackProgressSnapshot snapshot)
    {
        if (_modalRoot == null)
        {
            return;
        }

        UpdateCheckboxVisual();
        ApplyProgressSnapshot(snapshot);
    }

    private static void UpdateCheckboxVisual()
    {
        if (_checkboxCheckMark != null)
        {
            _checkboxCheckMark.SetActive(_dontAskAgainChecked);
        }

        SetProtectedText(_checkboxLabelText, L("不再询问"));
    }

    private static void SetCardExpanded(bool expanded)
    {
        var height = expanded ? ExpandedCardHeight : CompactCardHeight;
        if (_cardBorderRect != null)
        {
            _cardBorderRect.sizeDelta = new Vector2(CardWidth, height);
        }

        if (_cardShadowRect != null)
        {
            _cardShadowRect.sizeDelta = new Vector2(CardWidth + 12f, height + 12f);
        }

        if (_statusRoot != null)
        {
            _statusRoot.SetActive(expanded);
        }
    }

    private static void ApplyProgressSnapshot(SpeechPackProgressSnapshot snapshot)
    {
        if (_modalRoot == null || _statusText == null || _primaryButton == null || _primaryButtonText == null)
        {
            return;
        }

        var state = ResolveEffectiveState(snapshot);
        var clampedProgress = float.IsNaN(snapshot.Progress) || float.IsInfinity(snapshot.Progress)
            ? 0f
            : Mathf.Clamp01(snapshot.Progress);

        var isOutdatedCache = SpeechPackManagerService.HasOutdatedCachedSpeechPack;
        string title;
        if (SpeechPackManagerService.IsInstalled && state == SpeechPackOperationState.Idle)
        {
            title = L("离线语音转文字包");
        }
        else if (isOutdatedCache)
        {
            title = L("离线语音包有更新，是否更新？");
        }
        else
        {
            title = L("是否安装离线语音转文字包？");
        }
        SetProtectedText(_titleText, title);

        switch (state)
        {
            case SpeechPackOperationState.Downloading:
            {
                SetCardExpanded(true);
                ConfigureStatusLayout(showProgressBar: true, reserveDetailColumn: true);
                SetProgressBar(clampedProgress, ProgressBarOrangeColor);

                var percent = Mathf.Clamp(Mathf.RoundToInt(clampedProgress * 100f), 0, 100);
                string transferText;
                if (snapshot.TotalBytes > 0)
                {
                    transferText = L($"已下载 {FormatBytesAsMb(snapshot.DownloadedBytes)} / {FormatBytesAsMb(snapshot.TotalBytes)} ({percent}%)");
                }
                else if (snapshot.DownloadedBytes > 0)
                {
                    transferText = L($"已下载 {FormatBytesAsMb(snapshot.DownloadedBytes)}...");
                }
                else
                {
                    transferText = L("正在连接官方组件源...");
                }

                var statusLead = string.IsNullOrWhiteSpace(snapshot.StatusText)
                    ? L("正在下载离线语音包...")
                    : L(TrimForUi(snapshot.StatusText, 36));

                _statusText.color = ActiveStatusTextColor;
                SetProtectedText(_statusText, statusLead);
                if (_progressDetailText != null)
                {
                    _progressDetailText.gameObject.SetActive(true);
                    _progressDetailText.color = ActiveStatusTextColor;
                    SetProtectedText(_progressDetailText, transferText);
                }

                SetUninstallButtonState(L("卸载语音包"), visible: false, interactable: false);
                SetCheckboxVisible(!SpeechPackManagerService.IsInstalled);
                SetPrimaryButtonState(L("取消下载"), interactable: true, isSuccessStyle: false);
                SetSecondaryButtonState(L("隐藏窗口"), visible: true, interactable: true);
                break;
            }

            case SpeechPackOperationState.Extracting:
            {
                SetCardExpanded(true);
                ConfigureStatusLayout(showProgressBar: true, reserveDetailColumn: true);
                SetProgressBar(clampedProgress > 0f ? clampedProgress : 0.95f, ProgressBarOrangeColor);

                var percent = Mathf.Clamp(Mathf.RoundToInt(clampedProgress * 100f), 0, 100);
                var extractMsg = string.IsNullOrWhiteSpace(snapshot.StatusText)
                    ? L("正在校验并解压官方语音组件...")
                    : L(TrimForUi(snapshot.StatusText, 48));

                _statusText.color = ActiveStatusTextColor;
                SetProtectedText(_statusText, extractMsg);
                if (_progressDetailText != null)
                {
                    _progressDetailText.gameObject.SetActive(true);
                    _progressDetailText.color = ActiveStatusTextColor;
                    SetProtectedText(_progressDetailText, $"{percent}%");
                }

                SetUninstallButtonState(L("卸载语音包"), visible: false, interactable: false);
                SetCheckboxVisible(false);
                SetPrimaryButtonState(L("正在解压..."), interactable: false, isSuccessStyle: false);
                SetSecondaryButtonState(L("暂时不需要"), visible: true, interactable: false);
                break;
            }

            case SpeechPackOperationState.CompletedNeedsRestart:
            {
                SetCardExpanded(true);
                ConfigureStatusLayout(showProgressBar: true, reserveDetailColumn: false);
                SetProgressBar(1f, ProgressBarGreenColor);

                _statusText.color = SuccessTextColor;
                SetProtectedText(_statusText, L("语音包已安装并配置完成！请重启游戏以启用离线语音转文字功能。"));
                if (_progressDetailText != null)
                {
                    _progressDetailText.gameObject.SetActive(false);
                }

                SetUninstallButtonState(L("卸载语音包"), visible: false, interactable: false);
                SetCheckboxVisible(false);
                SetPrimaryButtonState(L("知道了（稍后重启）"), interactable: true, isSuccessStyle: true);
                SetSecondaryButtonState(L("关闭"), visible: false, interactable: false);
                break;
            }

            case SpeechPackOperationState.Uninstalling:
            {
                SetCardExpanded(true);
                ConfigureStatusLayout(showProgressBar: true, reserveDetailColumn: false);
                SetProgressBar(clampedProgress > 0f ? clampedProgress : 0.5f, ProgressBarOrangeColor);

                _statusText.color = ActiveStatusTextColor;
                SetProtectedText(_statusText, L("正在卸载离线语音包..."));
                if (_progressDetailText != null)
                {
                    _progressDetailText.gameObject.SetActive(false);
                }

                SetUninstallButtonState(L("卸载语音包"), visible: false, interactable: false);
                SetCheckboxVisible(false);
                SetPrimaryButtonState(L("正在卸载..."), interactable: false, isSuccessStyle: false);
                SetSecondaryButtonState(L("暂时不需要"), visible: true, interactable: false);
                break;
            }

            case SpeechPackOperationState.Uninstalled:
            {
                SetCardExpanded(true);
                ConfigureStatusLayout(showProgressBar: false, reserveDetailColumn: false);
                if (_progressDetailText != null)
                {
                    _progressDetailText.gameObject.SetActive(false);
                }

                _statusText.color = HintTextColor;
                SetProtectedText(_statusText, L(snapshot.StatusText));
                SetUninstallButtonState(L("卸载语音包"), visible: false, interactable: false);
                SetCheckboxVisible(!SpeechPackManagerService.IsInstalled);
                SetPrimaryButtonState(L(SpeechPackManagerService.IsInstalled ? "重新安装" : (isOutdatedCache ? "立即更新" : "立即安装")), interactable: true, isSuccessStyle: false);
                SetSecondaryButtonState(L("关闭"), visible: true, interactable: true);
                break;
            }

            case SpeechPackOperationState.Failed:
            {
                SetCardExpanded(true);
                ConfigureStatusLayout(showProgressBar: false, reserveDetailColumn: false);
                if (_progressDetailText != null)
                {
                    _progressDetailText.gameObject.SetActive(false);
                }

                var failureText = FormatFailureMessage(snapshot, out var isUninstallFailure);
                _statusText.color = ErrorTextColor;
                SetProtectedText(_statusText, L(failureText));
                if (isUninstallFailure && SpeechPackManagerService.IsInstalled)
                {
                    SetCheckboxVisible(false);
                    SetUninstallButtonState(L("重试卸载"), visible: true, interactable: true);
                    SetPrimaryButtonState(L("重新安装"), interactable: true, isSuccessStyle: false);
                    SetSecondaryButtonState(L("关闭"), visible: true, interactable: true);
                }
                else
                {
                    SetUninstallButtonState(L("卸载语音包"), visible: false, interactable: false);
                    SetCheckboxVisible(!SpeechPackManagerService.IsInstalled);
                    SetPrimaryButtonState(L(isOutdatedCache ? "重试更新" : "重试安装"), interactable: true, isSuccessStyle: false);
                    SetSecondaryButtonState(L("暂时不需要"), visible: true, interactable: true);
                }
                break;
            }

            default:
            {
                if (_progressDetailText != null)
                {
                    _progressDetailText.gameObject.SetActive(false);
                }

                if (SpeechPackManagerService.IsInstalled)
                {
                    SetCardExpanded(true);
                    ConfigureStatusLayout(showProgressBar: false, reserveDetailColumn: false);
                    _statusText.color = SuccessTextColor;
                    SetProtectedText(_statusText, L("离线语音包已安装就绪。"));
                    SetCheckboxVisible(false);
                    SetUninstallButtonState(L("卸载语音包"), visible: true, interactable: true);
                    SetPrimaryButtonState(L("重新安装"), interactable: true, isSuccessStyle: false);
                    SetSecondaryButtonState(L("关闭"), visible: true, interactable: true);
                }
                else if (isOutdatedCache)
                {
                    SetCardExpanded(true);
                    ConfigureStatusLayout(showProgressBar: false, reserveDetailColumn: false);
                    _statusText.color = HintTextColor;
                    SetProtectedText(_statusText, L("检测到旧版语音包缓存，将从官方组件源（NuGet / sherpa-onnx）更新。"));
                    SetUninstallButtonState(L("卸载语音包"), visible: false, interactable: false);
                    SetCheckboxVisible(true);
                    SetPrimaryButtonState(L("立即更新"), interactable: true, isSuccessStyle: false);
                    SetSecondaryButtonState(L("暂时不需要"), visible: true, interactable: true);
                }
                else
                {
                    SetCardExpanded(false);
                    SetUninstallButtonState(L("卸载语音包"), visible: false, interactable: false);
                    SetCheckboxVisible(true);
                    SetPrimaryButtonState(L("立即安装"), interactable: true, isSuccessStyle: false);
                    SetSecondaryButtonState(L("暂时不需要"), visible: true, interactable: true);
                }

                break;
            }
        }
        ModalFocus.Refresh(_modalButtons);
    }

    private static SpeechPackOperationState ResolveEffectiveState(SpeechPackProgressSnapshot snapshot)
    {
        if (snapshot.State == SpeechPackOperationState.Idle && SpeechPackManagerService.PendingRestartAfterInstall)
        {
            return SpeechPackOperationState.CompletedNeedsRestart;
        }

        return snapshot.State;
    }

    private static void ConfigureStatusLayout(bool showProgressBar, bool reserveDetailColumn)
    {
        if (_progressTrackRoot != null)
        {
            _progressTrackRoot.SetActive(showProgressBar);
        }

        if (_statusText == null)
        {
            return;
        }

        if (showProgressBar)
        {
            var rightPadding = reserveDetailColumn ? 235f : 14f;
            AnchorTopStretch(_statusText.rectTransform, 6f, 42f, 14f, rightPadding);
            _statusText.alignment = TextAlignmentOptions.MidlineLeft;
        }
        else
        {
            StretchInset(_statusText.rectTransform, 14f, 8f, 14f, 8f);
            _statusText.alignment = TextAlignmentOptions.MidlineLeft;
        }
    }

    private static void SetProgressBar(float progress, Color fillColor)
    {
        if (_progressFillRect != null)
        {
            _progressFillRect.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
        }

        if (_progressFillImage != null)
        {
            _progressFillImage.color = fillColor;
        }
    }

    private static void SetCheckboxVisible(bool visible)
    {
        if (_checkboxRoot != null)
        {
            _checkboxRoot.SetActive(visible);
        }
    }

    private static void SetUninstallButtonState(string label, bool visible, bool interactable)
    {
        if (_uninstallButton == null || _uninstallButtonText == null)
        {
            return;
        }

        var borderParent = _uninstallButton.transform.parent;
        if (borderParent != null)
        {
            borderParent.gameObject.SetActive(visible);
        }

        _uninstallButton.interactable = interactable;
        _uninstallButton.GetComponent<MenuButtonVisual>()?.Apply();
        SetProtectedText(_uninstallButtonText, label);
    }

    private static void SetPrimaryButtonState(string label, bool interactable, bool isSuccessStyle)
    {
        if (_primaryButton == null || _primaryButtonText == null)
        {
            return;
        }

        _primaryButton.interactable = interactable;
        var visual = _primaryButton.GetComponent<MenuButtonVisual>();
        if (visual != null)
        {
            if (isSuccessStyle)
            {
                visual.SetPalette(PrimaryButtonSuccessColor, PrimaryButtonSuccessHoverColor, PrimaryButtonSuccessColor, PrimaryButtonDisabledColor);
            }
            else
            {
                visual.SetPalette(PrimaryButtonNormalColor, PrimaryButtonHoverColor, PrimaryButtonPressedColor, PrimaryButtonDisabledColor);
            }
        }
        SetProtectedText(_primaryButtonText, label);
    }

    private static void SetSecondaryButtonState(string label, bool visible, bool interactable)
    {
        if (_secondaryButton == null || _secondaryButtonText == null)
        {
            return;
        }

        var borderParent = _secondaryButton.transform.parent;
        if (borderParent != null)
        {
            borderParent.gameObject.SetActive(visible);
        }

        _secondaryButton.interactable = interactable;
        _secondaryButton.GetComponent<MenuButtonVisual>()?.Apply();
        SetProtectedText(_secondaryButtonText, label);
    }

    private static void PlayMenuSfx(bool confirm)
    {
        var menu = _activeMenu;
        if (menu == null)
        {
            return;
        }

        try
        {
            if (confirm)
            {
                menu.PlayConfirmSFX();
            }
            else
            {
                menu.PlayCancelSFX();
            }
        }
        catch
        {
            // Ignore audio playback issues if menu audio source is unavailable.
        }
    }

    private static TMP_FontAsset? ResolveMenuFont(MenuManager menu)
    {
        if (menu.menuNotificationText?.font != null)
        {
            return menu.menuNotificationText.font;
        }

        if (menu.loadingText?.font != null)
        {
            return menu.loadingText.font;
        }

        if (menu.tipTextHostSettings?.font != null)
        {
            return menu.tipTextHostSettings.font;
        }

        return TMP_Settings.defaultFontAsset;
    }

    private static TextMeshProUGUI CreateProtectedText(
        string name,
        Transform parent,
        TMP_FontAsset? font,
        float fontSize,
        FontStyles fontStyle,
        Color color,
        TextAlignmentOptions alignment,
        bool wordWrap)
    {
        var obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        var text = obj.AddComponent<TextMeshProUGUI>();
        UiTextRoleRegistry.Preserve(text);
        ProtectedModalTexts.Add(text);

        if (font != null)
        {
            text.font = font;
        }

        text.fontSize = fontSize;
        text.fontStyle = fontStyle;
        text.color = color;
        text.alignment = alignment;
        text.enableWordWrapping = wordWrap;
        text.enableAutoSizing = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        return text;
    }

    private static void SetProtectedText(TextMeshProUGUI? text, string value)
    {
        if (text == null)
        {
            return;
        }

        UiTextRoleRegistry.Preserve(text);
        if (!string.Equals(text.text, value, StringComparison.Ordinal))
        {
            text.text = value;
        }

        FontFallbackService.ApplyFallback(text, value, candidateContainsEastAsianGlyph: true);
    }

    private static Image CreatePanelObject(string name, Transform parent, Color color, bool raycastTarget)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.transform.SetParent(parent, false);
        var image = obj.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = raycastTarget;
        return image;
    }

    private static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void StretchInset(RectTransform rect, float left, float top, float right, float bottom)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    private static void CenterFixed(RectTransform rect, float width, float height, Vector2 offset)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = offset;
    }

    private static void AnchorTopStretch(RectTransform rect, float topOffset, float height, float leftPadding, float rightPadding)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(leftPadding, -(topOffset + height));
        rect.offsetMax = new Vector2(-rightPadding, -topOffset);
    }

    private static void AnchorBottomStretch(RectTransform rect, float bottomOffset, float height, float leftPadding, float rightPadding)
    {
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.offsetMin = new Vector2(leftPadding, bottomOffset);
        rect.offsetMax = new Vector2(-rightPadding, bottomOffset + height);
    }

    private static string L(string simplifiedText)
    {
        return LocaleService.IsTraditionalChinese
            ? TraditionalChineseOutputAdapter.ConvertForActiveLocale(simplifiedText)
            : simplifiedText;
    }

    private static string FormatBytesAsMb(long bytes)
    {
        var megabytes = Math.Max(0L, bytes) / (1024d * 1024d);
        return megabytes.ToString("0.0", CultureInfo.InvariantCulture) + " MB";
    }

    private static string FormatFailureMessage(SpeechPackProgressSnapshot snapshot, out bool isUninstallFailure)
    {
        var status = snapshot.StatusText ?? string.Empty;
        var error = snapshot.ErrorMessage ?? string.Empty;
        isUninstallFailure =
            status.IndexOf("卸载", StringComparison.Ordinal) >= 0 ||
            status.IndexOf("卸載", StringComparison.Ordinal) >= 0 ||
            error.IndexOf("卸载", StringComparison.Ordinal) >= 0 ||
            error.IndexOf("卸載", StringComparison.Ordinal) >= 0;

        string prefix;
        if (isUninstallFailure)
        {
            prefix = "卸载失败：";
        }
        else if (status.IndexOf("安装", StringComparison.Ordinal) >= 0 ||
                 status.IndexOf("下载", StringComparison.Ordinal) >= 0 ||
                 status.IndexOf("解压", StringComparison.Ordinal) >= 0)
        {
            prefix = "安装失败：";
        }
        else
        {
            prefix = "操作失败：";
        }

        var detail = !string.IsNullOrWhiteSpace(error)
            ? error
            : (!string.IsNullOrWhiteSpace(status) ? status : "网络异常或文件校验未通过");
        var trimmed = TrimForUi(detail, 110);
        if (trimmed.StartsWith("卸载失败", StringComparison.Ordinal) ||
            trimmed.StartsWith("卸載失敗", StringComparison.Ordinal) ||
            trimmed.StartsWith("安装失败", StringComparison.Ordinal) ||
            trimmed.StartsWith("安裝失敗", StringComparison.Ordinal) ||
            trimmed.StartsWith("操作失败", StringComparison.Ordinal) ||
            trimmed.StartsWith("操作失敗", StringComparison.Ordinal))
        {
            return trimmed;
        }

        return prefix + trimmed;
    }

    private static string TrimForUi(string text, int maxLength)
    {
        var singleLine = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (singleLine.Length <= maxLength)
        {
            return singleLine;
        }

        return singleLine.Substring(0, Math.Max(1, maxLength - 3)).TrimEnd() + "...";
    }
}

internal sealed class SpeechPackPromptDriver : MonoBehaviour
{
    private void OnDisable()
    {
        SpeechPackPromptUiService.OnDriverDisabled(this);
    }

    private void Update()
    {
        SpeechPackPromptUiService.TickDriver(this, Time.unscaledDeltaTime);
    }

    private void OnDestroy()
    {
        SpeechPackPromptUiService.OnDriverDestroyed(this);
    }
}
