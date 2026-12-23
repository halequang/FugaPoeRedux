# Patched files in a PoE 2 install

The files in `Folders/PoeRedux_0.bundle.bin` of one standalone PoE 2 install, read on 23 Dec 2026 without writing to it.
The full list is [poe2-patched-files.csv](poe2-patched-files.csv): 20,248 files, each with its path, extension, size in bytes and the SHA-256 of the patched content. It holds no game content.

What else the archive holds is in [poe2-archive.md](poe2-archive.md).

The install has no install mark, so it was most likely patched by 1.2.4 or older. The patches below were told from the contents of the files, not from the saved settings.

| Patch | Files | Found |
|---|---|---|
| Effects | 15,454 `.ao`, 3,856 `.epk` | Every `.epk` is empty; effect blocks are empty in the `.ao` files that were sampled |
| Environment | 859 `.env` | Fog, screen fog, area layer, ambient effects, post-processing layer, rain and clouds are off |
| Camera | 74 `.ot` | Zoom 2.4 |
| Loading Screen | 3 `.ui` | Elements are hidden |
| Minimap | 2 `.hlsl` | Both minimap shaders are replaced |

The list depends on the game version and on the chosen options, so another install will differ.
