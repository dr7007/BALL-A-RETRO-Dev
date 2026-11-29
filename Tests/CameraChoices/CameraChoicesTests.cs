using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public class CameraChoicesTestRoller : MonoBehaviour, CJS_IChoiceRoller
{
    public int Picks;
    public List<CJS_ChoiceData> Roll3(out Dictionary<CJS_ChoiceData, float> chances)
    {
        chances = null;
        return new List<CJS_ChoiceData> { new CJS_ChoiceData() };
    }
    public void PushPicked(CJS_ChoiceData picked) { Picks++; }
}

public class CameraChoicesTests
{
    private readonly List<GameObject> objects = new List<GameObject>();
    private Transform rig, main, monitor, ball;
    private KHS_Script_CameraController follow;
    private KHS_Script_CameraManager manager;
    private CJS_Script_ChoiceUIController choices;
    private CameraChoicesTestRoller roller;
    private Transform content;
    private Button skip;
    private Vector3 mainLocalPosition;
    private Quaternion mainLocalRotation;
    private float oldTimeScale;
    private bool oldCursorVisible;
    private CursorLockMode oldCursorLock;
    private const float TransitionTime = 0.12f;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        oldTimeScale = Time.timeScale;
        oldCursorVisible = Cursor.visible;
        oldCursorLock = Cursor.lockState;
        Time.timeScale = 1f;
        Make("Score state").AddComponent<KHS_Script_ScoreManager>();
        ball = Make("Ball").transform;
        ball.position = new Vector3(0f, 0f, 6f);
        var ballController = ball.gameObject.AddComponent<YJ_Script_BallController>();

        // Match Main_Scene_Game: controller AND manager on CameraHolder;
        // the actual camera is a child with a nonzero local offset/rotation.
        rig = Make("CameraHolder").transform;
        rig.gameObject.SetActive(false);
        main = MakeCamera("Main Camera", new Vector3(0.14f, 4f, -6f));
        var sub = MakeCamera("Sub Camera", new Vector3(20f, 4f, -6f));
        monitor = MakeCamera("Monitor Camera", new Vector3(0f, 3f, 8f));
        var roulette = MakeCamera("RouletteCamera", new Vector3(20f, 5f, 8f));
        mainLocalPosition = main.localPosition;
        mainLocalRotation = main.localRotation;
        monitor.gameObject.SetActive(false);

        follow = rig.gameObject.AddComponent<KHS_Script_CameraController>();
        follow.ball = ball;
        follow.cam = main.GetComponent<Camera>();
        follow.camAxesOffset = new Vector3(0f, 1.5f, -1.8f);
        follow.minWorldZ = -0.39f;
        // This fixture deliberately travels beyond the real board (Z 7.3).
        // Separate escape tests below exercise the shipping Z 6 rig limit.
        SetOptionalField(follow, "maxWorldZ", 20f);
        SetOptionalField(follow, "maxLocalZ", 20f);
        follow.positionSmoothTimeZ = 0.03f;
        follow.zoomInTime = 0f;
        follow.zoomOutTime = 0.02f;
        manager = rig.gameObject.AddComponent<KHS_Script_CameraManager>();
        manager.cameraGos = new[] { main.gameObject, sub.gameObject, monitor.gameObject, roulette.gameObject };
        SetField(manager, "moveDuration", TransitionTime);
        // Intentionally leave cameraController unassigned, matching the stale
        // cameraFollow override saved in the scene before this fix.
        rig.gameObject.SetActive(true);

