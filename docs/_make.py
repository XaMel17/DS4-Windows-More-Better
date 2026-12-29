# Writes index.html, playstation.html, switch.html and phone.html from _page.html, and library.html from _library.html.
# After a change here, in one of these two or in library/list.json: python _make.py
import html, json, os, re

here = os.path.dirname(os.path.abspath(__file__))
CODE = 'https://github.com/XaMel17/DS4-Windows-More-Better'
SITE = 'https://xamel17.github.io/DS4-Windows-More-Better/'

# name of the tab: (title, text, section of the README, text of the link, picture, what it shows)
RADIAL = ('Radial menu', 'Eight more actions behind one button',
          'Hold a button and a wheel shows up over the game. The stick chooses, and each choice sends the buttons or the keys you want.',
          'radial-menu', 'How the radial menu works', 'radial', 'The radial menu and its choices')
DRIFT = ('Stick drift', 'A stick that moves on its own, corrected',
         'A few movements show where the stick rests, how far it still goes and whether it trembles. The tool corrects it and remembers it for that controller.',
         'stick-drift', 'How the measure works', 'drift', 'A worn stick measured and corrected, from 16% to 0%')
KEYS = ('Keyboard and mouse', 'The keyboard and the mouse as a controller',
        'For a game that only takes a controller, or a second player without one. The keys are ready, and F8 switches in the middle of a game.',
        'keyboard-and-mouse', "What it can and can't do", 'keys', 'Which key is which button of the controller')
TEST = ('Test and health', 'Know what your controller is worth',
        'A page tests every button, stick, trigger and motor. Then the tool keeps count over the months: presses, time played, contacts that press twice, sticks that wear out.',
        'test-of-the-controller', 'What the test shows', 'test', 'The page that tests a controller, with the tested buttons lit up')


def phone(shows):
    return ('Phone', 'A phone becomes a controller',
            'Scan a code and play, with nothing to install. For a friend without a controller, for eight more buttons next to yours, or as the mouse and the keyboard of the PC.',
            'phone-as-a-controller', 'How to connect a phone', 'phone', 'The code to scan, and ' + shows + ' shown on a phone')


def pair(who):
    return ('Two as one', 'Two controllers, one player',
            'A friend helps you with a second controller, or you hold one in each hand. The game sees only one, and each keeps its own profile.',
            'two-controllers-one-player', 'How two play as one', 'pair', who + ' that play as one controller')


