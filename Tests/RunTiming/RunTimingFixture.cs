// Only unrelated scene actors are replaced. The timer, round progression,
// terminal state/events and result labels execute their production code.
using System;
using UnityEngine;

public static class KHS_Script_ResetController { public static event Action OnReset; }
public static class KHS_Script_DumpManager
{
    public static event Action<Collider> OnBallTrigger;
    public static event Action<Collision> OnBallCollision;
    public static event Action<int, Vector3> OnScoreAt;
}
public static class KHS_Script_PortalController { public static event Action<int> portalEvt; }
public static class KHS_Script_PlincoFunction { public static event Action ReturnPortalEvt; }
public static class KHS_Script_FliperDumpManager { public static event Action<Collision> OnFliperCollision; }
namespace PSH { public static class PSH_Script_SceneLoader { public static event Action OnSceneLoadStart; } }
public class KHS_Script_FliperController : MonoBehaviour { public int fliper_Count = 10; }
public class KHS_Script_CameraManager : MonoBehaviour
{
    public static bool IsRoundCameraReady = true;
    public static event Action<bool> MonitorEvt;
    public GameObject[] cameraGos;
}
public class CJS_Script_CameraShaker : MonoBehaviour { public void OnScored(int amount) { } }
public class YJ_Script_BallController : MonoBehaviour
{
    private int credits = 1;
    public int GetBallCount() => credits;
    public void SetBallCount(int amount) => credits = amount;
    public void ConfigureRunBallCredits(int amount) => credits = amount;
}
public class CJS_Script_GameOverUI : MonoBehaviour
{
    public bool autoSubmitOnShow;
    public void SetFinalScore(int score) { }
    public void Show(int score) { }
}
public class CJS_Script_PinballRankingService : MonoBehaviour
{
    public sealed class Response { public int rank; }
    public void SubmitScore(int score, string mode, int level, Action<Response> onDone,
        Action<string> onFail, int step = 1) { }
}
