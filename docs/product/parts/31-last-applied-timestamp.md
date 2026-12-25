# Part 31: last-applied timestamp

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `last-applied-timestamp` | S | `backup-per-install` |

### `last-applied-timestamp`: show when the selected install was last patched

**As** a player returning for a new league, **I want** to see when I last ran `Apply` on this install, **so that** I know whether my patches are from this league or months ago.

**Rules**
- **LR-3** Record `LastAppliedUtc` per install in `backup.json` on every successful `Apply` (and clear on `Restore`).
- **LR-4** Display `"Last applied: <date/relative>"` in the Backup details / `…` menu in `EN` and `VI`.

**Accepted when** completing an Apply records `LastAppliedUtc` and displays it across restarts.

**Built** on 2026-12-25. Choices made while building it:
- The last line of the menu shows the date, as "Check the backup" does, and no relative time such as "3 days ago".
- An Apply that changes no file counts. One that was stopped or failed does not, and the date before it stays.
- Delete backup keeps the date, because the patches stay in the game. Every Restore that comes to its end clears it, also when some files stay patched.
- Nothing is shown for an install that was last patched by a version before this one.
