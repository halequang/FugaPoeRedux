# Changes for the next release

One file for each change that a player notices, with one line such as `- **Title**: What is new.` The files are put together in the order of their names. Give a new one a number near the changes it belongs to; two may have the same number.

Before a release, `dotnet run scripts/release.cs -- --collect 1.2.5` moves them all into [CHANGELOG.md](../../CHANGELOG.md).
