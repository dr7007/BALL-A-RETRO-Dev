#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using PSH;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Inject into a disposable full project only. The runner isolates Steam and prefs.
[InitializeOnLoad]
public static class BallARetroRetryFrameAudit
{
    const string Phase = "BallARetro.RetryFrame.Phase";
    public const string Output = "BallARetro.RetryFrame.Output";
    static BallARetroRetryFrameAudit() { EditorApplication.playModeStateChanged += OnState; }
    public static void Run()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-auditOutput");
        if (index < 0 || index + 1 == args.Length) throw new ArgumentException("Missing -auditOutput");
        if (!File.ReadAllText("Assets/Scripts/Steamworks.NET/SteamManager.cs").StartsWith("#define DISABLESTEAMWORKS"))
            throw new InvalidOperationException("The runner must isolate the disposable SteamManager.");
        if (BallARetroPlatform.IsDemoBuild != args.Contains("-auditDemo"))
            throw new InvalidOperationException("Compiled build mode differs from requested audit mode.");
        if (BallARetroPlatform.IsSteamBuild == args.Contains("-auditEditor"))
            throw new InvalidOperationException("Compiled platform differs from requested editor/Steam mode.");
        SessionState.SetString(Output, args[index + 1]);
        SessionState.SetBool("BallARetro.RetryFrame.DirectGame", args.Contains("-auditDirectGame"));
        SessionState.SetInt(Phase, 1);
        EditorSceneManager.OpenScene(args.Contains("-auditDirectGame")
            ? "Assets/MainScenes/Main_Scene_Game.unity" : "Assets/MainScenes/Main_Scene_Lobby.unity");
        EditorApplication.isPlaying = true;
    }
    static void OnState(PlayModeStateChange state)
    {
        if (SessionState.GetInt(Phase, 0) == 1 && state == PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetInt(Phase, 2);
            new GameObject("Retry frame audit").AddComponent<BallARetroRetryFrameProbe>();
        }
    }
    public static void Exit(int code) { SessionState.SetInt(Phase, 0); EditorApplication.Exit(code); }
}

public sealed class BallARetroRetryFrameProbe : MonoBehaviour
{
    [Serializable] sealed class Frame
    {
        public int sequence, frame, run, round, picks, liveCards, bannerStarts, bannerEnds, choiceOpens, launchEvents, bannerCount;
        public string phase, scene, cameras, banner, dialogue, bannerTexture;
        public float realtime, timeScale, bannerProgress;
        public bool bannerInViewport;
        public bool choiceOpen, monitorActive, monitorReturning, plungerLocked, ballReady;
        public bool demoBlocksLaunch, menuOpen, cursorVisible, launchEligible, startupValidated;
    }
    [Serializable] sealed class Run
    {
        public int run, loadFrame, bannerOpenFrame = -1, bannerCloseFrame = -1, choiceOpenFrame = -1;
        public int pickCompleteFrame = -1, gameplayFrame = -1, resetRequestSample = -1;
        public int bannerStarts, bannerEnds, choiceOpens, noIntroSignals;
        public string scenario;
        public bool interrupted, validated;
    }
    [Serializable] sealed class Report
    {
        public bool success, demo, directGame, steamBuild;
        public int frameSamples;
        public string[] checks, errors, expectedIsolationDiagnostics;
        public Run[] runs;
        public string instrumentation = "Actual authored scenes and visible Retry pointer callback after the real failure ending. Developer Ctrl+R callback is also exercised during gameplay, banner and choice. Each Update, LateUpdate and startup event is recorded in frames.jsonl. The ball is held kinematic to isolate startup ordering; this is not a free-physics playthrough or OS keyboard test. No private startup state is assigned.";
    }

    readonly List<string> checks = new(), errors = new(), expectedIsolationDiagnostics = new();
    readonly List<Run> runs = new();
    readonly List<Frame> frameHistory = new();
    StreamWriter trace;
    string output, nextScenario = "initial-intro";
    float started;
    bool finished, lastChoiceOpen;
    int samples, launchEvents;
    Run current;
    CJS_Script_ChoiceUIController choices;
    KHS_Script_CameraManager cameras;
    KHS_Script_ScoreManager score;
    KHS_Script_PlungerController plunger;
    KHS_Script_UIImgFunc banner;
    YJ_Script_BallController ball;

