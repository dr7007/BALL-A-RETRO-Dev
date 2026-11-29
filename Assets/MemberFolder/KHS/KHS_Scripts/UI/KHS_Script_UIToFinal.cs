using TMPro;
using UnityEngine;

public class KHS_Script_UIToFinal : MonoBehaviour
{

    [SerializeField]
    private TextMeshProUGUI timeMTmp;
    [SerializeField]
    private TextMeshProUGUI timeSTmp;
    [SerializeField]
    private TextMeshProUGUI roundTmp;

    private void OnEnable()
    {
        KHS_Script_ScoreManager.OnGameClear += GetFinalInfomation;
        KHS_Script_ScoreManager.OnGameOver += GetFinalInfomation;
        RefreshCompletedRun();
    }
    private void OnDisable()
    {
        KHS_Script_ScoreManager.OnGameClear -= GetFinalInfomation;
        KHS_Script_ScoreManager.OnGameOver -= GetFinalInfomation;
    }

    private void Start() => RefreshCompletedRun();

    private void RefreshCompletedRun()
    {
        var manager = KHS_Script_ScoreManager.Instance;
        if (manager != null && manager.HasEnded) GetFinalInfomation();
    }

    private void GetFinalInfomation()
    {
        var scoreManager = KHS_Script_ScoreManager.Instance;
        if (scoreManager == null) return;
        long totalSeconds = (long)scoreManager.RunElapsedSeconds;

        timeMTmp.text = $"{totalSeconds / 60}";
        timeSTmp.text = $"{totalSeconds % 60}";
        roundTmp.text = $"{scoreManager.RoundRespone()}";
    }
}
