// The production recovery controller and Unity physics run unchanged. Scene,
// menu and ball ownership seams make intentional stops and stale callbacks deterministic.
using System;
using UnityEngine;

public sealed class YJ_Script_BallController : MonoBehaviour
{
    public enum ControlMode { Pinball, PacMan }
    public ControlMode Mode;
    public int Credits = 2, Releases;
    public Transform OriginalParent;
    public bool CanEmergencyRescue => isActiveAndEnabled && Mode == ControlMode.Pinball
        && GetComponent<Rigidbody>() != null && !GetComponent<Rigidbody>().isKinematic;
    public int GetBallCount() => Credits;
    public void SetControlMode(ControlMode mode) => Mode = mode;
    public void ReleaseForFalling(Vector3 velocity, bool roulette)
    {
        Releases++;
        transform.SetParent(OriginalParent, true);
        var body = GetComponent<Rigidbody>();
        body.isKinematic = false;
        body.constraints &= ~RigidbodyConstraints.FreezePositionY;
        body.linearVelocity = velocity;
    }
}
public sealed class KHS_Script_ScoreManager : MonoBehaviour
{
    public static KHS_Script_ScoreManager Instance { get; private set; }
    public static event Action OnGameOver, OnGameClear;
    public bool IsPlaying = true;
    public bool IsTutorialRun;
    public bool HasEnded => !IsPlaying;
    public int curScore = 2350;
    void Awake() => Instance = this;
    void OnDestroy() { if (Instance == this) Instance = null; }
    public void EndRun() { IsPlaying = false; OnGameOver?.Invoke(); }
    public void ClearRun() { IsPlaying = false; OnGameClear?.Invoke(); }
}
public sealed class KHS_Script_PlungerController : MonoBehaviour
{
    public bool isBallReady, tutorialForceLock;
}
public sealed class KHS_Script_CameraManager : MonoBehaviour
{
    public static event Action<bool> MonitorEvt;
    public static bool IsRoundCameraReady = true;
    public bool CanEmergencyRecovery = true;
    public GameObject[] cameraGos;
    public static void SetMonitor(bool open) => MonitorEvt?.Invoke(open);
    void OnEnable() => KHS_Script_PlincoFunction.ReturnPortalEvt += ReturnToMain;
    void OnDisable() => KHS_Script_PlincoFunction.ReturnPortalEvt -= ReturnToMain;
    void ReturnToMain()
    {
        for (int i = 0; i < cameraGos.Length; i++) cameraGos[i].SetActive(i == 0);
    }
}
public sealed class YJ_Script_RoulettePhysicsController : MonoBehaviour
{
    public bool IsSequenceInProgress;
    public int EmergencyResets;
    public void ResetForEmergencyRecovery()
    {
        EmergencyResets++;
        IsSequenceInProgress = false;
    }
}
public sealed class KHS_Script_PlincoFunction : MonoBehaviour
{
    public static event Action ReturnPortalEvt;
    public static int EmergencyReturns;
    public bool IsSettlementInProgress;
    public static void NotifyEmergencyReturn()
    {
        EmergencyReturns++;
        ReturnPortalEvt?.Invoke();
    }
}
public sealed class KHS_Script_CameraRoulette : MonoBehaviour
{
    public bool Tracking = true;
    public int Stops;
    public void StopTrackingForEmergencyRecovery()
    {
        Tracking = false;
        Stops++;
    }
}
public static class KHS_Script_UIImgFunc
{
    public static event Action<bool> RoundUIEvt;
    public static void SetOpen(bool open) => RoundUIEvt?.Invoke(open);
}
public static class KHS_Script_ResetController
{
    public static event Action OnReset;
    public static void ResetRun() => OnReset?.Invoke();
}
public sealed class PSH_Script_SettingController : MonoBehaviour
{
    public static bool IsMenuOpen;
    public string gameSceneName = "Main_Scene_Game";
    public bool UnderlyingGameplayRunning = true;
    public bool PausedRunningGameplay => IsMenuOpen && UnderlyingGameplayRunning;
    public int Closes;
    public void CloseMenu()
    {
        if (!IsMenuOpen) return;
        Closes++;
        IsMenuOpen = false;
        Time.timeScale = 1;
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }
}
public sealed class PSH_Script_BallRescuePanel : MonoBehaviour
{
    public static PSH_Script_BallRescuePanel Last;
    public Action Confirm, Cancel;
    public int UnavailableCount;
    public static PSH_Script_BallRescuePanel Create()
    {
        Last = new GameObject("Recovery panel fixture").AddComponent<PSH_Script_BallRescuePanel>();
        Last.gameObject.SetActive(false);
        return Last;
    }
    public void Show(Action confirm, Action cancel)
    { Confirm = confirm; Cancel = cancel; gameObject.SetActive(true); }
    public void Hide() => gameObject.SetActive(false);
    public void ShowUnavailable() => UnavailableCount++;
}
namespace PSH { }