    void Awake()
    {
        DontDestroyOnLoad(gameObject);
        output = SessionState.GetString(BallARetroRetryFrameAudit.Output, "");
        Directory.CreateDirectory(output);
        trace = new StreamWriter(Path.Combine(output, "frames.jsonl"), false) { AutoFlush = true };
        started = Time.realtimeSinceStartup;
        SceneManager.sceneLoaded += OnSceneLoaded;
        KHS_Script_UIImgFunc.RoundUIEvt += OnBanner;
        KHS_Script_CameraManager.MonitorEvt += OnMonitor;
        PSH_Script_GameplayInput.Resumed += OnResume;
        PSH_Script_GameSceneDirector.NoIntroStartEvt += OnNoIntro;
        KHS_Script_PlungerController.OnBallLaunched += OnLaunch;
        Application.logMessageReceived += OnLog;
        if (SceneManager.GetActiveScene().name == "Main_Scene_Game") OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        StartCoroutine(Guarded());
    }
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Main_Scene_Game") return;
        score = Object.FindFirstObjectByType<KHS_Script_ScoreManager>();
        choices = Object.FindFirstObjectByType<CJS_Script_ChoiceUIController>(FindObjectsInactive.Include);
        cameras = Object.FindFirstObjectByType<KHS_Script_CameraManager>();
        banner = Object.FindFirstObjectByType<KHS_Script_UIImgFunc>();
        plunger = Object.FindFirstObjectByType<KHS_Script_PlungerController>();
        ball = Object.FindFirstObjectByType<YJ_Script_BallController>();
        if (ball != null) ball.GetComponent<Rigidbody>().isKinematic = true;
        current = new Run { run = runs.Count + 1, loadFrame = Time.frameCount, scenario = nextScenario };
        runs.Add(current);
        lastChoiceOpen = false;
        Sample("sceneLoaded");
    }
    void OnBanner(bool open)
    {
        if (current != null)
        {
            if (open) { current.bannerStarts++; current.bannerOpenFrame = Time.frameCount; }
            else { current.bannerEnds++; current.bannerCloseFrame = Time.frameCount; }
        }
        Sample(open ? "RoundUI(true)" : "RoundUI(false)");
    }
    void OnMonitor(bool open) => Sample(open ? "Monitor(true)" : "Monitor(false)");
    void OnResume() => Sample("GameplayInput.Resumed");
    void OnNoIntro() { if (current != null) current.noIntroSignals++; Sample("NoIntroStart"); }
    void OnLaunch() { launchEvents++; Sample("BallLaunched"); }
    void OnLog(string message, string stack, LogType type)
    {
        // The runner deliberately disables the SDK. The full Steam result's
        // automatic submit reports this exact refusal; retain it as evidence,
        // while every unrelated error remains a test failure.
        if (!SteamManager.Initialized && message == "[GameOverUI] Submit fail: Steam login required")
        { expectedIsolationDiagnostics.Add(message + "\n" + stack); return; }
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            errors.Add(message + "\n" + stack);
    }
    void Update()
    {
        if (finished) return;
        Sample("Update");
        if (Time.realtimeSinceStartup - started > 180)
        { errors.Add("Retry frame audit exceeded 180 seconds."); Finish(); }
    }
    void LateUpdate() { if (!finished) Sample("LateUpdate"); }
    bool ChoiceOpen => choices != null && Read<bool>(choices, "isOpen");
    int Picks => CJS_Script_ChoiceState.I != null ? CJS_Script_ChoiceState.I.Picked.Count : 0;
    Image[] ActiveRoundImages => banner != null
        ? banner.GetComponentsInChildren<Image>(true).Where(i => i.gameObject.activeInHierarchy
            && i.name.StartsWith("Image_Round", StringComparison.Ordinal)).ToArray() : Array.Empty<Image>();
    void Sample(string phase)
    {
        if (finished || trace == null) return;
        bool choice = ChoiceOpen;
        if (current != null && choice && !lastChoiceOpen)
        { current.choiceOpens++; if (current.choiceOpenFrame < 0) current.choiceOpenFrame = Time.frameCount; }
        lastChoiceOpen = choice;
        bool locked = plunger == null || Read<bool>(plunger, "isLock");
        Image[] activeImages = ActiveRoundImages;
        Material material = activeImages.Length == 1 ? activeImages[0].material : null;
        Texture texture = material != null && material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
        var frame = new Frame {
            sequence = samples + 1, frame = Time.frameCount, run = current?.run ?? 0, phase = phase, scene = SceneManager.GetActiveScene().name,
            realtime = Time.realtimeSinceStartup, timeScale = Time.timeScale, round = score != null ? score.RoundRespone() : 0,
            picks = Picks, liveCards = choices != null ? Read<List<CJS_Script_ChoiceCard>>(choices, "liveCards")?.Count ?? 0 : 0,
            banner = string.Join(",", activeImages.Select(image => image.name)),
            bannerCount = activeImages.Length, bannerTexture = texture != null ? texture.name : "",
            bannerProgress = material != null && material.HasProperty("_Progress") ? material.GetFloat("_Progress") : -1,
            bannerInViewport = activeImages.Length == 1 && IntersectsViewport(activeImages[0]),
            choiceOpen = choice, bannerStarts = current?.bannerStarts ?? 0,
            bannerEnds = current?.bannerEnds ?? 0, choiceOpens = current?.choiceOpens ?? 0,
            monitorActive = cameras != null && Read<bool>(cameras, "monitorActive"),
            monitorReturning = cameras != null && Read<bool>(cameras, "monitorReturning"),
            cameras = string.Join(",", Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)
                .Where(camera => camera.isActiveAndEnabled).Select(camera => camera.name)),
            dialogue = Read<string>(PSH_Script_DialogueUI.Instance, "currentCutsceneId"),
            plungerLocked = locked, ballReady = plunger != null && plunger.isBallReady,
            demoBlocksLaunch = BallARetroDemoRun.BlocksLaunch, menuOpen = PSH_Script_SettingController.IsMenuOpen,
            cursorVisible = Cursor.visible, launchEvents = launchEvents, startupValidated = current?.validated ?? false
        };
        frame.launchEligible = plunger != null && frame.ballReady && !locked && !plunger.tutorialForceLock
            && Time.timeScale > 0 && !PSH_Script_SettingController.BlocksDialogueKeyboardInput && !frame.demoBlocksLaunch;
        frameHistory.Add(frame);
        trace.WriteLine(JsonUtility.ToJson(frame)); samples++;
        // Assert after complete startup so baseline files still show the entire
        // missing/reversed sequence rather than exiting on its first symptom.
    }
    static bool IntersectsViewport(Image image)
    {
        if (!image.isActiveAndEnabled || image.canvas == null || !image.canvas.isActiveAndEnabled) return false;
        var corners = new Vector3[4];
        image.rectTransform.GetWorldCorners(corners);
        Camera camera = image.canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : image.canvas.worldCamera;
        Vector2[] points = corners.Select(point => RectTransformUtility.WorldToScreenPoint(camera, point)).ToArray();
        return points.Max(point => point.x) > 0 && points.Min(point => point.x) < Screen.width
            && points.Max(point => point.y) > 0 && points.Min(point => point.y) < Screen.height;
    }
    IEnumerator Guarded()
    {
        var stack = new Stack<IEnumerator>(); stack.Push(Execute());
        while (!finished && stack.Count > 0)
        {
            var routine = stack.Peek(); bool next;
            try { next = routine.MoveNext(); }
            catch (Exception ex) { errors.Add(ex.ToString()); Finish(); yield break; }
            if (!next) { stack.Pop(); continue; }
            if (routine.Current is IEnumerator nested) stack.Push(nested); else yield return routine.Current;
        }
        if (!finished) Finish();
    }
    void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks.Add(label); }
    IEnumerator WaitFor(Func<bool> ready, string label, float seconds = 15)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
        Check(ready(), label);
    }
    IEnumerator Execute()
    {
        yield return new WaitForSecondsRealtime(4);
        Check(Application.productName == "Ball-A-Retro Retry Frame Audit" && !SteamManager.Initialized,
            "Audit uses isolated preferences and offline Steam manager");
        var notice = Object.FindFirstObjectByType<BallARetroStartupNotice>();
        if (notice != null)
        {
            var button = notice.transform.Find("Notice/Continue").GetComponent<Button>();
            yield return WaitFor(() => button.interactable, "Startup notice accepts Continue");
            button.onClick.Invoke();
            yield return WaitFor(() => !BallARetroStartupNotice.IsVisible, "Startup notice closes");
        }
        if (SceneManager.GetActiveScene().name != "Main_Scene_Game")
        {
            var start = Object.FindObjectsByType<PSH_Script_StartButton>(FindObjectsSortMode.None)
                .Single(button => HasCallback(button.onClick, "OnClick_StartGame"));
            start.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
            yield return WaitFor(() => current != null, "Authored lobby Start pointer callback loads gameplay");
        }
        yield return WaitFor(() => Read<string>(PSH_Script_DialogueUI.Instance, "currentCutsceneId") == "Intro",
            "Initial run reaches real Intro dialogue");
        PSH_Script_DialogueUI.Instance.SkipDialogue();
        yield return WaitFor(() => current.bannerEnds == 1, "Initial run completes real round-one banner");
        // Bootstrapping accepts the old full-build missing starter so the baseline
        // reaches the user's actual Retry path. Retry validation below is strict.
        float starterDeadline = Time.realtimeSinceStartup + 3;
        while (!ChoiceOpen && Time.realtimeSinceStartup < starterDeadline) yield return null;
        if (ChoiceOpen) yield return SelectAllCards();
        yield return WaitFor(() => Time.timeScale == 1 && !ChoiceOpen, "Initial run is ready for actual failure ending");
        current.validated = true;
        yield return FailAndClickVisibleRetry();
        yield return VerifyStartup();

        // The editor's Ctrl+R path calls this same public entry point. Keep this
        // separate from the visible pointer-button evidence above.
        yield return DeveloperRetry("gameplay-shortcut-retry");
        yield return VerifyStartup();
        yield return DeveloperRetry("banner-interrupted-run");
        yield return WaitFor(() => current.bannerStarts == 1 && current.bannerEnds == 0,
            "Retry enters round-one banner before interruption");
        current.interrupted = true;
        yield return DeveloperRetry("retry-during-banner");
        yield return VerifyStartup();
        yield return DeveloperRetry("choice-interrupted-run");
        yield return WaitFor(() => ChoiceOpen && current.bannerEnds == 1,
            "Retry reaches its first choice before interruption");
        current.interrupted = true;
        yield return DeveloperRetry("retry-during-choice");
        yield return VerifyStartup();
        yield return DeveloperRetry("camera-return-interrupted-run");
        yield return WaitFor(() => ChoiceOpen && current.bannerEnds == 1,
            "Retry reaches its choice before camera-return interruption");
        yield return SelectAllCards(true);
        current.interrupted = true;
        yield return DeveloperRetry("retry-during-camera-return");
        yield return VerifyStartup();
        Check(launchEvents == 0, "No retry startup caused an unsolicited launch event");
    }
    IEnumerator FailAndClickVisibleRetry()
    {
        int credits = ball.GetBallCount();
        for (int i = 0; i < credits; i++) score.HandleBallOut(ball);
        Check(score.HasEnded && !score.IsClearResult, "Public drain path reaches the actual failure ending");
        yield return WaitFor(() => Read<string>(PSH_Script_DialogueUI.Instance, "currentCutsceneId") == "Ending2",
            "Actual ending reaches its failure dialogue", 25);
        PSH_Script_DialogueUI.Instance.SkipDialogue();
        PSH_Script_StartButton retry = null;
        yield return WaitFor(() => (retry = Object.FindObjectsByType<PSH_Script_StartButton>(FindObjectsSortMode.None)
            .FirstOrDefault(button => button.isActiveAndEnabled && HasCallback(button.onClick, "GameResetFunc")
                && (button.GetComponent<Selectable>() == null || button.GetComponent<Selectable>().IsInteractable()))) != null,
            "Actual result exposes the authored interactable Retry control");
        Run previous = current;
        nextScenario = "visible-result-retry";
        Sample("RetryPointerClick:" + retry.name);
        previous.resetRequestSample = samples;
        retry.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
        yield return WaitFor(() => current != previous, "Visible Retry pointer callback creates a new game scene");
        CheckOutgoingFrames(previous);
    }
    IEnumerator DeveloperRetry(string scenario)
    {
        Run previous = current;
        nextScenario = scenario;
        Sample("DeveloperRetryCallback");
        previous.resetRequestSample = samples;
        Object.FindFirstObjectByType<KHS_Script_ResetController>().GameResetFunc();
        yield return WaitFor(() => current != previous, scenario + " creates a new game scene");
        CheckOutgoingFrames(previous);
    }
    void CheckOutgoingFrames(Run previous)
    {
        trace.Flush();
        Frame[] outgoing = frameHistory
            .Where(frame => frame.run == previous.run && frame.sequence > previous.resetRequestSample
                && (frame.phase == "Update" || frame.phase == "LateUpdate" || frame.phase == "GameplayInput.Resumed")).ToArray();
        Frame[] unsafeFrames = outgoing.Where(frame => frame.timeScale > 0 || frame.phase == "GameplayInput.Resumed").ToArray();
        Check(unsafeFrames.Length == 0, previous.scenario + ": outgoing presentation cannot resume gameplay after Retry"
            + (unsafeFrames.Length > 0 ? " First violation: " + JsonUtility.ToJson(unsafeFrames[0]) : ""));
    }
    IEnumerator SelectAllCards(bool interruptReturn = false)
    {
        yield return new WaitForSecondsRealtime(.8f);
        int quota = Read<int>(choices, "pickCount");
        Check(quota > 0 && quota <= 10, "Authored starter has a finite positive choice quota");
        for (int i = 0; i < quota; i++)
        {
            Check(ChoiceOpen, "Starter remains open until its configured picks are made");
            var cards = Read<List<CJS_Script_ChoiceCard>>(choices, "liveCards");
            Check(cards != null && cards.Count > 0, "Starter contains actual selectable cards");
            if (i == quota - 1) current.pickCompleteFrame = Time.frameCount;
            cards[0].GetComponent<Button>().onClick.Invoke();
            yield return null;
        }
        if (interruptReturn)
        {
            Check(Read<bool>(cameras, "monitorReturning") && Time.timeScale == 0,
                "Retry interruption occurs during the real paused camera-return coroutine");
            yield break;
        }
        yield return WaitFor(() => !ChoiceOpen && Time.timeScale == 1
            && cameras.cameraGos[0].activeInHierarchy && !Read<bool>(cameras, "monitorReturning"),
            "Last starter pick returns to gameplay and resumes time");
        current.gameplayFrame = Time.frameCount;
    }
    IEnumerator VerifyStartup()
    {
        Run run = current;
        yield return WaitFor(() => current.bannerStarts > 0 || ChoiceOpen,
            run.scenario + ": retry produces a banner or choice within eight seconds", 8);
        Check(run.bannerStarts == 1 && run.bannerOpenFrame >= run.loadFrame,
            run.scenario + ": round-one banner starts before any choice");
        Check(ActiveRoundImages.Length == 1 && ActiveRoundImages[0].name == "Image_Round1",
            run.scenario + ": actual round-one image is active during the retry banner");
        yield return WaitFor(() => run.bannerEnds == 1 && ChoiceOpen,
            run.scenario + ": banner completes before the first choice opens", 10);
        Check(run.choiceOpenFrame >= run.bannerCloseFrame && run.bannerCloseFrame > run.bannerOpenFrame,
            run.scenario + ": frame ordering is load -> round-one banner -> first choice");
        Check(Picks == 0 && score.RoundRespone() == 1,
            run.scenario + ": retry resets choice history and round to one");
        yield return SelectAllCards();
        yield return new WaitForSecondsRealtime(1);
        Check(run.bannerStarts == 1 && run.bannerEnds == 1 && run.choiceOpens == 1,
            run.scenario + ": banner and starter each execute exactly once");
        Check(run.noIntroSignals == 1, run.scenario + ": retry readiness signal fires exactly once");
        trace.Flush();
        Frame[] observed = frameHistory
            .Where(frame => frame.run == run.run && frame.frame >= run.loadFrame && frame.frame < run.gameplayFrame).ToArray();
        Check(observed.Length > 10, run.scenario + ": every Update and LateUpdate was recorded during startup");
        Frame[] animation = observed.Where(frame => frame.phase == "LateUpdate" && frame.bannerCount > 0).ToArray();
        Check(animation.Length > 3 && animation.All(frame => frame.bannerCount == 1 && frame.banner == "Image_Round1"
            && frame.bannerTexture == "Round_1920-732_1" && frame.bannerInViewport),
            run.scenario + ": every rendered banner frame uses only the visible authored round-one numeral");
        int firstFullyOpen = Array.FindIndex(animation, frame => frame.bannerProgress >= .99f);
        int lastFullyOpen = Array.FindLastIndex(animation, frame => frame.bannerProgress >= .99f);
        Check(firstFullyOpen > 0 && lastFullyOpen > firstFullyOpen
            && animation.Take(firstFullyOpen).Any(frame => frame.bannerProgress > 0 && frame.bannerProgress < .99f)
            && animation.Skip(lastFullyOpen + 1).Any(frame => frame.bannerProgress > 0 && frame.bannerProgress < .99f),
            run.scenario + ": frame trace observes opening, fully-open hold and closing animation phases in order");
        Frame[] premature = observed.Where(frame => frame.frame < run.pickCompleteFrame
            && (frame.phase == "Update" || frame.phase == "LateUpdate" || frame.phase == "GameplayInput.Resumed")
            && (frame.timeScale > 0 || frame.launchEligible)).ToArray();
        Check(premature.Length == 0, run.scenario + ": no playable frame or Resume occurs before first-choice completion"
            + (premature.Length > 0 ? " First violation: " + JsonUtility.ToJson(premature[0]) : ""));
        Check(observed.Where(frame => frame.monitorReturning).All(frame => frame.timeScale == 0),
            run.scenario + ": physics stays paused for every camera-return frame");
        current.validated = true;
        Sample("StartupValidated");
    }
    static bool HasCallback(UnityEvent callbacks, string method)
        => Enumerable.Range(0, callbacks.GetPersistentEventCount()).Any(i => callbacks.GetPersistentMethodName(i) == method
            && callbacks.GetPersistentTarget(i) != null);
    static T Read<T>(object target, string field)
    {
        if (target == null) return default;
        object value = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(target);
        return value is T typed ? typed : default;
    }
    void Finish()
    {
        if (finished) return; finished = true;
        trace?.Dispose(); trace = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        KHS_Script_UIImgFunc.RoundUIEvt -= OnBanner;
        KHS_Script_CameraManager.MonitorEvt -= OnMonitor;
        PSH_Script_GameplayInput.Resumed -= OnResume;
        PSH_Script_GameSceneDirector.NoIntroStartEvt -= OnNoIntro;
        KHS_Script_PlungerController.OnBallLaunched -= OnLaunch;
        Application.logMessageReceived -= OnLog;
        File.WriteAllText(Path.Combine(output, "retry-frame-audit.json"), JsonUtility.ToJson(new Report {
            success = errors.Count == 0, demo = BallARetroPlatform.IsDemoBuild,
            steamBuild = BallARetroPlatform.IsSteamBuild,
            directGame = SessionState.GetBool("BallARetro.RetryFrame.DirectGame", false), frameSamples = samples,
            checks = checks.ToArray(), errors = errors.ToArray(), runs = runs.ToArray(),
            expectedIsolationDiagnostics = expectedIsolationDiagnostics.ToArray()
        }, true));
        BallARetroRetryFrameAudit.Exit(errors.Count == 0 ? 0 : 1);
    }
}
#endif
