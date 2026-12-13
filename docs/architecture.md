# LR1 Track Editor scene architecture

## Ownership and dependency boundary

`LR1Tools.Scene.Assembly` is the shared headless scene-document layer. It references LibLR1 for native parsing/writing and the focused LR1Tools contracts/adapters projects. `LR1TrackEditor.Scene` owns Track Editor-specific edit commands, collision and gameplay-interaction presentation, and renderer-neutral render projection. Neither project has an Avalonia, MonoGame, or EditorCore dependency.

```text
matched 1999 RaceSession::Initialize behavior
  -> LibLR1 native format documents
     -> LR1Tools scene contracts/adapters
        -> LR1Tools.Scene.Assembly document + asset provenance
           -> LR1TrackEditor.Scene edit commands + render inputs
              -> Loader (application composition)
                 -> GameView/MonoGame resources and Avalonia UI
```

The canonical 1999 RAB consumption contract is matched `D:\Code\LR1\decomp_racers\LEGORacers\src\race\racesession.cpp`, `RaceSession::Initialize` (LEGORACERS `0x00431e00`, lines 210-373 at upstream 67e8e238). The Track Editor enumerates the corresponding LibLR1 `RAB_Track` fields explicitly. Tokens `0x31` and `0x32` remain classified as runtime-unused rather than acquiring speculative names.

LibLR1 owns all binary grammar and serialization. The former Track Editor-local `SKB.cs` token grammar has been removed; `SkyboxView` is only a UI view over `LibLR1.SKB`. No local binary writer or duplicate format constants remain for SKB.

## Shared headless document

`LR1Tools.Scene.Assembly.TrackSceneDocument.Open` performs the following without starting a graphics device or window:

- parses the RAB through LibLR1;
- resolves track, background, collision, gameplay, emitter, trigger-related, animation, material, and NPC-route references;
- projects reusable scene data through LR1Tools adapters;
- classifies each observed reference as resolved, missing, skipped, or failed with role, format, source, resolved path, and explanation;
- retains native LibLR1 documents for explicitly supported edits;
- exposes the neutral scene contract consumed by editor-specific projections;
- keeps candidate/atomic native save validation next to the assembled native documents.

`LR1TrackEditor.Scene.TrackRenderData` projects the shared scene contract into stable renderer input, while `TrackEditHistory` owns Track Editor-specific undo/redo and dirty state. The desktop `Loader` is the application composition boundary: it opens the shared document, creates render data, and hands that to `GameView`; legacy MonoGame resource creation remains isolated on the desktop side.

## Supported views and write limits

| Format family | Scene behavior | Write policy |
|---|---|---|
| RAB | Canonical track manifest and explicit reference provenance | LibLR1 candidate/atomic save |
| WDB/WDF, GDB/GDF, BV (.BVB) | Scene, geometry, collision, object and nested resource projection | WDB object transforms only in the desktop UI; LibLR1 validated atomic save |
| MDB/TDB | Material/texture reference projection | Read-only |
| MAB/ADB/SDB/BDB | Animation and skeleton provenance | Read-only |
| SKB | Gradient/state projection and skybox UI | LibLR1 validated atomic save |
| PWB, SPB, CPB, RRB | Powerups, starts, checkpoints, and AI routes | Position/path edits with LibLR1 validated atomic save |
| HZB, EMB | Hazard and emitter projection | Source-backed lightning sweep and UFO magnet HZB parameters are editable; executable-defined shield/curse fields and EMB remain read-only |
| TRB, EVB | Trigger, animation, sound, and relationship views | Gameplay-linked TRB event, position, and radius fields use LibLR1 validated atomic save; EVB remains read-only |
| Unimplemented RAB references | Recorded with an explicit skipped reason | Read-only |

Headless and desktop saves route serialization and validation through LibLR1's registered inspection and write-validation APIs. Both write and reload a same-directory candidate, compare the reloaded public document model with the edited model, and require a reload/write serializer fixed point before replacing the destination. Existing destinations receive a one-time `.bak`. A failed candidate write or validation cannot replace the source. The shared writable-format policy covers RAB, WDB, SKB, PWB, SPB, CPB, RRB, HZB, and TRB; GHB and other scene dependencies remain read-only.

Desktop serialization is intentionally blocking because native documents remain mutable editor state. Multi-file WDB and RRB commands use the same batch preflight as the reviewed Save dialog. Saving an HZB or TRB also includes other dirty files in that linked gameplay group, so all candidates validate before any of them is committed. Commits remain individually reported and are not presented as a rollback-capable transaction.

The Gameplay tab binds the shared shortcut-interaction projection back to its native HZB entry and resolved MAIN/ENVIRON TRB trigger. Lightning sweep duration, angle, vertical range/base, tracked model or fixed source, UFO pull strength and activation window, and linked trigger volumes update the viewport preview immediately. Linked WDB objects remain editable through the existing object tabs. Shield-passage wiring and curse drop positions are displayed with their collision, presentation, effect, and audio relationships but stay read-only because those values are owned by matched executable behavior rather than a native track payload. EVB/SBK audio associations are likewise informative until their owning formats have a dedicated safe editor.

## Verification

### Collision and trigger display

