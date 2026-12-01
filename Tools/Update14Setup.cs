#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Run through Unity Pipeline run_script; this file is deliberately outside Assets.
public static class Update14Setup
{
    public static string Apply()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Open scene has unsaved changes.");
        var cards = AssetDatabase.FindAssets("t:CardDefinition", new[] { "Assets/Cards/Upgrades" })
            .Select(g => AssetDatabase.LoadAssetAtPath<CardDefinition>(AssetDatabase.GUIDToAssetPath(g))).ToDictionary(c => c.ID);
        var healing = cards["mun_healing_feathers"];
        Modify(healing, StatType.HealingFeatherThreshold, StatType.HealingFeatherThreshold, 15, -1);
        healing.AscensionRetainsBase = true;
        healing.AscendedDescription = "Every 10 attacks, fires a healing feather that heals 1 health and applies Bleeding until death (5% maximum health per second).";
        var frost = cards["mun_frosty_feathers"];
        frost.Description = "Every {0} attacks, fires a feather that applies Frozen for {1} seconds.";
        frost.AscendedDescription = "Every 2 attacks, applies Frozen for 2.25 seconds, followed by Chilled for 5 seconds (35% slower movement and attacks).";
        var poison = cards["mun_poison_feathers"];
        Modify(poison, StatType.PoisonFeatherDPS, StatType.PoisonFeatherDuration, 2, 2);
        poison.Description = "Every {0} attacks, fires a feather applying Poison for {1} seconds (5 damage per second).";
        var thorns = cards["sur_thorns"];
        Modify(thorns, StatType.ThornsDamage, StatType.ThornsDamage, 2, 2);
        thorns.Description = "When an enemy damages you, retaliate against that attacker for {0} damage.";
        var second = cards["sur_second_wind"];
        second.AscendedDescription = CardReworkSetup.RebirthDescription;
        var fire = cards["mob_fire_trail"];
        fire.Description = "Moving leaves fire for {1} seconds. Enemies inside suffer On Fire (10% maximum health per second).";
        fire.AscendedDescription = "Moving leaves fire for 10 seconds. Enemies inside suffer On Fire and Slowed (50% slower movement).";
        var hunter = cards["gad_marksman_turret"];
        hunter.AscendedDescription = "A turret fires at 6 enemies every second, applying Marked. Direct attacks on Marked enemies critically hit for double damage.";
        foreach (var card in new[] { healing, frost, poison, thorns, second, fire, hunter })
        { EditorUtility.SetDirty(card); AssetDatabase.SaveAssetIfDirty(card); }

        var importer = AssetImporter.GetAtPath("Assets/Resources/CombatIcons.png") as TextureImporter;
        if (importer == null) throw new InvalidOperationException("Combat icon atlas was not imported.");
        importer.textureType = TextureImporterType.Default; importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Point; importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true; importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.maxTextureSize = 2048; importer.SaveAndReimport();

        var previous = EditorSceneManager.GetSceneManagerSetup();
        try
        {
            foreach (string path in new[] { "Assets/Scenes/MainMenu.unity", "Assets/Scenes/SampleScene.unity" })
            {
                var scene = EditorSceneManager.OpenScene(path);
                bool changed = false;
                foreach (var manager in UnityEngine.Object.FindObjectsByType<ShopManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (manager.AllCards.RemoveAll(c => c != null && c.ID == "mob_hypersonic") > 0) { EditorUtility.SetDirty(manager); changed = true; }
                foreach (var manager in UnityEngine.Object.FindObjectsByType<CardManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (manager.AllCards.RemoveAll(c => c != null && c.ID == "mob_hypersonic") > 0) { EditorUtility.SetDirty(manager); changed = true; }
                if (changed) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
            }
            if (cards.TryGetValue("mob_hypersonic", out var retired))
            {
                string path = AssetDatabase.GetAssetPath(retired);
                if (!AssetDatabase.DeleteAsset(path)) throw new InvalidOperationException("Could not remove retired card: " + path);
            }
        }
        finally { EditorSceneManager.RestoreSceneManagerSetup(previous); }
        return "Updated seven cards, removed Hypersonic from both registries and deleted its asset through AssetDatabase; imported pixel atlas.";
    }
    static void Modify(CardDefinition card, StatType oldType, StatType type, float first, float growth)
    {
        int index = card.Modifiers.FindIndex(m => m.StatType == oldType || m.StatType == type);
        if (index < 0) throw new InvalidOperationException("Missing modifier: " + card.ID + ":" + oldType);
        var mod = card.Modifiers[index]; mod.StatType = type; mod.BaseAmount = first; mod.AmountPerShopLevel = growth;
        card.Modifiers[index] = mod;
    }
}
#endif
