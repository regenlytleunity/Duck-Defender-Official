#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

// Run with Pipeline run_script after UIUpdateVerification.StartPlay().
// Uses the existing temporary-save/device/preferences isolation; never a live profile.
public static class Update15Verification
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static int _checks;
    static void Check(bool ok, string label) { _checks++; if (!ok) throw new InvalidOperationException("Update 15: " + label); }
    static void Near(float actual, float expected, string label, float tolerance = .02f) => Check(Mathf.Abs(actual - expected) <= tolerance, label + " (" + actual + " vs " + expected + ")");
    static T Field<T>(object obj, string name) => (T)obj.GetType().GetField(name, Private).GetValue(obj);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);
    static void Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Private).Invoke(obj, args);
    static void Guard()
    {
        Check(EditorApplication.isPlaying && !string.IsNullOrEmpty(SaveSystem.VerificationSavePath), "isolated Play Mode required");
        System.IO.Directory.CreateDirectory("tmp/update15");
    }
    static async Task Seconds(float seconds)
    {
        float end = Time.unscaledTime + seconds;
        double deadline = EditorApplication.timeSinceStartup + 15;
        int frame = Time.frameCount;
        while (Time.unscaledTime < end)
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Play Mode stopped ticking");
            await Task.Yield();
        }
        Check(Time.frameCount > frame, "Play Mode advances");
    }
    static void PointerInput(Mouse mouse)
    {
        InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(5, 0) });
        InputSystem.Update(); ControllerBindings.UpdateMenuInput();
    }
    static void PadInput(Gamepad pad)
    {
        InputSystem.EnableDevice(pad);
        InputState.Change(pad, new GamepadState { leftStick = new Vector2(.8f, 0) });
        // Several simulated updates run in one frame; clear the prior pointer delta.
        if (Mouse.current != null) InputState.Change(Mouse.current.delta, Vector2.zero);
        ControllerBindings.UpdateMenuInput();
    }
    public static async Task<string> Menu()
    {
        _checks = 0; Guard();
        if (MainMenuUI.Instance == null)
        {
            var loading = SceneManager.LoadSceneAsync("MainMenu");
            while (!loading.isDone) await Task.Yield();
            await Seconds(.2f);
        }
        var menu = MainMenuUI.Instance; var shop = ShopManager.Instance;
        shop.Progress.Keys = 10; shop.Progress.ShowTips = false;
        SaveSystem.SaveData(shop.Progress, true, true);
        foreach (var device in Gamepad.all) InputSystem.DisableDevice(device);
        var pad = InputSystem.AddDevice<Gamepad>();
        var mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            PointerInput(mouse);
            Check(!ControllerBindings.UsingController, "pointer wins with controller connected");
            menu.OpenShop(); Call(menu, "StartPackOpening", shop.AvailablePacks[0]);
            Call(menu, "UpdateSliceHint");
            var hint = menu.SliceHelpText.GetComponent<TMP_Text>();
            Check(hint.text == "Swipe to open", "pointer pack prompt");
            Check(hint.font == menu.UIFont && hint.color == Color.white, "pack font and white infill");
            await Seconds(.1f); ScreenCapture.CaptureScreenshot("tmp/update15/pack.png"); await Seconds(.1f);
            PadInput(pad); Call(menu, "UpdateSliceHint");
            Check(hint.text == ControllerBindings.OpeningPrompt("Swipe") && hint.text.StartsWith("Press ("),
                "controller pack prompt: " + hint.text + ", enabled=" + pad.enabled + ", stick=" + pad.leftStick.ReadValue() + ", menuPad=" + (ControllerBindings.MenuPad == pad));
            PlayerPrefs.SetString(ControllerBindings.Prefix + "Confirm", "buttonNorth");
            Call(menu, "UpdateSliceHint"); Check(hint.text == "Press (Y) to open", "remapped confirm label");
            PlayerPrefs.SetString(ControllerBindings.Prefix + "Confirm", "buttonSouth");
            InputState.Change(pad, new GamepadState());
            PointerInput(mouse); Call(menu, "UpdateSliceHint");
            Check(hint.text == "Swipe to open", "prompt switches back without reopening");
            menu.OpenShop(); menu.GetComponent<ShopUpdateUI>().ShowPage(2);
            var box = menu.GetComponent<ItemReworkMenuUI>(); Call(box, "OpenBox");
            var boxHint = Field<TMP_Text>(box, "_boxHint");
            Check(boxHint.text == "Click to open", "pointer box prompt");
            Check(boxHint.font == menu.UIFont && boxHint.color == Color.white && !boxHint.raycastTarget, "box font/white infill and no blocked clicks");
            PadInput(pad); Call(box, "Update");
            Check(boxHint.text == "Press (A) to open", "controller box prompt");
            InputSystem.DisableDevice(pad); ControllerBindings.UpdateMenuInput(); Call(box, "Update");
            Check(boxHint.text == "Click to open", "disconnect restores pointer prompt");
            await Seconds(.4f);
            Canvas.ForceUpdateCanvases();
            Check(boxHint.rectTransform.rect.width > 0 && !boxHint.isTextOverflowing, "box hint fits");
            ScreenCapture.CaptureScreenshot("tmp/update15/box.png"); await Seconds(.15f);
            Set(box, "_hits", 1); Set(box, "_ready", 0f); Call(box, "Strike");
            Check(!boxHint.gameObject.activeSelf, "hint hides when reveal begins");
            await Seconds(.7f); Check(!Field<Button>(box, "_strike").gameObject.activeSelf, "box finishes opening");
            box.HideBox(); menu.OpenShop();
            return "PASS " + _checks + " menu/input checks";
        }
        finally { InputSystem.RemoveDevice(mouse); InputSystem.RemoveDevice(pad); }
    }
    public static async Task<string> Gameplay(bool coop = false)
    {
        _checks = 0; Guard();
        var data = SaveSystem.LoadData(); data.Keys = 7; data.ShowTips = false; SaveSystem.SaveData(data, true);
        LocalCoopSession.RequestedPlayers = coop ? 2 : 1;
        LocalCoopSession.KeyboardTest = coop;
        LocalCoopSession.HealthStyle = LocalCoopSession.HealthBarStyle.Classic;
        if (coop) LocalCoopSession.PlayerControllers[1] = InputSystem.AddDevice<Gamepad>();
        Time.timeScale = 1;
        var loading = SceneManager.LoadSceneAsync("SampleScene");
        while (!loading.isDone) await Task.Yield();
        await Seconds(.2f);
        WaveManager.Instance.StopAllCoroutines(); WaveManager.Instance.enabled = false;
        foreach (var enemy in EnemyBase.ActiveEnemies.ToArray()) UnityEngine.Object.Destroy(enemy.gameObject);
        foreach (var local in LocalCoopSession.Instance.Players)
        {
            local.Movement.enabled = false; local.Weapon.enabled = false;
            local.GetComponent<Rigidbody2D>().constraints = RigidbodyConstraints2D.FreezeAll;
        }
        Canvas.ForceUpdateCanvases();
        var ui = GameUI.Instance; var hud = ui.CoinText.transform.parent;
        var coin = hud.Find("CoinDecor").GetComponent<Image>();
        var key = hud.Find("KeyDecor").GetComponent<Image>();
        var keyText = hud.Find("KeyText").GetComponent<TMP_Text>();
        ui.UpdateCoinText(1234);
        Check(ui.CoinText.text == 1234.ToString("N0"), "gold counter has no suffix");
        Check(keyText.text == "7", "initial saved key balance");
        Check(coin.preserveAspect && key.preserveAspect && key.sprite != null, "currency sprite aspects and key art");
        Check(keyText.font == ui.UIFont && keyText.color == Color.white, "HUD authored font and white infill");
        Near(coin.rectTransform.rect.width, key.rectTransform.rect.width, "matching icon width");
        Near(coin.rectTransform.rect.height, key.rectTransform.rect.height, "matching icon height");
        Near(coin.transform.position.x, key.transform.position.x, "icons centered vertically");
        if (!coop)
        {
            float healthY = ((RectTransform)ui.PlayerHealthBar.transform).anchorMin.y + .02f;
            float xpY = ((RectTransform)ui.XPBar.transform).anchorMin.y + .02f;
            float coinY = coin.rectTransform.anchorMin.y + .02f, keyY = key.rectTransform.anchorMin.y + .02f;
            Near(healthY - xpY, xpY - coinY, "health/XP/coins evenly spaced", .0001f);
            Near(xpY - coinY, coinY - keyY, "keys use same spacing", .0001f);
        }
        var pickup = ItemPickup.Spawn(Vector3.zero, 0); pickup.Collect(); pickup.Collect();
        Check(keyText.text == "8" && SaveSystem.LoadData().Keys == 8, "pickup updates saved and displayed balance once");
        var player = LocalCoopSession.Instance.Players[0];
        var source = new GameObject("Stun verification source"); source.SetActive(false);
        var attacker = source.AddComponent<SwarmerEnemy>(); attacker.IsElite = true;
        try
        {
            player.Health.Status.Clear(); player.Health.ApplyStun(1, attacker);
            Near(player.Health.Status.Remaining(DebuffKind.Stunned), 1, "elite ground stun duration");
            await Seconds(.2f);
            Check(player.Health.IsStunned && player.Health.Status.AttackMultiplier == 0, "stun blocks movement/feathers");
            var icons = player.transform.Find("Debuff icons");
            Check(icons != null && icons.GetComponentsInChildren<SpriteRenderer>().Any(r => r.sprite == CombatStatus.Icon((int)DebuffKind.Stunned)), "stunned icon visible");
            await Seconds(1);
            Check(!player.Health.IsStunned, "stun ends after one second");
            player.Health.ApplyStun(.5f);
            Near(player.Health.Status.Remaining(DebuffKind.Stunned), 5, "ordinary stun stays five seconds");
            player.Health.Status.Clear();
            player.Health.ApplyInjured(null);
            Near(player.Health.Status.Remaining(DebuffKind.Injured), 2, "lobber injury lasts two seconds");
            int health = player.Health.CurrentHealth;
            await Seconds(1.2f);
            Check(player.Health.CurrentHealth == health - 1 && !player.Health.Status.Has(DebuffKind.Poison), "lobber injury still deals one DPS without Poison");
            await Seconds(1);
            Check(!player.Health.Status.Has(DebuffKind.Injured) && player.Health.CurrentHealth == health - 2, "injury expires with two total DOT damage");
            player.Health.Status.Clear();
        }
        finally { UnityEngine.Object.Destroy(source); }
        Canvas.ForceUpdateCanvases();
        ScreenCapture.CaptureScreenshot("tmp/update15/" + (coop ? "coop" : "solo") + ".png"); await Seconds(.2f);
        return "PASS " + _checks + (coop ? " co-op" : " solo") + " gameplay/HUD checks";
    }
}
#endif
