# Testing milestone 1 on your PC

Takes about 10 minutes. Write down what you see at each step; a "yes/no" per step is enough.

## 1. Get the exe

1. While signed in to GitHub, open https://github.com/JeanSansTerre/Hunters-Practice-Tool/releases/download/latest-test/HuntersPracticeTool.exe (bookmark it: it always gives the newest build).
2. Put it in its own folder, for example `C:\Games\HuntersPracticeTool\`. It saves its settings file there. For a new build, overwrite the old exe; your settings stay.
3. Windows SmartScreen may warn "Windows protected your PC" because the exe isn't signed: click **More info → Run anyway**.

## 2. Attach

1. Start the tool **before** the game.
   - Expected: red dot, "Game not running".
2. Go to **Settings → Choose...** and pick the exe you normally use to start the game (LanternEngine's launcher).
3. Click **Start game** at the top.
   - Expected: the game starts. Within a few seconds the dot turns green, the text says `Attached to bb-probe.exe (pid ...)`, and *Game image base* shows `0x800000000`.
4. Close the game, then start it your usual way (not with the button).
   - Expected: the tool goes back to "Game closed" and then reattaches by itself.

## 3. Player HP

1. Load your character. Open the **Player** tab.
   - Expected: the HP bar shows `HP current / max` matching your in-game HP; stamina changes when you sprint.
   - On the title screen it shows "(no character loaded)". That's normal.
2. Take a hit, then click **Refill HP**.
   - Expected: HP goes back to full in game.
3. Walk around: do the **Position (?)** numbers change? (Not confirmed yet.)

## 4. Cheats

Test each box and note what happens. Boxes marked `(?)` are guesses: tell us what they really do.

1. **No death** on, then let an enemy kill you. Expected: HP reaches 0 and you don't die.
2. **Enemies can't die** on, then hit an enemy a lot. Expected: its HP stops at 0 and it doesn't die. Turn it off again.
3. **Stealth** and **Silent**: enemies should ignore you.
4. Every `(?)` box: on Player and Enemies tabs. Note what each does, or "nothing".
5. Open the in-game debug menu (G) and turn a matching option on there. Expected: the tool's checkbox follows within a moment.
6. **Turn every cheat off** (Enemies tab). Expected: every box unchecks.

## 5. Hotkeys

1. **Hotkeys** tab → next to *Toggle: No death*, click **Set**, then press a key the game doesn't use (try F5).
   - Expected: the key name shows next to the action.
2. Click in the game and press that key.
   - Expected: a sound plays and *No death* toggles (check the Player tab).
3. Click on the tool window and press the key again.
   - Expected: nothing happens (hotkeys only work while the game is focused, unless you untick that option).
4. Close and reopen the tool. Expected: your hotkey and window position are remembered.
5. Try the same at **60 FPS** or uncapped if you can: everything should behave the same.

## What to send back

- Your yes/no list, what each `(?)` box did, and any error text shown at the bottom of the tool.
