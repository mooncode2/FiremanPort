using UnityEngine;

public sealed partial class FiremanDesktop
{
    Transform backdrop;
    Vector3 beforePhysics;
    bool havePhysicsSample;
    float normalSize;
    int waitingAtExit;
    static bool Team => Special() && app.coop;

    // Only the camera branch in Pompier.Update uses this hook. The original
    // single-player look-ahead must not compete with LateUpdate in co-op.
    public static bool SkipCamera(int playerIndex) => Team || playerIndex != 0;

    void FollowTeam()
    {
        var pair = GameManager.pompiers;
        var local = pair[Guest ? 1 : 0];
        Game.waterBarre.fillAmount = .12f + .76f * (float)water.GetValue(local);
        if (waiting || hostPaused || Time.deltaTime <= 0) return;
        var camera = GameManager.mainCamera;
        var focus = watching ? pair[1 - LocalIndex].transform.position : local.transform.position;
        float blend = Time.deltaTime / (.075f + Time.deltaTime);
        if (link == null)
        {
            // One keyboard shares a viewport. Fit both players without moving either body.
            var delta = pair[1].transform.position - focus;
            focus += delta * .5f;
            float span = Mathf.Max(Mathf.Abs(delta.x) / camera.aspect, Mathf.Abs(delta.y));
            float size = Mathf.Max(normalSize, span * .5f + normalSize * .32f);
            camera.orthographicSize = Mathf.Lerp(camera.orthographicSize, size, blend);
        }
        else if (!watching && havePhysicsSample && (focus - beforePhysics).sqrMagnitude < .25f)
        {
            // Interpolate only the render target between fixed physics ticks.
            // The collider and network history always use the simulation pose.
            float fraction = (Time.time - Time.fixedTime) / Time.fixedDeltaTime;
            focus = Vector3.Lerp(beforePhysics, focus, fraction);
        }
        // The original background is sized once at scene load. Give it enough
        // overscan for camera motion and keep it covering the shared viewport.
        if (backdrop != null)
        {
            float height = camera.orthographicSize * 2.08f;
            backdrop.localScale = new Vector3(height * camera.aspect * GameManager.uiScaleX,
                height * GameManager.uiScaleY, backdrop.localScale.z);
        }
        var current = camera.transform.position;
        focus.y += .06f;
        focus.z = current.z;
        if (link != null)
        {
            // Tiny collision impulses at a wall must not keep moving the view.
            float tolerance = normalSize * .008f;
            if (Mathf.Abs(focus.x - current.x) < tolerance) focus.x = current.x;
            if (Mathf.Abs(focus.y - current.y) < tolerance) focus.y = current.y;
        }
        // Snap only on a large discontinuity such as using an actual portal.
        camera.transform.position = (focus - current).sqrMagnitude > 4f * camera.orthographicSize * camera.orthographicSize
            ? focus : Vector3.Lerp(current, focus, blend);
    }

    // The original game also uses camera bounds to suspend gameplay. Keep
    // objects near either player active, independently of the local viewport.
    public static Transform ActivityOrigin(Camera camera, Component item)
    {
        if (!Team || app.loading) return camera.transform;
        var pos = item.transform.position;
        for (int i = 0; i < 2; i++)
        {
            var player = GameManager.pompiers[i].transform;
            var offset = player.position - pos;
            if (Mathf.Abs(offset.x) <= GameManager.tailleZoneX && Mathf.Abs(offset.y) <= GameManager.tailleZoneY)
                return player;
        }
        return camera.transform;
    }

    public static int DecorRange(int original)
    {
        if (!Team || app.loading || app.link != null || app.normalSize <= 0) return original;
        return Mathf.CeilToInt(original * GameManager.mainCamera.orthographicSize / app.normalSize);
    }

    static bool AtExit(Pompier player, Vector3 door)
    {
        var delta = player.transform.localPosition - door;
        return Mathf.Abs(delta.x) < 20 && Mathf.Abs(delta.y) < 20 && !(bool)dead.GetValue(player);
    }

    public static bool TeamExit(Exit exit)
    {
        if (!Team) return false;
        if (app.loading || app.waiting || app.won || Game.Status != GameManager.RUNNING) return true;
        var pair = GameManager.pompiers;
        var door = exit.transform.localPosition;
        bool first = AtExit(pair[0], door), second = AtExit(pair[1], door);
        app.waitingAtExit = first == second ? 0 : first ? 1 : 2;
        if (first && second && !app.Guest)
        {
            pair[1].stopWalk();
            Game.finishLevel();
        }
        return true;
    }
}
