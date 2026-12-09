// Copyright 2017 Google LLC
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//      http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

// masterControl: the app-wide singleton (masterControl.instance), in the scene.
// * The clock: BPM, measure phase and count, advanced sample by sample in
//   OnAudioFilterRead; beatUpdateEvent / beatResetEvent drive the sequencers (through
//   beatTracker). Multiplayer nudges it with AdjustClock / SlewClock (Net/NetClock.cs).
// * Glow (quality, level, brightness: ApplyGlow / GlowFast or the Sonic Ether bloom),
//   wire display mode, environment, passthrough state, the current platform.
// * Save folders (SaveDir and the samples / recordings paths; see STORAGE.md) and opening
//   them in Explorer on the PC.
// More in docs/ARCHITECTURE.md.

using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public class masterControl : MonoBehaviour {

  public static masterControl instance;
  public UnityEngine.Audio.AudioMixer masterMixer;
  public static float versionNumber = .77f; // save-file format; .77 (2026-11): LOOP/ONCE etc., see SaveLoadInterface.UpgradeOldData

  public enum platform {
    Vive,
    NoVR,
    Oculus
  };

  public platform currentPlatform = platform.Vive;

  public Color tipColor = new Color(88 / 255f, 114 / 255f, 174 / 255f);

  public AudioSource backgroundAudio, metronomeClick;
  public GameObject exampleSetups;

  public UnityEngine.UI.Toggle muteEnvToggle;

  public float bpm = 120;
  public float curCycle = 0;

  public double measurePeriod = 4;

  public int curMic = 0;
  public string currentScene = "";

  public delegate void BeatUpdateEvent(float t);
  public BeatUpdateEvent beatUpdateEvent;

  public delegate void BeatResetEvent();
  public BeatResetEvent beatResetEvent;

  public bool showEnvironment = true;
  double _sampleDuration;
  double _measurePhase;

  public SENaturalBloomAndDirtyLens mainGlowShader;
  // Set by passthroughControl while passthrough is shown.
  public bool passthroughActive = false;
  public float glowVal = 1;

  public string SaveDir;

  public bool handlesEnabled = true;
  public bool jacksEnabled = true;

  void Awake() {
    instance = this;
    Debug.Log("[SoundStage] version " + Application.version + " (save format " + versionNumber + ")");
    _measurePhase = 0;
    _sampleDuration = 1.0 / AudioSettings.outputSampleRate;

    if (!PlayerPrefs.HasKey("glowVal")) PlayerPrefs.SetFloat("glowVal", 1);
    if (!PlayerPrefs.HasKey("envSound")) PlayerPrefs.SetInt("envSound", 1);

    glowVal = PlayerPrefs.GetFloat("glowVal");
    setGlowLevel(glowVal);
    // FAST (GlowFast) by default on Android (headset and phone), HIGH on the PC
    setGlowQuality(PlayerPrefs.GetInt("glowQuality", Application.platform == RuntimePlatform.Android ? 3 : 2));
    if (PlayerPrefs.HasKey("emissionBrightness")) setEmissionBrightness(PlayerPrefs.GetFloat("emissionBrightness"));
    else setEmissionLevel(PlayerPrefs.GetInt("emissionLevel", 0)); // (the old stepped setting)
    // 3D audio (binaural) setting: saved, and now switchable in the in-game settings
    // panel too (before, only the desktop UI's audio settings set it, so on the Quest it
    // was always off)
    // Default: ALL on the headset (hearing where things are helps find them to play),
    // OFF on the PC (it records / broadcasts the session). The button's choice is saved.
    int binauralDefault = Application.platform == RuntimePlatform.Android ? (int)BinauralMode.All : (int)BinauralMode.None;
    BinauralSetting = (BinauralMode)Mathf.Clamp(PlayerPrefs.GetInt("audioBinaural", binauralDefault), 0, 2);

    if (PlayerPrefs.GetInt("envSound") == 0) {
      MuteBackgroundSFX(true);
      muteEnvToggle.isOn = true;
    }

    SaveDir = Application.persistentDataPath + Path.DirectorySeparatorChar + "SoundStage";
    ReadFileLocConfig();
    Directory.CreateDirectory(SaveDir + Path.DirectorySeparatorChar + "Saves");
    // MySamples (2026-11-22): made empty by the original app and never read - your own
    // samples go in Samples/Custom. No longer made; an empty one is removed.
    try {
      string oldDir = SaveDir + Path.DirectorySeparatorChar + "MySamples";
      if (Directory.Exists(oldDir) && Directory.GetFileSystemEntries(oldDir).Length == 0) Directory.Delete(oldDir);
    } catch (System.Exception) { }

    beatUpdateEvent += beatUpdateEventLocal;
    beatResetEvent += beatResetEventLocal;

    setBPM(120);

    GetComponent<sampleManager>().Init();
  }

  public void toggleInstrumentVolume(bool on) {
    masterMixer.SetFloat("instrumentVolume", on ? 0 : -18);
  }


  void ReadFileLocConfig() {
    if(File.Exists(Application.persistentDataPath + Path.DirectorySeparatorChar + "fileloc.cfg")) {
      string _txt = File.ReadAllText(Application.persistentDataPath + Path.DirectorySeparatorChar + "fileloc.cfg");
      if (_txt != @"x:/put/custom/dir/here" && _txt != "") {
        _txt = Path.GetFullPath(_txt);
        if (Directory.Exists(_txt)) SaveDir = _txt;
      }
    } 
  }

  public void toggleHandles(bool on) {
    handlesEnabled = on;
    handle[] handles = FindObjectsOfType<handle>();
    for (int i = 0; i < handles.Length; i++) {
      handles[i].toggleHandles(on);
    }
  }

  public void toggleJacks(bool on) {
    jacksEnabled = on;
    omniJack[] jacks = FindObjectsOfType<omniJack>();
    for (int i = 0; i < jacks.Length; i++) {
      jacks[i].GetComponent<Collider>().enabled = on;
    }

    omniPlug[] plugs = FindObjectsOfType<omniPlug>();
    for (int i = 0; i < plugs.Length; i++) {
      plugs[i].GetComponent<Collider>().enabled = on;
    }
  }

  drumDeviceInterface mostRecentDrum;
  public void newDrum(drumDeviceInterface d) {
    if (mostRecentDrum != null) mostRecentDrum.displayDrumsticks(false);
    mostRecentDrum = d;
    d.displayDrumsticks(true);

  }

  // Glow quality (2026-11): 2 = high (original 8-octave bloom), 1 = low (5 octaves from
  // quarter resolution, much cheaper), 3 = fast (2026-12-09, System/GlowFast: only the
  // glowing parts, blurred from a small texture, and the scene renders straight to the
  // eye buffer). The glow slider still sets the intensity, and 0 switches it off entirely.
  public int glowQuality = 2;
  public GlowFast glowFast;
  public static string GlowQualityName(int q) { return q == 3 ? "FAST" : q == 1 ? "LOW" : "HIGH"; }
  public void setGlowQuality(int q) {
    glowQuality = Mathf.Clamp(q, 1, 3);
    PlayerPrefs.SetInt("glowQuality", glowQuality);
    ApplyGlow();
    Debug.Log("[masterControl] glow quality " + GlowQualityName(glowQuality) + ", level " + glowVal.ToString("F2"));
  }

  // Which glow runs: the bloom (HIGH / LOW), GlowFast (FAST) or neither (level 0)
  void ApplyGlow() {
    if (mainGlowShader == null) return;
    bool on = glowVal > 0.001f, fast = glowQuality == 3;
    mainGlowShader.bloomIntensity = Mathf.Lerp(0, .05f, glowVal);
    mainGlowShader.lowQuality = glowQuality == 1;
    // At zero glow, switch the image effect off entirely rather than running the full
    // bloom chain at zero strength. With no OnRenderImage on the camera, Quest renders
    // straight into the eye buffer (cheaper, and foveated rendering takes effect).
    mainGlowShader.enabled = on && !fast;
    if (fast && glowFast == null) glowFast = mainGlowShader.gameObject.AddComponent<GlowFast>();
    if (glowFast != null) {
      glowFast.intensity = mainGlowShader.bloomIntensity;
      glowFast.enabled = on && fast;
    }
    UpdateCameraHDR();
    QuestPerformanceSetup.GlowChanged(); // (Meta's dynamic resolution only works without the bloom)
  }

  // Global brightness of the glowing (emissive) shaders: WaveScope, GlowText,
  // SEAdditiveReverseCull, SEEmissiveTextured, SEParticlesAdditive all multiply their
  // exp(_EmissionGain * k) by exp(_SSEmissionOffset). Bright emissive colours clip per
  // channel on an 8-bit display and go pastel/white; turning this down keeps their hue.
  public static readonly float[] emissionLevels = { 1f, 0.9f, 0.8f, 0.7f, 0.6f, 0.45f };
  public int emissionLevelIndex = 0;
  public void setEmissionLevel(int index) {
    emissionLevelIndex = ((index % emissionLevels.Length) + emissionLevels.Length) % emissionLevels.Length;
    PlayerPrefs.SetInt("emissionLevel", emissionLevelIndex);
    Shader.SetGlobalFloat("_SSEmissionOffset", Mathf.Log(emissionLevels[emissionLevelIndex])); // a log: the glow shaders compute exp(gain * 5 + offset), so this multiplies brightness
    emissionBrightness = emissionLevels[emissionLevelIndex];
    Debug.Log("[masterControl] glow brightness " + Mathf.RoundToInt(emissionLevels[emissionLevelIndex] * 100) + "%");
  }

  // (2026-11-26) the settings menu's GLOW BRIGHTNESS slider: any value from the dimmest
  // step to full, not just the six steps
  public float emissionBrightness = 1f;
  public void setEmissionBrightness(float b) {
    emissionBrightness = Mathf.Clamp(b, emissionLevels[emissionLevels.Length - 1], 1f);
    PlayerPrefs.SetFloat("emissionBrightness", emissionBrightness);
    Shader.SetGlobalFloat("_SSEmissionOffset", Mathf.Log(emissionBrightness));
  }

  public void setGlowLevel(float t) {
    glowVal = t;
    PlayerPrefs.SetFloat("glowVal", glowVal);
    ApplyGlow();
  }

  // Main camera HDR (2026-11). With HDR on, Unity renders the scene into an intermediate
  // HDR texture even when no image effect runs, then copies it to the eye buffer. Only the
  // glow needs HDR, so with the glow off the camera is LDR and the scene renders straight
  // into the eye buffer (no extra copy, and foveated rendering applies).
  // Keep the Android HDR mode at FP16 (Editor/GlowBufferTools): passthrough needs the
  // alpha channel, which R11G11B10 lacks, and LDR in passthrough loses the glow.
  // passthroughControl also calls this when passthrough changes.
  public void UpdateCameraHDR() {
    if (mainGlowShader == null) return;
    Camera cam = mainGlowShader.GetComponent<Camera>();
    if (cam == null) return;
    bool hdr = mainGlowShader.enabled;
    if (cam.allowHDR != hdr) {
      cam.allowHDR = hdr;
      Debug.Log("[masterControl] camera HDR " + (hdr ? "on" : "off") + (hdr ? "" : " (glow off)"));
    }
  }

  public bool tooltipsOn = true;
  public bool toggleTooltips() {

    tooltipsOn = !tooltipsOn;

    touchpad[] pads = FindObjectsOfType<touchpad>();
    for (int i = 0; i < pads.Length; i++) {
      pads[i].buttonContainers[0].SetActive(tooltipsOn);
    }


    tooltips[] tips = FindObjectsOfType<tooltips>();
    for (int i = 0; i < tips.Length; i++) {
      tips[i].ShowTooltips(tooltipsOn);
    }
    return tooltipsOn;
  }

  public bool examplesOn = true;
  public bool toggleExamples() {
    examplesOn = !examplesOn;

    if (!examplesOn) {
      // hide only the shelf and logo: the example's devices stay where they are (they
      // were children of exampleParent and went with it)
      GameObject prevParent = GameObject.Find("exampleParent");
      if (prevParent != null) {
        for (int i = prevParent.transform.childCount - 1; i >= 0; i--) prevParent.transform.GetChild(i).SetParent(null, true);
        Destroy(prevParent);
      }
    }
    exampleSetups.SetActive(examplesOn);
    return examplesOn;
  }

  public bool dialUsed = false;

  public void MicChange(int val) {
    curMic = val;
  }

  public void MuteBackgroundSFX(bool mute) {
    PlayerPrefs.SetInt("envSound", mute ? 0 : 1);
    if (mute) {
      backgroundAudio.volume = 0;
    } else backgroundAudio.volume = .02f;
  }

  void beatUpdateEventLocal(float t) { }
  void beatResetEventLocal() { }

  public void setBPM(float b) {
    bpm = Mathf.RoundToInt(b);
    measurePeriod = 480f / bpm;
    _measurePhase = curCycle * measurePeriod;
  }

  public void resetClock() {
    _measurePhase = 0;
    curCycle = 0;
    measureCount = 0;
    beatResetEvent();
  }

  bool beatUpdateRunning = true;
  public void toggleBeatUpdate(bool on) {
    beatUpdateRunning = on;
  }

  int lastBeat = -1;
  void Update() {
    if (lastBeat != Mathf.FloorToInt(curCycle * 8f)) {
      metronomeClick.Play();
      lastBeat = Mathf.FloorToInt(curCycle * 8f);
    }
  }

  // Multiplayer (Net/NetClock.cs): the measure position in seconds, and corrections
  // towards the host's clock, applied on the audio thread: AdjustClock jumps (joining,
  // a reset), SlewClock runs the clock up to 3% fast or slow until the gap is closed,
  // so no beat is skipped or played twice.
  public double MeasurePhaseSeconds { get { return _measurePhase; } }
  public bool BeatRunning { get { return beatUpdateRunning; } }
  // measures played since the clock started (multiplayer: sequencer steps are lined up
  // against it, and joined headsets take the host's count)
  public long measureCount;
  public void AddMeasures(long n) { System.Threading.Interlocked.Add(ref measureCount, n); }
  // volatile flags hand a request from the main thread to the audio thread: the value is
  // written first, then the flag; OnAudioFilterRead takes it at the start of a buffer.
  volatile bool clockAdjustPending;
  double clockAdjust;
  public void AdjustClock(double seconds) {
    clockAdjust = seconds;
    clockAdjustPending = true;
    SlewClock(0);
  }
  public static double maxSlewRate = .03;
  volatile bool clockSlewPending;
  double clockSlewRequest, clockSlewLeft;
  public void SlewClock(double seconds) {
    clockSlewRequest = seconds;
    clockSlewPending = true;
  }

  private void OnAudioFilterRead(float[] buffer, int channels) {
    if (!beatUpdateRunning) return;
    double dspTime = AudioSettings.dspTime;
    if (clockAdjustPending) {
      clockAdjustPending = false;
      _measurePhase += clockAdjust;
      while (_measurePhase >= measurePeriod) { _measurePhase -= measurePeriod; measureCount++; }
      while (_measurePhase < 0) { _measurePhase += measurePeriod; measureCount--; }
    }
    if (clockSlewPending) {
      clockSlewPending = false;
      clockSlewLeft = clockSlewRequest;
    }
    double step = _sampleDuration;
    if (clockSlewLeft != 0) {
      int frames = buffer.Length / channels;
      double rate = clockSlewLeft / (frames * _sampleDuration);
      if (rate > maxSlewRate) rate = maxSlewRate;
      if (rate < -maxSlewRate) rate = -maxSlewRate;
      step = _sampleDuration * (1 + rate);
      clockSlewLeft -= frames * _sampleDuration * rate;
      if (System.Math.Abs(clockSlewLeft) < 1e-6) clockSlewLeft = 0;
    }

    for (int i = 0; i < buffer.Length; i += channels) {
      beatUpdateEvent(curCycle);
      _measurePhase += step;
      if (_measurePhase > measurePeriod) { _measurePhase -= measurePeriod; measureCount++; }
      curCycle = (float)(_measurePhase / measurePeriod);
    }
  }

  // desktop UI (Windows): open the folders in Explorer
  public void openRecordings() {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    System.Diagnostics.Process.Start("explorer.exe", "\"" + SaveDir + Path.DirectorySeparatorChar + "Samples" + Path.DirectorySeparatorChar + "Recordings" + "\"");
#endif
  }

  public void openSavedScenes() {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    System.Diagnostics.Process.Start("explorer.exe", "\"" + SaveDir + Path.DirectorySeparatorChar + "Saves" + "\"");
#endif
  }

  public void openVideoTutorials() {
    Application.OpenURL("https://www.youtube.com/playlist?list=PL9oPBUaRjJEwjy7glYUvOMqw66QrtTxZD");
  }

  public string GetFileURL(string path) {
    return (new System.Uri(path)).AbsoluteUri;
  }

  public enum BinauralMode {
    None,
    Speaker,
    All
  };
  public BinauralMode BinauralSetting = BinauralMode.None;

  public void updateBinaural(int num) {
    num = Mathf.Clamp(num, 0, 2);
    PlayerPrefs.SetInt("audioBinaural", num);
    if (BinauralSetting == (BinauralMode)num) {
      return;
    }
    BinauralSetting = (BinauralMode)num;
    Debug.Log("[masterControl] 3D audio: " + BinauralSetting);

    speakerDeviceInterface[] standaloneSpeakers = FindObjectsOfType<speakerDeviceInterface>();
    for (int i = 0; i < standaloneSpeakers.Length; i++) {
      SetSpatial(standaloneSpeakers[i].audio, BinauralSetting != BinauralMode.None);
    }
    embeddedSpeaker[] embeddedSpeakers = FindObjectsOfType<embeddedSpeaker>();
    for (int i = 0; i < embeddedSpeakers.Length; i++) {
      SetSpatial(embeddedSpeakers[i].audio, BinauralSetting == BinauralMode.All);
    }
  }

  // Off -> speakers -> all (the in-game settings panel's 3D AUDIO button)
  public void CycleBinaural() { updateBinaural(((int)BinauralSetting + 1) % 3); }

  // A speaker spatialized by the Oculus spatializer must also be fully 3D: the prefabs'
  // AudioSources are 2D (spatial blend 0), so switching only 'spatialize' on gave no
  // direction and no fall-off with distance (2026-11).
  public static void SetSpatial(AudioSource a, bool on) {
    if (a == null) return;
    a.spatialize = on;
    a.spatialBlend = on ? 1f : 0f;
  }

  public enum WireMode {
    Curved,
    Straight,
    Invisible
  };

  public WireMode WireSetting = WireMode.Curved;
  public void updateWireSetting(int num) {
    if (WireSetting == (WireMode)num) {
      return;
    }
    WireSetting = (WireMode)num;

    omniPlug[] plugs = FindObjectsOfType<omniPlug>();
    for (int i = 0; i < plugs.Length; i++) {
      plugs[i].updateLineType(WireSetting);
    }
  }
}
