using static DesktopText;
using UnityEngine;
using System;
using Keys = UnityEngine.Input;

public sealed partial class FiremanDesktop : MonoBehaviour
{
    enum Page { None, Settings, Lobby, Wardrobe, Levels, Library, Editor, Pause, Result }
    static FiremanDesktop app;
    Page page, back, afterPlay;
    bool loading, playing, coop, won;
    int releaseFrame, world = 1, level, originalMode;
    byte[] custom;
    string notice;
    float noticeEnd;
    static GameManager Game => GameManager.Instance;
    static VarsManager Vars => VarsManager.Instance;
    static MenusManager MenuScene => MenusManager.Instance;
    static float Now => Time.realtimeSinceStartup;

    public static void Menu()
    {
        if (app == null)
        {
            app = new GameObject("Fireman Desktop").AddComponent<FiremanDesktop>();
            DontDestroyOnLoad(app.gameObject);
            app.ReadSettings();
        }
        app.exitAfterLoad = app.loading = app.playing = false;
        Vars.twoPlayer = false;
        app.custom = null;
        app.waiting = app.hostPaused = false;
        app.ResetWorld();
        app.ResetDrops();
        app.Invoke("PrepareMenu", .6f);
    }

    void PrepareMenu()
    {
        if (MenuScene == null) return;
        foreach (var atlas in Resources.FindObjectsOfTypeAll(typeof(UIAtlas)))
            Register((UIAtlas)atlas);
        foreach (string suffix in new[] { "", "2", "3" })
            Register(Resources.Load("Atlas/AtlasDecor" + suffix, typeof(UIAtlas)) as UIAtlas);
        Register(Resources.Load("Atlas/FireAtlas", typeof(UIAtlas)) as UIAtlas);
        HideLinks();
    }

    void HideLinks()
    {
        foreach (var obj in new[]{MenuScene.ButtonMoreGames, MenuScene.ButtonShare,
                 MenuScene.ButtonFacebook, MenuScene.ButtonAppOfDay, MenuScene.ButtonNewsletter})
            if (obj != null && obj.activeSelf) obj.SetActive(false);
        foreach (var b in FindObjectsOfType(typeof(UIButtonMessage)))
        {
            var button = (UIButtonMessage)b;
            if (button.functionName == "OnClickBtnSettings" || button.functionName == "OnClickBtnShare"
                || button.functionName == "OnClickBtnFacebook" || button.functionName == "OnClickBtnNewsLetter")
                button.gameObject.SetActive(false);
        }
    }

    bool AtHome => MenuScene != null && MenuScene.currentPanel == MenuScene.panelHome &&
        !MenuScene.sensTransition && !MenuScene.panelChangeLog.activeInHierarchy &&
        !MenuScene.panelQuit.activeInHierarchy && !MenuScene.panelDialogHome.activeInHierarchy;

    void Show(Page p)
    {
        page = p;
        releaseFrame = Time.frameCount + 1;
        GUIUtility.keyboardControl = 0;
        binding = -1;
    }
    void Notify(string text) { notice = text; noticeEnd = Now + 3; }
    public static bool Blocked() => app != null && (app.page != Page.None || app.loading ||
        app.releaseFrame >= Time.frameCount || (app.playing && app.Guest));
    public static bool BlockGame() => app != null && (app.loading || app.page == Page.Settings ||
        app.page == Page.Pause || app.page == Page.Result);
    public static bool Special() => app != null && app.playing;
    public static bool Networked() => app != null && app.link != null;
    public static bool Sandbox() => Special() && (app.custom != null || (app.Guest && !app.grantingRelic));
    public static byte[] MapBytes(byte[] original) => Sandbox() && app.custom != null ? app.custom : original;

    void Launch(int w, int n, byte[] map, Page origin)
    {
        if (loading) return;
        if (!playing) originalMode = VarsManager.GameMode;
        afterPlay = origin;
        world = w;
        level = n;
        custom = map;
        ResetDrops();
        won = hostPaused = false;
        playing = loading = true;
        Show(Page.None);
        Vars.worldToLoad = w;
        Vars.levelToLoad = map == null ? n : 4;
        Vars.twoPlayer = coop;
        Vars.loadMenu = Vars.goToLevelSelector = Vars.goToShop = false;
        Vars.loadGame = true;
        if (link != null && !Guest)
        {
            try { SendStart(); }
            catch (Exception e) { Disconnect(e.Message); }
        }
        Time.timeScale = 1;
        UnityEngine.SceneManagement.SceneManager.LoadScene("SceneLoading");
    }

    void Leave()
    {
        if (!playing || loading) return;
        if (link != null && !Guest)
        {
            try { link.Send(new byte[] { Return }); }
            catch (Exception e) { Disconnect(e.Message); return; }
        }
        VarsManager.setGameModeTemporally(originalMode);
        loading = true;
        Vars.loadGame = Vars.goToLevelSelector = Vars.goToShop = false;
        Vars.loadMenu = true;
        Show(afterPlay);
        Time.timeScale = 1;
        UnityEngine.SceneManagement.SceneManager.LoadScene("SceneLoading");
    }