FAMILIES = {
    'xbox': {
        'file': 'index.html', 'address': '', 'name': 'Xbox', 'bar': '#0E1013',
        'short': 'Xbox 360, One and Series, GameSir G7 Pro and Tarantula Pro',
        'title': 'DS4 Windows More Better: turbo and macros for Xbox controllers',
        'description': 'Free tool for Windows: turbo, macros, rear buttons, stick drift correction and vibration in the triggers, for Xbox and GameSir controllers. PS4, PS5, Joy-Con too.',
        'h1': 'Turbo, macros and vibration for your Xbox controller',
        'lead': 'A free tool for Windows. It listens to your Xbox or GameSir controller, applies your settings, and gives the result to the game. PlayStation and Switch controllers work too.',
        'told': 'Plug in a controller and press a button: it lights up here too.',
        'which': 'Xbox and GameSir controllers',
        'rows': [('Xbox 360, One, Series', 'Yes', 'Yes', 'Vibration in the triggers when they have motors. The same goes for any controller that Windows takes for an Xbox one'),
                 ('GameSir G7 Pro (Xbox)', 'Yes', 'Yes', 'Four rear buttons, gyroscope and vibration in the triggers, by cable'),
                 ('GameSir Tarantula Pro', 'Yes', 'Yes', 'Paddles, by cable'),
                 ('Any other brand', 'Yes', 'Yes', 'More than 870 are known. The others show their buttons to the tool once')],
        'tested': 'The tool was made with a real G7 Pro, by cable then over Bluetooth. Not all the others have been tried yet.',
        'second': 'Plug in the controller',
        'how': 'It is detected on any USB port, or over Bluetooth. Click one of its buttons in the window and choose what it does.',
        'functions': [
            ('Turbo and macros', 'Turbo, macros and remaps on any button',
             'Click a button on the drawing and choose what it does. Macros are recorded on the controller, sticks included. Short, long and double presses can each do something else, and so can the rear buttons and paddles.',
             'macros', 'How macros work', 'controller', 'An Xbox controller, with what each button does written next to it'),
            ('Vibration', 'Feel the shots in the trigger you hold',
             "The tool uses the motors of the triggers: shots under your finger, explosions in the grips. It can also turn the sound of the game into vibration, even when the game has none.",
             'vibration-in-the-triggers', 'How the triggers vibrate', 'sound', 'The settings of the vibration, in the triggers and from the sound of the game'),
            RADIAL,
            ('Ready-made settings', 'Sticks and triggers set in one click',
             'Precise aim, quick, small movements, worn stick. Quick shot or pedal for a trigger. Start from one of them, then drag the curve with the mouse if you want more.',
             'ready-made-settings', 'What each one does', 'sticks', 'The settings of the sticks, with their response curves'),
            DRIFT,
            ('Gyroscope', 'Aim by moving the GameSir G7 Pro',
             'As a mouse, as the right stick or as a steering wheel, without GameSir Nexus. One minute on a table and the view no longer turns on its own. The controllers made by Microsoft have no gyroscope.',
             'gyroscope-of-the-g7-pro', 'About the gyroscope of the G7 Pro', 'motion', 'An Xbox controller in 3D that follows the one in your hands'),
            phone('the Xbox controller'), pair('A G7 Pro and an Xbox controller'), KEYS, TEST],
    },
    'playstation': {
        'file': 'playstation.html', 'address': 'playstation.html', 'name': 'PlayStation', 'bar': '#0A1020',
        'short': 'DualShock 4, DualSense and DualSense Edge',
        'title': 'DS4 Windows More Better: PS4 and PS5 controllers on PC',
        'description': 'Free tool for Windows: turbo, macros, gyroscope, touchpad, light bar and resistance of the triggers, for the DualShock 4 and the DualSense, by cable or Bluetooth.',
        'h1': 'Turbo, macros and gyroscope for your PS4 or PS5 controller',
        'lead': 'A free tool for Windows. It reads a DualShock 4 or a DualSense by cable or Bluetooth, applies your settings, and gives the result to the game. Even to a game made for Xbox controllers.',
        'told': 'Plug in your controller and press a button: it lights up here too.',
        'which': 'PlayStation controllers',
        'rows': [('DualShock 4', 'Yes', 'Yes', 'Gyroscope, touchpad, light bar'),
                 ('DualSense, DualSense Edge', 'Yes', 'Yes', 'Gyroscope, touchpad, light bar, resistance of the triggers'),
                 ('PS3', 'Yes', 'Not tried', 'With the DsHidMini driver, without its movements')],
        'tested': 'These have been tested with simulated controllers, not with real ones yet.',
        'second': 'Connect the controller',
        'how': 'By cable, or over Bluetooth once added in the settings of Windows. Close DS4Windows first, so that they do not both send the same buttons.',
        'functions': [
            ('Turbo and macros', 'Turbo, macros and remaps on any button',
             'Click a button on the drawing and choose what it does, the touchpad too. Macros are recorded on the controller, sticks included. Short, long and double presses can each do something else.',
             'macros', 'How macros work', 'controller', 'A PlayStation controller, with what each button does written next to it'),
            ('Gyroscope and touchpad', 'Aim by moving the controller',
             'The gyroscope works as a mouse, a stick or a steering wheel. One minute on a table and the view no longer turns on its own. The touchpad can be a mouse, a stick or the whole screen, and its swipes can be buttons. A game that sees a PS4 or PS5 controller receives both as they are.',
             'ps4-and-ps5', 'What games can see', 'motion', 'A DualSense in 3D that follows the one in your hands'),
            ('PS5 triggers', 'Triggers that push back',
             'Stiff, with a click, or shaking: choose the resistance of each DualSense trigger and its force. Each profile keeps its own.',
             'your-controllers', 'Everything about your controllers', 'triggers', 'The settings of the two triggers, with their resistance'),
            ('Light bar', 'The light bar in your colour',
             'One colour for each profile, a rainbow, or the level of the battery. Red flashes tell when it is low.',
             'your-controllers', 'Everything about your controllers', 'light', 'The colours of the light bar and the alert of the battery'),
            RADIAL,
            ('Ready-made settings', 'Sticks and triggers set in one click',
             'Precise aim, quick, small movements, worn stick. Quick shot or pedal for a trigger. Start from one of them, then drag the curve with the mouse if you want more.',
             'ready-made-settings', 'What each one does', 'sticks', 'The settings of the sticks, with their response curves'),
            DRIFT,
            ('Vibration', "Feel the shots, even when the game doesn't vibrate",
             'The tool turns the sound of the game into vibration: explosions, shots and engines. Only the game is heard, not your music.',
             'feel-the-sound-of-the-game', 'How the sound is felt', 'sound', 'The settings of the vibration made from the sound of the game'),
            phone('the PlayStation controller'), pair('A DualSense and a DualShock 4'), KEYS, TEST],
    },
    'switch': {
        'file': 'switch.html', 'address': 'switch.html', 'name': 'Switch', 'bar': '#1E1E1E',
        'short': 'Joy-Con, together or one each, and Switch Pro Controller',
        'title': 'DS4 Windows More Better: Joy-Con on PC in one click',
        'description': 'Free tool for Windows: Joy-Con over Bluetooth in one click, with turbo, macros, movements, vibration and stick drift correction. Switch Pro Controller too.',
        'h1': 'Your Joy-Con on PC, connected in one click',
        'lead': 'A free tool for Windows. It finds your Joy-Con over Bluetooth, adds turbo, macros and movements, and gives the game one ordinary controller. The Switch Pro Controller works too.',
        'told': 'Press a button of a controller already connected: it lights up here too.',
        'which': 'Switch controllers',
        'rows': [('Two Joy-Con', 'No', 'Yes', 'Connected from the tool with one button. One controller together, with movements and vibration'),
                 ('One Joy-Con', 'No', 'Yes', 'Held sideways, for one player each'),
                 ('Switch Pro Controller', 'Yes', 'Yes', 'Gyroscope'),
                 ('Joy-Con 2', 'No', 'No', 'Not supported')],
        'tested': 'A real pair of Joy-Con has been used, but no real Pro Controller yet.',
        'second': 'Click Connect Joy-Con',
        'how': 'Hold the small round button on the rail of each one until its green lights run. The tool finds it and connects it. The next times, any button is enough.',
        'functions': [
            ('One click', 'Connected without the settings of Windows',
             'Click Connect, hold the small button on the rail of each Joy-Con, and play. The next times, any button brings them back.',
             'joy-con', 'How to connect them', 'connect', 'The tool that looks for the second Joy-Con while the first is ready'),
            ('Turbo and macros', 'Turbo, macros and remaps on any button',
             'Click a button on the drawing and choose what it does, the small ones on the rail too. Macros are recorded on the controller, sticks included. Short, long and double presses can each do something else.',
             'macros', 'How macros work', 'controller', 'Two Joy-Con, with what each button does written next to it'),
            ('One Joy-Con each', 'One pair, two players',
             'Turn on one switch and each Joy-Con is a controller of its own, held sideways, with its own profile.',
             'joy-con', 'More about Joy-Con', 'apart', 'A Joy-Con held sideways and its buttons'),
            ('Movements', 'Aim by moving your hands',
             'As a mouse, as the right stick or as a steering wheel. One minute on a table and the view no longer turns on its own. Emulators can receive the movements too.',
             'movements', 'What the movements can do', 'motion', 'Two Joy-Con in 3D that follow the ones in your hands'),
            RADIAL,
            ('Ready-made settings', 'Sticks set in one click',
             'Precise aim, quick, small movements, worn stick. Start from one of them, then drag the curve with the mouse if you want more.',
             'ready-made-settings', 'What each one does', 'sticks', 'The settings of the sticks, with their response curves'),
            DRIFT,
            ('Vibration', "Feel the shots, even when the game doesn't vibrate",
             'The tool turns the sound of the game into vibration: explosions, shots and engines. Only the game is heard, not your music.',
             'feel-the-sound-of-the-game', 'How the sound is felt', 'sound', 'The settings of the vibration made from the sound of the game'),
            phone('eight big buttons'), pair('Two Joy-Con and a Switch Pro Controller'), KEYS, TEST],
    },
    'phone': {
        'file': 'phone.html', 'address': 'phone.html', 'name': 'Phone', 'bar': '#131110',
        'short': 'Any phone with a browser, over your Wi-Fi',
        'title': 'DS4 Windows More Better: your phone as a PC controller',
        'description': 'Free tool for Windows: scan a code and your phone becomes a controller for PC games, eight more buttons, or the mouse and keyboard of the PC. Nothing to install.',
        'h1': 'Your phone as a controller for PC games',
        'lead': 'A free tool for Windows. Scan a code with your phone and play, with nothing to install on it. It is a whole controller for a friend, eight more buttons next to yours, or the mouse and the keyboard of the PC.',
        'told': 'Touch the phone, or press a button of a controller plugged in: the game receives it.',
        'which': 'Phones',
        'rows': [('Android', 'Wi-Fi', 'Yes', 'Vibration needs Chrome. Firefox does not let a page vibrate'),
                 ('iPhone', 'Wi-Fi', 'No', 'No page can make it vibrate: its speaker hums and the edges of its screen light up instead')],
        'heads': ('Phone', 'Link', 'Vibration'),
        'last': ('Real controllers', 'Cable, Bluetooth', 'Yes', 'Xbox, PlayStation and Switch ones, next to the phone or together with it'),
        'tested': 'Several real phones have connected at the same time, and the gyroscope works on a real Android phone. The vibration and the places of the buttons have only been tested in browsers on a PC so far.',
        'second': 'Scan the code',
        'how': 'Put the phone on the same Wi-Fi as the PC. In the Controllers tab, turn on "Phone as a controller", click Allow the first time, then point the camera of the phone at the code.',
        'functions': [
            ('Scan and play', 'Nothing to install on the phone',
             'The page opens in its browser. What you play goes from the phone to the PC, never through the internet, and there is no account. The code holds a key, so only those who scanned it can play.',
             'phone-as-a-controller', 'How to connect a phone', 'code', 'The code to scan in the tool, and the controller shown on the phone'),
            ('Eight buttons', 'Eight big buttons next to your controller',
             'Lay the phone beside you and give each button a macro, a turbo, a key or a radial menu. The phone shows the name you gave them.',
             'phone-as-a-controller', 'How to fill these buttons', 'eight', 'Eight buttons with names such as Reload and Medkit, in the tool and on the phone'),
            ('Mouse and keyboard', 'The PC from your sofa',
             'Slide a finger to move the pointer, tap to click, and type with the keyboard of the phone. The keys for the volume and the music are there too. Off until you allow it on the PC.',
             'phone-as-a-controller', 'How to use it', 'desk', 'The phone as a touchpad with keys, next to the switch that allows it'),
            ('Xbox or PlayStation', 'It takes the shape you choose',
             'Choose what games see: Xbox 360, PS4 or PS5. The phone and the drawing in the tool change at once, with the right symbols and a touchpad to press.',
             'phone-as-a-controller', 'More about phones', 'shape', 'A phone with the PlayStation symbols, and the same shape in the tool'),
            ('Gyroscope', 'Turn the phone to aim',
             'Its movements can aim with the right stick, move the mouse or steer like a wheel. A phone in three dimensions follows yours in the tool. If a browser blocks the sensors, the phone says so and shows what to touch.',
             'phone-as-a-controller', 'How to turn it on', 'motion', 'The movements of the phone shown in three dimensions in the tool'),
            ('Your layout', 'Buttons where your thumbs are',
             'Drag a button to move it, pinch it to make it bigger or smaller. Each phone keeps its own places.',
             'phone-as-a-controller', 'How to move the buttons', 'edit', 'The buttons of the phone being moved and resized'),
            ('Vibration', 'Feel the game in the phone',
             'An Android phone vibrates with the game, in Chrome. An iPhone does not let a page do that, so its speaker hums and the edges of its screen light up instead.',
             'phone-as-a-controller', 'What each phone can do', 'shake', 'The settings of the vibration, and a phone whose edges light up'),
            ('Several players', 'Up to four phones at once',
             'Each one is a controller of its own, with its own profile. Enough for a party game when nobody brought a controller.',
             'two-controllers-one-player', 'How several controllers work', 'several', 'Four phones connected to the tool, one line each'),
            pair('A phone and a G7 Pro'),
            ('Turbo and macros', 'Turbo, macros and remaps on any button',
             'A button of the phone can do what those of a real controller do: turbo, a macro, another button, a key. Short, long and double presses can each do something else.',
             'macros', 'How macros work', 'controller', 'The buttons of the phone, with what each one does written next to it'),
            RADIAL],
    },
}


