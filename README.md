# DS4 Windows More Better

Turbo, macros, remaps and gyroscope for controllers on Windows: the Xbox version of the GameSir G7 Pro with its rear buttons, other Xbox controllers, and PS4 and PS5 ones.

This is a separate project, written from scratch. It is not made by the authors of DS4Windows and has no link with them. It used to be called G7 Pro Turbo.

GameSir Nexus only offers a basic remap for the rear buttons. This tool listens to the controller, applies your rules and sends the result to games through a virtual Xbox 360 or PS4 controller.

![Controller view](controller.png)

![Controller view with a PS5 controller](playstation.png)

![List of rules](screenshot.png)

![Recoil rule](recoil.png)

![Gyroscope of the G7 Pro](gyroscope.png)

![Gyroscope and touchpad of a PS5 controller](motion.png)

![Options with a PS5 controller](options.png)

## What it does

- A view of the controller that tells what each button does, click one to change it. It takes the shape of the one plugged in, Xbox or PS5
- Turbo from 1 to 30 presses per second, with adjustable press length
- Macros, recorded on the controller or built step by step
- Remaps to other buttons, stick directions, keyboard keys and mouse buttons, and disabled buttons
- Recoil rules: choose a strength, and change it with the D-pad while you play
- Special actions: change profile, keep another profile on while a button is held, start a program, show the battery, turn the controller off
- Short, long and double presses, and combinations of up to three buttons
- Stick dead zone, response curve you can drag with the mouse, highest value, rotation, square corners, correction of a worn centre, inversion and swap
- Sticks used as a mouse, a mouse wheel, keys or a flick stick
- Trigger range, response, instant trigger, vibration up to 200%
- Profiles that can switch on with a game and start a program
- PS4 output: games see a DualShock 4 and show its symbols, the touchpad click can be used in rules
- Gyroscope of the G7 Pro without GameSir Nexus, as a mouse, as the right stick, as a steering wheel, or as the gyroscope of a PS4 controller (experimental)
- A controller in 3D that moves like the one in your hands, Xbox or PS5
- PS4 and PS5 controllers: gyroscope and touchpad as a mouse, a stick or a steering wheel, swipes and tilts as buttons, light bar (fixed colour, battery level, rainbow, one per profile), resistance of the PS5 triggers, power off over Bluetooth
- Motion server for emulators (Cemuhook protocol)
- Battery level, with a warning when it is low
- Can open with Windows, next to the clock
- Five themes and any accent colour
- Backup of all the settings in one file
- English and French

## Setup

1. Run `build.cmd`. It uses the C# compiler that comes with Windows and creates `DS4 Windows More Better.exe`.
2. Open it. If a driver is missing, click Install and accept the Windows prompt.
3. For the rear buttons, open GameSir Nexus, assign Numpad 1, 2, 3 and 4 to L4, R4, L5 and R5, then close Nexus. The controller remembers it, so this is done once. Not needed while the gyroscope of the G7 Pro is turned on, see below.
4. If the rear buttons are not seen, hold View + X for 3 seconds to leave standard mode.
5. Add a rule and click Start.

