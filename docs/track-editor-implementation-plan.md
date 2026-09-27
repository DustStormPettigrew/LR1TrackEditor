# Track Editor implementation plan

Status: Draft, 2026-09-21. This document proposes work; it does not record completed features.

## Goal

Make the Track Editor the native-file inspection, review, and focused editing companion to the Blender add-on. Blender remains the main place to build geometry and author complex track content. The editor should make it easy to see what a converted track contains, diagnose problems, make supported native edits, and save those edits safely.

## Architecture and safety boundaries

- LibLR1 owns native format parsing and writing. LR1Tools owns shared scene assembly, provenance, and interchange contracts. `LR1TrackEditor.Scene` owns headless editor commands and render-neutral analysis. The desktop project owns Avalonia UI, MonoGame display, and input. Do not introduce EditorCore as a dependency.
- Preserve existing uncommitted work. Before implementation, record the current behavior of representative retail and staged tracks, and use disposable copies for all write checks.
- Keep unsupported or read-only formats visible in inspection views, but disable their save actions. Preserve unknown data and validate every writable candidate by reparsing it through LibLR1.
- Report compilation, headless checks, and desktop interaction separately. A headless pass does not establish that embedded input, saving, and reopening work in the GUI.

## Delivery order

The order differs from the original gap ranking because undo and accurate dirty state are prerequisites for a trustworthy Save dialog.

| Delivery | Original gap | Outcome |
| --- | --- | --- |
| 1 | #5 Undo/redo | Desktop edits use one command history and identify the native files they changed. |
| 2 | #1 Save workflow | Save shows actual dirty writable files and executes a reviewed save plan. |
| 3 | #3 Asset and issue browser | Native references and actionable load/validation issues are searchable and selectable. |
| 4 | #2 Staged-build comparison | A staged native build can be compared with an explicitly selected source track. |
| 5 | #4 Race inspection | Checkpoints, routes, starts, and collision can be reviewed together. |

### 1. Desktop undo/redo and dirty-file tracking

Implementation status: Source implementation completed 2026-09-25. Focused history and desktop no-write checks pass; manual GUI interaction and scratch-file save/reopen acceptance remain pending.

Extend the existing `TrackEditHistory` command model to the supported desktop edits: powerups, start positions, checkpoints, RRB points, WDB transforms, skybox fields, and the currently editable HZB/TRB fields. Each command must identify its owning native file, retain enough before/after state to restore the view, and invalidate redo when a new edit follows an undo. Add Undo/Redo menu entries and Ctrl+Z/Ctrl+Y. A save marks only successfully written files clean. Opening another track resets the history after the existing unsaved-change decision.

**Acceptance:** A representative edit in each supported family can be undone and redone without changing unrelated native documents; the dirty-file list follows edits, undo, redo, and partial saves; shortcuts work when the 3D viewer and property controls have focus. Verify GUI behavior separately from headless command checks.

### 2. Functional Save dialog

Implementation status: Source implementation completed 2026-09-25 and save compatibility strengthened 2026-09-26. The dialog is driven by dirty-file history; serialization blocks further edits; registered reload, public-model equivalence, serializer fixed point, backup, conflict, and cleanup checks pass. Multi-file WDB/RRB commands use batch preflight, and dirty linked HZB/TRB files validate together. Manual cancel, mixed-result, and close/reopen GUI acceptance remain pending.

Replace the current category selector with a list derived from the dirty-file state. Show format, source and destination paths, write capability, and the operation to be performed. Unsupported entries can be inspected but not selected. Reuse the LibLR1 registered writer and candidate reload path already used by native saves. Generate and validate all selected candidate files before replacing any destination; check that the corresponding sources have not changed unexpectedly. Commit files individually with backups and report each result. Do not claim a multi-file transaction is atomic unless rollback is implemented and verified. Keep Save As directed at disposable or user-selected destinations.

**Acceptance:** Cancel changes no files. A failed candidate leaves its destination unchanged. A mixed selection reports exactly which files were saved and which remain dirty. Saved edits survive closing and reopening a scratch track. The dialog offers no ghost/camera save action until those formats have a proven editable path.

### 3. Native asset and issue browser

Implementation status: Source implementation completed 2026-09-25. The focused seven-check asset audit passes on a representative retail track plus disposable missing, skipped, malformed, and invalid-link fixtures. Manual search, detail-pane, and viewport-selection GUI acceptance remain pending.

