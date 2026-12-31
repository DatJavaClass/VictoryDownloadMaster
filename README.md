# Victory Download Master

One link goes in, one sorted file comes out. VDM splits a download into several streams, puts it back together and files it in the right folder. No browser hiding inside, either.

![The VDM queue](docs/queue.png)

This is Alpha 0.03 "Testing". Is it an alpha? Yes. Are there bugs? You bet. If you find one, open an issue and say which site it was.

## Install

VDM runs on 64-bit Windows. It was built and tested on Windows 11.

1. Get VDM-Setup.exe from the Releases page.
2. Run it. Windows will warn you, because VDM is in its alpha phase and the installer isn't signed yet. Press More info, then Run anyway.
3. VDM opens and walks you through adding its extension to Chrome. That part takes about two minutes.

It installs for your account only and doesn't ask for an administrator. To remove it, use Installed apps in Windows Settings. Your browser gets its downloads back, and the files you downloaded stay put. Then press Remove on the extension in chrome://extensions, since Chrome won't let a program do that for you.

## Adding the extension

Chrome won't let a program add an extension for you, so this part is by hand. VDM shows the same steps after it installs, with buttons that copy the address and the folder. Closed that window? Settings, Browser Tools, Show me how.

1. Open Chrome, paste chrome://extensions in the address bar and press Enter. In Edge it's edge://extensions.
2. Turn on Developer mode. It's a switch on that page, top right in Chrome.
3. Press Load unpacked.
4. Paste the folder into the Folder box and press Select Folder. It's the Chrome Extension folder next to VDM.exe, normally %LOCALAPPDATA%\Programs\Victory Download Master\Chrome Extension.

The VDM window says Connected when it worked. Keep that folder where it is, since the browser reads the extension from there each time it starts.

## Roadmap

1. Cloud saves, starting with Google Drive.
2. A website grabber and a media grabber. The media grabber will only take unprotected files.
3. Refined download catching.
4. Automatic extension installation.

Signing the installer, plus Linux and macOS versions, are planned way down the road. They're not on the list yet.

## Building it yourself

You need the .NET 10 SDK. Run Build.ps1 in PowerShell, and the Build folder ends up with VDM and its installer. The tests run with dotnet test.

## License

MIT, see LICENSE. Made by DatJavaClass.

That's the project page. Everything below the line is the guide that comes built into VDM.

---

# The built-in guide

## Adding a download

Press the plus and paste a link. Got more than one? One per line. The minus removes the selected job, and it never deletes a finished file.

## The queue

A star means it's downloading. A number is its place in line, and you can drag the number to change it. Move 5 to 1 and it goes next, while the rest drop down a spot. Alt and an arrow key does the same.

Pause all stops everything until you press Resume all. Clear queue empties the finished and waiting ones, and leaves the stars alone. Your finished files stay where they are.

## Your browser

The Chrome Extension hands your downloads to VDM. If VDM can't get the file, your browser finishes the job like it always did. You don't lose a download either way.

Some sites make the file on the spot, so there's no link to hand over. Your browser fetches those. VDM still puts them in the queue, lets you pause or cancel them, and files them when they land. Curious why one stayed with Chrome? The VDM button lists your last five downloads and says why.

Got a new version? Run the new Setup and it updates the old one. The extension reloads itself after that, or press its reload arrow in chrome://extensions. Refresh any page that was already open.

Two things need a hand from you. Incognito is off until you turn on Allow in Incognito for the extension. And the download button in Chrome's PDF viewer never tells anyone what it saved, so press the VDM button and pick Send this file to VDM.

Hold Alt and click a link or a picture to send it to VDM. Hold Delete while you click to leave it with the browser. Settings can change both keys. Already using another download manager? Turn off its browser extension first, or they'll both reach for the same file.

## Queuesembler

Off until you switch it on. Open a page full of pictures, press the VDM button in Chrome and choose Build a queue on this page. Click the pictures you want and VDM looks for the original behind each one. If all it finds is a smaller copy, it says so and you pick: keep it or skip it. Then send the lot.

DeviantArt only hands out originals when you're signed in and the artist allows the download.

## VDM Repair

Browser acting up? Run VDM Repair.exe. Reconnect rebuilds the link to VDM. Hand back gives every download to the browser again. It sits next to VDM.exe, and Modify under Installed apps opens it too.

## Where files go

PDFs land in Documents \ PDF, installers in Programs \ EXE, and so on, all inside your Downloads folder. If VDM meets a type it doesn't know, it asks. "Always" makes a rule. "Just this once" doesn't.

Want one file on your desktop? Send it there. The next download goes right back to its normal folder. Only Save Locations in Settings, or an "Always" answer, can change that.

## Pause and resume

A paused download keeps what it has, even after a restart. Before it continues, VDM checks that the file on the server is still the same one. If it isn't, or the server can't prove it, VDM offers to start over. It won't stitch two different files together.

## Duplicates

The first time a name repeats, VDM asks what you want. Yes keeps every copy: File, File(2), File(3). No replaces the old file, which goes to the Recycle Bin after the new one is complete.

## Settings

Every change shows up in a list at the bottom. Made a mistake? Delete that line. Nothing happens until you press Apply.

## The tray

Closing the window doesn't stop your downloads. VDM stays in the tray. Right-click the dice to exit, and unfinished downloads pick up again next time.
