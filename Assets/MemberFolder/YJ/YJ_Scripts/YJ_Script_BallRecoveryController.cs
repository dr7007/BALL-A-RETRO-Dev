using UnityEngine;
using UnityEngine.Rendering;

// User-confirmed recovery from the main, Plinko and roulette tables. Active
// portal, rail, scoring and presentation sequences retain ownership of the ball.
[DisallowMultipleComponent]
public sealed class YJ_Script_BallRecoveryController : MonoBehaviour
{
    public static YJ_Script_BallRecoveryController Current { get; private set; }
    public bool IsConfirmationOpen { get; private set; }

    [SerializeField, Min(1f)] private float idleSeconds = 10f;
    [SerializeField, Min(.01f)] private float movementRadius = .18f;
    [SerializeField] private Vector3[] recoveryPositions = {
        new Vector3(0f, 1.1f, 4.5f), new Vector3(-.5f, 1.1f, 4.5f), new Vector3(0f, 1.1f, 5f)
    };
    private YJ_Script_BallController ball;
    private Rigidbody body;
    private SphereCollider sphere;
    private KHS_Script_PlungerController plunger;
    private KHS_Script_CameraManager cameras;
    private YJ_Script_RoulettePhysicsController roulette;
    private KHS_Script_PlincoFunction[] bonusReturns;
    private KHS_Script_CameraRoulette[] bonusTrackers;
    private PSH_Script_SettingController settings;
    private PSH_Script_BallRescuePanel panel;
    private Transform recoveryOrigin;
    private bool initialized, monitorOpen, roundOpen, tracking, suppressed, runEnded;
    private Vector3 progressPosition, dismissedPosition;
    private float stationaryTime, previousTimeScale;
    private bool previousCursorVisible;
    private CursorLockMode previousCursorLock;
    private int requestedCameraIndex = -1;
    private readonly Collider[] overlaps = new Collider[64];

    public void Initialize(PSH_Script_SettingController menu)
    {
        if (initialized) return;
        settings = menu;
        ball = FindInScene<YJ_Script_BallController>();
        plunger = FindInScene<KHS_Script_PlungerController>();
        cameras = FindInScene<KHS_Script_CameraManager>();
        roulette = FindInScene<YJ_Script_RoulettePhysicsController>();
        bonusReturns = FindAllInScene<KHS_Script_PlincoFunction>();
        bonusTrackers = FindAllInScene<KHS_Script_CameraRoulette>();
        if (ball != null)
        {
            body = ball.GetComponent<Rigidbody>();
            sphere = ball.GetComponent<SphereCollider>();
            recoveryOrigin = ball.transform.parent;
        }
        initialized = true;
        Current = this;
    }

    private T FindInScene<T>() where T : Component
    {
        foreach (var candidate in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene) return candidate;
        return null;
    }