Project `TrackSceneDocument.Assets` into a searchable browser grouped by resolved, missing, failed, and intentionally skipped references. Show the referring RAB field or source file, resolved path or searched locations, optionality, projection status, and the reason. Add native-output checks for parse/write safety and cross-file relationships that can be established from source-backed data. Give issues stable codes and, where an object exists, a viewport selection target. Keep Blender Track Doctor findings distinguishable from native-output findings.

**Acceptance:** A missing required reference, an absent optional reference, an intentionally skipped reference, and a malformed file display as distinct cases. Selecting a linked issue focuses the relevant object or file. A clean representative track has no false blocking issue.

### 4. Staged-build loading and comparison

Implementation status: Source implementation completed 2026-09-25. The focused fourteen-check staged-build comparison passes with a disposable moved-checkpoint build, independent file hashing, schema/hash/path rejection, stable object/start/route/collision comparisons, uncertain-identity geometry fallback, and full source/staging hash preservation. Manual manifest/source picker, comparison-tab, and 3D overlay GUI acceptance remain pending.

Add an Open Staged Build action for the `lr1tools.staged-build.v1` manifest. Validate manifest schema, paths, and file hashes before using them. Let the user select the source RAB/directory explicitly, then compare the source and staged native files. Show added, removed, changed, and unchanged assets; compute semantic differences for stable objects, starts, checkpoints, routes, and collision where matching identity is reliable. Provide an overlay and before/after selection in the 3D view. Fall back to file hashes and clearly labelled geometry summaries when object identity cannot be matched.

The manifest's existing `changes` list describes differences between successive states of the staging directory. It is not a source-versus-stage comparison and must not be presented as one. The comparison must compute its own baseline.

**Acceptance:** A staged build opens read-only without changing source or staging files. A known moved object appears in the file and viewport comparison; unchanged assets do not appear as changes. Unknown or mismatched identities are reported as such rather than displayed as precise semantic edits.

### 5. Race inspection mode

Implementation status: Source implementation completed 2026-09-25. The focused fifteen-check race inspection passes on RACEC0R0 plus deliberately broken checkpoint, route, collision, and start-grid fixtures. It verifies RRB/GHB separation, native timing, checkpoint-plane crossings, selectable stable issues, heuristic labels, and source immutability. Manual timeline playback, issue selection, combined overlay, and embedded-viewer GUI acceptance remain pending.

Build a combined inspection view over the converted native data: CPB link graph and plane direction, SPB grid, RRB routes, GHB time-trial ghost samples, driving collision, and related warnings. Offer a time scrubber for route playback, checkpoint-crossing markers, and a conservative kart-clearance envelope. Keep RRB routes and GHB ghost samples separate. Checks should cover missing or reversed checkpoint links, off-surface route points, abrupt route orientation changes, and obvious start-grid clearance problems. Use source-backed thresholds where available and label heuristic warnings.

**Acceptance:** A representative retail track shows its expected checkpoint sequence and route positions. Deliberately broken disposable fixtures produce selectable issues. The view makes no claim to reproduce retail handling or lap logic beyond behavior established from game-source/runtime evidence.

## Proposed follow-on: Test Drive

After staged-build loading and race inspection, add a read-only **Drive Preview** of the staged native track: controllable kart proxy, throttle/brake/steering, third-person camera, reset to a start position, collision contact, checkpoint progress, and a small surface/clearance diagnostic display. Its handling must be described as approximate unless it uses verified original-game behavior. Keep **Test in Game** as a separate action that launches a staged game copy for authoritative gameplay acceptance; never launch or modify a retail installation in place.

Start with driving and course correctness. AI opponents, powerups, and retail-equivalent physics are separate research and implementation work, not prerequisites for the first preview.

## Verification gates

1. Build the explicit Track Editor and scene projects, with no desktop dependency added to the headless scene layer.
2. Run focused headless checks using representative files and disposable malformed/missing-reference fixtures. Verify source hashes before and after write checks.
3. Perform desktop acceptance on a scratch track: open, inspect, edit, undo/redo, cancel Save, save selected files, close, reopen, and compare native results. Exercise embedded viewer focus and shortcuts.
4. For staged comparison and race inspection, compare at least one known retail track and one Blender-produced staged build. Record remaining source-versus-runtime uncertainties rather than converting them into format assumptions.
