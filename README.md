# NAudio.Vorbis.Latest

[![Latest build](https://github.com/i2van/NAudio.Vorbis.Latest/workflows/build/badge.svg)](https://github.com/i2van/NAudio.Vorbis.Latest/actions)
[![NuGet](https://img.shields.io/nuget/v/NAudio.Vorbis.Latest)](https://www.nuget.org/packages/NAudio.Vorbis.Latest)
[![Downloads](https://img.shields.io/nuget/dt/NAudio.Vorbis.Latest)](https://www.nuget.org/packages/NAudio.Vorbis.Latest)
[![License](https://img.shields.io/badge/license-MIT-yellow)](https://opensource.org/licenses/MIT)

[NAudio.Vorbis.Latest](https://github.com/i2van/NAudio.Vorbis.Latest) is a convenience wrapper to enable easy integration of [NVorbis](https://github.com/NVorbis/NVorbis) into [NAudio](https://github.com/naudio/NAudio) projects. [Drop-in replacement](https://en.wikipedia.org/wiki/Drop-in_replacement) for [NAudio.Vorbis](https://www.nuget.org/packages/NAudio.Vorbis) NuGet package.

Requires .NET 9 or later and NAudio 3. The package version matches the NAudio version it is built against.

## Example

```csharp
using NAudio.Vorbis;
using NAudio.Wave;

using var vorbisWaveReader = new VorbisWaveReader("path/to/file.ogg");
using var waveOut = new WaveOut();

waveOut.Init(vorbisWaveReader);
waveOut.Play();

// Wait here until playback stops or should stop.
```

`WaveOut` is Windows-only and is in the [NAudio](https://www.nuget.org/packages/NAudio) package.

## Player

`NAudio.Vorbis.Player` is a Windows command line player for Ogg Vorbis, WAV, AIFF and MP3 files:

```shell
dotnet run --project NAudio.Vorbis.Player --framework net11.0 -- --volume 50 --start 1:30 music.ogg
```

Use `--help` to list all options.

### Keys

| Key              | Action                        |
|------------------|-------------------------------|
| `Space`          | Pause or resume               |
| `Left` / `Right` | Seek 5 seconds back / forward |
| `N`              | Play the next file            |
| `Q` / `Esc`      | Quit                          |

## Tests

```shell
dotnet test
```