The drivers are [ViGEmBus](https://github.com/nefarius/ViGEmBus), which creates the virtual controller, and [HidHide](https://github.com/nefarius/HidHide), which hides the real one and is only needed for the completely hidden mode. The tool downloads the official installers and checks their SHA-256 before running them. They can also be installed by hand.

## Controllers

Any controller that Windows treats as an Xbox controller should work, on any USB port: plug it in and it is detected. With several controllers, choose the one to use in Options.

DualShock 4, DualSense and DualSense Edge are read directly, by cable or Bluetooth, and can be seen by games as an Xbox 360 or a PS4 controller. With the PS4 one, the gyroscope and the touchpad go through as well. Close DS4Windows first, so that they do not both send the same buttons.

Only the wired G7 Pro (USB ID 3537:6700) has been tested on real hardware. PS4 support has been tested with a simulated controller. PS5, Bluetooth, gyroscope aiming, trigger resistance and power off have only been tested against the documented formats.

The gyroscope of the G7 Pro is experimental. Its messages have been received from a real controller, but aiming with it has only been tested with simulated movements.

Xbox controllers made by Microsoft have no gyroscope.

Steps 3 and 4 are for the G7 Pro. On other controllers, extra buttons work only if they can be assigned to a keyboard key.

The colour of the Xbox button on the G7 Pro cannot be changed: no known command does it.

## Controller modes

**Completely hidden** hides the real controller, so games only see the virtual one. Every setting works. If the game was already running, unplug the controller and plug it back in once. Over Bluetooth, turn it off and on again.

**Simple** leaves the real controller alone and only adds what your rules send. Nothing to unplug, but stick, trigger and vibration settings do nothing, and a front button with a rule still sends itself. The game has to accept two controllers at once.

## Recoil

A recoil rule adds a push to the right stick while its button is held, on top of what you do with the stick. The button still reaches the game.

1. New rule, Recoil. RT is chosen by default.
2. Pick Weak, Medium or Strong, and "Only while I aim" if you want.
3. Shoot at a wall. If the weapon still climbs, increase the strength. With "Adjust while playing", D-pad up and down do it without leaving the game.

Fine tuning has the rest: the dead zone of the game, a push to the side, and steps that change the strength over time. Record makes the steps for you: hold the button in your game and pull the stick yourself.

Many online games treat this as cheating and ban for it.

## Gyroscope of the G7 Pro

Open Motion and click Turn on. The controller disconnects for a few seconds, comes back in its Xbox mode, and the page shows it in 3D. Then choose what the movements do.

The first time, Windows asks for an administrator, because it only gives these messages to the program in front or to a service of the system. The tool adds one, called "DS4 Windows More Better (gyroscope)", in `C:\Program Files\DS4 Windows More Better`:

- It only listens to the GameSir controller and passes its messages on to the tool. It takes no orders and has no access to the network.
- It runs while the tool uses it, and stops by itself about 10 seconds later.
- To remove it, turn the gyroscope off and click Remove the service.

What is sent to the controller is what Nexus sends when it opens: its name, then "I am listening" four times per second. No setting is changed, and the controller goes back to its usual mode when the tool is closed.

The rear buttons and the Share button arrive the same way, so they need no key in Nexus. If nothing comes, unplug the controller, plug it back in, and close Nexus.

### Through GameSir Nexus

Click Use GameSir Nexus instead to see these steps in the tool. Here the controller sends its movements as a stick or as a mouse.

To aim with the right stick, open Motion, then Aim in Nexus, and choose Always On and Output: Right stick. For a steering wheel, open Tilt and choose Output: Left stick. The tool passes both on, there is nothing else to set.

To use it as the gyroscope of a PS4 controller, with an emulator, or with the button and the speed of your choice:

1. In Nexus, open Motion, then Aim. Choose Always On and Output: Mouse, then close Nexus.
2. Open Motion in the tool and turn the controller. The page tells when the movements arrive.
3. Windows also moves its pointer with them. Click Keep them to stop that. It gives the mouse inside the controller the plain HID driver that comes with Windows, needs an administrator, and has to be done once for each USB port. Give them back undoes it.
4. Click Measure and turn the controller by a quarter, so that the tool knows its speed.

## Rear buttons

A rear button without a key sends nothing at all to the PC, which is why step 3 is needed when the gyroscope is off. Other keys work too, as long as each button has its own: click Detect in the tool and press the buttons one after the other.

## Good to know

- Made on Windows 11.
- If something goes wrong, Options has a button that copies a short report with the controller, the drivers and the mode in use.
- Some online games forbid turbo, macros and recoil rules and can ban you for using them. Check the rules of your game.
- Settings are stored in `C:\ProgramData\DS4 Windows More Better`. Those of G7 Pro Turbo are taken over the first time.

## Tests

The tests are part of the program:

```
"DS4 Windows More Better.exe" --logic report.txt
```

The other options are listed at the top of `src/Tests.cs`. Some of them need the controller to be plugged in.

## Credits

The draggable curve, the backup file and the report were inspired by [deadband](https://github.com/broroeror/deadband). Many functions for PS4 and PS5 controllers follow what [DS4Windows](https://github.com/schmaldeo/DS4Windows) offers; no code was taken from it.

Reading the G7 Pro without Nexus is possible thanks to what [G7Bridge](https://github.com/link007113/G7Bridge) and [G7InputBridge](https://github.com/Rayekkk/G7InputBridge) found out about its messages.