def article(family, f):
    name, title, text, section, link, picture, shows = f
    return f'''        <article data-name="{name}">
          <h3>{title}</h3>
          <p>{text}</p>
          <a href="{CODE}#{section}">{link}</a>
          <img src="img/{family}/{picture}.webp" width="1664" height="1202" loading="lazy" alt="{shows}">
        </article>'''


page = open(os.path.join(here, '_page.html'), encoding='utf-8').read()
for family, f in FAMILIES.items():
    values = dict(f, family=family, site=SITE, code=CODE, guide=CODE + '#')
    values['pad'] = open(os.path.join(here, 'img', family, 'pad.svg'), encoding='utf-8').read().strip()
    values['families'] = ''.join('<a href="%s"%s>%s</a>' % (o['file'], ' aria-current="page"' if k == family else '', o['name']) for k, o in FAMILIES.items())
    values['functions'] = '\n'.join(article(family, x) for x in f['functions'])
    last = f.get('last', ('Phone', 'No', '<span class="wifi">Wi-Fi</span>', 'A whole controller on its screen, eight big buttons to fill as you like, or a mouse and a keyboard'))
    values['rows'] = '\n'.join('        <tr><th>%s</th><td>%s</td><td>%s</td><td>%s</td></tr>' % r for r in f['rows'] + [last])
    values['heads'] = ''.join('<th>%s</th>' % h for h in f.get('heads', ('Controller', 'Cable', 'Bluetooth')))
    values['others'] = '\n'.join(
        f'      <a class="{k}" href="{o["file"]}"><img src="img/{k}/pad.svg" width="150" height="150" loading="lazy" alt=""><div><h3>{o["name"]}</h3><p>{o["short"]}</p><span>See this page</span></div></a>'
        for k, o in FAMILIES.items() if k != family)
    text = re.sub(r'\{([a-z]\w*)\}', lambda m: values[m.group(1)], page)
    text = re.sub(r'<p.*?</p>', lambda m: re.sub('Joy-Con|Wi-Fi', r'<span class="whole">\g<0></span>', m.group()), text)
    with open(os.path.join(here, f['file']), 'w', encoding='utf-8', newline='\n') as out:
        out.write(text)
    print(f['file'], len(text))