    private T[] FindAllInScene<T>() where T : Component => System.Array.FindAll(
        FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None),
        item => item.gameObject.scene == gameObject.scene);

    private void OnEnable()
    {
        monitorOpen = roundOpen = false;
        ResetTracking();
        if (initialized) Current = this;
        KHS_Script_CameraManager.MonitorEvt += OnMonitor;
        KHS_Script_UIImgFunc.RoundUIEvt += OnRound;
        KHS_Script_ResetController.OnReset += OnRunEnded;
        KHS_Script_ScoreManager.OnGameOver += OnRunEnded;
        KHS_Script_ScoreManager.OnGameClear += OnRunEnded;
        PSH_Script_GameplayInput.Resumed += KeepConfirmationPaused;
    }

    private void OnDisable()
    {
        KHS_Script_CameraManager.MonitorEvt -= OnMonitor;
        KHS_Script_UIImgFunc.RoundUIEvt -= OnRound;
        KHS_Script_ResetController.OnReset -= OnRunEnded;
        KHS_Script_ScoreManager.OnGameOver -= OnRunEnded;
        KHS_Script_ScoreManager.OnGameClear -= OnRunEnded;
        PSH_Script_GameplayInput.Resumed -= KeepConfirmationPaused;
        AbortForTransition();
        if (Current == this) Current = null;
    }

    private void OnDestroy()
    {
        if (panel != null) Destroy(panel.gameObject);
    }

    private void OnMonitor(bool open)
    {
        monitorOpen = open;
        ResetTracking();
        if (open) AbortForTransition();
    }

    private void OnRound(bool open)
    {
        roundOpen = open;
        ResetTracking();
        if (open) AbortForTransition();
    }

    public bool CanRequestRecovery
    {
        get
        {
            var score = KHS_Script_ScoreManager.Instance;
            if (!initialized || runEnded || !isActiveAndEnabled || ball == null || !ball.CanEmergencyRescue
                || body == null || !body.detectCollisions || sphere == null || !sphere.enabled || sphere.isTrigger
                || score == null || !score.IsPlaying || score.IsTutorialRun
                || plunger == null || plunger.isBallReady || plunger.tutorialForceLock
                || monitorOpen || roundOpen || !KHS_Script_CameraManager.IsRoundCameraReady
                || cameras == null || !cameras.CanEmergencyRecovery
                || cameras.cameraGos == null || cameras.cameraGos.Length == 0
                || cameras.cameraGos[0] == null) return false;
            // The roulette's normal stop/result/hide sequence lasts twelve
            // seconds. Plinko switches to main before its delayed ejection, so
            // protect settlements across every camera, including the main view.
            if (roulette != null && roulette.IsSequenceInProgress) return false;
            foreach (var returning in bonusReturns)
                if (returning != null && returning.IsSettlementInProgress) return false;
            int index = RecoveryCameraIndex();
            return index >= 0
                && (Time.timeScale > 0f || IsConfirmationOpen || (settings != null && settings.PausedRunningGameplay));
        }
    }

    private int RecoveryCameraIndex()
    {
        for (int i = 0; i < cameras.cameraGos.Length; i++)
        {
            if (i != 0 && i != 1 && i != 3) continue;
            var go = cameras.cameraGos[i];
            var view = go != null ? go.GetComponent<Camera>() : null;
            if (view == null || !view.isActiveAndEnabled) continue;
            if (i == 1 && bonusReturns.Length == 0) return -1;
            if (i == 3 && (roulette == null || !roulette.isActiveAndEnabled)) return -1;
            return i;
        }
        return -1;
    }

    private bool CanObserve => CanRequestRecovery && Time.timeScale > 0f
        && !IsConfirmationOpen && !PSH_Script_SettingController.IsMenuOpen;

    private void Update()
    {
        // Pauses do not run FixedUpdate; discard progress on the same frame.
        if (!CanObserve) ResetTracking();
    }

    private void FixedUpdate()
    {
        if (!CanObserve) { ResetTracking(); return; }
        Vector3 position = body.position;
        float radiusSquared = movementRadius * movementRadius;
        if (suppressed)
        {
            if ((position - dismissedPosition).sqrMagnitude <= radiusSquared) return;
            suppressed = false;
            ResetTracking();
        }
        // A wedged ball may vibrate without making progress, so do not use speed.
        if (!tracking || (position - progressPosition).sqrMagnitude > radiusSquared)
        {
            tracking = true;
            progressPosition = position;
            stationaryTime = 0f;
            return;
        }
        stationaryTime += Time.fixedDeltaTime;
    }

    private void LateUpdate()
    {
        // Physics trigger callbacks may claim the ball after FixedUpdate.
        // Recheck once they have started any normal bonus/portal sequence.
        if (CanObserve && stationaryTime >= idleSeconds) RequestConfirmation();
    }

    public bool RequestConfirmation()
    {
        if (IsConfirmationOpen || !CanRequestRecovery) return false;
        previousTimeScale = Time.timeScale;
        previousCursorVisible = Cursor.visible;
        previousCursorLock = Cursor.lockState;
        requestedCameraIndex = RecoveryCameraIndex();
        IsConfirmationOpen = true;
        ResetTracking();
        if (panel == null) panel = PSH_Script_BallRescuePanel.Create();
        panel.Show(ConfirmRecovery, CancelConfirmation);
        KeepConfirmationPaused();
        return true;
    }

    private void KeepConfirmationPaused()
    {
        if (!IsConfirmationOpen) return;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void CancelConfirmation()
    {
        if (!IsConfirmationOpen) return;
        suppressed = body != null;
        if (body != null) dismissedPosition = body.position;
        CloseConfirmation();
        Time.timeScale = previousTimeScale;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
    }

    private void ConfirmRecovery()
    {
        if (!IsConfirmationOpen) return;
        // Revalidate on click: a retry, round transition, or obstructed drop must
        // never move an old ball or resume a different screen's gameplay.
        if (!CanRequestRecovery || RecoveryCameraIndex() != requestedCameraIndex
            || !TryFindRecoveryPosition(out Vector3 destination))
        {
            panel.ShowUnavailable();
            return;
        }
        bool leavingBonus = requestedCameraIndex == 1 || requestedCameraIndex == 3;
        if (requestedCameraIndex == 3) roulette.ResetForEmergencyRecovery();
        ball.SetControlMode(YJ_Script_BallController.ControlMode.Pinball);
        ball.ReleaseForFalling(Vector3.down, false);
        body.position = destination;
        body.angularVelocity = Vector3.zero;
        body.WakeUp();
        // Use the normal return notification for the view, score routing,
        // camera tracking and bonus blocker. No multiplier or extra award.
        if (leavingBonus)
        {
            // Disabled cameras do not receive the normal return notification.
            foreach (var tracker in bonusTrackers)
                if (tracker != null) tracker.StopTrackingForEmergencyRecovery();
            KHS_Script_PlincoFunction.NotifyEmergencyReturn();
        }
        suppressed = false;
        CloseConfirmation();
        // No ball-out/reset events: score, ball credits and flipper uses survive.
        if (settings != null && PSH_Script_SettingController.IsMenuOpen) settings.CloseMenu();
        PSH_Script_GameplayInput.Resume();
    }

    private bool TryFindRecoveryPosition(out Vector3 destination)
    {
        Physics.SyncTransforms();
        Vector3 scale = sphere.transform.lossyScale;
        float radius = sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        foreach (Vector3 localPosition in recoveryPositions)
        {
            Vector3 point = recoveryOrigin != null ? recoveryOrigin.TransformPoint(localPosition) : localPosition;
            Vector3 center = point + sphere.transform.TransformVector(sphere.center);
            RaycastHit? support = null;
            foreach (var hit in Physics.RaycastAll(center, Vector3.down, 3f, Physics.AllLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.attachedRigidbody == body) continue;
                if (!support.HasValue || hit.distance < support.Value.distance) support = hit;
            }
            if (!support.HasValue || !support.Value.collider.CompareTag("Playfield")
                || support.Value.normal.y < .8f || support.Value.distance < radius + .02f) continue;
            Vector3 landing = center;
            landing.y = support.Value.point.y + radius + .03f;
            int count = Physics.OverlapCapsuleNonAlloc(center, landing, radius + .01f, overlaps,
                Physics.AllLayers, QueryTriggerInteraction.Collide);
            bool clear = count < overlaps.Length;
            for (int i = 0; clear && i < count; i++)
            {
                var other = overlaps[i];
                if (other.attachedRigidbody == body) continue;
                // Post-processing volumes cover the entire table. Gameplay
                // triggers (portals, scoring switches, etc.) remain obstacles.
                if (other.isTrigger && other.GetComponent<Volume>() != null) continue;
                clear = false;
            }
            if (clear) { destination = point; return true; }
        }
        destination = default;
        return false;
    }

    private void CloseConfirmation()
    {
        IsConfirmationOpen = false;
        if (panel != null) panel.Hide();
        ResetTracking();
    }

    private void AbortForTransition()
    {
        // The new scene/round owns time and pointer state. Never resume it here.
        CloseConfirmation();
        suppressed = false;
    }

    private void OnRunEnded()
    {
        runEnded = true;
        AbortForTransition();
    }

    private void ResetTracking() { tracking = false; stationaryTime = 0f; }
}
