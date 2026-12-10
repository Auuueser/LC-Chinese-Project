using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace V81TestChn;

internal static class MenuButtonNavigation
{
    internal static bool KeyboardFocusVisible { get; private set; }
    internal static event Action? KeyboardFocusChanged;

    internal static void SetKeyboardFocusVisible(bool visible)
    {
        if (KeyboardFocusVisible == visible) return;
        KeyboardFocusVisible = visible;
        KeyboardFocusChanged?.Invoke();
    }

    internal static bool CanFocus(Selectable? button) =>
        button != null && button.isActiveAndEnabled && button.IsInteractable();

    internal static void SetLoop(List<Button> buttons)
    {
        for (var i = 0; i < buttons.Count; i++)
        {
            var previous = buttons[(i + buttons.Count - 1) % buttons.Count];
            var next = buttons[(i + 1) % buttons.Count];
            buttons[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = previous, selectOnLeft = previous,
                selectOnDown = next, selectOnRight = next
            };
        }
    }

    internal static void HandleTab(List<Button> buttons)
    {
        var keyboard = Keyboard.current;
        var events = EventSystem.current;
        if (keyboard == null || !keyboard.tabKey.wasPressedThisFrame || events == null || buttons.Count == 0) return;
        var selected = events.currentSelectedGameObject;
        var current = buttons.FindIndex(button => button.gameObject == selected);
        var delta = keyboard.shiftKey.isPressed ? -1 : 1;
        var next = current < 0 ? 0 : (current + delta + buttons.Count) % buttons.Count;
        SetKeyboardFocusVisible(true);
        events.SetSelectedGameObject(buttons[next].gameObject);
    }
}

internal sealed class MenuButtonVisual : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler,
    ISelectHandler, IDeselectHandler, IMoveHandler
{
    private Graphic? _target;
    private Button? _button;
    private Color _normal, _hover, _pressed, _disabled;
    private bool _pointerInside, _pointerDown, _selected;

    internal static MenuButtonVisual Attach(Button button, Graphic target, Color normal, Color hover, Color pressed, Color disabled)
    {
        button.targetGraphic = target;
        button.transition = Selectable.Transition.None;
        var visual = button.GetComponent<MenuButtonVisual>() ?? button.gameObject.AddComponent<MenuButtonVisual>()!;
        visual._button = button;
        visual._target = target;
        visual.SetPalette(normal, hover, pressed, disabled);
        return visual;
    }

    internal void SetPalette(Color normal, Color hover, Color pressed, Color disabled)
    {
        _normal = normal;
        _hover = hover;
        _pressed = pressed;
        _disabled = disabled;
        Apply();
    }

    internal void Apply()
    {
        if (_target == null) return;
        var interactable = _button == null || _button.IsInteractable();
        if (!interactable) _target.color = _disabled;
        else if (_pointerDown) _target.color = _pressed;
        else if (_pointerInside || (_selected && MenuButtonNavigation.KeyboardFocusVisible)) _target.color = _hover;
        else _target.color = _normal;
    }

    private void OnEnable()
    {
        MenuButtonNavigation.KeyboardFocusChanged += Apply;
        _pointerInside = false;
        _pointerDown = false;
        var events = EventSystem.current;
        _selected = events != null && events.currentSelectedGameObject == gameObject;
        Apply();
    }

    private void OnDisable()
    {
        MenuButtonNavigation.KeyboardFocusChanged -= Apply;
        _pointerInside = false;
        _pointerDown = false;
        _selected = false;
        Apply();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _pointerInside = true;
        MenuButtonNavigation.SetKeyboardFocusVisible(false);
        Apply();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _pointerInside = false;
        _pointerDown = false;
        Apply();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        _pointerDown = true;
        MenuButtonNavigation.SetKeyboardFocusVisible(false);
        Apply();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        _pointerDown = false;
        Apply();
    }

    public void OnSelect(BaseEventData eventData)
    {
        _selected = true;
        Apply();
    }

    public void OnDeselect(BaseEventData eventData)
    {
        _selected = false;
        Apply();
    }

    public void OnMove(AxisEventData eventData)
    {
        MenuButtonNavigation.SetKeyboardFocusVisible(true);
    }
}

internal sealed class MenuCancelAction : MonoBehaviour, ICancelHandler
{
    internal Action? Cancel;
    public void OnCancel(BaseEventData eventData)
    {
        eventData.Use();
        Cancel?.Invoke();
    }
}

