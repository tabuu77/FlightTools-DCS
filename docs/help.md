<!-- Text for the app's Help! tab. "# " starts a section (one per tab), "## " is a question, "- " and "1. " are lines.
     **bold** is the only other formatting. Keep it simple enough for a 6-year-old: short sentences, no jargon.
     When a button or a tab changes in the app, change it here too. -->

# Start here

## What is Flight Tools?
Flight Tools is a helper for DCS. It remembers your flights, types waypoints for you, and starts your other programs.

## What do I do first?
1. Start Flight Tools. If it asks to set up its DCS scripts, press **Yes**. They let Flight Tools talk to DCS.
2. Start DCS and go flying.
3. Look at the little light at the top right of Flight Tools. **Green** means it can see your flight. **Amber** means DCS is off or paused.

## The light stays amber while I'm flying
- If the top bar says **DCS scripts not set up**, close DCS, press **Set up** next to it, then start DCS again.
- Open the **Waypoints** tab. If it says the scripts are missing or old, close DCS and press **Install DCS scripts**. Then start DCS again.
- Some servers hide your aircraft from other programs. The waypoint bar may not work there.

## Can I make the boxes bigger or smaller?
Yes. Between two boxes there's a small grey bar. Drag it to make one side bigger and the other smaller. Double-click it to put them back. Flight Tools remembers your sizes.

# Logbook

## What is it?
It's your pilot diary. Every flight gets written down by itself: how long you flew, what you shot down, and how good your takeoffs and landings were.

## How do I use it?
1. Make sure the switch at the top right says **Recording**. Click it to turn it on or off.
2. Go flying. That's it!
3. Click a flight in the list to see what happened in it.

## What can I do with my flights?
- Click the **star** next to a flight you love. Starred flights can't be deleted by accident.
- **Export** saves your whole logbook to a file. Do this to keep a backup.
- **Import** puts flights back from that file. It never deletes anything.
- **Delete selected** throws away the flights you picked.

## My flight isn't there!
- Was the switch on **Recording**?
- Was Flight Tools open while you flew? It can only write when it's open.

# Kneeboard

## What is it?
It's a notepad on your leg in the cockpit. Flight Tools can put helpful guide pages on it.

## How do I use it?
1. Click a guide in the list. It shows up on the right so you can look at it.
2. Press **Install**.
3. Start a mission. Press **K** in the cockpit to see your kneeboard. Press **[** and **]** to turn the pages.

## I don't want it anymore
Press **Remove**. Only that guide goes away. Your other pages stay.

# Mods & Config

## What is it?
Mods are extra things people make for DCS, like new planes or paint jobs. Here you can turn them on and off like a light switch. You can also save your DCS controls here.

## How do I add a mod?
1. **Close DCS.**
2. Press **Add mod from zip** and pick the file you downloaded. If you already unpacked it, press **Add mod from folder**.
3. Switch the mod **on**.

## What about mods I already had?
They are listed under **Already in DCS**. They keep working. Press **Manage** if you want an on/off switch for one. Big mods take a while to copy, and the copy needs space on your drive.

## Something broke!
Switch the mod **off**. Flight Tools takes out only the files that mod added, and puts the old ones back.
If it says **Re-apply**, a DCS update put the old file back. Press it once.

## How do I save my controls?
Your controls are all the buttons and sticks you set up in DCS. Save them, and you'll never have to do that again!
1. **Close DCS.**
2. At the top right of this tab, press **Back up my setup**.
3. Save the file somewhere safe, like a **USB stick**. If you reinstall Windows, files on your C: drive can get erased.

It also saves your DCS options, views, kneeboards and your logbook.

## How do I get my controls back?
Do this on a new computer, or after you reinstall Windows.
1. Install DCS and Flight Tools.
2. Plug in **all** your sticks, throttles and pedals.
3. **Close DCS.**
4. Press **Restore my setup** and pick your saved file.
5. Start DCS and check your controls.

## It says a controller was not found!
Plug it in, close DCS, and press **Restore my setup** again. It has to be the **same kind** of stick you had before.

## Can it break my controls?
Your old controls are kept first, in a folder called **FlightTools-before-restore**. Keep your backup file until you've checked everything in DCS. Only restore files **you** made.

