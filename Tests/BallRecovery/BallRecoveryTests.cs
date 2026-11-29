using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class BallRecoveryTests
{
    readonly List<GameObject> objects = new();
    YJ_Script_BallRecoveryController recovery;
    YJ_Script_BallController ball;
    Rigidbody body;
    SphereCollider sphere;
    KHS_Script_PlungerController plunger;
    KHS_Script_ScoreManager score;
    KHS_Script_CameraManager cameras;
    PSH_Script_SettingController settings;
    YJ_Script_RoulettePhysicsController roulette;
    KHS_Script_PlincoFunction plinko;
    KHS_Script_CameraRoulette activeTracker, inactiveTracker;
    SimulationMode oldSimulation;
    float oldFixedDelta, oldTime;
    bool oldCursor;
    CursorLockMode oldLock;
    Scene scene;
    Vector3 stuck = new Vector3(1, .25f, 1);

    [SetUp] public void Setup()
    {
        stuck = new Vector3(1, .25f, 1);
        oldSimulation = Physics.simulationMode;
        oldFixedDelta = Time.fixedDeltaTime; oldTime = Time.timeScale;
        oldCursor = Cursor.visible; oldLock = Cursor.lockState;
        Physics.simulationMode = SimulationMode.Script;
        Time.fixedDeltaTime = .02f; Time.timeScale = 1;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        PSH_Script_SettingController.IsMenuOpen = false;
        KHS_Script_CameraManager.IsRoundCameraReady = true;
        KHS_Script_PlincoFunction.EmergencyReturns = 0;
        scene = SceneManager.CreateScene("Main_Scene_Game");
        score = New("Score").AddComponent<KHS_Script_ScoreManager>();
        plunger = New("Plunger").AddComponent<KHS_Script_PlungerController>();
        cameras = New("Camera holder").AddComponent<KHS_Script_CameraManager>();
        cameras.cameraGos = new GameObject[4];
        for (int i = 0; i < 4; i++)
        {
            cameras.cameraGos[i] = New(i == 0 ? "Main Camera" : "Bonus camera " + i);
            cameras.cameraGos[i].AddComponent<Camera>();
            cameras.cameraGos[i].SetActive(i == 0);
        }
        var go = New("Ball"); go.tag = "Ball"; go.transform.position = stuck;
        body = go.AddComponent<Rigidbody>(); body.useGravity = false;
        body.constraints = RigidbodyConstraints.FreezePositionY;
        sphere = go.AddComponent<SphereCollider>(); sphere.radius = .125f;
        ball = go.AddComponent<YJ_Script_BallController>();
        var floor = Box("Recovery floor", new Vector3(0, -.1f, 3), new Vector3(20, .2f, 20));
        floor.tag = "Playfield";
        roulette = New("Roulette owner").AddComponent<YJ_Script_RoulettePhysicsController>();
        plinko = New("Plinko settlement owner").AddComponent<KHS_Script_PlincoFunction>();
        activeTracker = New("Active bonus tracking").AddComponent<KHS_Script_CameraRoulette>();
        var inactiveCamera = New("Inactive bonus tracking");
        inactiveCamera.SetActive(false);
        inactiveTracker = inactiveCamera.AddComponent<KHS_Script_CameraRoulette>();
        settings = New("Settings").AddComponent<PSH_Script_SettingController>();
        recovery = settings.gameObject.AddComponent<YJ_Script_BallRecoveryController>();
        recovery.Initialize(settings);
        Physics.SyncTransforms();
        Assert.That(recovery.CanRequestRecovery, Is.True, "A free main-table pinball should be eligible before a menu pauses it.");
    }

    [TearDown] public void Cleanup()
    {
        for (int i = objects.Count - 1; i >= 0; i--)
            if (objects[i] != null) Object.DestroyImmediate(objects[i]);
        objects.Clear();
        if (PSH_Script_BallRescuePanel.Last != null) Object.DestroyImmediate(PSH_Script_BallRescuePanel.Last.gameObject);
        PSH_Script_BallRescuePanel.Last = null;
        PSH_Script_SettingController.IsMenuOpen = false;
        KHS_Script_CameraManager.IsRoundCameraReady = true;
        Physics.simulationMode = oldSimulation; Time.fixedDeltaTime = oldFixedDelta;
        Time.timeScale = oldTime; Cursor.lockState = oldLock; Cursor.visible = oldCursor;
    }
    [UnityTearDown] public IEnumerator UnloadScene()
    { if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene); }

    [Test] public void TenSecondsOfSmallJitterOutsideOldRescueZonesOffersConfirmationOnly()
    {
        // No configured local-rescue zones exist in this scene.
        Hold(499);
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Hold(5);
        Assert.That(recovery.IsConfirmationOpen, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(Cursor.visible, Is.True);
        Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
        Assert.That(ball.Releases, Is.Zero, "Detection asks the player; it must not teleport automatically.");
        Assert.That(Vector3.Distance(body.position, stuck), Is.LessThan(.02f));
    }

    [Test] public void MeaningfulMovementRestartsTheTenSecondCountdown()
    {
        Hold(450); stuck += Vector3.right;
        Hold(100); Assert.That(recovery.IsConfirmationOpen, Is.False);
        Hold(405); Assert.That(recovery.IsConfirmationOpen, Is.True);
    }

    [Test] public void CancelRestoresInputAndDoesNotRepeatedlyPromptUntilTheBallMoves()
    {
        var expectedLock = Cursor.lockState; // Batch Editor can reject native pointer capture.
        Hold(505); Assert.That(recovery.IsConfirmationOpen, Is.True);
        recovery.CancelConfirmation();
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(1)); Assert.That(Cursor.visible, Is.False);
        AssertTrackingPreserved();
        Assert.That(Cursor.lockState, Is.EqualTo(expectedLock));
        Hold(1000); Assert.That(recovery.IsConfirmationOpen, Is.False);
        stuck += Vector3.left;
        Hold(505); Assert.That(recovery.IsConfirmationOpen, Is.True);
        Assert.That(ball.Releases, Is.Zero);
    }

    [Test] public void PauseDiscardsPrePauseTimeInsteadOfOpeningImmediatelyAfterResume()
    {
        Hold(450); Time.timeScale = 0; Call("Update");
        Time.timeScale = 1; Hold(100); Assert.That(recovery.IsConfirmationOpen, Is.False);
        Hold(405); Assert.That(recovery.IsConfirmationOpen, Is.True);
    }

    [TestCase("launch_wait")]
    [TestCase("tutorial_lock")]
    [TestCase("tutorial_run")]
    [TestCase("kinematic")]
    [TestCase("pacman")]
    [TestCase("ball_disabled")]
    [TestCase("sphere_disabled")]
    [TestCase("trigger_ball")]
    [TestCase("collisions_disabled")]
    [TestCase("choice_camera")]
    [TestCase("camera_transition")]
    [TestCase("disabled_main_camera")]
    [TestCase("round_not_ready")]
    [TestCase("monitor")]
    [TestCase("round_banner")]
    [TestCase("ended")]
    public void IntentionalStopsCannotOfferOrExecuteRescue(string reason)
    {
        if (reason == "launch_wait") plunger.isBallReady = true;
        if (reason == "tutorial_lock") plunger.tutorialForceLock = true;
        if (reason == "tutorial_run") score.IsTutorialRun = true;
        if (reason == "kinematic") body.isKinematic = true;
        if (reason == "pacman") ball.Mode = YJ_Script_BallController.ControlMode.PacMan;
        if (reason == "ball_disabled") ball.enabled = false;
        if (reason == "sphere_disabled") sphere.enabled = false;
        if (reason == "trigger_ball") sphere.isTrigger = true;
        if (reason == "collisions_disabled") body.detectCollisions = false;
        if (reason == "choice_camera") SetMap(2);
        if (reason == "camera_transition") cameras.CanEmergencyRecovery = false;
        if (reason == "disabled_main_camera") cameras.cameraGos[0].GetComponent<Camera>().enabled = false;
        if (reason == "round_not_ready") KHS_Script_CameraManager.IsRoundCameraReady = false;
        if (reason == "monitor") KHS_Script_CameraManager.SetMonitor(true);
        if (reason == "round_banner") KHS_Script_UIImgFunc.SetOpen(true);
        if (reason == "ended") score.EndRun();
        Hold(600);
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Assert.That(recovery.CanRequestRecovery, Is.False);
        Assert.That(recovery.RequestConfirmation(), Is.False);
        Assert.That(ball.Releases, Is.Zero);
    }

    [Test] public void ManualMenuRequestWorksWhilePausedAndCancelKeepsTheMenuOpen()
    {
        OpenMenu(); Hold(600);
        Assert.That(recovery.IsConfirmationOpen, Is.False, "A settings pause is never counted as a stuck ball.");
        Assert.That(recovery.RequestConfirmation(), Is.True);
        recovery.CancelConfirmation();
        Assert.That(PSH_Script_SettingController.IsMenuOpen, Is.True);
        Assert.That(Time.timeScale, Is.Zero); Assert.That(Cursor.visible, Is.True);
        Assert.That(settings.Closes, Is.Zero);
    }

    [Test] public void AMenuOpenedOverAnotherPausedFlowCannotRequestRecovery()
    {
        OpenMenu(); settings.UnderlyingGameplayRunning = false;
        Assert.That(recovery.CanRequestRecovery, Is.False);
        Assert.That(recovery.RequestConfirmation(), Is.False);
    }

    [Test] public void AFreeMainTableBallStuckDuringThreeDimensionalFallingCanBeRecovered()
    {
        body.constraints = RigidbodyConstraints.None;
        stuck.y = .8f;
        Hold(505);
        Assert.That(recovery.IsConfirmationOpen, Is.True,
            "A free falling ball resting on an obstacle must not be excluded by the old FreezeY-only rescue.");
    }

    [Test] public void AnotherResumeSignalCannotRunPhysicsBehindAnOpenConfirmation()
    {
        Assert.That(recovery.RequestConfirmation(), Is.True);
        PSH_Script_GameplayInput.Resume();
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(Cursor.visible, Is.True);
        Assert.That(recovery.IsConfirmationOpen, Is.True);
    }

    [Test] public void ReenabledControllerRemainsAvailableToTheEmergencyMenu()
    {
        recovery.enabled = false;
        Assert.That(YJ_Script_BallRecoveryController.Current, Is.Null);
        recovery.enabled = true;
        Assert.That(YJ_Script_BallRecoveryController.Current, Is.SameAs(recovery));
        Assert.That(recovery.RequestConfirmation(), Is.True);
    }

    [Test] public void ConfirmReturnsOneBallAboveTheTableWithoutSpendingResources()
    {
        OpenMenu(); Assert.That(recovery.RequestConfirmation(), Is.True);
        Action confirm = PSH_Script_BallRescuePanel.Last.Confirm;
        confirm(); confirm();
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Assert.That(ball.Releases, Is.EqualTo(1), "Repeated or stale clicks cannot relocate the ball twice.");
        Assert.That(body.isKinematic, Is.False);
        Assert.That((body.constraints & RigidbodyConstraints.FreezePositionY) == 0, Is.True);
        Assert.That(body.position.y, Is.GreaterThan(.5f));
        Assert.That(body.position.z, Is.GreaterThan(2f));
        Assert.That(body.linearVelocity.y, Is.LessThanOrEqualTo(0));
        Assert.That(ball.Credits, Is.EqualTo(2)); Assert.That(score.curScore, Is.EqualTo(2350));
        Assert.That(settings.Closes, Is.EqualTo(1));
        Assert.That(PSH_Script_SettingController.IsMenuOpen, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(1)); Assert.That(Cursor.visible, Is.False);
        AssertTrackingPreserved();
    }

    [Test] public void BlockedRecoveryAreaDoesNotHideOrTeleportTheBall()
    {
        Box("Blocks every upper-table recovery candidate", new Vector3(0, 1, 5), new Vector3(20, 3, 14));
        Physics.SyncTransforms();
        Assert.That(recovery.RequestConfirmation(), Is.True);
        PSH_Script_BallRescuePanel.Last.Confirm();
        Assert.That(ball.Releases, Is.Zero);
        Assert.That(body.position, Is.EqualTo(stuck));
        Assert.That(ball.gameObject.activeInHierarchy, Is.True);
        Assert.That(PSH_Script_BallRescuePanel.Last.UnavailableCount, Is.EqualTo(1));
        Assert.That(Time.timeScale, Is.Zero);
    }

    [Test] public void GameplayTriggersAreExcludedButPostProcessingVolumesAreNotObstacles()
    {
        var volume = Box("Visual post processing volume", new Vector3(0, 1, 4), new Vector3(20, 4, 20));
        volume.GetComponent<Collider>().isTrigger = true;
        volume.AddComponent<UnityEngine.Rendering.Volume>();
        Physics.SyncTransforms();
        Assert.That(recovery.RequestConfirmation(), Is.True);
        PSH_Script_BallRescuePanel.Last.Confirm();
        Assert.That(ball.Releases, Is.EqualTo(1));

        var trigger = Box("Gameplay portal trigger", new Vector3(0, 1, 4), new Vector3(20, 4, 20));
        trigger.GetComponent<Collider>().isTrigger = true;
        Physics.SyncTransforms();
        Assert.That(recovery.RequestConfirmation(), Is.True);
        PSH_Script_BallRescuePanel.Last.Confirm();
        Assert.That(ball.Releases, Is.EqualTo(1), "A real gameplay trigger must not be mistaken for the visual volume.");
        Assert.That(PSH_Script_BallRescuePanel.Last.UnavailableCount, Is.EqualTo(1));
    }

    [Test] public void AnObstructedFirstDropFallsBackToAnotherClearUpperTablePoint()
    {
        var first = new Vector3(0, 1.1f, 4.5f);
        var second = new Vector3(1, 1.1f, 4.5f);
        recovery.GetType().GetField("recoveryPositions", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(recovery, new[] { first, second });
        Box("Small obstacle", first, Vector3.one * .3f);
        Physics.SyncTransforms();
        Assert.That(recovery.RequestConfirmation(), Is.True);
        PSH_Script_BallRescuePanel.Last.Confirm();
        Assert.That(ball.Releases, Is.EqualTo(1));
        Assert.That(Vector3.Distance(body.position, second), Is.LessThan(.001f));
    }

    [TestCase("reset")]
    [TestCase("game_over")]
    [TestCase("round_banner")]
    [TestCase("monitor")]
    public void ATransitionInvalidatesAnOpenConfirmationAndItsStaleCallback(string transition)
    {
        Assert.That(recovery.RequestConfirmation(), Is.True);
        Action confirm = PSH_Script_BallRescuePanel.Last.Confirm;
        if (transition == "reset") KHS_Script_ResetController.ResetRun();
        if (transition == "game_over") score.EndRun();
        if (transition == "round_banner") KHS_Script_UIImgFunc.SetOpen(true);
        if (transition == "monitor") KHS_Script_CameraManager.SetMonitor(true);
        confirm();
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Assert.That(ball.Releases, Is.Zero);
        Assert.That(Time.timeScale, Is.Zero, "An obsolete popup must not resume a newer flow.");
        Assert.That(recovery.RequestConfirmation(), Is.False,
            "A new emergency request must also be rejected during an outgoing or blocked flow.");
    }

    [TestCase(1)]
    [TestCase(3)]
    public void FreeBonusBallOffersConfirmationAfterTenSecondsWithoutEndingItsVisit(int map)
    {
        SetMap(map);
        body.constraints = RigidbodyConstraints.None;
        Assert.That(recovery.CanRequestRecovery, Is.True);
        Hold(499);
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Hold(5);
        Assert.That(recovery.IsConfirmationOpen, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(Cursor.visible, Is.True);
        Assert.That(cameras.cameraGos[map].activeSelf, Is.True);
        Assert.That(ball.Releases, Is.Zero);
        Assert.That(roulette.EmergencyResets, Is.Zero);
        Assert.That(KHS_Script_PlincoFunction.EmergencyReturns, Is.Zero);
        AssertTrackingPreserved();
    }

    [TestCase(1)]
    [TestCase(3)]
    public void CancellingBonusRescuePreservesVisitAndManualRescueRemainsAvailable(int map)
    {
        SetMap(map);
        Hold(505);
        Assert.That(recovery.IsConfirmationOpen, Is.True);
        recovery.CancelConfirmation();
        Hold(600);
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Assert.That(cameras.cameraGos[map].activeSelf, Is.True);
        Assert.That(roulette.EmergencyResets, Is.Zero);
        Assert.That(KHS_Script_PlincoFunction.EmergencyReturns, Is.Zero);
        OpenMenu();
        Assert.That(recovery.RequestConfirmation(), Is.True);
        recovery.CancelConfirmation();
        Assert.That(PSH_Script_SettingController.IsMenuOpen, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(Cursor.visible, Is.True);
        Assert.That(ball.Releases, Is.Zero);
        AssertTrackingPreserved();
    }

    [TestCase(1)]
    [TestCase(3)]
    public void ConfirmedBonusRescueReturnsOneExistingBallToMainAndCleansUpOnce(int map)
    {
        SetMap(map);
        OpenMenu();
        Assert.That(recovery.RequestConfirmation(), Is.True);
        Action confirm = PSH_Script_BallRescuePanel.Last.Confirm;
        confirm(); confirm();
        Assert.That(ball.Releases, Is.EqualTo(1));
        Assert.That(roulette.EmergencyResets, Is.EqualTo(map == 3 ? 1 : 0));
        Assert.That(KHS_Script_PlincoFunction.EmergencyReturns, Is.EqualTo(1));
        Assert.That(activeTracker.Tracking, Is.False);
        Assert.That(inactiveTracker.Tracking, Is.False, "Disabled bonus cameras are unsubscribed from normal return events but must relinquish tracking on rescue.");
        Assert.That(activeTracker.Stops, Is.EqualTo(1));
        Assert.That(inactiveTracker.Stops, Is.EqualTo(1));
        Assert.That(cameras.cameraGos[0].activeSelf, Is.True);
        Assert.That(cameras.cameraGos[map].activeSelf, Is.False);
        Assert.That(body.position.y, Is.GreaterThan(.5f));
        Assert.That(body.linearVelocity.y, Is.LessThan(0));
        Assert.That(ball.Credits, Is.EqualTo(2));
        Assert.That(score.curScore, Is.EqualTo(2350));
        Assert.That(Time.timeScale, Is.EqualTo(1));
        Assert.That(PSH_Script_SettingController.IsMenuOpen, Is.False);
        SetMap(map);
        Hold(505);
        Assert.That(recovery.IsConfirmationOpen, Is.True, "A later visit must not inherit the recovered visit's suppression.");
    }

    [TestCase(1)]
    [TestCase(3)]
    public void UnsafeMainDropDoesNotTerminateTheBonusVisit(int map)
    {
        SetMap(map);
        Box("Blocked main recovery area", new Vector3(0, 1, 5), new Vector3(20, 3, 14));
        Physics.SyncTransforms();
        Assert.That(recovery.RequestConfirmation(), Is.True);
        PSH_Script_BallRescuePanel.Last.Confirm();
        Assert.That(ball.Releases, Is.Zero);
        Assert.That(roulette.EmergencyResets, Is.Zero);
        Assert.That(KHS_Script_PlincoFunction.EmergencyReturns, Is.Zero);
        Assert.That(cameras.cameraGos[map].activeSelf, Is.True);
        Assert.That(score.curScore, Is.EqualTo(2350));
        Assert.That(PSH_Script_BallRescuePanel.Last.UnavailableCount, Is.EqualTo(1));
        AssertTrackingPreserved();
    }

    [TestCase(0, false)]
    [TestCase(1, false)]
    [TestCase(3, false)]
    [TestCase(0, true)]
    [TestCase(1, true)]
    [TestCase(3, true)]
    public void OwnedBonusSequencesBlockRecoveryEvenAfterTheMainCameraReturns(int map, bool wheelBusy)
    {
        SetMap(map);
        SetBonusBusy(wheelBusy, true);
        Hold(600);
        Assert.That(recovery.CanRequestRecovery, Is.False);
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        OpenMenu();
        Assert.That(recovery.RequestConfirmation(), Is.False);
        Assert.That(ball.Releases, Is.Zero);
        Assert.That(roulette.EmergencyResets, Is.Zero);
        Assert.That(KHS_Script_PlincoFunction.EmergencyReturns, Is.Zero);
        settings.CloseMenu();
        SetBonusBusy(wheelBusy, false);
        Hold(499);
        Assert.That(recovery.IsConfirmationOpen, Is.False, "Normal presentation time cannot count toward the next stuck interval.");
        Hold(5);
        Assert.That(recovery.IsConfirmationOpen, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PhysicsOwnershipAcquiredOnTheThresholdStepWinsOverAutomaticRescue(bool wheelBusy)
    {
        SetMap(wheelBusy ? 3 : 1);
        Hold(499);
        for (int i = 0; i < 5; i++) Call("FixedUpdate");
        Assert.That(recovery.IsConfirmationOpen, Is.False, "The physics step must not open the modal before trigger callbacks run.");
        SetBonusBusy(wheelBusy, true); // Represents this step's slot/collision callback.
        Call("Update"); Call("LateUpdate");
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(1));
        SetBonusBusy(wheelBusy, false);
        Hold(499);
        Assert.That(recovery.IsConfirmationOpen, Is.False);
        Hold(5);
        Assert.That(recovery.IsConfirmationOpen, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ConfirmationRevalidatesASequenceThatAcquiredTheBallAfterTheRequest(bool wheelBusy)
    {
        SetMap(wheelBusy ? 3 : 1);
        Assert.That(recovery.RequestConfirmation(), Is.True);
        SetBonusBusy(wheelBusy, true);
        PSH_Script_BallRescuePanel.Last.Confirm();
        Assert.That(ball.Releases, Is.Zero);
        Assert.That(roulette.EmergencyResets, Is.Zero);
        Assert.That(KHS_Script_PlincoFunction.EmergencyReturns, Is.Zero);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(PSH_Script_BallRescuePanel.Last.UnavailableCount, Is.EqualTo(1));
    }

    [TestCase(1, 3)]
    [TestCase(3, 0)]
    public void ConfirmationFromAnEarlierMapCannotRelocateTheBallInANewerView(int requestedMap, int nextMap)
    {
        SetMap(requestedMap);
        Assert.That(recovery.RequestConfirmation(), Is.True);
        SetMap(nextMap);
        Assert.That(recovery.CanRequestRecovery, Is.True, "Each view is eligible independently; the original request is stale.");
        PSH_Script_BallRescuePanel.Last.Confirm();
        Assert.That(ball.Releases, Is.Zero);
        Assert.That(roulette.EmergencyResets, Is.Zero);
        Assert.That(KHS_Script_PlincoFunction.EmergencyReturns, Is.Zero);
        Assert.That(cameras.cameraGos[nextMap].activeSelf, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(PSH_Script_BallRescuePanel.Last.UnavailableCount, Is.EqualTo(1));
    }

    [Test] public void InactiveRouletteOwnerCannotAuthorizeRecoveryFromItsCamera()
    {
        SetMap(3);
        roulette.enabled = false;
        Assert.That(recovery.CanRequestRecovery, Is.False);
        Assert.That(recovery.RequestConfirmation(), Is.False);
    }

    void SetMap(int index)
    { for (int i = 0; i < cameras.cameraGos.Length; i++) cameras.cameraGos[i].SetActive(i == index); }
    void SetBonusBusy(bool wheel, bool busy)
    { if (wheel) roulette.IsSequenceInProgress = busy; else plinko.IsSettlementInProgress = busy; }
    void AssertTrackingPreserved()
    {
        Assert.That(activeTracker.Tracking, Is.True);
        Assert.That(inactiveTracker.Tracking, Is.True);
        Assert.That(activeTracker.Stops, Is.Zero);
        Assert.That(inactiveTracker.Stops, Is.Zero);
    }

    void OpenMenu()
    { PSH_Script_SettingController.IsMenuOpen = true; Time.timeScale = 0; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
    void Hold(int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            body.position = stuck + Vector3.right * ((i & 1) == 0 ? .01f : -.01f);
            Call("FixedUpdate");
            Call("Update");
            Call("LateUpdate");
        }
    }
    void Call(string method) => recovery.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(recovery, null);
    GameObject New(string name)
    {
        var go = new GameObject(name); objects.Add(go); SceneManager.MoveGameObjectToScene(go, scene); return go;
    }
    GameObject Box(string name, Vector3 position, Vector3 size)
    { var go = New(name); go.transform.position = position; go.AddComponent<BoxCollider>().size = size; return go; }
}