// The prompt has a separate overlay Canvas. Pointer raycasts hit its backdrop,
// while a dedicated CanvasGroup stops Submit reaching the underlying menu.
internal sealed class MenuModalFocus
{
    private CanvasGroup? _background;
    private bool _previousInteractable = true;
    private bool _previousBlocksRaycasts = true;
    private GameObject? _previous;
    private GameObject? _modal;
    private EventSystem? _events;
    private Button? _fallback;
    private readonly List<Button> _enabled = new(4);
    private int _mask = -1;

    internal void Open(GameObject modal, Canvas? backgroundCanvas, Button? fallback)
    {
        if (_modal == modal) return;
        Close();
        _modal = modal;
        _events = EventSystem.current;
        _previous = _events != null ? _events.currentSelectedGameObject : null;
        _fallback = fallback;
        _mask = -1;
        if (backgroundCanvas == null) return;
        var host = backgroundCanvas.rootCanvas.gameObject;
        // Unity natively disallows multiple CanvasGroups on one GameObject.
        // Reuse an existing component (including across same-frame reopen) and
        // restore its previous flags on Close instead of calling AddComponent blindly.
        _background = host.GetComponent<CanvasGroup>() ?? host.AddComponent<CanvasGroup>();
        if (_background == null) return;
        _previousInteractable = _background.interactable;
        _previousBlocksRaycasts = _background.blocksRaycasts;
        _background.interactable = false;
        _background.blocksRaycasts = false;
    }

    internal void Refresh(Button?[] controls)
    {
        if (_modal == null || !_modal.activeInHierarchy) return;
        var mask = 0;
        for (int i = 0; i < controls.Length; i++)
            if (MenuButtonNavigation.CanFocus(controls[i])) mask |= 1 << i;
        if (_mask != mask)
        {
            _mask = mask;
            _enabled.Clear();
            for (int i = 0; i < controls.Length; i++)
                if ((mask & (1 << i)) != 0) _enabled.Add(controls[i]!);
            MenuButtonNavigation.SetLoop(_enabled);
        }
        var events = EventSystem.current;
        if (events == null) return;
        var selected = events.currentSelectedGameObject;
        foreach (var button in _enabled)
            if (button.gameObject == selected) return;
        // During extraction there can be no enabled buttons; keep the focus
        // in the modal until the completion action becomes available.
        var target = _enabled.Count == 0 ? _modal : _enabled[0].gameObject;
        if (selected != target) events.SetSelectedGameObject(target);
    }

    internal void HandleTab() => MenuButtonNavigation.HandleTab(_enabled);

    internal void Close()
    {
        if (_background != null)
        {
            _background.interactable = _previousInteractable;
            _background.blocksRaycasts = _previousBlocksRaycasts;
        }
        if (_events != null && _events == EventSystem.current && _modal != null)
        {
            var selected = _events.currentSelectedGameObject;
            if (selected == null || selected == _modal || selected.transform.IsChildOf(_modal.transform))
            {
                var oldButton = _previous != null ? _previous.GetComponent<Selectable>() : null;
                var target = MenuButtonNavigation.CanFocus(oldButton) ? oldButton : _fallback;
                _events.SetSelectedGameObject(MenuButtonNavigation.CanFocus(target) ? target!.gameObject : null);
            }
        }
        _modal = null;
        _previous = null;
        _events = null;
        _background = null;
        _previousInteractable = true;
        _previousBlocksRaycasts = true;
        _fallback = null;
        _enabled.Clear();
        _mask = -1;
    }
}

// The vanilla Host button is the default main-menu selection. Its right
// direction is unused in V81. Retain its existing vertical navigation and
// any explicitly configured right-hand link from a menu mod.
internal sealed class MainMenuLanguageEntry : MonoBehaviour, IMoveHandler
{
    internal Button? Target;
    public void OnMove(AxisEventData data)
    {
        if (data.moveDir != MoveDirection.Right || !MenuButtonNavigation.CanFocus(Target)) return;
        if (data.selectedObject != null && data.selectedObject != gameObject) return;
        var host = GetComponent<Button>();
        if (host == null || !MenuButtonNavigation.CanFocus(host) || host.navigation.selectOnRight != null) return;
        MenuButtonNavigation.SetKeyboardFocusVisible(true);
        data.selectedObject = Target!.gameObject;
        data.Use();
    }
}
