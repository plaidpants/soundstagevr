# The native code

SoundStage has two pieces of C/C++. Everything else is C#.

| | What | Where | Built how |
|---|---|---|---|
| **SoundStageNative** | DSP helpers for the audio thread: oscillator, sample player, envelope, noise, drum, maraca, gate, fader, reverb comb filters, buffer maths, waveform drawing | `Assets/SoundStageNative/SoundStageNative/` (`main.cpp`, `main.h`, `Filter.cpp`, `Filter.h`) | Windows: Visual Studio project in the same folder → `x64/Release/SoundStageNative.dll`. Android: `Assets/Plugins/Android/src/build_plugin.cmd` → `Assets/Plugins/Android/libs/<abi>/libSoundStageNative.so` (prebuilt in git) |
| **SoundStageMic** | Low-latency microphone input on Android through AAudio | `Assets/Plugins/Android/SoundStageMic.cpp` | Nothing to do: a source plugin, compiled by IL2CPP as part of every Android build |

## SoundStageNative

Called from C# with `[DllImport("SoundStageNative")]` (about 50 call sites, mostly in the `*SignalGenerator.cs` files). Every function is plain C (`extern "C"`) working on float arrays that C# passes in: there's no state inside the library, and anything that must persist between buffers (oscillator phase, envelope position, filter memory) is owned by the C# object and passed by reference (`double& _phase`, `int& curFrame`…). That keeps it thread-safe as long as each generator only calls it from its own `processBuffer`.

Most generators also have a C# path: `signalGenerator.useNativeIfAvailable` (true by default) picks the native one.

### What's in it

| Group | Functions | Used by |
|---|---|---|
| Buffer maths | `SetArrayToFixedValue`, `SetArrayToSingleValue`, `MultiplyArrayBySingleValue`, `AddArrays`, `CopyArray`, `DuplicateArrayAndReset`, `combineArrays` | everywhere (mixing, gain, clearing) |
| Signal tests | `CountPulses`, `GetBinaryState`, `IsPulse` | trigger / gate inputs (sequencers, drums, samplers) |
| Oscillator | `OscillatorSignalGenerator` (wave shape blend, frequency and amplitude inputs, phase by reference) | Oscillator |
| Keys | `KeyFrequencySignalGenerator`, `XylorollMergeSignalsWithOsc`, `XylorollMergeSignalsWithoutOsc` | Keyboard, XyloRoll |
| Envelope | `ADSRSignalGenerator` | ADSR, Keyboard / XyloRoll / Timeline envelopes |
| Sample playback | `ClipSignalGeneratorD` (double-precision play position, 2026-11: long samples no longer drift); the original float `ClipSignalGenerator` is no longer called | Sampler (`clipPlayerComplex`), drum pads and simple players (`clipPlayerSimple`). The sample array is passed as a pointer (`void* clip`): C# pins it with a `GCHandle` (`samplerLoad`) so it can't move while the native code reads it |
| Noise, drum, maraca, gate | `NoiseProcessBuffer`, `DrumSignalGenerator`, `MaracaProcessBuffer`, `MaracaProcessAudioBuffer`, `GateProcessBuffer` | those devices |
| Mixer / fader | `processFader` | Mixer crossfader |
| Reverb | `addCombFilterSignal`, `processCombFilterSignal`, `lowpassSignal` (Filter.cpp holds the filter class) | Reverb, Filter |
| Microphone gain | `MicFunction` | Microphone device (copies the mic signal with gain) |
| Display | `ProcessWaveTexture` (draws a waveform into a pixel buffer) | no longer called: the oscillator, scope, looper and recorder now draw in shaders (`Resources/Shaders/WaveScope`, `WaveColumns`) |
| Saving | `CompressClip` (scales a whole recording down if its peak is over 1, before it's written as 16-bit) | `bufferToWav` |
| Leftovers from 2017 | `LoganTest`, `ColorTest` | test functions, not called; harmless to keep |

### Building

**Android** (`build_plugin.cmd`, which runs `build_plugin.ps1`):
- Uses the NDK that ships with Unity 2022.3.62f3 (found automatically, or pass its path). Close Unity first so it reimports the new libraries cleanly.
- Calls the NDK's `clang++` directly for `arm64-v8a` (API 29) and `armeabi-v7a`, with `-O2 -static-libstdc++ -Wl,-z,max-page-size=16384 -s`, and copies the results into `Assets/Plugins/Android/libs/<abi>/`. (`ndk-build` with `Android.mk` / `Application.mk` is kept as a fallback, but it can't handle spaces in the project path.)
- The `max-page-size=16384` flag makes the library 16 KB-aligned, as Android 15+ devices want. **The libraries in git were built before that flag was added**, so Unity's build log still warns about them: rebuilding once fixes it.
- The project ships ARM64 only; the armeabi-v7a library is built but not used by the Quest or phone builds.

**Windows:** open `SoundStageNative.vcxproj` in Visual Studio (Desktop C++ workload), build **Release | x64**. Unity picks up `x64/Release/SoundStageNative.dll` (also used by the Editor on Windows). Close Unity first, or it keeps the DLL locked.

**macOS / iOS** (not done): would need a `.bundle` (macOS) or a static library (iOS) built from the same two `.cpp` files. The code is plain C++ with no platform calls, so it should compile unchanged.

### Changing it
- Keep signatures in step with the C# `[DllImport]` declarations: a mismatch doesn't fail to build, it corrupts memory at run time.
- No allocations, locks or file access: it runs on the audio thread.
- Rebuild **both** Windows and Android, and commit the built files; nobody else can build them without the toolchains.

## SoundStageMic (Android microphone)

`Assets/Plugins/Android/SoundStageMic.cpp` opens the microphone with **AAudio** in low-latency mode instead of Unity's `Microphone` class (16 kHz OpenSL ES with 16–64 ms chunks on the Quest, crackles, and a silent first run). AAudio's callback writes into a ring buffer; each Microphone device's `processBuffer` reads straight out of it on Unity's audio thread, resampled to the output rate with a tiny rate trim to follow the drift between the two clocks.

- **Source plugin:** a `.cpp` in `Plugins/Android` is compiled by IL2CPP into the app; there's no separate `.so`. C# calls it with `[DllImport("__Internal")]` (`MicNative` in `Microphone/MicrophoneSignalGenerator.cs`).
- **AAudio is loaded with `dlopen`**, so nothing extra is linked and the app still starts on devices without it (it falls back to Unity's microphone).
- **Functions:** `SSMic_Start(preset, exclusive)` / `SSMic_Stop`, `SSMic_OpenReader` / `SSMic_Read` / `SSMic_CloseReader` (one reader per Microphone device), `SSMic_Info`, `SSMic_Stats`, `SSMic_ErrorText`, `SSMic_Running`, and for audio delay calibration `SSMic_NowNanos` (the monotonic clock), `SSMic_Written`, `SSMic_Timestamp` (when a frame reached the mic) and `SSMic_Copy`.
- **Input preset:** default 9, "unprocessed" (no echo cancelling or noise suppression). On the Quest 3 it's the only preset that gets the low-latency path, and calibration needs it, since echo cancelling removes the clicks. The MIC setting steps through the presets.
- **On a Quest the microphone is muted while the headset is off** (logcat `AS.AudioService: Mic mute true`); the stream keeps running and delivers silence.
