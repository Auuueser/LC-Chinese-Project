using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace V81TestChn;

internal static class ChatImeService
{
    private static readonly ChatImeSubmitState State = new();
    private static readonly ChatImeSubmitState TerminalState = new();
    private static readonly ChatInputActivationState Activation = new();
    private static TMP_InputField? _field;
    private static TMP_InputField? _activationField;
    private static bool _queuedActivationByUs;
    private static bool _previousSessionCanceled;
    private static Keyboard? _keyboard;
    private static bool _eventComposing;
    private static Terminal? _terminal;
    private static TMP_InputField? _terminalField;
    private static Keyboard? _terminalKeyboard;
    private static bool _terminalEventComposing;
    private static InputActionAsset? _submitAsset;
    private static InputAction? _submitAction;

    internal static bool ShouldBlockActionDispatch(int actionIndex, InputActionMap actionMap, InputActionPhase phase)
    {
        if (phase != InputActionPhase.Performed || Plugin.IsRuntimeShuttingDown) return false;
        var asset = InputSystem.actions;
        if (!ReferenceEquals(asset, _submitAsset))
        {
            _submitAsset = asset;
            _submitAction = asset?.FindAction("SubmitChat", false);
        }
        // Dispatch is upstream of every HUD prefix, including command handlers
        // that execute at int.MaxValue priority. Never reorder their patches or
        // alter their text. Input System still completes its state transition.
        if (_submitAction == null || !ReferenceEquals(actionMap, _submitAction.actionMap) ||
            actionIndex != _submitAction.m_ActionIndexInState) return false;
        var hud = HUDManager.Instance;
        return hud != null && ShouldBlockSubmit(hud);
    }

    internal static void OnChatOpened(HUDManager hud)
    {
        if (!ReferenceEquals(hud, HUDManager.Instance) ||
            GameNetworkManager.Instance?.localPlayerController?.isTypingChat != true) return;
        EndActivationRequest();
        _activationField = hud.chatTextField;
        _previousSessionCanceled = _activationField != null && _activationField.m_WasCanceled;
        Activation.Begin(Time.frameCount);
        // m_WasCanceled can still describe the previous session until TMP's
        // deferred activation runs. The new explicit open supersedes it.
        RecoverActivation();
        Refresh();
    }

    internal static void OnTerminalOpened(Terminal? terminal)
    {
        if (Plugin.IsRuntimeShuttingDown || terminal == null || terminal.screenText == null) return;
        ClearTerminalObservation();
        _terminal = terminal;
        _terminalField = terminal.screenText;
        TerminalState.Open(Time.frameCount, EnterHeld());
        RefreshTerminal();
    }

    internal static void OnTerminalClosed(Terminal? terminal)
    {
        if (terminal == null || ReferenceEquals(terminal, _terminal))
        {
            ClearTerminalObservation();
            _terminal = null;
        }
    }

    internal static void ObserveLateUpdate(TMP_InputField field)
    {
        if (ReferenceEquals(field, _activationField))
        {
            RecoverActivation();
            Refresh();
        }
        if (IsActiveTerminalField(field)) RefreshTerminal();
    }

    internal static void ObserveSelectedField(TMP_InputField field)
    {
        if (ReferenceEquals(field, _activationField) && field.isFocused) _previousSessionCanceled = false;
        if (ReferenceEquals(field, HUDManager.Instance?.chatTextField)) Refresh();
        if (IsActiveTerminalField(field)) RefreshTerminal();
    }

    internal static void ReleaseField(TMP_InputField field, bool pointerSelection)
    {
        // EventSystem sends OnDeselect before publishing its next selection.
        // A lifecycle callback alone cannot distinguish a rebuild from another
        // UI taking focus. Check that selection after the event in LateUpdate.
        if (ReferenceEquals(field, _activationField) &&
            (pointerSelection || (field.m_WasCanceled && !_previousSessionCanceled) ||
             GameNetworkManager.Instance?.localPlayerController?.isTypingChat != true))
            EndActivationRequest();
        if (ReferenceEquals(field, _field)) ClearObservation();
        if (ReferenceEquals(field, _terminalField)) ClearTerminalObservation();
    }

