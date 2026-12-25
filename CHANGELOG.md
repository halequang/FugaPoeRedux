# Changelog

One section per version, newest first. The release takes the text of its version from here, and stops when there is none. Changes that are not released yet are in [docs/changes](docs/changes/README.md); `scripts/release.cs` puts them here for a release.

## 1.2.4

- **Unique Items** — Show selected unique drops on the minimap in both games. Search by name, filter by selection and choose an icon for each item. The name and icon stay on the map until pickup. Only identifiable variants appear in the list.
- **Monster Icons** — With `Unknown` enabled, distant monsters can now appear on the minimap while asleep. The patch also restores missing markers when monsters wake up.
- **Color Mods** — The mod list now loads from your installed game when you open the panel. New supported modifiers appear after game updates without waiting for a PoeRedux release.
- **Delirium** — In PoE 2, the patch now removes the second fog layer and the initial burst of fog while keeping the directional wind ribbons. Effects and Particles can still hide the ribbons.
- **Effects and Particles** — Updated the default kept folders in PoE 2 to preserve more boss mechanics, attack warnings and interactive objects. You can edit the exclusions in each patch.
- **Patch storage** — Apply and Restore now compact affected bundles to limit disk usage. Previous bundles stay in place until the new index is saved.
- **Memory usage** — PoeRedux now releases temporary game data after loading minimap icons, unique items and mod descriptions.
