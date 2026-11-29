using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

// The real return coroutine runs here; score/platform/exit collaborators expose
// whether it multiplies, releases its claim or teleports after cancellation.
public class PlinkoSettlementTests
{
    readonly List<GameObject> objects = new();
    KHS_Script_ScoreManager score;
    KHS_Script_PlincoFunction settlement;
    KHS_Script_PortalController portal;
    YJ_Script_BallController ball;
    Collider ballCollider;
    Vector3 originalPosition;
    int returnSignals;
    float previousTimeScale;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        previousTimeScale = Time.timeScale;
        Time.timeScale = 10;
        BallARetroPlatform.IsDemoBuild = true;
        score = Make("Score").AddComponent<KHS_Script_ScoreManager>();
        score.Total = 100;
        settlement = Make("Plinko return").AddComponent<KHS_Script_PlincoFunction>();
        portal = Make("Main exit").AddComponent<KHS_Script_PortalController>();
        portal.transform.position = new Vector3(8, 1, 0);
        Set("portalCon", portal);
        Set("scoreMulti", 3);
        var ballObject = Make("Ball");
        ballObject.tag = "Ball";
        originalPosition = ballObject.transform.position = new Vector3(-8, 1, 0);
        var body = ballObject.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.constraints = RigidbodyConstraints.FreezeAll;
        ballCollider = ballObject.AddComponent<SphereCollider>();
        ball = ballObject.AddComponent<YJ_Script_BallController>();
        KHS_Script_PlincoFunction.ReturnPortalEvt += OnReturn;
        returnSignals = 0;
        yield return null;
    }

    [TearDown]
    public void TearDown()
    {
        KHS_Script_PlincoFunction.ReturnPortalEvt -= OnReturn;
        for (int i = objects.Count - 1; i >= 0; i--)
            if (objects[i] != null) Object.DestroyImmediate(objects[i]);
        objects.Clear();
        Time.timeScale = previousTimeScale;
    }

    [UnityTest] public IEnumerator DemoReturnRemainsProtectedUntilItsActualEjection()
        => NormalCompletion(true, false);

    [UnityTest] public IEnumerator FullGameReturnReleasesItsScoreClaimAfterEjection()
        => NormalCompletion(false, false);

    [UnityTest] public IEnumerator TutorialReturnAlsoClearsItsCoroutineLifetime()
        => NormalCompletion(false, true);

    IEnumerator NormalCompletion(bool demo, bool tutorial)
    {
        BallARetroPlatform.IsDemoBuild = demo;
        score.IsTutorialRun = tutorial;
        Enter(); Enter();
        Assert.That(settlement.IsSettlementInProgress, Is.True);
        yield return WaitFor(() => returnSignals == 1);
        Assert.That(settlement.IsSettlementInProgress, Is.True,
            "Switching the camera to main must not unblock rescue before the ball returns two seconds later.");
        Assert.That(ball.transform.position, Is.EqualTo(originalPosition));
        Assert.That(score.Multiplications, Is.EqualTo(1), "Duplicate trigger entry must not schedule a second award.");
        yield return WaitFor(() => !settlement.IsSettlementInProgress);
        Assert.That(portal.Cooldowns, Is.EqualTo(1));
        Assert.That(ball.transform.position, Is.EqualTo(portal.transform.position));
        Assert.That(score.Total, Is.EqualTo(300));
        Assert.That(score.Ends, Is.EqualTo(!demo && !tutorial ? 1 : 0));
        Assert.That(score.Pending, Is.False);
        Enter();
        Assert.That(settlement.IsSettlementInProgress, Is.True, "A later visit must not retain a completed coroutine handle.");
        KHS_Script_ResetController.Reset();
        Assert.That(settlement.IsSettlementInProgress, Is.False);
    }

    [UnityTest] public IEnumerator DemoResetCancelsUnpaidScoreAndLateTeleport()
    {
        Enter();
        KHS_Script_ResetController.Reset();
        Assert.That(settlement.IsSettlementInProgress, Is.False);
        yield return new WaitForSeconds(4.2f);
        Assert.That(score.Total, Is.EqualTo(100));
        Assert.That(score.Multiplications, Is.Zero);
        Assert.That(returnSignals, Is.Zero);
        Assert.That(portal.Cooldowns, Is.Zero);
        Assert.That(ball.transform.position, Is.EqualTo(originalPosition));
    }

    [UnityTest] public IEnumerator DemoDisableAfterReturnSignalCancelsLateTeleport()
    {
        Enter();
        yield return WaitFor(() => returnSignals == 1);
        settlement.enabled = false;
        Assert.That(settlement.IsSettlementInProgress, Is.False);
        yield return new WaitForSeconds(2.2f);
        Assert.That(score.Total, Is.EqualTo(300), "Already settled score is preserved.");
        Assert.That(score.Multiplications, Is.EqualTo(1));
        Assert.That(portal.Cooldowns, Is.Zero);
        Assert.That(ball.transform.position, Is.EqualTo(originalPosition));
    }

    [UnityTest] public IEnumerator FullGameCancellationReleasesClaimExactlyOnce()
    {
        BallARetroPlatform.IsDemoBuild = false;
        Enter();
        Assert.That(score.Pending, Is.True);
        KHS_Script_BallOutController.Drain();
        KHS_Script_ResetController.Reset();
        KHS_Script_ScoreManager.GameOver();
        Assert.That(settlement.IsSettlementInProgress, Is.False);
        Assert.That(score.Pending, Is.False);
        Assert.That(score.Ends, Is.EqualTo(1));
        yield return new WaitForSeconds(4.2f);
        Assert.That(score.Multiplications, Is.Zero);
        Assert.That(portal.Cooldowns, Is.Zero);
    }

    [UnityTest] public IEnumerator PausePreservesNormalSettlementUntilGameplayResumes()
    {
        Time.timeScale = 0;
        Enter();
        yield return new WaitForSecondsRealtime(.15f);
        Assert.That(settlement.IsSettlementInProgress, Is.True);
        Assert.That(score.Multiplications, Is.Zero);
        Assert.That(returnSignals, Is.Zero);
        Time.timeScale = 10;
        yield return WaitFor(() => !settlement.IsSettlementInProgress);
        Assert.That(score.Multiplications, Is.EqualTo(1));
        Assert.That(portal.Cooldowns, Is.EqualTo(1));
    }

    [Test] public void EmergencyReturnSignalChangesNoScoreOrBallPosition()
    {
        KHS_Script_PlincoFunction.NotifyEmergencyReturn();
        Assert.That(returnSignals, Is.EqualTo(1));
        Assert.That(score.Total, Is.EqualTo(100));
        Assert.That(score.Multiplications, Is.Zero);
        Assert.That(ball.transform.position, Is.EqualTo(originalPosition));
        Assert.That(portal.Cooldowns, Is.Zero);
        Assert.That(settlement.IsSettlementInProgress, Is.False);
    }

    void OnReturn() => returnSignals++;
    void Enter() => settlement.SendMessage("OnTriggerEnter", ballCollider);
    void Set(string field, object value) => typeof(KHS_Script_PlincoFunction)
        .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(settlement, value);
    static IEnumerator WaitFor(System.Func<bool> condition)
    {
        float deadline = Time.realtimeSinceStartup + 2;
        while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(condition(), Is.True, "Timed out waiting for actual Plinko settlement.");
    }
    GameObject Make(string name)
    {
        var go = new GameObject(name);
        objects.Add(go);
        return go;
    }
}
