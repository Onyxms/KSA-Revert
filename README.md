# Revert

Adds **Revert to Launch** and **Revert to VAB** to the pause menu of Kitten Space Agency, like in Kerbal Space Program.

## What it does

- **Revert to Launch**: puts your rocket back on the pad as it was at launch, at the time it launched. Everything since then is undone.
- **Revert to VAB**: goes back to the launch too, takes the rocket off the pad and opens the vehicle editor with it loaded. Change what you like and press Launch Vehicle to fly it again. That counts as a new launch, so you can revert to it again.

Both ask before they do anything. They work for rockets launched from the launch window and from the editor.

The buttons are greyed out when there is nothing to go back to: before your first launch since starting the game, and after you load another save (except one made during the same flight).

## How it works

Right after each launch the mod saves the whole game as **revert-launch**. You will see that save in the save list. Each new launch writes over it. Reverting loads it.

## The QoLity menu

This is one of the seven QoLity mods (QoL is for quality of life). They share one menu, **Mods > QoLity**, with a page for each one you have. Every mod works on its own too: the menu then shows only that one.

## Install

1. You need the StarMap mod loader.
2. Put the `Revert` folder in `Documents\My Games\Kitten Space Agency\mods`.
3. Start the game through StarMap. When it says it found a new mod called Revert, click Enable.
4. Press Escape while flying.

Made for KSA 2026.12.16.6121 and StarMap 0.5.4.

## Building

Set `KSA_DIR` to your Kitten Space Agency folder (the one with KSA.dll), then in `Code`:

```
dotnet build -c Release
```

`-p:Dev=true` makes a test version that also takes orders from `revert-test.txt` in the game's documents folder.
