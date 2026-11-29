using PSH;
using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class KHS_Script_ResetController : MonoBehaviour
{
    public static event Action OnGameStart;
    public static event Action OnReset;
    public string gameSceneName;
    public string lobbySceneName;
    public Canvas buttonCanvas;

    private bool isClear = false;

    private void Start()
    {
        isClear = false;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    void Update()
    {
        if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            && Input.GetKeyDown(KeyCode.R))
        {
            GameResetFunc();
        }
        if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            && Input.GetKeyDown(KeyCode.M))
        {
            ButtonSwitch();
        }
        if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            && Input.GetKeyDown(KeyCode.L))
        {
            GameGoToLobbyFunc();
        }
            //if(isClear)
            //{
            //    if (Input.GetKeyDown(KeyCode.R))
            //    {
            //        GameResetFunc();
            //    }
            //    else if (Input.anyKeyDown)
            //    {
            //        GameGoToLobbyFunc();
            //    }
            //}
            //else
            //{
            //    if (Input.GetKeyDown(KeyCode.R))
            //    {
            //        GameResetFunc();
            //    }
            //}
        }

#endif

    private void OnEnable()
    {
        KHS_Script_ScoreManager.OnGameClear += GameClear;
        KHS_Script_ScoreManager.OnGameOver += GameOver;
    }

    private void OnDisable()
    {
        KHS_Script_ScoreManager.OnGameClear -= GameClear;
        KHS_Script_ScoreManager.OnGameOver -= GameOver;
    }

    private void GameOver() { isClear = false; }
    private void GameClear() { isClear = true; }

    public void GameResetFunc()
    {
        // Scene loading is unscaled. Keep the outgoing ball/input stopped until
        // the new scene finishes its round-one banner and starter selection.
        Time.timeScale = 0f;

        CJS_Script_ChoiceState.I?.ResetForNewRun();

        OnReset?.Invoke();
        Debug.Log("[Reset] Reload GameScene");
        if (PSH_Script_SceneLoader.Instance != null)
            PSH_Script_SceneLoader.Instance.LoadSceneAsyncByName(gameSceneName, false);
        else
            SceneManager.LoadScene(gameSceneName);
    }

    public void GameGoToLobbyFunc()
    {
        Time.timeScale = 1f;

        CJS_Script_ChoiceState.I?.ResetForNewRun();

        OnReset?.Invoke();
        Debug.Log("[Reset] Go Lobby");
        PSH_Script_GameSceneDirector.ResetIntroFlag();
        if (PSH_Script_SceneLoader.Instance != null)
            PSH_Script_SceneLoader.Instance.LoadSceneAsyncByName(lobbySceneName, false);
        else
            SceneManager.LoadScene(lobbySceneName); // Also support starting a play scene directly in the editor.
    }
    private void ButtonSwitch()
    {
        buttonCanvas.enabled = !buttonCanvas.enabled;
    }
}
