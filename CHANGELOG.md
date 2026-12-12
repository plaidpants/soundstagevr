# Changelog

Releases of this fork (Quest, Windows, Android phone). Full notes for each release are on the [GitHub releases page](https://github.com/plaidpants/soundstagevr/releases).

## 0.2.1 (in progress)

**Performance (Quest)**
- New **FAST glow**, the default on Android: renders only the glowing parts into a small texture instead of a full-screen bloom. About half the GPU cost, holds 120 Hz in normal scenes. Glow fades out with distance; the range adapts to the CPU load.
- **FRAME RATE** setting (72 / 80 / 90 / 120 Hz, default 72) and **RESOLUTION** AUTO / FIXED / META: AUTO raises or lowers the render resolution to keep the frame rate.
- **FPS readout** on the settings panel.
- Big patches: CPU time roughly halved (Unity Profiler fixes in the scene census, device checks, cables and the scope).
- ASTC textures.

**Mixed reality**
- **Passthrough occlusion on Quest 3 / 3S:** your real hands and objects in front hide the virtual ones (OCCLUSION SOFT / HARD / OFF). HAND MODEL setting for the blue hands while it's on; the fingertip spheres always show.

**Phone**
- **AR VIEW:** the phone's camera shows SoundStage in your real room (ARCore), and the phone can join a headset's room by marking the same two spots.
- Your hand, seen by the phone's camera, is shown on the phone and to the other players (shown only; it doesn't control anything yet).
- The phone's app icon has a white background, like the logo (a Samsung launcher had tinted it yellow).

**Under the hood**
- **Crash fix:** removing a tape (or deleting a device) while its sample was playing could crash the app in the native sample player (found by the test harness on a phone, twice in 40 minutes). Also smaller audio-thread races when cables are pulled or a mixer / splitter is resized.
- Memory over long sessions: deleted devices (with their samples) no longer stay in memory when one was deleted mid-press; leftover materials, meshes and textures are freed every few minutes after devices are deleted; cables, panoramas, the camera and the video player free theirs at once.
- Meta XR Core SDK 201 replaces the old Oculus Integration; the Quest 3S runs as itself.
- Release builds keep their debug symbols; new *Build Windows (release)* menu item.
- Release builds log less (no periodic status lines, no stack traces on ordinary log lines).
- Label fonts replaced with open-licence ones of the same size and shape (the original release's Myriad Pro, Arial Bold and Liquid Crystal could not be redistributed).
- Privacy policy updated for the phone's camera and ARCore, and the Quest 3's depth data; third-party notices, native code and Mirror changes documented.

## 0.2.0 (2026-12-08)
- Multiplayer beats line up over the internet, whichever device hosts.
- **AUDIO DELAY** setting, and **CALIBRATE** to measure it with the device's own microphone.
- Red output-load light beside the BPM; cables flicker red when their signal overloads.
- The mic switch shows who holds the mic; other players' tracked hands show properly on Quest 3.

## 0.1.9 (2026-11-30)
- **Android phone version** (touch controls, same patches and multiplayer), released as a separate zip.
- Local multiplayer for up to 8 players; host hand-over when the host's headset sleeps; lone hosts merge; faster rejoins.
- Low-latency microphone on Quest (AAudio) and a MIC input choice.
- New scope controls (TIME, LEVEL, GAIN, POS, AUTO/NORMAL, RISE/FALL, TRIG input).
- Tidier settings panel; GLOW HIGH / LOW / OFF with a brightness slider; more help cards and fixes.

## 0.1.8 (2026-11-25)
- Timeline ADSR, piano-roll per-note sync, mixer faders, double-precision sampler, reverb fixes.
- SESSION FULL instead of searching forever; join / leave chimes.

## 0.1.6 – 0.1.7 (2026-11-17 to 11-22)
- **Multiplayer:** local-network sessions (head and hands, shared patch, controls, cables, tapes, shared clock, host migration, same-room alignment), then internet sessions through Unity Relay with private room codes, and sample transfer between players.
- **Desktop (PC) mode** without a headset (mouse hand, fly camera) and the PC's MIDI hardware shared with the Quests.
- **Scope** device; wrist help with hand tracking; 3D audio switch; privacy policy page.

## 0.1.4 – 0.1.5 (2026-11-13 to 11-14)
- New devices: **Gain**, **Glide** and **CV Sequencer** (ported from ludzeller's fork), **Scale Sequencer** (the UNTZtrument step sequencer).
- Slow LFOs, noise speed curve, sampler head/tail CV, speaker stereo mode; drag to add keyboard / xylophone octaves.
- Vulkan on Quest, GPU instancing and shared materials, far sequencer grids, environment settings, help "?" on the nearest device.

## 0.1.1 – 0.1.3 (2026-11-11 to 11-12)
- **Unity 2022.3 upgrade** and a Quest performance pass; 64-bit ARM; passthrough mode; output limiter.
- Hand tracking (pinch, fingertip touch, hand drumming, held tools with calibration); drum velocity (from millenniummike's fork).
- Oscilloscope and looper / recorder / spectrum displays drawn on the GPU; glow quality and brightness settings; MSAA setting.

## 0.0.1 – 0.1.0 and later 2020–2021 updates (2019-11 to 2021-03)
- The first Quest port of Google's SoundStage, kept to as few changes as possible: Oculus Quest build, early hand tracking, thumbstick movement (thanks to PushyPixels), fixes. Later moved to Unity 2020.3 with SteamVR removed (2021).