    public static bool Home()
    {
        if (!Special()) return false;
        app.Leave();
        return true;
    }
    public static bool Retry()
    {
        if (!Special()) return false;
        if (!app.Guest) app.Launch(app.world, app.level, app.custom, app.afterPlay);
        return true;
    }
    public static bool Next()
    {
        if (!Special()) return false;
        if (!app.Guest && app.custom == null && app.level < 18)
            app.Launch(app.world, app.level + 1, null, app.afterPlay);
        else Home();
        return true;
    }
    public static bool Finish()
    {
        if (!Special()) return false;
        if (app.Guest || app.loading || app.waiting || app.won || app.page == Page.Result) return true;
        app.won = true;
        if (app.custom == null) return false; // Native campaign rewards on the host.
        app.Result(true);
        return true;
    }
    void Result(bool victory)
    {
        won = victory;
        if (Game.Status == GameManager.RUNNING) Game.Status = GameManager.PAUSED;
        Game.panelPause.gameObject.SetActive(false);
        Show(Page.Result);
        Time.timeScale = 0;
    }
    public static void Respawn(GameManager game, Pompier p)
    {
        if (!Special()) { game.restart(); return; }
        if (app.loading || app.Guest || app.waiting || app.page != Page.None) return;
        game.life--;
        game.updateLifeUI();
        if (game.life > 0) p.returnToBorne();
        else app.Result(false);
    }

    public static Pompier Nearest(GameManager game, Component obj)
    {
        var first = game.Player1;
        if (!Special() || !app.coop || GameManager.pompiers.Count < 2) return first;
        var second = GameManager.pompiers[1];
        if ((bool)dead.GetValue(first)) return second;
        if ((bool)dead.GetValue(second)) return first;
        Vector2 pos = obj.transform.localPosition;
        return ((Vector2)second.transform.localPosition - pos).sqrMagnitude < ((Vector2)first.transform.localPosition - pos).sqrMagnitude
            ? second : first;
    }

    void Resume()
    {
        if (Guest)
        {
            try { link.Send(new byte[] { PauseRequest, round, 0 }); }
            catch (Exception e) { Disconnect(e.Message); return; }
        }
        partnerPaused = false;
        Show(Page.None);
        Time.timeScale = 1;
        Game.Status = GameManager.RUNNING;
    }

    void Update()
    {
        UpdateSettings();
        try { NetworkUpdate(); }
        catch (Exception ex) { Disconnect(L("Связь прервана. ", "Disconnected. ") + ex.Message); }
        if (loading || page == Page.Settings) return;
        if (AtHome && MenuScene.ButtonMoreGames != null && MenuScene.ButtonMoreGames.activeInHierarchy) HideLinks();
        if (Game != null && Game.Status == GameManager.PAUSED && page == Page.None && playing && !Guest)
        {
            Game.panelPause.gameObject.SetActive(false);
            Show(Page.Pause);
            Time.timeScale = 0;
        }
        if (!Guest && page == Page.None && Keys.GetKeyDown(KeyCode.F2) && (AtHome || (Game != null && Game.Status == GameManager.PAUSED)))
            OpenSettings();
        if (page == Page.Editor) EditorKeys();
    }

    Pompier ready;
    void LateUpdate()
    {
        if (Game == null || Game.Player1 == null) return;
        if (ready != Game.Player1)
        {
            ready = Game.Player1;
            loading = false;
            if (playing)
            {
                try { BeginRound(); }
                catch (Exception e) { Disconnect(e.Message); return; }
            }
        }
        if (loading) return;
        UpdateHud();
        if (!playing || Game.Status != GameManager.RUNNING) return;
        for (int i = 0; i < GameManager.pompiers.Count; ++i)
        {
            var actor = GameManager.pompiers[i];
            if (actor.transform.localPosition.y < fallLimit) actor.laMort();
        }
        if (coop) FollowTeam();
    }

    void Back()
    {
        if (page == Page.Settings) CloseSettings();
        else if (page == Page.Pause) Resume();
        else if (page == Page.Result) { if (!Guest) Leave(); }
        else if (page == Page.Editor) ExitEditor();
        else if (page == Page.Levels) Show(copying ? Page.Library : Page.Lobby);
        else if (page == Page.Library) { if (remove != null) remove = null; else Show(coop ? Page.Lobby : Page.None); }
        else if (page == Page.Wardrobe) Show(Page.Lobby);
        else if (page == Page.Lobby) { Disconnect(null); coop = false; Show(Page.None); }
    }

    void RoundUI()
    {
        bool pause = page == Page.Pause;
        Panel(350, 144, 580, 432, pause ? (partnerPaused ? L("Пауза у напарника", "Partner paused") : L("Пауза", "Paused")) : won ? L("Уровень пройден!", "Level complete!") : L("Попробуйте ещё раз", "Try again"));
        if (Guest)
        {
            if (pause)
            {
                if (Button(450, 250, 380, 61, L("Продолжить", "Resume"), true)) Resume();
                if (Button(450, 330, 380, 61, L("Настройки", "Settings"))) OpenSettings();
                if (Button(450, 410, 380, 61, L("Отключиться", "Disconnect"))) Disconnect(null);
                return;
            }
            Label(380, 257, 520, 46, L("Спасено  ", "Rescued  ") + Saved() + L("     Монеты  ", "     Coins  ") + Game.pieceOwned, 24, Gold);
            Label(380, 322, 520, 46, L("Ждём ведущего", "Waiting for host"), 26);
            if (Button(470, 425, 340, 65, L("Отключиться", "Disconnect"))) Disconnect(null);
            return;
        }
        if (pause)
        {
            if (Button(450, 250, 380, 61, L("Продолжить", "Resume"), true)) Resume();
            if (Button(450, 324, 380, 61, L("Настройки", "Settings"))) OpenSettings();
        }
        else Label(390, 260, 500, 56, L("Спасено  ", "Rescued  ") + Saved() + L("     Монеты  ", "     Coins  ") + Game.pieceOwned, 26);
        if (Button(450, 398, 380, 61, L("Заново", "Retry"))) Retry();
        if (Button(450, 472, 380, 61, afterPlay == Page.Editor ? L("В редактор", "Back to editor") : L("К картам", "Level select"))) Leave();
    }

    static int Saved() => (Game.savedDudeA ? 1 : 0) + (Game.savedDudeB ? 1 : 0) + (Game.savedDudeC ? 1 : 0);
}
