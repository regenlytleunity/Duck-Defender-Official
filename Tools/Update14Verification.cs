#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

// Ephemeral Pipeline checks: run only after UIUpdateVerification.StartPlay().
public static class Update14Verification
{
    static int _checks;
    static readonly List<GameObject> _created = new List<GameObject>();
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool yes, string why) { _checks++; if (!yes) throw new InvalidOperationException("Update 14: " + why); }
    static void Near(float got, float wanted, string why, float tolerance = .02f) => Check(Mathf.Abs(got - wanted) <= tolerance, why + " (" + got + " vs " + wanted + ")");
    static T Field<T>(object obj, string name) => (T)obj.GetType().GetField(name, Private).GetValue(obj);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Private).Invoke(obj, args);
    static void Guard()
    {
        Check(EditorApplication.isPlaying && !string.IsNullOrEmpty(SaveSystem.VerificationSavePath), "isolated Play Mode required");
    }
    static async Task Seconds(float seconds)
    {
        float until = Time.time + seconds;
        double deadline = EditorApplication.timeSinceStartup + 35;
        while (Time.time < until)
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Play Mode stopped ticking or paused");
            await Task.Yield();
        }
        await Task.Yield();
    }
    public static async Task<string> Menu()
    {
        _checks = 0; Guard();
        var shop = ShopManager.Instance;
        Check(shop.AllCards.Count == 47 && shop.AllCards.All(c => c != null && c.ID != "mob_hypersonic"), "47 collection cards; no retired entry");
        foreach (var spec in new[] { ("mun_healing_feathers", StatType.HealingFeatherThreshold, 15f, -1f), ("mun_poison_feathers", StatType.PoisonFeatherDuration, 2f, 2f), ("sur_thorns", StatType.ThornsDamage, 2f, 2f) })
        {
            var card = shop.AllCards.Single(c => c.ID == spec.Item1);
            var modifier = card.Modifiers.Single(m => m.StatType == spec.Item2);
            for (int level = 1; level <= 6; level++) Near(card.GetAmountAtShopLevel(modifier, level), spec.Item3 + (level - 1) * spec.Item4, spec.Item1 + " level " + level);
        }
        Check(ItemCatalog.Available.SequenceEqual(new[] {1,2,4,7,9,13}), "six stable item IDs");
        foreach (int id in ItemCatalog.Available) Check(ItemCatalog.Icon(id) != null, "item sprite " + id);
        for (int i = 0; i < 12; i++) Check(CombatStatus.Icon(i) != null, "status/art sprite " + i);
        for (int level = 1; level <= 10; level++)
        {
            Near(ItemCatalog.Cooldown(9, level), level >= 8 ? 15 : level >= 4 ? 20 : 30, "saw cooldown");
            Near(ItemCatalog.Cooldown(13, level), level >= 8 ? 40 : level >= 4 ? 50 : 60, "adrenaline cooldown");
            Check(ItemCatalog.Charges(9, level) == 1 && ItemCatalog.Charges(13, level) == 1, "one charge");
        }
        var data = PlayerData.CreateNew(); data.Tutorial.Stage = TutorialStage.Complete; data.Tutorial.Items = ItemTutorialStage.Complete;
        data.ItemLevels = new int[13]; data.ItemShards = new int[13]; data.ItemLevels[1] = 6; data.ItemShards[1] = 17;
        data.SoloLoadout.Cards[0] = "mob_hypersonic"; data.NormalizeShopData();
        Check(data.ItemLevels.Length == 14 && data.ItemLevels[1] == 6 && data.ItemShards[1] == 17 && string.IsNullOrEmpty(data.SoloLoadout.Cards[0]), "old v3 save grows without reset and clears retired loadout");
        SaveSystem.SaveData(data, true, true); shop.LoadEconomy();
        MainMenuUI.Instance.OpenIndex();
        var index = MainMenuUI.Instance.IndexPanel.GetComponent<IndexLoadoutUI>(); index.ShowItems();
        await Task.Yield();
        var equipment = Field<LoadoutPanel>(index, "_equipment");
        var grid = Field<RectTransform>(equipment, "_body");
        Check(grid.GetComponentsInChildren<Button>().Count(b => b.name.StartsWith("Item ") && !b.name.StartsWith("Item slot")) == 4, "four items on page one");
        grid.GetComponentsInChildren<Button>().Single(b => b.name == ">").onClick.Invoke(); await Task.Yield();
        grid = Field<RectTransform>(equipment, "_body");
        var buttons = grid.GetComponentsInChildren<Button>().Where(b => b.name == "Item 9" || b.name == "Item 13").ToArray();
        Check(buttons.Length == 2 && buttons.All(b => !b.interactable), "new items on page two, locked before discovery");
        foreach (var button in buttons)
        {
            Check(button.GetComponentsInChildren<Image>().Any(i => i.sprite != null && i.color == Color.black), "locked silhouette " + button.name);
            Check(button.GetComponentInChildren<TMP_Text>().text.Contains("Locked"), "locked label");
        }
        equipment.CycleLayout(); Check(Field<int>(equipment,"_page") == 1, "item pages stay 2x2");
        string economy = ItemReworkVerification.CheckEconomy(); Check(economy.StartsWith("PASS"), "existing economy checks");
        // Prepare a controlled run with both new items, without touching the normal save.
        data = PlayerData.CreateNew(); data.Tutorial.Stage = TutorialStage.Complete; data.Tutorial.Items = ItemTutorialStage.Complete;
        data.Tutorial.HasObtainedItem = true; data.ShowTips = false;
        data.ItemLevels[9] = data.ItemLevels[13] = 10; data.SoloLoadout.Items[0] = 13; data.SoloLoadout.Items[1] = 9;
        SaveSystem.SaveData(data, true, true);
        return "PASS " + _checks + " menu/card/save checks; " + economy;
    }
    public static async Task<string> MenuInteractions()
    {
        _checks = 0; Guard();
        var menu = MainMenuUI.Instance; var shop = ShopManager.Instance;
        var data = shop.Progress; data.Keys = 20;
        foreach (int id in ItemCatalog.Available) data.ItemLevels[id] = 1;
        SaveSystem.SaveData(data, true, true); shop.LoadEconomy();
        menu.OpenShop(); var shopUI = menu.GetComponent<ShopUpdateUI>(); shopUI.ShowPage(2);
        Canvas.ForceUpdateCanvases();
        var upgrades = Field<RectTransform>(shopUI,"_upgrades");
        Near((upgrades.anchorMin.x+upgrades.anchorMax.x)*.5f,.5f,"upgrades centered in shop");
        var initialRects = new List<RectTransform>();
        foreach (string name in new[]{"PlayButton","ShopButton","IndexButton","HostButton","JoinButton","RankedButton"})
        {
            var rect = menu.MenuPanel.transform.Find(name) as RectTransform;
            Check(rect!=null,"menu button exists: "+name); initialRects.Add(rect);
        }
        float step = initialRects[0].localPosition.y-initialRects[1].localPosition.y;
        for(int i=1;i<initialRects.Count-1;i++) Near(initialRects[i].localPosition.y-initialRects[i+1].localPosition.y,step,"menu equal spacing",1);
        var boxUI = menu.GetComponent<ItemReworkMenuUI>(); shopUI.ShowPage(1); Call(boxUI,"OpenBox");
        await Seconds(.35f);
        Set(boxUI,"_hits",1); Set(boxUI,"_ready",0f); Call(boxUI,"Strike");
        await Seconds(.3f);
        var strike = Field<Button>(boxUI,"_strike"); var group = strike.GetComponent<CanvasGroup>();
        Check(group!=null && group.alpha>0 && group.alpha<1,"box fades during item reveal");
        await Seconds(.4f);
        Check(!strike.gameObject.activeSelf && group.alpha==0,"box hidden after reveal");
        Check(Field<TMP_Text>(boxUI,"_boxResult").text.Contains("shards"),"duplicate labels item shards");
        Check(Field<RectTransform>(boxUI,"_box").GetComponentsInChildren<TMP_Text>().All(t=>t.font==menu.UIFont && t.color.r==1 && t.color.g==1 && t.color.b==1),"reveal uses authored font with white text");
        boxUI.HideBox(); menu.OpenShop(); shopUI.ShowPage(2);
        var tipGO = new GameObject("Tip verification"); var tip = tipGO.AddComponent<EnemyTipUI>();
        tip.ShowTip("update14-verification", "Enemy tip", "Continue without a timed wait.");
        Check(tip.IsShowing && Time.timeScale==0,"tip pauses game");
        await Task.Yield(); await Task.Yield();
        Check(Field<Button>(tip,"_continueButton")!=null,"tip has a real Continue button");
        Field<Button>(tip,"_continueButton").onClick.Invoke();
        Check(!tip.IsShowing && Time.timeScale==1,"Continue immediately after released input");
        Check(TutorialDirector.ContinueHint.Contains("E"),"keyboard hint includes E");
        UnityEngine.Object.Destroy(tipGO);
        return "PASS "+_checks+" UI interaction checks (box animation, font, menu spacing, shop centering, immediate Continue).";
    }

    public static async Task<string> LoadGameplay()
    {
        Guard(); Time.timeScale = 1;
        var load = SceneManager.LoadSceneAsync("SampleScene");
        while (!load.isDone) await Task.Yield();
        await Task.Yield();
        foreach (var wave in UnityEngine.Object.FindObjectsByType<WaveManager>(FindObjectsSortMode.None)) { wave.StopAllCoroutines(); wave.enabled = false; }
        if (EnemyTipUI.Instance != null) { EnemyTipUI.Instance.Dismiss(); EnemyTipUI.Instance.enabled = false; }
        foreach (var enemy in EnemyBase.ActiveEnemies.ToArray()) if (enemy != null) UnityEngine.Object.Destroy(enemy.gameObject);
        Time.timeScale = 1; await Task.Yield();
        return "Gameplay loaded with isolated save; waves/tips disabled for controlled checks.";
    }
    public static async Task<string> CoopIcons()
    {
        _checks=0; Guard();
        var data=SaveSystem.LoadData();
        for(int i=0;i<2;i++) { data.CoopLoadouts[i].Items[0]=13; data.CoopLoadouts[i].Items[1]=9; }
        SaveSystem.SaveData(data,true,true);
        var pad=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
        LocalCoopSession.RequestedPlayers=2; LocalCoopSession.KeyboardTest=true; LocalCoopSession.AdvancedLoadouts=true;
        LocalCoopSession.PlayerControllers[1]=pad;
        await LoadGameplay(); await Task.Yield(); await Task.Yield();
        Check(LocalCoopSession.Instance.Players.Count==2,"two local players");
        foreach(var player in LocalCoopSession.Instance.Players)
        {
            player.Movement.enabled=false; player.Weapon.enabled=false; player.GetComponent<Rigidbody2D>().constraints=RigidbodyConstraints2D.FreezeAll;
            player.Health.Status.Apply(DebuffKind.Chilled,30); player.Health.Status.Apply(DebuffKind.Slowed,30);
            player.Stats.Items.Select(0);
        }
        var camera=Camera.main; float zoom=camera.orthographicSize;
        if(WorldCamera.Instance!=null) WorldCamera.Instance.enabled=false;
        for(int pass=0;pass<2;pass++)
        {
            camera.orthographicSize=zoom*(pass==0?1:1.5f);
            await Task.Yield(); await Task.Yield(); await Task.Yield(); Canvas.ForceUpdateCanvases();
            var names=Field<List<TMP_Text>>(CoopRunUI.Instance,"_names");
            foreach(var player in LocalCoopSession.Instance.Players)
            {
                var corners=new Vector3[4]; names[player.Index].rectTransform.GetWorldCorners(corners);
                float labelTop=RectTransformUtility.WorldToScreenPoint(null,corners[1]).y;
                var icon=player.transform.Find("Debuff icons").GetComponentsInChildren<SpriteRenderer>().First();
                float iconBottom=camera.WorldToScreenPoint(icon.bounds.min).y;
                Check(iconBottom>labelTop,"debuffs clear health/name at zoom "+pass+" player "+player.Index);
                var wheel=player.GetComponent<ItemWheelUI>(); var halves=Field<Image[]>(wheel,"_quarters");
                var wheelRect=Field<RectTransform>(wheel,"_wheel"); wheelRect.GetWorldCorners(corners);
                Check(RectTransformUtility.WorldToScreenPoint(null,corners[0]).y > camera.WorldToScreenPoint(new Vector3(player.transform.position.x,player.Health.Status.IconTop,0)).y,"item wheel clears debuff icons");
                for(int slot=0;slot<2;slot++)
                {
                    var mesh=halves[slot].canvasRenderer.GetMesh();
                    Check(mesh.vertexCount>0,"item half mesh exists");
                    float center=halves[slot].rectTransform.TransformPoint(halves[slot].rectTransform.rect.center).x;
                    float average=mesh.vertices.Average(v=>halves[slot].rectTransform.TransformPoint(v).x);
                    Check(slot==0?average<center:average>center,"item selection half matches left/right slot "+slot);

                }
            }
        }
        camera.orthographicSize=zoom;
        return "PASS "+_checks+" co-op icon/zoom and left-right item wheel checks (virtual controller).";
    }

    static EnemyBase Enemy(Vector2 position)
    {
        var go = new GameObject("Update14 verification enemy", typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(SpriteRenderer)); _created.Add(go);
        go.transform.position = position; go.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        var enemy = go.AddComponent<SwarmerEnemy>(); enemy.SpawnProtectionSeconds = 0; enemy.BaseHealth = 100; enemy.BaseSpeed = 0;
        enemy.Initialize(1); return enemy;
    }
    public static async Task<string> Gameplay()
    {
        _checks = 0; Guard(); Time.timeScale = 1;
        var player = LocalCoopSession.Instance.Players[0]; var health = player.Health; var stats = player.Stats; var items = stats.Items;
        player.Movement.enabled = false; player.Weapon.enabled = false;
        var body = player.GetComponent<Rigidbody2D>(); body.constraints = RigidbodyConstraints2D.FreezeAll;
        health.MaxHealth = 100; health.Heal(100); health.InvulnerabilityTime = 0;
        Check(items != null && items.Slots[0] == 13 && items.Slots[1] == 9, "saved new item loadout reaches gameplay");
        try
        {
            var enemy = Enemy(new Vector2(1000,1000)); var status = enemy.Status;
            status.Apply(DebuffKind.Chilled, 3); status.Apply(DebuffKind.Poison, 2); status.Apply(DebuffKind.Chilled, 1);
            Check(status.Count == 2 && status.KindAt(0) == DebuffKind.Chilled && status.KindAt(1) == DebuffKind.Poison, "nonstacking status order");
            Near(status.Remaining(DebuffKind.Chilled), 3, "shorter refresh never shortens");
            Near(status.MovementMultiplier, .65f, "chilled movement"); Near(status.AttackMultiplier, .65f, "chilled attacks");
            status.Apply(DebuffKind.Slowed, 3); status.Apply(DebuffKind.Radiation, .01f); status.Remove(DebuffKind.Radiation);
            Near(status.MovementMultiplier, .5f, "strongest movement slow wins");
            await Seconds(2.1f); Near(enemy.HealthRemaining, 90, "exact two-second poison total", .05f); Check(!status.Has(DebuffKind.Poison), "poison expires");
            status.Clear(); status.AbsoluteZero(.15f); enemy.enabled = true;
            await Seconds(.08f); Check(enemy.GetComponent<Rigidbody2D>().constraints == RigidbodyConstraints2D.FreezeAll, "freeze blocks physics motion");
            await Seconds(.14f); Check(!status.Has(DebuffKind.Frozen) && status.Has(DebuffKind.Chilled), "Absolute Zero chills after thaw");
            Check(status.Remaining(DebuffKind.Chilled) > 4.8f && status.Remaining(DebuffKind.Chilled) <= 5, "five-second thaw chill");
            Check(enemy.GetComponent<Rigidbody2D>().constraints != RigidbodyConstraints2D.FreezeAll, "thaw restores constraints");
            status.Clear(); status.Apply(DebuffKind.Stunned, .01f); Near(status.Remaining(DebuffKind.Stunned), 5, "stun is always five seconds"); status.Clear();
            status.Apply(DebuffKind.Marked, 1); float before = enemy.HealthRemaining; enemy.TakeDamage(3, stats); Near(before - enemy.HealthRemaining, 6, "marked direct damage doubles once");
            before = enemy.HealthRemaining; enemy.TakeStatusDamage(3, stats); Near(before - enemy.HealthRemaining, 3, "DoT does not critically hit");
            status.Clear(); before = enemy.HealthRemaining; status.Apply(DebuffKind.Bleeding, .01f, stats); await Seconds(1.1f);
            Near(before - enemy.HealthRemaining, 5, "bleeding deals five percent maximum per second", .6f); Check(float.IsPositiveInfinity(status.Remaining(DebuffKind.Bleeding)), "bleeding permanent");
            status.Clear();
            foreach (var kind in new[] {DebuffKind.Poison, DebuffKind.Chilled, DebuffKind.Slowed, DebuffKind.Injured, DebuffKind.Stunned, DebuffKind.Marked}) status.Apply(kind, 10);
            await Task.Yield(); await Task.Yield();
            var icons = enemy.transform.Find("Debuff icons").GetComponentsInChildren<SpriteRenderer>();
            Check(icons.Length == 6, "six distinct icons");
            var mark = icons.Single(i => i.sprite == CombatStatus.Icon(9));
            Check(mark.transform.localPosition.x == 0 && mark.transform.localPosition.y > .7f && mark.transform.localScale.x > .38f, "marked centered above two rows and larger");
            status.Remove(DebuffKind.Chilled); await Task.Yield(); await Task.Yield();
            Check(status.Count == 5 && status.KindAt(1) == DebuffKind.Slowed, "expired icon order compacts"); status.Clear();
            var electric = new GameObject("verification electric").AddComponent<Projectile>(); _created.Add(electric.gameObject);
            enemy.IsMarked = true; before=enemy.HealthRemaining;
            electric.Initialize(new Projectile.BallisticData { Damage=3, DamageMultiplier=1, CritChance=1, Speed=0 }, stats);
            electric.ConfigureElectricChain(3,1,1,player.Weapon); Call(electric,"HitElectricChain",enemy);
            Near(before-enemy.HealthRemaining,6,"Marked electric chain doubles exactly once"); status.Clear();
            var vampire = new GameObject("verification healing feather").AddComponent<Projectile>(); _created.Add(vampire.gameObject);
            vampire.Initialize(new Projectile.BallisticData { Damage=1, DamageMultiplier=1, Speed=0, IsHealingFeather=true, HealAmount=1, Variant=CardAscension.Vampire },stats);
            Set(health,"_currentHealth",90); Call(vampire,"HitEnemy",enemy);
            Check(status.Has(DebuffKind.Bleeding) && health.CurrentHealth==91,"Vampire healing hit heals and applies Bleeding"); status.Clear();
            var fireTarget = Enemy(new Vector2(1200,1000));
            var fires = new List<GameObject>();
            for(int i=0;i<2;i++)
            {
                var patch = new GameObject("verification fire").AddComponent<FireTrailPatch>(); _created.Add(patch.gameObject); fires.Add(patch.gameObject);
                patch.transform.position=fireTarget.transform.position; patch.OverrideDamageRadius=true; patch.DamageRadius=2; patch.OwnerStats=stats; patch.Initialize(999,5);
            }
            await Seconds(1.2f); Near(fireTarget.HealthRemaining,90,"overlapping fire zones do not stack",2);
            Check(fireTarget.Status.Count==1,"overlapping fire has one icon");
            fireTarget.transform.position+=Vector3.right*10; await Seconds(.05f);
            Check(!fireTarget.Status.Has(DebuffKind.OnFire),"On Fire ends on exit");
            before=fireTarget.HealthRemaining; await Seconds(.3f); Near(fireTarget.HealthRemaining,before,"no lingering burn outside fire");
            foreach(var fire in fires) UnityEngine.Object.Destroy(fire);
            var radiation = ItemArea.Place(ItemKind.None,stats); _created.Add(radiation.gameObject);
            Set(radiation,"_radiation",true); Set(radiation,"_radius",2f); Set(radiation,"_expires",Time.time+3);
            radiation.transform.position=fireTarget.transform.position;
            await Seconds(1.2f); Near(before-fireTarget.HealthRemaining,5,"radiation fixed five percent damage",1);
            Near(fireTarget.Status.MovementMultiplier,.75f,"radiation movement slow");
            UnityEngine.Object.Destroy(radiation.gameObject); fireTarget.gameObject.SetActive(false);
            health.ThornsDamage = 12; before = enemy.HealthRemaining;
            var shot = new GameObject("verification flying shot").AddComponent<EnemyProjectile>(); _created.Add(shot.gameObject);
            shot.Configure(true, 2, enemy); Call(shot, "OnTriggerEnter2D", player.GetComponent<Collider2D>());
            Near(before - enemy.HealthRemaining, 12, "ranged Thorns finds source attacker"); Check(health.Status.Has(DebuffKind.Slowed), "elite flying applies Slowed");
            Check(Field<EnemyBase>(shot,"_attacker") == null, "pooled projectile clears attacker");
            health.Status.Clear(); health.ThornsDamage = 0; health.Heal(100); await Seconds(.05f);
            health.Status.Apply(DebuffKind.Injured, .1f);
            Near(stats.CalculateDamage(4, true), 3, "injured damage reduction"); Near(stats.ItemFireRateMultiplier, .75f, "injured attack reduction"); health.Status.Clear();
            var levels = Field<int[]>(items, "_levels");
            for (int level = 1; level <= 10; level++)
            {
                levels[0] = level; items.Charges[0] = 1; items.ReadyAt[0] = 0; health.Heal(100);
                Set(health,"_currentHealth", 90);
                Check(items.UseSelected(), "adrenaline use " + level);
                float expected = level >= 7 ? 1.5f : level >= 3 ? .75f : .5f;
                Near(items.AdrenalineBonus, expected, "adrenaline opening boost " + level);
                Near(stats.CalculateDamage(4, true), 4 * (1+expected), "adrenaline damage " + level);
                Near(stats.ItemFireRateMultiplier, 1+expected, "adrenaline fire rate " + level);
                Near(Field<float>(items,"_adrenalineUntil")-Time.time, level >= 9 ? 12 : level >= 6 ? 10 : level >= 2 ? 7 : 5, "adrenaline duration " + level);
                Check(health.CurrentHealth == 90 + (level >= 10 ? 2 : level >= 5 ? 1 : 0), "adrenaline healing " + level);
                Set(items,"_adrenalineStarted",Time.time-6);
                Near(items.AdrenalineBonus, level >= 10 ? 1.5f : level >= 3 ? .75f : .5f, "adrenaline late boost " + level);
            }
            Set(items,"_adrenalineUntil",Time.time); Near(items.AdrenalineBonus,0,"adrenaline expires");
            health.Heal(100); stats.ActivateAscension(CardAscension.Rebirth); float damage = stats.CalculateDamage(4,true);
            Set(health,"_isInvulnerable",false); health.TryTakeDamage(1000); Check(stats.RebirthUsed && health.CurrentHealth == health.MaxHealth && !stats.IsSecondWindReady(), "Rebirth full heal once per run");
            Near(stats.CalculateDamage(4,true),damage,"Rebirth does not boost damage"); Check(health.MaxHealth == 100,"Rebirth does not boost max health");
            var inferno = UnityEngine.Object.FindObjectsByType<ItemArea>(FindObjectsSortMode.None).Single(a=>a.name == "Rebirth inferno");
            Near(Field<float>(inferno,"_expires")-Time.time,10,"Rebirth inferno lasts ten seconds");
            var inside = Enemy(player.transform.position); var outside = Enemy(new Vector2(1000,1100));
            Check(inferno.ContainsStatusTarget(inside.Status) && !inferno.ContainsStatusTarget(outside.Status),"inferno constrained to viewport");
            await Seconds(1.2f); Near(inside.HealthRemaining,90,"inferno applies ten percent max health per second",2); Check(outside.HealthRemaining == 100,"inferno does not hit off-screen enemies");
            UnityEngine.Object.Destroy(inferno.gameObject); status.Clear();
            // Controlled ground and real physics sweeps cover pierce budgets and airborne ricochet.
            int groundMask = player.Movement.GroundLayer.value; Check(groundMask != 0,"authored ground mask assigned");
            int layer = 0; while ((groundMask & (1 << layer)) == 0) layer++;
            var ground = new GameObject("verification ground", typeof(BoxCollider2D)); _created.Add(ground); ground.layer = layer;
            ground.transform.position = new Vector3(1000,999,0); ground.GetComponent<BoxCollider2D>().size = new Vector2(100,.5f);
            body.position = new Vector2(1000,1001); player.transform.position = body.position;
            enemy.gameObject.SetActive(false); inside.gameObject.SetActive(false); outside.gameObject.SetActive(false);
            var a = Enemy(new Vector2(1002,999.75f)); var b = Enemy(new Vector2(1004,999.75f)); var c = Enemy(new Vector2(1006,999.75f));
            Physics2D.SyncTransforms(); ItemSawblade.Fire(stats,1,1); await Seconds(.75f);
            Near(a.HealthRemaining,90,"saw level 1 damage"); Near(b.HealthRemaining,90,"one pierce allows second hit"); Near(c.HealthRemaining,100,"one pierce stops before third target");
            a.gameObject.SetActive(false); b.gameObject.SetActive(false); c.gameObject.SetActive(false);
            a = Enemy(new Vector2(1002,999.75f)); b = Enemy(new Vector2(1004,1003)); Physics2D.SyncTransforms();
            for(int level=1;level<=10;level++)
            {
                var probe = ItemSawblade.Fire(stats,1,level);
                Near(Field<float>(probe,"_damage"),level>=9?35:level>=6?25:level>=2?15:10,"saw damage level "+level);
                Check(Field<int>(probe,"_hitsLeft")==1+(level>=10?7:level>=9?5:level>=6?3:level>=2?2:1),"saw pierce budget "+level);
                UnityEngine.Object.Destroy(probe.gameObject);
            }
            await Task.Yield();
            ItemSawblade.Fire(stats,1,10); await Seconds(.65f);
            Check(a.HealthRemaining <=65 && b.HealthRemaining<=65,"level ten ricochets to airborne target (" + a.HealthRemaining + "," + b.HealthRemaining + ")");
            Check(a.Status.Has(DebuffKind.Bleeding) && b.Status.Has(DebuffKind.Bleeding) && b.Status.Has(DebuffKind.Stunned),"level ten applies bleed and stun");
            return "PASS " + _checks + " live gameplay checks (debuffs, icons, ranged Thorns, all Adrenaline levels, Rebirth and sawblade collisions).";
        }
        finally
        {
            foreach (var go in _created) if (go != null) UnityEngine.Object.Destroy(go);
            foreach(var blade in UnityEngine.Object.FindObjectsByType<ItemSawblade>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(blade.gameObject);
            _created.Clear(); Time.timeScale = 1;
        }
    }
}
#endif