        var ui = Make("Choice UI");
        ui.SetActive(false);
        roller = ui.AddComponent<CameraChoicesTestRoller>();
        var panel = Make("Choice panel", typeof(RectTransform));
        content = new GameObject("Cards", typeof(RectTransform)).transform;
        content.SetParent(panel.transform, false);
        skip = new GameObject("Skip", typeof(RectTransform), typeof(Button)).GetComponent<Button>();
        skip.transform.SetParent(panel.transform, false);
        // The scene's persistent Skip -> MonitorOff runs before runtime Hide.
        skip.onClick.AddListener(manager.MonitorOff);
        var template = Make("Card template", typeof(RectTransform), typeof(Button));
        template.SetActive(false);
        var card = template.AddComponent<CJS_Script_ChoiceCard>();
        SetField(card, "btn", template.GetComponent<Button>());
        template.SetActive(true);
        choices = ui.AddComponent<CJS_Script_ChoiceUIController>();
        SetField(choices, "rollerBehaviour", roller);
        SetField(choices, "panelRoot", panel);
        SetField(choices, "content", content);
        SetField(choices, "cardPrefab", card);
        SetField(choices, "ballCon", ballController);
        SetField(choices, "btnSkip", skip);
        SetField(choices, "camManager", manager);
        // Existing camera/round tests begin during gameplay, after the starter.
        // Startup tests explicitly clear this guard before sending their events.
        SetField(choices, "starterQueued", true);
        ui.SetActive(true);
        yield return new WaitForSecondsRealtime(0.2f);
        KHS_Script_PlungerController.RaiseLaunched();
    }

    [TearDown]
    public void TearDown()
    {
        BallARetroDemoRun.TestCurrent = null;
        for (int i = objects.Count - 1; i >= 0; --i)
            if (objects[i]) Object.DestroyImmediate(objects[i]);
        objects.Clear();
        Time.timeScale = oldTimeScale;
        Cursor.lockState = oldCursorLock;
        Cursor.visible = oldCursorVisible;
    }

    [UnityTest]
    public IEnumerator PickingWhileTravellingUpstairsPreservesCameraOffset()
    {
        yield return TravelToUpperRail();
        yield return OpenChoices();
        content.GetComponentInChildren<Button>().onClick.Invoke();
        Assert.That(roller.Picks, Is.EqualTo(1));
        yield return FinishReturnWhileBallMoves();
    }

    [UnityTest]
    public IEnumerator FullGameMultiplePicksKeepMonitorOpenAndIgnoreStaleCardDoubleClick()
    {
        ball.GetComponent<YJ_Script_BallController>().Credits = 3;
        yield return OpenChoices();
        var first = content.GetComponentInChildren<Button>();
        first.onClick.Invoke();
        first.onClick.Invoke(); // Destroy is deferred; this is a stale card.
        Assert.That(roller.Picks, Is.EqualTo(1));
        Assert.That(Time.timeScale, Is.Zero);
        AssertOnlyCamera(2);
        yield return null;
        content.GetComponentInChildren<Button>().onClick.Invoke();
        Assert.That(roller.Picks, Is.EqualTo(2));
        Assert.That(Time.timeScale, Is.Zero);
        AssertOnlyCamera(2);
        yield return null;
        var last = content.GetComponentInChildren<Button>();
        last.onClick.Invoke();
        last.onClick.Invoke();
        Assert.That(roller.Picks, Is.EqualTo(3));
        yield return FinishReturnWhileBallMoves();
        AssertOnlyCamera(0);
        AssertGameplayCursor();
    }

    [UnityTest]
    public IEnumerator SkippingWhileTravellingUpstairsPreservesCameraOffset()
    {
        yield return TravelToUpperRail();
        yield return OpenChoices();
        skip.onClick.Invoke();
        Assert.That(roller.Picks, Is.Zero);
        yield return FinishReturnWhileBallMoves();
    }

    [UnityTest]
    public IEnumerator ExplicitControllerReferenceKeepsRigAndChildPosesSeparate()
    {
        SetField(manager, "cameraController", follow);
        yield return TravelToUpperRail();
        yield return OpenChoices();
        skip.onClick.Invoke();
        yield return FinishReturnWhileBallMoves();
    }

    [UnityTest]
    public IEnumerator RepeatedChoicesNeverAccumulateCameraOffset()
    {
        for (int i = 0; i < 3; ++i)
        {
            KHS_Script_ScoreManager.Instance.Round = i + 1;
            ball.position += Vector3.forward * 3f;
            yield return new WaitForSecondsRealtime(0.15f);
            yield return OpenChoices();
            skip.onClick.Invoke();
            yield return FinishReturnWhileBallMoves();
        }
    }

    [UnityTest]
    public IEnumerator CompletedChoiceScreenCannotMoveCameraOrPauseAgain()
    {
        yield return OpenChoices();
        content.GetComponentInChildren<Button>().onClick.Invoke();
        yield return FinishReturnWhileBallMoves();
        Assert.That(choices.CanOpenFullScreen, Is.False);
        manager.MonitorOnButton();
        choices.ShowChoices();
        yield return new WaitForSecondsRealtime(.25f);
        AssertOnlyCamera(0);
        Assert.That(Time.timeScale, Is.EqualTo(1f));
        AssertGameplayCursor();
        Assert.That(roller.Picks, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator ChoicesDoNotReplaceBallOutDefaultPose()
    {
        SetField(manager, "cameraController", follow);
        KHS_Script_BallOutController.RaiseBallOut();
        yield return new WaitForSecondsRealtime(0.08f);
        Vector3 originalDefault = rig.position;
        follow.StartFollow();
        yield return TravelToUpperRail();
        yield return OpenChoices();
        skip.onClick.Invoke();
        yield return new WaitForSecondsRealtime(0.2f);
        KHS_Script_BallOutController.RaiseBallOut();
        yield return new WaitForSecondsRealtime(0.08f);
        AssertPosition(rig.position, originalDefault, "Ball-out must retain the original gameplay baseline.");
        AssertMainLocalPose();
    }

    [UnityTest]
    public IEnumerator IdleCameraStaysIdleAfterMonitorCloses()
    {
        SetField(manager, "cameraController", follow);
        KHS_Script_BallOutController.RaiseBallOut();
        yield return new WaitForSecondsRealtime(0.08f);
        Vector3 idlePosition = rig.position;
        yield return OpenChoices();
        ball.position += Vector3.forward * 10f;
        skip.onClick.Invoke();
        yield return new WaitForSecondsRealtime(0.25f);
        AssertPosition(rig.position, idlePosition, "Closing a monitor must not start previously idle tracking.");
    }

    [UnityTest]
    public IEnumerator IntroCanReturnWhileGameTimeIsPaused()
    {
        Time.timeScale = 0f;
        manager.MonitorOn();
        yield return new WaitForSecondsRealtime(0.2f);
        manager.MonitorOffAfterDialogue("Intro");
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(main.gameObject.activeInHierarchy, Is.True);
        Assert.That(monitor.gameObject.activeInHierarchy, Is.False);
        AssertMainLocalPose();
    }

    [UnityTest]
    public IEnumerator RepeatedOpenAndCloseCallbacksDoNotOverwriteReturnPose()
    {
        yield return TravelToUpperRail();
        yield return OpenChoices();
        manager.MonitorOn();
        skip.onClick.Invoke();
        manager.MonitorOff();
        yield return FinishReturnWhileBallMoves();
        manager.MonitorOff(); // Late callback after the transition is already finished.
        yield return new WaitForSecondsRealtime(0.2f);
        AssertMainLocalPose();
    }

    [UnityTest]
    public IEnumerator EscapedBallCannotPullRigOutsideCalibratedBounds()
    {
        SetOptionalField(follow, "maxWorldZ", 6f);
        SetOptionalField(follow, "maxLocalZ", 6f);
        follow.minLocalZ = -0.39f;
        foreach (var mode in new[] { KHS_Script_CameraController.ZAxisMode.WorldZ, KHS_Script_CameraController.ZAxisMode.LocalZ })
        {
            follow.zMode = mode;
            foreach (float z in new[] { 1000f, -1000f })
            {
                ball.position = new Vector3(20, 100, z);
                follow.StartFollow();
                for (int frame = 0; frame < 8; frame++)
                {
                    Assert.That(rig.position.z, Is.InRange(-0.3901f, 6.0001f), "Both launch snap and continuous follow must obey bounds.");
                    yield return null;
                }
                Assert.That(rig.position.x, Is.Zero.Within(0.001f));
                Assert.That(rig.position.y, Is.Zero.Within(0.001f));
                AssertMainLocalPose();
            }
        }
    }

    [TestCase(1, 1)]
    [TestCase(1, 2)]
    [TestCase(3, 1)]
    [TestCase(3, 2)]
    public void BonusRoundBannerPreservesItsCameraAndRejectsStalePortalCallbacks(int cameraIndex, int clearedRound)
    {
        KHS_Script_ScoreManager.Instance.Round = clearedRound;
        var banner = Make("Round banner").AddComponent<KHS_Script_UIImgFunc>();
        manager.SubCamOn(cameraIndex);
        AssertOnlyCamera(cameraIndex);
        KHS_Script_ScoreManager.RaiseRoundClear();
        AssertOnlyCamera(cameraIndex);
        Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { clearedRound }));
        Assert.That(banner.RequestedCameras, Is.EqualTo(new[] { manager.cameraGos[cameraIndex].GetComponent<Camera>() }),
            "The banner must render through the active bonus camera, preserving its authored material compositing.");
        manager.SubCamOn(cameraIndex == 1 ? 3 : 1);
        AssertOnlyCamera(cameraIndex);
        KHS_Script_UIImgFunc.RaiseRoundUI(false);
        manager.SubCamOn(cameraIndex == 1 ? 3 : 1); // Banner-to-choices gap.
        AssertOnlyCamera(cameraIndex);
        Assert.That(KHS_Script_CameraManager.IsRoundCameraReady, Is.True);
    }

    [TestCase(1)]
    [TestCase(3)]
    public void BonusChoiceTransitionStartsAtTheVisibleCamera(int cameraIndex)
    {
        manager.SubCamOn(cameraIndex);
        Vector3 visiblePosition = manager.cameraGos[cameraIndex].transform.position;
        Quaternion visibleRotation = manager.cameraGos[cameraIndex].transform.rotation;
        // Keep the first interpolation step negligible while observing the
        // actual source pose chosen by the production transition coroutine.
        SetField(manager, "moveDuration", 100f);
        manager.MonitorOn();
        AssertPosition(monitor.position, visiblePosition, "The monitor must start at the visible bonus map, not the hidden main board.");
        Assert.That(Quaternion.Angle(monitor.rotation, visibleRotation), Is.LessThan(0.01f));
        AssertMainLocalPose();
    }

    [UnityTest]
    public IEnumerator PlincoRoundChoiceReturnsToItsBonusCamera() => BonusRoundChoiceReturnsToItsCamera(1, false);

    [UnityTest]
    public IEnumerator RouletteWithoutSettlementChoiceReturnsToItsBonusCamera() => BonusRoundChoiceReturnsToItsCamera(3, false);

    [UnityTest]
    public IEnumerator PlincoRoundSkipReturnsToItsBonusCamera() => BonusRoundChoiceReturnsToItsCamera(1, true);

    [UnityTest]
    public IEnumerator RouletteWithoutSettlementSkipReturnsToItsBonusCamera() => BonusRoundChoiceReturnsToItsCamera(3, true);

    [UnityTest]
    public IEnumerator SettledRouletteRoundPickReturnsDirectlyToMain() => SettledRouletteRoundReturnsToMain(false);

    [UnityTest]
    public IEnumerator SettledRouletteRoundSkipReturnsDirectlyToMain() => SettledRouletteRoundReturnsToMain(true);

    private IEnumerator SettledRouletteRoundReturnsToMain(bool skipChoice)
    {
        var wheel = Make("Settled roulette").AddComponent<YJ_Script_RoulettePhysicsController>();
        wheel.CompleteResult = true;
        Vector3 exitPosition = new Vector3(2.37f, .25f, 3.66f);
        wheel.OnComplete = () => {
            Assert.That(Time.timeScale, Is.Zero, "The ball must return while the choice still owns the physics pause.");
            AssertOnlyCamera(2);
            ball.position = exitPosition;
        };
        manager.SubCamOn(3);
        KHS_Script_ScoreManager.RaiseRoundClear();
        KHS_Script_UIImgFunc.RaiseRoundUI(false);
        SetField(manager, "moveDuration", .5f);
        yield return OpenChoices();
        Assert.That(wheel.Calls, Is.Zero, "Do not remove the roulette ball during its banner or before the player finishes choosing.");
        if (skipChoice) skip.onClick.Invoke();
        else content.GetComponentInChildren<Button>().onClick.Invoke();
        manager.MonitorOff();
        manager.SubCamOn(3);
        Assert.That(wheel.Calls, Is.EqualTo(1), "Duplicate close callbacks may not return or settle the ball twice.");
        AssertPosition(ball.position, exitPosition, "The completed roulette hands its ball back before camera movement starts.");
        Assert.That(Time.timeScale, Is.Zero);

        float deadline = Time.realtimeSinceStartup + 2f;
        while (Time.timeScale == 0f && Time.realtimeSinceStartup < deadline)
        {
            Assert.That(manager.cameraGos[3].activeInHierarchy, Is.False,
                "No return frame may display the completed roulette again.");
            AssertOnlyCamera(2);
            AssertPosition(ball.position, exitPosition, "The transferred ball stays paused until the main board is visible.");
            yield return null;
        }
        Assert.That(Time.timeScale, Is.EqualTo(1f));
        AssertOnlyCamera(0);
        AssertMainLocalPose();
        Assert.That(roller.Picks, Is.EqualTo(skipChoice ? 0 : 1));
        AssertGameplayCursor();
        manager.MonitorOff();
        Assert.That(wheel.Calls, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator FailedRouletteTransferKeepsItsVisibleBallAndCamera()
    {
        var wheel = Make("Unsettled roulette").AddComponent<YJ_Script_RoulettePhysicsController>();
        wheel.CompleteResult = false;
        Vector3 ballPosition = ball.position;
        manager.SubCamOn(3);
        KHS_Script_ScoreManager.RaiseRoundClear();
        KHS_Script_UIImgFunc.RaiseRoundUI(false);
        yield return OpenChoices();
        skip.onClick.Invoke();
        yield return new WaitForSecondsRealtime(.25f);
        Assert.That(wheel.Calls, Is.EqualTo(1));
        AssertOnlyCamera(3);
        AssertPosition(ball.position, ballPosition, "Failed transfer cannot hide a ball still owned by the roulette.");
        Assert.That(Time.timeScale, Is.EqualTo(1f));
    }

    [UnityTest]
    public IEnumerator OrdinaryRouletteChoiceDoesNotConsumeASettledRoundReturn()
    {
        var wheel = Make("Other roulette result").AddComponent<YJ_Script_RoulettePhysicsController>();
        wheel.CompleteResult = true;
        manager.SubCamOn(3);
        yield return OpenChoices();
        skip.onClick.Invoke();
        yield return new WaitForSecondsRealtime(.25f);
        Assert.That(wheel.Calls, Is.Zero, "The shortcut belongs only to a completed round's choice flow.");
        AssertOnlyCamera(3);
    }

    [UnityTest]
    public IEnumerator RetryResetDuringRouletteChoiceDoesNotCompleteOutgoingTransfer()
    {
        var wheel = Make("Settled outgoing roulette").AddComponent<YJ_Script_RoulettePhysicsController>();
        wheel.CompleteResult = true;
        manager.SubCamOn(3);
        KHS_Script_ScoreManager.RaiseRoundClear();
        KHS_Script_UIImgFunc.RaiseRoundUI(false);
        yield return OpenChoices();
        Vector3 position = ball.position;
        KHS_Script_ResetController.RaiseReset();
        manager.MonitorOff();
        skip.onClick.Invoke();
        yield return new WaitForSecondsRealtime(.25f);
        Assert.That(wheel.Calls, Is.Zero, "An outgoing scene must not transfer its roulette ball after retry has cancelled the flow.");
        AssertPosition(ball.position, position, "Late close callbacks cannot move the cancelled run's ball.");
        Assert.That(Time.timeScale, Is.Zero);
    }

    private IEnumerator BonusRoundChoiceReturnsToItsCamera(int cameraIndex, bool skipChoice)
    {
        var unrelatedWheel = cameraIndex == 1
            ? Make("Other roulette result").AddComponent<YJ_Script_RoulettePhysicsController>() : null;
        if (unrelatedWheel != null) unrelatedWheel.CompleteResult = true;
        manager.SubCamOn(cameraIndex);
        Vector3 bonusLocalPosition = manager.cameraGos[cameraIndex].transform.localPosition;
        Quaternion bonusLocalRotation = manager.cameraGos[cameraIndex].transform.localRotation;
        Vector3 ballPosition = ball.position;
        // Deliberately continue past the banner here: separate tests catch a
        // forced main-camera banner, while these catch an independent hardcoded
        // main-camera return after the monitor closes.
        KHS_Script_ScoreManager.RaiseRoundClear();
        KHS_Script_UIImgFunc.RaiseRoundUI(false);
        // A current-view implementation preserves this camera naturally. The
        // fixture also restores it explicitly so the old return bug is tested
        // even though HEAD's banner already switched to the wrong camera.
        for (int i = 0; i < manager.cameraGos.Length; i++)
            manager.cameraGos[i].SetActive(i == cameraIndex);
        yield return OpenChoices();
        AssertOnlyCamera(2);
        manager.SubCamOn(cameraIndex == 1 ? 3 : 1);
        manager.MainCamOn();
        AssertOnlyCamera(2);
        if (skipChoice) skip.onClick.Invoke();
        else content.GetComponentInChildren<Button>().onClick.Invoke();
        yield return new WaitForSecondsRealtime(0.25f);
        AssertOnlyCamera(cameraIndex);
        AssertMainLocalPose();
        AssertPosition(manager.cameraGos[cameraIndex].transform.localPosition, bonusLocalPosition, "A choice must not move the bonus camera's authored pose.");
        Assert.That(Quaternion.Angle(manager.cameraGos[cameraIndex].transform.localRotation, bonusLocalRotation), Is.LessThan(0.01f));
        AssertPosition(ball.position, ballPosition, "Round presentation must not reset or teleport the bonus ball.");
        Assert.That(Time.timeScale, Is.EqualTo(1f));
        Assert.That(roller.Picks, Is.EqualTo(skipChoice ? 0 : 1));
        if (unrelatedWheel != null)
            Assert.That(unrelatedWheel.Calls, Is.Zero, "Plinko must retain its original bonus return even if another roulette has a result.");
        AssertGameplayCursor();
        // The normal bonus exit must be allowed again after the round/choice
        // flow has released its camera guard.
        manager.MainCamOn();
        AssertOnlyCamera(0);
    }

    [Test]
    public void MazeMonitorTransitionStartsAtItsSeparateEnabledCamera()
    {
        var maze = MakeMazeView();
        SetField(manager, "moveDuration", 100f);
        manager.MonitorOn();
        AssertPosition(monitor.position, maze.transform.position, "The 2F camera is outside cameraGos and must still supply the monitor's source view.");
        Assert.That(Quaternion.Angle(monitor.rotation, maze.transform.rotation), Is.LessThan(0.01f));
        Assert.That(maze.isActiveAndEnabled, Is.False, "The maze must not keep rendering over the monitor camera.");
    }

    [TestCase(1)]
    [TestCase(2)]
    public void MazeRoundBannerTargetsItsEnabledCameraOutsideTheManagedArray(int clearedRound)
    {
        var maze = MakeMazeView();
        var banner = Make("Round banner").AddComponent<KHS_Script_UIImgFunc>();
        KHS_Script_ScoreManager.Instance.Round = clearedRound;
        KHS_Script_ScoreManager.RaiseRoundClear();
        Assert.That(main.gameObject.activeInHierarchy, Is.True,
            "The real second-floor switcher leaves the main GameObject active while disabling its Camera.");
        Assert.That(main.GetComponent<Camera>().isActiveAndEnabled, Is.False);
        Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { clearedRound }));
        Assert.That(banner.RequestedCameras, Is.EqualTo(new[] { maze }),
            "The separate enabled 2F camera must receive the banner, rather than the inactive main camera.");
    }

    [Test]
    public void MainRoundBannerIgnoresTheDisabledSecondFloorCamera()
    {
        var maze = MakeMazeView();
        rig.GetComponent<CJS_Script_CameraSwitcher>().ToMain();
        var banner = Make("Round banner").AddComponent<KHS_Script_UIImgFunc>();
        KHS_Script_ScoreManager.RaiseRoundClear();
        Assert.That(maze.gameObject.activeInHierarchy, Is.True);
        Assert.That(maze.isActiveAndEnabled, Is.False);
        Assert.That(banner.RequestedCameras, Is.EqualTo(new[] { main.GetComponent<Camera>() }));
    }

    [UnityTest]
    public IEnumerator MazeRoundChoiceRestoresTheSeparateTopDownCamera()
    {
        var unrelatedWheel = Make("Other roulette result").AddComponent<YJ_Script_RoulettePhysicsController>();
        unrelatedWheel.CompleteResult = true;
        var maze = MakeMazeView();
        Vector3 mazePosition = maze.transform.position;
        Quaternion mazeRotation = maze.transform.rotation;
        KHS_Script_ScoreManager.RaiseRoundClear();
        Assert.That(maze.isActiveAndEnabled, Is.True);
        Assert.That(main.GetComponent<Camera>().isActiveAndEnabled, Is.False);
        KHS_Script_UIImgFunc.RaiseRoundUI(false);
        yield return OpenChoices();
        Assert.That(maze.isActiveAndEnabled, Is.False, "The separate enabled-only camera must be hidden while selecting a card.");
        AssertOnlyCamera(2);
        content.GetComponentInChildren<Button>().onClick.Invoke();
        yield return new WaitForSecondsRealtime(0.25f);
        Assert.That(maze.isActiveAndEnabled, Is.True, "The round choice must restore the same 2F gameplay view.");
        Assert.That(main.GetComponent<Camera>().isActiveAndEnabled, Is.False);
        Assert.That(monitor.GetComponent<Camera>().isActiveAndEnabled, Is.False);
        Assert.That(unrelatedWheel.Calls, Is.Zero, "The separate upper-floor view must not consume the roulette shortcut.");
        AssertPosition(maze.transform.position, mazePosition, "Round choices must preserve the 2F camera position.");
        Assert.That(Quaternion.Angle(maze.transform.rotation, mazeRotation), Is.LessThan(0.01f));
        AssertMainLocalPose();
        Object.FindAnyObjectByType<CJS_Script_CameraSwitcher>().ToMain();
        Assert.That(maze.isActiveAndEnabled, Is.False);
        Assert.That(main.GetComponent<Camera>().isActiveAndEnabled, Is.True,
            "The normal maze exit must still restore the main camera after a choice.");
    }

    [UnityTest]
    public IEnumerator PlincoReturnWaitRemainsPausedUntilItsCameraIsVisible() => BonusActionWaitsForCameraReturn(1);

    [UnityTest]
    public IEnumerator RouletteReleaseWaitRemainsPausedUntilItsCameraIsVisible() => BonusActionWaitsForCameraReturn(3);

    private IEnumerator BonusActionWaitsForCameraReturn(int cameraIndex)
    {
        manager.SubCamOn(cameraIndex);
        SetField(manager, "moveDuration", 0.5f);
        yield return OpenChoices();
        bool bonusActionRan = false;
        manager.StartCoroutine(CompleteScaledBonusAction(() => bonusActionRan = true));
        skip.onClick.Invoke();
        Assert.That(Time.timeScale, Is.Zero, "Closing a choice must keep bonus physics paused during the camera's return.");
        yield return new WaitForSecondsRealtime(0.2f);
        AssertOnlyCamera(2);
        Assert.That(bonusActionRan, Is.False, "A pending portal/roulette wait must not finish while the bonus map is hidden.");
        yield return new WaitForSecondsRealtime(0.45f);
        AssertOnlyCamera(cameraIndex);
        Assert.That(Time.timeScale, Is.EqualTo(1f));
        Assert.That(bonusActionRan, Is.True, "The interrupted bonus sequence must continue after camera restoration.");
    }

    private static IEnumerator CompleteScaledBonusAction(System.Action complete)
    {
        yield return new WaitForSeconds(0.04f);
        complete();
    }

    private Camera MakeMazeView()
    {
        var maze = Make("2FCamera", typeof(Camera)).GetComponent<Camera>();
        maze.transform.SetPositionAndRotation(new Vector3(3f, 12f, 7f), Quaternion.Euler(90f, 0f, 0f));
        maze.orthographic = true;
        maze.orthographicSize = 5f;
        // In Main_Scene_Game the switcher shares CameraHolder with the manager,
        // while the maze camera is a separate root outside cameraGos.
        var switcher = rig.gameObject.AddComponent<CJS_Script_CameraSwitcher>();
        switcher.mainCam = main.GetComponent<Camera>();
        switcher.mazeCam = maze;
        switcher.ToMaze();
        Assert.That(maze.isActiveAndEnabled, Is.True);
        Assert.That(main.GetComponent<Camera>().isActiveAndEnabled, Is.False);
        return maze;
    }

    [UnityTest]
    public IEnumerator BallOutDuringMonitorRestoresDefaultPoseAndFovWhilePaused()
    {
        yield return TravelToUpperRail();
        yield return OpenChoices();
        KHS_Script_BallOutController.RaiseBallOut();
        manager.MonitorOff();
        yield return new WaitForSecondsRealtime(0.3f);
        Assert.That(Time.timeScale, Is.Zero);
        AssertPosition(rig.position, Vector3.zero, "A queued ball-out reset must survive main-camera reactivation.");
        Assert.That(main.GetComponent<Camera>().fieldOfView, Is.EqualTo(60f).Within(0.01f));
        AssertMainLocalPose();
    }

    [UnityTest]
    public IEnumerator RouletteReturnDoesNotReplaceDefaultOrWriteRouletteFov()
    {
        yield return TravelToUpperRail();
        var roulette = manager.cameraGos[3].GetComponent<Camera>();
        roulette.fieldOfView = 33f;
        manager.SubCamOn(3);
        ball.position += Vector3.forward * 200;
        yield return null;
        manager.MainCamOn();
        Time.timeScale = 0;
        KHS_Script_BallOutController.RaiseBallOut();
        yield return new WaitForSecondsRealtime(0.1f);
        AssertPosition(rig.position, Vector3.zero, "Roulette must not rebase the gameplay rig.");
        Assert.That(main.GetComponent<Camera>().fieldOfView, Is.EqualTo(60f).Within(0.01f));
        Assert.That(roulette.fieldOfView, Is.EqualTo(33f).Within(0.01f));
        AssertMainLocalPose();
    }

    [UnityTest]
    public IEnumerator TutorialFocusHoldsRigAndRestoresLocalCameraBeforeFollowing()
    {
        KHS_Script_BallOutController.RaiseBallOut();
        yield return new WaitForSecondsRealtime(0.08f);
        var focus = MakeFocus();
        roller.enabled = false;
        focus.disableWhileFocusing = new MonoBehaviour[] { roller };
        focus.CaptureOriginal();
        var marker = Make("Focus Marker").transform;
        marker.position = new Vector3(2, 6, 3);
        marker.rotation = Quaternion.Euler(70, 10, 0);
        focus.FocusTo(marker);
        KHS_Script_PlungerController.RaiseLaunched();
        ball.position = new Vector3(0, 2, 16);
        yield return new WaitForSecondsRealtime(0.12f);
        AssertPosition(rig.position, Vector3.zero, "The parent rig must not follow underneath a child focus tween.");
        focus.Restore();
        focus.ReEnableDisabled();
        yield return null;
        AssertPosition(rig.position, Vector3.zero, "Tracking resumes only after the child restore tween completes.");
        yield return new WaitForSecondsRealtime(0.25f);
        AssertMainLocalPose();
        Assert.That(rig.position.z, Is.GreaterThan(10f), "A launch received during focus must resume tracking.");
        Assert.That(roller.enabled, Is.False, "Focus may not enable a component that was already disabled.");
    }

    [UnityTest]
    public IEnumerator TutorialFailureDuringFocusRestoresRigChildAndFovAtTimeScaleZero()
    {
        KHS_Script_BallOutController.RaiseBallOut();
        yield return new WaitForSecondsRealtime(0.08f);
        var focus = MakeFocus();
        focus.CaptureOriginal();
        focus.Restore();
        focus.ReEnableDisabled();
        yield return new WaitForSecondsRealtime(0.12f);
        follow.StartFollow();
        yield return TravelToUpperRail();
        var marker = Make("Retry Focus Marker").transform;
        marker.position = new Vector3(-3, 5, 8);
        focus.FocusTo(marker);
        yield return null;
        Time.timeScale = 0;
        // Reflection keeps the same regression fixture compilable against HEAD.
        var restore = typeof(CJS_TutorialCameraFocus).GetMethod("RestoreGameplayView");
        Assert.That(restore, Is.Not.Null, "Tutorial result handling needs an explicit gameplay-view restore.");
        restore.Invoke(focus, null);
        yield return new WaitForSecondsRealtime(0.3f);
        AssertPosition(rig.position, Vector3.zero, "Tutorial retry must restore the rig even without generic GameOver.");
        AssertMainLocalPose();
        Assert.That(main.GetComponent<Camera>().fieldOfView, Is.EqualTo(60f).Within(0.01f));
        Assert.That(Time.timeScale, Is.Zero);
    }

    [UnityTest]
    public IEnumerator StackedShakeStaysWithinConfiguredAmplitudeAndDoesNotPolluteMonitorPose()
    {
        var shaker = main.gameObject.AddComponent<CJS_Script_CameraShaker>();
        shaker.maxAmplitude = 0.04f;
        shaker.useUnscaledTime = true;
        shaker.falloff = AnimationCurve.Constant(0, 1, 1);
        for (int i = 0; i < 100; i++) shaker.Shake(0.04f, 1f);
        for (int frame = 0; frame < 15; frame++)
        {
            yield return null;
            Vector3 offset = main.localPosition - mainLocalPosition;
            Assert.That(Mathf.Abs(offset.x), Is.LessThanOrEqualTo(0.0401f));
            Assert.That(Mathf.Abs(offset.y), Is.LessThanOrEqualTo(0.0401f));
        }
        yield return OpenChoices();
        skip.onClick.Invoke();
        yield return new WaitForSecondsRealtime(0.25f);
        AssertMainLocalPose();
    }

    [UnityTest]
    public IEnumerator RepeatedChoiceHideAfterGameOverPreservesEndingInputAndPause()
    {
        yield return OpenChoices();
        KHS_Script_ScoreManager.RaiseGameOver();
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        Time.timeScale = 0;
        choices.Hide();
        choices.Hide();
        choices.ShowChoices();
        manager.MonitorOff();
        yield return new WaitForSecondsRealtime(0.3f);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(Cursor.visible, Is.True);
        Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
        Assert.That(content.childCount, Is.Zero, "Ending callbacks must not recreate choice cards.");
        Assert.That(skip.gameObject.activeInHierarchy, Is.False);
        Assert.That(typeof(CJS_Script_ChoiceUIController).GetField("isOpen", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(choices), Is.False);
        Assert.That(roller.Picks, Is.Zero);
    }

    [UnityTest]
    public IEnumerator RoundBannerOpeningDoesNotUnpauseAnExistingModal()
    {
        Time.timeScale = 0;
        KHS_Script_UIImgFunc.RaiseRoundUI(true);
        yield return null;
        Assert.That(Time.timeScale, Is.Zero, "Only the banner completion may resume gameplay.");
    }

    [UnityTest]
    public IEnumerator IntroCameraReturnRequestsTheFirstRoundBanner()
    {
        var banner = Make("Round banner").AddComponent<KHS_Script_UIImgFunc>();
        manager.MonitorOn();
        yield return new WaitForSecondsRealtime(0.2f);
        manager.MonitorOffAfterDialogue("Intro");
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }),
            "The intro must request the first zero-based banner exactly once.");
        Assert.That(banner.RequestedCameras, Is.EqualTo(new[] { main.GetComponent<Camera>() }),
            "The first banner must target the restored main camera, not the outgoing monitor.");
    }

    [UnityTest]
    public IEnumerator RetryShowsRoundOneBeforeStarterOnEveryObservedFrame()
    {
        var banner = MakeStartupBanner();
        Time.timeScale = 0f; // The scene loader hands the new scene a paused run.
        PSH.PSH_Script_GameSceneDirector.RaiseRetry();
        yield return WaitForFirstBanner(banner);
        for (int frame = 0; frame < 8; frame++)
        {
            Assert.That(banner.IsVisible, Is.True);
            Assert.That(IsChoiceOpen, Is.False, "The starter must not cover or precede the round-one banner.");
            Assert.That(Time.timeScale, Is.Zero);
            yield return null;
        }
        banner.Complete();
        yield return WaitForStarterWhilePaused();
        Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }));
    }

    [UnityTest]
    public IEnumerator RetryHoldsPhysicsThroughBannerChoiceAndCameraReturn()
    {
        var banner = MakeStartupBanner();
        int resumes = 0;
        System.Action countResume = () => resumes++;
        PSH_Script_GameplayInput.Resumed += countResume;
        try
        {
            Time.timeScale = 0f;
            PSH.PSH_Script_GameSceneDirector.RaiseRetry();
            yield return WaitForFirstBanner(banner);
            banner.Complete();
            Assert.That(Time.timeScale, Is.Zero, "Banner completion must not create an unpaused frame before the starter.");
            Assert.That(resumes, Is.Zero, "Even a same-frame Resume/repause can unlock input observers.");
            yield return WaitForStarterWhilePaused();
            for (int frame = 0; frame < 8; frame++)
            {
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(resumes, Is.Zero);
                yield return null;
            }
            SetField(manager, "moveDuration", .3f);
            content.GetComponentInChildren<Button>().onClick.Invoke();
            Assert.That(roller.Picks, Is.EqualTo(1));
            Assert.That(Time.timeScale, Is.Zero, "Picking the starter cannot resume an offscreen ball.");
            float deadline = Time.realtimeSinceStartup + 2f;
            while (monitor.gameObject.activeInHierarchy && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(Time.timeScale, Is.Zero, "Every monitor return frame must remain paused.");
                Assert.That(resumes, Is.Zero);
                yield return null;
            }
            AssertOnlyCamera(0);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(resumes, Is.EqualTo(1));
            Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }), "Picking the starter must not replay round one.");
            Assert.That(IsChoiceOpen, Is.False);
        }
        finally { PSH_Script_GameplayInput.Resumed -= countResume; }
    }

    [UnityTest]
    public IEnumerator RetrySignalsCannotDuplicateBannerOrStarter()
    {
        var banner = MakeStartupBanner();
        Time.timeScale = 0f;
        PSH.PSH_Script_GameSceneDirector.RaiseRetry();
        yield return WaitForFirstBanner(banner);
        for (int signal = 0; signal < 7; signal++)
        {
            PSH.PSH_Script_GameSceneDirector.RaiseRetry();
            yield return null;
            Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }));
            Assert.That(IsChoiceOpen, Is.False);
        }
        banner.Complete();
        yield return WaitForStarterWhilePaused();
        for (int signal = 0; signal < 7; signal++)
        {
            PSH.PSH_Script_GameSceneDirector.RaiseRetry();
            yield return null;
            Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }));
            Assert.That(IsChoiceOpen, Is.True);
        }
        content.GetComponentInChildren<Button>().onClick.Invoke();
        yield return new WaitForSecondsRealtime(.25f);
        PSH.PSH_Script_GameSceneDirector.RaiseRetry();
        yield return new WaitForSecondsRealtime(.25f);
        Assert.That(roller.Picks, Is.EqualTo(1));
        Assert.That(IsChoiceOpen, Is.False, "A stale retry signal must not reopen a completed starter.");
        Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }));
        Assert.That(Time.timeScale, Is.EqualTo(1f));
    }

    [UnityTest]
    public IEnumerator RetryReceivedBeforeCameraStartStillShowsBannerThenStarter()
    {
        var banner = MakeStartupBanner();
        GameObject[] views = manager.cameraGos;
        rig.gameObject.SetActive(false);
        Object.DestroyImmediate(manager);
        manager = rig.gameObject.AddComponent<KHS_Script_CameraManager>();
        manager.cameraGos = views;
        SetField(manager, "moveDuration", TransitionTime);
        SetField(choices, "camManager", manager);
        Time.timeScale = 0f;
        rig.gameObject.SetActive(true);
        // Awake/OnEnable have run, but Unity has not called this manager's Start.
        PSH.PSH_Script_GameSceneDirector.RaiseRetry();
        yield return WaitForFirstBanner(banner);
        banner.Complete();
        yield return WaitForStarterWhilePaused();
        Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }));
    }

    [UnityTest]
    public IEnumerator RetryAndInitialIntroUseTheSameBannerThenStarterOrder()
    {
        var banner = MakeStartupBanner();
        Time.timeScale = 0f;
        manager.MonitorOn();
        yield return new WaitForSecondsRealtime(.2f);
        manager.MonitorOffAfterDialogue("Intro");
        yield return WaitForFirstBanner(banner);
        banner.Complete();
        Assert.That(Time.timeScale, Is.Zero);
        yield return WaitForStarterWhilePaused();
        Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }));
    }

    [UnityTest]
    public IEnumerator RetryResetDuringMonitorReturnCannotResumeOutgoingScene()
    {
        yield return OpenChoices();
        SetField(manager, "moveDuration", .2f);
        int resumes = 0;
        System.Action countResume = () => resumes++;
        PSH_Script_GameplayInput.Resumed += countResume;
        try
        {
            content.GetComponentInChildren<Button>().onClick.Invoke();
            Assert.That(Time.timeScale, Is.Zero);
            KHS_Script_ResetController.RaiseReset();
            float deadline = Time.realtimeSinceStartup + .45f;
            while (Time.realtimeSinceStartup < deadline)
            {
                Assert.That(Time.timeScale, Is.Zero, "The outgoing camera must never resume the shared clock after retry.");
                Assert.That(resumes, Is.Zero, "A canceled camera return must not publish a stale Resume event.");
                Assert.That(IsChoiceOpen, Is.False);
                yield return null;
            }
        }
        finally { PSH_Script_GameplayInput.Resumed -= countResume; }
    }

    [UnityTest]
    public IEnumerator RetryResetDuringBannerCannotOpenAnOutgoingStarter()
    {
        var banner = MakeStartupBanner();
        // Drive the real banner event seam directly so this regression also
        // exposes HEAD's stale completion, independently of its missing retry entry.
        banner.StartRoundFunc(0);
        Assert.That(Time.timeScale, Is.Zero);
        KHS_Script_ResetController.RaiseReset();
        banner.Complete();
        Assert.That(Time.timeScale, Is.Zero, "An outgoing banner completion must not unlock the new run.");
        for (int frame = 0; frame < 12; frame++)
        {
            Assert.That(IsChoiceOpen, Is.False, "An outgoing banner cannot open its starter after retry.");
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }));
            yield return null;
        }
    }

    [UnityTest]
    public IEnumerator RetryResetDuringIntroReturnCannotStartAnOutgoingBanner()
    {
        var banner = MakeStartupBanner();
        Time.timeScale = 0f;
        manager.MonitorOn();
        yield return new WaitForSecondsRealtime(.2f);
        SetField(manager, "moveDuration", .2f);
        manager.MonitorOffAfterDialogue("Intro");
        KHS_Script_ResetController.RaiseReset();
        float deadline = Time.realtimeSinceStartup + .45f;
        while (Time.realtimeSinceStartup < deadline)
        {
            Assert.That(banner.RequestedRounds, Is.Empty, "A canceled intro return must not start a banner on the outgoing scene.");
            Assert.That(IsChoiceOpen, Is.False);
            Assert.That(Time.timeScale, Is.Zero);
            yield return null;
        }
    }

    private KHS_Script_UIImgFunc MakeStartupBanner()
    {
        SetField(choices, "starterQueued", false);
        if (BallARetroPlatform.IsDemoBuild)
            BallARetroDemoRun.TestCurrent = Make("Demo admission").AddComponent<BallARetroDemoRun>();
        var banner = Make("Round banner").AddComponent<KHS_Script_UIImgFunc>();
        banner.SimulateLifecycle = true;
        return banner;
    }

    private bool IsChoiceOpen => (bool)typeof(CJS_Script_ChoiceUIController)
        .GetField("isOpen", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(choices);

    private IEnumerator WaitForFirstBanner(KHS_Script_UIImgFunc banner)
    {
        float deadline = Time.realtimeSinceStartup + 2f;
        while (banner.RequestedRounds.Count == 0 && Time.realtimeSinceStartup < deadline)
        {
            Assert.That(IsChoiceOpen, Is.False, "No frame may open the starter before round one.");
            Assert.That(Time.timeScale, Is.Zero, "Startup must stay paused while waiting for the banner.");
            yield return null;
        }
        Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { 0 }), "Retry must request round one exactly once.");
        Assert.That(banner.RequestedCameras, Is.EqualTo(new[] { main.GetComponent<Camera>() }),
            "Retry and initial intro must bind round one to the enabled gameplay camera before displaying it.");
        Assert.That(banner.IsVisible, Is.True);
        Assert.That(IsChoiceOpen, Is.False);
    }

    private IEnumerator WaitForStarterWhilePaused()
    {
        float deadline = Time.realtimeSinceStartup + 2f;
        while (!IsChoiceOpen && Time.realtimeSinceStartup < deadline)
        {
            Assert.That(Time.timeScale, Is.Zero, "The banner-to-starter gap must not resume physics.");
            yield return null;
        }
        Assert.That(IsChoiceOpen, Is.True, "Round one must automatically open its first choice in every build.");
        Assert.That(Time.timeScale, Is.Zero);
        AssertOnlyCamera(2);
    }

    [TestCase(1, 1)]
    [TestCase(2, 2)]
    public void RoundClearRequestsTheUpcomingBannerBeforeScoreStateAdvances(int clearedRound, int expectedIndex)
    {
        var score = KHS_Script_ScoreManager.Instance;
        score.Round = clearedRound;
        var banner = Make("Round banner").AddComponent<KHS_Script_UIImgFunc>();
        // The production score manager raises Round_Clear BEFORE incrementing
        // the round; advancement waits for this banner/camera flow to finish.
        KHS_Script_ScoreManager.RaiseRoundClear();
        KHS_Script_UIImgFunc.RaiseRoundUI(false);
        Assert.That(score.RoundRespone(), Is.EqualTo(clearedRound));
        Assert.That(banner.RequestedRounds, Is.EqualTo(new[] { expectedIndex }),
            "Clearing round 1/2 must show the round 2/3 image, not repeat the completed round.");
        Assert.That(banner.RequestedCameras, Is.EqualTo(new[] { main.GetComponent<Camera>() }));
    }

    [UnityTest]
    public IEnumerator RoundHudStartingBeforeScoreInitializationRefreshesToOne()
    {
        var score = KHS_Script_ScoreManager.Instance;
        score.Round = 0;
        var label = MakeRoundHud();
        // Allow Unity's scheduled Start to finish while the score is still 0.
        // No later lifecycle callback may conceal a missing initialization event.
        yield return null;
        Assert.That(label.text, Is.EqualTo("0"), "The fixture must first render the uninitialized round.");
        // ScoreManager.Start initializes round 1 then emits OnScoreChanged.
        score.Round = 1;
        KHS_Script_ScoreManager.RaiseScoreChanged();
        Assert.That(label.text, Is.EqualTo("1"), "An earlier HUD Start must not leave round 0 on screen.");
    }

    [Test]
    public void RoundHudStartingAfterScoreInitializationShowsOne()
    {
        KHS_Script_ScoreManager.Instance.Round = 1;
        KHS_Script_ScoreManager.RaiseScoreChanged();
        Assert.That(MakeRoundHud().text, Is.EqualTo("1"));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void RoundHudShowsEachInitializedRound(int round)
    {
        var label = MakeRoundHud();
        KHS_Script_ScoreManager.Instance.Round = round;
        KHS_Script_ScoreManager.RaiseNextRoundInit();
        Assert.That(label.text, Is.EqualTo(round.ToString()));
    }

    [TestCase(2)]
    [TestCase(3)]
    public void RoundHudReenabledAfterTransitionRefreshesItsNumber(int round)
    {
        var label = MakeRoundHud();
        label.gameObject.SetActive(false);
        KHS_Script_ScoreManager.Instance.Round = round;
        KHS_Script_ScoreManager.RaiseNextRoundInit();
        label.gameObject.SetActive(true);
        Assert.That(label.text, Is.EqualTo(round.ToString()), "A hidden HUD can miss the round event but must refresh when shown.");
    }

    private TextMeshProUGUI MakeRoundHud()
    {
        var go = Make("Round number", typeof(RectTransform));
        go.SetActive(false);
        var label = go.AddComponent<TextMeshProUGUI>();
        var hud = go.AddComponent<KHS_Script_UIToRound>();
        SetField(hud, "tmp", label);
        go.SetActive(true);
        typeof(KHS_Script_UIToRound).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hud, null);
        return label;
    }

    private CJS_TutorialCameraFocus MakeFocus()
    {
        var focus = Make("Tutorial Focus").AddComponent<CJS_TutorialCameraFocus>();
        focus.cam = main.GetComponent<Camera>();
        focus.moveDuration = 0.06f;
        return focus;
    }

    [UnityTest]
    public IEnumerator InterruptedDefaultReturnResumesAfterMonitorAndTutorialFocus()
    {
        follow.zoomOutTime = 0.18f;
        yield return TravelToUpperRail();
        KHS_Script_BallOutController.RaiseBallOut();
        yield return null;
        manager.MonitorOn();
        yield return new WaitForSecondsRealtime(0.2f);
        manager.MonitorOff();
        yield return new WaitForSecondsRealtime(0.4f);
        AssertPosition(rig.position, Vector3.zero, "A monitor may temporarily interrupt, but not discard, an ongoing reset.");
        follow.StartFollow();
        yield return TravelToUpperRail();
        KHS_Script_BallOutController.RaiseBallOut();
        yield return null;
        var focus = MakeFocus();
        focus.CaptureOriginal();
        var marker = Make("Interrupted Return Focus").transform;
        marker.position = new Vector3(2, 6, 3);
        focus.FocusTo(marker);
        yield return new WaitForSecondsRealtime(0.12f);
        focus.Restore();
        focus.ReEnableDisabled();
        yield return new WaitForSecondsRealtime(0.4f);
        AssertPosition(rig.position, Vector3.zero, "Tutorial focus may not discard an ongoing reset.");
        AssertMainLocalPose();
        Assert.That(main.GetComponent<Camera>().fieldOfView, Is.EqualTo(60f).Within(0.01f));
    }
    private void AssertOnlyCamera(int active)
    {
        for (int i = 0; i < manager.cameraGos.Length; i++)
            Assert.That(manager.cameraGos[i].activeInHierarchy, Is.EqualTo(i == active), $"Camera {i}, expected active {active}");
    }
    private static void AssertGameplayCursor()
    {
        Assert.That(Cursor.visible, Is.False);
        // Batch Editor has no focused Game View and releases native pointer capture.
        if (Application.isFocused && !Application.isBatchMode)
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.Locked));
    }

    private IEnumerator TravelToUpperRail()
    {
        ball.position = new Vector3(0f, 2f, 16f);
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.That(rig.position.z, Is.GreaterThan(10f), "The fixture must reach the upper rail before opening choices.");
    }

    private IEnumerator OpenChoices()
    {
        choices.ShowChoices();
        manager.MonitorOnButton();
        yield return new WaitForSecondsRealtime(0.2f);
        AssertMainLocalPose();
        Assert.That(Cursor.visible, Is.True);
        Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
    }

    private IEnumerator FinishReturnWhileBallMoves()
    {
        Assert.That(Time.timeScale, Is.Zero, "Choice completion resumes physics only once the gameplay camera has returned.");
        float until = Time.realtimeSinceStartup + 0.22f;
        while (Time.realtimeSinceStartup < until)
        {
            ball.position += Vector3.forward * Time.deltaTime * 2f;
            AssertMainLocalPose(); // Also check during, not only after the return.
            yield return null;
        }
        yield return new WaitForSecondsRealtime(0.15f);
        AssertMainLocalPose();
        Assert.That(rig.position.z, Is.EqualTo(ball.position.z - 1.8f).Within(0.03f));
        Assert.That(main.gameObject.activeInHierarchy, Is.True);
        Assert.That(monitor.gameObject.activeInHierarchy, Is.False);
        AssertGameplayCursor();
    }

    private void AssertMainLocalPose()
    {
        AssertPosition(main.localPosition, mainLocalPosition, "Monitor transitions must preserve the gameplay camera's rig offset.");
        Assert.That(Quaternion.Angle(main.localRotation, mainLocalRotation), Is.LessThan(0.01f));
    }
    private static void AssertPosition(Vector3 actual, Vector3 expected, string message)
    {
        Assert.That(Vector3.Distance(actual, expected), Is.LessThan(0.002f), message + $" Actual: {actual}; expected: {expected}");
    }
    private GameObject Make(string name, params System.Type[] types)
    {
        var go = new GameObject(name, types);
        objects.Add(go);
        return go;
    }
    private Transform MakeCamera(string name, Vector3 position)
    {
        var go = new GameObject(name, typeof(Camera));
        go.transform.SetParent(rig, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(43.5f, 0f, 0f);
        return go.transform;
    }
    private static void SetField(object target, string name, object value)
    {
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }
    private static void SetOptionalField(object target, string name, object value)
    {
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public)?.SetValue(target, value);
    }
}
