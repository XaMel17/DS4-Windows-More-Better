# G7 Pro Turbo

Turbo, macros and remaps for the Xbox version of the GameSir G7 Pro on Windows, rear buttons included. Also works with other Xbox controllers.

GameSir Nexus only offers a basic remap for the rear buttons. This tool listens to the controller, applies your rules and sends the result to games through a virtual Xbox 360 or PS4 controller.

![Controller view](controller.png)

![List of rules](screenshot.png)

![Options](options.png)

## What it does

- A view of the controller that tells what each button does, click one to change it
- Turbo from 1 to 30 presses per second, with adjustable press length
- Macros, recorded on the controller or built step by step
- Remaps, stick directions and disabled buttons
- Short, long and double presses, and combinations of up to three buttons
- Stick dead zone, response curve you can drag with the mouse, inversion and swap
- Trigger range, instant trigger and vibration strength
- Profiles that can switch on with a game
- PS4 output: games see a DualShock 4 and show its symbols, the touchpad click can be used in rules
- Five themes and any accent colour
- Backup of all the settings in one file
- English and French

## Setup

1. Run `build.cmd`. It uses the C# compiler that comes with Windows and creates `G7 Pro Turbo.exe`.
2. Open it. If a driver is missing, click Install and accept the Windows prompt.
3. For the rear buttons, open GameSir Nexus, assign Numpad 1, 2, 3 and 4 to L4, R4, L5 and R5, then close Nexus. The controller remembers it, so this is done once.
4. If the rear buttons are not seen, hold View + X for 3 seconds to leave standard mode.
5. Add a rule and click Start.

The drivers are [ViGEmBus](https://github.com/nefarius/ViGEmBus), which creates the virtual controller, and [HidHide](https://github.com/nefarius/HidHide), which hides the real one and is only needed for the completely hidden mode. The tool downloads the official installers and checks their SHA-256 before running them. They can also be installed by hand.

## Controllers

Any controller that Windows treats as an Xbox controller should work, on any USB port: plug it in and it is detected. With several controllers, choose the one to use in Options.

Only the wired G7 Pro (USB ID 3537:6700) has been tested on real hardware. Steps 3 and 4 are for this model. On other controllers, extra buttons work only if they can be assigned to a keyboard key.

## Controller modes

**Completely hidden** hides the real controller, so games only see the virtual one. Every setting works. If the game was already running, unplug the controller and plug it back in once.

**Simple** leaves the real controller alone and only adds what your rules send. Nothing to unplug, but stick, trigger and vibration settings do nothing, and a front button with a rule still sends itself. The game has to accept two controllers at once.

## Rear buttons

A rear button without a key sends nothing at all to the PC, which is why step 3 is needed. Other keys work too, as long as each button has its own: click Detect in the tool and press the buttons one after the other.

## Good to know

- Made on Windows 11.
- If something goes wrong, Options has a button that copies a short report with the controller, the drivers and the mode in use.
- Some online games forbid turbo and macros and can ban you for using them. Check the rules of your game.
- Settings are stored in `C:\ProgramData\G7 Pro Turbo`.

## Tests

The tests are part of the program:

```
"G7 Pro Turbo.exe" --logic report.txt
```

The other options are listed at the top of `src/Tests.cs`. Some of them need the controller to be plugged in.

## Credits

The draggable curve, the backup file and the report were inspired by [deadband](https://github.com/broroeror/deadband).
