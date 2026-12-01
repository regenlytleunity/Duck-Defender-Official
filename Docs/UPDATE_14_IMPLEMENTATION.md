# Duck Defender Update 14 implementation

Completed December 1, 2026, from `Duck Defender Update (14).pdf`, with the user's clarification that Absolute Zero applies **Chilled for five seconds after thawing**. The document supplied feature requirements; repository rules and the user's direct clarification governed implementation.

## Implemented behavior

- Healing Feathers fires every 15/14/13/12/11/10 attacks. Vampire keeps the healing feather and applies permanent Bleeding on its hits; ordinary enemy deaths no longer generate Vampire healing orbs.
- Rebirth restores full health once per run and creates a ten-second inferno covering the viewport at activation. It applies On Fire instead of an instant screen wipe, and grants no stat boosts. Existing five-second hit protection remains.
- Hypersonic is removed from the card asset pool, both scene registries and saved starting-card selections. Its old serialized enum/field slots remain inert for compatibility.
- Thorns retaliates against the actual melee or projectile attacker for 2/4/6/8/10/12 damage before ordinary damage modifiers. Walking into an enemy alone does not trigger it.
- Sawblade and Adrenaline use the existing unlock, shard, upgrade, loadout, charge and cooldown systems. They occupy page two of the four-items-per-page index.
- Shared player/enemy statuses cover Frozen, Chilled, Poison, Bleeding, Slowed, Injured, On Fire, Radiation, Stunned and Marked. Icons appear in application order, four per row, with a larger centered Marked icon above them. Co-op icons clear the health/name display at different zoom levels; the item wheel moves above the icon stack.
- Permanent upgrades are centered, boxes fade during reveal, locked items are silhouettes, shard labels identify their item, key pickups have key art, tips have an immediately usable Continue button after input release, tutorial Continue accepts E, and main-menu buttons are evenly spaced without resizing them.

## Reconciled rules

| Ambiguity or interaction | Implemented rule |
| --- | --- |
| Absolute Zero's contradictory wording | Five seconds of Chilled after Frozen ends, as explicitly confirmed by the user. |
| Sawblade piercing | Uses the existing projectile convention: one pierce means two total targets. Level-ten seven pierces allow eight distinct hits per blade. |
| Adrenaline percentages | +50%, +75% and +150% mean 1.5x, 1.75x and 2.5x damage/fire rate. Levels 7-9 return to +75% after the first five seconds. |
| Reapplying the same debuff | Refreshes to the longer remaining duration, without multiplying potency or creating another icon. |
| Different movement slows | Strongest movement slow wins; Chilled and Injured attack-rate penalties combine. |
| Overlapping fire/radiation | One damage stream per debuff, even inside multiple copies of a zone. Leaving all matching zones ends that status. |
| Fixed damage over time | Poison is 5 DPS; Injured is 1 DPS; Bleeding/Radiation are 5% max HP per second; On Fire is 10%. Outgoing card/Adrenaline boosts and Marked do not amplify these ticks. Existing incoming player-damage rules still apply. |
| Marked and existing critical chance | Every direct hit is doubled once, including item hits and electric chains. No accidental fourfold electric-chain criticals. |
| Thorns and damage over time | Retaliates on accepted direct attacks, including ranged shots; DOT ticks do not repeatedly trigger Thorns or Pincushion. |
| Stun and knock-up | Stun lasts five seconds. Sawblade briefly launches the enemy before stopping motion; Frozen takes priority. Physics constraints restore after recovery/death. |
| Buff ownership | Adrenaline affects its user. Direct damage is boosted through existing damage calculation; feather fire rate uses the existing firing-interval path. Independent turret action cooldowns retain their existing rules. |
| Existing saves | No progression-version bump/reset. Stable IDs are preserved, Sawblade reuses ID 9, and Adrenaline appends ID 13. |

## New item progression

Each row adds to the preceding levels. Both new items have one charge; cooldown begins on use.

