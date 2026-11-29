// Ordinary camera/audio fixtures leave demo gameplay disabled. Startup tests
// opt into only its choice admission seam; actual demo rules run in scene tests.
using UnityEngine;
public sealed class BallARetroDemoRun : MonoBehaviour
{
    public static BallARetroDemoRun TestCurrent;
    public static BallARetroDemoRun Current => TestCurrent;
    public bool IsEnabled => TestCurrent == this;
    public int PicksTaken { get; private set; }
    public static bool BlocksLaunch => Current != null && Current.PicksTaken == 0;
    public bool CanChoose(int round) => IsEnabled && PicksTaken < round;
    public bool TryBeginPick(int round)
    {
        if (!CanChoose(round)) return false;
        PicksTaken++;
        return true;
    }
    public void NotifyStateChanged() { }
}
