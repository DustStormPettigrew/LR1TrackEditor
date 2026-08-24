# LR1 Track Editor scene architecture

## Ownership and dependency boundary

`LR1TrackEditor.Scene` is the headless application layer. It references LibLR1 for native parsing and writing and LR1Tools for read-only scene contracts/adapters. It has no Avalonia, MonoGame, or EditorCore dependency.

```text
matched 1999 RaceSession::Initialize behavior
  -> LibLR1 native format documents
     -> LR1Tools read-only projections
        -> LR1TrackEditor.Scene document + asset provenance + render inputs
           -> Loader (application composition)
              -> GameView/MonoGame resources and Avalonia UI
```

The canonical 1999 RAB consumption contract is matched `D:\Code\LR1\decomp_racers\LEGORacers\src\race\racesession.cpp`, `RaceSession::Initialize` (lines 183-346). The Track Editor enumerates the corresponding LibLR1 `RAB_Track` fields explicitly. Tokens `0x31` and `0x32` remain classified as runtime-unused rather than acquiring speculative names.

LibLR1 owns all binary grammar and serialization. The former Track Editor-local `SKB.cs` token grammar has been removed; `SkyboxView` is only a UI view over `LibLR1.SKB`. No local binary writer or duplicate format constants remain for SKB.

## Headless document

`TrackSceneDocument.Open` performs the following without starting a graphics device or window:

- parses the RAB through LibLR1;
- resolves track, background, collision, gameplay, emitter, trigger-related, animation, material, and NPC-route references;
- projects reusable scene data through LR1Tools adapters;
- classifies each observed reference as resolved, missing, skipped, or failed with role, format, source, resolved path, and explanation;
- retains native LibLR1 documents for explicitly supported edits;
- exposes `TrackRenderData`, whose vertices, indices, objects, transforms, source paths, and collision flags are renderer-independent;
- owns command-based undo/redo and dirty-state tracking for headless edits.

The desktop `Loader` is the application composition boundary. It opens the headless document and hands its stable `TrackRenderData` to `GameView`; legacy MonoGame resource creation remains isolated on the desktop side and does not enter the headless assembly.

## Supported views and write limits

| Format family | Scene behavior | Write policy |
|---|---|---|
| RAB | Canonical track manifest and explicit reference provenance | LibLR1 candidate/atomic save |
| WDB/WDF, GDB/GDF, BVB | Scene, geometry, collision, object and nested resource projection | WDB object transforms only in the desktop UI; LibLR1 validated atomic save |
| MDB/TDB | Material/texture reference projection | Read-only |
| MAB/ADB/SDB/BDB | Animation and skeleton provenance | Read-only |
| SKB | Gradient/state projection and skybox UI | LibLR1 validated atomic save |
| PWB, SPB, CPB, RRB | Powerups, starts, checkpoints, and AI routes | Position/path edits with LibLR1 validated atomic save |
| HZB, EMB | Hazard and emitter projection | Read-only |
| TRB, EVB | Desktop diagnostic views | Read-only |
| Unimplemented RAB references | Recorded with an explicit skipped reason | Read-only |

Headless and desktop saves route serialization and candidate reload through LibLR1's registered `FormatInspection` API. Both write and reload a same-directory candidate before replacing the destination. Existing destinations receive a one-time `.bak`. A failed candidate write or reload cannot replace the source.

## Verification

Run the deterministic headless checks:

```powershell
dotnet run --project LR1TrackEditor.Scene.Tests\LR1TrackEditor.Scene.Tests.csproj -c Debug -- "D:\Games\LEGO Racers\GAMEDATA\RACEC0R0\RACEC0R0.RAB"
```

Run the real-corpus validation (installed data plus identified 1999, 2001, demo, and portable archives):

```powershell
dotnet run --project LR1TrackEditor.Validation\LR1TrackEditor.Validation.csproj -c Release
```

The validator extracts archives and writes candidates only below its disposable scratch directory, removes those generated directories, verifies source hashes before/after, and emits `docs/validation/track-scene-validation.json` plus the Markdown companion report.

Human desktop acceptance remains a separate check: start the app, load a representative RAB, toggle scene/collision/gameplay layers, drag one writable object of each supported kind, verify the unsaved-change warning, cancel a save, then save a scratch copy and reopen it. Platform packaging checks prove compilation/startup only; embedded-window behavior must still be exercised on each target desktop.
