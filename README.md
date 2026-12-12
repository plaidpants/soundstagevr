# SoundStage VR

<img width="320" height="180" alt="logo360" src="https://github.com/user-attachments/assets/87d4334b-4bd1-4b8d-9a31-e54111214d19" />

SoundStage VR is a virtual reality music sandbox. Build your own instruments and studio
out of oscillators, drum machines, sequencers, samplers, loopers, filters and mixers,
patch them together with cables, and play them with your hands — alone, or together
with other people in the same room or over the internet.

SoundStage was created by Logan Olson and released as open source by Google in 2017; the
original project is archived and no longer maintained. **This fork keeps it alive**:
it's ported to Unity 2022.3 and runs on Meta Quest headsets, Windows PCs and Android
phones, with new devices, multiplayer, hand tracking, passthrough, a desktop version and
a touch version for phones.

This is not an officially supported Google product.

## Download

Get the latest build from the [Releases](https://github.com/plaidpants/soundstagevr/releases) page.

* **Meta Quest 2 / 3 / 3S / Pro** — get SoundStage from the
  [Meta Horizon Store](https://www.meta.com/experiences/soundstage/4976289672423957/), which
  keeps it updated. Or `soundstage.apk` from the releases, also on
  [SideQuest](https://sidequestvr.com/app/360/soundstage), which picks up each new release. Or sideload it
  yourself: drag the APK onto SideQuest, or `adb install -r soundstage.apk`. If an older SoundStage is installed and
  the install fails with a signature error, uninstall the old one first (that removes
  its saved patches).
* **Windows PC (64-bit)** — `SoundStage-<version>-windows.zip`. Unzip anywhere and run
  `SoundStage.exe`. With a Quest connected through Quest Link / Air Link (or a Rift)
  and the Meta Quest PC app running, it starts in VR; without a headset it starts in
  **desktop mode** (mouse and keyboard). Windows may warn that the app is unrecognised:
  *More info → Run anyway*.
* **Android phone** — `SoundStage-<version>-android-phone.zip`: unzip it and install the
  APK inside on the phone (open it on the phone and allow installing from that source, or
  `adb install -r` it). This is the touch version, without VR: it is **not** for the
  Quest. It installs as its own app beside any other SoundStage and joins multiplayer
  sessions like any other player.

## What's in it

**Devices** — oscillator, noise, keyboard, xylophone roll (with arpeggiator), drum
machine, scale sequencer (the UNTZtrument step sequencer), CV sequencer, timeline
sequencer, sampler, tape library, looper, recorder, drums, maracas, air horn, touch pad,
control cube, ADSR, gain, glide, filter, reverb, gate, splitter, mixer, speakers,
microphone, camera, MIDI in / out, and more. Hold a dial to see its value (the
oscillator shows Hz and the nearest note).

<img width="320" height="180" alt="BuildWindows Screenshot 2026 11 19 - 16 45 42 14" src="https://github.com/user-attachments/assets/80bb3953-13d4-4ab4-a48c-6047ad9cf64f" />
<img width="320" height="180" alt="BuildWindows Screenshot 2026 11 19 - 10 18 00 42" src="https://github.com/user-attachments/assets/5e65b376-c32a-428e-8057-deb2abedd388" />
<img width="320" height="180" alt="BuildWindows Screenshot 2026 11 19 - 10 17 28 82" src="https://github.com/user-attachments/assets/adfb4697-fc68-4e63-8dbb-1baabdc33075" />
<img width="320" height="180" alt="BuildWindows Screenshot 2026 11 19 - 10 16 13 28" src="https://github.com/user-attachments/assets/899be066-b240-4a16-be5c-5472f8ae54e1" />
<img width="320" height="180" alt="BuildWindows Screenshot 2026 11 19 - 10 14 18 64" src="https://github.com/user-attachments/assets/dc16ad5d-b748-4b28-acd0-2ca063570403" />

**Playing** — controllers or hand tracking (poke with your fingertips, drum with your
hands), snap turn and stick movement, passthrough mixed reality with the glow over your
real room, and 3D (spatial) audio: *3D AUDIO* in the settings panel switches it between
off, speakers only and everything. The microphone device's input is picked with *MIC* in the
settings panel; on the Quest it goes straight through Android's low-latency audio path.

**Multiplayer** — set up in the settings panel (gear menu):
* **MULTIPLAYER: LOCAL / INTERNET** picks the kind, **MULTIPLAYER: ON / OFF** starts and
  stops it, and the line under them shows *OFFLINE*, *SEARCHING...*, *HOSTING (n) 90MS* or
  *JOINED (n) 89MS* (players and ping).
* Everyone needs the **same SoundStage version**. Everyone sees and hears the same patch:
  devices, cables, knobs, notes, tapes, tempo and sequencers stay in step (also
  sequencers started from a button through a splitter). If the host leaves, the next
  player takes over and the music keeps playing.
* Each machine makes its own sound from the shared patch, so only a few KB/s cross the
  network. The microphone and camera stay local.
* The beat is lined up for what comes out of each device's speakers. To measure a
  device's speaker delay, press **CALIBRATE AUDIO DELAY** in the settings panel (Quest and
  Android phones): use the built-in speaker and mic (no headphones or Bluetooth), turn the
  volume up, keep the room quiet, and on a Quest keep the headset on and hold still (the
  Quest mutes its mic when it's taken off); it clicks for a few seconds and sets **AUDIO DELAY**. Fine-tune it by ear
  with **-** and **+** (5 ms steps): turn it up if this device sounds late against the
  others, down if early. On the PC, set it by ear. It's kept per device.

*Local* — no accounts, no servers: put every headset (and the PC or phones, if you like)
on the same Wi-Fi and turn MULTIPLAYER ON. The first one hosts, the others find it and
join, up to 8 players. Two that started hosting on their own find each other and merge
into one session. If a PC is in the session it is first in line to take over as host,
since it never goes to sleep.

*Internet* — private rooms with a code:
1. Set MULTIPLAYER: INTERNET and press MULTIPLAYER ON. The first time, read and agree to
   the terms (what's shared, the limits, what Unity's services receive).
2. Press **NEW** for a room code (6 letters and digits), or type one a friend gave you
   (keypad in VR, or the keyboard on the PC); **JOIN**. Your last few codes are kept.
3. Whoever enters a code first hosts that room; everyone else with the code joins. Only
   people with the code can find or join it, so share it only with people you trust.
* Sessions end after 10 minutes with nobody playing, or after 3 hours (press ON again for
  a new one), up to 4 players. Internet multiplayer is always off when SoundStage starts.
* It runs through Unity Gaming Services (Relay and Lobby); see the
  [privacy policy](https://plaidpants.github.io/soundstagevr/SoundStagePrivacyPolicy.html).
  *FORGET MY INTERNET ID* on the terms page deletes your anonymous ID.

*Talking while you play* — SoundStage has no voice chat of its own; use Meta's:
* **Quest players:** start a **call** with the others from the Quest's people / chats
  menu before or while you play. A Meta call or party keeps going inside apps, so you can
  talk while SoundStage runs. Everyone needs to follow each other to call.
* **PC players:** join the same call from the **Meta Horizon** phone app, or use
  Discord (also on Quest) if your group already does.
* **Same physical room?** Don't call each other: the call picks up the other headset's speakers
  and echoes. Only people in other places need to be on the call.
* Headphones help for everyone on a call: the music from the headset speakers otherwise
  goes into your mic and to the others twice (once from SoundStage, once from the call).

*Same physical room* — use **ALIGN ROOM**: everyone touches the same two spots (a metre or
more apart) so the virtual room lines up with the real one. **MOVE ROOM** then moves the
room for everyone with the stick.

*Taking your headset off* — the session carries on while your headset is off, until it
goes to sleep (**Settings > Power > Auto Sleep** on the Quest; set it longer if you often take
breaks). If the host's headset sleeps, the next player takes over as host straight away and
the music keeps going; the old host joins back in as a player when they put it on again.

**Samples in multiplayer** — samples are matched by their content, so a renamed or moved
file still counts as the same sample. A sample someone else's patch uses that your machine
doesn't have is sent to you (the tape shows *LOADING*), checked, and kept in a hidden cache;
the library's **Sessions** category lists them. A built-in sample a machine
lacks (deleted, or from an older install) is restored from the app itself, without the
network. **Saving a scene** copies the received
samples it uses into `Samples/Sessions`, so it still plays later. Over the internet,
samples over 5 MB aren't sent (the tape shows *TOO BIG*); on the local network up to 50 MB.
*SHARED SAMPLES* in the settings panel shows the cache size (press twice to clear it).
Loopers: the player who presses SAVE shares that recording, and everyone gets the same loop.

**The PC as a player** — in multiplayer the PC joins as a full player (in VR or desktop
mode). It's also the place for **MIDI hardware**: plug a USB MIDI keyboard or synth into
the PC and every player can pick it on their devices' MIDI IN / MIDI OUT panels (listed
with the PC's name). And it's the **broadcast camera**: its window shows the session for
streaming or recording software.

![Broadcasting a SoundStage session: players, the PC, MIDI, OBS and the stream](docs/broadcast-setup.svg)

**Desktop mode controls**
| | |
|---|---|
| Right mouse + move | look around |
| W A S D / Q E | move / down, up (Shift faster, Ctrl slower) |
| Mouse wheel | move forward / back (while holding something: nearer / further) |
| Left click | grab, press, plug cables — on keys it plays them (hold to sustain, slide for runs) |
| Alt + click | lock a xylophone key |
| Tab | menu |
| Delete | the B button (delete / back) |
| Esc twice | quit |

Start `SoundStage.exe -novr` to run in desktop mode even when a headset is connected.

**Phone controls**
| | |
|---|---|
| Tap / drag | press and turn controls, move handles; a touch beside a small control still gets it; a jack with a plug in it gives you the plug |
| Drag empty space | look around |
| Two fingers | move; pinch to go forward / back, twist to turn |
| Drag something to the screen edge | turn that way while holding it |
| Double-tap a device | fly to it, face on |
| MENU / COPY / DELETE | the menu, copy and delete |
| MOTION | look around by turning the phone |
| MAP | a map from above: tap near a device to fly to it, tap yourself to level the view |
| WATCH | a camera device's broadcast, full screen |
| Back twice | quit |

**Your own samples** — on the PC use *IMPORT SOUND SAMPLES* in the desktop window's menu.
On the Quest, copy `.wav`, `.ogg` or `.mp3` files into
`Android/data/com.HardLightLabsLLC.SoundStage/files/SoundStage/Samples/Custom` (USB cable
or SideQuest) and restart SoundStage; they appear in the library's *Custom* category. On a
phone the folder is the same under `com.HardLightLabsLLC.SoundStagePhone`.

**Saving** — patches are saved on the device: on the Quest under
`Android/data/com.HardLightLabsLLC.SoundStage/files/SoundStage`, on the PC under
`%USERPROFILE%\AppData\LocalLow\Hard Light Labs LLC\SoundStage\SoundStage` (the desktop
companion window can open the saves and recordings folders). Patches from older versions
load and play as before.

## Reporting problems

Please open an [issue](https://github.com/plaidpants/soundstagevr/issues) and attach the
log if you can:
* Quest or phone: `adb logcat -s Unity` while it happens, or `adb logcat -d > log.txt` right after
* PC: `%USERPROFILE%\AppData\LocalLow\Hard Light Labs LLC\SoundStage\Player.log`

For multiplayer problems, logs from every machine in the session help most.

## Building from source

* **Unity 2022.3.62f3** with Android Build Support (for the Quest and phones) and Windows
  Build Support for the PC. Open the project and the `main` scene.
* **Meta XR Core SDK 201** comes through the Package Manager from Meta's scoped registry
  (`https://npm.developer.oculus.com`, already in `Packages/manifest.json`); it's the last
  release for Unity 2022.3. Answer **No** if Unity offers to enable the Input System's native
  backends: the project uses the old Input Manager.
* **The *SoundStage* menu** in the Editor builds everything without touching the project's
  settings: *Build Quest (dev, fast) + Run*, *Patch Quest*, *Build Quest (release)*, *Build
  Phone (dev / release)* and *Build Windows (release)* (with the Editor on that platform;
  switching platforms reimports the project, so the menu never does it). Release builds
  are kept with their debug symbols in `BuildQuest/releases`, `BuildPhone/releases` and
  `BuildWindows/releases`; upload the Quest symbols to Meta with the APK.
* Samples are decoded by the app's own WAV reader and two MIT-licensed decoders included as
  source in `Assets/Plugins`: [NVorbis](https://github.com/NVorbis/NVorbis) (OGG) and
  [NLayer](https://github.com/naudio/NLayer) (MP3). Nothing from the Asset Store is needed
  (earlier versions used the Runtime AudioClip Loader package).
* The audio engine's native code is in `Assets/SoundStageNative` (Visual Studio project
  for the Windows DLL, Android libraries prebuilt in `Assets/Plugins/Android`).
* Quest: Android platform, Oculus XR plug-in on. PC: Windows platform; the Oculus XR
  plug-in on gives VR through the Meta runtime, and the build falls back to desktop mode
  when there's no headset. Phone: *SoundStage > Build Phone (release)* builds the same
  project without VR as its own app and zips it for release (the XR loader, graphics API
  and package name are changed for the build and put back afterwards). The phone build
  adds ARCore (AR VIEW) and the MediaPipe hand tracker from `PhoneExtras/` (Gradle fetches
  MediaPipe on the first phone build).
* Multiplayer: every machine in a session needs a build of the same code — builds with
  different network messages don't see each other.
* Internet multiplayer needs the project linked to a Unity Cloud project (Project Settings
  > Services) with **Relay** and **Lobby** turned on in the Unity dashboard. A fork has to
  link its own project; builds from different projects don't see each other.
* **Test harness**: *TEST HARNESS* in the settings panel (or `-harness` on the PC command
  line) makes the app play with itself — spawning, wiring, playing and deleting devices at
  random, also in a multiplayer session — until it sees real input. It logs every action,
  status, per-device state and every error to `harness_<date>.log` next to the Player log.

## Documentation

For working on SoundStage or porting it:
* [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — how the code is put together: devices, the audio graph, hands and input, saving, rendering, the settings panel, platforms
* [docs/PORTING-NOTES.md](docs/PORTING-NOTES.md) — what it took to bring the 2017 PC release to Quest, PC and phone: what was measured, what didn't work, and the traps
* [docs/MULTIPLAYER.md](docs/MULTIPLAYER.md) — the network design
* [CHANGELOG.md](CHANGELOG.md) — what changed in each release
* [STORAGE.md](STORAGE.md) — where SoundStage keeps its files
* [docs/NATIVE.md](docs/NATIVE.md) — the C++ audio library and the Android microphone plug-in: what's in them and how to build them
* [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) — third-party software and content, and their licences

## Included dependencies
* [Mirror](https://github.com/MirrorNetworking/Mirror) — networking (multiplayer)
* [Sonic Ether Natural Bloom & Dirty Lens](https://github.com/sonicether/SE-Natural-Bloom-Dirty-Lens) — the glow and bloom
* [Unity Gaming Services](https://unity.com/products/gaming-services) (Multiplayer Services: Authentication, Lobby, Relay) and Unity Transport — internet multiplayer
* [SharpZipLib](https://github.com/icsharpcode/SharpZipLib) — compression (saves, sample packs)
* [NVorbis](https://github.com/NVorbis/NVorbis) (OGG) and [NLayer](https://github.com/naudio/NLayer) (MP3) — sample decoding, MIT licence, included as source in `Assets/Plugins`
* [MIDI-dot-NET](https://github.com/jstnryan/midi-dot-net) — MIDI note names (MIDI input and output now use the Windows MIDI API directly)
* [Meta XR Core SDK](https://developers.meta.com/horizon/downloads/package/meta-xr-core-sdk/) 201 and the Unity Oculus XR plug-in — VR, hand tracking, passthrough, passthrough occlusion (Depth API); the Oculus Spatializer — spatial audio
* [AR Foundation / Google ARCore XR Plugin](https://docs.unity3d.com/Packages/com.unity.xr.arcore@5.2/) — the phone's AR VIEW
* [MediaPipe](https://ai.google.dev/edge/mediapipe/solutions/vision/hand_landmarker) hand landmarker (Apache 2.0; model in `PhoneExtras/`) — the phone's camera hand

## Credits

###### ORIGINAL SOUNDSTAGE
Created by **Logan Olson** · Sound design (samples) **Reek Havok** · Programming consultant
**Giray Ozil** · Music consultant **Ron Fish**

###### THIS FORK
Unity 2022 / Quest port, multiplayer, desktop version and new devices by **James**
([plaidpants](https://github.com/plaidpants)). Gain, Glide and the CV sequencer come from
[ludzeller's fork](https://github.com/ludzeller/soundstagevr); the scale sequencer is a
port of James's [UNTZtrument step sequencer](https://github.com/plaidpants/Adafruit_UNTZtrument).

## Privacy

SoundStage has no accounts, ads or tracking. Internet multiplayer uses Unity Gaming
Services, which receive your IP address and an anonymous ID; see the
[privacy policy](https://plaidpants.github.io/soundstagevr/SoundStagePrivacyPolicy.html).
Contact: soundstagevr@gmail.com

## License
[Apache 2.0](LICENSE)
