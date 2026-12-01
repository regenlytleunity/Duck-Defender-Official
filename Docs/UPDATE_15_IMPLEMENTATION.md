# Update 15 implementation

The update adjustments are implemented, including the follow-up gold-counter
and lobber-duration changes. Injured retains its 1 damage per second, but
lobber projectiles and pools now inflict it for two seconds. Direct impact/pool
damage and projectile behavior remain unchanged.

## Behavior

- Elite ground melee stuns players for one second. It still uses the Stunned
  icon and blocks movement/feather attacks. Other stuns retain five seconds;
  a short stun does not truncate a longer existing one.
- Solo health, XP, coins and keys have equally spaced row centers. The coin
  image preserves its sprite aspect ratio and has a centered pivot. The gold
  counter shows the number without the G suffix.
- A saved-key balance appears beneath the coin counter, refreshes immediately
  on pickup and reinitializes on scene entry. The shared host balance also
  appears in co-op, above the classic health bars. Core tutorial hides it.
- The key uses the existing GameUI.KeyIcon override, or CombatIcons key by
  default. Its aspect ratio is preserved; the default sheet's padding is
  compensated with uniform scaling. No new artwork is generated.
- Item boxes show `Click to open` for pointer input. Packs show `Swipe to open`.
  Both show `Press (A) to open` for the default controller binding, or the saved
  Interact binding when remapped. Hints update as input devices change. The box
  hint disappears when the reveal animation starts.
- New text uses the original DuckDefenderTestFontv2 bitmap font/material and
  white infill through CoopUIElements.

## Files changed and why

| File | Purpose |
| --- | --- |
| `Assets/Scripts/CombatStatus.cs` | Apply the one-second elite-ground/player exception while preserving the normal five-second stun. |
| `Assets/Scripts/PlayerHealth.cs` | Carry the attacking enemy into stun application and apply two-second lobber injury. |
| `Assets/Scripts/SwarmerEnemy.cs` | Pass the melee attacker into the existing stun path. |
| `Assets/Scripts/EnemyTipUI.cs` | Correct elite-ground stun and normal/elite lobber injury durations. |
| `Assets/Scripts/GameUI.cs` | Space the solo HUD, preserve currency image aspects, create/style/initialize the key counter and honor tutorial visibility. |
| `Assets/Scripts/CoopRunUI.cs` | Let GameUI own currency positioning so co-op does not overwrite the shared currency layout. |
| `Assets/Scripts/ItemPickup.cs` | Refresh the key counter after saving a collected key. |
| `Assets/Scripts/ControllerBindings.cs` | Track active menu input and format opening hints using the saved controller mapping. |
| `Assets/Scripts/ControllerMenuNavigation.cs` | Feed device activity into that shared prompt state. |
| `Assets/Scripts/MainMenuUI.cs` | Refresh the pack opening hint for the current input. |
| `Assets/Scripts/ItemReworkMenuUI.cs` | Create, refresh and hide the box opening hint. |
| `Tools/Update15Verification.cs` | Repeatable isolated Play Mode checks, compiled in memory outside Assets. |
| `Docs/ARCHITECTURE.md` | Document current stun, currency HUD and opening-prompt behavior. |
| `Docs/UPDATE_15_IMPLEMENTATION.md` | Record scope, files, setup and verification. |

## Unity setup and serialization

No additional Unity Inspector, scene or prefab setup is required. Existing
GameUI, MainMenuUI, currency sprite and font references are reused. GameUI.KeyIcon
remains optional; SampleScene uses the existing CombatIcons fallback.

No serialized field was added or renamed. No scenes, prefabs, assets, metadata,
packages or project settings were intentionally edited. No new imported Unity
asset was created. The verification script lives outside Assets and needs no
Unity-generated metadata. Changes are uncommitted; the clean starting revision
was `d397f5e`.

## Verification

- Static review of source, call sites and serialized references; no serialized
  ApplyStun callbacks were found. `git diff --check` passed.
- Unity 6000.0.35f1 compilation succeeded.
- Final completed targeted runs: 20 menu/input checks, 25 solo checks and
  23 two-player classic co-op checks passed.
- Isolated Play Mode used the existing UIUpdateVerification harness, temporary
  save and controller/preference restoration. Frames advanced during timed checks.
- Menu checks covered pointer/controller switching with a controller connected,
  remapped confirmation, disconnect, authored white font, hint visibility and
  completion of the item reveal.
- Solo and two-player classic co-op checks covered initial saved key balance,
  one increment for a pickup, sprite aspect preservation, icon alignment,
  one-second stun expiry, the visible Stunned icon, ordinary five-second stun,
  and two-second Injured expiry with 1 DPS and no Poison. Gold text is checked
  for a formatted number with no suffix.
- Game-view captures were inspected for the box hint and solo/co-op currency HUD.
  The default key's visible size was adjusted after the first visual review.
- Play Mode was exited; MainMenu was restored with no unsaved scene changes and
  the temporary-save override cleared.
- The runtime log cursor recorded no new gameplay exceptions. Unity's native
  Console retained `You may not pass in objects that are already persistent`,
  from `UnityEditor.Build.Profile.BuildProfileContext.OnDisable` during reload.
  This is an Editor build-profile serialization error; build settings were left
  unchanged and it was not treated as a gameplay failure or a clean Console.

These are targeted runtime checks, not full playthroughs. No standalone/WebGL
build was made, no physical-controller session was performed, and mobile and
additional screen resolutions were not evaluated. No unrelated Inspector wiring
was audited.

## Play Mode checklist

1. Play SampleScene solo. Compare health/XP/coin/key row spacing and the coin's
   proportions at your normal window size. Collect a key and verify one increment.
2. Repeat with classic and above-player co-op health styles; check that the shared
   currencies remain readable and clear of health bars.
3. Take an elite ground melee hit. Confirm the icon appears and movement/fire
   return after one second. Verify lobber injury ends after two seconds.
4. Open a card pack with the mouse, then use a controller. Check `Swipe to open`
   switches to the current Interact binding and back when using the mouse.
5. Open an item box. Check `Click to open` / the controller prompt, and that the
   hint disappears during the reward reveal. Repeat after remapping Interact.

For repeatable checks, start `Duck Defender > UI > Start Isolated Play Verification`,
then invoke the `Menu` and `Gameplay(bool coop)` entries in
`Tools/Update15Verification.cs` with Pipeline `run_script`. Captures are written
to `tmp/update15`. Exit Play Mode to restore the harness's saved preferences and
devices.

References consulted: repository AGENTS/architecture/workflows; Unity CLI and
Pipeline script/lifecycle and Play Mode verification guides; installed uGUI
Basic Layout, Rect Transform and Image documentation.