The desktop loader reads the RAB's `TriggerModelName` WDB once. `CollisionWorldName`,
`TriggerWorldName`, and `ExtraTriggerWorldName` identify bounded entities within that
database, not additional files to load. This follows matched 1999
`RaceSession::LoadDatabases` (`racesession.cpp`, `0x00432e20`). Each WDB instance keeps
its transform; shared Bounding Volume assets do not cause instances to be discarded or duplicated.

`TrackCollisionDisplay` supplies renderer-independent display roles. Collision Geometry
shows physical geometry (orange). Checkpoint Meshes and Trigger Volumes shows the
checkpoint world and event/trigger Bounding Volumes: CPB-bound surfaces are magenta, other surfaces
are cyan, and selected/linked checkpoints remain white. CPB material bindings follow
table order, as in matched `RaceSession::BindCheckpointMaterials` (`0x00435e70`).
The CPB vector and MAIN/ENVIRON TRB controls remain separate.

An unbound Bounding Volume whose materials are all non-solid event/finish surfaces is also displayed
as a trigger. This is an editor presentation fallback, not a claim that the engine binds
that entity: retail RaceC0R0 names `strtlne` in its RAB but has a `startfin` WDB entity
whose `rkstan` material is a non-solid touch-event surface. Solid event-bearing doors,
mixed meshes, plain pass-through surfaces, and unknown roles stay in collision display.
LibLR1 remains the parser and owner of these RAB/WDB/TMB fields.

### Checks

WDB sprites use `TrackRenderData.Billboards`, independently of mesh geometry. The
shared scene assembler resolves optional GDB2 material-table assignments and MAB
tracks; material-only GDBs such as C0R3's `SPRITE.GDB` need no triangles. LibLR1
retains explicit zero-index binding presence when reading and writing. These
bindings follow matched 1999 GOLDP `GolWorldDatabase::ParseSprites` (`0x1002d950`)
and `BindSpriteMaterialAnimation` (`0x1002e250`). Material sampling follows matched
LEGORACERS `MabMaterialTrack::SampleMaterial` (`0x00410560`): frame values are
timeline keys, and the duration and frame rate control looping.

The desktop draws textured quads with optional axis locking, native dimensions
and distance limits, depth testing and transparency. They follow the Static
Objects visibility control. Sprites remain read-only and do not acquire mesh
selection handles. `--billboards-only <GAMEDATA>` in the headless scene harness
checks C0R3's WELDER/WELDER2 sequence, quad geometry, visibility and all course
sprite material references. LibLR1's tester accepts `--billboard-format <GAMEDATA>`
to check binding serialization, including explicit zero/zero versus absence.

The material/texture interpretation review is recorded in [rendering-audit.md](rendering-audit.md).
Textured mesh draws use an alpha-test effect so fully clear texels never write
depth. Binary cutout textures draw with opaque geometry and write depth for surviving
texels, including occlusion between faces in the same draw part. Texture alpha is
classified once when native or replacement images load, retaining fractional coverage
across animation frames. `SceneModelRenderer` collects fractional texture/vertex
opacity, constant material opacity and explicit native blend modes for a common
back-to-front pass with translucent sprites; this pass tests depth but does not write
it. The desktop harness's `--transparency-rendering-only` entry
point creates a hidden, offscreen graphics fixture and checks actual pixels for
PSBRIDGE cutout self-occlusion, fractional replacement images, translucent layering,
sprite/mesh ordering, normal-bearing vertex layouts,
and opaque occlusion. It does not launch the editor or alter source game files.

The desktop regression harness also checks the Dark Forest selection crash without creating
a graphics device. `Loader.CreateModel` projects LibLR1 GDB documents into the same CPU
geometry used for rendering and selection. Vertex addresses retain the complete source
arrays; draw-part offsets refer to the emitted triangle buffer. Fixtures cover gaps in
vertex-load ranges, material/bone changes, both vertex encodings, and posed/hidden-part
bounds. Retail geometry is compared with the shared `GDBAdapter` projection and source
hashes are checked before and after.

```powershell
dotnet build .\LR1TrackEditor.Scene.Tests\Desktop\Desktop.csproj -c Debug
.\LR1TrackEditor.Scene.Tests\Desktop\bin\Debug\net8.0-windows\Desktop.exe --selection-bounds-only "D:\Games\LEGO Racers\GAMEDATA\RACEC1R0"
```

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

### Desktop loading and frame ownership

Native file opens (including staged-build source opens) use `GameView.LoadFileAsync`.
`GameThreadDispatcher` queues requests from the UI and drains them at the beginning of
the rendering thread's update, before input, animation and drawing. Scene replacement,
model/texture creation and resource disposal therefore cannot run concurrently with a
rendered frame. The UI awaits completion asynchronously and disables editing during a
load. Failed loads clear partial scene state and report an error; shutdown rejects
pending requests before graphics resources are disposed.

WDB object/animation rebuilding uses that same thread. It publishes replacement lists
and passes sorted snapshots to the UI, which only binds controls. It does not clear or
rebuild the renderer's lists. `LoadingThreadChecks` covers ownership, queued ordering,
error propagation, shutdown, and readers surviving object/animation list replacement.
