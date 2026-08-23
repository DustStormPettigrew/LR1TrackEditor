# Reconciliation starting baseline

Captured before task-owned edits on 2026-08-23.

- Repository HEAD: `5a3ea158a2c46a12efc100502f9cc745e7a12747`
- Existing worktree: 10 modified tracked files, 341 insertions, 86 deletions; four untracked platform/UI assets were preserved.
- Explicit Debug and Release builds both failed with five stale LibLR1 RRB alias errors: four `SecondaryPosition` references and one `SecondaryRotation` reference.
- A directory-level `dotnet build` was ambiguous because both a project and solution are present; all verification therefore names the project explicitly.
- Existing dirty cross-platform/Avalonia/MonoGame work was treated as user-owned. Task staging must use exact paths or exact hunks for files where reconciliation changes overlap it.

Starting file hashes for the pre-existing dirty files:

| File | SHA-256 prefix |
|---|---|
| `EditorWindow.axaml` | `AAC4` |
| `EditorWindow.axaml.cs` | `A5F1` |
| `GameSurfaceHost.cs` | `8348` |
| `GameView.cs` | `925D` |
| `InputHandler.cs` | `E053` |
| `KeyboardHelper.cs` | `6C0A` |
| `LR1TrackEditor.csproj` | `A3E9` |
| `Loader.cs` | `4454` |
| `Model.cs` | `174B` |
| `Program.cs` | `6EAB` |
| `Icon.ico` | `96B6` |
| `Icon.png` | `5141` |
| `LinuxWindowEmbedder.cs` | `7D6` |
| `README.md` | `DBD8` |

Read-only dependency snapshots at reconciliation time:

- LibLR1: `0622f699924413c65d7d253c1df5275d4b09bb39`
- LR1Tools: `9fcf56324434d0ff768aaee49875d0cff4520426`
