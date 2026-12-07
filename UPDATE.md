# Game update guide

What to do when Air Defender updates, and a list of every piece of game code the co-op mod depends on: where it is, how to find it again in a new build, and what happens when it changes.

The mod reaches the game in four ways. Only the first one is caught by the compiler:

| How the mod reaches the game | What happens when the game changes | How you find out |
|---|---|---|
| **Compile-time.** Direct calls into the publicized `lib/AirDefender.dll`, `typeof`, `nameof`. | The build fails. | `scripts/check-game-update.ps1` compiles against the new game. |
| **Harmony / AccessTools by name.** A missing target, a new overload or a renamed parameter. | Usually the log shows `Patching failed - co-op disabled`. Sometimes a different overload gets patched without any message. | `named-targets` section of the report, and the log markers. |
| **Plain strings and naming conventions** (SimulationGate type lists, GlobalTargets allowlists, save markers, satellite type names, scoring method prefixes). | **Silent.** That piece of the mod just stops working. | `string-refs` and `scoring-guards` sections, and the startup counts. |
| **Behaviour and copied code** (SpawnCatalog copies of GameSaveManager restore code, the radar-hit call path, reflection field sync). | Silent desync or wrong behaviour. | `il-hash`, `callers`, `field-schemas`, `mirror-schemas`, `sim-candidates` sections, and the `[DIGEST]` lines in a local test. |

