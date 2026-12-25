# DS4 Windows More Better

Turbo, macros, remaps and gyroscope for controllers on Windows: the Xbox version of the GameSir G7 Pro with its rear buttons, other Xbox controllers, PS4 and PS5 ones, and the Joy-Con and Pro Controller of the Switch.

This is a separate project, written from scratch. It is not made by the authors of DS4Windows and has no link with them. It used to be called G7 Pro Turbo.

GameSir Nexus only offers a basic remap for the rear buttons. This tool listens to the controller, applies your rules and sends the result to games through a virtual Xbox 360 or PS4 controller.

![Controller view](controller.png)

![Controller view with a PS5 controller](playstation.png)

![Controller view with two Joy-Con](joycon.png)

![List of rules](screenshot.png)

![Stick drift measured and corrected](drift.png)

![Three controllers at the same time](several.png)

![Recoil rule](recoil.png)

![Gyroscope of the G7 Pro](gyroscope.png)

![Gyroscope and touchpad of a PS5 controller](motion.png)

![Options with a PS5 controller](options.png)

## What it does

- A view of the controller that tells what each button does, click one to change it. It takes the shape of the one plugged in: Xbox, PS5 or Joy-Con
- Joy-Con connected over Bluetooth from the tool, with one button
- Stick drift: a few movements show how each stick is worn, then it is corrected, and the tool remembers it for that controller
- Several controllers at the same time, each with its own profile and its own virtual controller
- Finds paddles and other extra buttons, even on a controller it doesn't know
- Turbo from 1 to 30 presses per second, with adjustable press length
- Macros, recorded on the controller or built step by step
- Remaps to other buttons, stick directions, keyboard keys and mouse buttons, and disabled buttons
- Recoil rules: choose a strength, and change it with the D-pad while you play
- Special actions: change profile, keep another profile on while a button is held, start a program, show the battery, recentre the gyroscope, take a picture or a video with Windows, turn the controller off
- Short, long and double presses, combinations of up to three buttons, and rules that only work while another button is held
- Stick dead zone, round or for each direction, response curve you can drag with the mouse or draw yourself, highest value, vertical speed, less trembling, rotation, square corners, inversion and swap
- Sticks used as a mouse, a mouse wheel, keys or a flick stick
- Trigger range, response, instant trigger, a second action when it is pressed all the way, vibration up to 200%
- Filter for a worn button that presses twice, speed of the mouse moved by buttons, and a profile that only sends keys and mouse
- Profiles that can switch on with a game and start a program, each with its own names for the rear buttons
- PS4 output: games see a DualShock 4 and show its symbols, the touchpad click can be used in rules
- Gyroscope of the G7 Pro without GameSir Nexus, as a mouse, as the right stick, as a steering wheel, or as the gyroscope of a PS4 controller
- Steering wheel that can turn several times, on a stick or on the triggers
- A controller in 3D that moves like the one in your hands: Xbox, PS5 or Joy-Con
- PS4 and PS5 controllers: gyroscope as a mouse, a stick or a steering wheel, touchpad as a mouse, a stick or the whole screen, tap to click, drag, swipes and tilts as buttons, light bar (fixed colour, battery level, rainbow, one per profile), resistance of the PS5 triggers, power off over Bluetooth
- Motion server for emulators (Cemuhook protocol)
- Battery level, with a warning when it is low
- Can open with Windows, next to the clock
- Stops drawing when a game covers its window, so it can stay open
- Five themes, any background colour and any accent colour
- Exact values sent by the controller, to check a stick or a trigger
- Backup of all the settings in one file
- Tells you when a new version is out, with a small popup: install it in one click, or keep yours. Can be turned off
- English, French, Spanish, German, Italian and Portuguese

## Setup