| Level | Sawblade | Adrenaline |
| --- | --- | --- |
| 1 | 10 damage, 1 pierce; 30-second cooldown | +50% damage/fire rate for 5 seconds; 60-second cooldown |
| 2 | 15 damage, 2 pierces | 7-second duration |
| 3 | Also fire behind the player | +75% damage/fire rate |
| 4 | 20-second cooldown | 50-second cooldown |
| 5 | Knock-up and five-second stun | Heal 1 HP on use |
| 6 | 25 damage, 3 pierces | 10-second duration |
| 7 | Repeat volley after 1 second | +150% for the first 5 seconds |
| 8 | 15-second cooldown | 40-second cooldown |
| 9 | 35 damage, 5 pierces | 12-second duration |
| 10 | 7 pierces, airborne ricochet and permanent Bleeding | +150% throughout; heal 2 HP |

## Verification actually performed

Unity 6000.0.35f1 compiled the final runtime changes successfully with no compiler errors. The connected Editor is stopped after verification. Tests used the project's existing isolated-save workflow; the normal player save was not used. Preference/device snapshots were restored on leaving Play Mode.

| Check | Result |
| --- | --- |
| `Update14Verification.Menu()` | **78 assertions passed**: six-level card values, item IDs/cooldowns, icons, version-3 save preservation, retired loadout cleanup, pagination and locked silhouettes. |
| Existing `ItemReworkVerification.CheckEconomy()` | Passed: unlocks, duplicate shards, upgrade costs, co-op loadouts, daily rewards, reset boundary, ascension and persistence. |
| `Update14Verification.MenuInteractions()` | **20 assertions passed**: box fade/reveal, named shards, original font/white infill, equal menu spacing, centered upgrades and immediate tip Continue. |
| `Update14Verification.Gameplay()` | **138 assertions passed**: poison/bleed timing, nonstacking/expiry, Frozen physics and thaw, five-second stun, icon order, ranged Thorns/pool cleanup, Vampire hits, exactly-once electric criticals, overlapping fire, radiation, all Adrenaline levels, lethal Rebirth, viewport inferno, all Sawblade damage/pierce tiers and real ground/airborne hit sweeps. |
| `Update14Verification.CoopIcons()` | **27 assertions passed**: two local players using a virtual controller, health/name clearance at two zooms, wheel clearance and actual left/right UI mesh orientation. |
| Visual inspection | Item page two, centered shop upgrades, and the final co-op debuff/wheel layout were rendered and inspected. Screenshots are in `Tools/Update14Evidence/`. |
| Serialized changes | Seven card assets updated and Hypersonic removed through Unity APIs. MainMenu was compared against its pre-task backup: our only scene change is removal of the retired registry entry; the user's original changes remain. |
| Source/import checks | New scripts and texture have Unity-generated `.meta` files. No package, project-setting, prefab-YAML or build-profile edits were made by this task. |

Total: **263 targeted assertions**, plus the existing economy checks. These are controlled integration checks, not a complete campaign playthrough.

The verification session recorded a rejected screenshot output path, which was corrected by capturing inside the project. An earlier item-box CanvasGroup exception was fixed and the reveal subsequently passed. On the final resumed Editor session, compilation is healthy and the captured log has no gameplay errors; the Editor reports one older error that is outside the captured buffer. The startup log contains a failed Editor update check (HTTP 410). The Console was not cleared, and a completely error-free Editor history is not claimed.

Not verified: a standalone/WebGL build, a full long-running survival session, balance/performance under extreme enemy counts, all terrain arrangements, a complete tutorial playthrough, or physical keyboard/controller input. The old broad card/enemy verification suites contain historical assumptions; only the listed checks are claimed here.

## Unity Inspector and scene/prefab setup

**No additional mandatory setup is required for the existing MainMenu and SampleScene.** The targeted asset/registry setup was already executed in Unity. New runtime components and icon renderers are created by the existing initialization paths; the atlas loads from Resources.

For a new or custom player prefab, retain these existing references:

