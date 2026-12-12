# Porting notes: from the 2017 PC release to Quest, PC and phone

What it took to bring Google's SoundStage (Unity 5/2017, SteamVR, PC only) to Unity 2022.3 on the Meta Quest, a Windows desktop mode and Android phones. It covers what was measured, what didn't work and the traps, so the next person doesn't repeat them. Numbers are from a Quest 3S unless they say otherwise. [ARCHITECTURE.md](ARCHITECTURE.md) maps the code.

## Two passes

- **The first Quest port (2019–2021, tags 0.0.1–0.1.0)** aimed to get SoundStage running on the original Quest with **as few changes as possible**: swap SteamVR for the Oculus Integration, map the controllers, make the Android build work (file-name case matters there, Windows doesn't care), then early hand tracking and thumbstick movement. The original design was left as it was, which kept the port small and easy to follow against Google's code.
- **The 2026 pass** (0.1.1 onwards) went further: Unity 2022.3, a performance pass for the Quest 2 / 3 / 3S, new devices, multiplayer, desktop and phone versions. It also fixed weaknesses in the original design that only showed up on a standalone headset, or with many devices and several players (next section).

## Fixes to the original design

The 2017 code was written for a desktop PC with a fast CPU. On a Quest, and in big patches, some of its patterns turned into crashes, hitches or **audio snaps**. Any stall of the managed runtime also stalls the audio thread, which runs C# in `OnAudioFilterRead`: a garbage-collection pause or a long frame can make the audio buffer run dry, and you hear a click. Most fixes are about keeping work and garbage small and spread out.

- **Cable loops crashed the app.** Audio is pulled through the cables, so A → B → A recursed until the stack overflowed on the audio thread. `signalGenerator.Pull` now gives silence to a generator asked for its signal while it's still computing the same buffer.
- **Allocations on the audio thread.** Generators made fresh `float[]` buffers in every callback, which on a Quest meant regular garbage collections and snaps. They now take buffers from `AudioBufferPool`.
- **Cables made garbage every frame.** Each plug rebuilt its line with `plugPath.ToArray()` every frame: about 12 KB a frame with 17 cables (Unity Profiler), so a collection every few seconds. `omniPlug` now reuses one array (`lineBuf`).
- **Periodic work all landed in the same frame.** Timers that every device starts at the same moment fire together forever. The multiplayer content check ran on all 33 devices in one frame once a second (7 ms and 70 KB of garbage in a single frame). Now each device starts its timer at a **random point in the second** (`NetDevice.CheckContent`), so the checks spread over frames and the frame time stays smooth. Use the same trick for any new per-device timer.
- **Expensive scene-wide searches.** A `FindObjectsOfType` census over everything took ~16 ms; it now runs every 30 s instead of every 5 (`SceneStats`). Anything that searches the whole scene should be rare or cached.
- **Displays copied whole images every frame.** The scope, looper, recorder and filter spectrum built and uploaded full textures on the CPU. They now upload one row of data and draw in a shader. The scope's analysis took ~10 ms with long time settings; it now keeps the min / max of every 64-sample block on the audio thread and reads those (`scopeViz`, same result).
- **The looper threw on odd loop lengths** (an `IndexOutOfRangeException` in every audio callback); lengths are kept even.
- **Clipping sounded like a bug.** With many devices the summed output clipped ("garbled with many modules"); a limiter on the output fixed it, and the load LED and red cables now show it.
- **MIDI on the PC** used the midi-dot-net DLL, which corrupted memory, stopped after one note and hung on quit. MIDI now uses the Windows MIDI API directly.
- **The camera device re-rendered the whole scene every frame** (72 → 33 fps). Its preview now renders at a third of the frame rate, only while its screen is in view.

## Engine and SDK

- **Unity 2022.3.62f3**, built-in render pipeline. The upgrade itself was mostly mechanical. The work was in performance, input and stereo rendering.
- **Meta XR Core SDK 201** (UPM, from Meta's scoped registry `https://npm.developer.oculus.com`, scope `com.meta.xr`) with the Oculus XR plug-in 4.5. It replaced the old Oculus Integration (OVRPlugin 1.89), which predated the Quest 3S: its device list made a 3S run in compatibility mode as a Quest 3, or be reported as a Quest 2. **SDK 201 is the last release for Unity 2022.3**; newer ones need Unity 6. Script and prefab GUIDs carried over, so scenes and prefabs needed no edits.
- **Hand skeleton:** kept on Meta's OVR skeleton (`Resources/OculusRuntimeSettings.asset`, `handSkeletonVersion: 0`). The SDK's default OpenXR skeleton has other bones and joint axes, and the fingertip touch, held tools, hand drumming and multiplayer hand sync are built for the OVR one.
- **Input:** Active Input Handling = Input Manager (Old). "Both" isn't allowed on the Quest. Controllers go through OVRInput (`CoreClasses/QuestInput.cs`). The original Vive code's names are inverted: `"...R"` means the **left** controller, and the left rig root is mirrored (`localScale -1, 1, 1`).
- **Project Setup Tool items deliberately not applied:** minimum API 32 (would drop phones below Android 12); passthrough enabled in OVRManager (holds the CPU/GPU clocks down, see below); GPU skinning (crashed with hands + video); "recommended MSAA" (overrides our setting); regenerating the Android manifest (ours carries the multiplayer permissions). Their warnings are expected.
- **64-bit only (ARM64), IL2CPP** on Android, **Mono** on Windows. Textures **ASTC** (set in Player Settings > Android; `EditorUserBuildSettings.androidBuildSubtarget` set from a script does nothing in 2022.3).

## Stereo rendering

- **Single-pass instanced (multiview).** Every custom shader needs the stereo macros (`UNITY_VERTEX_INPUT_INSTANCE_ID`, `UNITY_VERTEX_OUTPUT_STEREO`, `UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX`). The fixed-function shaders (3D text, 3D UI) were rewritten as vertex/fragment shaders.
- **Full-screen effects** read and write texture arrays with the eye index. In the old bloom, `_Bloom0`–`_Bloom7` must not be declared in Properties ("Dimensions must match", 2D vs 2DArray); bind them with `Shader.SetGlobalTexture`. `_MainTex` must stay declared or the screen goes grey.
- **Vulkan flips images vertically.** Under `UNITY_UV_STARTS_AT_TOP` a full-screen pass needs `uv.y = 1 - uv.y`, and so does anything that samples the result. Flipping in *each* pass of a chain gives a mirrored ghost; flip once.

## Performance: what mattered

The Quest's GPU is the limit, not the CPU, in all but the biggest patches.

| Change | Effect |
|---|---|
| MSAA setting (ANTI-ALIASING 4X / 2X / OFF, default 2x) | 34 devices: 4x 46–50 fps, 2x 62–68, off 67–72 (Quest 3) |
| Camera device preview at a third of the frame rate, only when its screen is in view | was the biggest single cost (72 → 33 fps) |
| Shared materials (`System/MaterialCache.cs`) + GPU instancing on every material | draw calls ~2750 → ~2100; fewer submissions, GPU unchanged |
| Displays drawn by shaders from one-row textures (scope, looper, recorder, spectrum) | 512 bytes per frame instead of 128 KB uploads |
| Distance detail (`DeviceLOD`), far sequencer grids as one quad (`GridFarProxy`) | fewer small draws far away |
| Glow: FAST instead of the full-screen bloom (below) | GPU ~11 → ~6 ms in small scenes; holds 120 Hz |
| AUTO resolution: our own controller stepping `eyeTextureResolutionScale` 0.7–1.2 | sharper when there's headroom, keeps the frame rate when not |
| CPU fixes found with the Unity Profiler (scene census every 30 s, staggered device checks, no per-frame garbage in cables, scope analysis on 64-sample min/max blocks) | big patch 30–45 → 80–84 fps at 120 Hz, CPU 18–30 → ~13 ms |
| Frame rate setting 72 / 80 / 90 / 120 Hz (default 72) | |

- **Passthrough holds the clocks down.** While the passthrough *feature* runs, the runtime keeps CPU/GPU at levels 3/2, even with the layer hidden. So turning passthrough off disables the layer, then 1 s later sets `isInsightPassthroughEnabled = false`, then re-requests the performance levels (`passthroughControl.cs`). Tearing the system down with the layer still alive hung after a few toggles. Leave OVRManager's "passthrough enabled" off in the scene.
- **Meta's dynamic resolution** (`renderViewportScale`) renders into part of the eye texture, and a full-screen effect that reads the whole texture smears it ("trippy"). It's offered as RESOLUTION: META only while the full bloom is off.
- **Fixed foveated rendering** only applies when the scene renders straight into the eye buffer, which the old HDR bloom prevented. The Vulkan Subsampled Layout setting is on but measured no difference.
- **Tried and dropped:** merging each device's fixed parts into one mesh (almost every renderer turned out to be part of a live control a script reaches into); R11G11B10 HDR for the old bloom (no alpha, so passthrough broke); rendering the glow every other frame (visible lag); excluding the menus from the glow (they looked dead).
- Measure with `OVRPlugin.GetPerfMetricsFloat` (App CPU / GPU time, logged every 15 s by `QuestPerformanceSetup`), OVR Metrics Tool, or the Unity Profiler connected to the headset. Only compare runs at the same CPU/GPU level.

## The glow (`System/GlowFast.cs`)

The original's glow was a full-screen HDR bloom: the scene rendered into an MSAA'd FP16 target, then several blur passes, about 5 ms of GPU on a Quest 3S, and no foveated rendering. FAST replaces it:

- A hidden camera renders each eye with a **replacement shader** keyed on `RenderType`. The glowing shaders have `RenderType = SSGlow…` and a pass named `GLOW` (`UsePass` picks it up). Every other opaque object draws as a black occluder, so glow doesn't shine through things. The target is quarter size, RGB111110Float, 4x MSAA (thin lines beaded without it). It's blurred with a dual filter and added onto the eye buffer at `CameraEvent.AfterForwardAlpha`.
- **Render it in `OnPreCull`** with `Graphics.ExecuteCommandBuffer`, not inside the main camera's stereo pass (that corrupted the eye buffer).
- **Eye matrices** come from the XR display subsystem's render parameters. `Camera.GetStereoViewMatrix` was a frame stale, which stuck the glow to the headset. Copy the main camera's field of view, or LODs differ and glow outlives the part it belongs to.
- **Range:** glow fades out between 60% and 100% of a range that follows the CPU budget (2–5 m, gliding at 0.5 m/s), via the global `_SSGlowFadeEnd`. LOD bias is ×0.6 during the glow render.
- With passthrough the composite adds (`One One`) instead of blending, so glow spills over the real world.

## Passthrough occlusion (Quest 3 / 3S, `System/OcclusionControl.cs`)

Meta's Depth API: `EnvironmentDepthManager` uploads the headset's depth map each frame and turns on the global keyword `SOFT_OCCLUSION` or `HARD_OCCLUSION`. Shaders that include `EnvironmentOcclusionBiRP.cginc` then fade out where something real is nearer.

- Our vertex/fragment shaders get `META_DEPTH_VERTEX_OUTPUT`, `META_DEPTH_INITIALIZE_VERTEX_OUTPUT` and `META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY`.
- **Unity's Standard shaders can't be edited**, so while occlusion runs, materials on Standard / Standard (Specular setup) are switched to look-alike surface shaders (`Resources/Shaders/StandardOcclusion*`) and back afterwards. Find them by **shader name**, not by `Shader.Find("Standard")`.
- **Surface shader trap:** Unity decides which `Input` fields a surface shader uses from one analysis compile with *no keywords on*. There the occlusion code is compiled out, so `worldPos` looked unused, was never filled in, and nothing was occluded (Meta's own example has the same pattern). Fix: define `SOFT_OCCLUSION` under `SHADER_TARGET_SURFACE_ANALYSIS` before the include. Opaque surface shaders also need `keepalpha` plus `color.a = 1` before the occlusion, or they turn see-through in passthrough.
- Needs `com.oculus.permission.USE_SCENE` in the manifest, asked for on first use.
- The glow camera renders each eye as a mono camera, so the right eye's glow uses the left eye's depth reprojection (slightly off at edges).
- The blue hand model is hidden while occlusion runs (HAND MODEL setting; your real hand is visible). A depth bias keeps the fingertip spheres always on top.

## Hand tracking (Quest)

- Hands mode: the grab point sits at the real pinch, the grab area shrinks to a 2 cm sphere, and the selection holds once the pinch passes 0.3 (fingers closing would otherwise hop it onto a neighbour). Controls win over the move handles.
- Fingertip touch through 8 mm trigger spheres (`FingertipPoker`). Buttons are intentionally not finger-pressable (too easy to hit by accident).
- **GPU skinning crashed** with hands plus the video player on GLES (Unity issue UUM-85194); skinning is on the CPU.
- Held tools (drumsticks, maracas, mic) follow the hand's bones, with a per-tool calibration.
- Middle and ring pinches were turned off: Quest hand tracking reads them unreliably and they fired by accident.

## Audio on the Quest

- The audio-thread rules (no allocations, cable loops broken, a limiter on the output) are under "Fixes to the original design" above.
- **Microphone** through Android's low-latency AAudio path (`Assets/Plugins/Android/SoundStageMic.cpp`), not Unity's Microphone class (latency, crackles, a silent first run).
- **Smaller audio buffer on Android:** the project's 512-sample DSP buffer queues about 43 ms on a Quest, and its audio thread is only ~6–7% busy, so Android runs at 256 (~21 ms; `AudioLatency.androidBuffer`, set once at start-up before anything plays). Every instrument and the microphone answer sooner. The PC keeps 512.

### Audio delay calibration: lining up what each device's speaker plays

This was one of the biggest wins for multiplayer. Every player runs its own audio engine from a shared clock (see MULTIPLAYER.md), so the engines can be perfectly in step and the *sound* still not be: each device takes a different time from mixing a sample to that sample leaving its speaker. Before this, a phone in a Quest-hosted session played noticeably behind, and a Quest 3 behind a Quest 2.

- **What the system reports isn't the whole delay.** `AudioLatency.OutputSeconds` adds Unity's queued buffers and Android's own output path (`AudioManager.getOutputLatency`, a hidden call that phones answer with 100–200 ms). But a Quest's sound then goes through Meta's audio system as well. Measured with a microphone, a Quest 3 took **85 ms** to its speaker where Android and Unity accounted for 29, so **+55 ms** was missing. A Quest 3S measured the same, and a Quest 2 needed nothing extra. A phone measured 121 ms against its reported 130 (−10). These are the per-model defaults now (`Quest3DelayMs`). The Meta plugin has no Quest 3S entry, so a standalone headset type newer than the Quest 3 gets the Quest 3's figure.
- **AUDIO DELAY** (settings panel, −/+ in 5 ms steps, −200 to +400 ms, saved per device in PlayerPrefs `audioDelayMs`) sits on top of the estimate for fine-tuning by ear: if this device sounds late against the others, turn it up.
- **CALIBRATE AUDIO DELAY** (`System/AudioCalibration.cs`) measures it with the device's own mic:
  - For about 4 s the whole mix is replaced by silence and 8 short clicks 0.4 s apart. The component sits last on the AudioListener so it can silence everything else.
  - On the audio thread, each click's mixing time is stamped on the monotonic clock (`MicNative.NowNanos`).
  - The microphone runs through AAudio (`SoundStageMic.cpp`) with the "unprocessed" input preset (no echo cancelling or noise suppression, which would eat the clicks) and timestamps saying when each sample *arrived*, so the mic's own delay drops out.
  - First loud sample after each click, minus the click's mixing time, gives that click's delay (anything over 450 ms is ignored). The median of the 8 is the result.
- **Conditions:** the built-in speaker and mic (no headphones or Bluetooth), volume up, a quiet room. **A Quest mutes its microphone the moment the headset comes off** (logcat `AS.AudioService: Mic mute true`, then the recording is all zeros), so whoever wears it holds still for the few seconds. The PC has no AAudio mic path; set it by ear there.
- **How it's used:** `NetClock` compares clocks *as heard*: each device's measure phase minus its own total delay (and the same for LFO phases). Each engine runs that much ahead of the host's, so the beats line up in the room, not just in the audio buffers.

## Desktop (PC) mode

Without a headset the Windows build runs as a desktop app: a fly camera (`NetSpectator`), a mouse-driven hand picking by ray (`DesktopMode`), and keys played by clicking. Every OVRPlugin call is guarded by `OVRSafe.Available`; without that, the missing runtime threw every frame. MIDI uses the Windows MIDI API directly (`MIDImaster.cs`); the old midi-dot-net DLL corrupted memory and hung on quit.

## The Android phone version

- Same project, built by `Editor/PhoneBuild.cs`: no Oculus loader, own package name, rotates with the phone, VR entries stripped from the generated manifests, and `SOUNDSTAGE_PHONE` defined. Everything is put back afterwards, so the Quest settings never change in git.
- **AR VIEW** (`Desktop/PhoneAR.cs`): AR Foundation / ARCore 5.2. The ARCore loader is only on during phone builds, with "initialize on start" off. **ARCore needs GLES3** (the build fails on Vulkan), so the phone build is GLES3 only. The camera rig is driven by ARCore's colour-camera pose, and joining a headset's room uses the same two-spot alignment as headsets (tap the spots with MARK SPOT).
- **Camera hand tracking** (`Desktop/PhoneHands.cs`, MediaPipe Tasks hand landmarker via a small Java bridge in `PhoneExtras/`): shown on the phone and to the other players, but **presence only**. On a Galaxy S20 Ultra it ran 10–12 times a second, 80–100 ms behind, and its distance wobbled by centimetres (ARCore depth near the fingers often hits what's behind them). The control code is still in (PlayerPrefs `phoneHandsControl` = 1); try again on newer phones. Notes are at the top of the file.
- **App icon:** the project's only icon is the logo on a transparent background. Phone launchers put such a legacy icon on a backplate of their own (a Samsung tinted it yellow), so the phone build sets proper Android adaptive icons (white background layer, logo in the 66% safe zone) from `Assets/Textures/AppIcon`.
- **Label fonts:** the original release's Myriad Pro, Arial Bold and Liquid Crystal weren't redistributable. Replacing a TextMesh font with a "similar" one isn't enough: labels are sized by hand to the font, and Unity centres the text on the font's ascender and descender. The replacements (`Assets/third_party/Fonts`, `OFL-*.txt` say how) were scaled with fontTools to the originals' cap height and average advance width and given their line metrics; then every label fit unchanged. Put the new file under the old `.meta` to keep the GUID.
- **Unity reuses the Gradle project between builds:** anything copied into it for one build (the phone's Java file and model) must be removed for the next (the Quest build failed compiling a leftover Java file).

## Things that cost time

- **Development builds pop up Unity's error console** over the picture on any error. Hide it in desktop builds.
- **Re-centring a Quest** (holding the Meta button) breaks same-room alignment.
- **The headset's proximity sensor** sleeps it when taken off. For two-headset tests, turn it off (`adb shell am broadcast -a com.oculus.vrpowermanager.prox_close`).
- **After a bad sample unpack** on the Quest: `adb shell pm clear com.HardLightLabsLLC.SoundStage`.
- **IL2CPP occasionally fails** with heap corruption or CLR errors during long Editor sessions; restarting Unity fixes it.
- **Releases:** keep each build's debug symbols (the release menu items do). A crash report without symbols can't be decoded later.

## Ideas not done yet

- Unity 6 with the newest Meta SDK and Unity OpenXR: Meta (the Oculus XR plug-in is deprecated); Meta XR Audio instead of the Oculus Spatializer.
- Automatic co-location with Meta's shared spatial anchors (manual two-spot alignment works today).
- A live label batcher (~665 label draws → ~40) and cheaper glow shells, if more GPU headroom is needed.
- Point-and-pinch control for the phone camera hand (a ray through the fingertip; the hand's position across the picture is accurate, its distance isn't).
- MIDI on the headset itself (android.media.midi or RTP-MIDI); the PC is the MIDI hub today.
