using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// This view owns only presentation and focus. The recovery controller owns the
// pause/cursor snapshot and decides whether moving the ball is still safe.
[DefaultExecutionOrder(-9000)]
public sealed class PSH_Script_BallRescuePanel : MonoBehaviour
{
    private TMP_FontAsset font;
    private PSH_Script_LocalizedText message;
    private Button confirmButton, cancelButton;
    private Action confirm, cancel;
    private GameObject previousSelection;

    public static PSH_Script_BallRescuePanel Create()
    {
        var root = new GameObject("BallRescueConfirmation", typeof(RectTransform));
        root.layer = 5;
        root.SetActive(false);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 220;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        root.AddComponent<GraphicRaycaster>();
        var panel = root.AddComponent<PSH_Script_BallRescuePanel>();
        var settings = FindFirstObjectByType<PSH_Script_SettingController>();
        var sample = settings != null && settings.panelSetting != null
            ? settings.panelSetting.GetComponentInChildren<TMP_Text>(true) : null;
        panel.font = sample != null ? sample.font : TMP_Settings.defaultFontAsset;
        panel.Build();
        return panel;
    }

    public void Show(Action onConfirm, Action onCancel)
    {
        if (gameObject.activeSelf) return;
        confirm = onConfirm;
        cancel = onCancel;
        previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        confirmButton.interactable = true;
        message.SetKey("Rescue_ConfirmMessage");
        gameObject.SetActive(true);
        FocusCancel();
    }

    public void Hide()
    {
        confirm = cancel = null;
        if (EventSystem.current != null)
        {
            var selected = EventSystem.current.currentSelectedGameObject;
            if (selected != null && selected.transform.IsChildOf(transform))
                EventSystem.current.SetSelectedGameObject(previousSelection != null && previousSelection.activeInHierarchy
                    ? previousSelection : null);
        }
        previousSelection = null;
        gameObject.SetActive(false);
    }

    public void ShowUnavailable()
    {
        if (!gameObject.activeSelf) return;
        message.SetKey("Rescue_Unavailable");
        confirmButton.interactable = false;
        FocusCancel();
    }

    private void Update() => KeepFocusInside();
    private void LateUpdate() => KeepFocusInside();
    private void KeepFocusInside()
    {
        if (EventSystem.current == null || cancelButton == null) return;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null || !selected.transform.IsChildOf(transform)) FocusCancel();
    }
    private void FocusCancel()
    {
        if (EventSystem.current != null && cancelButton != null)
            EventSystem.current.SetSelectedGameObject(cancelButton.gameObject);
    }

    private void Build()
    {
        var shade = Rect("Backdrop", transform, Vector2.zero, Vector2.zero);
        shade.anchorMin = Vector2.zero;
        shade.anchorMax = Vector2.one;
        shade.gameObject.AddComponent<Image>().color = new Color(.015f, .02f, .04f, .88f);
        var card = Rect("Panel", transform, Vector2.zero, new Vector2(920, 430));
        card.gameObject.AddComponent<Image>().color = new Color(.035f, .05f, .08f, 1f);
        var border = card.gameObject.AddComponent<Outline>();
        border.effectColor = new Color(.38f, .12f, .75f, 1f);
        border.effectDistance = new Vector2(2, -2);
        Label("Title", card, "Rescue_Title", new Vector2(0, 130), new Vector2(820, 58), 36);
        message = Label("Message", card, "Rescue_ConfirmMessage", new Vector2(0, 20), new Vector2(820, 130), 28)
            .GetComponent<PSH_Script_LocalizedText>();
        cancelButton = MakeButton("Cancel", card, "Rescue_Cancel", -205, () => cancel?.Invoke());
        confirmButton = MakeButton("Confirm", card, "Rescue_Move", 205, () => confirm?.Invoke());
        cancelButton.navigation = new Navigation { mode = Navigation.Mode.Explicit,
            selectOnLeft = confirmButton, selectOnRight = confirmButton };
        confirmButton.navigation = new Navigation { mode = Navigation.Mode.Explicit,
            selectOnLeft = cancelButton, selectOnRight = cancelButton };
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private TMP_Text Label(string name, Transform parent, string key, Vector2 position, Vector2 size, float fontSize)
    {
        var rect = Rect(name, parent, position, size);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = fontSize;
        label.fontSizeMin = fontSize * .8f;
        label.fontSizeMax = fontSize;
        label.enableAutoSizing = true;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;
        rect.gameObject.AddComponent<PSH_Script_LocalizedText>().SetKey(key);
        return label;
    }

    private Button MakeButton(string name, Transform parent, string key, float x, UnityEngine.Events.UnityAction action)
    {
        var rect = Rect(name, parent, new Vector2(x, -135), new Vector2(360, 70));
        var image = rect.gameObject.AddComponent<Image>();
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.normalColor = new Color(.10f, .12f, .18f, 1f);
        colors.highlightedColor = colors.selectedColor = new Color(.22f, .30f, .36f, 1f);
        colors.pressedColor = new Color(.13f, .38f, .33f, 1f);
        colors.disabledColor = new Color(.05f, .06f, .08f, .6f);
        colors.fadeDuration = .08f;
        button.colors = colors;
        Label("Text", rect, key, Vector2.zero, new Vector2(336, 62), 28);
        button.onClick.AddListener(action);
        rect.gameObject.AddComponent<PSH_Script_BaseButtonHover>();
        return button;
    }
}
