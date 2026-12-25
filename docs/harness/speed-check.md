# Speed check

One session in the game that measures which patches make it faster, and by how much. The rules are in [Part 18](../product/parts/18-more-speed-with-a-number.md#speed-check-measure-what-each-patch-gives). Whether a patch works at all is the question of [play-check.md](play-check.md).

There are 9 rounds. Each has 6 runs of one minute, so 54 minutes are only measuring; closing the game, Apply and loading come on top. A result counts only for the game and the PC it was measured on.

Short of time? Do round 1, the patches you care about, and round 9. Without round 9 nothing counts.

## Before you start

1. Install [CapFrameX](https://github.com/CXWorld/CapFrameX/releases). It reads the frame times from Windows. Set its overlay to **Off**: then it puts nothing into the game. Set the capture time to 60 seconds and choose a capture key that the game does not use.
2. In PoeRedux, open the menu **…**, choose **Profiles…** and save your choices as "Mine".
3. In the game's graphics options, turn off the frame limits (foreground too), VSync, and everything that changes the picture by itself to keep the speed, such as dynamic resolution and dynamic culling. With one of these on, a patch that helps shows no gain. Turn off frame limits in the graphics driver too.
4. Leave all other options as you play, and do not change them until the end.
5. Close the browser, downloads, videos and recording. Plug a laptop in.

## The two scenes

Choose both before round 1 and keep them for all rounds, with the same character, gear and skills.

| Scene | Where | What you do for 60 seconds |
|---|---|---|
| Still | One spot in your hideout or a town, that you find again exactly | Nothing. Do not move the mouse |
| Fight | One area or boss that you can enter again and again, and that keeps you busy for a minute | The same skills in the same order, at about the same place |

The fight is never quite the same twice. That is why there are three runs, and why "Still" is measured too.

## Each round

1. Close the game. In PoeRedux, switch on only what the round names, with the options at their defaults (**Reset** in the panel), and click **Apply**. For "no patch", click **Restore original** instead.
2. Start the game, go to each scene once without measuring, and wait two minutes. The first look at an area loads files and is slower.
3. Still: press the capture key and wait until the 60 seconds are over. Three times.
4. Fight: the same, three times. Press the key when the fight has begun.
5. For each run, write down **Average** and **1% low average** from CapFrameX. The second one is about the slowest 1% of frames, which is what you feel as stutter. If you use another tool or number, use the same one in every round and write down its name.

A run counts only if nothing else happened in it: no death, no loading, no window in front. Repeat it otherwise.

| Round | On |
|---|---|
| 1 | No patch |
| 2 | Effects (`effects`) |
| 3 | Particles (`particles`) |
| 4 | Shadows (`shadow`) |
| 5 | Light (`light`) |
| 6 | Environment (`environment`) |
| 7 | Screen Filters (`post-process`) |
| 8 | All six of them |
| 9 | No patch, again |

Extra, before round 9 and only if you want: Effects and Particles together, once with **Clean** and once with **Safe**. The difference is what Safe costs (`effect-presets`, EP-8).

## At the end

1. Close the game and click **Restore original**.
2. In **Profiles…**, use "Mine", and click **Apply** if you want your patches back.
3. Set your graphics options back.

## The result

Send this. Each field has the three runs, as `average / 1% low`, such as `92/61, 95/63, 91/60`. Write "not measured" for a round you left out.

```
Game, its version, Steam or standalone:
PoeRedux version or commit:
Date:
Processor, graphics card, memory:
Resolution, graphics settings, DirectX or Vulkan:
Tool and its version:
Still, where:
Fight, where and with which skills:

Round               Still               Fight
1 no patch:
2 effects:
3 particles:
4 shadow:
5 light:
6 environment:
7 post-process:
8 all six:
Clean (extra):
Safe (extra):
9 no patch:
```

## Reading it

Whoever enters the result does this for each scene, once for the average and once for the 1% low:

1. Take the middle one of the three runs of each round.
2. **Base** is the mean of rounds 1 and 9. **Noise** is the biggest of three numbers: the difference between rounds 1 and 9, and the difference between the highest and the lowest run in each of these two rounds.
3. If rounds 1 and 9 differ by more than 10% of the base, the PC or the game changed on the way. No number of that scene counts.
4. The gain of a patch is its round minus the base. If it is not bigger than the noise, the result is "no difference". Write the noise beside it: a smaller gain can still be there.
5. A patch can also cost frames. That is a result too.

Example: rounds 1 and 9 give 90 and 94, and their runs lie up to 5 apart. The base is 92 and the noise 5. Effects with 118 gains 26, or 28%. Shadows with 95 is "no difference (noise 5)".

Then add a line for each patch below. The README may name a gain only for a patch that has one here, with the PC (MS-5). The app shows no numbers (MS-6).

## Results

Nothing measured yet.
