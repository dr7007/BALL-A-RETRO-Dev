using System;
using UnityEngine;

// Opening or closing an overlay changes the state below any open system menu.
// The menu observes this transition instead of restoring its stale opening snapshot.
public static class PSH_Script_GameplayInput
{
    public static event Action Resumed;
    public static event Action PausedForUI;

    public static void PauseForUI()
    {
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        PausedForUI?.Invoke();
    }

    public static void Resume()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        Resumed?.Invoke();
    }
}
