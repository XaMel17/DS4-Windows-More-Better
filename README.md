# G7 Pro Turbo

Turbo, macros and remaps for the Xbox version of the GameSir G7 Pro on Windows, rear buttons included.

GameSir Nexus only offers a basic remap for the rear buttons. This tool listens to the controller, applies your rules and sends the result to games through a virtual Xbox 360 controller.

![Controller view](controller.png)

![List of rules](screenshot.png)

## What it does

- A view of the controller that tells what each button does, click one to change it
- Turbo from 1 to 30 presses per second, with adjustable press length
- Macros, recorded on the controller or built step by step
- Remaps, stick directions and disabled buttons
- Short, long and double presses, and combinations of up to three buttons
- Stick dead zone, response curve, inversion and swap
- Trigger range, instant trigger and vibration strength
- Profiles that can switch on with a game
- English and French

## Setup

1. Install [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) and [HidHide](https://github.com/nefarius/HidHide/releases). HidHide is only needed for the completely hidden mode.
2. In GameSir Nexus, assign Numpad 1, 2, 3 and 4 to L4, R4, L5 and R5, then close Nexus. The controller remembers it, so this is done once.
3. If the rear buttons are not seen, hold View + X for 3 seconds to leave standard mode.
4. Run `build.cmd`. It uses the C# compiler that comes with Windows and creates `G7 Pro Turbo.exe`.
5. Open it, add a rule and click Start.

## Controller modes

**Completely hidden** hides the real controller, so games only see the virtual one. Every setting works. If the game was already running, unplug the controller and plug it back in once.

**Simple** leaves the real controller alone and only adds what your rules send. Nothing to unplug, but stick, trigger and vibration settings do nothing, and a front button with a rule still sends itself. The game has to accept two controllers at once.

## Rear buttons

A rear button without a key sends nothing at all to the PC, which is why step 2 is needed. Other keys work too, as long as each button has its own: click Detect in the tool and press the buttons one after the other.

## Good to know

- Made for the wired G7 Pro with USB ID 3537:6700, on Windows 11. Other models are not supported.
- Some online games forbid turbo and macros and can ban you for using them. Check the rules of your game.
- Settings are stored in `C:\ProgramData\G7 Pro Turbo`.

## Tests

The tests are part of the program:

```
"G7 Pro Turbo.exe" --logic report.txt
```

The other options are listed at the top of `src/Tests.cs`. Some of them need the controller to be plugged in.