1. Download the program from the [releases](https://github.com/XaMel17/DS4-Windows-More-Better/releases/latest). It is a single file. The program is not signed, so Windows can show a warning the first time.
2. Open it. If a driver is missing, click Install and accept the Windows prompt.
3. For the rear buttons, open GameSir Nexus, assign Numpad 1, 2, 3 and 4 to L4, R4, L5 and R5, then close Nexus. The controller remembers it, so this is done once. Not needed while the gyroscope of the G7 Pro is turned on, see below.
4. If the rear buttons are not seen, hold View + X for 3 seconds to leave standard mode.
5. Add a rule and click Start.

To build it yourself, run `build.cmd`. It uses the C# compiler that comes with Windows, there is nothing to install.

The drivers are [ViGEmBus](https://github.com/nefarius/ViGEmBus), which creates the virtual controller, and [HidHide](https://github.com/nefarius/HidHide), which hides the real one and is only needed for the completely hidden mode. The tool downloads the official installers and checks their SHA-256 before running them. They can also be installed by hand.

## Controllers

Any controller that Windows treats as an Xbox controller should work, on any USB port: plug it in and it is detected.

With several controllers, a row appears at the top of the window: click one to see its buttons and choose its profile. Press a button to see which one it is. Options has a switch for each, to leave it alone. Windows only has four places for Xbox controllers, real and virtual ones together: with more than two, choose PS4 as the controller seen by games. The gyroscope without Nexus works on one G7 Pro at a time.

DualShock 4, DualSense and DualSense Edge are read directly, by cable or Bluetooth, and can be seen by games as an Xbox 360 or a PS4 controller. With the PS4 one, the gyroscope and the touchpad go through as well. Close DS4Windows first, so that they do not both send the same buttons.

### Joy-Con

1. Click Connect Joy-Con.
2. Hold the small round button on the rail of each Joy-Con until its green lights run. The tool finds it and connects it.

The next times, any button of the Joy-Con is enough. If it was used with the console in between, do step 2 again. If nothing comes, remove it in the Bluetooth settings of Windows first: the tool only removes one that is asking to be paired again.

The two of them make one controller. One alone is held sideways. For two players with one each, turn on the switch in Options. Joy-Con 2 are not supported.

### Switch Pro Controller and PS3

The Pro Controller is read by cable, or over Bluetooth once added in the settings of Windows. Its buttons follow their place: the lower one is A for the game.

PS3 controllers need the [DsHidMini](https://github.com/nefarius/DsHidMini) driver, which the tool does not install. Their movements are not read.

### What has been tested

The wired G7 Pro (USB ID 3537:6700) has been tested on real hardware. PS4 support has been tested with a simulated controller. Several controllers at once have only been tested with simulated ones. PS5, Bluetooth, gyroscope aiming, trigger resistance and power off have only been tested against the documented formats. The same goes for the Pro Controller and PS3 controllers: nobody has tried them with this tool on real ones yet.

A real pair of Joy-Con has been used as one controller: connection in one click, buttons, movements in 3D and vibration.

The correction of stick drift has been tested with simulated worn sticks, not with a worn controller yet.

The gyroscope of the G7 Pro has been tested on the same controller. It is still recent, so tell me if a movement goes the wrong way.

Xbox controllers made by Microsoft have no gyroscope.

Steps 3 and 4 are for the G7 Pro. For the paddles of other controllers, see Rear buttons and paddles.

The colour of the Xbox button on the G7 Pro cannot be changed: no known command does it.

## Controller modes

**Completely hidden** hides the real controller, so games only see the virtual one. Every setting works. If the game was already running, unplug the controller and plug it back in once. Over Bluetooth, turn it off and on again.

**Simple** leaves the real controller alone and only adds what your rules send. Nothing to unplug, but stick, trigger and vibration settings do nothing, and a front button with a rule still sends itself. The game has to accept two controllers at once. PlayStation and Switch controllers over Bluetooth work better in the hidden mode: once the tool reads their movements, some games no longer understand them directly.

## Stick drift

Open Sticks and click Measure and correct. For each stick:

1. Let go of it for a second.
2. Push it to each side shown on the screen and let it snap back. A worn stick does not stop at the same place each time.
3. Turn it slowly all the way around, against the edge.

The tool then tells where the stick rests, how far apart its stops are, whether it trembles and whether a side stays short. Games get the real middle, the smallest dead zone that hides the wear, and the full range on every side.

The correction belongs to the controller, not to the profile. It is saved, and comes back each time this controller is connected. Joy-Con, PS4 and PS5 controllers over Bluetooth, and USB controllers that have a serial number are told apart, even two of the same model. The settings only keep a short code made from that number. A controller without one is known by its model.

The tool has to be started, in the completely hidden mode. If a stick moves on its own while the window is open, the tool offers to measure it. No setting can repair a stick that no longer says where it is.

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

## Rear buttons and paddles

Click Detect and follow the steps: let go of the controller for a second, then press each button twice when asked. The + next to it adds any other button, on the front or in the middle, up to eight.

During that time the tool listens to everything the controller says to the PC: keyboard keys, and each bit of its own messages. It leaves out what moves by itself, and keeps the bit that follows your presses. If an ordinary button moved with it, it asks for the real one to tell them apart. Afterwards it only listens to the part it needs, and remembers the buttons for this model.

Two cases can't be solved by a program on the PC:

- The paddle is a copy of A, B or another button made inside the controller. The PC receives A and nothing else. The tool says so.
- The paddle sends nothing at all, like those of the G7 Pro without a key in Nexus (step 3).

In both cases, give the paddle a function or a keyboard key with the app or the shortcut of the controller, then click Detect again. Each button needs its own.

The GameSir Tarantula Pro needs none of this on its cable, in PC mode: L4 and R4 are there as soon as it is plugged in, without giving them anything first. It only talks about them when asked, so the tool sends it the same request as GameSir Connect, which it forgets once unplugged. The messages of a real one were recorded by cable to check it. Its wireless receiver has not been tried.

Over Bluetooth, this controller passes itself off as a PS4 one and sends nothing at all for its paddles. No program can read them that way, so the tool asks for the cable.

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

The messages of the Switch controllers were understood thanks to the notes of [dekuNukem](https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering), and by reading [SDL](https://github.com/libsdl-org/SDL), [BetterJoy](https://github.com/Davidobot/BetterJoy) and [JoyShockLibrary](https://github.com/JibbSmart/JoyShockLibrary). The Joy-Con in 3D were made for this tool.

Reading the G7 Pro without Nexus is possible thanks to what [G7Bridge](https://github.com/link007113/G7Bridge) and [G7InputBridge](https://github.com/Rayekkk/G7InputBridge) found out about its messages.

The 3D controllers come from [3DControllerModels](https://github.com/CasperH2O/3DControllerModels) by CasperH2O (CC0). The PS5 one is based on [Playstation 5 DualSense](https://sketchfab.com/3d-models/playstation-5-dualsense-878c1f882808477ab81c2fe86d5a3936) by AHarmlessPotato, under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Both were simplified, cut into parts and recoloured for this tool.
