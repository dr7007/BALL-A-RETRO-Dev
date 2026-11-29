using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class RunTimingTests
{
    private GameObject runRoot, resultRoot;
    private KHS_Script_ScoreManager manager;
    private YJ_Script_BallController ball;
    private TextMeshProUGUI minutes, seconds, round;
    private double observedStart;
    private bool sawStart;
    private float originalTimeScale;

    [SetUp]
    public void SetUp()
    {
        originalTimeScale = Time.timeScale;
        Time.timeScale = 1f;
        KHS_Script_CameraManager.IsRoundCameraReady = true;
        KHS_Script_ScoreManager.OnScoreChanged += ObserveStart;
    }

    [TearDown]
    public void TearDown()
    {
        KHS_Script_ScoreManager.OnScoreChanged -= ObserveStart;
        DestroyRun();
        Time.timeScale = originalTimeScale;
    }

    [UnityTest]
    public IEnumerator TimeBeforeTheNewGameIsNotIncludedInItsResult()
    {
        yield return new WaitForSeconds(1.2f); // Lobby/application time before a run exists.
        yield return CreateRun();
        CreateResult(true);
        yield return null;
        double finishedAt = Time.timeAsDouble;
        manager.HandleBallOut(ball);
        Assert.That(finishedAt, Is.GreaterThan(1));
        AssertDisplayed(finishedAt - observedStart);
    }

    [UnityTest]
    public IEnumerator RetryStartsFreshAfterAnEarlierRunAndResultWait()
    {
        yield return CreateRun();
        CreateResult(true);
        yield return new WaitForSeconds(1.2f);
        manager.HandleBallOut(ball);
        yield return new WaitForSeconds(1.2f); // Time spent at the old result.
        DestroyRun(); // Retry reloads its scene-owned manager and result components.
        yield return CreateRun();
        CreateResult(true);
        yield return null;
        double finishedAt = Time.timeAsDouble;
        manager.HandleBallOut(ball);
        Assert.That(finishedAt - observedStart, Is.LessThan(1));
        AssertDisplayed(finishedAt - observedStart);
    }

    [UnityTest]
    public IEnumerator PausedMenuTimeDoesNotIncreaseTheRunDuration()
    {
        yield return CreateRun();
        CreateResult(true);
        yield return new WaitForSeconds(.15f);
        double beforePause = Time.timeAsDouble;
        Time.timeScale = 0;
        yield return new WaitForSecondsRealtime(1.2f);
        Assert.That(Time.timeAsDouble, Is.EqualTo(beforePause).Within(.02));
        Time.timeScale = 1;
        yield return new WaitForSeconds(.15f);
        double finishedAt = Time.timeAsDouble;
        manager.HandleBallOut(ball);
        Assert.That(finishedAt - observedStart, Is.LessThan(.9));
        AssertDisplayed(finishedAt - observedStart);
    }

    [UnityTest]
    public IEnumerator AdvancingThroughRoundsDoesNotRestartTheClock()
    {
        yield return CreateRun();
        CreateResult(true);
        yield return new WaitForSeconds(1.2f);
        yield return AdvanceToFinalRound();
        double finishedAt = Time.timeAsDouble;
        manager.HandleBallOut(ball);
        Assert.That(finishedAt - observedStart, Is.GreaterThan(1));
        AssertDisplayed(finishedAt - observedStart);
        Assert.That(round.text, Is.EqualTo("3"));
    }

    [UnityTest]
    public IEnumerator FailureResultEnabledAfterTheEndingUsesTheFrozenDuration()
    {
        yield return DelayedResult(false);
    }

    [UnityTest]
    public IEnumerator ClearResultEnabledAfterTheEndingUsesTheFrozenDuration()
    {
        yield return DelayedResult(true);
    }

    private IEnumerator DelayedResult(bool cleared)
    {
        yield return CreateRun();
        CreateResult(false);
        if (cleared)
        {
            yield return AdvanceToFinalRound();
            manager.AddScore(100);
            Assert.That(manager.IsRecordChallenge, Is.True);
        }
        double finishedAt = Time.timeAsDouble;
        manager.HandleBallOut(ball);
        Assert.That(manager.IsClearResult, Is.EqualTo(cleared));
        yield return new WaitForSeconds(1.2f); // Glitch/dialogue presentation delay.
        resultRoot.SetActive(true); // OnEnable runs before this component's first Start.
        AssertDisplayed(finishedAt - observedStart);
    }

    [UnityTest]
    public IEnumerator ReopeningResultRestoresItsFrozenDuration()
    {
        yield return CreateRun();
        CreateResult(true);
        yield return null;
        double finishedAt = Time.timeAsDouble;
        manager.HandleBallOut(ball);
        resultRoot.SetActive(false);
        minutes.text = seconds.text = "stale";
        yield return new WaitForSeconds(1.2f);
        resultRoot.SetActive(true);
        AssertDisplayed(finishedAt - observedStart);
    }

    [UnityTest]
    public IEnumerator FinishFreezesTheClockBeforeAnyResultObserversRun()
    {
        yield return CreateRun();
        double atScoreEvent = -1, atUiEvent = -1, atOutcomeEvent = -1;
        Action<int> scoreObserver = _ => { if (manager.HasEnded) atScoreEvent = ReadElapsed(); };
        Action uiObserver = () => { if (manager.HasEnded) atUiEvent = ReadElapsed(); };
        Action outcomeObserver = () => atOutcomeEvent = ReadElapsed();
        KHS_Script_ScoreManager.OnScoreChanged += scoreObserver;
        KHS_Script_ScoreManager.UILateUpdate += uiObserver;
        KHS_Script_ScoreManager.OnGameOver += outcomeObserver;
        try
        {
            double expected = Time.timeAsDouble - observedStart;
            manager.HandleBallOut(ball);
            Assert.That(atScoreEvent, Is.EqualTo(expected).Within(.001));
            Assert.That(atUiEvent, Is.EqualTo(expected).Within(.001));
            Assert.That(atOutcomeEvent, Is.EqualTo(expected).Within(.001));
            yield return new WaitForSeconds(.25f);
            Assert.That(ReadElapsed(), Is.EqualTo(expected).Within(.001));
        }
        finally
        {
            KHS_Script_ScoreManager.OnScoreChanged -= scoreObserver;
            KHS_Script_ScoreManager.UILateUpdate -= uiObserver;
            KHS_Script_ScoreManager.OnGameOver -= outcomeObserver;
        }
    }

    [UnityTest]
    public IEnumerator ResultFormatsMinuteBoundariesFromTheRunDuration()
    {
        foreach (double elapsed in new[] { 59.9, 60.1, 125.9 })
        {
            yield return CreateRun();
            CreateResult(true);
            yield return null;
            var origin = typeof(KHS_Script_ScoreManager).GetField("runStartedAt", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(origin, Is.Not.Null, "The run must own its start timestamp.");
            origin.SetValue(manager, (double?)(Time.timeAsDouble - elapsed));
            manager.HandleBallOut(ball);
            AssertDisplayed(elapsed);
            DestroyRun();
        }
    }

    private IEnumerator CreateRun()
    {
        sawStart = false;
        runRoot = new GameObject("Run timing fixture");
        runRoot.SetActive(false);
        var camera = new GameObject("Main Camera");
        camera.transform.SetParent(runRoot.transform);
        var cameraOwner = runRoot.AddComponent<KHS_Script_CameraManager>();
        cameraOwner.cameraGos = new[] { camera };
        ball = runRoot.AddComponent<YJ_Script_BallController>();
        var scoreObject = new GameObject("ScoreManager");
        scoreObject.transform.SetParent(runRoot.transform);
        manager = scoreObject.AddComponent<KHS_Script_ScoreManager>();
        manager.targetScores = new[] { 100, 200, 300 };
        Set(manager, "goalRound", 3);
        Set(manager, "currentgameScores", new int[3]);
        Set(manager, "camHolder", cameraOwner);
        runRoot.SetActive(true);
        yield return null;
        Assert.That(sawStart, Is.True, "Observe the real manager Start event.");
    }

    private void CreateResult(bool active)
    {
        resultRoot = new GameObject("Result information");
        resultRoot.transform.SetParent(runRoot.transform);
        resultRoot.SetActive(false);
        minutes = Label("Minutes");
        seconds = Label("Seconds");
        round = Label("Round");
        var result = resultRoot.AddComponent<KHS_Script_UIToFinal>();
        Set(result, "timeMTmp", minutes);
        Set(result, "timeSTmp", seconds);
        Set(result, "roundTmp", round);
        resultRoot.SetActive(active);
    }

    private TextMeshProUGUI Label(string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(resultRoot.transform);
        var label = go.AddComponent<TextMeshProUGUI>();
        label.text = "unset";
        return label;
    }

    private IEnumerator AdvanceToFinalRound()
    {
        for (int expected = 2; expected <= 3; expected++)
        {
            manager.AddScore(100);
            yield return null;
            yield return null;
            Assert.That(manager.RoundRespone(), Is.EqualTo(expected));
        }
    }

    private void ObserveStart(int _)
    {
        if (!sawStart && manager != null && manager.IsPlaying)
        {
            observedStart = Time.timeAsDouble;
            sawStart = true;
        }
    }

    private void AssertDisplayed(double elapsed)
    {
        int total = (int)Math.Floor(elapsed);
        Assert.That(minutes.text, Is.EqualTo((total / 60).ToString()), "Result minutes must belong to this run.");
        Assert.That(seconds.text, Is.EqualTo((total % 60).ToString()), "Result seconds must exclude earlier scenes/runs and ending delay.");
    }

    private double ReadElapsed()
    {
        var property = typeof(KHS_Script_ScoreManager).GetProperty("RunElapsedSeconds");
        Assert.That(property, Is.Not.Null, "Result time must have a per-run owner.");
        return Convert.ToDouble(property.GetValue(manager));
    }

    private void DestroyRun()
    {
        if (runRoot != null) Object.DestroyImmediate(runRoot);
        runRoot = resultRoot = null;
        manager = null;
        ball = null;
    }

    private static void Set(object target, string field, object value)
        => target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
}
