# Material Lyrics

A live wallpaper for Windows and Mac that animates the lyrics of whatever Spotify is playing, in time with the song.

![Material Lyrics switching between styles](docs/demo.gif)

[Watch the sample video with sound](docs/demo.mp4) (made-up lyrics and beat, recorded with version 1.0, so without the newest styles and reactions)

- **Eight animated styles.** Orbit and Bubbles are calm, Bounce, Tiles and Fly-through are medium, Banners, Tunnel and Poster are wild. "Auto" picks one for every line, going wilder as the song gets more energetic.
- **Reacts to the words.** Sing about flashing lights and the screen flashes; "time" brings up a racing clock, "stop" freezes everything, and hundreds of other words have their own effect or stickers, in English, Arabic and some French. Every other word still gives the scene a kick.
- **Waits for long notes.** When the singer holds a word, it stays and stretches ("tiiiime") and the next words wait. This listens to the sound your computer plays, so a held instrument can sometimes fool it.
- **Colours from the cover.** Every song gets its own theme.
- **Moves with the beat** of the sound your computer is playing.
- **Gets out of the way.** Your normal wallpaper fades back in when the music stops, and drawing pauses while windows cover the desktop.
- **No Spotify login or API key.**

## Install

Download it from the [latest release](https://github.com/micro9854/material_lyrics/releases/latest). You need the Spotify desktop app, or on Windows Spotify's web player in a browser.

### Windows

Windows 10 (1809 or later) or 11, 64-bit.

1. Download and open `MaterialLyrics.exe`. There is nothing to install.
2. The app isn't code-signed, so Windows may warn about an unknown publisher. If you trust it, choose **More info > Run anyway**.
3. Play a song. Right-click the pink **L** in the tray for styles, lyric timing and Exit.

### Mac

macOS 12 or later, Apple Silicon or Intel. **This version is new and hasn't been tried with Spotify on a real Mac yet**, so please [report problems](https://github.com/micro9854/material_lyrics/issues).

1. Download and unzip `MaterialLyrics-mac.zip`, then move **Material Lyrics** to Applications.
2. The app isn't notarized by Apple, so macOS blocks it the first time. If you trust it, open **System Settings > Privacy & Security** and choose **Open Anyway**.
3. Play a song and allow Material Lyrics to control Spotify. It only asks which song is playing and how far along it is.
4. Use the music note in the menu bar for styles, lyric timing and Quit.

Following the beat is off at first on a Mac, and styles are then picked by how fast the words come and long notes are not followed. To turn it on (macOS 13 or later), choose **Follow the beat** in the menu. macOS files access to system sound under Screen Recording, so it asks for that. The app ignores the picture.

## Spotify in a browser (Windows)

Play a song on [open.spotify.com](https://open.spotify.com) and the wallpaper follows it like the app. Two things to know:

- It recognises Spotify by the name of its tab, so have that tab in front when you press play for the first time. After that you can switch tabs or minimize the browser.
- If the desktop app and the browser are both playing, the app wins.

On a Mac only the Spotify app works, because macOS doesn't let apps read what a browser is playing.

## Good to know

- **Flashing:** words like "flashing" and "lightning" flash the screen up to twice a second. If you are sensitive to flashing light, turn off **React to the words** in the menu.
- **Lyrics feel early or late?** Use "Lyrics earlier" or "Lyrics later" in the menu. Bluetooth headphones usually need "later".
- Lyrics are timed per line. The timing of words inside a line is estimated from syllables, and in slow lines each word also waits for the voice, as well as it can be heard over the music.
- Songs without timed lyrics show only their title.

## Privacy

- The song's title, artist, album and length are sent to [lrclib.net](https://lrclib.net) to find lyrics. Found lyrics are kept on your computer.
- On a Mac, the cover is downloaded from the address Spotify gives. On Windows it comes from Windows itself.
- Sound is analysed in memory to find the beat. It is never recorded or sent, and the microphone is not used.

## Build it yourself

- **Windows:** run `windows\build.ps1`. It uses the compiler that ships with Windows.
- **Mac:** run `bash mac/build.sh`. It needs Xcode or its command line tools.
- **Sample video:** run `docs\make-video.ps1` on Windows.

The styles are in `windows/src/Motion.cs` and `Motion2.cs`, and the words that trigger reactions are in `words.txt`, shared by both versions. The effects are in `windows/src/React.cs`, and `windows/src/Voice.cs` listens for held notes. The Mac version draws everything in `mac/web/engine.js`.

Material Lyrics is not affiliated with Spotify or Google.
