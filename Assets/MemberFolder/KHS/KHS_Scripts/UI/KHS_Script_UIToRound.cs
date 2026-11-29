using TMPro;
using UnityEngine;

public class KHS_Script_UIToRound : MonoBehaviour
{
    [SerializeField]
    private TextMeshProUGUI tmp;
    private void OnEnable()
    {
        KHS_Script_ScoreManager.Next_Round_Init += UpdateUIRound;
        KHS_Script_ScoreManager.OnScoreChanged += OnScoreChanged;
        UpdateUIRound();
    }
    private void OnDisable()
    {
        KHS_Script_ScoreManager.Next_Round_Init -= UpdateUIRound;
        KHS_Script_ScoreManager.OnScoreChanged -= OnScoreChanged;
    }
    private void Awake()
    {
        if (tmp == null) tmp = GetComponent<TextMeshProUGUI>();
    }

    private void Start()
    {
        UpdateUIRound();
    }

    private void OnScoreChanged(int _) => UpdateUIRound();

    private void UpdateUIRound()
    {
        // The HUD may start before ScoreManager or be hidden during a transition.
        var manager = KHS_Script_ScoreManager.Instance;
        if (manager != null && tmp != null)
            tmp.text = $"{manager.RoundRespone()}";
    }
}