def book(b):
    text = {k: html.escape(str(b[k])) for k in ('id', 'game', 'name', 'about', 'by')}
    return '    <article class="book" id="p-{id}"><div><h2>{game}</h2><p>{name}</p><small>by {by}</small></div><p class="about">{about}</p></article>'.format(**text)


books = json.load(open(os.path.join(here, 'library', 'list.json'), encoding='utf-8'))['profiles']
# What the players made comes first, like in library.js.
books.sort(key=lambda b: -int(b['id']) if b['id'].isdigit() else 0)
values = {
    'title': 'Library of profiles: DS4 Windows More Better',
    'description': 'Controller profiles ready for PC games, made by players: Minecraft Java, The Sims 4, racing, shooters and more. Added in one click, or with a code.',
    'site': SITE, 'code': CODE, 'guide': CODE + '#',
    'families': ''.join('<a href="%s">%s</a>' % (o['file'], o['name']) for o in FAMILIES.values()),
    'books': '\n'.join(book(b) for b in books),
}
page = open(os.path.join(here, '_library.html'), encoding='utf-8').read()
with open(os.path.join(here, 'library.html'), 'w', encoding='utf-8', newline='\n') as out:
    out.write(re.sub(r'\{([a-z]\w*)\}', lambda m: values[m.group(1)], page))
print('library.html', len(books), 'profiles')
