# Material Lyrics

A live wallpaper for Windows and Mac that animates the lyrics of whatever Spotify is playing, in time with the song.

![Material Lyrics switching between its six styles](docs/demo.gif)

[Watch the sample video with sound](docs/demo.mp4) (made-up lyrics and beat)

- **Six animated styles.** Orbit and Bubbles are calm, Bounce and Tiles are medium, Banners and Tunnel are wild. "Auto" picks one for every line, going wilder as the song gets more energetic.
- **Colours from the cover.** Every song gets its own theme.
- **Moves with the beat** of the sound your computer is playing.
- **Gets out of the way.** Your normal wallpaper fades back in when the music stops, and drawing pauses while windows cover the desktop.
- **No Spotify login or API key.**

## Install

Download it from the [latest release](https://github.com/micro9854/material_lyrics/releases/latest). You need the Spotify desktop app.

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

Following the beat is off at first on a Mac, and styles are then picked by how fast the words come. To turn it on (macOS 13 or later), choose **Follow the beat** in the menu. macOS files access to system sound under Screen Recording, so it asks for that. The app ignores the picture.

## Good to know

- **Lyrics feel early or late?** Use "Lyrics earlier" or "Lyrics later" in the menu. Bluetooth headphones usually need "later".
- Lyrics are timed per line. The timing of words inside a line is estimated from syllables.
- Songs without timed lyrics show only their title.

## Privacy

- The song's title, artist, album and length are sent to [lrclib.net](https://lrclib.net) to find lyrics. Found lyrics are kept on your computer.
- On a Mac, the cover is downloaded from the address Spotify gives. On Windows it comes from Windows itself.
- Sound is analysed in memory to find the beat. It is never recorded or sent, and the microphone is not used.

## Build it yourself

- **Windows:** run `windows\build.ps1`. It uses the compiler that ships with Windows.
- **Mac:** run `bash mac/build.sh`. It needs Xcode or its command line tools.
- **Sample video:** run `docs\make-video.ps1` on Windows.

The styles are in `windows/src/Motion.cs` and `mac/web/engine.js`.

Material Lyrics is not affiliated with Spotify or Google.