    internal static void DisableField(TMP_InputField field)
    {
        // Reparenting under an initially inactive UI container can disable and
        // re-enable the field before its first LateUpdate. Keep only the bounded
        // open request; composition state and keyboard subscriptions are released.
        if (ReferenceEquals(field, _field)) ClearObservation();
        if (ReferenceEquals(field, _terminalField)) ClearTerminalObservation();
    }

    internal static bool ShouldBlockSubmit(HUDManager hud)
        => ReferenceEquals(hud, HUDManager.Instance) && Refresh() &&
           State.ShouldBlock(Time.frameCount, EnterHeld());

    internal static bool ShouldBlockTerminalSubmit(Terminal? terminal)
        => terminal != null && terminal.terminalInUse &&
           (ReferenceEquals(terminal, _terminal) || _terminal == null) &&
           RefreshTerminal(terminal) &&
           TerminalState.ShouldBlock(Time.frameCount, EnterHeld());

    internal static bool ShouldBlockKey(TMP_InputField field, Event evt)
        => (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) &&
           ShouldBlockFieldSubmit(field);

    internal static bool ShouldBlockFieldSubmit(TMP_InputField field)
    {
        if (!field.isFocused) return false;
        if (ReferenceEquals(field, HUDManager.Instance?.chatTextField) &&
            Refresh() && State.ShouldBlock(Time.frameCount, EnterHeld()))
            return true;
        return IsActiveTerminalField(field) &&
               RefreshTerminal() && TerminalState.ShouldBlock(Time.frameCount, EnterHeld());
    }

    internal static void Clear()
    {
        EndActivationRequest();
        ClearObservation();
        ClearTerminalObservation();
        _terminal = null;
        _submitAsset = null;
        _submitAction = null;
    }

    private static bool IsActiveTerminalField(TMP_InputField field)
        => _terminal != null && _terminal.terminalInUse && ReferenceEquals(field, _terminal.screenText);

    private static void EndActivationRequest()
    {
        // A cancel/other UI selection can occur after our request but before
        // TMP consumes it. Revoke only the request we supplied, never TMP's or
        // another mod's pre-existing activation request.
        if (_queuedActivationByUs && _activationField != null && !_activationField.isFocused)
            _activationField.m_ShouldActivateNextUpdate = false;
        _queuedActivationByUs = false;
        _previousSessionCanceled = false;
        Activation.Reset();
        _activationField = null;
    }

    private static void ClearObservation()
    {
        if (_keyboard != null) _keyboard.onIMECompositionChange -= OnCompositionChanged;
        _keyboard = null;
        _field = null;
        _eventComposing = false;
        State.Reset();
    }

    private static void ClearTerminalObservation()
    {
        if (_terminalKeyboard != null) _terminalKeyboard.onIMECompositionChange -= OnTerminalCompositionChanged;
        _terminalKeyboard = null;
        _terminalField = null;
        _terminalEventComposing = false;
        TerminalState.Reset();
    }

    private static void RecoverActivation()
    {
        var field = _activationField;
        if (field != null && (field.isFocused || !field.m_WasCanceled)) _previousSessionCanceled = false;
        if (_queuedActivationByUs && (field == null || field.isFocused || !field.m_ShouldActivateNextUpdate))
            _queuedActivationByUs = false;
        var events = EventSystem.current;
        var player = GameNetworkManager.Instance?.localPlayerController;
        var available = !Plugin.IsRuntimeShuttingDown && Application.isFocused &&
            field != null && ReferenceEquals(field, HUDManager.Instance?.chatTextField) &&
            field.isActiveAndEnabled && field.IsInteractable() && !field.readOnly && events != null;
        var selected = events != null ? events.currentSelectedGameObject : null;
        if (Activation.ShouldActivate(Time.frameCount, player != null && player.isTypingChat,
            available, selected != null && (field == null || !ReferenceEquals(selected, field.gameObject)),
            !_previousSessionCanceled && field != null && field.m_WasCanceled,
            field != null && field.isFocused, field != null && field.m_ShouldActivateNextUpdate))
        {
            // Use TMP's own activation path, preserving IME, caret, selection,
            // validation and all third-party input/submit listeners.
            field!.ActivateInputField();
            _queuedActivationByUs = field.m_ShouldActivateNextUpdate;
        }
        if (!Activation.Pending) EndActivationRequest();
    }

