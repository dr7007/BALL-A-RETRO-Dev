using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BallRecoveryUITests
{
    GameObject root, events;
    Scene scene;
    PSH_Script_SettingController settings;
    YJ_Script_BallRecoveryController recovery;
    Button rescue;

    [UnitySetUp] public IEnumerator Setup()
    {
        Time.timeScale = 1;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        events = new GameObject("Recovery UI events", typeof(EventSystem));
        root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Public/Main_Game/UI_Game/Prefabs/Canvas_GameScene.prefab"));
        scene = SceneManager.CreateScene("Main_Scene_Game");
        SceneManager.MoveGameObjectToScene(root, scene);
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        settings = root.GetComponent<PSH_Script_SettingController>();
        var transforms = root.GetComponentsInChildren<Transform>(true);
        settings.panelSetting = transforms.Single(t => t.name == "Panel_Setting").gameObject;
        settings.panelWarning = transforms.Single(t => string.Equals(t.name, "Image_Warning", System.StringComparison.OrdinalIgnoreCase)).gameObject;
        settings.goToLobbyButton = transforms.Single(t => t.name == "Button_GoToLobby").gameObject;
        yield return null;
        recovery = root.GetComponent<YJ_Script_BallRecoveryController>();
        rescue = settings.panelSetting.GetComponentsInChildren<Button>(true).Single(b => b.name == "Button_EmergencyRescue");
        settings.ToggleMenu();
        yield return null;
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if (root != null) Object.DestroyImmediate(root);
        if (events != null) Object.DestroyImmediate(events);
        if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        Time.timeScale = 1; Cursor.visible = true; Cursor.lockState = CursorLockMode.None;
        LocaleTestContext.Select("ko");
    }

    Button PanelButton(string name) => recovery.Panel.GetComponentsInChildren<Button>(true).Single(b => b.name == name);
    void Click(Button button)
    {
        Canvas.ForceUpdateCanvases();
        var rect = (RectTransform)button.transform;
        var data = new PointerEventData(EventSystem.current) {
            position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)),
            button = PointerEventData.InputButton.Left
        };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(data, hits);
        Assert.That(hits, Is.Not.Empty, button.name);
        Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject), Is.EqualTo(button.gameObject),
            "The actual topmost graphic must route the click to " + button.name);
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerClickHandler);
    }

    [UnityTest] public IEnumerator EmergencyButtonOpensConfirmationWithoutLobbyActionAndCancelKeepsMenu()
    {
        Assert.That(rescue.interactable, Is.True);
        Assert.That(rescue.onClick.GetPersistentEventCount(), Is.Zero, "Cloning must not retain the prefab's lobby callback.");
        Click(rescue); yield return null;
        Assert.That(recovery.Requests, Is.EqualTo(1));
        Assert.That(settings.panelWarning.activeSelf, Is.False);
        Assert.That(settings.panelSetting.activeSelf, Is.True);
        Assert.That(recovery.IsConfirmationOpen, Is.True);
        Assert.That(Time.timeScale, Is.Zero); Assert.That(Cursor.visible, Is.True);
        Click(PanelButton("Cancel"));
        Assert.That(recovery.Cancellations, Is.EqualTo(1));
        Assert.That(PSH_Script_SettingController.IsMenuOpen, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
    }

    [UnityTest] public IEnumerator EscapeCancelsOnlyTheTopConfirmationBeforeClosingSettings()
    {
        Click(rescue); yield return null;
        settings.ToggleMenu();
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Assert.That(recovery.Cancellations, Is.EqualTo(1));
        Assert.That(PSH_Script_SettingController.IsMenuOpen, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        settings.ToggleMenu();
        Assert.That(PSH_Script_SettingController.IsMenuOpen, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(1));
    }

    [UnityTest] public IEnumerator ConfirmationDispatchesOnceAndHiddenStaleClicksAreIgnored()
    {
        Click(rescue); yield return null;
        var confirm = PanelButton("Confirm");
        Click(confirm); confirm.onClick.Invoke();
        Assert.That(recovery.Confirmations, Is.EqualTo(1));
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Assert.That(PSH_Script_SettingController.IsMenuOpen, Is.False);
    }

    [UnityTest] public IEnumerator UnavailableRecoveryIsDisabledAndFocusCannotReachBackground()
    {
        recovery.CanRequestRecovery = false; yield return null;
        Assert.That(rescue.interactable, Is.False);
        rescue.onClick.Invoke(); Assert.That(recovery.Requests, Is.Zero);
        recovery.CanRequestRecovery = true; yield return null;
        Click(rescue); yield return null;
        EventSystem.current.SetSelectedGameObject(rescue.gameObject);
        typeof(PSH_Script_BallRescuePanel).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(recovery.Panel, null);
        Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(PanelButton("Cancel").gameObject));
        recovery.Panel.ShowUnavailable();
        Assert.That(PanelButton("Confirm").interactable, Is.False);
        Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(PanelButton("Cancel").gameObject));
        Click(PanelButton("Cancel"));
        Assert.That(PSH_Script_SettingController.IsMenuOpen, Is.True);
    }

    [UnityTest] public IEnumerator EverySupportedLocaleFitsTheVisibleConfirmation()
    {
        Click(rescue); yield return null;
        foreach (var code in new[] { "ko", "en", "ja" })
        {
            LocaleTestContext.Select(code); yield return LocalizationSettings.InitializationOperation; yield return null;
            recovery.Panel.Hide();
            recovery.Panel.Show(() => { }, () => { });
            AssertLocalizedTextFits(code, "confirmation");
            recovery.Panel.ShowUnavailable();
            AssertLocalizedTextFits(code, "unavailable");
            Assert.That(rescue.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(PSH_Script_Localization.Text("Rescue_Button")));
        }
    }

    void AssertLocalizedTextFits(string code, string state)
    {
        Canvas.ForceUpdateCanvases();
        foreach (var text in recovery.Panel.GetComponentsInChildren<TMP_Text>())
        {
            text.ForceMeshUpdate();
            Assert.That(text.text.StartsWith("Rescue_"), Is.False, code + ": untranslated key");
            Assert.That(text.isTextOverflowing, Is.False, code + ": " + state + ": " + text.name);
        }
    }

    [Test] public void SettingsSnapshotDistinguishesRunningGameplayFromAnExistingPause()
    {
        Assert.That(settings.PausedRunningGameplay, Is.True);
        settings.CloseMenu(); Time.timeScale = 0; settings.ToggleMenu();
        Assert.That(settings.PausedRunningGameplay, Is.False);
        settings.CloseMenu(); Time.timeScale = 1; settings.ToggleMenu();
        KHS_Script_ScoreManager.EndGame("Ending2");
        Assert.That(settings.PausedRunningGameplay, Is.False);
    }
}
