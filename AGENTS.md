# AGENTS.md — LR1 Track Editor

## Project Overview

LR1 Track Editor is a visualization and editing tool for Lego Racers track data.

It is part of a multi-project toolchain and must remain compatible with:

- LibLR1 (canonical file format definitions)
- LR1Tools scene interchange (`LR1Tools.Scene.Contracts`, `LR1Tools.Scene.Adapters`, and `LR1Tools.Scene.Assembly`)
- LR1 Binary Editor
- LR1 Online Mod
- future Blender/export tools and the wackynack web-based remake

LibLR1 is the source of truth for all file formats and parsing logic. This project consumes LibLR1 and must not redefine shared structures.

The Track Editor depends directly on LibLR1 for native formats and on focused LR1Tools scene-interchange libraries for shared projection and assembly. Do not add a dependency on `LR1Tools.EditorCore`; EditorCore is an optional schema-driven editing layer used primarily by the Tag Editor. Track Editor owns its distinct editing commands, MonoGame rendering, Avalonia UI, and desktop composition-root workflow.

For the canonical layered architecture and per-format write policy, see [`docs/architecture.md`](docs/architecture.md). This document sets rules; architecture.md is authoritative for the current shape.

---

## Critical Architecture Rules

### 1. No Parsing Logic Duplication

- Do NOT reimplement file format parsing already defined in LibLR1.
- Do NOT define duplicate structures. The former local `SKB.cs` token grammar has been removed; `SkyboxView` is a view over `LibLR1.SKB` with no token grammar of its own.

If a format is incomplete or unsupported: update LibLR1 first when feasible, then integrate the change here.

Structural or semantic changes to LibLR1 should be justified by **matched** isledecomp/racers evidence (see the workspace-root `authoritative_sources.md`). Do not guess format behavior from within Track Editor.

---

### 2. Layered Separation of Responsibilities

The workspace enforces this split:

| Layer | Project | Dependencies allowed |
|---|---|---|
| Data | `LibLR1` | (root) |
| Shared scene contracts / adapters | `LR1Tools.Scene.Contracts`, `LR1Tools.Scene.Adapters` | LibLR1 only where native projection requires it |
| Shared scene assembly | `LR1Tools.Scene.Assembly` | LibLR1, shared contracts/adapters |
| Track editing / render projection | `LR1TrackEditor.Scene` | LibLR1, shared contracts |
| Desktop composition + rendering + UI | `LR1TrackEditor` (this project) | LibLR1, shared scene assembly, LR1TrackEditor.Scene, MonoGame, Avalonia |

`LR1TrackEditor.Scene` must not depend on MonoGame, Avalonia, or EditorCore. This is asserted at runtime in `LR1TrackEditor.Scene.Tests/Program.cs::TestAssemblyBoundary` — do not weaken that assertion to work around a coupling issue; fix the coupling.

The desktop project excludes the Scene, Scene.Tests, and Validation source trees from its own `Compile` group so the boundary is enforced at build time.

Do NOT mix parsing logic into rendering or UI code. Do NOT introduce MonoGame or Avalonia references into the Scene project.

---

### 3. Rendering Constraints

Rendering is implemented using MonoGame (WindowsDX on Windows, DesktopGL elsewhere) in the desktop project only.

Rules:

- `TrackRenderData` is the renderer-neutral target boundary for new scene/render adapters.
- `GameView` does not parse files directly. The current desktop `Loader` remains the composition boundary and still creates some MonoGame resources from native LibLR1 documents while that migration is completed.
- Do not embed file format knowledge into rendering logic.
- Avoid hardcoding assumptions about geometry layout.

New rendering work should operate on the neutral mesh/object structures the Scene layer projects; do not expand the legacy native-document path.

---

### 4. UI Constraints

The UI is implemented in Avalonia (`EditorWindow.axaml` + `EditorWindow.axaml.cs`). WinForms has been fully retired.

Rules:

- UI does not contain rendering logic (delegate to `GameView` and its MonoGame host).
- UI does not contain parsing logic (delegate to `Loader`, `TrackSceneDocument`, and LibLR1).
- UI interacts with rendering and data via clear interfaces.

Future UI refactors should not require rewriting core logic; the Scene layer is the stable seam.

---

## Data Flow

Matched isledecomp `RaceSession::Initialize` behavior
→ LibLR1 native format documents
→ LR1Tools read-only projections and shared scene document/asset provenance
→ `LR1TrackEditor.Scene` editing commands + render inputs
→ Desktop `Loader` (application composition)
→ `GameView` (MonoGame resources) + Avalonia UI

Do NOT reverse this flow. The Track Editor is never a source of truth for data structures.

---

## Save Policy

Shared scene-document candidate saves use `LR1Tools.Scene.Assembly.TrackSceneDocument`; desktop-native edit views use `NativeSaveService`. Both route serialization and candidate validation through LibLR1's registered inspection and write-validation APIs rather than maintaining format-type dispatch switches. Validation requires registered reload, public-model equivalence, and a reload/write serializer fixed point.

Both services follow the atomic-with-backup pattern:

1. Write a same-directory candidate.
2. Reload the candidate and verify model equivalence plus serializer fixed point.
3. For headless candidate saves, verify the source file SHA-256 did not change during validation.
4. Create a one-time `.bak` of the destination if none exists.
5. `File.Move` the candidate over the destination.

A failed candidate write or validation cannot replace the source. The shared edit policy permits RAB, WDB, SKB, PWB, SPB, CPB, RRB, HZB, and TRB; other scene dependencies are read-only. Desktop saves remain blocking while native documents are serialized. Multi-file WDB/RRB saves and dirty linked HZB/TRB saves preflight every candidate before committing individual destinations.

