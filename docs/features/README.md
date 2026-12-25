# Features

One file for each feature: `<id>.json`. It says what the app does and what is proven to work. The rules for working are in [AGENTS.md](../../AGENTS.md), and `scripts/check.cs` compares the patches here with `PatchCatalog`.

| Status | Meaning |
|---|---|
| `planned` | Not written yet. files says where it would go, spec what it must do, and source where the need comes from: numbers are upstream issues. |
| `in_progress` | Being worked on. At most one at a time. |
| `blocked` | Cannot continue. Say why in evidence. |
| `unverified` | The code exists, but nobody recorded a check of it here. |
| `passing` | verify was carried out in full. evidence says when, on what, and the result. |

Two fields are for the next developer, and both can be left out: `notes` says how the code works and what to watch, and `open` says what nobody has checked yet.

To list what is planned: `grep -l '"status": "planned"' docs/features/*.json`.
