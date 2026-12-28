using static DesktopText;
using UnityEngine;
using Keys = UnityEngine.Input;

public sealed partial class FiremanDesktop
{
    bool watching, partnerPaused;
    int LocalIndex => Guest ? 1 : 0;
    bool CanWatch => link != null && playing && !loading && !waiting && !won &&
        waitingAtExit == LocalIndex + 1 && page == Page.None && !hostPaused;

    void UpdateView()
    {
        if (!CanWatch)
        {
            watching = false;
            return;
        }
        if (Keys.GetKeyDown(KeyCode.Tab)) watching = !watching;
        if (watching && (Held(0) || Held(1) || Held(4))) watching = false;
    }

    void TeamInfo()
    {
        Fill(25, 158, 176, 42, Navy);
        Label(25, 158, 176, 42, L("Монеты   ", "Coins   ") + Game.pieceOwned, 21, Gold);
        if (waitingAtExit != 0 && !waiting && !hostPaused)
        {
            Fill(452, 92, 376, 44, Navy);
            Label(452, 92, 376, 44, L("У выхода  1/2     Ждём P", "Exit  1/2     Waiting for P") + (3 - waitingAtExit), 22, Gold);
            if (CanWatch && Button(495, 145, 290, 48, watching ? L("К себе   [Tab]", "Return   [Tab]") : L("Наблюдать   [Tab]", "Watch   [Tab]"), watching, 20))
                watching = !watching;
        }
        if (link == null || waiting) return;
        int viewer = watching ? 1 - LocalIndex : LocalIndex;
        var other = GameManager.pompiers[1 - viewer];
        var pos = GameManager.mainCamera.WorldToScreenPoint(other.transform.position);
        if (pos.x > 0 && pos.x < Screen.width && pos.y > 0 && pos.y < Screen.height) return;
        float dx = pos.x - Screen.width * .5f, dy = Screen.height * .5f - pos.y;
        float k = 1 / Mathf.Max(Mathf.Abs(dx) / 536, Mathf.Abs(dy) / 228);
        float x = 640 + dx * k, y = 360 + dy * k;
        Vector2 delta = other.transform.localPosition - GameManager.pompiers[viewer].transform.localPosition;
        int distance = Mathf.RoundToInt(delta.magnitude / 50);
        Fill(x - 84, y - 23, 168, 46, Navy);
        var color = viewer == 0 ? Ice : Gold;
        Label(x - 45, y - 22, 129, 44, "P" + (2 - viewer) + "   " + distance + L(" кл.", " tiles"), 19, color);
        var matrix = GUI.matrix;
        GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(x - 59, y, 0),
            Quaternion.Euler(0, 0, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg), Vector3.one);
        Fill(-13, -2, 24, 5, color);
        for (int i = 0; i < 10; i++) Fill(4 + i, i - 10, 2, 21 - 2 * i, color);
        GUI.matrix = matrix;
    }
}
