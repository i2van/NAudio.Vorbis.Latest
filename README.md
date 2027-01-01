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

## Reading samples

`VorbisWaveReader` is also an `ISampleProvider`, so it can be used in a sample pipeline or converted to a WAV file:

```csharp
using var vorbisWaveReader = new VorbisWaveReader("path/to/file.ogg");
WaveFileWriter.CreateWaveFile("output.wav", vorbisWaveReader);
```

Use `VorbisSampleProvider` to handle the end of a stream or to switch between the streams of a chained file.

## Seeking

```csharp
vorbisWaveReader.CurrentTime = TimeSpan.FromSeconds(30);
```

`Position` is in bytes and should be a multiple of `WaveFormat.BlockAlign`. A source which cannot seek, such as a network stream, can still be played, but `Position` cannot be set and `Length` is not available.

## Known limitations

These come from NVorbis 0.10.5:

- Seeking is not sample-accurate: playback can resume a few hundred samples away from the requested position.
- A source which cannot seek can hang at the end if the file states a shorter length than it has ([naudio/Vorbis#16](https://github.com/naudio/Vorbis/issues/16)). Seekable sources are not affected.

To build against the NVorbis 1.0 prerelease:

```shell
dotnet build -p:NVorbisVersion=1.0.0-rc.2
```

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
