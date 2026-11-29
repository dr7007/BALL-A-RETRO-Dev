#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using PSH;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Inject only into a disposable full-project snapshot AFTER its player build.
// Add a file-local DISABLESTEAMWORKS define to the disposable SteamManager copy,
// restoring its exact bytes after this audit. A global define would remove the
// Steamworks types needed by the real ranking code. This is not a client test.
[InitializeOnLoad]
public static class BallARetroDemoSceneAudit
{
    const string Phase = "BallARetro.DemoAudit.Phase";
    const string OriginalSymbols = "BallARetro.DemoAudit.OriginalSymbols";
    const string OriginalProductName = "BallARetro.DemoAudit.OriginalProductName";
    public const string Output = "BallARetro.DemoAudit.Output";
    static string lastStartupWait;
    static double lastStartupLog;
    static BallARetroDemoSceneAudit()
    {
        EditorApplication.playModeStateChanged += OnState;
        ScheduleStartup();
    }
    public static void Run()
    {
        Debug.Log("[DemoSceneAudit] Run entered; batchMode=" + Application.isBatchMode);
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-auditOutput");
        if (i < 0 || i + 1 == args.Length) throw new ArgumentException("-auditOutput is required");
        if (!File.ReadAllText("Assets/Scripts/Steamworks.NET/SteamManager.cs").StartsWith("#define DISABLESTEAMWORKS"))
            throw new InvalidOperationException("Isolate the disposable SteamManager before running this scene audit.");
        Directory.CreateDirectory(args[i + 1]);
        SessionState.SetString(Output, args[i + 1]);
        SessionState.SetBool("BallARetro.DemoAudit.ResultOnly", args.Contains("-auditResultOnly"));
        SessionState.SetBool("BallARetro.DemoAudit.RecoveryOnly", args.Contains("-auditRecoveryOnly"));
        SessionState.SetBool("BallARetro.DemoAudit.BonusRecoveryOnly", args.Contains("-auditBonusRecoveryOnly"));
        SessionState.SetBool("BallARetro.DemoAudit.NativeEditor", args.Contains("-auditNativeEditor"));
        SessionState.SetString(OriginalSymbols, PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone));
        SessionState.SetString(OriginalProductName, PlayerSettings.productName);
        // All implicit startup/local-record writes belong to an audit-only prefs
        // namespace, including when the build restored its authored product name.
        PlayerSettings.productName = "Ball-A-Retro Demo Scene Audit";
        SessionState.SetInt(Phase, 1);
        string demoSymbols = string.Join(";", PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone)
            .Split(';').Where(s => !string.IsNullOrWhiteSpace(s) && s != "BALLARETRO_STOVE"
                && s != "BALLARETRO_STEAM" && s != "BALLARETRO_DEMO")
            .Concat(new[] { "BALLARETRO_STEAM", "BALLARETRO_DEMO" }).Distinct());
        PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone, demoSymbols);
        ScheduleStartup();
        // Native hidden editors need not schedule another GUI delayCall after
        // executeMethod returns. Start directly when ready, with update retry
        // retained across any compilation/domain reload still in progress.
        BeginWhenCompiled();
    }
    static void ScheduleStartup()
    {
        EditorApplication.update -= BeginWhenCompiled;
        EditorApplication.update += BeginWhenCompiled;
        EditorApplication.QueuePlayerLoopUpdate();
    }
    static void BeginWhenCompiled()
    {
        if (SessionState.GetInt(Phase, 0) != 1)
        {
            EditorApplication.update -= BeginWhenCompiled;
            return;
        }
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !BallARetroPlatform.IsDemoBuild)
        {
            string waiting = "compiling=" + EditorApplication.isCompiling + ", updating=" + EditorApplication.isUpdating
                + ", demo=" + BallARetroPlatform.IsDemoBuild;
            if (waiting != lastStartupWait || EditorApplication.timeSinceStartup - lastStartupLog > 5)
            {
                Debug.Log("[DemoSceneAudit] Waiting for startup: " + waiting);
                lastStartupWait = waiting;
                lastStartupLog = EditorApplication.timeSinceStartup;
            }
            EditorApplication.QueuePlayerLoopUpdate();
            return;
        }
        SessionState.SetInt(Phase, 2);
        EditorApplication.update -= BeginWhenCompiled;
        Debug.Log("[DemoSceneAudit] Startup ready; opening lobby");
        EditorSceneManager.OpenScene("Assets/MainScenes/Main_Scene_Lobby.unity");
        if (SessionState.GetBool("BallARetro.DemoAudit.NativeEditor", false))
        {
            Type gameView = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            EditorWindow.GetWindow(gameView, false, "Game", false).Repaint();
        }
        Debug.Log("[DemoSceneAudit] Requesting Play mode; nativeEditor=" + SessionState.GetBool("BallARetro.DemoAudit.NativeEditor", false));
        EditorApplication.isPlaying = true;
    }
    static void OnState(PlayModeStateChange state)
    {
        if (SessionState.GetInt(Phase, 0) != 0)
            Debug.Log("[DemoSceneAudit] Play mode state=" + state + ", phase=" + SessionState.GetInt(Phase, 0));
        if (SessionState.GetInt(Phase, 0) == 2 && state == PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetInt(Phase, 3);
            new GameObject("Demo full scene audit").AddComponent<BallARetroDemoSceneProbe>();
        }
    }
    public static void Exit(int code)
    {
        SessionState.SetInt(Phase, 0);
        EditorApplication.update -= BeginWhenCompiled;
        try
        {
            PlayerSettings.productName = SessionState.GetString(OriginalProductName, "Ball-A-Retro Demo");
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone, SessionState.GetString(OriginalSymbols, ""));
        }
        finally { EditorApplication.Exit(code); }
    }
}

