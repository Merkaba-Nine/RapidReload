# RapidReload

Loads and unloads your magazines one round at a time, on timings you choose, for **SPT 5.0 and 4.1** (Single Player Tushonka). Each round gets its own mark on the magazine, in place of the game's loading circle.

By **Merkaba Nine**.

> **Built with AI.** This mod was designed and tested by Merkaba Nine and written largely with the help of Claude, an AI coding assistant. The full source is here so anyone can read, check and build it.

![Unloading and loading a magazine in a raid](images/in-raid.gif)

*In a raid, on the default timings.*

## What it does

- **Your own timings.** Loading and unloading have separate speeds, from 0.1 to 2 seconds per round.
- **Optional speed-up or slow-down.** Set it separately for loading and unloading, for 10, 20, 30, 45, 60 and 100-round magazines, and choose how full the magazine is where it applies. Other sizes use the nearest.
- **One mark per round.** A 30-round magazine shows 30 marks and a 100-round drum shows 100. They fill or empty in step with the real count.
- **Time left** is shown in the middle. You can switch it to the round count, both or nothing.
- **Sound in step.** The game's own loading sound plays with every round, so it follows your timings.
- **No other mods needed**, and there is no server part.

## Styles

![The four styles side by side](images/reload-styles.gif)

*Sped up to 0.25 seconds per round.*

| Style | Look |
| --- | --- |
| Square drum (default) | A turning ring of squares, one per round |
| Magazine blocks | Rows of ten squares |
| Bullet drum | A turning ring of tiny cartridges |
| Square ring | A still ring that fills clockwise |

## Install

1. Close the game.
2. Download the zip for your SPT version from [Releases](../../releases):
   - SPT 5.0: `RapidReload-1.2.0-SPT5.0.zip`
   - SPT 4.1: `RapidReload-1.2.0-SPT4.1.zip`
3. Extract it into your SPT folder (the one with `BepInEx` in it).
4. Check that you now have `BepInEx/plugins/RapidReload/RapidReload.dll`.

## Settings

Press **F7** while your mouse cursor is showing (main menu, stash or inventory). Changes save and apply straight away.

![The F7 settings menu](images/menu.gif)

**Presets** at the top set every timing in one click. They leave the look as it is.

| Preset | Load | Unload | Speed up or slow down |
| --- | --- | --- | --- |
| Standard (default) | 0.85 s | 0.50 s | None |
| Realistic | 1.00 s | 0.60 s | Loading is 30% slower once 60% full |
| Fast | 0.40 s | 0.25 s | None |

Rest the mouse on any setting to see what it does.

Pick a magazine size along the top. The large preview runs at its speed, a bar and a sentence spell out how long each round takes, and a blue mark shows where the change starts.

| Setting | Applies to | Default | Range |
| --- | --- | --- | --- |
| Load one round | All magazines | 0.85 s | 0.10 to 2.00 s |
| Unload one round | All magazines | 0.50 s | 0.10 to 2.00 s |
| No change, speed up or slow down | The picked size, loading or unloading | No change | |
| How much faster or slower | The picked size, loading or unloading | 20% when first picked | 5 to 80% faster, or 5 to 50% slower |
| Starts when the mag is (loading) | The picked size | Empty | Empty to 95% full |
| Stops when the mag is down to (unloading) | The picked size | Empty | Empty to 95% full |
| Size on the magazine | The display | 100% | 60 to 150% |

Out of the box every round takes the same time. Speeding up or slowing down is optional, and loading and unloading are set separately: pick **When loading** or **When unloading**, then what should happen. "40% faster" means each of those rounds takes 40% less time. **Use on all sizes** copies what you set to the other magazine sizes.

You can also choose the style and the text in the middle, go back to the game's own circle while keeping your timings, and reset everything to defaults. The F7 key can be changed in `BepInEx/config/com.merkabanine.rapidreload.cfg`.

## Good to know

- **Get the right zip.** The SPT 5.0 and 4.1 downloads are separate, and one does not work in place of the other.
- **Skills and magazine speeds.** While the mod's timings are on, they replace the game's own, including the Mag Drills bonus and each magazine's speed modifier. Turn off "Use custom timings" to get those back. That also brings back the game's own loading circle.
- **Only your own magazines** are affected, not the bots'.
- **Gun reloads are unchanged.** This is about putting rounds into magazines and taking them out.
- **Closing your inventory** stops loading, as in the normal game.
- **Manimal's Ammo Loading Animations.** On SPT 4.1, the time left includes the moment the hands take to come up, and the hands move faster or slower with your loading speed. On SPT 5.0 the same is built in for [ImRaven83's port](https://github.com/ImRaven83/ManimalAmmoLoadingAnimations-5.0), but hasn't been tested in game. The animation mod has no unloading animation.

## Uninstall

Delete the `BepInEx/plugins/RapidReload` folder. To remove your settings too, delete `BepInEx/config/com.merkabanine.rapidreload.cfg`.

## Building from source

You need the .NET 10 SDK and an SPT install that has been started at least once. The game libraries are read from that install, so there are no files to copy.

**SPT 5.0:**

```
dotnet build src/RapidReload.csproj -c Release -p:SptRoot="C:\SPT 5.0.0"
```

**SPT 4.1:**

```
dotnet build src/spt41/RapidReload.csproj -c Release -p:SptRoot="C:\SPT"
```

Change the path to your own SPT folder. The finished `RapidReload.dll` is under `src/bin/Release` for 5.0 and `src/spt41/bin/Release` for 4.1. Both versions share the same source files.

## License

MIT, see [LICENSE](LICENSE).
