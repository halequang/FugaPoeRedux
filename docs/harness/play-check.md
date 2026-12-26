# Play check

One session in the game that shows whether the patches work. The tests cannot see that: they never start a game. The rules are in [Part 17](../product/parts/17-what-players-look-for-and-proof-that-it-works.md#play-check-one-session-that-proves-the-patches).

Do the [Windows check](windows-check.md) first: it tries Apply and Restore on a copy, and this session uses the real game.

It is written for PoE 2. For PoE 1, leave out Atlas Fog and the lines marked "PoE 2". A result counts only for the game it was seen in.

You can stop after any round. Rounds 1 to 3 cover 14 of the 18 patches.

## Before you start

1. With PoeRedux and the game closed, copy the folder `%LOCALAPPDATA%\PoeRedux` to another place. It holds your choices and your backups, and the session changes both.
2. Start the version to check and choose the game file. If the game is patched, click **Restore original**. This version compares each original with its hash before it writes it; 1.2.4 does not. If it reports damaged or missing files, stop here and verify the game files in the launcher.
3. The status bar must now say "Game files untouched". With a patch switched on, **Apply** must be on.
4. Close the game before each Apply. If the game does not start after one, click **Restore original**. If that does not help, verify the game files.

In each round, switch on only the patches it names and leave their options as they are, unless the round says otherwise.

## Round 1: information

On: Camera, Minimap, Color Mods, Monster Icons, Unique Items, Atlas Fog, Monster Life Bars, Loading Screen.

Options: set the zoom to 3.0, give the minimap edges a strong color, and select one unique that you own and can drop.

The first thing to see: the game starts and you can log in. Every Apply adds a small file of PoeRedux to the game, and no real game has been seen with it yet.

| Patch | Do | You must see | It failed if |
|---|---|---|---|
| `loading-screen` | Change area | No picture, tip or area name | Any of them shows, or the loading never ends |
| `camera` | Enter an area, then meet a boss with an entrance | The view is farther away than usual, and the camera does not move by itself | The usual distance, or a camera move |
| `minimap` | Enter a new area and open the map | The whole layout at once, with your edge color | Only the part near you, or the usual color |
| `monster-icons` | Fight normal, magic and rare monsters and a boss | An icon on the minimap for each, which goes away when it dies | No icon, or icons that stay |
| `monster-hp` | Look at monsters you have not hit | Each has a life bar | The bar comes only with the first hit |
| `unique-items` | Drop the unique in an area | Its icon and name on the minimap until you pick it up | Nothing on the minimap |
| `color-mods` | Hover a waystone with a mod that is on in the panel | The line has the color of its group | The usual color, or signs such as `<rgb` in the text |
| `atlas-fog` | Open the Atlas (PoE 2) | No fog | Fog, or a broken picture |

This round hides no effects, so it is also the picture to compare with later. Look at these now, and take a screenshot of each: burning and shocked ground, a shrine, a strongbox, a checkpoint, a quest marker, a rare item that drops, and the fog in a Delirium mirror.

| For | Look | Write down |
|---|---|---|
| `clear-colors` | In Color Mods, under "Colors", choose "Easy to tell apart", apply, and hover a waystone with lines of several groups | Can you name the group of each line? Is the dark purple of Neutral easy to read? |
| `louder-icons` | The minimap near a strongbox, a shrine and league encounters | Which have an icon from the game, and whether it is easy to see |

## Round 2: surroundings

On: Environment, Shadows, Corpses. In Environment, switch Rain off, so that rain must stay.

| Patch | Do | You must see | It failed if |
|---|---|---|---|
| `environment` | Visit a foggy area and a rainy one | No fog, but rain | Fog, or no rain in an area that has it |
| `shadow` | Look at your character and at walls in a bright area | Nothing casts a shadow | Any shadow |
| `corpse` | Kill monsters, and find one that is revived | Bodies vanish after about a second, and the revived monster is visible | Bodies stay, or something invisible hits you |

## Round 3: screen and shop

On: Screen Filters, Delirium, Microtransactions.

| Patch | Do | You must see | It failed if |
|---|---|---|---|
| `post-process` | Look at the edges of the screen, and at the picture when life is low or a menu is open | No dark edges, blur or gray | Any of them |
| `delirium` | Enter a Delirium mirror | No fog and no ash | Either of them. Compare with round 1 |
| `mtx` | Use a skill or wear an item with a shop effect | The shop effect is gone. Portals, waypoints and the map device look as usual | The shop effect shows, or one of the three is gone |

Without a shop effect, `mtx` is "not looked at".

## Round 4: Effects alone

On: Effects.

| Patch | Do | You must see | It failed if |
|---|---|---|---|
| `effects` | Fight a group of monsters, then a boss | Most effects of skills and monsters are gone, and the warnings of the boss are there | Everything looks as in round 1, or a boss attack has no warning |

| For | Look | Write down |
|---|---|---|
| `ground-dangers` | Stand on burning and on shocked ground | Can you see it? If yes, the feature is not needed |
| `delirium-own-switch` | Enter a Delirium mirror | The fog must be there |

## Round 5: Effects and Particles

On: Effects, Particles.

| Patch | Do | You must see | It failed if |
|---|---|---|---|
| `particles` | Repeat the fights of round 4 | Sparks, smoke and trails that were left in round 4 are gone, and the warnings of the boss are there | It looks as in round 4, or a warning is gone |

| For | Look | Write down |
|---|---|---|
| `ground-dangers` | Burning and shocked ground again | Can you see it? |
| `things-to-find` | A shrine, a strongbox, a checkpoint, a quest marker and a rare item that drops | Which are as easy to find as in round 1 |
| `effect-presets` | Set both patches to Safe, apply, and fight rare monsters with volatiles, stormcaller runes or elemental circles | Can you see each of them? Does the game still run clearly better than in round 1? |

## Round 6: Light

On: Light.

| Patch | Do | You must see | It failed if |
|---|---|---|---|
| `light` | Visit a bright area, a dark one and one with water or metal | No sun or moon light, no light around your character, no reflections | Any of them |

Write down whether dark areas can still be played.

## Round 7: Black Screen

On: Black Screen. It is experimental, and you will not see where you are. Alt+F4 closes the game. Leave this round out if you do not use the patch.

| Patch | Do | You must see | It failed if |
|---|---|---|---|
| `black-screen` | Enter an area | The world is black, and the game keeps running | The world shows, or the game stops |

## Extra: Kulemak (PoE 2)

Only if you can fight him. It shows whether `corpse-boss-revive` works. Apply with a version that has it first.

| For | Look | Write down |
|---|---|---|
| `corpse-boss-revive` | With only Corpses on, defeat him until he returns | Is he visible in every phase? If not, repeat with only Effects and Particles, then with no patch |

## At the end

1. Click **Restore original**. The status bar must say that the files were restored, and none skipped or damaged.
2. Start the game once.
3. Close PoeRedux, and set your own choices again. To get them back as they were, copy only `settings.json` from the copy you made at the start. Never copy the backups back: they no longer fit the game files.

## The result

Send this, with **seen**, **failed** or **not looked at** on each line, and what you saw for a failure:

```
Game, its version, Steam or standalone:
PoeRedux version or commit:
Date:
Game starts after the first Apply:
1 loading-screen, camera, minimap, monster-icons, monster-hp, unique-items, color-mods, atlas-fog:
2 environment, shadow, corpse:
3 post-process, delirium, mtx:
4 effects:
5 particles:
6 light:
7 black-screen:
Icons of the game (louder-icons):
Dangerous ground, round 4 and round 5 (ground-dangers):
Delirium fog in round 4 (delirium-own-switch):
Things to find in round 5 (things-to-find):
Dangers with Safe in round 5 (effect-presets):
Kulemak (corpse-boss-revive):
Restore at the end:
```

Whoever enters it: put date, game, version, launcher and what was seen into `evidence` in the file of the patch in `docs/features`. A patch offered for both games is `passing` only when it was seen in both; until then its evidence starts with "Partial".
