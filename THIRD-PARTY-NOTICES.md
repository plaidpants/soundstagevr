# Third-party notices

SoundStage is licensed under the Apache License 2.0 (see `LICENSE`): Google's 2017 release, created by Logan Olson, and the changes in this fork. It includes or uses the following third-party software and content, each under its own licence. Licence texts that came with a component are kept beside it in the repository.

## Included in this repository

| Component | Used for | Licence | Where |
|---|---|---|---|
| [Mirror](https://github.com/MirrorNetworking/Mirror) 96.0.1, with its bundled transports (KCP / kcp2k, Telepathy, SimpleWebTransport, Encryption, Edgegap hosting) and Mono.Cecil | multiplayer | MIT (Mono.Cecil: MIT) | `Assets/Mirror` (`LICENSE`, `Plugins/Mono.Cecil/License.txt`, `Hosting/Edgegap/LICENSE.md`). Two small fixes by this project, listed in `docs/MULTIPLAYER.md` |
| [Sonic Ether Natural Bloom & Dirty Lens](https://github.com/sonicether/SE-Natural-Bloom-Dirty-Lens) | the original glow (bloom), glow shaders | MIT (open-sourced by its author) | `Assets/third_party/Sonic Ether`, adapted for single-pass stereo and passthrough |
| [NVorbis](https://github.com/NVorbis/NVorbis) | OGG decoding | MIT | `Assets/Plugins/NVorbis` (`LICENSE.txt`) |
| [NLayer](https://github.com/naudio/NLayer) | MP3 decoding | MIT | `Assets/Plugins/NLayer` (`LICENSE.txt`) |
| [SharpZipLib](https://github.com/icsharpcode/SharpZipLib) | sample and example archives, compressed saves | MIT | `Assets/Plugins/ICSharpCode.SharpZipLib.dll` |
| [midi-dot-net](https://code.google.com/archive/p/midi-dot-net/) | MIDI note names (MIDI I/O now uses the Windows API directly) | BSD-style (notice must be kept) | `Assets/third_party/Plugins` (`midi_license`, `README.txt`) |
| Oculus Spatializer (Meta) | spatial (3D) audio | Oculus SDK License | `Assets/Oculus/Spatializer` |
| [MediaPipe](https://ai.google.dev/edge/mediapipe) hand landmarker model (Google) | the phone's camera hand tracking | Apache 2.0 | `PhoneExtras/hand_landmarker.task` (added to the phone build only) |
| Open Sans | desktop companion window | Apache 2.0 | `Assets/third_party/Fonts/Desktop-Font` |
| SoundStage Sans Bold (modified [Source Sans 3](https://github.com/adobe-fonts/source-sans) Bold), SoundStage Condensed (modified [Barlow Condensed](https://github.com/jpt/barlow)), SoundStage LCD (modified [DSEG14](https://github.com/keshikan/DSEG) Modern Bold), [Arimo](https://github.com/googlefonts/Arimo) Bold | in-app labels (replacing Myriad Pro Bold / Condensed, Arial Bold and Liquid Crystal, 2026-12-12) | SIL Open Font License 1.1 | `Assets/third_party/Fonts` (`OFL-*.txt`, which also say what was changed) |
| Built-in sound samples, example scenes, tutorial videos | content | from Google's original release (the videos re-encoded as MP4) | `Samples/`, `Examples/`, `Assets/StreamingAssets/*.mp4` |

## Fetched at build time (not in the repository)

| Component | Used for | Licence |
|---|---|---|
| Unity engine and Unity packages (XR Management, Oculus XR plug-in, AR Foundation, Google ARCore XR Plugin, Unity Transport, Multiplayer Services, Input System...) | engine, XR, networking | Unity Companion License / Unity terms |
| [Meta XR Core SDK](https://developers.meta.com/horizon/downloads/package/meta-xr-core-sdk/) 201 | VR, hand tracking, passthrough, Depth API | Meta Platform Technologies SDK License |
| [MediaPipe Tasks Vision](https://ai.google.dev/edge/mediapipe) (`com.google.mediapipe:tasks-vision`, phone build only, via Gradle) | hand landmarker runtime | Apache 2.0 |
| Google Play Services for AR (ARCore), on the phone | AR VIEW | Google terms; see the privacy policy |

## Fonts from the original release

The original 2017 release shipped Myriad Pro Bold / Condensed (Adobe), Arial Bold (Microsoft), Liquid Crystal Bold (Come Unbound Typehouse) and Coolvetica (Typodermic), whose licences don't allow redistributing the font files in an app. On 2026-12-12 Coolvetica, which nothing used, was removed, and the others were replaced by open fonts reshaped to the same cap height, average width and line metrics, so every label still fits: SoundStage Sans Bold (from Source Sans 3), SoundStage Condensed (from Barlow Condensed), SoundStage LCD (from DSEG14 Modern, for the sequencers' size readouts) and Arimo Bold (already metric-compatible with Arial). Each new file took over the old font's `.meta`, so the prefabs' references didn't change.