    private static bool Refresh()
    {
        var field = HUDManager.Instance?.chatTextField;
        var player = GameNetworkManager.Instance?.localPlayerController;
        if (Plugin.IsRuntimeShuttingDown || !Application.isFocused || field == null || player == null ||
            !player.isTypingChat || !field.isActiveAndEnabled ||
            (!field.isFocused && (EventSystem.current == null ||
             !ReferenceEquals(EventSystem.current.currentSelectedGameObject, field.gameObject))))
        {
            if (_field != null || _keyboard != null) ClearObservation();
            return false;
        }

        if (!ReferenceEquals(field, _field))
        {
            ClearObservation();
            _field = field;
            State.Open(Time.frameCount, EnterHeld());
        }
        var keyboard = Keyboard.current;
        if (!ReferenceEquals(keyboard, _keyboard))
        {
            if (_keyboard != null) _keyboard.onIMECompositionChange -= OnCompositionChanged;
            _keyboard = keyboard;
            _eventComposing = false;
            if (_keyboard != null) _keyboard.onIMECompositionChange += OnCompositionChanged;
        }

        // Read the same BaseInput as TMP, including any UI input override.
        var input = EventSystem.current?.currentInputModule?.input;
        var composition = input != null ? input.compositionString : Input.compositionString;
        State.Observe(Time.frameCount, _eventComposing || !string.IsNullOrEmpty(composition), EnterHeld(), EnterReleased());
        return true;
    }

    private static bool RefreshTerminal(Terminal? explicitTerminal = null)
    {
        var terminal = explicitTerminal ?? _terminal;
        var field = terminal?.screenText;
        if (Plugin.IsRuntimeShuttingDown || !Application.isFocused || terminal == null ||
            !terminal.terminalInUse || field == null || !field.isActiveAndEnabled ||
            (!field.isFocused && (EventSystem.current == null ||
             !ReferenceEquals(EventSystem.current.currentSelectedGameObject, field.gameObject))))
        {
            if (_terminalField != null || _terminalKeyboard != null) ClearTerminalObservation();
            return false;
        }

        if (!ReferenceEquals(terminal, _terminal) || !ReferenceEquals(field, _terminalField))
        {
            ClearTerminalObservation();
            _terminal = terminal;
            _terminalField = field;
            TerminalState.Open(Time.frameCount, EnterHeld());
        }
        var keyboard = Keyboard.current;
        if (!ReferenceEquals(keyboard, _terminalKeyboard))
        {
            if (_terminalKeyboard != null) _terminalKeyboard.onIMECompositionChange -= OnTerminalCompositionChanged;
            _terminalKeyboard = keyboard;
            _terminalEventComposing = false;
            if (_terminalKeyboard != null) _terminalKeyboard.onIMECompositionChange += OnTerminalCompositionChanged;
        }

        var input = EventSystem.current?.currentInputModule?.input;
        var composition = input != null ? input.compositionString : Input.compositionString;
        TerminalState.Observe(Time.frameCount, _terminalEventComposing || !string.IsNullOrEmpty(composition), EnterHeld(), EnterReleased());
        return true;
    }

    private static void OnCompositionChanged(IMECompositionString composition)
    {
        _eventComposing = composition.Count > 0;
        // Preserve the end-of-composition frame even if it precedes the action
        // callback and TMP already reports an empty composition string.
        State.Observe(Time.frameCount, _eventComposing, EnterHeld(), EnterReleased());
    }

    private static void OnTerminalCompositionChanged(IMECompositionString composition)
    {
        _terminalEventComposing = composition.Count > 0;
        TerminalState.Observe(Time.frameCount, _terminalEventComposing, EnterHeld(), EnterReleased());
    }

    private static bool EnterReleased()
    {
        var keyboard = Keyboard.current;
        return keyboard != null && (keyboard.enterKey.wasReleasedThisFrame || keyboard.numpadEnterKey.wasReleasedThisFrame);
    }

    private static bool EnterHeld()
    {
        var keyboard = Keyboard.current;
        return keyboard != null && (keyboard.enterKey.isPressed || keyboard.numpadEnterKey.isPressed);
    }
}