See `docs/architecture.md` for the per-format-family editability table.

---

## Future-Proofing

The Scene layer's `TrackRenderData` and `TrackScene` projections are the intended shared surface for:

- Blender import/export workflows (via LR1Tools)
- The wackynack web-based remake
- external tooling integration
- potential engine/runtime replacement

To support this:

- keep scene projections reusable and renderer-independent
- avoid tight coupling to MonoGame in scene data types
- avoid embedding game-specific assumptions into rendering

---

## Agent Instructions

When modifying this project:

1. Treat LibLR1 as the canonical format layer and LR1Tools as the shared contract layer.
2. Do not duplicate parsing logic in this repository. If a format needs a change, do it in LibLR1 first with matched-decomp evidence.
3. Keep the four-layer boundary intact. Do not add MonoGame/Avalonia to `LR1TrackEditor.Scene`.
4. Prefer data-driven rendering over hardcoded logic.
5. Preserve existing functionality before refactoring.
6. Avoid introducing tight coupling between components.
7. Make incremental, testable changes.

---

## Repository Guidelines

### Project Structure & Module Organization

This repository contains four .NET 8 projects. `Track Editor.sln` includes those projects plus the sibling LibLR1 and LR1Tools dependency projects:

- `LR1TrackEditor.csproj` — desktop Avalonia + MonoGame editor (this project). Files are at the repository root: `EditorWindow.axaml(.cs)`, `GameView.cs`, `Loader.cs`, `InputHandler.cs`, `Program.cs`, `Model.cs`, `Material.cs`, etc.
- `LR1TrackEditor.Scene/` — headless scene document, edit history, save service, render-data projection, and RAB assembler. References LibLR1 and LR1Tools only.
- `LR1TrackEditor.Scene.Tests/` — headless deterministic checks. Run with a representative RAB path.
- `LR1TrackEditor.Validation/` — corpus-scale validator that walks installed data and identified 1999/2001/DEMO/PORTABLE archives, extracts, assembles every RAB, writes candidates under scratch, and emits `docs/validation/track-scene-validation.{md,json}`.

`LibLR1` and `LR1Tools` are referenced as sibling `ProjectReference`s (see `LR1TrackEditor.csproj`). Do not check in a `LibLR1.dll` alongside the project reference; if you see one at the repo root, it is legacy build output.

Legacy layout artifacts: prior versions used a `Track Editor/LR1TrackEditor/` nested layout, which has been flattened. Any documentation referencing that path is out of date.

### Build, Test, and Development Commands

- `dotnet build "Track Editor.sln"` — build all four repository projects.
- `dotnet run --project LR1TrackEditor.csproj` — launch the editor locally.
- `dotnet run --project LR1TrackEditor.Scene.Tests\LR1TrackEditor.Scene.Tests.csproj -c Debug -- "D:\Games\LEGO Racers\GAMEDATA\RACEC0R0\RACEC0R0.RAB"` — run the headless scene tests.
- `dotnet run --project LR1TrackEditor.Validation\LR1TrackEditor.Validation.csproj -c Release` — run the corpus validator (writes to `docs/validation/`).
- `dotnet clean "Track Editor.sln"` — remove generated build artifacts.

Use PowerShell from the repository root.

### Coding Style & Naming Conventions

Follow the existing C# style:

- 4-space indentation, Allman braces.
- Namespaces: `LR1TrackEditor` for the desktop project, `LR1TrackEditor.Scene` for the headless scene project.
- `PascalCase` for types, methods, and properties.
- `camelCase` for locals; existing code uses `m_` for instance fields — match surrounding code.
- File names align with the main type name (e.g. `GameView.cs`, `Loader.cs`, `TrackSceneDocument.cs`).

No formatter or linter is configured, so match surrounding code closely.

### Testing Guidelines

Three complementary test layers:

1. **Headless scene tests** (`LR1TrackEditor.Scene.Tests`) — deterministic assertions on a single representative RAB. Assert the Scene assembly has no MonoGame/Avalonia dependency, that RAB assembly resolves expected asset counts, that undo/redo and candidate saves work, and that missing-reference cases degrade gracefully. Extend this suite when changing scene projection or save behavior.
2. **Corpus validation** (`LR1TrackEditor.Validation`) — walks 71+ RABs across 5 corpora, writes only to disposable scratch, SHA-verifies sources before and after. Extend this when changing loader dispatch or reference resolution.
3. **Manual desktop acceptance** — start the app, load a representative RAB, toggle scene/collision/gameplay layers, drag one writable object of each supported kind, verify the unsaved-change warning, cancel a save, then save a scratch copy and reopen it. Platform packaging checks prove compilation/startup only; embedded-window behavior must still be exercised on each target desktop.

Document manual verification steps in PRs.

### Commit & Pull Request Guidelines

Recent commits use short, imperative subjects focused on the result:

- `Reconcile Track Editor scene layer with LibLR1`
- `Fixed menu and tab appearance, added license`
- `Migrate editor to .NET 8 and add RAB track loading`

Guidelines:

- Keep commit messages concise and action-oriented.
- Scope each commit to one logical change.
- In PRs, include a clear summary, manual test notes, and screenshots for UI or rendering changes.
- Link related issues when applicable.

Avoid committing local artifacts such as screenshots, logs, backup project files, or generated binaries (`bin/`, `obj/`, `_buildcheck/`, stray `.dll` files at the repo root).