1. `PlayerController.GroundLayer` must contain the walkable ground layers for Sawblade traces.
2. `PlayerController.FireTrailPatchPrefab` supplies the inferno's existing fire visuals.
3. `MainMenuUI.UIFont` and `GameUI.UIFont` must reference the original `Assets/Fonts/DuckDefenderTestFontv2.asset` and its authored material/atlas.
4. `GameUI.KeyIcon` is optional; leave it empty to use the supplied key sprite.

Do not rerun the complete historical card-rework setup to apply this update. `Tools/Update14Setup.cs` is the targeted, reviewable setup script; its changes are already present. It refuses to run while playing or with dirty open scenes.

Serialized impact: `PoisonFeatherDuration` is appended to `StatType`; existing enum values are not reordered. Poison Feathers now serializes that modifier. Adrenaline appends the item ID array entry. Old fields needed for serialization/source compatibility remain. Existing asset GUIDs were retained; Hypersonic's asset and metadata were intentionally deleted through Unity.

## Play Mode checklist

- [ ] Test both items at levels 1, 3, 5, 7 and 10 on flat ground, ledges and walls; confirm facing, reverse blades, one-second second volley, cooldown and airborne ricochets feel right.
- [ ] Confirm Adrenaline's visible effect on firing speed, levels 7-9 dropping to +75% after five seconds, healing on use, expiry and death cleanup.
- [ ] Apply overlapping poison/fire/radiation and verify fixed potency, refresh behavior and removal when leaving zones.
- [ ] Verify Absolute Zero freezes, then applies Chilled for five seconds; inspect ordered four-wide icons and the separate Marked target.
- [ ] Trigger lethal Rebirth during a real wave; confirm full heal, ten seconds of flames, no stat jump, no instant screen wipe and no second revival that run.
- [ ] Take melee, flying-projectile and lobber hits with Thorns; confirm the attacker is damaged and contact alone does not trigger it.
- [ ] Verify Vampire still heals on its healing-feather hit, applies Bleeding, and no longer drops healing orbs on every enemy death.
- [ ] Open item boxes with mouse and controller; confirm fade, item-specific shard labels, locked silhouettes, both item pages and the left/right wheel.
- [ ] Use physical E/Enter, pointer Continue and controller Confirm in tips/tutorial; check held inputs do not skip a newly opened popup.
- [ ] Play co-op with both health-display styles and preferred zooms; evaluate readability when players stand very close together.
- [ ] Make the normal target-platform build when ready to ship.

## Repeating the checks

Use the installed Unity CLI from the project root. First run `UIUpdateVerification.StartPlay()` through Pipeline `eval`. Then invoke `run_script` on `Tools/Update14Verification.cs`, in this order: `MenuInteractions`, `Menu`, `LoadGameplay`, `Gameplay`, `CoopIcons`. Each entry is prefixed by `Update14Verification.`. Set a 45-second script timeout. Exit Play Mode afterward so the existing cleanup restores preferences and input devices. `CoopIcons` creates a temporary virtual controller and disables camera movement only inside the test run.

The setup/verification tools are outside `Assets` and do not enter player builds. No runtime method-reload overrides were installed. PNG evidence was moved outside Assets; accidental capture imports were removed through Unity AssetDatabase.

## Art

The existing Sawblade icon is reused. `CombatIcons.png` was generated and edited using the imagegen skill/tool with a transparent background, matching the requested simple pixel-art motifs: ice cube, snowflake, green/red drops, slime, broken bone, flame, radiation, dazed stars, crosshair, orange-yellow syringe and key. It is a four-column, three-row atlas; runtime sprites use the matching cells. No replacement player/enemy artwork or font atlas was generated.

## Every changed file and why

The implementation was found saved in commit `a680d94` (`Item 2.0`) when this task resumed. The assistant did not create that commit or push changes. This report and the historical-document notice are the final documentation additions. The inventory below covers the implementation relative to the pre-task base, plus those additions.

