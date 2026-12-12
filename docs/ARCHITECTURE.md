# How SoundStage is put together

A map of the code for anyone working on SoundStage or porting it: where things live, how a device is built, how sound flows, and how the platforms differ. It describes this fork (Unity 2022.3, Quest / PC / Android phone). See also [PORTING-NOTES.md](PORTING-NOTES.md) for what changed from the original release and why, and [MULTIPLAYER.md](MULTIPLAYER.md) for the network design.

Most original scripts (from Google's 2017 release) carry only the licence header. Scripts added since have a header explaining what they do and why, and changes inside the older files usually carry a dated comment (`// (2026-11-30) ...`). Search for those dates to find when and why something changed.

## The big picture

- **One scene:** `Assets/main.unity`. Everything else is spawned at run time or creates itself (`[RuntimeInitializeOnLoadMethod]` bootstraps such as `passthroughControl`, `OcclusionControl`, `PhoneHands`).
- **Devices are prefabs** in `Assets/Resources/Prefabs/`, named after `menuItem.deviceType` (`Oscillator`, `Speaker`, `Sequencer`…). The menu spawns them by name.
- **Scripts** are in `Assets/Scripts/`, one folder per device (`Oscillator/`, `Drum/`, `Sequencer/`…) plus shared folders:

| Folder | What's in it |
|---|---|
| `Interfaces/coreInterfaces.cs` | `componentInterface` and `deviceInterface`, the base classes of every device |
| `CoreClasses/` | the hand (`manipulator`), grabbable things (`manipObject`), jacks and plugs (`omniJack`, `omniPlug`), `signalGenerator`, tapes, save/load data, input (`QuestInput`, `HandInput`), the settings panel (`wirePanelComponentInterface`) |
| `UI/`, `Unorganized/` | controls: `dial`, `slider*`, `button`, `basicSwitch`, `key`, `handle` (moves a whole device), `xyHandle`… |
| `Menu/` | the device menu (`menuManager`, `menuItem`), pause menu, trash can, metronome |
| `System/` | app-wide services: samples (`sampleManager`, `SampleIndex`, `SampleCache`), save files (`xmlSaveLoad`, `xmlUpdate`), performance (`QuestPerformanceSetup`, `DeviceLOD`, `MaterialCache`, `GlowFast`), passthrough, audio latency |
| `Net/` | multiplayer (Mirror) — see MULTIPLAYER.md |
| `Desktop/`, `DesktopScripts/` | PC desktop mode and the Android phone version |
| `masterControl.cs` | the singleton: clock / BPM, glow, environment, save folders, platform |
| `Assets/SoundStageNative/` | C++ DSP (oscillators, filters, mixing…) built as `SoundStageNative.dll` (Windows) and `libSoundStageNative.so` (Android, prebuilt in `Assets/Plugins/Android/libs`) |

## Anatomy of a device

A device such as the oscillator is a prefab with:

1. **A device interface** (`oscillatorDeviceInterface : deviceInterface`) on the root. It owns the device's state and UI logic. Controls call it back through `hit()`, `onSelect()` and `onGrab()`; it reads dial and slider values in `Update`. It saves and loads itself through `GetData()` / `Load(InstrumentData)`.
2. **One or more signal generators** (`oscillatorSignalGenerator : signalGenerator`) produce audio or control signals in `processBuffer(float[] buffer, double dspTime, int channels)`, on Unity's audio thread.
3. **Controls**: `dial`, `slider`, `button`, `basicSwitch`, `key`… All are `manipObject`s, which the hand can touch, select and grab. Most report to their device through a `componentInterface` reference and an ID.
4. **Jacks** (`omniJack`): an *outgoing* jack carries its own generator (`homesignal`); an *incoming* jack's `signal` becomes whatever generator the cable plugged into it carries. A cable is two `omniPlug`s and a line renderer.
5. **A handle** (`handle`) on the case, to pick the whole device up.

`deviceInterface.Awake` also adds two helpers to every device: `DeviceLOD` (hides small detail at a distance) and `NetDevice` (its multiplayer identity, idle without a session).

### Adding a new device (checklist)
- Prefab in `Resources/Prefabs/<Name>.prefab`, a value in `menuItem.deviceType` and its menu symbol in `Resources/Textures/<Name>Symbol` (`menuManager` builds one menu entry per `deviceType` value).
- A `deviceInterface` subclass with an `InstrumentData` subclass for saving, registered with `[XmlInclude(typeof(...))]` in `CoreClasses/SaveLoadInterface.cs`. Old saves are migrated in `System/xmlUpdate.cs`.
- A `signalGenerator` subclass if it makes or changes sound. **No allocations in `processBuffer`**: take scratch arrays from `AudioBufferPool`.
- Shaders must be stereo-aware (single-pass instanced) for the Quest. Glowing parts use the glow shaders (see "Glow" below).
- Multiplayer: controls that use the standard control classes sync automatically (`NetControls`). Anything with its own state needs a message or falls back to a whole-patch share; see MULTIPLAYER.md.

## Sound: a pull graph on the audio thread

There's no central mixer. Each **speaker** (`Speaker/speaker.cs`) has a Unity `AudioSource`; in its `OnAudioFilterRead` it *pulls* a buffer from the generator plugged into it: `incoming.Pull(buffer, dspTime, channels)`. That generator in turn pulls from its own input jacks, and so on up the chain. A patch is therefore computed on demand, from each speaker back to the oscillators.

- **`signalGenerator.Pull`** wraps `processBuffer` and breaks feedback loops (a generator asked for its signal while still computing the same buffer returns silence, logged once). Before this, a cable loop was an endless recursion and crashed the app.
- **Control signals are audio too.** CV (pitch, LFOs, envelopes), gates and triggers travel as audio-rate buffers through the same jacks. Pitch from the keyboard and Scale Sequencer goes beyond ±1 on purpose.
- **Native DSP.** Most generators call into `SoundStageNative` through `[DllImport("SoundStageNative")]` (about 50 entry points), with C# fallbacks where `useNativeIfAvailable` is false. Rebuild the Android library with `Assets/Plugins/Android/src/build_plugin.cmd` (Android NDK) and the Windows DLL with the Visual Studio project.
- **Rules on the audio thread:** no allocations (garbage collection would glitch the sound), no Unity API calls except the few that are thread-safe, and read shared references once into a local (a cable pulled on the main thread can clear them mid-buffer: `signalGenerator inc = incoming;` at the top of `processBuffer`). Lists the main thread changes (a mixer's channels, a splitter's outputs, MIDI out's lists) are read one entry at a time inside a `try` (a shrink in between just skips that entry). Anything a **native** call reads by address must not change under it: the sample players hold `clipPlayer.clipLock` around the native call, and `samplerLoad` swaps or frees a clip only under it, because the native player trusts `sampleBounds` and a new, shorter clip with the old bounds would read past the end of the array (a crash, not an exception). Arrays the audio thread indexes are allocated once at their maximum size (sequencer grids) rather than resized.
- **Memory over a long session:** the app never unloads its scene, so a material, mesh or texture copy made at run time (`renderer.material`, `meshFilter.mesh`, `new Texture2D`) outlives its device unless it's destroyed by hand; `System/AssetSweeper.cs` runs `Resources.UnloadUnusedAssets` (about 50-70 ms) once 20 devices have been deleted, at most every 5 minutes. A static list or event that keeps a reference to a deleted control keeps the whole device, its samples and everything cabled to it: drop destroyed entries (`TouchTracker`, `NetControls.sentOn`). The test harness logs memory every minute, with what is still held after being destroyed (`System/LeakWatch.cs`).
- **The clock:** `masterControl.OnAudioFilterRead` advances the measure phase sample by sample (BPM, measure count, multiplayer clock slewing) and fires `beatUpdateEvent`. Sequencers and other timed devices follow it through `beatTracker` (beat divisions, triggers, resets).
- **Output protection:** `System/masterLimiter.cs` on the AudioListener limits to −1 dBFS (the old "garbled with many modules" was clipping). The metronome's load LED and red-flickering cables show when it's working hard.
- **Samples:** WAV is read by SoundStage's own reader, OGG by NVorbis, MP3 by NLayer (all managed C#, in `Assets/Plugins`). `sampleManager` finds files, `SampleIndex` identifies samples by SHA-256 (used by multiplayer), `BuiltinSamples` unpacks the built-in library from `StreamingAssets/Samples.tgz`. Where the files go is in [STORAGE.md](../STORAGE.md).

## Hands, controllers, mouse and touch

- **`manipulator`** is one hand (index 0 = left, 1 = right). It has a grab collider at its tip. Touching a `manipObject` selects it, and the trigger grabs it (`manipObject.setState`). The selected or grabbed object gets the hand's motion.
- **Input** goes through `QuestInput` (controllers via OVRInput; names inherited from the original Vive code are inverted: `"...R"` means the **left** controller) and `HandInput` (hand tracking via OVRPlugin: pinch strengths, aim pose, system gestures).
- **Hand tracking**: `platformSetup` switches the manipulators to hands mode (grab point at the pinch, a small grab sphere, index pinch = trigger, pinky pinch = menu) and spawns the hand meshes. `HandFingertips` puts a `FingertipPoker` (a small trigger sphere) on each fingertip; touches go through `TouchTracker` so a fingertip and the grab tip can share a key.
- **PC desktop mode** (`Desktop/DesktopMode.cs`): with no headset, the right manipulator follows the mouse in `pointerMode` (picked by ray instead of by touch). Left button = trigger, Tab = menu, and keys play on click. `NetSpectator` is the desktop camera.
- **Phone** (`Desktop/PhoneMode.cs`, built with `SOUNDSTAGE_PHONE` defined): the same mouse hand driven by touch, plus touch gestures for the camera. `PhoneAR` (ARCore through AR Foundation) puts the scene into the real room; `PhoneHands` shows the user's hand from the camera (see PORTING-NOTES.md).
- **`OVRSafe.Available`** guards every OVRPlugin call, so the PC and phone builds run without Meta's runtime.

### Physics layers

Touch and plugging are trigger / collision events, so the layer collision matrix (Project Settings > Physics) decides what can touch what:

| Layer | Set on | Collides with |
|---|---|---|
| 9 manipOnly | every `manipObject` (controls, handles) | the hands only, so controls never push each other |
| 10 manipulator | the hands' grab colliders, fingertip pokers | Default, manipOnly, manipulator, jacks, tapes |
| 12 jacks | jacks and plugs | the hands and other jacks / plugs (a plug finds a jack by touching it) |
| 13 tapes | tapes | the hands and tape decks |
| 14 tapedeck | the slot on samplers, drums, loopers | tapes only |

## Saving and loading

- A patch is XML: `SaveLoadInterface.BuildSet` asks every `deviceInterface` for its `InstrumentData` (position, rotation, scale, an ID, the device's settings, and cable connections by jack ID). `xmlSaveLoad` writes and reads it, and `LoadFromSet` spawns and fills the devices.
- `xmlUpdate` brings old saves up to date. Keep old fields loadable: people have years of patches.
- Examples are saved patches unpacked from `StreamingAssets/Examples.tgz` (`exampleManager`). Both `.tgz` archives are rebuilt from the repository's root `Samples/` and `Examples/` folders by `Editor/Editor_BuildPreprocess.cs` before each build, and are git-ignored.

## Rendering

- **Built-in render pipeline**, single-pass instanced (multiview) on the Quest, Vulkan on the Quest and GLES3 on the phone (ARCore requires it).
- **Glow.** The look of SoundStage is its glow. The original used the Sonic Ether bloom (`SENaturalBloomAndDirtyLens`, an HDR full-screen bloom; GLOW QUALITY HIGH / LOW). The Quest default is now **FAST** (`System/GlowFast.cs`): a hidden camera renders only the glowing parts, using a replacement shader keyed on `RenderType = SSGlow*`. Everything else is drawn as black occluders into a quarter-size target, which is blurred and added to the eye buffer. The seven glow shaders carry the `SSGlow…` RenderType and a pass named `GLOW`. See PORTING-NOTES.md for the details and the traps.
- **`MaterialCache`** shares one material per base / colour / value (jacks, keys, buttons, tapes) so batching and instancing work. Never modify a material it returns.
- **Displays on the GPU:** scopes, loopers, recorders and the filter spectrum upload a tiny one-row texture and draw the picture in a shader (`Resources/Shaders/WaveScope`, `WaveColumns`, `EmissiveColumns`) instead of uploading full images every frame. `DisplayUpdate` skips displays that aren't visible.
- **Distance detail:** `DeviceLOD` hides small parts and labels far away; `GridFarProxy` draws far sequencer grids as one quad.
- **Passthrough** (`System/passthroughControl.cs`) and **occlusion** on Quest 3 / 3S (`System/OcclusionControl.cs`, Meta's Depth API): real hands and objects hide virtual ones. Standard materials are swapped to `Resources/Shaders/StandardOcclusion*` while it runs.

## The settings panel

`CoreClasses/wirePanelComponentInterface.cs`. Most buttons are clones of the prefab's MIDI OUT button made at run time (`CloneButton(name, id, row)`), so new settings don't need prefab edits. Clicks arrive in `hit()` by button ID; the IDs are listed at the top of the file. Settings live in `PlayerPrefs`. `QuestPerformanceSetup` reads the frame rate, resolution and anti-aliasing settings and applies them.

## Platforms and builds

- **`SoundStage` menu in the Editor** (`Editor/QuestBuildMenu.cs`): Build / Patch Quest (dev, fast), Build Quest (release), Build Phone (dev / release), Build Windows (release). Release builds keep their APK or zip with debug symbols in `Build*/releases/<version>/`.
- **Quest:** Meta XR Core SDK 201 (UPM), Oculus XR plug-in, IL2CPP ARM64, Vulkan, ASTC textures.
- **Phone:** the same project. `Editor/PhoneBuild.cs` switches the XR loader from Oculus to ARCore, the graphics API to GLES3 and the package name to `...SoundStagePhone` for the length of the build, then puts everything back. The MediaPipe hand tracker (`PhoneExtras/`) is added to the phone's Gradle project only.
- **Windows:** Mono. With a headset over Link it runs in VR; without one it runs in desktop mode.

## Finding your way in the logs

Scripts log with a `[Tag]` prefix: `[QuestPerformanceSetup]` (fps / CPU / GPU every 15 s), `[Stats]` and `[Perf]` (development builds), `[Hitch]` (any frame over 0.5 s), `[NetSession]`, `[NetSync]`, `[NetClock]` and the other `[Net…]` tags, `[PhoneAR]`, `[PhoneHands]`, `[OcclusionControl]`, `[MIDI]`, `[Audio]`. On a headset or phone, `adb logcat -s Unity` shows them. Release builds skip the periodic status lines and log without stack traces (`System/LogPolicy.cs`; PlayerPrefs `verboseLogs` = 1 brings the periodic lines back); development builds log everything. **TEST HARNESS** in the settings panel (or `-harness` on the PC) makes the app spawn, wire, play and delete devices by itself and logs every step, which is a quick way to shake out crashes.