New game content the mod doesn't know about yet (new simulation types, contact types, player actions) is listed in the report's **New candidates** section. [Section 4.1](#41-new-candidates-gate-route-mirror-spawn-save) explains how to decide what each one needs.

---

## 1. Baseline (the build the mod works on)

Recorded by `scripts/snapshot-game-baseline.ps1` in `_baseline/27196948/` (git-ignored; it holds a copy of the game's `Managed` folder, the file hashes, `env.json` and `refdump.txt`). Recorded 2026-12-07 with mod 0.3.2. The check uses the newest baseline by `env.json` `snapshotUtc`. The older ones (`_baseline/27172987/`, `26140834/`, `25378621/`) are kept for reference.

`manifest.json` holds only the size and SHA256 of every game file. Every symbol check comes from `tools/RefDump`, which the check re-runs on both builds with the current mod source, so `refdump.txt` in the baseline is only for reference.

| Item | Value |
|---|---|
| Steam build id | **27196948** (v0.9.0 hotfix, 2026-12-07; manifest 2469138914273483296); previous 27172987 (v0.9.0 "Major Winter Update"), 26140834, 25378621 |
| `AirDefender.dll` | 7,984,128 bytes, SHA256 `BF679F5B03890ABBF499DE56C8B2348CC3AB3D6E4EF40D55AA302E2A1DB67868` |
| Handshake fingerprint (first 12 hex digits of the `AirDefender.dll` MVID) | `150e137fa029` |
| Unity | 6000.4.0f1 (8cf496087c8f), **Mono** (`MonoBleedingEdge`; no `GameAssembly.dll`) |
| `boot.config` build-guid | `8572174bf3cd4d5cb6e546528d263594` |
| BepInEx / Doorstop / HarmonyX | 5.4.23.5 / 4.5.0 / 2.9.0 |
| Steamworks.NET | 2025.162.1 (SDK 1.62, `steam_api64.dll` 09.60.44.10) |
| Save schema | `CurrentNamedSaveSchemaVersion = 3`, `CurrentParkedAssetStateSchemaVersion = 1` |
| Startup log counts | `SimulationGate: 72 frame methods gated, 9 tick owners`, `Scoring guards: 29`, `Command routes: 102` (mod 0.3.2) |
| Game assemblies | `AirDefender.dll` (all the game code the mod's runtime lookups see) and `AirDefender.Utils.dll` (`ManagedTick`/`SessionReset`/`TickCadence` attributes, `HudScaleService`, `SessionSeedService`, `KeyInputService`, ...) |
| Mod | v0.3.2, `Protocol.Version` 6 |
| Decompile | `_decomp/AirDefender-27196948/` (ilspycmd 11.1.0.9782), with `AirDefender.Utils.dll` in `_asm/AirDefender.Utils/`. **Keep it**: the next check diffs against it. `_decomp/AirDefender-27172987/`, `-26140834/` and `_decomp/AirDefender/` (25378621) are older. |

---

## 2. Tools

| Tool | What it does |
|---|---|
| `scripts/snapshot-game-baseline.ps1 [-GameDir <dir>] [-Force]` | Records the current build into `_baseline/<buildid>/`. Run it once now, and again after the mod works on a new build. |
| `scripts/check-game-update.ps1 [-NewGameDir <dir>] [-Baseline <_baseline/id>] [-Full] [-SkipDecompile] [-Force]` | Compares the new build (default: the Steam install `..\..\Air Defender`) with the newest baseline. Writes `_update/<buildid>/REPORT.md`, clearing that folder first. **Refuses to run while Steam is still downloading or committing the update** (appmanifest `StateFlags`; `-Force` overrides) and warns when an update is queued but not installed. The compile runs when anything in `Managed` or the Unity version changed (or with `-Full`); the decompile runs when `AirDefender.dll` changed. An IL2CPP build, or no `AirDefender.dll`, writes a BLOCKER report and exits with code 2. |
| `scripts/check-game-update.ps1 -Logs [-LogDir <BepInEx dir>]` | After a test run, checks the startup counts against what they should be, and greps every failure marker. |
| `tools/RefDump` | `dump` writes a sorted text file of everything the mod depends on in a game DLL, scanning every `AirDefender*.dll` in the same folder. `diff` compares two dumps. The check script runs both. |
| `tools/decomp-diff/` | Python helpers for a type-level diff of two decompiles (`scan.py <decompile dir> <out.json>`, `analyze.py <old.json> <new.json>`), and `cs.gitattributes` for C# method names in `git diff` hunk headers. Used by the watchlist commands in [3.1](#31-change-patterns-and-watchlist). |
| `scripts/build.ps1 [-GameDir] [-OutLib] [-OutDir]` | Same as before, but it now decides whether to re-publicize by **hash**, not timestamp (copied game files keep their old timestamps). The extra parameters build against another game folder without touching `lib/` or `bin/`. |

What `check-game-update.ps1` writes to `_update/<id>/`:

| File | Contents |
|---|---|
| `REPORT.md` | Verdict, environment comparison, findings by severity, compile errors, reference-diff summary, **New candidates** (new ungated simulation types, new contact types, new unrouted service methods, types outside `AirDefender.dll`), and the changed decompiled files the mod depends on. |
| `refdiff.md` | Per-section `-`/`+` lines from RefDump (full detail). |
| `refdump-old.txt`, `refdump-new.txt` | The raw dumps. |
| `build.log` | Full compiler output from building against the new game. |
| `manifest-diff.txt` | Every game file that was added, removed or changed. |
| `decomp-diff-stat.txt`, `decomp-diff.patch` | `git diff --no-index` of the old and new decompiles. The new decompile goes to `_decomp/AirDefender-<id>/` (via a `.partial` folder, renamed only when complete), other game assemblies to `_asm/<name>/` inside it. |
| `ilspy.log` | Only when ilspycmd failed. |

Verdicts:

| Verdict | Meaning |
|---|---|
| `NO CHANGE` | Identical build. |
| `REBUILD ONLY` | Game code changed, but nothing the mod uses. |
| `REVIEW NEEDED` | The mod still builds, but referenced code, copied code or simulation types changed. |
| `CODE FIXES NEEDED` | Compile errors or missing references. |
| `BLOCKER` | The game is no longer Mono (IL2CPP, or no `AirDefender.dll`), or a similarly large change. |

The findings also flag: a queued Steam update (INFO), new or removed non-framework assemblies in `Managed` (HIGH: game code may have moved out of `AirDefender.dll`), a changed Mono runtime DLL (HIGH: Doorstop/BepInEx hook it), and obsolete-API compiler warnings (INFO: APIs a later engine removes; today `Object.GetInstanceID()` in `PresentationSync.cs`).

---

## 3. Update-day procedure

The Steam install (`steamapps\common\Air Defender`) updates. **`Air Defender Coop` stays on the old build** until the mod is fixed.

1. **Before the update (once): already done for 27196948.** `pwsh scripts/snapshot-game-baseline.ps1`.
2. **Wait for Steam to finish.** The Library must show no pending update, and `steamapps\appmanifest_3985030.acf` must have `buildid` = the new build and `StateFlags` 4. While Steam is still downloading or committing, the install folder can hold a mix of old and new files; the check refuses to run then, and warns if the update is queued but not yet started.
3. **Don't play co-op from the Steam install yet.** It also has BepInEx and the plugin installed. After the update, that plugin loads against the new game: patches may fail (co-op is switched off, the game still runs), or string lookups may silently break. To play the game unmodded in the meantime, rename `Air Defender\BepInEx\plugins\AirDefenderCoop`, or delete `winhttp.dll` there.
4. **Run the check:**
   ```
   pwsh scripts/check-game-update.ps1
   ```
   Open `_update/<newbuild>/REPORT.md`.
5. **Fix things in this order:**
   1. BLOCKER and engine findings ([section 6](#6-environment)).
   2. Compile errors from `REPORT.md` / `build.log`. Find the new name in `_decomp/AirDefender-<id>/`.
   3. Alerts (`MISSING`, `NOT FOUND`, `NOWHERE`, `!!`) and the prio-1 sections `named-targets` and `string-refs`. Alerts include `pinned T.M(...) MISSING` (a lookup pinned to exact parameter types no longer matches: in `PresentationSync` that disables co-op, in `RouteList` the route goes dead) and `MISSING(type moved to <assembly>)`.
   4. Prio-2 sections: `il-hash` (re-read the changed game methods and update the mod's copy), `mirror-schemas`, `save`, `scoring-guards`.
   5. Prio-3 sections: new `NOT gated` sim-candidates, new `DROP` lines in field-schemas, `services`, `callers`.
   6. The report's **New candidates** list, using [4.1](#41-new-candidates-gate-route-mirror-spawn-save), then the watchlist in [3.1](#31-change-patterns-and-watchlist).

   [Section 4](#4-reading-the-report-section--what-to-change) maps each section to the code to change.
6. **Move the coop copy to the new build.** Steam, BepInEx and mod files are left alone:
   ```
   robocopy "D:\SteamLibrary\steamapps\common\Air Defender" "D:\SteamLibrary\steamapps\common\Air Defender Coop" /E /XD BepInEx CoopMod .claude /XF winhttp.dll doorstop_config.ini .doorstop_version steam_appid.txt changelog.txt
   ```
   robocopy `/E` doesn't delete files the update removed. Check `manifest-diff.txt` for `-` lines and delete those by hand.
7. **Build and test:**
   ```
   pwsh scripts/build.ps1
   pwsh scripts/run-local-test.ps1 -HostScript host5x -ClientScript client-cmds -Seconds 120
   pwsh scripts/check-game-update.ps1 -Logs
   pwsh scripts/run-local-test.ps1 -HostScript host5x -ClientScript client-cmds -Clients 3 -JoinStagger 25 -Seconds 200
   pwsh scripts/check-game-update.ps1 -Logs
   pwsh scripts/run-local-test.ps1 -HostScript host-events -ClientScript client-events -Seconds 240
   pwsh scripts/check-game-update.ps1 -Logs
   ```
   `build.ps1` re-publicizes `lib/AirDefender.dll` automatically, because the hash changed.
8. **Versions:**
   - Bump `Plugin.Version` (`src/AirDefender.Coop/Plugin.cs`) and `<Version>` (`AirDefender.Coop.csproj`) together.
   - Bump `Protocol.Version` (`Net/Protocol.cs`) if any message layout, `MsgType`, `RouteList` order or `SpawnCatalog.Kind` changed.
   - The game fingerprint updates by itself when `AirDefender.dll` changes.
9. **Release:**
   - Run `pwsh scripts/package.ps1`.
   - Update the README status and limitations if behaviour changed.
   - If a new BepInEx was needed, update `.deps/`, `package.ps1`, `Install-AirDefenderCoop.ps1` and the README.
10. **New baseline:** run `pwsh scripts/snapshot-game-baseline.ps1`, update [section 1](#1-baseline-the-build-the-mod-works-on), then delete old `_update/` and `_decomp/AirDefender-*` folders you no longer need.
11. Reinstall the plugin into the Steam install with `pwsh scripts/install.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Air Defender"`, and ask the other players to update both the game and the mod.

---

### 3.1 Change patterns and watchlist

**Patterns from past updates** (25378621 → 26140834 → 27172987):
- The developer only adds. Last time no type was renamed and no private field on a synced type was renamed. Expect **appended optional parameters** (10 of 20 signature changes), `void` becoming `bool`/`int` (6), and **new features arriving as clusters with a shared name prefix**. A cluster usually has a driver MonoBehaviour with `Update`, a static `*Service` (player actions), a static `*Registry` with `s_` collections, a `[Serializable] *SaveState` with a new `SaveBlob` field, an `Export*ForSave`/`Restore*AfterLoad` pair, and hooks into the big UI classes.
- An appended optional parameter breaks every lookup pinned to exact parameter types. In `PresentationSync` that means **co-op is disabled**. RefDump now checks every pinned lookup (`pinned ... MISSING`).
- A routed `void` method that starts returning a value turns into a **blocking** route on its own (one round trip per click). Check the return types in `named-targets` for routed methods.
- `GameSaveManager` is where the mod's copied code goes stale: 5 of the 8 changed `il-hash` lines last time.
- New static services sometimes get ticked from an unrelated owner (`TrafficPressure.Tick` runs inside `PlayerXpTicker`). Check new `X.Tick(` calls, not just new MonoBehaviours.
- 27172987 (0.9.0) was much bigger (AirDefender.dll 4.3 → 8.0 MB) but followed the same rules: nothing the mod used was renamed. The breakage was behavioural: a mover became an `IContact` (IFR departures vanished on clients), new UI paths called new methods instead of the routed ones (`OrderReturnToBase`, `TryRequestRefuel`), and a new pause-menu flow (Watch Briefing, NEW SESSION, autosave) needed client guards.

**Watchlist commands.** Run these in Git Bash from `CoopMod` after the check has made the new decompile. They cover what the report doesn't flag on its own.
```bash
OLD=_decomp/AirDefender-27196948/AirDefender   # the current baseline
NEW=_decomp/AirDefender-<newid>/AirDefender
# 1. New files grouped by name prefix (feature clusters)
diff -rq $OLD $NEW | grep '^Only in' | sed 's/.*: //' | sed -E 's/^([A-Z][a-z]+[A-Z]?[a-z]*).*/\1/' | sort | uniq -c | sort -rn | head -30
# 2. Type-level diff: new/removed types, frame methods, signature changes, new statics, save records
python -I tools/decomp-diff/scan.py $OLD _update/<newid>/old.json && python -I tools/decomp-diff/scan.py $NEW _update/<newid>/new.json && python -I tools/decomp-diff/analyze.py _update/<newid>/old.json _update/<newid>/new.json > _update/<newid>/type-diff.txt
# 3. Which methods changed inside the classes the mod copies from (method names in hunk headers)
for f in GameSaveManager ContactRegistry RadarPrimaryHistory TrackManager VoiceAudioQueue TimeControlsUI QRAQuickLaunchService RadioChannelUI SfxServiceImpl; do
  echo "== $f"; git -c core.attributesFile=tools/decomp-diff/cs.gitattributes diff --no-index -U0 $OLD/$f.cs $NEW/$f.cs | grep -oE '^@@.*@@ .*' | sed 's/^@@[^@]*@@ *//; s/(.*//' | sort | uniq -c | sort -rn | head -8; done
# 4. Static services ticked from someone else's Update or tick
diff <(rg -No --no-filename '\b([A-Z]\w+)\.(Tick|Step|Advance|Pump|Process)\w*\(' -r '$1.$2' $OLD | sort -u) <(rg -No --no-filename '\b([A-Z]\w+)\.(Tick|Step|Advance|Pump|Process)\w*\(' -r '$1.$2' $NEW | sort -u)
# 5. TickManager.Register must still have exactly one overload (a second one is ambiguous: co-op disabled)
rg -n 'static void Register\(' $NEW/TickManager.cs
# 6. New SaveBlob fields, schema constants, Export/Restore pairs
diff <(awk '/class SaveBlob$/,/^\t}$/' $OLD/GameSaveManager.cs | rg -o 'public [^=;(]+ (\w+)( = [^;]*)?;' -r '$1' | sort) <(awk '/class SaveBlob$/,/^\t}$/' $NEW/GameSaveManager.cs | rg -o 'public [^=;(]+ (\w+)( = [^;]*)?;' -r '$1' | sort)
rg -n 'CurrentNamedSaveSchemaVersion =|CurrentParkedAssetStateSchemaVersion =' $NEW/GameSaveManager.cs
diff <(rg -No --no-filename 'static \S+ ((Export|Restore|Import)\w*(ForSave|AfterLoad|SaveState)\w*)\(' -r '$1' $OLD | sort -u) <(rg -No --no-filename 'static \S+ ((Export|Restore|Import)\w*(ForSave|AfterLoad|SaveState)\w*)\(' -r '$1' $NEW | sort -u)
# 7. New static collections and singletons (host writes, UI reads: clients' panels stay empty unless mirrored)
diff <(rg -No 'static (readonly )?(Dictionary|HashSet|List|Queue|\w+\[\])[^;(=]* (\w+)\s*[=;]' -r '$3' $OLD | sed 's#.*[/\\]##' | sort -u) <(rg -No 'static (readonly )?(Dictionary|HashSet|List|Queue|\w+\[\])[^;(=]* (\w+)\s*[=;]' -r '$3' $NEW | sed 's#.*[/\\]##' | sort -u)
# 8. Theatre / role / AOR enums (WorldSync parses them by name)
rg -n -A8 'enum (Theatre|Role)\b' $NEW/PlayerSession.cs; rg -n -A6 'enum Aor\b' $NEW/AorManager.cs
# 9. Scoring methods the On/Add/Apply guard would miss
rg -No 'public static void (\w+)\(' -r '$1' $NEW/TriStateScoringService.cs | rg -v '^(On|Add|Apply|Set|Reset|Restore)'
# 10. Load / new-session / pause entry points (pause menu, Watch Briefing)
rg -n 'LoadFromPath\(|ResetToMainMenu\(|Time\.timeScale\s*=' $NEW | sed 's#^[^:]*[/\\]##' | sort | uniq -c | sort -rn | head -30
```
`tools/decomp-diff/` holds the Python helpers used for the 26140834 analysis (`scan.py` indexes types, members and save records; `analyze.py` diffs two indexes; `cs.gitattributes` makes git show C# method names in hunk headers).

---

## 4. Reading the report: section → what to change

| RefDump section | A change there means | Change in the mod |
|---|---|---|
| `compile-refs` | Every game type, method and field the built mod DLL uses, with the mod types that use it (`<-`). `MISSING` means the build will break. | Use the file named after `<-`. Find the new name with `rg -n "<oldName>" _decomp/AirDefender-<id>`. |
| `named-targets` | Members the mod looks up **by name** at runtime: Harmony attribute targets, `AccessTools.Method`, `RouteList`. Watch for `overloads=` going up (an ambiguous match), parameter names changing (Harmony injects arguments by name), and a routed method's return type changing from `void` (the route becomes blocking). `pinned T.M(sig) OK/MISSING` lines check every lookup pinned to exact parameter types (19 today: 11 routes, 8 PresentationSync patches). | Pin the overload with an explicit `Type[]`, or rename the patch parameter. See [5.2](#52-harmony-patches-patchescs), [5.4](#54-command-routes-commandsroutelistcs-methodroutercs). |
| `string-refs` | SimulationGate types, GlobalTargets allowlist fields, parked-asset markers, satellite type names, and `game string "X" used by game in: ...` for literals the mod copies from game code (`"Z"`, `"TRG "`, SpawnCatalog defaults). `NOT FOUND` / `MISSING` / `NOWHERE` fail silently. The `SimulationGate TOTAL` line is the count the mod should log. | [5.1](#51-simulationgate-puppetsimulationgatecs), [5.6](#56-global-state-replicationglobaltargetscs-customglobalscs), [5.7](#57-entity-spawns-replicationspawncatalogcs-entityreplicatorcs). |
| `scoring-guards` | Public static void `TriStateScoringService` methods named `On*`, `Add*` or `Apply*`. These are made host-only. | A renamed scoring method may drop out of the guard. Check `ReplicationPatches.ApplyScoringGuards`. |
| `save` | Save schema constants and the field lists of every save record the mod reads. | `WorldSync.cs`, `SpawnCatalog.cs`. |
| `mirror-schemas` | `[Serializable]` flag and field list of game structs the mod copies field by field or round-trips through `JsonUtility`: `SupplyFlightState`, `ChinookFlightState`, `PendingLaunchInfo`, `RadioChannel`, `ChaffCloudRegistry.Cloud`, `AsmaMessage`, `AsmaOption`, `VoiceAudioRequest`. | A new field is not mirrored until you add it (`PanelMirrors.cs`, `CustomGlobals.cs`, `PresentationSync.cs`). `serializable=False` on a JsonUtility type makes the mirror arrive empty with no error. |
| `il-hash` | The body of a game method the mod copies or relies on has changed. | Diff that method in the decompiles and update the mod's copy or assumption. The text in brackets on each line says which part of the mod. |
| `sim-candidates` | Every MonoBehaviour with `Update`/`LateUpdate`/`FixedUpdate` or a `TickManager.Register` call, marked `gated` or `NOT gated`. | A **new** `NOT gated` type that simulates (spawns, moves, decides, scores) must be added to a SimulationGate list. If it only presents (UI, audio, rendering), leave it. |
| `field-schemas` | What reflection sync sends or drops for each global target and each contact component type. | A new `DROP ... (unsupported type)` on real game state means it won't sync. Extend `FieldCodec` or add a `CustomGlobals` entry. |
| `services` | Public methods on `*Service`/`*Manager`/`*Controller`/`*Registry`/`*Dispatcher` types, minus queries and save/presentation plumbing, marked `routed=yes/no`. | A **new** `routed=no` method that a player triggers from the UI and that changes world state needs a `RouteList` entry (append only, bump `Protocol.Version`). Read-only and UI-only methods need nothing. |
| `callers` | Callers of `TrackManager.NotifyHit` and `ChaffCloudRegistry.Release`, types that play audio directly through `AudioSource`, and every file, Steam Cloud or PlayerPrefs writer. | A new NotifyHit caller is forwarded host to client (fine). A new ground-radar path outside `RadarPrimaryHistory.Update` breaks `RadarHitSync`. A new `AudioSource::` type plays sounds that never reach clients (fine for UI sounds). A new writer may escape `--coop-sandbox`. |
| `monobehaviours` | All MonoBehaviour types (StateReplicator's type ids are their sorted index of `AirDefender.dll` types). IContact types also show the field the clone path sets: `contactId`, or the `<ContactId>k__BackingField` of an auto-property (`RadarCircleMover`). Types in other assemblies are tagged `[asm=...]`. | Ids adjust automatically. `contactId-field=MISSING` on a contact type breaks `SpawnCatalog`'s clone path for that type. |
| `surface` | Full member list of every game type the mod touches. | Background for the sections above. |
| `asm` | The fingerprint, and the other game assemblies RefDump scanned. The fingerprint always changes when the code changes. | Nothing to do, unless a new assembly appears (see the `Assemblies` finding). |

`compile-refs` also includes types used only as generic arguments (`AddComponent<EnemyMarker>`, `JsonUtility.FromJson<T>`), so their files appear in the report's list of changed decompiled files the mod depends on.

### 4.1 New candidates: gate, route, mirror, spawn, save

The report lists lines that are new in this build. Last update this list held 6 ungated simulation types, 1 contact type and the TRG/Red Arrows/CAP/chaff services, which were exactly the things that needed work. Decide each one:

| Candidate | Question | If yes |
|---|---|---|
| `X frame=[Update] NOT gated` | Does `Update`/`LateUpdate`/`FixedUpdate` spawn, move, decide, score, or change shared state? (Read it in the decompile.) | Add `X` to `SimulationGate.WorldSimTypes` (scene services) or `EntityLogicTypes` (per-aircraft). The startup count goes up by the number of frame methods it declares. If it only draws, plays audio or handles input, leave it. If it is deterministic from the shared clock (like `RedArrowsDisplayService`), leave it and make its contacts local authority. |
| `X tick=yes NOT gated` | Same question for its `TickManager` callback. | Add `X` to `TickSimTypes`. |
| `AirDefender.X IContact ...` | Does it appear on the radar for everyone? | Give it a `SpawnCatalog.Kind` (append) if it has a save record, or make sure the clone path works (`contactId-field` not `MISSING`), or add its type name to `EntityReplicator.IsLocalAuthority` if every peer creates it itself. |
| `service X::M(...) routed=no` | Does a player trigger it (button, menu, hotkey, ASMA option), and does it change world state? | Append `MethodRouter.Add(h, typeof(X), nameof(X.M))` to `RouteList` and bump `Protocol.Version`. Pin argument types if `M` has overloads. If it only opens a dialog, keep it local (like `LaunchForContact`, reserved ids 0–1). |
| New static collection read by a `*UI`/`*Panel` (watchlist item 7) | Is the writer gated, so clients' panels stay empty? | Add a `CustomGlobals` entry (see `PanelMirrors.cs`). Use game types or parallel primitive lists in the JSON: `JsonUtility` silently drops a `List<>` of the mod's own nested classes. |
| New `SaveBlob` field / `Export*ForSave` pair (watchlist item 6) | It reaches clients at world join. Does it change mid-session? | Mirror it like the panels, or accept that it is only correct at join. |
| `[asm=...]` | Did game code move out of `AirDefender.dll`? | The mod resolves types through `typeof(TrackManager).Assembly` (SimulationGate, StateReplicator, ArgCodec, FieldCodec, CoopSession) and references `AirDefender.Utils.dll` only at compile time. Add the assembly to those lookups and to `AirDefender.Coop.csproj`. |

---

## 5. Reference inventory

Paths:
- `D` = the decompile folder: `_decomp/AirDefender-27196948/AirDefender/` for the current build, `_decomp/AirDefender-<id>/AirDefender/` for the new one. `AirDefender.Utils.dll` is in `_decomp/AirDefender-<id>/_asm/AirDefender.Utils/`.
- Game types live in `D/<Type>.cs`, except `D/../AirDefender.Failures/FailureManager.cs` and `D/../AirDefender.SaveLoad.Storage/LocalFileStorage.cs`.
- Mod paths are under `src/AirDefender.Coop/`.

Line numbers below are for 26140834 (checked 2026-12-05); rows added for 27172987 give none. Search by name. To find a reference in a new build, search for its name; line numbers will have moved:
```
rg -n "<name>" _decomp/AirDefender-<id>/AirDefender/<Type>.cs
```

### 5.0 How patches fail (`Plugin.cs`)

`Plugin.Awake` runs `Harmony.PatchAll`, then `SandboxPatches.Apply`, `SimulationGate.Apply`, `ReplicationPatches.ApplyScoringGuards`, `RouteList.Apply` and the remaining `Apply`s, all inside one `try`. Any exception logs **`Patching failed - co-op disabled: <exception>`** and turns co-op off. Patches applied before the failure stay applied.

| How the target is looked up | Not found | New overload appears |
|---|---|---|
| `[HarmonyPatch(type, name)]` with no argument types | Exception → co-op disabled | `Ambiguous match` → co-op disabled |
| `AccessTools.Method(type, name)` | Returns null and HarmonyX warns `AccessTools.Method: Could not find...`. `h.Patch(null)` then throws → co-op disabled | If one of the overloads takes no parameters, **that one is chosen silently**. Otherwise `AmbiguousMatchException` → co-op disabled |
| `AccessTools.Method(type, name, Type[])` | Null + warning | Not affected |
| A patch parameter bound by name (`contactId`, `target`, ...) that the game renamed | Harmony throws while patching → co-op disabled | — |

### 5.1 SimulationGate (`Puppet/SimulationGate.cs`)

**How it works.** Each name is resolved as `"AirDefender." + name` against the game assembly. For each type, the mod patches `Update`, `LateUpdate` and `FixedUpdate` if the type **declares** them (inherited ones are ignored) with a prefix that skips them on clients. Only the exact type is gated, not subclasses.

**How it breaks.**
- A missing type logs `SimulationGate: type X not found` and that type keeps simulating on clients, which desyncs them.
- A type that loses its `Update` produces **no log**; only the total count drops.

**Expected count:** `SimulationGate: 72 frame methods gated, 9 tick owners` (27172987; 69 on 26140834). The 71 types declare 72 frame methods, because `EnemyFighterEscortMover` declares both `Update` and `LateUpdate`, and `NimrodEwEmitter` and `NuclearDetonationWatcher` declare only `LateUpdate`.

**Host simulation depth.** On the host the same prefix (with a finalizer, sharing `__state`) counts `SimulationGate.HostSimDepth` while a gated frame method or tick runs. `PresentationSync` forwards sounds and alert banners produced inside that window ([5.9](#59-tracks-radar-time-and-presentation)). Coroutines a gated method starts are not counted.

**EntityLogicTypes (43):**
- AircraftAltitudeManager, AirToAirMissileMover, AirToGroundMissileMover, AirwayFollowerMover
- AwacsMover, BakedRouteFollowerMover, BallisticLaunchMover, CAPPairController
- CivilianTrafficController, DistanceTravelMissileLauncher, EnemyAircraftController, EnemyAltitudeController
- EnemyFighterAI, EnemyFighterEscortMover, EnemyMovementController, EnemyTankerMover, EnemyWeaponController
- IfrApproachController, IfrDepartureSpeedController, InterceptorOnboardRadar, JammingCapability, LegSpeedController
- MirvWarheadMover, NimrodSigintMover, OrbitMover, QRAEscortMover, QRAInterceptorMover, RadarCircleMover
- RigHelicopterShuttleController, SeadAircraftMover, TakeoffTurnMover, TankerSupportMover, TankerTrackMover
- TridentMissileMover, VfrCrossCountryController, VfrLocalSortieController, WaypointPathMover
- ForcePendingTag, MissionTargetController, NimrodEwEmitter, LandingAircraftMarker
- ReindeerAttackController, SantaTrackDatalinkFeed

**WorldSimTypes (28):**
- AirfieldArrivalSequencer, AirfieldDepartureSequencer, ArmageddonGameEndService, BloodhoundSamService
- Bootstrapper, ChinookSupplyService, CriticalBallisticLaunchDirector, CriticalRaidOrchestrator
- EnemyCampaignDirector, EnemyIntelligenceService, EnemyMissionScheduler, F3Spawner
- Failures.FailureManager, Fr24LiveTrafficService, HerculesSupplyService, HistoricalLaunchScheduler
- IdoDayOneManager, IdoIfrTrafficSpawner, IdoVfrTrafficSpawner, RadarDeceptiveJammingInjector
- RigHelicopterShuttleSpawner, ScenarioDirector, ScenarioRunner
- TrgSortieController (added for 26140834: one per air combat training sortie; its `Update` steps the engagement)
- NuclearDetonationWatcher (mod 0.2.2: a scene object whose `LateUpdate` destroys aircraft and adds casualties when an enemy reaches the map centre)
- StrategicWeaponsHotCoordinator (27172987: NADOC Weapons Hot authority timing)
- SurvivalScrambleService (27172987: automatic survival scramble; switched off in 0.9.0)
- RadarSiteBinocularsCoordinator (27172987: visual identification from radar sites)

**Not gated on purpose.** `RedArrowsDisplayService` (26140834) flies a timetabled display from the shared clock, so it runs on every peer and its jets are local authority ([5.7](#57-entity-spawns-replicationspawncatalogcs-entityreplicatorcs)). The other new `NOT gated` types in 26140834 only present: `AdTrainingAreaOverlayRenderer`, `GameplayMusicCues`, `IdentBatchConfirmUI`, `OtherChannelsBackgroundPlayer`, `TopRightMenuUI`.

**TickSimTypes (9).** These have their `TickManager` callbacks wrapped instead of their frame methods:
- RadarCoverageDespawn, ManifestEnforcer, IfrSeparationMonitor, TensionStateWatcher
- SantaEventDirector, DatalinkL11Manager, ForceCallsignSetter, CivilianLandingEscortService
- GlobalInterceptorMonitor

**`TickManager.Register`.** Patched with `AccessTools.Method(typeof(TickManager), nameof(Register))`, without argument types. The prefix binds the game parameters **by name**, `target` and `callback`.
- Old signature: `public static void Register(MonoBehaviour target, Action callback, string name, float intervalSeconds, bool useUnscaled = false)` at `TickManager.cs:174`.
- Each tick type calls `TickManager.Register(this, ManagedTick, "<Type>.ManagedTick", ...)`. Find them with:
  ```
  rg -n "TickManager.Register\(" D
  ```

**After an update:**
- Review `sim-candidates` for new `NOT gated` simulation types.
- Recent content types that are already gated include the Santa event, Fr24 live traffic and the IDO day-one spawners.

### 5.2 Harmony patches (`Patches/*.cs`)

Unless the row says "explicit `Type[]`", these patches specify no argument types, so **a new overload of any of them disables co-op**. The explicit-`Type[]` ones fail when a parameter is appended; RefDump's `pinned` lines check them. The parameter names in the last column are bound by name: a rename makes Harmony throw while patching, which disables co-op. The `named-targets` signatures show the names, but nothing alerts on them, so compare them by eye for every row whose target changed.

| Mod file | Target (old signature, decompile line) | Patch | Parameters bound by name |
|---|---|---|---|
| ReplicationPatches | `ContactRegistry.Register(IContact contact)` :46 | postfix | `contact` |
| ReplicationPatches | `TimeControlsUI.SetTimeScale(float scale)` (private) :479 | prefix | `scale` |
| ReplicationPatches | `BackgroundRunPolicy.PausesWhenUnfocused()` (27172987, explicit empty `Type[]`; the two-argument overload is pure) | postfix → false while co-op is on (replaces the 26140834 `TimeControlsUI.HandleFocusChanged` patch; `FocusPauseGate` and the audio pause ask this policy) | `__result` |
| ReplicationPatches | `Failures.LaunchUnserviceabilityService.EvaluateFormationLaunch(int requestedCount, List<int> unserviceableIndices)` → int (27172987) | prefix: on a puppet client every aircraft is serviceable (the host rolls MAINT snags) | `requestedCount, unserviceableIndices, __result` |
| ReplicationPatches | `TrackManager.TrySetOperatorClassification(string contactId, string identifier, Color color)` → `ClassificationApplyResult` :2358 | prefix | `contactId, identifier, color, __result` |
| ReplicationPatches | `IdentificationScoringEvaluator.Evaluate(TrackRenderer track, string contactId, int serialId, string oldIdentifier, string newIdentifier, bool triggerQraOnThreatIdent)` :9 | prefix | all six names and `__result`. On a client it opens the QRA dialog itself (`IsNewThreatIdent`, `OpenQraLaunchOptionsFor`, `ResolveCanonicalContactId`); the host's `HostIdentify` passes `triggerQraOnThreatIdent: false` |
| ReplicationPatches | `TrackManager.PropagateIdentifierAcrossWave(string, string, Color)` :2404 | prefix | — |
| LifecyclePatches | `GameResetService.IsProcessLifetimePlatformRoot(GameObject root)` (private static) :298 | postfix | `root, __result` |
| LifecyclePatches | `GameResetService.ResetToMainMenu()` :43 | prefix | — |
| LifecyclePatches | `GameSaveManager.LoadFromPath(string path, string sessionName)` (private static) :1833 | prefix + postfix | `__result` |
| LifecyclePatches | `GameSaveManager.SaveAs(string sessionName)` :1460 | prefix | `__result` |
| LifecyclePatches | `Steamworks.SteamAPI.RestartAppIfNecessary(AppId_t)` (Steamworks.NET) | prefix | `__result` |
| LifecyclePatches | `LoginScreenUI.StartNewSessionFromPauseMenu()` and the explicit `TopRightMenuUI.…IFrontEndConsoleHost.StartMode` (found with `AccessTools.FirstMethod` by name suffix) (27172987 pause menu) | prefix: refused on a connected client, with a toast | — |
| LifecyclePatches | `TopRightMenuUI.TryExit()` → bool (27172987, Ctrl+Q saves first) | prefix: a connected client or sandbox quits without saving through private `_desktopQuit.IsPending/Queue()` | `__result` |
| LifecyclePatches | `WatchBriefingUI.Hold()` / `Open()` (27172987) | prefix: no clock hold on a connected client / postfix: `TakeTheWatch()` when `WorldSync.WorldGeneration > 1` or an autotest runs | — |
| LifecyclePatches | `TopRightMenuUI.PauseGameForMenu()` (27172987) | prefix: skipped on a puppet client | — |
| LifecyclePatches | `FrontEndAutosaveService."Update"` (**string**, 27172987) | prefix: skipped on a connected client and in sandbox | — |
| LifecyclePatches | `VfrLocalSortieController.ResumeRestoredOrbit` (27172987) | postfix: `StopAllCoroutines()` on a connected client (stops the `LoiterThenRtb` despawn timer) | `__instance` |
| SupportSelectorPatches | `AwacsTargetSelector."Update"`, `NimrodSigintSelector."Update"` (**strings**, private; 0.3.1) | prefix + finalizer: count the time a selector's click handler runs | — |
| WeatherMirror | `Weather.WeatherEngine.PostColourLineIfDue`, `RaiseRadioCallIfDue`; `TrPopupHost.NotifyTrackCreated` (27172987) | prefix: skipped on a puppet client (the host's lines and calls are forwarded) | — |
| PresentationSync | `GameplayMusicCues.NotifyAllClear()`, `NotifyStrategicThreatImminent()` (27172987) | postfix | — |
| SandboxPatches | `UnityEngine.PlayerPrefs` Set/Get/HasKey/DeleteKey/DeleteAll/Save (explicit `Type[]`) | prefix | `key, value, defaultValue, __result` |
| SandboxPatches | `LocalFileStorage.WriteBytesAtomicSync(string fullPath, byte[] data)` :75 and `WriteTextAtomicSync(string fullPath, string text)` :95 | prefix skip | — (no argument types; a new overload is ambiguous) |
| SandboxPatches | `Steamworks.SteamRemoteStorage.FileWrite`, `FileDelete` | prefix → false | `__result` |
| SandboxPatches | every overload of `GameSaveManager.DeleteSaveWithCloudAuthority`, `TryExportSave`, `TryImportBackupSave` (27172987) | prefix → false | `__result` |
| SandboxPatches | `SaveLoad.SaveBackupService.EnsurePreZeroNineBackup` → `AlreadyDone`; `TryBackupOne`, `TryBackupCurrentBeforeCloud` → `Ok` (27172987) | prefix | `__result` |
| SandboxPatches | `PlayerProfileManager.DeleteProfileAuthoritatively(…, Action<bool> onComplete)` → callback(false); `PlayerProfileStorage.TryWriteLocalProfileFile` → true (27172987: profile writes read the file back) | prefix | `onComplete`, `__result` |
| RadarHitSync | `RadarPrimaryHistory."Update"` (**string**, private) :311 | prefix + finalizer | — |
| RadarHitSync | `TrackManager.NotifyHit(string contactId, Vector3 worldPosition, float sweepPeriodSeconds, int stationId=0, int sweepSequence=0, bool isL11=false)` :1233 | prefix | all six names |
| PresentationSync | `AsmaServiceImpl.StartPostNow(AsmaMessage m)` (private) :463 | prefix + postfix | **`m`** |
| PresentationSync | `VoiceAudioQueue.EvaluateShouldPlay(VoiceAudioRequest request)` (private static) :501 | postfix | `request, __result` |
| PresentationSync | `SfxServiceImpl.PlayAlertNonVoice(AudioClip clip, float baseVolume=1, Func<bool> shouldPlay=null)` (private) :1001 | prefix | `clip, baseVolume` |
| PresentationSync | `UnityEngine.Resources.Load(string, Type)` | postfix | `path, __result` |
| PresentationSync | `SfxServiceImpl.PlayInternal(AudioClip clip, float volume)` and `PlayInternalNormalized(AudioClip clip, AudioCategory category, float baseVolume)` (private, explicit `Type[]`) :985 / :1163 | prefix | `clip, volume` / `clip, category, baseVolume` |
| PresentationSync | `NuclearBlastEffect.Spawn(Vector3 worldPos, float radiusMiles, NuclearDamageBands? damageBands, float bloomMiles, float dissipateMpm)` (explicit `Type[]`) | postfix | all five names |
| PresentationSync | `AlertOverlay.Show(string message, float seconds)` and `(…, Color color)`; `SessionBannerUI.ShowHudNotification` with the same two shapes (explicit `Type[]`) | prefix | `message, seconds, color` |
| PresentationSync | `GameplayMusicCues.NotifyFriendlyShotDown()`, `NotifyEasPlayed(float easClipSeconds)` | postfix | `easClipSeconds` |
| EndGameSync | `ArmageddonGameEndService.ShowEndGameUI(bool victory)` (private) :482 | postfix | `victory` |
| EndGameSync | `ArmageddonEndGameUI.DisplaySantaDefeat()`; private `ContinuePlaying()` (prefix + postfix), `ReturnToMenu()`, `TryAgain()`, `NavigateToTradeTraining()` | postfix / prefix | — |
| ReplicationPatches | `RadioChannelUI.PruneStaleChannels()` (private) | prefix: skipped on clients | — |
| SimulationGate | `TickManager.Register` (see [5.1](#51-simulationgate-puppetsimulationgatecs)) | prefix | `target, callback` |
| SimulationGate | every gated frame method | prefix + finalizer | `__state` only |

**Copied game logic in `ReplicationPatches`.** `HostIdentify` (runs a partner's identification on the host) copies `IdBarUI.OnIdButtonClicked` (`D/IdBarUI.cs:850`): `ForcePendingTag.ClearPendingRequirement`, then `PropagateIdentifierAcrossWave` unless the new identifier is `"Z"` (zombie), then `IdentificationScoringEvaluator.Evaluate`. It does **not** copy the original's `HandleQRARetaskingForReclassification` and `PostReclassificationNotification`. The same flow is in `RadialMenuController`, `FlightPlanTrackPopupUI` and `AsmaControllerQueryService`. Watch the `il-hash` line for `IdBarUI::OnIdButtonClicked`, and `game string "Z"`.

**Other compile-time uses in `ReplicationPatches`:**
- `ClassificationApplyResult.Applied/Success/Message`
- `TrackManager.Instance/GetRendererForContact`
- `TrackRenderer.GetIdentifier/GetTrackSerialId`
- `AsmaService.PostSitrep(..., AsmaMessageSeverity.Advisory)`
- `ForcePendingTag.ClearPendingRequirement`

### 5.3 Scoring guards (`Patches/ReplicationPatches.cs` `ApplyScoringGuards`)

`TriStateScoringService`'s public static void methods whose names start with `On`, `Add` or `Apply` are skipped on clients. The convention is checked at runtime against the game's **real** visibility, not the publicized DLL. Expected log line: **`Scoring guards: 29`**.

The 29 methods (`OnTrainingSortieCredited` is new in 26140834):
- OnTrainingSortieCredited
- AddPs, AddPp, ApplyFailureImpact
- OnCivilianAircraftShotDown_AfterMisIdentification, OnWeaponsHotAuthorised
- OnCorrectIdentification, OnIncorrectIdentification, ApplyDeferredMisidentificationPenalty
- OnIncorrectIdentification_CivilAsEnemy, OnIncorrectIdentification_EnemyAsAirliner
- OnEnemyAircraftShotDown, OnEnemyMissileShotDown, OnEnemyTargetShotDown, OnCivilianAircraftShotDown
- OnCityDestroyed, OnEnemyFeatureDestroyed, OnCityDestroyedByNuke, OnEnemyReachedFeatureUnintercepted
- OnEnemyCityOverflightMinute, OnEnemyRadarOverflightMinute, OnEnemyAirfieldOverflightMinute, OnEnemyStrategicOverflightMinute
- OnEnemyUnnoticedInsideFir, OnSpooferUnidentified, OnZombieIntercepted
- OnCorrectIdentificationProcedure, OnIncorrectIdentificationProcedure, OnMissileFiredInsideFir

Not guarded on purpose: `SetScores`, `Reset*`, `Restore*`, `SetImplementation`. A **new** scoring method with another prefix (for example `Record*`) is not guarded. Look for it in `scoring-guards` and `surface`.

### 5.4 Command routes (`Commands/RouteList.cs`, `MethodRouter.cs`)

**How routes are identified.** **The order of `RouteList` entries is the wire id. Only ever append.** Removing or reordering entries means bumping `Protocol.Version`.

**How methods are looked up.** Names use `nameof`, so a rename is a compile error.
- Entries with no argument types use `AccessTools.Method(type, name)`. A new overload is ambiguous and disables co-op, or silently picks the zero-parameter overload.
- ★ marks entries pinned with an explicit `Type[]`. If one of those methods changes its parameter types, the log shows `Route: T.M not found` and that route does nothing (the slot stays, so the count stays 102).
- A parameter that `ArgCodec` can't encode logs `Route: T.M has unsupported parameter p:T`.
- **An `out` parameter of a value type** (`out bool`, `out int`) makes HarmonyX fail with `Route: could not patch T.M: IL Compile Error`. Reserve the slot and route what the method calls instead (id 93).

**Blocking.** A route blocks (waits one round trip) when the method has a non-void return or a by-ref parameter. Ids 19, 65, 67 and 101 are forced blocking; 46, 95 and 96 are forced non-blocking. Before the host replies to a blocking call it sends (0.3.1): a spawn for every contact the call created, returned or not (it compares the contact list before and after, which is what makes the void `SpawnMilitaryAsset` usable), and, for a call on an entity, that entity's changed fields (`StateReplicator.HostFlushEntity`). So when the game's UI code carries on, the caller's puppet already shows the result. Changing a route's blocking flag changes the protocol: bump `Protocol.Version`.

**Instance targets.** Instance methods find their target by contact id. For UI components that exist once on every PC (`AssetsWindowUI`, `AirfieldClickHandler`, `RadarStation`), they use the **scene GameObject name** with `GameObject.Find`. An object that exists only on the clicking player's PC (a selector created per click) can't be a route target. Renamed scene objects break this silently; the decompile won't show it.

| Id | Method | Parameters | B |
|---|---|---|---|
| 0–1 | `QRAQuickLaunchService.` LaunchForTrack, LaunchForContact: **reserved** (`MethodRouter.Reserve`) since 0.2.2. They only open the QRA launch-options dialog, which must open on the clicking player's screen. | | |
| 2–10 | `QRAQuickLaunchService.` LaunchWithOptions, LaunchForContactAuto, IssueTaskToLaunchGroup, IssueRefuelToLaunchGroup, IssueRtbToLaunchGroup, CascadeSpeedModeToLaunchGroup, CancelPendingLaunch, WireMintedSortieForAirborneCapEngage, TryRestoreRecoveredPairForTasking | (single overloads) | 4,5,8,9,10 |
| 11–12 | `ManualQRACommander.` LaunchInterceptors, LaunchTankerCap | | 11 |
| 13–16 | `QRACommander.` SetAutoQRAEnabled, LaunchTankerCap, MassScrambleAllBases, MassScrambleAllBasesAgainstTarget | | |
| 17–22 | `Bootstrapper.` SpawnInterceptorAtBase, SpawnInterceptorAtBaseUnarmedOk, SpawnMilitaryAsset (forced blocking), TryRelocateStationedInterceptor, TryRelocateStationedInterceptorPair, TryRelocateSupportAsset | | all |
| 23 | `AssetsWindowUI.TryLaunchInterceptorPair` | string, string, string, out QRAInterceptorMover | B |
| 24–25 | `AirfieldClickHandler.` TryLaunchInterceptorPairForEngage, TryLaunchInterceptorPairForIdentify | string, string, out QRAInterceptorMover | B |
| 26–27 | `AwacsTargetSelector.SpawnAwacsForTask`, `NimrodSigintSelector.SpawnNimrodForTask`: **reserved** since 0.3.1. The selector object exists only on the clicking player's PC, so the host could never resolve it. They run locally: they pick the parked aircraft at the base or call the routed `Bootstrapper.SpawnMilitaryAsset` (id 19). See *Map selectors* below. | | |
| 28 | `TankerLaunchSelector.LaunchTanker` | Vector3. **Dead code**: nothing calls `TankerLaunchSelector.StartFromAsset` in 25378621–27172987, so the selector never opens. If a build revives it, it needs its own command (it reads the instance field `source`). | |
| 29 | `CAPPairService.LaunchCAPPair` ★ | string, Vector3, string | B |
| 30 | `CAPPairService.LaunchCAPPair` ★ | string, string, Vector3, string | B |
| 31 | `CAPPairService.TryAssignExistingCapGroup` | QRAInterceptorMover, string, Vector3 | B |
| 32 | `TankerSupportService.EnsureSupportFor` | QRAInterceptorMover | |
| 33 | `AlternateRecoveryService.TryCommand` | MonoBehaviour, string, out string | B |
| 34 | `HerculesSupplyService.TryDispatchCustom` ★ | string, string, int, int, int, out string | B |
| 35 | `HerculesSupplyService.TryDispatchCustom` ★ | string, string, string, int, int, int, out string | B |
| 36 | `HerculesSupplyService.TryRedeploy` | string, string, out string | B |
| 37–38 | `ChinookSupplyService.` TryDispatch (string×3, int×3, out string), TryRedeploy (string, string, out string) | | B |
| 39 | `AwacsSelectionService.SetActiveAwacs` | string | |
| 40–45 | `AirspaceClosureService.` TriggerClosure, ClearClosureFlag, ForceClose, ForceOpen, ReopenAirspace, TryReopenAfterThreatClear | | 45 |
| 46 | `GroundAllAircraftService.GroundAllCivilianAircraft` | — → `GroundingStats` (can't be encoded; forced non-blocking) | |
| 47 | `BloodhoundSamService.EnableNetwork` | — | |
| 48 | `DatalinkL11Manager.SetEnabled` | bool | |
| 49 | `RadarStation.SetRadarPowered` | bool (instance found by GameObject name) | |
| 50–53 | `QRAInterceptorMover.` RetaskTarget(string), AssignIdentTask, AssignEngageTask, AssignEscortTask (string, bool) | | |
| 54 | `QRAInterceptorMover.RequestRefuel` ★ | () | |
| 55 | `QRAInterceptorMover.RequestRefuel` ★ | Transform | |
| 56–58 | `QRAInterceptorMover.` RequestStatusUpdate, SetSpeedMode(SpeedMode), SetMission(MissionType) | | |
| 59 | `QRAInterceptorMover.SetTakeoffSlot` ★ | float | |
| 60 | `QRAInterceptorMover.SetTakeoffSlot` ★ | float, bool | |
| 61–62 | `QRAInterceptorMover.` SetFormationSlot(int, int, float), SetPairAsLeader(QRAInterceptorMover) | | |
| 63–66 | `AwacsMover.` RequestRefuel, SetRadarEnabled(bool), SetLoiterAt(Vector3) (forced blocking since 0.3.1), ReturnToBase(Vector3, string, bool) | | 65 |
| 67–69 | `NimrodSigintMover.` SetLoiterAt (forced blocking since 0.3.1), RequestRefuel, ReturnToBase(Vector3, string, bool) | | 67 |
| 70–71 | `OrbitMover.` SetAsTanker(bool), SetTankerModelType(string) | | |
| 72 | `OrbitMover.ReturnToBase` ★ | Vector3, bool | |
| 73 | `OrbitMover.ReturnToBase` ★ | Vector3, string, bool | |
| 74–80 | `TankerTrackMover.` EnableDelayedTakeoff, SetAirborneAltitude, RetaskToNewTrack (→ bool), SetTrackMetadata, RequestRefuelFromPlayer (→ bool), SetRacetrackWidthNm, SetLaunchBaseName | | 76, 78 |
| 81 | `TankerTrackMover.ReturnToBase` ★ | Vector3, string, bool | |
| 82 | `TankerTrackMover.ReturnToBase` ★ | Vector3, bool | |
| 83 | `AircraftAltitudeManager.SetTargetAltitude` | float | |
| 84 | `TrgSortieService.TryStart` (26140834) | QRAInterceptorMover, QRAInterceptorMover, Vector2, out TrgSortieController, out string | B |
| 85 | `TrgSortieService.TryLaunchFromBase` (26140834) | string, string, Vector2, int, out TrgSortieController, out string | B |
| 86–88 | `AwacsMover`, `NimrodSigintMover`, `TankerTrackMover` `.OrderReturnToBase` (27172987; the new panels call these instead of `ReturnToBase`) | Vector3, string | |
| 89–90 | `AwacsMover`, `NimrodSigintMover` `.TryRequestRefuel` (27172987) | → bool | B |
| 91 | `QRAQuickLaunchService.IssueWarningShotsToLaunchGroup` (27172987, NADOC guns-only warning shots) | | B |
| 92 | `QRAQuickLaunchService.TrySplitFourShip` (27172987) | | B |
| 93 | `QRAQuickLaunchService.TryRejoinSplitFourShipOrMate`: **reserved**. HarmonyX can't compile an `__args` prefix for its `out bool` (`IL Compile Error`), so it runs locally; it only reads replicated pairing state and then calls 94 or 98. | | |
| 94 | `QRAQuickLaunchService.TryRejoinSplitFourShip` (27172987) | | B |
| 95 | `DatalinkL11Manager.SetAllAirborneAwacsLink11` (27172987, L11 ALL AIRCRAFT) | bool → bool (forced non-blocking; callers ignore the result) | |
| 96 | `SurvivalScrambleService.TriggerSurvivalScramble` (27172987; the feature is switched off in 0.9.0) | forced non-blocking | |
| 97 | `Failures.LaunchUnserviceabilityService.EvaluateSingleAircraftDeparture` (27172987, MAINT snag roll for a single launch) | | B |
| 98 | `QRAInterceptorMover.TryRejoinPreviousMate` (27172987) | → bool | B |
| 99–100 | `AwacsMover`, `NimrodSigintMover` `.TryPrepareParkedLaunch` (0.3.1; ground refuel from base fuel before a launch) | out string → bool | B |
| 101 | `AwacsMover.Configure` ★ (0.3.1; "support ops against a track"; forced blocking) | string, string | B |

**Not routed on purpose (27172987):** `LaunchUnserviceabilityService.EvaluateFormationLaunch` (skipped on clients instead, see [5.2](#52-harmony-patches-patchescs)).

**Map selectors (0.3.1).** `AwacsTargetSelector` and `NimrodSigintSelector` are created per click by `StartSelection(mover)` / `StartDeferredSelection(base, type)` (ASSETS, airfield, ACTIVE OPS and track popups) and handle the next map click in their private `Update`. On a client that code runs unchanged; each thing it changes is a blocking route:
1. deferred mode: `SpawnAwacsForTask` / `SpawnNimrodForTask` (local) → `Bootstrapper.SpawnMilitaryAsset` (19), then it looks for the new mover in `AwacsMover.GetAllActive()` / `NimrodSigintMover.GetAllNimrods()`;
2. `TryPrepareParkedLaunch(out error)` (99/100);
3. a click on a track → `AwacsMover.Configure(id, trackId)` (101); a click on the map → `SetLoiterAt` (65/67);
4. the selector then reads `IsParkedAtBase` to see whether the launch was accepted (hence blocking + state flush), draws its orbit marker and posts `AWACS LOITER` / `AWACS TASKED` / `SIGINT TASKED` on its own console.

`Patches/SupportSelectorPatches.cs` marks the time a selector's `Update` runs; an Advisory line posted then is sent to the host (command `SupportTaskingLine`), which posts it with `AsmaService.PostSortie` for everyone except the sender (`PresentationSync.AsmaSkipPeer`; the text filter can't be used because `StartPostNow` rewrites contact names). Watch the `il-hash` of both selectors' `Update` and of `SpawnAwacsForTask`/`SpawnNimrodForTask`: a new state-changing call there needs a route. The orbit marker and the support-launch voice stay local to the clicking player.

The TRG routes are called from `AssetMissionTargetSelector.TryCommitTrg`. The out `TrgSortieController` comes back as its GameObject name and usually resolves to null on the client; the caller only uses the bool.

The nested enums `QRAInterceptorMover.MissionType` and `SpeedMode` are sent as numbers. If the game reorders them, it doesn't matter, because both sides run the same build.

### 5.5 Argument encoding (`Commands/ArgCodec.cs`)

**Types `ArgCodec` can encode:**
- scalars and any enum (sent as its number)
- Unity `Vector2/3/4`, `Quaternion`, `Color`, `Rect`, `Vector2Int`
- `List<string>`, `string[]`, `float[]`, `int[]`

**Game types it handles specially:**

| Game type | How it's sent | How it's resolved on the host |
|---|---|---|
| `IContact` (`.ContactId`) | contact id | `ContactRegistry.TryGetContact` |
| Any game `Component`, `MonoBehaviour`, `GameObject` or `Transform` | IContact id, otherwise the GameObject name | `ContactRegistry`, then a scan of MonoBehaviours, then `GameObject.Find` |
| `TrackRenderer` | `.ContactId` | `TrackManager.GetRendererForContact` |
| `MapFeaturesStorage.Feature` | fields `id, name, type (MapFeatureType as int), worldX, worldY, population, normX, normY` | `MapFeaturesStorage.Load()` by `id` |

A new parameter type on a routed method that isn't in this list logs `Route: ... unsupported parameter`.

### 5.6 Global state (`Replication/GlobalTargets.cs`, `CustomGlobals.cs`)

Global state is synced field by field (`StateReplicator` + `FieldCodec`). The `field-schemas` section shows exactly what is sent and what is dropped.

**FieldCodec rules:**
- **Fields considered:** every declared instance field, walking from the type's base class down to the type itself (static targets use only the type's own fields). Each class level is sorted by field name.
- **Skipped:**
  - `const` fields
  - static readonly fields, except `List`/`Dictionary`/`HashSet`
  - compiler-generated fields, except auto-property backing fields
  - delegates
  - names containing `cache Cache debug Debug scratch Scratch lastLog nextLog _tmp`, unless the type has an allowlist
  - unsupported types
- **Supported types:**
  - scalars, enums and the Unity structs
  - `Transform`/`GameObject`/game IContact MonoBehaviour, sent as a contact id
  - `T[]` and `List<T>` of a scalar
  - `Dictionary<string, scalar>`
  - `HashSet<string>`
- **Unsupported types are dropped with no log.**

**Targets (`GlobalTargets.Build`):**

| Key | Type | Instance / static |
|---|---|---|
| `Scoring` | `TriStateScoringServiceImpl`, via `TriStateScoringService._impl`. The mod assumes `_impl` is that concrete class. | instance |
| `AirfieldFuelManager` | | instance (`FindAnyObjectByType`) |
| `AirfieldWeaponsManager` | | instance + `.static` |
| `CasualtyService` | | instance |
| `EnemyCampaignDirector` | | instance |
| `CriticalRaidOrchestrator` | | instance + `.static` |
| `BloodhoundSamService` | | instance |
| `EnemyIntelligenceService` | | instance |
| `MapFeaturesRenderer` | | instance |
| `TrackManager` | | instance |
| `CampaignVictoryTracker` | | static |
| `DestroyedAirfieldService` | | static |
| `AssetInventory` | | static |
| `AirspaceClosureService` | | static |
| `QRACommander` | | static |
| `SessionStatisticsService` | | static |
| `RadarStation` | | static |
| `TrgProficiencyStore` | completed TRG engagements (auto-property backing field) | static |
| `Radar:<stationName>` | each entry of the private `RadarStation.registry`, keyed by `stationName` (names must be unique) | instance |

**Allowlists** (only these fields are sent for these types; each name is a string):

| Type | Fields |
|---|---|
| `RadarStation` | `radarPowered`, `cycleState`, `sweepSuppressed`, `lockedStationIds`, `fylingdalesUnlocked` |
| `MapFeaturesRenderer` | `destroyedFeatureIds` |
| `TrackManager` | `contactIdToSerial`, `nextSerialId`, `ewRevealedAircraftTypes`, `visuallyIdentifiedAircraftTypes`, `enemyInsideFirPenaltyApplied`, `raidWarnedThroughLadder`, `pendingUnknownByEw`, `pendingHostileByEw`, `pendingHostileByWeaponIntel`, `nextQraSuffixOctal` |

**CustomGlobals.** Sent as JSON through `JsonUtility` whenever they change. Entries marked *re-applied* are also written again on the client every 2 s from the last value received, because local game code writes them too:
- `VirtualDeltas` uses `Bootstrapper.ExportVirtualDeltas()`, `ClearVirtualDeltas()` and `ImportVirtualDeltas(list)`. `Bootstrapper.VirtualDeltaEntry` must stay `[Serializable]` with public fields `baseName, assetType, delta`.
- `ChaffClouds` (26140834) copies the host's active slots of `ChaffCloudRegistry`: the private static `s_clouds` (`Cloud[64]`, fields `active`, `painted`, `origin`, `bornGameSeconds`) and the private `Retire(int)`. The client writes `s_clouds` directly instead of calling `Release(Vector3, Vector3, float)`, and leaves `painted` false. Clouds are released only by gated code (`callers` lists `ChaffCloudRegistry::Release <-`) (`QRADefensiveService`, `EnemyChaffService` via `AirToAirMissileMover`), but every radar paints them in `RadarPrimaryHistory.PaintChaffClouds`. Their drift uses `WindService`, which is fixed at 240° (nothing calls its setters), and the shared timeline.
- `PendingQra` (0.2.2, re-applied, `PanelMirrors`) copies the private statics of `QRAQuickLaunchService` in place: `s_pendingOrProcessingTargets`, `s_targetsLaunched`, `s_cancelledTargets`, `s_pendingSorties` (`HashSet<string>`), `s_desiredLaunchCountByTarget`, `s_pendingSortieByTarget`, `s_launchSortieByInterceptorContact` (`Dictionary<string,…>`), and `s_pendingLaunchInfoByTarget` (struct `PendingLaunchInfo { launchAt, usesTimeline }`, rebuilt field by field, so a new game field would be zero on clients). An unscaled ETA (`launchAt` on `Time.unscaledTime`) is sent as the seconds remaining. Readers: `ActiveOperationsPanel` ("QRA Pending … T-m:ss"), `RadioChannelUI`, `IsLaunchPendingOrCommittedForTarget`.
- `HerculesFlights` / `ChinookFlights` (0.2.2) send `ExportSaveState()` and replace the client's `Instance._activeFlights` contents. The records (`HerculesSupplyService.SupplyFlightState`, `ChinookSupplyService.ChinookFlightState`) go through `JsonUtility`, so they must stay `[Serializable]` with public fields (`mirror-schemas`). They don't use `ImportSaveState`: that also purges flight contacts and calls `Bootstrapper.RegisterDynamicHolding` each time. Readers: `GetActiveFlights`, `GetFlightStatusForUi`, `TryGetOriginBaseForContactId`.
- `RadioChannels` (0.2.2, re-applied) mirrors `RadioChannelUI.instance`: `channels` (`RadioChannel` fields `channelNumber, sortieKey, displayLabel, leadCallsign, wingmanCallsign, leadContactId, wingContactId`, and since 27172987 `role`; a new channel gets `CaptureAsmaHistoryBaseline()`; `enabled` and `registeredAtUnscaled` are set locally), `channelBySortie`, `channelByContact`. Each player keeps their own `activeChannel` (`enabled` marks it); it may be one of the local `deskChannels` or `atcCards`, which the mirror must leave selected (0.3.2). It uses private `EnsureExists`, `RemoveChannel`, `ActivateChannel`, `s_panelVisible` and (27172987) `useGUILayout`, which must be true whenever `s_panelVisible` is. This carries the TRG channel labels ("TRG <area>") and pending-sortie channels.
  - 27172987: ACTIVE COMMS also shows `deskChannels` (built locally by `EnsureDeskChannels` from `OpsRoomDeskRouting`), the three `atcCards` (needs `AtcAmbienceHost.ReceiverAvailable`) and support-crew channels (`SupportChannelRegistrar`, from tanker/AWACS/Nimrod/logistics contacts). Every `[DIGEST]` and `[STATS]` line ends with a `comms:` summary of these counts.
  - 27172987: when the contact membership of the channels changes, the client bumps `MembershipVersion` and sets `_displayContactsDirty` so the panel rebuilds its list.
- `PendingQra` also carries `s_splitLaunchSorties` (27172987, split four-ships).
- `Weather` (27172987, `Replication/WeatherMirror.cs`) sends `Weather.WeatherEngine.CaptureSaveStateJson()` (the same JSON as `SaveBlob.weatherJson`). `WeatherEngine` is deterministic from `SaveDto` `seed, month, surprises, enabled, authoredBlockJson` and the clock, but every process starts with a random seed. When that configuration changes the client calls `RestoreSaveStateJson`; otherwise it copies `letters, runways, radio` into `pendingLetters/pendingRunways/pendingRadio` and calls `ApplyPendingRunways/ApplyPendingRadio/ApplyPendingLetters`. A world join resets the comparison. `mirror-schemas` must keep `SaveDto` `[Serializable]` with public fields.
- `RadarWeather` (27172987, re-applied) copies the static `RadarWeatherSettings.PropagationEnabled` and `HorizonEnabled` (per-profile settings that decide whether a ground hit happens) without saving them into the client's profile.

### 5.7 Entity spawns (`Replication/SpawnCatalog.cs`, `EntityReplicator.cs`)

**Capture (host).** `GameSaveManager.BuildSnapshot()` (private) gives the host's snapshot, read from these `SaveBlob` fields. The `Kind` byte is a wire contract: only append new values.

| Kind | Byte | SaveBlob field | Record type | Id field |
|---|---|---|---|---|
| Civil | 1 | `civilianAircraft` | `GameSaveManager.CivilianAircraftState` | `contactId` |
| Vfr | 2 | `vfrAircraft` | `GameSaveManager.VFRAircraftState` | `contactId` |
| Enemy | 3 | `activeEnemies` | `EnemyAircraftController.SavedState` (struct) | `contactId` |
| Interceptor | 4 | `activeInterceptors` | `GameSaveManager.ActiveInterceptorState` | `id` |
| Missile | 5 | `inFlightMissiles` | `GameSaveManager.InFlightMissileState` | `missileId` |
| CapAnchor | 6 | `capAnchors` | `GameSaveManager.CAPAnchorState` | `contactId` |
| Stationed | 7 | `stationedMilitary` | `GameSaveManager.MilitaryStationedAsset` | `id` |
| Awacs | 8 | `parkedAssets` (`ParkedAssetEntry`) with `baseName == "__AWACS_STATE__"` | `AwacsMover.SavedState` (JSON in `assetTypeName`) | `.id` |
| Nimrod | 9 | `parkedAssets`, `"__SIGINT_STATE__"` | `NimrodSigintMover.SavedState` | `.contactId` |
| Orbit | 10 | `parkedAssets`, `"__ORBIT_STATE__"` | `OrbitMover.SavedState` | `.id` |
| Tanker | 11 | `parkedAssets`, `"__TANKER_TRACK_STATE__"` | `TankerTrackMover.SavedState` | `.id` |
| Clone | 20 | (structural copy fallback) | | |

The four marker strings must match the game's `GameSaveManager.IsEmbeddedParkedAssetStateMarker`. The mod does **not** check `ParkedAssetEntry.stateSchemaVersion`.

**Restore (client).** For Civil, Vfr, Enemy and Interceptor, the mod calls the game's private statics with a one-element list:
- `RestoreCivilianAircraft`, `RestoreVFRAircraft`, `RestoreActiveEnemies`, `RestoreActiveInterceptors`
- Assumption: they replace only the matching id. If an update makes them clear every entity of that kind, every spawn would wipe the others. Check the `il-hash` lines.

**Copies of game code in the mod** (re-read the game method when its `il-hash` changes):

| Mod code | Copies | Members it uses |
|---|---|---|
| Missile | in-flight branch of `GameSaveManager.LoadFromPath` | `AirToAirMissileMover.Configure` (named arguments; 27172987 added `isSaveReplay`, which the mod passes as `true` like the game's load) and `RestoreTerminationState`; `AirToGroundMissileMover.Configure` (6), `SetTargetContact`, `SetShooter`, `SetNuclearDamageBands`, `RestoreTuning`; `TridentMissileMover.Configure`, `RestoreInFlight`; type strings `"AAM"`, `"AGM"`, `"Trident"`; `Enum.TryParse` of `aamSubtype` |
| Stationed | one iteration of `GameSaveManager.RestoreStationedMilitary` | `ManifestTag.Configure`, `QRAInterceptorMover.SetAircraftTypeName`, `ConfigureWithId`, `SetWeaponsAndFuel` (both overloads); aircraft name → asset type map `F3`, `GR1`, `Jaguar→JAG`, `Harrier→HAR`, `Hawk→HAWK`, `Lightning→LIGHTNINGF6`, `Phantom→PHANTOMFGR2`, else `INT` |
| Awacs / Nimrod / Orbit / Tanker | `GameSaveManager.RestoreParkedAssets` | `new GameObject(id)`, then `ManifestTag.Configure`, then `<Mover>.ImportState(SavedState)`; `NimrodSigintMover.BuildCallsign`, `FixedCallsignTag.SetCallsign`, `OrbitMover.SetSymbolVisible`, `GameSaveManager.ResolveNearestAirfieldName` |
| CapAnchor | one iteration of `GameSaveManager.RestoreCAPAnchors` | `CapNumberRegistry.ClaimFromSave(contactId, capNumber)` (26140834: keeps the host's "CAP n" label), then `GameSaveManager.EnsureCapAnchorExists(string, Vector3)` |

**Clone path.**
- The host sends each component's `AssemblyQualifiedName`. The client resolves it with `Type.GetType` and sets the id through a field named **`"contactId"`** or, failing that, the backing field **`<ContactId>k__BackingField`** of a `ContactId` auto-property (both strings, found by reflection).
- Unknown types log `Clone <id>: unknown component`.
- `RadarCircleMover` keeps its id in a `ContactId` auto-property (default `"ContactA"`) and re-registers in `Configure`. Before 0.2.2 clones of it kept `ContactA`. It still logs `as a structural copy`, because no save record describes it.
- **Registry ids (0.2.2).** The game's `ContactRegistry` (rewritten in 26140834) maps a contact by the id it had when it last called `Register` (private `_idByContact`). On a client, ids that arrive by field sync never re-register, so `TryGetContact(id)` fails and position updates are dropped. `EntityReplicator.RepairRegistryIds` re-registers such contacts once a second (counted as `idfix=` in `[DIGEST]` lines). It uses the private `_contactsList` and `_idByContact`.
- **VFR flights.** 0.2.2 forced `isInOrbit` on airborne VFR records because `TakeoffTurnMover` wasn't an `IContact`. In 27172987 `TakeoffTurnMover` **is** an `IContact` and departures register as contacts, so the workaround is gone: the `Vfr` spawn passes the host's record unchanged to `RestoreVFRAircraft`. Its orbit branch calls `VfrLocalSortieController.ResumeRestoredOrbit`, which starts the `LoiterThenRtb` despawn coroutine; clients stop it ([5.2](#52-harmony-patches-patchescs)).
- **IFR departures (27172987).** During a takeoff the host's contact is the `TakeoffTurnMover` (it takes a *contact lease* in `Configure` → private `AcquireContactLease`, field `_contactLease`) and the aircraft's `WaypointPathMover` is disabled. Component sync disables the client's `WaypointPathMover`, which unregisters it, and adds a `TakeoffTurnMover` whose `Configure` never runs. `EntityReplicator.RepairTakeoffLeases` takes the lease on the client (counted in `idfix=`). Without it every departing IFR flight was missing on clients (0% digest matches). The `[DIGEST]` line now explains each missing id once (`missing <id>: <components>`).

**ContactRegistry API** (compile-time; used by `EntityReplicator`, `StateReplicator`, `ArgCodec`, `WorldDigest`): `GetAllContacts()` :202, `GetContactsListSnapshot()` :208, `TryGetContact(string, out IContact)` :218, `Register(IContact)` :46, `Unregister(IContact)` :151, private `_contactsList` :24 and `_idByContact` :28 (`RepairRegistryIds` and the digest's diagnostics), `IContact.ContactId`. `RepairRegistryIds` assumes `RadarCircleMover.Configure` re-registers after changing the id (`D/RadarCircleMover.cs:142`).

**Strings copied from the game's restore code** (checked by `game string` lines): `"STATIONED"` (Stationed mission), `"AWACS"`, `"Nimrod"`, `"PARKED_ASSET"` (ManifestTag asset types), `"TRISTAR_K1"` with `Replace("_", " ")` (parked tanker model), `"HMS Unknown"` and `"SUB_UNKNOWN"` (Trident launcher), `"AAM"`/`"AGM"`/`"Trident"`. `SpawnCatalog` also uses `EnemyMarker`, `ManifestTag`, `NimrodEwEmitter` and `FixedCallsignTag` through `AddComponent<T>`.

**EntityReplicator:**
- `IsLocalAuthority` compares `GetType().Name` with the strings **`"SatelliteContact"`**, **`"SatelliteMover"`** and **`"RedArrowsJet"`** (26140834). If one is renamed, those contacts are both replicated and simulated locally.
- Red Arrows: `RedArrowsDisplayService` runs on every peer. It is deterministic from the shared timeline, except that a Critical tension tier recalls the team, and the client reads that tier from the replicated scores. A world join restores the team through the game's own `RedArrowsDisplayService.RestoreTeamAfterLoad`. Jet ids come from `RedArrowsCatalog.BuildContactId(number, idStamp)`, so both sides use the same ids and `TrackSync` can align track labels.
- Positions assume a 2D map in the XY plane, rotated around Z only.
- Contacts are found with `GameObject.Find(contactId)`, so a GameObject's name must equal its contact id.

### 5.8 World join (`Bootstrap/WorldSync.cs`)

**Game APIs used:**

| Area | Members |
|---|---|
| `PlayerSession` | `IsLoggedIn()`, `SecondsSinceLogin()`, `GetAor()`, `GetTheatre()`; `Login(Role.AirDefender, aor, theatre, startupSoundCompleted:, isLoadedGame:)` (the 5-parameter overload); enum `Theatre {UK, Falklands}` |
| `GameSaveManager` | `HasLoadedRecently()`, `BuildSnapshot()`, private `LoadFromPath(path, "Co-op session")`, `GetLastLoadedTheatre()`, `GetLastLoadedAor()` |
| `AorManager` | `Aor {None, North, South}`, parsed **by name** |
| Other | `TrainingSessionState.IsTraining`, `SfxService.SetMenuOnlyAudioMode(enabled:)`, `LoginScreenUI.instance` (private static), `Bootstrapper.ApplyTheatre`, `FirRegionUtility.InvalidateCache`, `GameResetService.ResetToMainMenu`, `PlayerProfileManager.SelectedProfile` |

**Save format:**
- The world is sent as `JsonUtility.ToJson(SaveBlob)`, gzipped, then written to `BepInEx\coop_tmp\coop_world_<pid>.json` on the client and loaded from there.
- The mod has no save-version check of its own. `LoadFromPath` → `UpgradeNamedSaveIfNeeded` accepts schema 0–3 and **throws above 3**.
- `LoadFromPath` calls `SteamCloudSaveManager.TryEnsureLocalUpToDate(path)` on the temporary path.
- Watch the `save` section for the two constants, and `il-hash` for `LoadFromPath`.

### 5.9 Tracks, radar, time and presentation

| Mod file | Game members |
|---|---|
| `TrackSync.cs` | `TrackManager.Instance`, `contactToTrack` (internal `Dictionary<string, ActiveTrack>`), `contactIdToSerial`, `nextSerialId`; `TrackManager.ActiveTrack.renderer/serialId/roleCode`; private `TrackRenderer` fields `identifier`, `color`, `callsign`, `spokenCallsign`; setters `SetIdentifierAndColor`, `SetTrackId`, `SetRole`, `SetCallsign`, `SetSpokenCallsign` |
| `RadarHitSync.cs` | A ground hit is "`NotifyHit` called **synchronously inside `RadarPrimaryHistory.Update`**". Other callers (missiles, AWACS/L11, datalink, ballistic, Fr24, MIRV, jamming, Santa, Trident; see `callers`) are forwarded by the host. If ground sweeps move to another method or a coroutine, clients would drop their own sweep hits. |
| `TimeSync.cs` | `GameTimeline.IsAvailable/GetTimelineSeconds/GetStartDateUtc/SetState`; private `TimeControlsUI.SetTimeScale`. Assumes `Time.fixedDeltaTime = 0.02 * scale` (a base step of 0.02 s). |
| `PresentationSync.cs` | `AsmaMessage` fields `messageId, simUtc, source, header, body, category, severity, requiresAcknowledge, teletype, options, devOnly` (category and severity sent as bytes); `AsmaMessageCategory.Coaching` is excluded; `AsmaOption.label/hotkey/isDefault/onSelected`; `AsmaService.Post`; `AsmaService._impl as AsmaServiceImpl` and its private `messages`, with a button chosen **by index**; private nested `VoiceAudioQueue.VoiceAudioRequest.clip/volume/isNormalized`; `VoiceAudioQueue.QueueGlobalVoiceClip`; `SfxServiceImpl`. Only clips loaded with `Resources.Load(string, Type)` can be forwarded. Since 0.2.2 also: one-shot sounds through private `SfxServiceImpl.PlayInternal`/`PlayInternalNormalized` (clip path from `Resources.Load`, `AudioCategory` as a number), `AlertOverlay.Show`, `SessionBannerUI.ShowHudNotification`, `NuclearBlastEffect.Spawn` (the client calls it again, so the game's own side effects run there too: its sounds, the `GlobalFlickerService` flicker and `AirwayFollowerMover.SetNuclearKeepOut`), `GameplayMusicCues.NotifyFriendlyShotDown`/`NotifyEasPlayed`. The mod assumes every simulation sound passes through these choke points; the `callers` section lists types that play `AudioSource` directly instead. Sounds and banners are forwarded only when produced inside `SimulationGate.HostSimDepth` (to everyone) or while running a client's command (`CommandRouter.ExecutingRemote`, to that client). **27172987:** only messages that end up in the host's `impl.messages` are forwarded (suppressed or rejected posts are not). Each option also carries a *local action*: `"divert:<id>"` opens `AssetAllocationPanel.ShowAlternateRtbChooser(lead)` on the clicking client instead of routing a button index. INTREP proposals (`AsmaMessage.intrepProposal`, `IntrepProposal` fields `WatchId, ReportId, RevisionId, PreviousRevisionId, TemplateId, Facts, AsAt, Retracted`) are rebuilt on the client when its journal's `WatchId` matches; otherwise the message is reposted without one. Music cues `NotifyAllClear`/`NotifyStrategicThreatImminent` are forwarded. On a victory `EndGameSync` calls `GameplayMusicCues.ResetForLoad()` first. |
| `EndGameSync.cs` (0.2.2) | `Show` copies the end of `ArmageddonGameEndService.TriggerVictory()` (:455) and `EndGameWithDefeat()` (:438): it sets the three flags, then calls `CacheDestroyedFeatures()` and `ShowEndGameUI(bool)`. The game's `Time.timeScale = 0` and `SetScores` there are left to TimeSync and field sync. All three methods are in `il-hash`. Private `ArmageddonGameEndService.instance` and its fields `gameEnded`, `victoryAchieved`, `armageddonTriggered`, methods `CacheDestroyedFeatures()`, `ShowEndGameUI(bool)`; `ArmageddonEndGameUI.isVisible`, `currentState`, enum `EndState { None, Defeat, Victory, SantaDefeat }`, `Hide()`, `ContinuePlaying()`, static `DisplaySantaDefeat()`; `ArmageddonGameEndService.EnterEndlessMode()`; `SfxService.ResumeAllAudio/StopSoundtrack`. Message `MsgType.EndGame` (53) and command `EndContinue`. |
| `UI/PartnerOverlay.cs` | `HookManager.GetAll()`, `TrackManager.GetTrackTransform`, `SfxService.PlaySelectTick/PlayMessageBeep`, `Camera.main` with the map on z = 0 |
| `Diagnostics/WorldDigest.cs` | Compares: timeline seconds and timescale; contact positions (excluding satellites, tolerance 3 units); `TrackManager.ForEachActiveTrack`, `GetSerialForContact`, `GetIdentifierForContact`; tension, performance and public scores; remaining **F3** count per base (private `Bootstrapper.EnsureManifestEntriesCache`, `s_manifestEntriesByBase`, `GetRemainingCountForBaseAndType`). Its once-per-contact `far:` diagnostic reads `ContactRegistry._contactsList`/`_idByContact`. It does **not** compare fuel, weapons, casualties, campaign state or track role/callsign. |
| `Diagnostics/AutoTest.cs` | Private `LoginScreenUI` members `instance`, `selectedRole`, `selectedAor`, `DoLogin`, `StartNewGame`, `startupSoundCompleted`; `PlayerProfileManager.Profiles/SelectProfile`; `SfxService.StopStartupSound`; `Bootstrapper.SpawnInterceptorAtBase`, `EnsureManifestEntriesCache`, `s_manifestEntriesByBase`, `GetRemainingCountForBaseAndType`; `QRAInterceptorMover.AssignIdentTask`; `TrackManager.contactToTrack`; `TimeControlsUI.SetTimeScale`; identifier strings `"P"`, `"A"`, `"U"`, `"F"`, contact prefix `"IFR"`, asset `"F3"`. Since 27172987 every script runs `TakeWatchStep()` (`WatchBriefingUI.TakeTheWatch`) after each login and each host-world wait, because the Watch Briefing holds `Time.timeScale` at 0 after every login or load. |
| `Diagnostics/AutoTest.Support.cs` (0.3.1: `host-support`, `client-support`) | Opens the game's selectors (`AwacsTargetSelector.StartDeferredSelection/StartSelection/IsActiveNow/CancelSelection`, private `instance`, `IsPointerOverBlockingUi`, `FindNearestTrackAtMouse`; the Nimrod equivalents) and fakes the map click with test-only postfixes on `MouseInputService.GetButtonDown`, `Position` and `PositionV3` (`AirDefender.Utils.dll`). Reads `AwacsMover.phase`, `hasExplicitLoiter`, `enemyContactId`, `lastOrderType`; `NimrodSigintMover.phase`, `IsParkedAtBase`; `Bootstrapper.ManifestEntry.assetName` (types containing `awacs`/`sentry`/`nimrod`); ASMA headers `AWACS LOITER`, `AWACS TASKED`, `SIGINT TASKED`. |
| `Diagnostics/AutoTest.Events.cs` (0.2.2: `host-events`, `client-events`, `solo-qra`) | `QRAQuickLaunchService` `s_pendingOrProcessingTargets`, `s_targetsLaunched`, `s_pendingLaunchInfoByTarget`, `TryGetPendingLaunchEta`, private `SetPendingLaunchEta`, `IsLaunchPendingOrCommittedForTarget`, `LaunchForContact`, `LaunchForContactAuto`; `QRALaunchOptionsUI.IsVisible/Hide`; `GameTimeline.GetTimelineSecondsFloat`; `NuclearBlastEffect.Spawn`; `FriendlyLossFeedback.OnFriendlyShotDown(string, string)`; `SfxService.PlayConventionalExplosion`; `ArmageddonGameEndService.TriggerVictory`; `ArmageddonEndGameUI.isVisible/currentState/ContinuePlaying`; `HerculesSupplyService.TryDispatchCustom/GetActiveFlights/GetFlightStatusForUi`; `TrackManager.GetTrackTransform`; `AdTrainingAreaCatalog.Areas`, `AdTrainingArea.DeepestPoint/Label`; `TrgSortieService.TryLaunchFromBase`; the TRG radio channel found by its label prefix `"TRG "` (game: `"TRG " + AreaLabel` in `TrgSortieService`). |

### 5.10 Session and Steam (`Session/*.cs`, `Net/SteamTransport.cs`)

**Handshake.**
- `GameFingerprint` is `typeof(GameSaveManager).Assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 12)`.
- **Only `AirDefender.dll`'s code is fingerprinted.** An update that only changes assets or data keeps the same fingerprint (`check-game-update` warns about this).
- The Hello message is `Protocol.Version`, `Plugin.Version`, the fingerprint and the player name. The lobby stores `adcoop=1` and `adcoop_ver`.

**Game classes:** `SteamManager.Initialized` (the getter creates the SteamManager; its `Awake` calls `RestartAppIfNecessary(3985030)`), `PlayerProfileManager.SelectedProfile.callsign`.

**Steamworks.NET calls:**
- `SteamNetworkingMessages`: Send, Receive (`SteamNetworkingMessage_t` read with `Marshal.PtrToStructure` + `Release`), Accept, Close.
- `SteamNetworkingUtils.InitRelayNetworkAccess` and `SetConfigValue`.
- `SteamMatchmaking`: CreateLobby, SetLobbyData, SetLobbyJoinable, GetLobbyData, GetLobbyOwner, GetNumLobbyMembers, GetLobbyMemberByIndex, InviteUserToLobby, JoinLobby, LeaveLobby.
- `SteamFriends`: persona, rich presence, overlay invite dialog, friend list.
- `SteamUtils.GetAppID`, `SteamUser.GetSteamID`.
- Callbacks: `GameLobbyJoinRequested_t`, `LobbyEnter_t`, `LobbyChatUpdate_t`, `LobbyCreated_t`, `SteamNetworkingMessagesSessionRequest_t`, `SteamNetworkingMessagesSessionFailed_t`.

**If Steamworks.NET changes, a rebuild is required.** Without one, expect `MissingMethodException`/`TypeLoadException`, or memory corruption in `Poll`, because the transport reads the message struct by memory layout.

The app id `3985030` is hard-coded in `install.ps1` (`steam_appid.txt`), `package/Install-AirDefenderCoop.ps1` and the README.

---

## 6. Environment

| Risk | Severity | Check |
|---|---|---|
| Game switches to IL2CPP (`GameAssembly.dll`, `il2cpp_data`, no `MonoBleedingEdge`) | **Blocker.** BepInEx 5 can't load at all. | `check-game-update` reports BLOCKER |
| Unity version change (now 6000.4.0f1) | High. BepInEx 5 has needed fixes for specific Unity versions before (the Unity 6 log writer, 2022.3.62f3). | Unity row in the report; `LogOutput.log` must show `Chainloader started` and the `Air Defender Co-op ... on Unity ...` line |
| Steamworks.NET / `steam_api64` change | High (see [5.10](#510-session-and-steam-sessioncs-netsteamtransportcs)) | Steamworks row and `manifest-diff.txt` |
| `Unity.InputSystem` / IMGUI change | Medium. The F9 panel hotkey and the overlay use `Keyboard.current` and `OnGUI`. | compile check |
| New save, cloud or prefs write paths | Low. 27172987 added the save backup service, DOWNLOAD/RESTORE/IMPORT, account deletion and read-back profile writes; all are covered ([5.2](#52-harmony-patches-patchescs) SandboxPatches rows). They only matter for `--coop-sandbox` local tests, but those could then overwrite real profiles. Gaps today: direct `File.Delete`/`File.Copy` in `GameSaveManager`, `PlayerProfileManager`, `LeaderboardService`, `MapFeaturesStorage`, `PanelLayoutStorage`, `SubmarineLaunchController`; async `LocalFileStorage` writes; `SteamCloudSaveManager.SetCloudEnabledForApp`. | `callers` section |
| Renamed exe, data folder or process | Low | Scripts assume `Air Defender.exe`, `Air Defender_Data\Managed`, process name `Air Defender`, and Steam installdir `Air Defender` |
| Tooling | Low | Publicizer and RefDump need BepInEx's `Mono.Cecil.dll` (0.10.4) and the .NET 10 SDK; decompiling needs `ilspycmd` (11.1, `dotnet tool install -g ilspycmd`); packaging needs `.deps/BepInEx_win_x64_5.4.23.5.zip` |

---

## 7. Log markers and expected counts

`pwsh scripts/check-game-update.ps1 -Logs` does all of this. Use the table below when reading logs by hand.

**Logs:**
- `BepInEx\LogOutput.log`: everything, including HarmonyX warnings.
- `BepInEx\coop-<pid>.log`: the mod only, one file per process, with `[DIGEST]` and `[AUTOTEST]` lines.

**Expected startup lines:**
```
Air Defender Co-op <ver> on Unity <unity>, game <fingerprint>
SimulationGate: 72 frame methods gated, 9 tick owners     <- new expected value = refdump "SimulationGate TOTAL"
Scoring guards: 29                                        <- refdump "TOTAL guarded"
Command routes: 102                                       <- number of MethodRouter.Add + Reserve lines; stays 102 even when routes fail
```

There are **141 normal** HarmonyX warnings (71 gated types × 3 frame method names − 72 that exist) of the form `AccessTools.DeclaredMethod: Could not find method for type AirDefender.X and name LateUpdate|FixedUpdate`. They come from SimulationGate trying every frame method on every type.

**Failure markers:**

| Marker | Meaning |
|---|---|
| `Patching failed - co-op disabled` | A missing or ambiguous Harmony target. Co-op is off. |
| `SimulationGate: type X not found` / `tick type X not found` | A renamed simulation type; clients desync. |
| `Route: T.M not found` / `has unsupported parameter` / `could not patch` | A player action doesn't reach the host. |
| `Ambiguous match`, `Undefined target method`, `Null method for airdefender.coop` | Harmony target problems. |
| `AccessTools.Method: Could not find` | A lookup by name failed. |
| `Spawned X (T) as a structural copy` | No save-format record for that entity. Normal for RadarCircleMover and the heli shuttles; new types showing up here means SpawnCatalog needs a new kind. |
| `Clone X: unknown component` / `cannot add` / `could not add T from host` | Component sync problems. |
| `World load failed`, `Could not snapshot the world`, `the game refused to load the host's world`, `Unsupported named-save schema version` | World join is broken. |
| `game version mismatch` | Peers are on different builds. |
| `[AUTOTEST] FAIL`, `Partner call ... threw`, `Host could not run` | A scripted step or routed command failed. |
| `[DIGEST] DIFF` | Client world differs from the host's. About 80–87% of digests matched on v0.2.0; brand-new aircraft and tracks between sweeps account for the rest. |

---

## 8. Issues found while building this inventory

These already exist on build 25378621. They are not caused by an update; they're listed here so they aren't mistaken for update regressions.

1. **`RadarStation.lockedStationIds` is never synced.** It's allowlisted, but it is `static readonly HashSet<int>`, and FieldCodec only supports `HashSet<string>`.
2. **Other dropped state:**
   - `AssetInventory.startingByType` and `remainingByType` (`Dictionary<AircraftType,int>`)
   - `CriticalRaidOrchestrator._assignedCityTargets` (`HashSet<Vector3>`)
   - `EnemyCampaignDirector.lastPhase` (a nullable enum)
   - `SessionStatisticsService.s_cityStrikes` (`List<CityStrikeRecord>`); its three `SessionStart*` auto-properties are sent
3. **Case-insensitive collections lose their comparer on clients.** FieldCodec rebuilds collections with the ordinal/default comparer. Affected: `TrackManager.enemyInsideFirPenaltyApplied` and `raidWarnedThroughLadder`, `DestroyedAirfieldService.destroyedBasesNormalized`, `BloodhoundSamService._sitePowerOverrides` and `_contactLocks`.
4. **SpawnCatalog has already drifted from the game's restore code:**

   | Area | Missing compared to the game |
   |---|---|
   | Stationed | the `MapFeaturesStorage` position fallback; the `{type}_{base}_{j}` default name |
   | AWACS | `TrackRenderer.SetCallsign`, and the game adds `ManifestTag` after the mover |
   | Nimrod | the callsign source, and component order |
   | Parked tanker | `TankerAsset` configure |
   | Airborne tanker | `EnsureEwTrackImmediate` + `SetRole("T")`/`SetClassification("K")`/`SetCallsign` |
   | TankerTrack | the empty-`modelId` follow-up |
5. **Interceptor pairing.** `RestoreActiveInterceptors` resolves `pairedMateId` only within the list it is given. Sending one record at a time loses pairing between mates that spawn in separate records.

---

## 9. Update history

### 27172987 → 27196948 (v0.9.0 hotfix; mod 0.3.2, `Protocol.Version` 6)

The check said **REBUILD ONLY**: 0 compile errors, no alerts, no `il-hash` change, only `AirDefender.dll` and a few asset files changed (a 0.4 MB download). 19 decompiled files differed. What changed in the game, all of it read in the diff:

| Changed in the game | Co-op handling |
|---|---|
| Spare fighter replaces a singleton that goes U/S on start (`LaunchUnserviceabilityService.ShouldAttemptSingletonSpareReplacement`, +60 s start-up; in `QRAQuickLaunchService.ExecuteDeferredLaunch` and `CAPPairService.CollectStationedPool`, which gained an overload with `out bool singletonSpareReplaced`) | Nothing: both run inside launches the host already executes. `CollectStationedPool` is not a route. |
| MAINT snag banners and warning sound (`PostSingleStartSnagAlert`, `PostFormationStartSnagAlert`) | Forwarded by the existing banner/sound choke points |
| Master Controller desk (`DESK\|MC1`) is selectable; `RadioChannelUI.ActivateChannel` calls `SortieVoiceTimelineService.NotifyMasterControllerChannelActivated`; voice gating through `IsAudioChannelActive` | Local presentation. It exposed a mod bug (below). |
| Redeploy confirmation banner, fuel "current / max (%)", auto-open FLT INFO setting (`ui_auto_open_flight_info`), ACTIVE OPS row click area, TRACK LIST aircraft filter removed | UI only |
| `PlayerLogExporter` (copies `Player.log` to Downloads from the settings / front-end console) | Not sandboxed: it only runs on a button press and writes a new file |

Mod fix found while reading the diff (it predates this build): **a desk selected on a client was reset every 2 s.** `PanelMirrors.ApplyRadio` treated any selection that isn't one of the host's sortie channels as stale and re-selected the first sortie channel. Desk channels and ATC cards are local, so they are now left selected. `client-events` checks it.

The 27172987 baseline section of this file also still carried the old 26140834 table underneath; removed.

### Mod 0.3.1 (`Protocol.Version` 6), same game build 27172987

AWACS and Nimrod launches and tasking from the map selectors now work for clients (they only ever worked for the host: routes 26–27 targeted an object that exists only on the clicking PC). See *Map selectors* in [5.4](#54-command-routes-commandsroutelistcs-methodroutercs).
- Routes 26–27 reserved; 65 and 67 forced blocking; new 99–101. 102 routes.
- Blocking replies now carry the spawns of everything the call created and the changed state of the entity it acted on. This applies to every blocking route.
- The selector's tasking line is shared through the host. Clicking a track with the AWACS selector ("support ops against track") was never routed before either.
- `TankerLaunchSelector` (route 28) turned out to be dead code in every build seen.
- Test: `run-local-test.ps1 -HostScript host-support -ClientScript client-support -Seconds 170` (also with `-Clients 2 -JoinStagger 20`): AWACS to a loiter point, AWACS against a track, Nimrod; aircraft reached Transit at the same positions on host and client; each console showed each line once per launch.

### 26140834 → 27172987 (game v0.9.0; mod 0.3.0, `Protocol.Version` 5)

The check reported one compile error (`TimeControlsUI.HandleFocusChanged` was gone) and no `pinned ... MISSING`. Unity, Mono, Steamworks.NET and the save schema were unchanged. `AirDefender.dll` almost doubled (4.3 → 8.0 MB). What the update needed:

| New or changed in the game | Co-op handling |
|---|---|
| Focus pause moved to `FocusPauseGate`/`BackgroundRunPolicy` | `PausesWhenUnfocused()` returns false while co-op is on |
| Watch Briefing holds `Time.timeScale = 0` after every login and load (world join included) | No hold on a connected client; re-sent worlds and autotests take the watch automatically; a client's speed request during the host's briefing is stored as the speed to resume at. Autotests take the watch after each login. |
| Pause menu: NEW SESSION, mode buttons, QUIT saves first, menu pauses the clock; `FrontEndAutosaveService` | Client: NEW SESSION and modes refused, QUIT without saving, menu doesn't pause, no autosave |
| Save backups, DOWNLOAD/RESTORE/IMPORT, account delete, read-back profile writes | Sandbox stubs (section 5.2) |
| `TakeoffTurnMover` became an `IContact` (IFR and VFR departures) | VFR forced-orbit workaround removed; client takes the takeoff contact lease (`RepairTakeoffLeases`); `ResumeRestoredOrbit`'s despawn coroutine stopped on clients. Digest matches went from 0% back to about 88%. |
| `AirToAirMissileMover.Configure(isSaveReplay)` | Missile spawns pass `isSaveReplay: true` |
| Weather (`WeatherEngine`, random seed per process; ATIS letters, runways, radio colour states, MET lines, radio calls; `RadarWeatherSettings`) | `Weather` and `RadarWeather` mirrors; MET lines, weather radio calls and Track Repair popups host-only |
| NADOC (`StrategicWeaponsHotCoordinator`), `SurvivalScrambleService`, `RadarSiteBinocularsCoordinator` | Gated (72 frame methods) |
| New player actions: RTB/refuel orders from the new panels, warning shots, four-ship split/rejoin, L11 all AWACS, survival scramble, MAINT single-launch roll, rejoin previous mate | Routes 86–98 (93 reserved) |
| MAINT snags (`LaunchUnserviceabilityService`) | Single roll routed; formation roll skipped on clients |
| ACTIVE COMMS cabinet: channel roles, desks, ATC cards, `MembershipVersion`, IMGUI surface cache | `RadioChannels` mirror carries `role`, sets a history baseline, bumps `MembershipVersion`, keeps `useGUILayout` on (the drawer was empty for late joiners); `PendingQra` carries `s_splitLaunchSorties` |
| ASMA: INTREP proposals, DIVERT option, suppressed posts; music cues all-clear and strategic threat | `PresentationSync` (section 5.9) |

Tests on 2026-12-05 (loopback): `host5x`/`client-cmds` with 3 clients joining 25 s apart: 251 of 268 digests matched (94%), every client passed speed, identification and launch, and every client's ACTIVE COMMS drawer drew the same 12–13 cards as the host. `host-events`/`client-events`: all checks passed, 93% digests.

Gotchas found:
- **HarmonyX and `out` value types.** An `__args` prefix on a method with an `out bool` fails with `IL Compile Error`; route 93 is reserved for that reason.
- **IMGUI `useGUILayout`.** `RadioChannelUI` turns Unity's Layout event off while the panel is hidden (`useGUILayout = s_panelVisible` in `Awake`, `SetVisible`, `RegisterChannel`). The mirror set only `s_panelVisible`, so a client whose first channel came from the host (every player joining a running session) threw `Getting control 0's position in a group with only 0 controls` on every repaint and showed an empty ACTIVE COMMS drawer. `ApplyRadio` now sets both. When a mirror makes a panel visible, copy everything the game's own method sets.
- **Component sync can unregister a contact.** Disabling a synced `enabled` flag runs the game's `OnDisable`, which may unregister the contact. When the game moves a contact between components (the takeoff lease), the client must repeat the hand-over.
- The pre-update briefing (old section 0) is in `_update/prep-27172987/section0-briefing.md`; its patterns and watchlist moved to [3.1](#31-change-patterns-and-watchlist).

### Preparing for 27172987 (2026-12-05, no game change yet)

Four checks before the update arrived: a dry run of the tooling, an audit of this inventory against the mod source, a diff of the 25378621 and 26140834 decompiles for change patterns, and the 0.9.0 patch notes. The patterns and watchlist are now in [3.1](#31-change-patterns-and-watchlist). Working notes are in `_update/prep-27172987/` (git-ignored).

Tooling changes:
- `check-game-update.ps1`:
  - refuses to run while Steam is still updating, and notes a queued update;
  - writes a BLOCKER report for IL2CPP (it used to crash);
  - clears `_update/<id>` first, so no diff from an earlier run is left behind;
  - compiles whenever anything in `Managed` or the Unity version changed;
  - flags new or removed game assemblies and a changed Mono runtime;
  - reads the compile references from the csproj;
  - lists obsolete-API warnings;
  - decompiles atomically, including `AirDefender.Utils.dll`;
  - picks the baseline by `snapshotUtc`;
  - adds a **New candidates** section to the report.
- `tools/RefDump`:
  - scans every `AirDefender*.dll` and reports a type that moved to another assembly as `MISSING(type moved to ...)`;
  - checks every lookup pinned to exact parameter types (`pinned ... OK/MISSING`);
  - new sections: `services` (`routed=yes/no`) and `mirror-schemas`;
  - `il-hash` now also covers the methods the mod copies or relies on for end game, the panel mirrors, chaff, CAP anchors, partner identification and presentation;
  - `callers` now also lists direct `AudioSource` players and `ChaffCloudRegistry.Release`;
  - new `game string` checks;
  - generic type arguments now count as compile references;
  - the clone-id check accepts auto-property backing fields;
  - the per-station `RadarStation` schema is now dumped.
- `GameUpdate.Common.ps1` records the game assemblies and the ilspycmd version in `env.json`.
- `tools/decomp-diff/` keeps the type-level diff helpers.

Replaying the last update through the new check (`-Baseline _baseline/25378621` against the 26140834 files) listed `RedArrowsJet`, `RedArrowsDisplayService`, `GameplayMusicCues` and the other new presentation types, plus the TRG, CAP-number and chaff services, as new candidates. Last time those were found by hand.

### Mod 0.2.2 (`Protocol.Version` 4), same game build 26140834

The six "not yet replicated" items, plus two fixes found while testing them:
- **Effects:** nuclear blasts, sounds, alert banners and music cues from the host's simulation (`PresentationSync`, `SimulationGate.HostSimDepth`).
- **End-of-game debrief:** `EndGameSync`.
- **Panel mirrors** (`PanelMirrors` via `CustomGlobals`): pending QRA, Hercules and Chinook flights, radio channels. The training-sortie labels travel with the radio channels, and `TrgProficiencyStore` is a global target.
- **Route ids 0–1 reserved:** `LaunchForTrack`/`LaunchForContact` only open the QRA dialog, so it now opens on the requesting player's screen instead of the host's.
- **QRA dialog after a hostile identification:** it opens on the identifying client, and the host no longer opens it.
- **`NuclearDetonationWatcher` gated:** 69 frame methods.
- **VFR flights and registry ids:** VFR flights flying out to their orbit never appeared on clients, and `RadarCircleMover` contacts (VFR cross-country flights) stopped moving on clients because their ids never re-registered (see [5.7](#57-entity-spawns-replicationspawncatalogcs-entityreplicatorcs)). Both bugs predate this release; short quiet test sessions had no VFR traffic. A 3-client test with VFR traffic went from 29–34% to 96% digest matches.

Gotchas found:
- **`JsonUtility` and this mod's classes:** it serialised a `List<>` of this mod's own nested `[Serializable]` class as empty (with no error). Mirrors use parallel lists of primitives or of game types.
- **QRA countdown in autotests:** the game's QRA launch sequence waits for player responses before it starts its countdown (the same happens in single player, see the `solo-qra` autotest). `host-events` therefore starts the countdown itself with `SetPendingLaunchEta`.


### 25378621 → 26140834 (mod 0.2.1, `Protocol.Version` 3)

The check reported 0 compile errors and one `MISSING(signature changed)`: `GameSaveManager.RestoreVFRAircraft` gained an optional `civilRestoredIds` parameter, which a rebuild picks up. With `null` it behaves as before. The game content added in this update, and what the mod does about it:

| New in the game | Co-op handling |
|---|---|
| Air combat training sorties (`TrgSortieService`, `TrgSortieController`, `QRAInterceptorMover` training phase, TRG credit and proficiency) | `TrgSortieController` gated; `TryStart` and `TryLaunchFromBase` routed (ids 84 and 85); `OnTrainingSortieCredited` guarded by the naming convention. Clients' panels don't show sortie progress. |
| Red Arrows display team (`RedArrowsDisplayService`, `RedArrowsJet`) | Local authority on every peer, like satellites; NOTAMs de-duplicated. |
| Chaff (`ChaffCloudRegistry`, `EnemyChaffService`, `QRADefensiveService`) | Registry mirrored through `CustomGlobals` `ChaffClouds`. |
| Pause when the window loses focus (`TimeControlsUI.HandleFocusChanged`) | Disabled while co-op is on; otherwise one player alt-tabbing pauses everyone. |
| Numbered CAP anchors (`CapNumberRegistry`, `CAPAnchorState.capNumber`) | `SpawnCatalog` claims the host's number before creating the anchor. |
| Batch identification of hooked tracks (`IdentBatchConfirmUI`) | Goes through the routed `TrySetOperatorClassification`, one track at a time; nothing to do. |
| Music cues, background radio channels, training-area overlay | Presentation only, so left local. Music the host's simulation triggers isn't forwarded. |

Unchanged: Unity 6000.4.0f1, Mono, Steamworks.NET 2025.162.1 (`SteamNetworkingMessage_t` decompiles identically), `steam_api64.dll`, save schema 3.

Tooling fixes made during this update:
- `run-local-test.ps1` waits for each instance's plugin to load before starting the next. On this build, a client started 3 s after the host hit a sharing violation on `BepInEx\config\BepInEx.cfg`, and BepInEx failed to load in it.
- `check-game-update.ps1` reports a successful compile, and downgrades `MISSING(signature changed)` when the rebuild succeeds.
- `MethodRouter` only treats a returned or out object as a new entity when it's a contact, so `TrgSortieController` doesn't trigger a `No spawn record` warning.
