using System;
using System.Collections.Generic;
using System.Reflection;
using BallARetro.FlipperTests;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public class FlipperInputTests
{
    private GameObject root;
    private KHS_Script_FliperController controller;
    private YJ_Script_Flipper left, right;
    private SimulationMode oldSimulationMode;
    private float oldTimeScale;
    private int countChanges;
    private readonly List<KeyCode> pressedEvents = new List<KeyCode>();

    [SetUp]
    public void SetUp()
    {
        FlipperTestInput.Reset();
        oldTimeScale = Time.timeScale;
        Time.timeScale = 1f;
        oldSimulationMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        root = new GameObject("Flipper input regression");
        root.SetActive(false);
        left = CreateFlipper("Left", KeyCode.Z, -2f, 45f);
        right = CreateFlipper("Right", KeyCode.Slash, 2f, -45f);
        controller = root.AddComponent<KHS_Script_FliperController>();
        controller.fliper_Count = 1;
        Set("flippers", new[] { left, right });
        root.SetActive(true);
        Call("Start");
        countChanges = 0;
        pressedEvents.Clear();
        KHS_Script_FliperController.FliperCountChangeEvt += OnCountChanged;
        KHS_Script_FliperController.OnFlipperPressed += OnPressed;
    }

    [TearDown]
    public void TearDown()
    {
        KHS_Script_FliperController.FliperCountChangeEvt -= OnCountChanged;
        KHS_Script_FliperController.OnFlipperPressed -= OnPressed;
        if (root != null) Object.DestroyImmediate(root);
        FlipperTestInput.Reset();
        Physics.simulationMode = oldSimulationMode;
        Time.timeScale = oldTimeScale;
    }

    [TestCase(KeyCode.Z)]
    [TestCase(KeyCode.Slash)]
    public void FinalUseOnlyMovesThePressedFlipper(KeyCode key)
    {
        Frame(key);
        AssertSides(key == KeyCode.Z, key == KeyCode.Slash);
        Assert.That(controller.fliper_Count, Is.EqualTo(1), "Input alone does not spend a hit.");
        EndBallContact();
        Frame(key);
        Assert.That(controller.fliper_Count, Is.Zero);
        Assert.That(countChanges, Is.EqualTo(1));
        AssertSides(key == KeyCode.Z, key == KeyCode.Slash);
        AssertRotations(key == KeyCode.Z, key == KeyCode.Slash);
    }

    [Test]
    public void FinalUseSupportsBothKeysWhenBothWereHeld()
    {
        Frame(KeyCode.Z, KeyCode.Slash);
        EndBallContact();
        Frame(KeyCode.Z, KeyCode.Slash);
        Assert.That(controller.fliper_Count, Is.Zero);
        Assert.That(countChanges, Is.EqualTo(1));
        AssertSides(true, true);
        AssertRotations(true, true);
    }

    [TestCase(KeyCode.Z)]
    [TestCase(KeyCode.Slash)]
    public void CollisionBeforeUpdateUsesCurrentKeysInsteadOfStalePressedState(KeyCode key)
    {
        FlipperTestInput.NextFrame(key);
        AssertSides(false, false);
        EndBallContact();
        Call("Update");
        Assert.That(controller.fliper_Count, Is.Zero);
        AssertSides(key == KeyCode.Z, key == KeyCode.Slash);
    }

    [TestCase(KeyCode.Z, KeyCode.Slash)]
    [TestCase(KeyCode.Slash, KeyCode.Z)]
    public void PressingOppositeKeyAfterFinalUseDoesNotActivateIt(KeyCode first, KeyCode later)
    {
        Frame(first);
        EndBallContact();
        Frame(first, later);
        AssertSides(first == KeyCode.Z, first == KeyCode.Slash);
        Assert.That(pressedEvents, Is.EqualTo(new[] { first }), "Exhausted opposite input must not emit a press.");
        EndBallContact();
        Assert.That(controller.fliper_Count, Is.Zero);
        Assert.That(countChanges, Is.EqualTo(1));
    }

    [TestCase(KeyCode.Z)]
    [TestCase(KeyCode.Slash)]
    public void ReleasingFinalKeyKeepsOnlyThatFlipperForTheGracePeriod(KeyCode key)
    {
        Frame(key);
        EndBallContact();
        Assert.That(Get<float>("lastFlipperEndTime") - Time.time, Is.EqualTo(0.75f).Within(0.001f));
        Frame();
        AssertSides(key == KeyCode.Z, key == KeyCode.Slash);
        AssertRotations(key == KeyCode.Z, key == KeyCode.Slash);
    }

    [TestCase(KeyCode.Z)]
    [TestCase(KeyCode.Slash)]
    public void GraceExpiryReleasesBothFlippersEvenWithKeysHeld(KeyCode key)
    {
        Frame(key);
        EndBallContact();
        Frame(key);
        Set("lastFlipperEndTime", Time.time);
        Frame(KeyCode.Z, KeyCode.Slash);
        AssertSides(false, false);
        AssertRotations(false, false);
        Frame(KeyCode.Z, KeyCode.Slash);
        AssertSides(false, false);
        Assert.That(controller.fliper_Count, Is.Zero);
    }

    [TestCase(KeyCode.Z)]
    [TestCase(KeyCode.Slash)]
    public void NonfinalUseStillTracksEachKeyAndRelease(KeyCode key)
    {
        controller.fliper_Count = 2;
        Frame(key);
        EndBallContact();
        Frame(key);
        Assert.That(controller.fliper_Count, Is.EqualTo(1));
        AssertSides(key == KeyCode.Z, key == KeyCode.Slash);
        Frame();
        AssertSides(false, false);
        AssertRotations(false, false);
    }

    [TestCase(KeyCode.Z, KeyCode.Slash)]
    [TestCase(KeyCode.Slash, KeyCode.Z)]
    public void RespawnClearsFinalUseAndAllowsTheOtherFlipper(KeyCode first, KeyCode next)
    {
        Frame(first);
        EndBallContact();
        Frame(first);
        KHS_Script_ScoreManager.Respawn();
        Frame(next);
        Assert.That(controller.fliper_Count, Is.EqualTo(1));
        AssertSides(next == KeyCode.Z, next == KeyCode.Slash);
        EndBallContact();
        Frame(next);
        Assert.That(controller.fliper_Count, Is.Zero);
        AssertSides(next == KeyCode.Z, next == KeyCode.Slash);
    }

    [TestCase(KeyCode.Z, KeyCode.Slash)]
    [TestCase(KeyCode.Slash, KeyCode.Z)]
    public void RespawnAfterReleasingFinalKeyDoesNotLeaveItLatched(KeyCode first, KeyCode next)
    {
        Frame(first);
        EndBallContact();
        Frame();
        KHS_Script_ScoreManager.Respawn();
        Frame(next);
        Assert.That(controller.fliper_Count, Is.EqualTo(1));
        AssertSides(next == KeyCode.Z, next == KeyCode.Slash);
        AssertRotations(next == KeyCode.Z, next == KeyCode.Slash);
    }

    [TestCase(KeyCode.Z, KeyCode.Slash)]
    [TestCase(KeyCode.Slash, KeyCode.Z)]
    public void ReplenishingCountDuringGraceRestoresIndependentInput(KeyCode first, KeyCode next)
    {
        Frame(first);
        EndBallContact();
        Frame();
        controller.fliper_Count += 5;
        Frame(next);
        AssertSides(true, true);
        Set("lastFlipperEndTime", Time.time);
        Frame(next);
        Assert.That(controller.fliper_Count, Is.EqualTo(5));
        AssertSides(next == KeyCode.Z, next == KeyCode.Slash);
        AssertRotations(next == KeyCode.Z, next == KeyCode.Slash);
    }

    [Test]
    public void ContactExitWithoutInputDoesNotSpendTheLastUse()
    {
        Frame();
        EndBallContact();
        Frame();
        Assert.That(controller.fliper_Count, Is.EqualTo(1));
        Assert.That(countChanges, Is.Zero);
        AssertSides(false, false);
    }

    private YJ_Script_Flipper CreateFlipper(string name, KeyCode key, float x, float angle)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform);
        go.transform.position = new Vector3(x, 0f, 0f);
        var body = go.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;
        var collider = go.AddComponent<BoxCollider>();
        collider.isTrigger = true;
        return new YJ_Script_Flipper { rigidbody = body, inputKey = key, flipperAngle = angle, invisibleCollider = collider };
    }

    private void Frame(params KeyCode[] keys)
    {
        FlipperTestInput.NextFrame(keys);
        Call("Update");
    }

    private static void EndBallContact()
    {
        // Drive the production collision event; the controller does not inspect Collision.
        var field = typeof(KHS_Script_FliperDumpManager).GetField("OffFliperCollision", BindingFlags.NonPublic | BindingFlags.Static);
        ((Action<Collision>)field.GetValue(null))?.Invoke(null);
    }

    private void AssertSides(bool leftPressed, bool rightPressed)
    {
        Assert.That(left.isPressed, Is.EqualTo(leftPressed), "Left flipper activation");
        Assert.That(right.isPressed, Is.EqualTo(rightPressed), "Right flipper activation");
        Assert.That(left.invisibleCollider.isTrigger, Is.EqualTo(!leftPressed), "Left blocking collider");
        Assert.That(right.invisibleCollider.isTrigger, Is.EqualTo(!rightPressed), "Right blocking collider");
    }

    private void AssertRotations(bool leftPressed, bool rightPressed)
    {
        for (int i = 0; i < 4; i++)
        {
            Call("FixedUpdate");
            Physics.Simulate(Time.fixedDeltaTime);
        }
        Assert.That(Quaternion.Angle(left.rigidbody.rotation, leftPressed ? left.activeRotation : left.restRotation), Is.LessThan(0.1f));
        Assert.That(Quaternion.Angle(right.rigidbody.rotation, rightPressed ? right.activeRotation : right.restRotation), Is.LessThan(0.1f));
    }

    private void OnCountChanged() => countChanges++;
    private void OnPressed(KeyCode key) => pressedEvents.Add(key);
    private void Call(string name) => typeof(KHS_Script_FliperController).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(controller, null);
    private void Set(string name, object value) => typeof(KHS_Script_FliperController).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(controller, value);
    private T Get<T>(string name) => (T)typeof(KHS_Script_FliperController).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
}