# Performance

## What is it?
It shows how hard your computer is working. It has four pages: **Live**, **Recorder and replay**, **My PC** and **VR**. The first three are only for looking, so you can't break anything there.

## Live
- The boxes at the top show the CPU, graphics card, memory, disk, network and **FPS in DCS** right now.
- The wiggly lines show the last minute.
- **FPS in DCS** is how smooth the game is. Bigger is better.
- If a number gets very high and stays there, your computer is working as hard as it can.

## Recorder: how do I find my stutters?
1. Open **Recorder and replay**.
2. Pick how often to write a line (**1 second** shows the most) and how long to record.
3. Press **Start recording**, then go fly. Or tick **Record every DCS session by itself**.
4. When you're done, pick the log under **Replay a log**.
5. Press **Play** to watch it like a time-lapse, or click a line under **Biggest stutters** to jump there. The orange line shows what everything was doing at that moment.

Logs are saved in **Documents\Flight Tools\Performance logs**. They are CSV files, so Excel opens them too.

## My PC
It shows what's inside your computer: processor, motherboard, each memory stick, graphics card, drives and screens. Press **Copy report** to paste it in Discord. Serial numbers are never in it.

## Why can't I see my live RAM timings or CPU temperature?
Reading those needs a special low-level driver. Great tools like CPU-Z come with one and do it really well, so use them when you want every last detail. Flight Tools keeps things simple and never installs a driver of its own. Instead, **My PC** shows the timings the memory maker rates the stick for, worked out from its part number.

## VR: My VR profiles
At the top of the VR page you can save your favourite mix under one name and switch with one click.
1. Pick the presets you want below (DCS, Link, Quad Views). The ones you picked light up.
2. Type a name, like **Quest cable** or **Air Link MP**, and press **Save current picks**.
3. Next time, close DCS and click the profile's button. Everything in it is set at once.

Click a profile, then **Delete profile** to remove it from the list. Deleting never changes your settings.

## VR: one-click DCS settings for your headset
1. Close DCS. Presets only work while DCS is closed, never while you're in the game.
2. Open **Performance**, then **VR**.
3. Pick a preset: **Smooth** (most frames), **Balanced** (a good start) or **Sharp** (clearest picture, needs a strong graphics card).
4. Start DCS and fly. Not happy? Close DCS and try another one.

The right side shows **Your DCS settings now**, read straight from DCS's own settings file.

Presets only change shadows, clouds, visibility, grass, trees, a few effects and VR pixel density. Textures, anti-aliasing and upscaling stay how you set them.

The first time you pick a preset, Flight Tools saves a copy of your own settings. **Restore my settings** puts that copy back exactly, so nothing is lost.

## VR: Quest Link and Air Link settings
If you fly with a Meta Quest, the **Meta Quest Link / Air Link** box sets the streaming settings people usually change in the Oculus Debug Tool.
- **Cable**: for a USB cable. A high, steady bitrate for the sharpest picture.
- **Air Link**: for Wi-Fi. Meta picks the bitrate so the picture doesn't break up.

Both also use a wider encode and quality sharpening. They take effect the next time you start Link. **Now** shows what's set at the moment. **Restore my Link settings** puts your own settings back exactly. Refresh rate and render resolution are still set in the Meta Horizon Link app.