public sealed class BallARetroDemoSceneProbe : MonoBehaviour
{
    readonly List<string> checks = new();
    readonly List<string> errors = new();
    string output;
    bool finished;
    float started;
    int retrySignals;
    int gameLoads;
    double gameSceneLoadedAt;
    int roundBannerSerial;
    Vector3 roundBallPosition;
    Transform roundBallParent;
    bool observeRouletteReturn;
    int rouletteReturnFrameSamples, rouletteRevisitFrames, rouletteEarlyResumeFrames;
    readonly RunTimingEvidence runTiming = new();
    readonly List<IntroMenuFrame> introMenuFrames = new();
    CJS_Script_ChoiceUIController choices;
    KHS_Script_CameraManager cameras;
    YJ_Script_BallController ball;
    KHS_Script_ScoreManager score;
    Transform content;
    [Serializable] sealed class Report
    {
        public bool success;
        public string[] checks, errors;
        public string instrumentation = "Real release scenes/prefabs, serialized callbacks, intro/banner/retry coroutines. Seeded offers exercise actual card callbacks. Ball held stationary except authored portal/Plinko transfers and the emergency-recovery fall; accepted bumper contacts, actual roulette stop/result and Plinko settlement drive round scoring. Recovery uses a frozen dynamic ball to reproduce confinement, then real menu/popup callbacks and free physics to verify its fall onto the main table. Test setup supplies contacts and preliminary public score awards, not private round state. Covers 2F camera plus both separate bonus tables. Steam SDK disabled only in this editor audit; not a manual free-physics or client authentication test.";
    }
    [Serializable] sealed class RenderState
    {
        public string capture;
        public bool recordedBeforeOffscreenConversion;
        public string offscreenCaptureNote = "PNG capture temporarily routes Overlay through the camera and can introduce geometry occlusion; these are the original runtime canvas settings.";
        public CanvasState[] rootCanvases;
        public CameraState[] cameras;
    }
    [Serializable] sealed class CanvasState
    {
        public string name, mode, camera;
        public float planeDistance;
        public int sortingOrder;
    }
    [Serializable] sealed class CameraState
    {
        public string name, renderType;
        public string[] stack;
    }
    [Serializable] sealed class NativeCaptureState { public bool written; public string note; }
    [Serializable] sealed class RecoveryCancelEvidence
    {
        public Vector3 requestedFixturePosition, positionBeforePrompt, positionBeforeCancel, positionAfterCancel;
        public float timeScaleBeforePrompt, timeScaleAfterCancel;
        public bool cursorVisibleBeforePrompt, cursorVisibleAfterCancel, confirmationOpenAfterCancel;
        public string cursorLockBeforePrompt, cursorLockAfterCancel;
    }
    [Serializable] sealed class RunTimingEvidence
    {
        public double firstRunSeconds, retrySecondsAtBind, retrySceneLoadedAt;
        public double finalRunSeconds, sceneElapsedAtFinish, globalSecondsAtFinish, globalSecondsAfterEnding;
        public string displayedMinutes, displayedSeconds;
    }
    [Serializable] sealed class IntroMenuEvidence { public IntroMenuFrame[] frames; }
    [Serializable] sealed class IntroMenuFrame
    {
        public string stage, cutscene, cursorLock;
        public int frame, dialogueLine;
        public float timeScale;
        public bool menuOpen, cursorVisible, dialoguePanelActive;
    }
    void Awake()
    {
        DontDestroyOnLoad(gameObject);
        output = SessionState.GetString(BallARetroDemoSceneAudit.Output, "");
        started = Time.realtimeSinceStartup;
        Application.logMessageReceived += OnLog;
        PSH_Script_GameSceneDirector.NoIntroStartEvt += OnRetrySignal;
        KHS_Script_UIImgFunc.RoundUIEvt += ObserveRoundBanner;
        SceneManager.sceneLoaded += SeedAuditOffers;
        StartCoroutine(Guarded());
    }
    void SeedAuditOffers(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Main_Scene_Game") return;
        // Independent observation: sceneLoaded precedes the new manager's Start.
        // Do not read or modify the production timer's private timestamps.
        gameSceneLoadedAt = Time.timeAsDouble;
        var roller = Object.FindFirstObjectByType<CJS_Script_ChoiceRoller>();
        Check(roller != null && (int)Read(roller, "seed") == 0,
            "Authored gameplay uses a fresh random sequence rather than a fixed seed");
        // sceneLoaded runs after Awake but before the first banner/choice. Keep
        // production randomness intact; only this disposable audit sets its RNG.
        typeof(CJS_Script_ChoiceRoller).GetField("rnd", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(roller, new System.Random(++gameLoads == 1 ? 6 : 5));
    }
    void OnRetrySignal() => retrySignals++;
    void ObserveRoundBanner(bool opening)
    {
        if (!opening || ball == null) return;
        roundBannerSerial++;
        roundBallPosition = ball.transform.position;
        roundBallParent = ball.transform.parent;
    }
    void OnLog(string message, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            errors.Add(message + "\n" + trace);
    }
    void Update()
    {
        ObserveRouletteReturnFrame();
        if (!finished && Time.realtimeSinceStartup - started > 420)
        { errors.Add("Demo full scene flow timed out."); Finish(); }
    }
    void LateUpdate() => ObserveRouletteReturnFrame();
    void ObserveRouletteReturnFrame()
    {
        if (!observeRouletteReturn || cameras == null) return;
        rouletteReturnFrameSamples++;
        if (cameras.cameraGos[3].GetComponent<Camera>().isActiveAndEnabled) rouletteRevisitFrames++;
        if (Time.timeScale > 0 && !cameras.cameraGos[0].GetComponent<Camera>().isActiveAndEnabled)
            rouletteEarlyResumeFrames++;
    }
    IEnumerator Guarded()
    {
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        while (!finished && stack.Count > 0)
        {
            var current = stack.Peek(); bool next;
            try { next = current.MoveNext(); }
            catch (Exception ex) { errors.Add(ex.ToString()); Finish(); yield break; }
            if (!next) { stack.Pop(); continue; }
            if (current.Current is IEnumerator nested) stack.Push(nested);
            else yield return current.Current;
        }
        if (!finished) Finish();
    }
    void Check(bool ok, string label)
    { if (!ok) throw new Exception(label); checks.Add(label); }
    IEnumerator WaitFor(Func<bool> ready, string label, float seconds = 20)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!ready() && Time.realtimeSinceStartup < until) yield return null;
        Check(ready(), label);
    }
    IEnumerator Run()
    {
        yield return new WaitForSecondsRealtime(4);
        Check(Application.productName == "Ball-A-Retro Demo Scene Audit", "Audit has its own native save and preference namespace");
        Check(BallARetroPlatform.IsDemoBuild && !SteamManager.Initialized, "Demo gameplay enabled with SDK isolated in the audit");
        var notice = Object.FindFirstObjectByType<BallARetroStartupNotice>();
        if (notice != null)
        {
            var continueButton = notice.transform.Find("Notice/Continue").GetComponent<Button>();
            yield return WaitFor(() => continueButton.interactable, "Startup notice reading delay finishes");
            continueButton.onClick.Invoke();
            yield return WaitFor(() => !BallARetroStartupNotice.IsVisible,
                "Actual notice Continue action dismisses its input overlay after deferred destruction");
        }
        yield return null;
        var lobby = Object.FindFirstObjectByType<PSH_Script_LobbyUIManager>();
        Check(lobby != null && PSH_Script_SceneLoader.Instance != null, "Real lobby bootstraps the persistent scene loader");
        Capture("demo-lobby", Camera.main);
        bool recoveryOnly = SessionState.GetBool("BallARetro.DemoAudit.RecoveryOnly", false);
        bool bonusRecoveryOnly = SessionState.GetBool("BallARetro.DemoAudit.BonusRecoveryOnly", false);
        if (SessionState.GetBool("BallARetro.DemoAudit.ResultOnly", false) || recoveryOnly || bonusRecoveryOnly)
        {
            string shortAudit = bonusRecoveryOnly ? "bonus-recovery" : recoveryOnly ? "recovery" : "result";
            lobby.OnClick_StartGame();
            yield return WaitFor(() => SceneManager.GetActiveScene().name == "Main_Scene_Game", "Actual lobby start action loads game for " + shortAudit + "-only audit", 120);
            yield return null; yield return null;
            BindGame();
            yield return WaitFor(() => (string)Read(PSH_Script_DialogueUI.Instance, "currentCutsceneId") == "Intro", shortAudit + " audit reaches normal intro");
            PSH_Script_DialogueUI.Instance.SkipDialogue();
            yield return WaitFor(() => IsChoiceOpen, shortAudit + " audit reaches the actual starter");
            yield return new WaitForSecondsRealtime(2.2f);
            yield return Pick(9, 1);
            if (bonusRecoveryOnly) yield return VerifyBonusEmergencyRecovery();
            else if (recoveryOnly) yield return VerifyEmergencyRecovery();
            else yield return CaptureFailureResult();
            yield break;
        }
        lobby.OnClick_Tutorial();
        // A fresh release snapshot may deserialize this scene for over 20s in
        // the editor; keep load latency separate from gameplay-flow deadlines.
        yield return WaitFor(() => SceneManager.GetActiveScene().name == "Main_Scene_Tutorial", "Actual lobby tutorial action loads tutorial", 120);
        yield return new WaitForSecondsRealtime(2);
        var tutorial = Object.FindFirstObjectByType<CJS_TutorialDirector>();
        Check(tutorial != null && tutorial.scoreManager.IsTutorialRun && !BallARetroDemoRun.Current.IsEnabled,
            "Authored tutorial remains outside demo mechanics");
        Check(Object.FindFirstObjectByType<YJ_Script_BallController>().GetBallCount() == 1,
            "Tutorial retains one authored ball rather than demo two");
        Check(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(t => t.name == "QuickChoiceTabHint").All(t => !t.gameObject.activeSelf),
            "Tutorial practice has no history hint overlapping its control instructions");
        tutorial.GoGame();
        yield return WaitFor(() => SceneManager.GetActiveScene().name == "Main_Scene_Game", "Tutorial-to-game action loads the real game", 120);
        yield return null;
        yield return null;
        BindGame();
        Check(ball.GetBallCount() == 2 && BallARetroDemoRun.BlocksLaunch, "New demo run has two balls and starter launch gate");
        yield return VerifyIntroMenuCursor();
        yield return VerifyRoundBanner(1);
        yield return WaitFor(() => IsChoiceOpen, "Intro camera return and first round banner open starter");
        yield return new WaitForSecondsRealtime(2.2f);
        CheckChoiceView("starter");
        Capture("demo-starter");
        yield return Pick(9, 1);
        Check(BallARetroDemoRun.Current.CapacitorLevel == 1, "Starter capacitor applies through real card callback");
        yield return VerifyChoiceDrawer(false);

        for (int targetRound = 2; targetRound <= 3; targetRound++)
        {
            int bannerBeforeScoring = roundBannerSerial;
            Camera bonusCamera;
            if (targetRound == 2)
            {
                var switcher = Object.FindFirstObjectByType<CJS_Script_CameraSwitcher>();
                Check(switcher != null && switcher.mazeCam != null, "Authored scene has its separate upper-floor camera switcher");
                switcher.ToMaze();
                bonusCamera = switcher.mazeCam;
                var entrance = Object.FindFirstObjectByType<YJ_Script_PlatformWallCloser>();
                Check(entrance != null, "Upper floor has its authored platform entrance");
                var floor = new Plane(Vector3.up, entrance.transform.position + Vector3.up * .1f);
                Ray center = bonusCamera.ViewportPointToRay(new Vector3(.5f, .5f, 0));
                Check(floor.Raycast(center, out float distance), "Upper-floor camera looks onto the actual platform height");
                ball.transform.position = center.GetPoint(distance);
                yield return null;
            }
            else
            {
                yield return EnterBonusPortal(3);
                bonusCamera = cameras.cameraGos[3].GetComponent<Camera>();
                var wheel = Object.FindFirstObjectByType<YJ_Script_RoulettePhysicsController>();
                Check(wheel != null, "Actual roulette table has its result controller");
                ball.transform.position = wheel.transform.position + Vector3.up * .15f;
                // The remaining 1000 points come from the real timed wheel result.
                score.AddScore(Mathf.Max(0, score.targetScore - score.curScore - 1000));
                wheel.StartStopSequence(ball);
                wheel.UpdateCurrentSlot(10);
            }
            string bonusName = targetRound == 2 ? "upper-floor" : "roulette";
            Vector3 bonusBallPosition = ball.transform.position;
            Transform bonusBallParent = ball.transform.parent;

            // Drive existing accepted physical-contact handlers without assigning
            // curScore, targetScore or the score manager's private state.
            var bumpers = Object.FindObjectsByType<KHS_Script_DumpManager>(FindObjectsSortMode.None)
                .Where(d => d.bumpScore > 0 && d.GetComponent<KHS_Script_BumperEffect>() != null).ToArray();
            Check(bumpers.Length > 0, "Real scene contains scoring bumpers for round " + targetRound);
            int before = score.RoundRespone();
            float contactDeadline = Time.realtimeSinceStartup + 20;
            while (targetRound == 2 && score.IsPlaying && score.RoundRespone() == before && Time.realtimeSinceStartup < contactDeadline)
            {
                foreach (var bumper in bumpers)
                {
                    if (!score.IsPlaying || score.RoundRespone() != before) break;
                    bumper.SendMessage("OnTriggerEnter", ball.GetComponent<Collider>());
                }
                if (score.IsPlaying && score.RoundRespone() == before)
                    yield return new WaitForSeconds(bumpers.Max(b => b.waitTime) + .05f);
            }
            yield return VerifyRoundBanner(targetRound, "-" + bonusName, bonusCamera);
            Check(roundBannerSerial == bannerBeforeScoring + 1,
                bonusName + ": scoring opens exactly one new round banner");
            // The wheel runs for five seconds before awarding its result. Only
            // movement after the actual round boundary belongs to this check.
            if (targetRound == 3)
            {
                bonusBallPosition = roundBallPosition;
                bonusBallParent = roundBallParent;
            }
            CheckBonusBallUnchanged(bonusName + " banner", bonusBallPosition, bonusBallParent);
            yield return WaitFor(() => score.RoundRespone() == targetRound && IsChoiceOpen,
                "Actual scoring reaches round " + targetRound + " and its serialized choice button");
            yield return new WaitForSecondsRealtime(2.2f);
            CheckChoiceView("round " + targetRound);
            CheckBonusBallUnchanged(bonusName + " choice", bonusBallPosition, bonusBallParent);
            int selectedId = targetRound == 2 ? 7 : 5;
            if (targetRound == 2)
            {
                yield return Pick(selectedId, targetRound, bonusCamera);
                CheckBonusBallUnchanged(bonusName + " resumed", bonusBallPosition, bonusBallParent);
            }
            else
                yield return VerifyRouletteChoiceReturn(selectedId, targetRound);
            var roller = (CJS_Script_ChoiceRoller)Read(choices, "rollerBehaviour");
            Check(roller.allChoices.Where(c => c.funcIdx == selectedId).All(c => !c.isEnabled),
                "Actual one-time effect " + selectedId + " removes its source card after the real selection callback");
            if (selectedId == 7)
                Check((bool)Read(Object.FindFirstObjectByType<KHS_Script_BatteryLedManager>(), "isForced"),
                    "Upper-floor choice really forces the passage open");
            else
            {
                var manager = roller.GetComponent<KHS_Script_RogueLikeManager>();
                var blackhole = (YJ_Script_BlackholeController)Read(manager, "blackHole");
                Check(((GameObject)Read(manager, "secretBumpersHolder")).activeSelf
                    && blackhole.isForceActive && blackhole.isActivated,
                    "Secret weapon choice really activates its bumpers and blackhole");
                for (int i = 0; i < 32; i++)
                    Check(roller.Roll3(out _).All(c => c.funcIdx != 5 && c.funcIdx != 7),
                        "Consumed one-time effects are absent from subsequent random offers " + i);
            }
            if (targetRound == 2)
            {
                // Exercise the real authored exit callback after the round choice.
                var exit = Object.FindObjectsByType<CJS_Script_MazeExit>(FindObjectsSortMode.None)
                    .FirstOrDefault(candidate => candidate.camSwitch != null);
                Check(exit != null, "Upper floor has its camera return trigger");
                exit.SendMessage("OnTriggerEnter", ball.GetComponent<Collider>());
                Check(ActiveViewCamera() == cameras.cameraGos[0].GetComponent<Camera>(),
                    "Upper-floor exit still returns to the main camera after its round transition");
                // SendMessage correctly reaches every trigger component on this
                // object, including PacManExit's real rail ride. Finish that ride
                // before admitting the same ball to another bonus-map portal.
                var railExit = exit.GetComponent<YJ_Script_PacManExit>();
                if (railExit != null)
                {
                    yield return WaitFor(() => ball.transform.parent == bonusBallParent
                        && !ball.GetComponent<Rigidbody>().isKinematic
                        && railExit.railTimeline.state != UnityEngine.Playables.PlayState.Playing,
                        "Actual upper-floor exit rail releases the ball before another bonus trip", 12);
                    ball.GetComponent<Rigidbody>().isKinematic = true;
                }
            }
        }
        Check(BallARetroDemoRun.Current.PicksTaken == 3 && CJS_Script_ChoiceState.I.Picked.Count == 3,
            "Starter plus two round upgrades create exactly three history records");
        choices.ShowChoices(); cameras.MonitorOnButton();
        yield return null;
        Check(!IsChoiceOpen && cameras.cameraGos[0].activeInHierarchy, "Consumed final choice cannot reopen the monitor");
        Capture("demo-three-upgrades");
        yield return VerifyChoiceDrawer(true);

        var previous = score;
        runTiming.firstRunSeconds = score.RunElapsedSeconds;
        Object.FindFirstObjectByType<KHS_Script_ResetController>().GameResetFunc();
        yield return WaitFor(() => KHS_Script_ScoreManager.Instance != null && KHS_Script_ScoreManager.Instance != previous,
            "Real retry action reloads score and run state");
        yield return null; yield return null;
        BindGame();
        yield return VerifyRoundBanner(1, "-retry");
        yield return WaitFor(() => IsChoiceOpen, "Retry opens its new starter without replaying intro");
        yield return new WaitForSecondsRealtime(2.2f);
        Check(BallARetroDemoRun.Current.PicksTaken == 0 && CJS_Script_ChoiceState.I.Picked.Count == 0
            && BallARetroDemoRun.Current.ChargePaidTotal == 0, "Retry has clean choices and contributions");
        Check(!FindDrawer().IsOpen, "Retry closes previously opened upgrade history");
        var flipper = Object.FindFirstObjectByType<KHS_Script_FliperController>();
        int originalFlips = flipper.fliper_Count;
        int originalRoundFlips = (int)Read(flipper, "fliper_Inital");
        yield return Pick(6, 1);
        Check(flipper.fliper_Count == originalFlips + 5 && (int)Read(flipper, "fliper_Inital") == originalRoundFlips + 5,
            "Existing flipper support applies once to current and future rounds through actual card and manager");
        yield return new WaitForSecondsRealtime(4);
        Check(retrySignals == 1 && !IsChoiceOpen && BallARetroDemoRun.Current.PicksTaken == 1,
            "A single retry notification starts one banner and starter without reopening either");
        Capture("demo-retry-resumed");
        yield return VerifyBonusEmergencyRecovery();
        yield return VerifyPlinkoRound();
        yield return VerifyEmergencyRecovery();
        yield return CaptureFailureResult();
    }
    IEnumerator CaptureFailureResult()
    {
        // Follow the same public exhaustion/end path as real ball-out events.
        // No score/state assignment, direct panel activation or mock submission.
        score.HandleBallOut(ball);
        Check(ball.GetBallCount() == 1 && !score.HasEnded, "First public drain preserves the demo run");
        score.HandleBallOut(ball);
        Check(score.HasEnded && !score.IsClearResult, "Second public drain triggers the actual failure ending");
        double finalRunSeconds = score.RunElapsedSeconds;
        runTiming.finalRunSeconds = finalRunSeconds;
        runTiming.globalSecondsAtFinish = Time.timeAsDouble;
        runTiming.sceneElapsedAtFinish = Time.timeAsDouble - gameSceneLoadedAt;
        CheckRunClockMatchesScene("Final duration before ending sequence", finalRunSeconds);
        yield return WaitFor(() => (string)Read(PSH_Script_DialogueUI.Instance, "currentCutsceneId") == "Ending2",
            "Actual failure sequence reaches its ending dialogue");
        PSH_Script_DialogueUI.Instance.SkipDialogue();
        yield return WaitFor(() => Object.FindObjectsByType<BallARetroDemoPresentation>(FindObjectsSortMode.None)
            .Any(p => p.name == "DemoResult"), "Ending completion opens the actual demo result presentation");
        yield return new WaitForSecondsRealtime(.5f);
        var result = Object.FindObjectsByType<BallARetroDemoPresentation>(FindObjectsSortMode.None).Single(p => p.name == "DemoResult");
        var labels = result.GetComponentsInChildren<TMPro.TMP_Text>();
        foreach (string label in new[] { "ChargeContribution", "LastBallContribution", "PersonalBest", "SubmissionStatus" })
            Check(labels.Any(t => t.name == label && !string.IsNullOrWhiteSpace(t.text) && !t.text.StartsWith("Demo_")),
                "Actual result has localized " + label);
        Check(result.transform.Find("Image_RankOpen").GetComponent<Button>().isActiveAndEnabled,
            "Actual result retains its authored ranking button");
        var director = Object.FindFirstObjectByType<PSH_Script_GameOverSequenceDirector>();
        Check(((Button)Read(director, "resetBtn")).isActiveAndEnabled && ((Button)Read(director, "resetBtn")).interactable,
            "Actual result retry button is enabled after ending dialogue");
        Check(BallARetroPersonalRecordStore.Read(string.Empty, "Classic", 1).Length == 1 && !SteamManager.Initialized,
            "Result saves audit-only personal best without initializing Steam");
        runTiming.globalSecondsAfterEnding = Time.timeAsDouble;
        Check(runTiming.globalSecondsAfterEnding > runTiming.globalSecondsAtFinish + 1,
            "The real glitch and ending advance the global scaled clock after the run ends");
        Check(Math.Abs(score.RunElapsedSeconds - finalRunSeconds) < .000001,
            "Final run duration stays frozen throughout the real ending sequence");
        var finalInfo = Object.FindFirstObjectByType<KHS_Script_UIToFinal>(FindObjectsInactive.Include);
        Check(finalInfo != null, "Actual result contains its authored minutes and seconds presenter");
        CheckFinalDurationText(finalInfo, finalRunSeconds);
        finalInfo.enabled = false;
        finalInfo.enabled = true;
        CheckFinalDurationText(finalInfo, finalRunSeconds);
        Check(finalRunSeconds + 1 < runTiming.globalSecondsAtFinish,
            "Displayed result excludes time accumulated before this game scene loaded");
        Canvas.ForceUpdateCanvases();
        Check(result.GetComponentInParent<Canvas>().rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay,
            "Actual result root remains ScreenSpaceOverlay and ignores world geometry depth");
        string nativePath = Path.Combine(output, "demo-failure-result-native.png");
        ScreenCapture.CaptureScreenshot(nativePath);
        float nativeDeadline = Time.realtimeSinceStartup + 3;
        while (!File.Exists(nativePath) && Time.realtimeSinceStartup < nativeDeadline) yield return null;
        yield return new WaitForSecondsRealtime(.2f);
        File.WriteAllText(Path.Combine(output, "native-capture.json"), JsonUtility.ToJson(new NativeCaptureState {
            written = File.Exists(nativePath), note = "CaptureScreenshot requested with original rootCanvas Overlay; batch editor may not provide a Game View framebuffer."
        }, true));
        Capture("demo-failure-result");
    }
    IEnumerator VerifyIntroMenuCursor()
    {
        var dialogue = PSH_Script_DialogueUI.Instance;
        var settings = Object.FindFirstObjectByType<PSH_Script_SettingController>();
        Check(dialogue != null && settings != null, "First intro has its real dialogue and settings controllers");
        RecordIntroMenuFrame("before-startup-menu", dialogue);
        // Exercise the authored unscaled eye/camera sequence, without calling
        // Play or setting cursor/private dialogue state in the test fixture.
        Check(Read(dialogue, "currentCutsceneId") == null && !Cursor.visible,
            "Startup settings opens before dialogue while the gameplay cursor is still hidden");
        settings.ToggleMenu(); // Same entry point used by Update's Escape key.
        RecordIntroMenuFrame("startup-menu-open", dialogue);
        Check(PSH_Script_SettingController.IsMenuOpen && Cursor.visible
            && Cursor.lockState == CursorLockMode.None && Time.timeScale == 0f,
            "Startup Escape opens a usable paused settings menu");
        yield return WaitFor(() => IntroIsActive(dialogue),
            "Normal first-run intro starts through its unscaled sequence behind settings");
        RecordIntroMenuFrame("intro-started-behind-menu", dialogue);
        Check(PSH_Script_SettingController.IsMenuOpen && Time.timeScale == 0f,
            "Dialogue starts without dismissing settings or resuming physics");
        settings.ToggleMenu();
        CheckIntroCursor(dialogue, "startup-escape-close-same-frame");
        yield return null;
        CheckIntroCursor(dialogue, "startup-escape-close-next-frame");

        // Progress using the actual panel's pointer handler so subsequent menu
        // cycles occur during a later dialogue line, not a synthetic Play call.
        var panel = (GameObject)Read(dialogue, "currentActivePanel");
        var eventSystem = EventSystem.current;
        Check(panel != null && eventSystem != null,
            "Intro has its authored panel and active EventSystem for pointer interaction");
        var pointer = new PointerEventData(eventSystem) { button = PointerEventData.InputButton.Left };
        int initialLine = (int)Read(dialogue, "idx");
        if ((bool)Read(dialogue, "isTyping"))
        {
            Check(ExecuteEvents.Execute(panel, pointer, ExecuteEvents.pointerClickHandler),
                "Actual dialogue panel handler accepts the click that completes typing");
            Check((int)Read(dialogue, "idx") == initialLine,
                "Completing dialogue typing does not skip the current line");
            yield return null;
        }
        Check(ExecuteEvents.Execute(panel, pointer, ExecuteEvents.pointerClickHandler),
            "Actual dialogue panel handler accepts the next-line click");
        Check(IntroIsActive(dialogue) && (int)Read(dialogue, "idx") == initialLine + 1,
            "Intro advances exactly one line before repeated menu interactions");
        yield return null;
        for (int cycle = 1; cycle <= 3; cycle++)
        {
            settings.ToggleMenu();
            yield return null;
            Check(PSH_Script_SettingController.IsMenuOpen && Cursor.visible
                && Cursor.lockState == CursorLockMode.None && Time.timeScale == 0f,
                "Mid-intro Escape menu remains usable in cycle " + cycle);
            settings.ToggleMenu();
            CheckIntroCursor(dialogue, "mid-intro-escape-" + cycle + "-same-frame");
            yield return null;
            CheckIntroCursor(dialogue, "mid-intro-escape-" + cycle + "-next-frame");
        }

        settings.ToggleMenu();
        yield return null;
        var close = settings.panelSetting.GetComponentsInChildren<Button>(true)
            .SingleOrDefault(button => HasSerializedCallback(button, settings, "CloseMenu"));
        Check(close != null, "Authored settings close button is serialized to this controller's CloseMenu");
        RaycastClick(close, "Mid-intro settings close button");
        CheckIntroCursor(dialogue, "mid-intro-close-button-same-frame");
        yield return null;
        CheckIntroCursor(dialogue, "mid-intro-close-button-next-frame");
        Check((int)Read(dialogue, "idx") == initialLine + 1,
            "Settings close clicks never leak through to advance the dialogue");
        var skip = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .SingleOrDefault(button => HasSerializedCallback(button, dialogue, "SkipDialogue"));
        Check(skip != null, "Visible intro skip button is serialized to the actual dialogue controller");
        RaycastClick(skip, "Intro skip button after settings closes");
        RecordIntroMenuFrame("after-authored-skip-button", dialogue);
        Check(Read(dialogue, "currentCutsceneId") == null && !PSH_Script_SettingController.IsMenuOpen,
            "Authored skip button completes intro after all settings interactions");
        // Do not yield here: the caller observes the actual round-one banner
        // immediately, retaining the original startup and choice assertions.
    }
    static bool IntroIsActive(PSH_Script_DialogueUI dialogue)
        => (string)Read(dialogue, "currentCutsceneId") == "Intro"
            && Read(dialogue, "currentActivePanel") is GameObject panel && panel.activeInHierarchy
            && (int)Read(dialogue, "idx") >= 0;
    void RecordIntroMenuFrame(string stage, PSH_Script_DialogueUI dialogue)
    {
        introMenuFrames.Add(new IntroMenuFrame {
            stage = stage, frame = Time.frameCount, cutscene = (string)Read(dialogue, "currentCutsceneId"),
            dialogueLine = (int)Read(dialogue, "idx"), timeScale = Time.timeScale,
            menuOpen = PSH_Script_SettingController.IsMenuOpen, cursorVisible = Cursor.visible,
            cursorLock = Cursor.lockState.ToString(),
            dialoguePanelActive = Read(dialogue, "currentActivePanel") is GameObject panel && panel.activeInHierarchy
        });
        // Persist before each assertion, including a failing baseline frame.
        File.WriteAllText(Path.Combine(output, "intro-settings-cursor-frames.json"),
            JsonUtility.ToJson(new IntroMenuEvidence { frames = introMenuFrames.ToArray() }, true));
    }
    void CheckIntroCursor(PSH_Script_DialogueUI dialogue, string stage)
    {
        RecordIntroMenuFrame(stage, dialogue);
        Check(IntroIsActive(dialogue) && !PSH_Script_SettingController.IsMenuOpen
            && Cursor.visible && Cursor.lockState == CursorLockMode.None && Time.timeScale == 0f,
            stage + ": active intro retains visible unlocked pointer and paused physics after settings closes"
                + " (visible=" + Cursor.visible + ", lock=" + Cursor.lockState + ", timeScale=" + Time.timeScale + ")");
    }
    static bool HasSerializedCallback(Button button, Object target, string method)
        => Enumerable.Range(0, button.onClick.GetPersistentEventCount()).Any(index =>
            button.onClick.GetPersistentTarget(index) == target && button.onClick.GetPersistentMethodName(index) == method);
    void RaycastClick(Button button, string label)
    {
        Check(button.isActiveAndEnabled && button.IsInteractable(), label + " is active and interactable");
        Canvas.ForceUpdateCanvases();
        var eventSystem = EventSystem.current;
        var raycaster = button.GetComponentInParent<GraphicRaycaster>();
        Check(eventSystem != null && raycaster != null, label + " has its actual EventSystem and GraphicRaycaster");
        var rect = (RectTransform)button.transform;
        var pointer = new PointerEventData(eventSystem) {
            position = RectTransformUtility.WorldToScreenPoint(raycaster.eventCamera, rect.TransformPoint(rect.rect.center)),
            button = PointerEventData.InputButton.Left
        };
        var hits = new List<RaycastResult>();
        eventSystem.RaycastAll(pointer, hits);
        Check(hits.Count > 0, label + " receives a real screen-space UI raycast at " + pointer.position);
        Check(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == button.gameObject,
            label + " is the top clickable hit (actual=" + hits[0].gameObject.name + ")");
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
    }

    void BindGame()
    {
        score = Object.FindFirstObjectByType<KHS_Script_ScoreManager>();
        ball = Object.FindFirstObjectByType<YJ_Script_BallController>();
        cameras = Object.FindFirstObjectByType<KHS_Script_CameraManager>();
        choices = Object.FindFirstObjectByType<CJS_Script_ChoiceUIController>(FindObjectsInactive.Include);
        Check(score && ball && cameras && choices, "Game scene contains actual score, ball, cameras and choice controller");
        CheckRunClockMatchesScene("Run " + gameLoads + " timer after actual scene load", score.RunElapsedSeconds);
        if (gameLoads > 1)
        {
            runTiming.retrySecondsAtBind = score.RunElapsedSeconds;
            runTiming.retrySceneLoadedAt = gameSceneLoadedAt;
            Check(runTiming.firstRunSeconds > score.RunElapsedSeconds + 1,
                "Actual retry creates a fresh timer instead of carrying over the previous run");
        }
        ball.GetComponent<Rigidbody>().isKinematic = true;
        content = (Transform)Read(choices, "content");
        Check((YJ_Script_BallController)Read(choices, "ballCon") == ball
            && (KHS_Script_CameraManager)Read(choices, "camManager") == cameras
            && Read(choices, "rollerBehaviour") is CJS_Script_ChoiceRoller && Read(choices, "cardPrefab") != null,
            "Choice prefab references resolve to this scene's actual actors");
        var generator = Object.FindFirstObjectByType<KHS_Script_RogueLikeGenerate>(FindObjectsInactive.Include);
        Check(generator != null, "Game scene contains the authored round-choice button");
        var button = generator.GetComponent<Button>();
        var callbacks = Enumerable.Range(0, button.onClick.GetPersistentEventCount()).Select(button.onClick.GetPersistentMethodName).ToArray();
        Check(callbacks.Contains("ShowChoices") && callbacks.Contains("MonitorOnButton"),
            "Authored next-round button has both serialized UI and camera callbacks");
    }

    Camera[] ViewCameras()
    {
        var managed = cameras.cameraGos.Where(go => go != null).Select(go => go.GetComponent<Camera>());
        var floors = Object.FindObjectsByType<CJS_Script_CameraSwitcher>(FindObjectsSortMode.None)
            .Select(switcher => switcher.mazeCam);
        return managed.Concat(floors).Where(camera => camera != null).Distinct().ToArray();
    }

    Camera ActiveViewCamera() => ViewCameras().Single(camera => camera.isActiveAndEnabled);

    IEnumerator EnterBonusPortal(int cameraIndex)
    {
        var portal = Object.FindObjectsByType<KHS_Script_PortalController>(FindObjectsSortMode.None)
            .FirstOrDefault(candidate => (int)Read(candidate, "portalIndex") == cameraIndex
                && Read(candidate, "exitPortal") != null && candidate.isActivated
                && (int)Read(candidate, "activationCount") != 0);
        Check(portal != null, "Authored portal exists for bonus camera " + cameraIndex);
        portal.SendMessage("OnTriggerEnter", ball.GetComponent<Collider>());
        Check(!ball.gameObject.activeSelf, "Actual portal hides the ball during its transfer");
        yield return WaitFor(() => ball.gameObject.activeInHierarchy && !ball.GetComponent<Rigidbody>().isKinematic,
            "Actual portal completes its transfer to bonus map " + cameraIndex, 5);
        ball.GetComponent<Rigidbody>().isKinematic = true;
        Check(ActiveViewCamera() == cameras.cameraGos[cameraIndex].GetComponent<Camera>(),
            "Portal selected only its authored bonus camera " + cameraIndex);
    }

    void CheckBonusBallUnchanged(string stage, Vector3 position, Transform parent)
    {
        Check(ball.gameObject.activeInHierarchy && ball.transform.parent == parent
            && Vector3.Distance(ball.transform.position, position) < .001f,
            stage + ": round presentation preserves the same visible ball, map position and parent"
                + " [expected=" + position.ToString("F4") + ", actual=" + ball.transform.position.ToString("F4")
                + ", expected parent=" + (parent != null ? parent.name : "none")
                + ", actual parent=" + (ball.transform.parent != null ? ball.transform.parent.name : "none")
                + ", active=" + ball.gameObject.activeInHierarchy + "]");
        Check(Object.FindObjectsByType<YJ_Script_BallController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1,
            stage + ": round presentation never duplicates the gameplay ball");
    }

    IEnumerator VerifyRouletteChoiceReturn(int selectedId, int expectedRound)
    {
        var wheel = Object.FindFirstObjectByType<YJ_Script_RoulettePhysicsController>();
        var returnTrigger = (KHS_Script_PlincoFunction)Read(wheel, "returnTrigger");
        Check(returnTrigger != null && returnTrigger.ScoreMulti_Response() == 1,
            "Actual roulette references its own settled-result return trigger");
        var exit = (KHS_Script_PortalController)Read(returnTrigger, "portalCon");
        Check(exit != null && exit.name == "Portal_E(ExitOnly)",
            "Roulette result return is wired to the authored main-table exit");
        var body = ball.GetComponent<Rigidbody>();
        Camera mainCamera = cameras.cameraGos[0].GetComponent<Camera>();
        int settledScore = score.curScore, ballCredits = ball.GetBallCount();
        bool resumeObserved = false, resumedDynamic = false, resumedOnMain = false;
        Vector3 resumedPosition = Vector3.zero;
        Action holdAfterResume = () => {
            resumeObserved = true;
            resumedDynamic = !body.isKinematic;
            resumedOnMain = mainCamera.isActiveAndEnabled && Time.timeScale == 1;
            resumedPosition = ball.transform.position;
            // Observe the real physics restoration first, then hold the ball for
            // the stale-coroutine audit so ordinary bumper/drain contacts cannot
            // alter the score or ball credits under test.
            body.isKinematic = true;
        };
        rouletteReturnFrameSamples = rouletteRevisitFrames = rouletteEarlyResumeFrames = 0;
        observeRouletteReturn = true;
        KHS_Script_CameraManager.RoundStartEvt += holdAfterResume;
        try
        {
            yield return Pick(selectedId, expectedRound, mainCamera, () => {
                Check(Time.timeScale == 0 && ActiveViewCamera() == cameras.cameraGos[2].GetComponent<Camera>(),
                    "Roulette transfer occurs behind the choice camera while gameplay remains paused");
                Check(ball.gameObject.activeInHierarchy && !body.isKinematic
                    && ball.transform.parent == (Transform)Read(ball, "originParent")
                    && (body.constraints & RigidbodyConstraints.FreezePositionY) != 0
                    && Vector3.Distance(ball.transform.position, exit.transform.position) < .001f,
                    "Settled roulette returns the same visible ball to the main exit with parent and 2D physics restored");
                Vector2 speeds = (Vector2)Read(returnTrigger, "randomSpeedRange");
                Check(body.linearVelocity.magnitude >= speeds.x - .01f
                    && body.linearVelocity.magnitude <= speeds.y + .01f && !exit.isActivated,
                    "Roulette return preserves authored ejection speed and portal re-entry cooldown");
                Check(score.curScore == settledScore && ball.GetBallCount() == ballCredits,
                    "Immediate roulette return awards no second result and consumes no ball credit");
            });
            Check(resumeObserved && resumedDynamic && resumedOnMain
                && Vector3.Distance(resumedPosition, exit.transform.position) < .01f,
                "Gameplay resumes with a dynamic ball at the main exit only after the main camera arrives");
            // The old result coroutine would hide its plate two scaled seconds
            // after resuming. Leave enough time to detect that stale continuation.
            yield return new WaitForSeconds(2.3f);
            Check(wheel.GetComponent<MeshRenderer>().enabled && wheel.GetComponent<MeshCollider>().enabled
                && ((MeshRenderer)Read(wheel, "numberRenderer")).enabled
                && !(bool)Read(wheel, "isSlowingDown") && Read(wheel, "capturedBall") == null,
                "Completed roulette stays reset with its plate restored and no delayed release left running");
            Check(rouletteReturnFrameSamples > 0 && rouletteRevisitFrames == 0 && rouletteEarlyResumeFrames == 0,
                "Roulette choice return never revisits the bonus camera or resumes before main arrival across "
                    + rouletteReturnFrameSamples + " Update/LateUpdate samples");
            Check(score.curScore == settledScore && ball.GetBallCount() == ballCredits && !score.HasEnded,
                "Settled roulette score and ball credits remain unchanged after the old release deadline");
            Check(Object.FindObjectsByType<YJ_Script_BallController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1,
                "Roulette main-table return never duplicates the gameplay ball");
            Capture("demo-roulette-direct-main-return");
        }
        finally
        {
            observeRouletteReturn = false;
            KHS_Script_CameraManager.RoundStartEvt -= holdAfterResume;
        }
    }

    IEnumerator VerifyPlinkoRound()
    {
        int bannerBeforeScoring = roundBannerSerial;
        yield return EnterBonusPortal(1);
        var plinko = Object.FindObjectsByType<KHS_Script_PlincoFunction>(FindObjectsSortMode.None)
            .Where(slot => Read(slot, "portalCon") != null).OrderByDescending(slot => slot.ScoreMulti_Response()).First();
        Check(plinko.ScoreMulti_Response() > 1, "Actual Plinko has a multiplying exit slot");
        Camera bonusCamera = cameras.cameraGos[1].GetComponent<Camera>();
        ball.transform.position = plinko.transform.position;
        Vector3 position = ball.transform.position;
        Transform parent = ball.transform.parent;
        // Prepare a legitimate current score; only the authored delayed multiplier
        // may cross the goal and start this round transition.
        int beforeMultiplier = Mathf.CeilToInt((float)score.targetScore / plinko.ScoreMulti_Response());
        score.AddScore(Mathf.Max(0, beforeMultiplier - score.curScore));
        Check(score.RoundRespone() == 1 && score.curScore < score.targetScore,
            "Plinko preliminary score remains below the goal");
        plinko.SendMessage("OnTriggerEnter", ball.GetComponent<Collider>());
        yield return VerifyRoundBanner(2, "-plinko", bonusCamera);
        Check(roundBannerSerial == bannerBeforeScoring + 1, "Plinko scoring opens exactly one new round banner");
        CheckBonusBallUnchanged("Plinko banner", position, parent);
        yield return WaitFor(() => score.RoundRespone() == 2 && IsChoiceOpen,
            "Actual Plinko multiplier reaches the round-two choice");
        yield return new WaitForSecondsRealtime(2.2f);
        CheckChoiceView("Plinko round two");
        CheckBonusBallUnchanged("Plinko choice", position, parent);
        int selectedId = ((List<CJS_Script_ChoiceCard>)Read(choices, "liveCards"))
            .Select(card => ((CJS_ChoiceData)Read(card, "data")).funcIdx).First(id => id != 8);
        yield return Pick(selectedId, 2, bonusCamera);
        CheckBonusBallUnchanged("Plinko resumed", position, parent);
        var returnPortal = (KHS_Script_PortalController)Read(plinko, "portalCon");
        yield return WaitFor(() => Vector3.Distance(ball.transform.position, position) > 1
            && ActiveViewCamera() == cameras.cameraGos[0].GetComponent<Camera>(),
            "Plinko resumes its pending transfer and naturally returns to the main table", 6);
        Check(ball.gameObject.activeInHierarchy && !ball.GetComponent<Rigidbody>().isKinematic
            && Vector3.Distance(ball.transform.position, returnPortal.transform.position) < 1,
            "Plinko returns the same active dynamic ball at its authored main-table portal");
        ball.GetComponent<Rigidbody>().isKinematic = true;
        Check(ball.GetBallCount() == 2 && !score.HasEnded,
            "Plinko round and return do not consume an extra ball or end the run");
        Capture("demo-plinko-natural-return");
    }

    IEnumerator VerifyBonusEmergencyRecovery()
    {
        Check(score.curScore == 0 && score.RoundRespone() == 1,
            "Bonus recovery starts with an untouched real run so normal zero-point settlements cannot cross a round");
        var recovery = YJ_Script_BallRecoveryController.Current;
        var body = ball.GetComponent<Rigidbody>();
        foreach (int cameraIndex in new[] { 1, 3 })
        {
            string board = cameraIndex == 1 ? "Plinko" : "Roulette";
            yield return EnterBonusPortal(cameraIndex);
            yield return ConfineBonusBall(board);
            Check(recovery.CanRequestRecovery,
                board + ": a free dynamic ball is eligible before a normal settlement takes ownership");
            int samples = 0;
            bool stayedProtected = true, sawMainBeforeTransfer = false;
            float began = Time.time;
            Vector3 confinement = body.position;
            if (cameraIndex == 1)
            {
                var slot = Object.FindObjectsByType<KHS_Script_PlincoFunction>(FindObjectsSortMode.None)
                    .Where(candidate => Read(candidate, "portalCon") != null)
                    .OrderByDescending(candidate => candidate.ScoreMulti_Response()).First();
                Check(slot.ScoreMulti_Response() > 1, "Plinko protection uses an authored multiplying slot");
                slot.SendMessage("OnTriggerEnter", ball.GetComponent<Collider>());
                Check(slot.IsSettlementInProgress && !recovery.RequestConfirmation(),
                    "Plinko's actual settlement rejects manual recovery immediately");
                float deadline = Time.realtimeSinceStartup + 7;
                while (slot.IsSettlementInProgress && Time.realtimeSinceStartup < deadline)
                {
                    samples++;
                    stayedProtected &= !recovery.CanRequestRecovery && !recovery.IsConfirmationOpen && Time.timeScale == 1;
                    if (ActiveViewCamera() == cameras.cameraGos[0].GetComponent<Camera>()
                        && Vector3.Distance(body.position, confinement) < .01f)
                        sawMainBeforeTransfer = true;
                    yield return null;
                }
                Check(!slot.IsSettlementInProgress && Time.time - began >= 3.9f && samples > 0 && stayedProtected,
                    "Plinko's full four-second multiply/return sequence remains unpaused and protected across " + samples + " frames");
                Check(sawMainBeforeTransfer,
                    "Plinko remains protected during the main-camera window before its ball is actually transferred");
                Check(ActiveViewCamera() == cameras.cameraGos[0].GetComponent<Camera>() && !body.isKinematic,
                    "Normal Plinko settlement still returns its dynamic ball and main view");
                body.isKinematic = true;
                yield return new WaitForSeconds(2.1f);
                yield return EnterBonusPortal(cameraIndex);
                yield return ConfineBonusBall(board);
            }
            else
            {
                var wheel = Object.FindFirstObjectByType<YJ_Script_RoulettePhysicsController>();
                wheel.StartStopSequence(ball);
                wheel.UpdateCurrentSlot(0);
                Check(wheel.IsSequenceInProgress && !recovery.RequestConfirmation(),
                    "Roulette's actual stop sequence rejects manual recovery immediately");
                float deadline = Time.realtimeSinceStartup + 16;
                while (wheel.IsSequenceInProgress && Time.realtimeSinceStartup < deadline)
                {
                    samples++;
                    stayedProtected &= !recovery.CanRequestRecovery && !recovery.IsConfirmationOpen && Time.timeScale == 1;
                    yield return null;
                }
                Check(!wheel.IsSequenceInProgress && Time.time - began >= 11.9f && samples > 0 && stayedProtected,
                    "Roulette's twelve-second slowdown/result/hidden-plate sequence exceeds the stuck timeout without interruption across " + samples + " frames");
                Check(wheel.GetComponent<MeshRenderer>().enabled && wheel.GetComponent<MeshCollider>().enabled,
                    "Normal roulette restores its plate before recovery monitoring resumes");
            }
            Check(score.curScore == 0 && ball.GetBallCount() == 2,
                board + ": normal zero-point settlement preserves the run before confinement testing");
            yield return RecoverConfinedBonus(cameraIndex, true);
            // Re-enter through the real portal after the recovery and its stale-
            // callback window. The same run and same ball must remain reusable.
            yield return EnterBonusPortal(cameraIndex);
            yield return ConfineBonusBall(board);
            Check(recovery.CanRequestRecovery, board + ": the same bonus portal supports a fresh visit after rescue");
            yield return RecoverConfinedBonus(cameraIndex, false);
        }
    }

    IEnumerator ConfineBonusBall(string board)
    {
        var body = ball.GetComponent<Rigidbody>();
        var ownCollider = ball.GetComponent<SphereCollider>();
        Vector3 entry = body.position, position = entry;
        bool found = false;
        // Confinement is simulated in clear space above this actual bonus entry,
        // away from scoring sensors. Normal callbacks are exercised separately.
        for (int height = 2; height <= 8 && !found; height++)
        {
            position = entry + Vector3.up * height;
            found = Physics.OverlapSphere(position, .3f, Physics.AllLayers, QueryTriggerInteraction.Collide)
                .All(hit => hit.attachedRigidbody == body || (hit.isTrigger && hit.GetComponent<Volume>() != null));
        }
        Check(found && ownCollider != null && ownCollider.enabled, board + ": found an unobstructed bonus-space confinement fixture");
        ball.SetControlMode(YJ_Script_BallController.ControlMode.Pinball);
        body.isKinematic = false;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        ball.transform.position = position;
        body.position = position;
        body.constraints = RigidbodyConstraints.FreezeAll;
        Physics.SyncTransforms();
        var plunger = Object.FindFirstObjectByType<KHS_Script_PlungerController>();
        if (plunger.isBallReady) plunger.SendMessage("OnTriggerExit", ownCollider);
        yield return new WaitForFixedUpdate();
        Check(Vector3.Distance(body.position, position) < .001f && !body.isKinematic,
            board + ": actual dynamic confinement is stable after a physics step");
    }

    IEnumerator RecoverConfinedBonus(int cameraIndex, bool automatic)
    {
        string board = cameraIndex == 1 ? "Plinko" : "Roulette";
        string capture = "demo-" + board.ToLowerInvariant() + "-rescue";
        var recovery = YJ_Script_BallRecoveryController.Current;
        var settings = Object.FindFirstObjectByType<PSH_Script_SettingController>();
        var flippers = Object.FindFirstObjectByType<KHS_Script_FliperController>();
        var body = ball.GetComponent<Rigidbody>();
        Vector3 trappedPosition = body.position;
        int beforeScore = score.curScore, beforeCredits = ball.GetBallCount(), beforeFlips = flippers.fliper_Count;
        int returnEvents = 0;
        Action returned = () => returnEvents++;
        KHS_Script_PlincoFunction.ReturnPortalEvt += returned;
        try
        {
            if (automatic)
            {
                float began = Time.time;
                int samples = 0;
                while (Time.time - began < 9.4f && !recovery.IsConfirmationOpen)
                { samples++; yield return null; }
                Check(samples > 0 && !recovery.IsConfirmationOpen,
                    board + ": a fresh stuck countdown remains closed for 9.4 seconds after normal presentation ends");
                yield return WaitFor(() => recovery.IsConfirmationOpen,
                    board + ": ten seconds of real confinement opens automatic recovery", 4);
                Check(Time.timeScale == 0 && Cursor.visible && Cursor.lockState == CursorLockMode.None
                    && ActiveViewCamera() == cameras.cameraGos[cameraIndex].GetComponent<Camera>(),
                    board + ": automatic confirmation pauses the same bonus view and exposes the pointer");
                yield return CaptureRecoveryNative(capture + "-confirmation");
                Capture(capture + "-confirmation");
                var automaticPanel = Object.FindFirstObjectByType<PSH_Script_BallRescuePanel>();
                automaticPanel.GetComponentsInChildren<Button>().Single(button => button.name == "Cancel").onClick.Invoke();
                Check(!recovery.IsConfirmationOpen && Time.timeScale == 1 && !Cursor.visible
                    && ActiveViewCamera() == cameras.cameraGos[cameraIndex].GetComponent<Camera>()
                    && Vector3.Distance(body.position, trappedPosition) < .001f && returnEvents == 0,
                    board + ": cancelling automatic recovery preserves its ball, camera and bonus ownership");
            }
            settings.ToggleMenu();
            var emergency = settings.panelSetting.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == "Button_EmergencyRescue");
            Check(PSH_Script_SettingController.IsMenuOpen && emergency.interactable,
                board + ": the actual ESC menu enables emergency recovery for its free ball");
            emergency.onClick.Invoke();
            Check(recovery.IsConfirmationOpen, board + ": the actual emergency button opens the confirmation");
            var panel = Object.FindFirstObjectByType<PSH_Script_BallRescuePanel>();
            var cancel = panel.GetComponentsInChildren<Button>().Single(button => button.name == "Cancel");
            var confirm = panel.GetComponentsInChildren<Button>().Single(button => button.name == "Confirm");
            cancel.onClick.Invoke();
            Check(!recovery.IsConfirmationOpen && PSH_Script_SettingController.IsMenuOpen
                && Time.timeScale == 0 && Cursor.visible && returnEvents == 0
                && Vector3.Distance(body.position, trappedPosition) < .001f,
                board + ": cancelling manual recovery keeps the original ESC menu paused and leaves its ball untouched");
            emergency.onClick.Invoke();
            confirm.onClick.Invoke();
            Check(!recovery.IsConfirmationOpen && !PSH_Script_SettingController.IsMenuOpen
                && Time.timeScale == 1 && !Cursor.visible && returnEvents == 1
                && ActiveViewCamera() == cameras.cameraGos[0].GetComponent<Camera>(),
                board + ": confirmed recovery publishes one return and resumes the main view immediately");
            Check(ball.gameObject.activeInHierarchy && !body.isKinematic
                && ball.transform.parent == (Transform)Read(ball, "originParent")
                && (body.constraints & RigidbodyConstraints.FreezePositionY) == 0
                && Vector3.Distance(body.position, new Vector3(0, 1.1f, 4.5f)) < .001f && body.linearVelocity.y < 0,
                board + ": the original ball starts a real fall at the safe main-table point");
            yield return WaitFor(() => (body.constraints & RigidbodyConstraints.FreezePositionY) != 0
                && Mathf.Abs(body.position.y - .25f) < .01f,
                board + ": recovered ball physically lands and restores its pinball plane", 4);
            Check(!body.isKinematic && ball.CanAutoRescue, board + ": landing restores live pinball physics");
            body.isKinematic = true;
            Check(score.curScore == beforeScore && ball.GetBallCount() == beforeCredits && flippers.fliper_Count == beforeFlips,
                board + ": recovery and landing preserve score, credits and flipper uses");
            var trackers = Object.FindObjectsByType<KHS_Script_CameraRoulette>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Check(trackers.All(tracker => !(bool)Read(tracker, "followInRoulette")),
                board + ": emergency return clears active and inactive bonus camera tracking");
            if (automatic)
            {
                Vector3 landedPosition = body.position;
                float until = Time.time + 20;
                bool clean = true;
                int samples = 0;
                while (Time.time < until)
                {
                    samples++;
                    clean &= returnEvents == 1 && score.curScore == beforeScore && ball.GetBallCount() == beforeCredits
                        && flippers.fliper_Count == beforeFlips && Vector3.Distance(body.position, landedPosition) < .001f
                        && ActiveViewCamera() == cameras.cameraGos[0].GetComponent<Camera>() && !recovery.IsConfirmationOpen;
                    yield return null;
                }
                Check(clean && samples > 0,
                    board + ": no stale score, teleport, return event or camera change occurs for twenty seconds across " + samples + " frames");
                yield return CaptureRecoveryNative(capture + "-after-drop");
                Capture(capture + "-after-drop");
            }
            Check(Object.FindObjectsByType<YJ_Script_BallController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1,
                board + ": emergency return never creates a duplicate ball");
        }
        finally { KHS_Script_PlincoFunction.ReturnPortalEvt -= returned; }
    }

    IEnumerator VerifyEmergencyRecovery()
    {
        var recovery = YJ_Script_BallRecoveryController.Current;
        var settings = Object.FindFirstObjectByType<PSH_Script_SettingController>();
        var plunger = Object.FindFirstObjectByType<KHS_Script_PlungerController>();
        var flippers = Object.FindFirstObjectByType<KHS_Script_FliperController>();
        Check(recovery != null && settings != null && plunger != null && flippers != null,
            "Actual game startup installs emergency recovery and its settings integration");
        var body = ball.GetComponent<Rigidbody>();
        Vector3 trappedPosition = new Vector3(0f, .25f, 4.5f);
        ball.SetControlMode(YJ_Script_BallController.ControlMode.Pinball);
        body.isKinematic = false;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        // BindGame held the kinematic body at its original Transform pose.
        // Teleport both representations before syncing this confinement fixture.
        ball.transform.position = trappedPosition;
        body.position = trappedPosition;
        // Constrain this fixture's body rather than editing the controller's
        // defaultConstraints: recovery must restore the real authored physics.
        body.constraints = RigidbodyConstraints.FreezeAll;
        Physics.SyncTransforms();
        yield return new WaitForFixedUpdate();
        Check(Vector3.Distance(body.position, trappedPosition) < .001f,
            "The confinement fixture is physically on the main table before observation");
        // Earlier portal tests deliberately supplied contacts instead of firing
        // a physical launch. The held ball is now outside the launch lane.
        if (plunger.isBallReady) plunger.SendMessage("OnTriggerExit", ball.GetComponent<Collider>());
        Check(ActiveViewCamera() == cameras.cameraGos[0].GetComponent<Camera>()
            && Time.timeScale == 1 && recovery.CanRequestRecovery,
            "A dynamic main-table ball outside the launch lane is eligible for emergency recovery");
        int startingScore = score.curScore, startingCredits = ball.GetBallCount(), startingFlips = flippers.fliper_Count;
        float observingStarted = Time.time;
        int earlySamples = 0;
        while (Time.time - observingStarted < 9.5f && !recovery.IsConfirmationOpen)
        {
            earlySamples++;
            yield return null;
        }
        Check(!recovery.IsConfirmationOpen && earlySamples > 0,
            "The real confinement countdown stays closed through 9.5 gameplay seconds across " + earlySamples + " frames");
        Check(Vector3.Distance(body.position, trappedPosition) < .001f,
            "The confined ball remains at its main-table fixture position throughout observation");
        var cancelEvidence = new RecoveryCancelEvidence { requestedFixturePosition = trappedPosition };
        float promptDeadline = Time.realtimeSinceStartup + 4;
        while (!recovery.IsConfirmationOpen && Time.realtimeSinceStartup < promptDeadline)
        {
            // Independent observation of the state immediately before the
            // real detector opens its modal; do not read its saved-state fields.
            cancelEvidence.positionBeforePrompt = body.position;
            cancelEvidence.timeScaleBeforePrompt = Time.timeScale;
            cancelEvidence.cursorVisibleBeforePrompt = Cursor.visible;
            cancelEvidence.cursorLockBeforePrompt = Cursor.lockState.ToString();
            yield return null;
        }
        Check(recovery.IsConfirmationOpen,
            "Ten seconds of real FixedUpdate confinement opens the recovery confirmation");
        Check(Time.timeScale == 0 && Cursor.visible && Cursor.lockState == CursorLockMode.None,
            "Automatic recovery confirmation pauses physics and exposes an unlocked pointer");
        var panel = Object.FindFirstObjectByType<PSH_Script_BallRescuePanel>();
        Check(panel != null && panel.GetComponent<Canvas>().renderMode == RenderMode.ScreenSpaceOverlay,
            "Recovery confirmation is an actual screen-space modal above gameplay");
        Button cancel = panel.GetComponentsInChildren<Button>(true).Single(button => button.name == "Cancel");
        Button confirm = panel.GetComponentsInChildren<Button>(true).Single(button => button.name == "Confirm");
        Check(cancel.isActiveAndEnabled && cancel.interactable && confirm.isActiveAndEnabled && confirm.interactable,
            "Automatic recovery offers usable cancel and move buttons");
        yield return CaptureRecoveryNative("demo-ball-rescue-confirmation");
        Capture("demo-ball-rescue-confirmation");
        cancelEvidence.positionBeforeCancel = body.position;
        cancel.onClick.Invoke();
        cancelEvidence.positionAfterCancel = body.position;
        cancelEvidence.timeScaleAfterCancel = Time.timeScale;
        cancelEvidence.cursorVisibleAfterCancel = Cursor.visible;
        cancelEvidence.cursorLockAfterCancel = Cursor.lockState.ToString();
        cancelEvidence.confirmationOpenAfterCancel = recovery.IsConfirmationOpen;
        File.WriteAllText(Path.Combine(output, "recovery-cancel-evidence.json"), JsonUtility.ToJson(cancelEvidence, true));
        Check(!recovery.IsConfirmationOpen,
            "Cancel closes the recovery confirmation [open=" + recovery.IsConfirmationOpen + "]");
        Check(Mathf.Approximately(Time.timeScale, cancelEvidence.timeScaleBeforePrompt),
            "Cancel restores the observed gameplay time scale [expected=" + cancelEvidence.timeScaleBeforePrompt + ", actual=" + Time.timeScale + "]");
        Check(Cursor.visible == cancelEvidence.cursorVisibleBeforePrompt
            && Cursor.lockState.ToString() == cancelEvidence.cursorLockBeforePrompt,
            "Cancel restores the observed pointer state [expected=" + cancelEvidence.cursorVisibleBeforePrompt + "/"
                + cancelEvidence.cursorLockBeforePrompt + ", actual=" + Cursor.visible + "/" + Cursor.lockState + "]");
        Check(Vector3.Distance(body.position, cancelEvidence.positionBeforeCancel) < .001f,
            "Cancel does not move the ball [before=" + cancelEvidence.positionBeforeCancel.ToString("F4")
                + ", after=" + body.position.ToString("F4") + ", original fixture=" + trappedPosition.ToString("F4") + "]");
        float dismissedAt = Time.time;
        int dismissedSamples = 0;
        while (Time.time - dismissedAt < 10.5f && !recovery.IsConfirmationOpen)
        {
            dismissedSamples++;
            yield return null;
        }
        Check(!recovery.IsConfirmationOpen && dismissedSamples > 0,
            "Declining rescue suppresses repeat prompts for the same stationary ball across " + dismissedSamples + " frames");
        settings.ToggleMenu();
        Check(PSH_Script_SettingController.IsMenuOpen && Time.timeScale == 0 && Cursor.visible,
            "The real ESC menu remains usable after declining automatic rescue");
        var emergency = settings.panelSetting.GetComponentsInChildren<Button>(true)
            .Single(button => button.name == "Button_EmergencyRescue");
        Check(emergency.isActiveAndEnabled && emergency.interactable,
            "ESC exposes an enabled emergency-rescue button for the stuck main-table ball");
        yield return CaptureRecoveryNative("demo-ball-rescue-menu");
        Capture("demo-ball-rescue-menu");
        emergency.onClick.Invoke();
        Check(recovery.IsConfirmationOpen && PSH_Script_SettingController.IsMenuOpen && Time.timeScale == 0,
            "The actual ESC emergency button opens recovery without dismissing the paused menu");
        confirm.onClick.Invoke();
        Check(!recovery.IsConfirmationOpen && !PSH_Script_SettingController.IsMenuOpen
            && Time.timeScale == 1 && !Cursor.visible && ActiveViewCamera() == cameras.cameraGos[0].GetComponent<Camera>(),
            "Confirming rescue closes both modals and restores main-table input");
        Check(ball.gameObject.activeInHierarchy && !body.isKinematic
            && (body.constraints & RigidbodyConstraints.FreezePositionY) == 0
            && Vector3.Distance(body.position, new Vector3(0f, 1.1f, 4.5f)) < .001f
            && body.linearVelocity.y < 0,
            "The same ball starts a real downward fall from the verified upper-table recovery point");
        Check(score.curScore == startingScore && ball.GetBallCount() == startingCredits && flippers.fliper_Count == startingFlips,
            "Recovery itself spends no score, ball credits or flipper uses");
        yield return WaitFor(() => (body.constraints & RigidbodyConstraints.FreezePositionY) != 0
            && Mathf.Abs(body.position.y - .25f) < .01f,
            "The recovered ball physically reaches Playfield and restores its authored pinball plane", 4);
        Check(!body.isKinematic && ball.CanAutoRescue && score.IsPlaying,
            "Landing restores a live pinball instead of leaving the recovered ball frozen or detached");
        body.isKinematic = true; // Subsequent ordinary contacts are outside this isolated recovery check.
        Check(score.curScore == startingScore && ball.GetBallCount() == startingCredits && flippers.fliper_Count == startingFlips,
            "The clear recovery drop leaves score and remaining resources unchanged through landing");
        yield return CaptureRecoveryNative("demo-ball-rescue-after-drop");
        Capture("demo-ball-rescue-after-drop");
    }

    IEnumerator CaptureRecoveryNative(string name)
    {
        if (!SessionState.GetBool("BallARetro.DemoAudit.NativeEditor", false)) yield break;
        // This capture must finish before Capture's explicitly labeled camera
        // fallback temporarily changes any Overlay canvas bindings.
        Canvas.ForceUpdateCanvases();
        yield return null;
        string path = Path.Combine(output, name + "-native.png");
        ScreenCapture.CaptureScreenshot(path);
        float deadline = Time.realtimeSinceStartup + 3;
        while (!File.Exists(path) && Time.realtimeSinceStartup < deadline) yield return null;
        yield return null;
        bool written = File.Exists(path) && new FileInfo(path).Length > 100;
        File.WriteAllText(Path.Combine(output, name + "-native-state.json"), JsonUtility.ToJson(new NativeCaptureState {
            written = written, note = "Native Game View screenshot with original Canvas modes and camera bindings; no capture-time conversion."
        }, true));
        Check(written, name + ": native Game View screenshot saved without changing Canvas render mode");
    }

    bool IsChoiceOpen => choices != null && (bool)Read(choices, "isOpen");
    PSH_Script_QuickChoiceOnOff FindDrawer()
        => Object.FindFirstObjectByType<PSH_Script_QuickChoiceOnOff>(FindObjectsInactive.Include);

    void CheckRunClockMatchesScene(string label, double actualSeconds)
    {
        double sceneSeconds = Time.timeAsDouble - gameSceneLoadedAt;
        // Start can occur one frame after sceneLoaded; allow that frame only.
        Check(actualSeconds >= 0 && actualSeconds <= sceneSeconds + .001
            && sceneSeconds - actualSeconds <= Time.maximumDeltaTime + .05,
            label + ": run=" + actualSeconds.ToString("F3") + "s, independent scene=" + sceneSeconds.ToString("F3") + "s");
    }

    void CheckFinalDurationText(KHS_Script_UIToFinal finalInfo, double finalRunSeconds)
    {
        var minutes = (TMPro.TMP_Text)Read(finalInfo, "timeMTmp");
        var seconds = (TMPro.TMP_Text)Read(finalInfo, "timeSTmp");
        int wholeSeconds = (int)Math.Floor(finalRunSeconds);
        Check(minutes != null && seconds != null
            && int.TryParse(minutes.text, out int displayedMinutes) && displayedMinutes == wholeSeconds / 60
            && int.TryParse(seconds.text, out int displayedSeconds) && displayedSeconds == wholeSeconds % 60,
            "Actual result minutes and seconds equal this run's frozen duration");
        runTiming.displayedMinutes = minutes.text;
        runTiming.displayedSeconds = seconds.text;
    }

    IEnumerator VerifyRoundBanner(int expectedRound, string suffix = "", Camera expectedCamera = null)
    {
        var banner = Object.FindFirstObjectByType<KHS_Script_UIImgFunc>();
        Check(banner != null, "Actual scene contains its round banner controller");
        var images = banner.GetComponentsInChildren<Image>(true)
            .Where(image => image.name.StartsWith("Image_Round", StringComparison.Ordinal)).ToArray();
        Check(images.Length == 3, "Authored banner contains the three round images");
        yield return WaitFor(() => images.Any(image => image.gameObject.activeInHierarchy),
            "Actual flow opens the round " + expectedRound + suffix + " banner");
        var active = images.Where(image => image.gameObject.activeInHierarchy).ToArray();
        string expectedName = "Image_Round" + expectedRound;
        Check(active.Length == 1 && active[0].name == expectedName,
            "Round " + expectedRound + suffix + " activates only " + expectedName);
        var material = active[0].material;
        var texture = material != null && material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
        Check(texture != null && texture.name == "Round_1920-732_" + expectedRound,
            "Round " + expectedRound + suffix + " uses its matching authored numeral texture");
        // Observe the real unscaled opening animation; never force the image or
        // score state to manufacture a screenshot of the expected round.
        yield return new WaitForSecondsRealtime(1.05f);
        Check(active[0].gameObject.activeInHierarchy
            && images.Count(image => image.gameObject.activeInHierarchy) == 1
            && material.HasProperty("_Progress") && material.GetFloat("_Progress") >= .99f,
            "Round " + expectedRound + suffix + " remains fully visible after its opening animation");
        if (expectedCamera != null)
        {
            Check(ActiveViewCamera() == expectedCamera && Time.timeScale == 0,
                "Round " + expectedRound + suffix + " retains its bonus camera with gameplay paused");
            Canvas bannerCanvas = active[0].canvas.rootCanvas;
            Check(bannerCanvas.isActiveAndEnabled && bannerCanvas.renderMode == RenderMode.ScreenSpaceCamera
                && bannerCanvas.worldCamera == expectedCamera,
                "Round " + expectedRound + suffix + " preserves authored compositing on the active bonus camera");
        }
        Capture("demo-round-" + expectedRound + suffix);
    }

    IEnumerator VerifyChoiceDrawer(bool fullLayout)
    {
        var drawer = FindDrawer();
        Check(drawer != null && !drawer.IsOpen, "Upgrade history starts closed during unobstructed gameplay");
        var bonusPanels = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(t => t.name == "BonusStatus").ToArray();
        Check(bonusPanels.Length == 1 && bonusPanels[0].GetComponentInParent<PSH_Script_QuickChoiceOnOff>() == drawer,
            "Demo bonus status is inside the left history drawer, not an independent upper HUD");
        Check(!bonusPanels[0].gameObject.activeInHierarchy, "Bonus explanation is hidden while history is closed");
        if (!fullLayout) Capture("demo-tab-closed");
        float originalTime = Time.timeScale;
        bool originalCursor = Cursor.visible;
        var originalLock = Cursor.lockState;
        int originalScore = score.curScore;
        int originalPicks = BallARetroDemoRun.Current.PicksTaken;
        var activeCamera = ActiveViewCamera();
        Check(drawer.TryTogglePanel() && drawer.IsOpen, "Gameplay Tab action opens the real history drawer");
        yield return new WaitForSecondsRealtime(.65f);
        Check(bonusPanels[0].gameObject.activeInHierarchy, "Opening history reveals current demo effects");
        Check(drawer.GetComponentsInChildren<CJS_Script_ChoiceSlot>().Length == originalPicks,
            "Opened history contains exactly the chosen upgrades");
        Check(Time.timeScale == originalTime && Cursor.visible == originalCursor && Cursor.lockState == originalLock
            && score.curScore == originalScore && BallARetroDemoRun.Current.PicksTaken == originalPicks
            && ActiveViewCamera() == activeCamera,
            "Viewing upgrades preserves time, pointer, camera, score and choices");
        if (fullLayout)
        {
            var originalLocale = UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale;
            foreach (string code in new[] { "ko", "en", "ja" })
            {
                UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale =
                    UnityEngine.Localization.Settings.LocalizationSettings.AvailableLocales.GetLocale(code);
                yield return null;
                Canvas.ForceUpdateCanvases();
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(drawer.transform, bonusPanels[0]);
                var rect = ((RectTransform)drawer.transform).rect;
                Check(bounds.min.x >= rect.xMin - 1 && bounds.max.x <= rect.xMax + 1
                    && bounds.min.y >= rect.yMin - 1 && bounds.max.y <= rect.yMax + 1,
                    code + ": demo status stays inside history panel bounds");
                foreach (var text in bonusPanels[0].GetComponentsInChildren<TMPro.TMP_Text>())
                {
                    text.ForceMeshUpdate();
                    Check(!string.IsNullOrWhiteSpace(text.text) && !text.text.StartsWith("Demo_") && !text.isTextOverflowing,
                        code + ": readable localized drawer status " + text.name);
                }
                var hint = Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)
                    .Single(t => t.name == "QuickChoiceTabHint");
                hint.ForceMeshUpdate();
                Check(hint.text.Contains("Tab") && !hint.isTextOverflowing
                    && hint.font.HasCharacters(hint.text, out uint[] missing, true, false),
                    code + ": actual Tab hint has every glyph and fits its label");
                Capture("demo-tab-open-" + code);
            }
            UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale = originalLocale;
            yield return null;
            // Leave this panel open intentionally: the following real scene retry
            // must discard it without leaking input, cursor or open state.
        }
        else
        {
            yield return new WaitForSecondsRealtime(3.2f);
            Check(drawer.IsOpen, "Tab-opened history remains available beyond the former three-second timeout");
            Check(drawer.TryTogglePanel() && !drawer.IsOpen, "Second gameplay Tab action closes history");
            yield return new WaitForSecondsRealtime(.65f);
            Check(!bonusPanels[0].gameObject.activeInHierarchy, "Closed history hides the bonus status again");
            Check(drawer.TryTogglePanel(), "History can reopen without recreating its owner");
            var settings = Object.FindFirstObjectByType<PSH_Script_SettingController>();
            settings.ToggleMenu();
            yield return null; yield return null;
            Check(PSH_Script_SettingController.IsMenuOpen && !drawer.IsOpen && !drawer.TryTogglePanel(),
                "Settings closes history and blocks Tab from opening behind the modal");
            settings.CloseMenu();
            yield return null; yield return null;
            Check(!drawer.IsOpen && Time.timeScale == originalTime && Cursor.visible == originalCursor,
                "Closing settings keeps history hidden and restores gameplay input");
        }
    }

    void CheckChoiceView(string stage)
    {
        var live = (List<CJS_Script_ChoiceCard>)Read(choices, "liveCards");
        Check(live.Count == 3 && live.Select(c => ((CJS_ChoiceData)Read(c, "data")).funcIdx).Distinct().Count() == 3,
            stage + ": three distinct real cards");
        Check(cameras.cameraGos.Count(c => c.activeInHierarchy) == 1 && cameras.cameraGos[2].activeInHierarchy
            && Time.timeScale == 0 && Cursor.visible, stage + ": one monitor camera, paused physics and visible cursor");
        Check(ActiveViewCamera() == cameras.cameraGos[2].GetComponent<Camera>(),
            stage + ": external upper-floor camera cannot render behind the monitor");
        Check(live.Count(c => ((CJS_ChoiceData)Read(c, "data")).funcIdx <= 3) <= 1,
            stage + ": randomized offer contains at most one bonus-map-only card");
        Check(!((Button)Read(choices, "btnSkip")).gameObject.activeInHierarchy
            && !((Button)Read(choices, "btnReroll")).gameObject.activeInHierarchy, stage + ": demo keeps one mandatory pick per round without manual rerolls");
        var drawer = FindDrawer();
        Check(drawer != null && !drawer.IsOpen && !drawer.TryTogglePanel(),
            stage + ": Tab cannot open history behind an active choice screen");
    }
    IEnumerator Pick(int id, int expectedPicks, Camera expectedCamera = null, Action afterSelection = null)
    {
        expectedCamera = expectedCamera != null ? expectedCamera : cameras.cameraGos[0].GetComponent<Camera>();
        var card = ((List<CJS_Script_ChoiceCard>)Read(choices, "liveCards"))
            .Single(c => ((CJS_ChoiceData)Read(c, "data")).funcIdx == id);
        card.GetComponent<Button>().onClick.Invoke();
        card.GetComponent<Button>().onClick.Invoke();
        afterSelection?.Invoke();
        yield return WaitFor(() => !IsChoiceOpen && expectedCamera.isActiveAndEnabled && Time.timeScale == 1,
            "Choice returns to sole gameplay camera without hidden delay", 12);
        Check(ActiveViewCamera() == expectedCamera && !Cursor.visible,
            "Card selection restores gameplay input and hides pointer");
        Check(((GameObject)Read(choices, "gameUICanvasGo")).activeInHierarchy,
            "Choice completion restores actual gameplay HUD");
        Check(score.RoundRespone() == expectedPicks,
            "Round " + expectedPicks + " choice returns to the matching actual round state");
        var roundHud = Object.FindObjectsByType<KHS_Script_UIToRound>(FindObjectsSortMode.None);
        Check(roundHud.Length > 0 && roundHud.All(ui => ui.GetComponent<TMPro.TMP_Text>().text == expectedPicks.ToString()),
            "Visible round HUD shows " + expectedPicks + " after its choice completes");
        Capture("demo-round-" + expectedPicks + "-hud" + (gameLoads > 1 ? "-retry" : ""));
        if (expectedPicks == 1)
        {
            var ballHud = Object.FindObjectsByType<KHS_Script_UIToBall>(FindObjectsSortMode.None);
            Check(ballHud.Length > 0 && ballHud.All(ui => ui.GetComponent<TMPro.TMP_Text>().text == "2"),
                "Initial visible ball HUD shows two before first launch");
        }
        Check(BallARetroDemoRun.Current.PicksTaken == expectedPicks, "Duplicate card activation applies only one pick");
    }
    static object Read(object target, string field) => target?.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(target);
    void Capture(string name, Camera explicitCamera = null)
    {
        var camera = explicitCamera != null ? explicitCamera
            : ActiveViewCamera();
        var originalCanvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas).ToArray();
        File.WriteAllText(Path.Combine(output, name + "-render-state.json"), JsonUtility.ToJson(new RenderState {
            capture = name, recordedBeforeOffscreenConversion = true,
            rootCanvases = originalCanvases.Select(c => new CanvasState {
                name = c.name, mode = c.renderMode.ToString(), camera = c.worldCamera != null ? c.worldCamera.name : null,
                planeDistance = c.planeDistance, sortingOrder = c.sortingOrder
            }).ToArray(),
            cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(c => {
                var data = c.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                return new CameraState { name = c.name, renderType = data != null ? data.renderType.ToString() : "None",
                    stack = data != null && data.renderType == UnityEngine.Rendering.Universal.CameraRenderType.Base
                        ? data.cameraStack.Where(s => s != null).Select(s => s.name).ToArray() : Array.Empty<string>() };
            }).ToArray()
        }, true));
        var overlays = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay)
            .Select(c => (canvas: c, camera: c.worldCamera, distance: c.planeDistance)).ToArray();
        var target = RenderTexture.GetTemporary(1920, 1080, 24);
        var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
        float oldAspect = camera.aspect; int oldMask = camera.cullingMask;
        Texture2D pixels = null;
        RenderPipelineManager.beginCameraRendering += EmitUI;
        try
        {
            camera.targetTexture = target;
            camera.aspect = 1920f / 1080f;
            camera.cullingMask |= 1 << 5;
            foreach (var item in overlays)
            {
                item.canvas.renderMode = RenderMode.ScreenSpaceCamera;
                item.canvas.worldCamera = camera;
                item.canvas.planeDistance = camera.nearClipPlane + .1f;
            }
            Canvas.ForceUpdateCanvases();
            RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); pixels.Apply();
            File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
        }
        finally
        {
            RenderPipelineManager.beginCameraRendering -= EmitUI;
            camera.targetTexture = oldTarget; RenderTexture.active = oldActive;
            camera.aspect = oldAspect; camera.cullingMask = oldMask;
            foreach (var item in overlays)
            {
                item.canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                item.canvas.worldCamera = item.camera;
                item.canvas.planeDistance = item.distance;
            }
            Canvas.ForceUpdateCanvases();
            RenderTexture.ReleaseTemporary(target); if (pixels) Object.Destroy(pixels);
        }
    }
    static void EmitUI(ScriptableRenderContext context, Camera camera) => ScriptableRenderContext.EmitGeometryForCamera(camera);
    void Finish()
    {
        if (finished) return; finished = true;
        Application.logMessageReceived -= OnLog;
        PSH_Script_GameSceneDirector.NoIntroStartEvt -= OnRetrySignal;
        KHS_Script_UIImgFunc.RoundUIEvt -= ObserveRoundBanner;
        SceneManager.sceneLoaded -= SeedAuditOffers;
        try
        {
            File.WriteAllText(Path.Combine(output, "run-timing-evidence.json"), JsonUtility.ToJson(runTiming, true));
            File.WriteAllText(Path.Combine(output, "demo-scene-audit.json"), JsonUtility.ToJson(new Report {
                success = errors.Count == 0, checks = checks.ToArray(), errors = errors.ToArray()
            }, true));
        }
        catch (Exception ex) { errors.Add(ex.ToString()); Debug.LogError(ex); }
        finally { BallARetroDemoSceneAudit.Exit(errors.Count == 0 ? 0 : 1); }
    }
}
#endif
