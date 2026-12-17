# TaskWave

> # ✨ [TranslucentTB](https://github.com/TranslucentTB/TranslucentTB) is highly recommended! ✨
> Set it to **Clear** to see TaskWave in all its glory behind your taskbar.

An audio visualizer that lives behind the Windows taskbar.

A silly idea I had years ago, finally turned into real code.

## Download

Get `TaskWave-Setup-<version>.exe` from the [releases](https://github.com/PanConKisu/TaskWave/releases)
page and run it. It installs into `C:\Program Files\Kiisum!\TaskWave` and already includes .NET.
There is also a portable zip that needs no installation.

The installer is not code-signed, so Windows SmartScreen may warn you: **More info → Run anyway**.

## Usage

Open TaskWave. A tray icon appears:

- **Left click:** settings
- **Right click:** pause or exit

The settings window only shows the options that apply to the selected style and color mode. Right click a slider to reset it.
Colors can be semi-transparent (Opacity in the color picker). The tray icon can be colorful, white or black.

**Priority mode** keeps TaskWave drawing at all times: it never sleeps, ignores fullscreen apps and taskbar
changes from tools like Windhawk, and asks Windows not to throttle it. It uses a bit more CPU.

**Visual delay** holds the visuals back so they line up with what you hear. Wireless headphones and speakers
(Bluetooth or a USB dongle) play sound later than Windows hands it over, so the visuals can land early. Play
something with a clear beat and raise the delay until they match. Wired speakers usually need none.

**Detect delay…** measures it for you: pause your music, press Start and tap Space (or click the box) on
every click you hear. TaskWave compares your taps with when each click left Windows and sets the delay.
Most people tap a little ahead of a steady beat, so it adds 20 ms to make up for that. The result is still
an estimate, so fine-tune it with the slider if the visuals look early or late.

**Glow** adds a soft light around the visualizer that gets brighter when the song is strong and pulses on
the beat. It is off by default. **Glow spill** sets how far the glow (and the background's glow) can rise
above the taskbar. It is drawn over your windows without blocking clicks, and Off keeps it inside the
taskbar. **Glow sensitivity** (0-300%, 100% is normal) sets how strong the song has to be for the glow
(and the background's glow) to light up: higher reacts to quieter parts, lower saves it for the loudest
ones.

**Brightness** darkens (below 100%) or lightens (above 100%) the visualizer's colors. The background has
its own **Background brightness** for the tiles, running bars and glow; its floor stays dark either way.

**Punch** makes the visualizer thicker and brighter when the sound is powerful: lines and waveforms get
wider, bars close their gaps, and colors lighten on loud beats. Off keeps it the same size all the time.

**Bass flash** makes every kick drum flash: the visualizer gets thicker, lighter and fully opaque for a
moment (and its glow bursts if Glow is on), and the background flashes light across the whole taskbar in
its own colors, with a brighter ripple and glow. It fades in about a quarter of a second. The music style's
**Lows** setting scales it too. It goes up to 300% for a stronger, longer flash, and below 0 it turns
around so every kick briefly darkens the visualizer and the background instead (down to -300%). Off
turns it off.

**Music style** changes how much each range of frequencies counts, for the visualizer and the background:

| Style | Lows | Mids | Highs |
| --- | --- | --- | --- |
| Balanced | Normal | Normal | Normal |
| EDM | Normal | Lower | Higher |
| Pop | Normal | A bit lower | A bit higher |
| Rock | A bit lower | Higher | Normal |
| Hip-hop | Higher | Lower | Normal |
| Acoustic / classical | Lower | Higher | A bit lower |
| Custom | **Lows** slider | **Mids** slider | **Highs** slider (each 0 to 200%, 100% is normal) |

**Advanced mode** (last option of the settings window) shows the fine-tuning options: brightness, punch, glow,
music style, bass flash, visual delay, and everything about the animated background except its on/off switch.
It is off by default. Turning it off only hides the options; their values keep applying.

Settings are saved to `%APPDATA%\Kiisum!\TaskWave\settings.json`.

## Styles

| Style | Description |
| --- | --- |
| Bars | Frequency spectrum bars |
| Mountain | Filled, smooth spectrum |
| Wave | Oscilloscope line |
| Waveform | Oscilloscope with an adjustable number of samples |
| Scrolling waveform | Audio history sliding to the left (2 to 60 s) |

## Color by audio level

With **Color mode → By audio level** you pick three colors and the level (% of the maximum
height) where each one takes over, with a gradient in between. In the scrolling waveform each
section keeps the color of its loudness. In the other styles the color depends on height.

## Animated background

Turn on **Animated background** to fill the taskbar with motion graphics that react to the music, drawn
behind the visualizer. Everything plays on one big checkerboard, and each part of the song lights the
tiles its own way:

| Part | Reacts to |
| --- | --- |
| Drums | Kicks send a ring of light out from the middle. In the loudest parts of a song, snares and claps also scatter flashing tiles |
| Bass | A light that slides with the pitch of the bass line and grows taller when it gets louder, plus a strip of lights along the bottom edge that pulses with the bass and flashes on kicks |
| Piano | Each note lights a column in its own shade, placed by pitch from low to high |
| Hi-hats | Sparkles of light on hi-hats and cymbals in the loudest parts of a song |
| Noise | Hiss, distortion and other noisy sound fill the tiles with flickering static |

The bass and piano decide the colors. Drums, hi-hats, running bars and static add light in the colors
already on screen, so each beat brightens the picture instead of adding more colors to it.

The floor of the background is almost black, so lit tiles stand out. Faint tiles stay dark instead of
showing a dim smear of color. The background stays dim most of the time and gets brighter when there is more treble (hi-hats, cymbals,
bright synths), so a mellow song keeps it quiet and a bright chorus lights it up. High sounds count for
more than low ones, so hi-hats, snares and melodies lead and the bass stays in the background.

Each effect can be turned on or off:

| Effect | Description |
| --- | --- |
| Tiles | The checkerboard and everything that lights it |
| Running bars | Streaks of light that shoot across the taskbar on snares, claps and hi-hats. They take 0.12 to 0.22 s to cross (less for louder hits) whatever the screen size, so they move faster on wider screens |
| Dark lines | A thin dark line around each lit tile (6 px tiles and larger), so neighboring colors don't run together |
| Glow | Light drawn over the tiles that rises above the taskbar (see **Glow spill**). It takes the colors of the tiles under it and gets brighter and taller when the song is strong |

The background uses a **Palette** of three colors, split like the 60-30-10 rule from interior and graphic
design: a main color that covers most of it, a second color and a small accent.

| Color | Used for |
| --- | --- |
| Main | Piano and the glow (the piano notes are shades close to it) |
| Second | Bass |
| Accent | Drums, hi-hats and running bars |

**Background colors** picks where the palette comes from:

| Mode | Colors |
| --- | --- |
| Match visualizer | Built from the visualizer's color with a color wheel **Harmony**. If the visualizer has no hue (white, grey or black), it is built from the **Base color** instead |
| Custom | You pick the three colors. Click a palette box in Match visualizer mode to start from the colors it made |
| Same as visualizer | The visualizer's colors |

| Harmony | Main | Second | Accent |
| --- | --- | --- | --- |
| Monochromatic | The visualizer's hue | A darker shade | A lighter tint |
| Analogous (default) | 30° one way round the wheel | 30° the other way | The visualizer's hue |
| Complementary | The opposite hue | A darker shade of it | The visualizer's hue |
| Split complementary | 150° | 210° | The visualizer's hue |
| Triadic | 120° | 240° | The visualizer's hue |
| Rectangle | 180° | 60° | 240° |
| Square | 180° | 90° | 270° |

The colors are made a little softer than the visualizer's, so the visualizer stays in front.

**Mood colors** listens for a new section of the song (a chorus, a drop, a quiet bridge). A few seconds
after one starts, the palette fades to scary colors (blood red, deep purple, toxic green) when the music
sounds dark (minor key, low notes, muffled sound) or to happy colors (sunny yellow, pink, sky blue) when it
sounds bright (major key, high notes, crisp sound). In between, it goes back to the normal palette. Each
new section picks a different set, so repeated choruses don't all look the same.

**Color rotation** slowly turns the palette around the color wheel, faster when the song is strong (Off
keeps it still). When the palette matches a colored visualizer it only sways 30° either way, so it keeps
matching. Every color is evened out to the same brightness as you see it, so a yellow never drowns out
a blue (custom colors keep their hue). Where parts light the same tile, the strongest color
leads and the others pull it a little toward them, so mixes stay clean instead of turning grey. Lit
tiles give off a soft halo onto their neighbors, and the glow and running bars brighten what they pass
over.

Each part of the background has an **intensity** (how bright it gets) and a **sensitivity** (how easily
it reacts) slider, both 0-300% with 100% as normal: drums, bass, piano, hi-hats, static and running bars.
Picking a music style sets all of them to a preset for that style; **Custom** leaves them as they are.

**Tile size** sets the size of the squares and **Background opacity** how solid the dark backdrop is (0%
shows only the effects over your wallpaper). With **Mirror** on, the bass and piano
follow the mirrored layout, and the running bars start from the center, or from the sides when the bass
is there. The background covers the whole taskbar even when the visualizer is shorter.

## Seeing it clearly behind the taskbar

The Windows 11 taskbar has an acrylic background that blurs whatever is behind it, so you only
see a color tint. A transparent taskbar is needed, for example with
[TranslucentTB](https://github.com/TranslucentTB/TranslucentTB) (free, Microsoft Store) in
**Clear** mode.

Without installing anything: **Position → On top**. The visualizer and the animated background are drawn
over the taskbar and clicks still go through. Lower **Background opacity** to keep the taskbar icons
brighter under the background. While the background is on behind the taskbar and TranslucentTB isn't
running, the settings window shows a reminder under **Animated background** with a link to each fix.

If the height is larger than the taskbar, the overflow is drawn over your windows (without
blocking clicks).

## Building

Requires the .NET 10 SDK. Close the app before building.

```powershell
dotnet publish TaskWave.csproj -c Release -o dist
```

`TaskWave.exe --demo` plays a fake song (drums, bass and piano) to the visuals, so you can test without
playing anything.

## Code

| File | Purpose |
| --- | --- |
| `src/AudioCapture.cs` | Captures system audio (WASAPI loopback) |
| `src/SpectrumAnalyzer.cs` | FFT, frequency bands and smoothing |
| `src/Emphasis.cs` | How much lows, mids and highs count for each music style |
| `src/Mood.cs` | Finds new song sections and whether the music sounds dark or bright, for mood colors |
| `src/OverlayWindow.cs` | Transparent, click-through window under the taskbar |
| `src/Renderer.cs` | Drawing for every style and color mode |
| `src/Background.cs` | Animated background: one checkerboard lit by drums, bass, piano and hi-hats, plus running bars and glow |
| `src/ColorWheel.cs` | The background palette: harmonies matched to the visualizer, custom colors and color rotation |
| `src/Oklab.cs` | Perceptual color space used to even out and mix the background colors |
| `src/Bloom.cs` | Glow around the visualizer |
| `src/Pixel.cs` | Pixel blending and upscaling for the glow effects |
| `src/Pulse.cs` | Loudness, song strength, and kick, snare and hi-hat detection |
| `src/Pitch.cs` | Bass and piano note detection |
| `src/WaveHistory.cs` | Up to 60 s of history for the scrolling waveform |
| `src/Visualizer.cs` | Main loop; sleeps when there is no sound |
| `src/FramePacer.cs` | Times each frame to land just before the screen refreshes |
| `src/PreciseTimer.cs` | High resolution waits |
| `src/DemoSignal.cs` | Fake song for `--demo` |
| `src/SettingsForm.cs` | Settings window |