## VR: Quad Views (sharp centre, lighter edges)
Quad Views Foveated is a free add-on. It draws the middle of your view sharp and the edges with less detail, so you get more frames. With eye tracking the sharp area follows your eyes; on headsets without it (like Quest 3) it's a fixed box in the middle.
1. If it isn't installed, press **Get Quad Views** and install it from its download page.
2. Come back and pick a size: **Wide** (hard to notice), **Balanced** (the add-on's own sizes) or **Fast** (biggest boost).
3. Start DCS in VR.

The sizes only apply to DCS. **Restore my Quad Views settings** puts your own settings file back exactly.

## VR: Check my VR setup
Press **Check my VR setup** to look for common things that affect DCS in VR: which OpenXR runtime is set, whether VR is on in DCS, Xbox Game Bar recording, the power plan, and add-ons like Quad Views. A green ✓ is fine, an orange **!** has a tip, a blue **i** is just so you know. It only looks; nothing is changed.

# Cleanup

## What is it?
Your computer does lots of little jobs you don't need while you fly. Cleanup can turn some of them off.

## Is it safe?
Yes. It only shows things from a safe list. Your virus protection and other safety stuff are never on it.

## How do I use it?
1. Tick the things you want to turn off. If you're not sure, leave it alone.
2. Press **Apply**. Windows asks if it's okay. Press **Yes**.

## I want everything back!
Press **Restore everything**. It all goes back to how it was. Do this **before** you uninstall Flight Tools.

# Launcher

## What is it?
One button that opens everything you need to fly, then starts DCS.

## How do I use it?
1. In the list, tick the programs you want to open. There's one column for VR and one for 2D (your normal screen).
2. Is yours missing? Press **Add a program**.
3. Press **Fly in VR** or **Fly 2D**.

## What are the CPU presets?
They tell your computer to pay more attention to DCS. Start DCS first, then click one. Click it again to turn it off. Flight Tools remembers your choice.

## What are the Clear buttons?
- **Shader caches:** press Clear if the picture looks strange or stutters after an update. Close DCS first. The next start takes longer, and that's normal.
- **Standby memory:** this can help computers with less memory. Most people never need it.

## My Quest won't connect!
Press **Force-close Meta Link**, then open the Meta Horizon Link app again.

## Can Flight Tools get out of the way while I fly?
Yes. Under **Window and tray** on the Launcher tab:
- **Show Flight Tools in the system tray:** a small icon next to the clock. Grey means waiting for DCS, green means logging a flight, red means the logbook is off. Right-click it to start DCS, switch logging, open Flight Tools or exit.
- **Hide while DCS runs:** Flight Tools goes to the tray when DCS starts and comes back when DCS closes. It keeps logging the whole time.
- **X button hides to the tray:** the X hides Flight Tools instead of closing it. Exit is in the tray icon's menu.

Keep Flight Tools running while you fly: it does the logging and keeps your CPU preset on DCS.

## My server log: get dcs.log from my own server
If you run your own DCS server, rented or at home, Flight Tools can fetch its **dcs.log** for you.
1. On the **Launcher** tab, press **Set up** under **My server log**.
2. Pick where your server is:
- **At home, on my network**: type the shared folder that holds dcs.log, like **\\SERVER\Saved Games\DCS.server\Logs**.
- **A VPS or Linux server**: server address, user name, the path to dcs.log, and your SSH private key file. It uses Windows' own SSH, so nothing extra to install.
- **A rented DCS host**: server address, user name, password and the path to dcs.log from your host's panel. Leave **Encrypted (FTPS)** ticked unless your host only has plain FTP.
3. Press **Save**, then **Get server log**. **Open** shows the newest one.

Logs are saved in **Documents\Flight Tools\Server logs**. Your password is locked with Windows' own encryption and only goes to your server.

# Waypoints

## What is it?
You pick spots on the map, and Flight Tools types them into your aircraft. No more pushing a hundred little buttons!

## How do I use it?
1. Sit in your aircraft and press **Ctrl + Shift + W**. A little bar shows up.
2. Press **F10** to open the big map.
3. Move the map so the white dot is on the spot you want. Press **Mark**.
4. Do that for every spot, in the order you want to fly them.
5. Press **F1** to go back to your cockpit.
6. Press **Route**. Then press **Route again**. The second press means "yes, I'm sure!"
7. **Hands off!** Don't touch anything until it says **Done**.

## What do the buttons on the bar do?
- **Mark:** save the spot under the white dot.
- **Undo:** take away the last spot.
- **Clear:** take away all the spots.
- **Route:** type the spots into your aircraft.
- **Stop:** stop typing right now.
- **Dot:** hide or show the white dot.
- **Append / Replace:** see the next question.
- **R / L:** only in the Chinook and the Kiowa. Pick the side you're sitting on.
- The **green square** moves the bar.

## Append or Replace?
- **Append** only adds your new spots, after the ones already in there. Use it when you want more spots while you're flying.
- **Replace** types all your spots again from the start.
- A new aircraft always gets all of them. The C-130J always gets a new route.

## Can I give a spot a name?
Yes! Type it in the little box on the bar **before** you press Mark.
- Chinook: up to 9 letters or numbers
- A-10C and A-10C II: up to 12 letters or numbers
- Kiowa and C-130J: up to 5
- Apache: up to 3
- Kiowa: letters only
- The F-16, F/A-18 and F-15E don't use names.

## Will it erase my old waypoints?
In most aircraft, **yes**. Route writes over them, starting with the first one. If you want your home base in there, **mark it first**. The A-10s keep the old ones.

## Does it remember my spots?
Yes. When you come back to the same server in the same aircraft, your spots are back in the list. Just press Route. Flight Tools has to be open.

## It typed the wrong thing!
1. Press **Stop**.
2. Did you bump a button while it was typing? Press **Route** twice to try again.
3. In the Hornet, put the **HSI** on the middle screen.
4. In the Kiowa, keep the new waypoint page on **UTM**.

## The bar won't show up!
- Press **Ctrl + Shift + W** again. You can pick different keys on the Waypoints tab. New keys work after you restart DCS.
- If the Waypoints tab says the scripts are missing or old, close DCS and press **Install DCS scripts**.

# Feedback

## What is this tab for?
To tell us when something is broken, or when you have an idea. We read every message.

## How do I send one?
1. Pick what it is: **Bug**, **Idea**, **Question** or **Other**.
2. Write what happened. Say which tab or aircraft, and what you expected.
3. If you want an answer, put your Discord name or email under **How can we reach you**. You can leave it empty.
4. Press **Send**. It says **Sent. Thank you!** when it worked.

## What gets sent?
Only what you see in the **Exactly what will be sent** box. If **Add my Flight Tools version...** is ticked, it also sends the app version, the aircraft you are in, and your Windows version. Untick it to send only your words.

## It says Not sent. What now?
Check your internet and try again in a minute. If you sent a lot of messages, wait an hour.

# Updates

## How do I get the newest version?
Flight Tools checks by itself. When there's a new one, the button at the top says **Update to** and a number. Press it, and say **Yes** when Windows asks.

## What's new in it?
Look at the **Update notes** tab.

## Is it safe?
Yes. Flight Tools checks that every update really comes from us before it opens it. It never installs anything until you press the button.

## Can I turn the checking off?
Yes. Untick **Auto** next to the button.

# Sending your logs

## Something isn't working. What do I send?
1. Open **Help!**.
2. Press **Get my logs** (bottom left).
3. A zip called **FlightTools-logs-** plus the date appears on your Desktop.
4. Drop it in Discord or attach it when you ask for help.

## What's in it?
Flight Tools' crash log (if it ever crashed), DCS's newest **dcs.log**, your newest server log (if you got one from the Launcher), and a small info file with the Flight Tools and Windows version. Your Windows user name is blanked out. Nothing is sent anywhere; you choose who gets the zip.

# Credits

## Who made Flight Tools?
Flight Tools for DCS is a free, open-source helper made by tabuu77. It's shared under the MIT licence.

## Pictures in the Apache kneeboard
The cockpit pictures in the AH-64D waypoint guide are screenshots taken in DCS World. The AH-64D cockpit and DCS World are © Eagle Dynamics. They're shown only to help players learn the buttons.

## DCS patch notes
The notes on the DCS patch notes page come from Eagle Dynamics' website.

## Other names
DCS World is a trademark of Eagle Dynamics. Flight Tools is not made by or connected to Eagle Dynamics.

# DCS patch notes

## What is this?
It shows what changed in the newest DCS updates. The notes come from ED's website (ED makes DCS).

## How do I see them?
1. Press **Load**. Flight Tools reads ED's changelog page and shows the full notes for the newest 3 updates.
2. Want to see pictures? Press **Open on ED's site** under an update. Your web browser opens ED's page.
3. Press **Load again** later to check for newer ones.

## Does it go online by itself?
No. It only goes to ED's website when you press **Load**. It sends nothing about you, just a normal web request.

## It says it couldn't read ED's page
- Check your internet.
- ED may have changed their page. Press **Open ED's changelog** to read it in your browser instead.