| File | Purpose |
| --- | --- |
| `Assets/Cards/Upgrades/Gadget Upgrades/Marksman.asset` | Describes guaranteed double-damage critical hits on Marked targets. |
| `Assets/Cards/Upgrades/Mobility Upgrades/Fire Trail.asset` | Describes On Fire and the ascended Slowed effect. |
| `Assets/Cards/Upgrades/Mobility Upgrades/Hypersonic.asset` | Removed the retired card through Unity AssetDatabase. |
| `Assets/Cards/Upgrades/Mobility Upgrades/Hypersonic.asset.meta` | Removed with its retired asset through Unity AssetDatabase. |
| `Assets/Cards/Upgrades/Munitions Upgrades/Frosty Feathers.asset` | Frozen wording and five-second Chilled after Absolute Zero thaw. |
| `Assets/Cards/Upgrades/Munitions Upgrades/Healing Feathers.asset` | 15-to-10 attack thresholds; Vampire retains healing feathers and adds Bleeding. |
| `Assets/Cards/Upgrades/Munitions Upgrades/Poison Feathers.asset` | Replaces scaling poison DPS with 2-to-12-second duration. |
| `Assets/Cards/Upgrades/Survival Upgrades/Second Wind.asset` | Documents the new full-heal/inferno Rebirth. |
| `Assets/Cards/Upgrades/Survival Upgrades/Throns.asset` | 2-to-12 damage progression; retaliation against the damaging attacker. Historical filename retained. |
| `Assets/Resources/CombatIcons.png` | Transparent atlas: ten debuffs, Adrenaline syringe and key. |
| `Assets/Resources/CombatIcons.png.meta` | Unity-generated import metadata for the new atlas; no hand-authored GUID. |
| `Assets/Scenes/MainMenu.unity` | Removes Hypersonic from ShopManager. The pre-existing user scene edits were preserved. |
| `Assets/Scenes/SampleScene.unity` | Removes Hypersonic from CardManager through the Editor. |
| `Assets/Scripts/AscensionEffects.cs` | Rebirth creates the timed inferno instead of instantly defeating visible enemies. |
| `Assets/Scripts/BouncyEnemyProjectile.cs` | Carries attacker ownership and outgoing damage multiplier; applies Injured and clears pooled state. |
| `Assets/Scripts/BuzzerEnemy.cs` | Status-scaled attack clock and projectile attacker attribution. |
| `Assets/Scripts/CardDefinition.cs` | Appends PoisonFeatherDuration without changing existing serialized enum indices. |
| `Assets/Scripts/CardManager.cs` | Applies poison duration and ignores the retired Hypersonic modifier/registry entry. |
| `Assets/Scripts/CombatStatus.cs` | Shared fixed-potency debuffs, timing, zone overlap, thawing, ordered icons and Marked placement. |
| `Assets/Scripts/CombatStatus.cs.meta` | Unity-generated metadata for the new runtime component. |
| `Assets/Scripts/CoopRunUI.cs` | Exposes the world-space clearance above the health/name UI at the current camera zoom. |
| `Assets/Scripts/Editor/CardReworkSetup.cs` | Keeps card authoring defaults consistent with this update. |
| `Assets/Scripts/Editor/CardReworkVerification.cs` | Updates the superseded Rebirth stat-scope assertions. The entire historical suite was not rerun. |
| `Assets/Scripts/EnemyBase.cs` | Integrates status movement/attack/damage, Marked, fixed DOT, knock-up and constraint restoration; removes Vampire death orbs. |
| `Assets/Scripts/EnemyProjectile.cs` | Attributes ranged hits for Thorns and applies elite Slowed; resets pooled ownership. |
| `Assets/Scripts/EnemyTipUI.cs` | Real Continue button, no timed gate, held-input protection and updated enemy explanations. |
| `Assets/Scripts/FireTrailPatch.cs` | Exposes overlapping enemies to shared On Fire, plus Slowed for Obsidian Trail. |
| `Assets/Scripts/FlyingEnemy.cs` | Status-scaled attack clock and attacker attribution for the legacy flying implementation. |
| `Assets/Scripts/ItemArea.cs` | Shared radiation/fire zones and ten-second viewport-bounded Rebirth inferno using existing fire visuals. |
| `Assets/Scripts/ItemCatalog.cs` | Adds Sawblade and Adrenaline availability, stable IDs, upgrade descriptions, charges, cooldowns and art lookup. |
| `Assets/Scripts/ItemPickup.cs` | Uses the new key sprite unless GameUI supplies an authored override. |
| `Assets/Scripts/ItemReworkMenuUI.cs` | Fades the box during reveal, names item-specific shards, and safely creates the fade CanvasGroup. |
| `Assets/Scripts/ItemSawblade.cs` | Ground-travelling projectile with level-dependent damage/piercing, stun, knock-up, airborne ricochet and bleeding. |
| `Assets/Scripts/ItemSawblade.cs.meta` | Unity-generated metadata for the new projectile component. |
| `Assets/Scripts/ItemWheelUI.cs` | Matches left/right selection halves to icons and moves the wheel above active debuff rows. |
| `Assets/Scripts/LoadoutPanel.cs` | Four items per page, second page for new items, locked silhouettes, and named shard costs. |
| `Assets/Scripts/LobberEnemy.cs` | Status-scaled volley clock and projectile attacker attribution. |
| `Assets/Scripts/MainMenuUI.cs` | Evenly spaces the six main buttons while preserving their sizes and aspect ratios. |
| `Assets/Scripts/PlayerController.cs` | Removes Hypersonic contact logic, exposes facing for Sawblade, and stops gravity drift during stun. |
| `Assets/Scripts/PlayerData.cs` | Clears retired Hypersonic starting-card selections; existing array normalization accommodates the appended item ID. |
| `Assets/Scripts/PlayerHealth.cs` | Shared statuses, attacker-based Thorns, Injured, full-health Rebirth and status cleanup on death/revival. |
| `Assets/Scripts/PlayerItems.cs` | Sawblade volleys and all ten Adrenaline levels; cooldown/charge integration and buff cleanup. |
| `Assets/Scripts/PlayerStats.cs` | Adrenaline/Injured multipliers, poison duration, and inert legacy Rebirth stat multiplier. |
| `Assets/Scripts/Projectile.cs` | Shared poison duration, Vampire bleeding, and exactly-once Marked criticals including electric chains. |
| `Assets/Scripts/ShopManager.cs` | Filters retired Hypersonic entries from runtime shop registries. |
| `Assets/Scripts/ShopUpdateUI.cs` | Centers permanent upgrades within the shop panel. |
| `Assets/Scripts/SwarmerEnemy.cs` | Status-scaled windup/cooldown, outgoing damage and melee attacker attribution. |
| `Assets/Scripts/TutorialDirector.cs` | Adds E alongside existing Continue inputs and exposes the selected Continue controller. |
| `Assets/Scripts/WeaponPlayer.cs` | Emits Vampire healing feathers and carries poison duration through ordinary/elemental feathers. |
| `Docs/ARCHITECTURE.md` | Updates current Rebirth, status, collection, item and UI behavior. |
| `Docs/REBIRTH_STAT_SCOPE.md` | Marks the earlier eight-stat Rebirth report as historical and links the current implementation. |
| `Docs/UPDATE_14_IMPLEMENTATION.md` | This completion report, decisions, file inventory, verification limits and Play Mode checklist. |
| `Tools/Update14Evidence/coop.png` | Final visual check of stacked debuffs, health/name clearance and item-wheel clearance. |
| `Tools/Update14Evidence/index.png` | Visual check of Sawblade and Adrenaline on item page two. |
| `Tools/Update14Evidence/shop.png` | Visual check of centered permanent upgrades. |
| `Tools/Update14Setup.cs` | Reviewable targeted Editor script for the seven card updates, registry cleanup and atlas import. |
| `Tools/Update14Verification.cs` | Repeatable isolated Play Mode checks for card/save/menu/combat/co-op integration. |
