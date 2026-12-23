# Inside a PoE 2 Content.ggpk

What one standalone PoE 2 install holds, read on 23 Dec 2026 without writing to it. The install was patched by PoeRedux; see [poe2-patched-files.md](poe2-patched-files.md). Numbers change with every game update.

## Layout

The file is 155.2 GB (144.6 GiB), GGPK version 3, with 69,943 stored files and about 1.2 GB of free records.

| Content | On disk | Share |
|---|---|---|
| High-quality textures, `Bundles2/HighQ` | 81.2 GiB | 57% |
| Streamed models, textures and audio, `Bundles2/Streaming` | 23.1 GiB | 16% |
| Sound banks, `FMOD` | 18.2 GiB | 13% |
| Shaders for Vulkan, DX12 and DX11 | 13.3 GiB | 9% |
| Videos | 4.8 GiB | 3% |
| Everything else, including the tables | about 2.8 GiB | 2% |

- `_.index.bin` lists 28,334 bundles and 4,915,200 files. 1,788 of those bundles (AGC, Metal and Xbox shaders) are not in the archive.
- The client log names only `_.index.bin`, which is the index PoeRedux patches.
- `_.index.high.bin` and `_.index.low.bin` have no path list, so `LibBundle3.Index` cannot open them. Each lists 111,970 files that `_.index.bin` does not hold. The HighQ bundles that were sampled are DDS textures. `LowQ` was not in the archive.

## Originals left in the game's bundles

PoeRedux writes patched files to its own bundle and redirects the index, so the originals stay in the game's bundles as ranges that no file refers to: 11,325 ranges, 216 MB, which split into 19,868 files at their UTF-16 marks. The index does not say which file a range was.

To find out, the patches of this install were run on every range in memory, and the results compared with the patched files:

| Result | Files | Share |
|---|---|---|
| One original gives exactly the patched file | 13,404 | 66% |
| One original, but fewer copies than files | 379 | 2% |
| Several different originals give the same patched file | 2,528 | 12% |
| No match | 81 | under 1% |
| Emptied `.epk`, which are all the same now | 3,856 | 19% |

3,796 ranges were left over, close to the number of emptied `.epk` files. Files in the `Tiny` bundles follow path order in 91% of the neighbouring pairs, which could narrow those down but does not prove a match.

### Limits

- The matches were not compared with the hashes of the originals in a backup. Do that before anything is built on this.
- The method needs the same patches and options that were used for the Apply.
- The ranges are lost when an update or `PackCheck.exe` rewrites the bundles.
- This is not a replacement for the backup. A recovery could restore only the certain files, and the player would still have to verify the rest.
