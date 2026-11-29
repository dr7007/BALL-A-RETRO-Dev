// Only for the isolated UI fixture. Physics/state eligibility is tested with the
// production recovery controller in its separate fixture and actual game scene.
using UnityEngine;

public sealed class YJ_Script_BallRecoveryController : MonoBehaviour
{
    public static YJ_Script_BallRecoveryController Current { get; private set; }
    public bool CanRequestRecovery { get; set; } = true;
    public bool IsConfirmationOpen { get; private set; }
    public int Requests, Confirmations, Cancellations;
    public PSH_Script_BallRescuePanel Panel { get; private set; }
    private PSH_Script_SettingController settings;

    public void Initialize(PSH_Script_SettingController owner)
    {
        settings = owner;
        Current = this;
        Panel = PSH_Script_BallRescuePanel.Create();
    }
    public bool RequestConfirmation()
    {
        if (!CanRequestRecovery || IsConfirmationOpen) return false;
        Requests++;
        IsConfirmationOpen = true;
        Panel.Show(Confirm, CancelConfirmation);
        return true;
    }
    public void CancelConfirmation()
    {
        if (!IsConfirmationOpen) return;
        Cancellations++;
        IsConfirmationOpen = false;
        Panel.Hide();
    }
    private void Confirm()
    {
        if (!IsConfirmationOpen) return;
        Confirmations++;
        IsConfirmationOpen = false;
        Panel.Hide();
        settings.CloseMenu();
    }
    private void OnDestroy()
    {
        if (Current == this) Current = null;
        if (Panel != null) Object.DestroyImmediate(Panel.gameObject);
    }
}
