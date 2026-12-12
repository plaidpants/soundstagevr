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

// Quest runtime performance settings (added 2026-11).
//
// Creates itself automatically after the first scene loads, so nothing needs to be
// added to main.unity. Applies:
//   * Fixed foveated rendering (dynamic, up to High)
//   * The display refresh rate chosen in the settings panel (72 / 80 / 90 / 120 Hz)
//   * Dynamic resolution, if turned on in the settings panel
//   * Sustained CPU/GPU performance-level hints
// and re-applies them when the app regains focus, since the runtime can reset them.
//
// Note: while a full-screen OnRenderImage effect (the SE bloom) is active, the scene
// is rendered to an intermediate texture, so foveation has little or no effect until
// the bloom is replaced.

using UnityEngine;
using UnityEngine.XR;

public class QuestPerformanceSetup : MonoBehaviour {

  // Frame rate and dynamic resolution (settings panel, 2026-12-08). 72 Hz gives the most
  // frame-time headroom (13.9 ms); 90 or 120 are smoother but leave 11.1 / 8.3 ms. With
  // dynamic resolution on (AUTO), the render resolution steps down (to 0.7) when the GPU
  // can't keep up at the chosen rate, and back up (to 1.2, about the panel's native
  // resolution) when it has room to spare: see ApplyDynamicResolution.
  public static readonly float[] refreshRates = { 72f, 80f, 90f, 120f };

  // Only on a headset: the phone and the PC have no refresh rate or eye textures to set.
  public static bool Available {
    get { return Application.platform == RuntimePlatform.Android && !Phone.Active && OVRManager.isHmdPresent; }
  }

  public static float RefreshRate {
    get { return PlayerPrefs.GetFloat("refreshRate", 72f); }
  }

  // The rates this headset offers (the Quest 2 lists 120 only with its experimental
  // setting on), from 72 up
  public static float[] SupportedRates() {
    float[] avail = OVRPlugin.systemDisplayFrequenciesAvailable;
    if (avail == null || avail.Length == 0) return new[] { 72f };
    var list = new System.Collections.Generic.List<float>();
    foreach (float r in refreshRates)
      foreach (float a in avail)
        if (Mathf.Abs(a - r) < .5f) { list.Add(r); break; }
    if (list.Count == 0) list.Add(72f);
    return list.ToArray();
  }

  public static void CycleRefreshRate() {
    float[] rates = SupportedRates();
    int cur = -1;
    for (int i = 0; i < rates.Length; i++) if (Mathf.Abs(rates[i] - RefreshRate) < .5f) cur = i;
    PlayerPrefs.SetFloat("refreshRate", rates[(cur + 1) % rates.Length]);
    ApplyRefreshRate();
  }

  // RESOLUTION setting: 0 FIXED (1.0), 1 AUTO (our stepped version, default), 2 META
  // (Meta's per-frame dynamic resolution, 2026-12-09: works with GLOW QUALITY FAST or the
  // glow off; with the HIGH / LOW bloom it falls back to AUTO, see ApplyDynamicResolution)
  public const int ResFixed = 0, ResAuto = 1, ResMeta = 2;
  public static int ResolutionMode {
    get { return Mathf.Clamp(PlayerPrefs.GetInt("dynamicResolution", ResAuto), 0, 2); } // AUTO by default (2026-12-08)
  }
  public static bool DynamicResolution { get { return ResolutionMode != ResFixed; } }

  // What runs: META only while the bloom isn't (it reads the whole eye texture)
  static bool BloomOn {
    get { return masterControl.instance != null && masterControl.instance.mainGlowShader != null && masterControl.instance.mainGlowShader.enabled; }
  }
  public static int EffectiveResolutionMode {
    get { return ResolutionMode == ResMeta && BloomOn ? ResAuto : ResolutionMode; }
  }

  // AUTO -> META -> FIXED -> AUTO
  public static void CycleResolution() {
    int m = ResolutionMode;
    PlayerPrefs.SetInt("dynamicResolution", m == ResAuto ? ResMeta : m == ResMeta ? ResFixed : ResAuto);
    ApplyDynamicResolution();
  }

  // masterControl calls this when the glow changes (META may have to give way to AUTO)
  public static void GlowChanged() {
    if (!Available) return; // (phone / PC: no headset, and no OVRPlugin on the phone)
    ApplyDynamicResolution();
  }

  public static OVRManager.FoveatedRenderingLevel foveationLevel = OVRManager.FoveatedRenderingLevel.High;
  public static bool dynamicFoveation = true;

  public static OVRManager.ProcessorPerformanceLevel cpuLevel = OVRManager.ProcessorPerformanceLevel.SustainedHigh;
  public static OVRManager.ProcessorPerformanceLevel gpuLevel = OVRManager.ProcessorPerformanceLevel.SustainedHigh;

#if UNITY_ANDROID && !UNITY_EDITOR
  [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
  static void Bootstrap() {
    if (Phone.Active) return; // the phone build: no headset to set up
    GameObject go = new GameObject("QuestPerformanceSetup");
    DontDestroyOnLoad(go);
    go.AddComponent<QuestPerformanceSetup>();
  }
#endif

  void Start() {
    Apply();
  }

  void OnApplicationPause(bool paused) {
    if (paused) return;
    Watchdog.Mark("QuestPerformanceSetup resume: start");
    Apply();
    Watchdog.Mark("QuestPerformanceSetup resume: done");
  }

  void OnApplicationFocus(bool focused) {
    if (!focused) return;
    Watchdog.Mark("QuestPerformanceSetup focus: start");
    Apply();
    Watchdog.Mark("QuestPerformanceSetup focus: done");
  }

  public static void Apply() {
    if (!OVRManager.isHmdPresent) return;

    if (OVRManager.fixedFoveatedRenderingSupported) {
      OVRManager.foveatedRenderingLevel = foveationLevel;
      OVRManager.useDynamicFoveatedRendering = dynamicFoveation;
    }

    ApplyRefreshRate();
    ApplyDynamicResolution();

    ApplyMsaa();

    OVRManager.suggestedCpuPerfLevel = cpuLevel;
    OVRManager.suggestedGpuPerfLevel = gpuLevel;

    Debug.Log("[QuestPerformanceSetup] FFR=" + OVRManager.foveatedRenderingLevel + " dynamic=" + OVRManager.useDynamicFoveatedRendering +
              " refresh=" + OVRPlugin.systemDisplayFrequency + " cpu=" + cpuLevel + " gpu=" + gpuLevel + " api=" + SystemInfo.graphicsDeviceType +
              " R11G11B10 target=" + SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) +
              " tier=" + Graphics.activeTier);
  }

  static void ApplyRefreshRate() {
    if (!OVRManager.isHmdPresent) return;
    float want = RefreshRate;
    foreach (float r in SupportedRates()) {
      if (Mathf.Abs(r - want) < .5f) {
        OVRPlugin.systemDisplayFrequency = r;
        Debug.Log("[QuestPerformanceSetup] refresh rate " + r + " Hz requested");
        return;
      }
    }
    Debug.Log("[QuestPerformanceSetup] refresh rate " + want + " Hz isn't offered by this headset: staying at " + OVRPlugin.systemDisplayFrequency);
  }

  // (2026-12-08, second try) Meta's dynamic resolution only renders into part of the eye
  // texture (XRSettings.renderViewportScale), and the glow bloom (OnRenderImage) reads and
  // writes the whole texture, so the picture slid into a corner. So AUTO is our own,
  // slower version: it changes the eye textures' size (eyeTextureResolutionScale), which
  // the bloom follows, one step at a time - down when the GPU is the bottleneck at the
  // chosen frame rate, up again when it has room. Each step reallocates the eye textures
  // (one slightly long frame), so it changes at most every 2 s.
  static readonly float[] scaleSteps = { .7f, .8f, .9f, 1f, 1.1f, 1.2f };
  static int scaleStep = 3; // 1.0

  // META (2026-12-09): OVRManager moves XRSettings.renderViewportScale every frame toward
  // the runtime's recommended resolution (32 pixels a frame), within 0.7-1.2, with the eye
  // textures allocated at 1.2; no reallocation, so no hitch. GlowFast's overlay draws
  // within the camera's viewport, so it follows the scaled area.
  static int appliedMode = -1;

  static void ApplyDynamicResolution() {
    OVRManager m = OVRManager.instance;
    if (m == null || !OVRManager.isHmdPresent) return;
    int mode = EffectiveResolutionMode;
    float max = scaleSteps[scaleSteps.Length - 1];
    m.quest2MinDynamicResolutionScale = m.quest3MinDynamicResolutionScale = m.minDynamicResolutionScale = scaleSteps[0];
    m.quest2MaxDynamicResolutionScale = m.quest3MaxDynamicResolutionScale = m.maxDynamicResolutionScale = max;
    if (mode == ResMeta) {
      if (!m.enableDynamicResolution) m.enableDynamicResolution = true;
      SetScale(max, "META dynamic resolution");
    } else {
      if (m.enableDynamicResolution) m.enableDynamicResolution = false;
      if (XRSettings.renderViewportScale != 1f) {
        XRSettings.renderViewportScale = 1f;
        ScalableBufferManager.ResizeBuffers(1f, 1f);
      }
      if (mode == ResFixed) scaleStep = 3;
      SetScale(scaleSteps[scaleStep], mode == ResAuto ? "AUTO dynamic resolution" : "FIXED resolution");
    }
    if (mode != appliedMode) {
      appliedMode = mode;
      Debug.Log("[QuestPerformanceSetup] resolution " + ModeName(mode) +
                (mode != ResolutionMode ? " (META chosen, but the bloom glow is on)" : ""));
    }
  }

  public static string ModeName(int mode) { return mode == ResMeta ? "META" : mode == ResAuto ? "AUTO" : "FIXED"; }

  static void SetScale(float scale, string why) {
    if (Mathf.Approximately(XRSettings.eyeTextureResolutionScale, scale)) return;
    XRSettings.eyeTextureResolutionScale = scale;
    if (LogPolicy.Periodic) Debug.Log("[QuestPerformanceSetup] render scale " + scale.ToString("F1") + " (" + why + ")");
  }

  // The app's CPU and GPU time per frame from the runtime, in ms (null if not offered)
  static float? Ms(OVRPlugin.PerfMetrics metric) {
    float? v = OVRPlugin.GetPerfMetricsFloat(metric);
    if (v == null) return null;
    return v.Value < 1f ? v.Value * 1000f : v.Value; // (seconds on some runtimes)
  }

  // Every 2 s: the AUTO resolution decision. Every 15 s: the log line, with the frame rate
  // reached, slow frames, the render scale range, and the CPU and GPU time per frame (the
  // budget is 1000 / Hz: 13.9 ms at 72, 11.1 at 90, 8.3 at 120), which tells whether a
  // missed frame rate is the GPU (resolution helps) or the CPU (it doesn't).
  float statsAt, minScale = 9, maxScale, cpuSum, gpuSum, cpuMax, gpuMax;
  int statsFrames, slowFrames, timedFrames;
  float stepAt;
  int stepFrames, stepSlow, roomyWindows;
  float stepGpuSum, stepCpuSum; int stepGpuN;

  void Update() {
    if (!OVRManager.isHmdPresent) return;
    float hz = OVRPlugin.systemDisplayFrequency;
    bool slow = hz > 0 && Time.unscaledDeltaTime > 1.5f / hz;
    statsFrames++; stepFrames++;
    if (slow) { slowFrames++; stepSlow++; }
    float sc = XRSettings.eyeTextureResolutionScale * XRSettings.renderViewportScale;
    minScale = Mathf.Min(minScale, sc);
    maxScale = Mathf.Max(maxScale, sc);
    if ((Time.frameCount & 7) == 0) { // the metrics every 8th frame
      float? cpu = Ms(OVRPlugin.PerfMetrics.App_CpuTime_Float), gpu = Ms(OVRPlugin.PerfMetrics.App_GpuTime_Float);
      if (cpu != null && gpu != null) {
        timedFrames++;
        cpuSum += cpu.Value; gpuSum += gpu.Value;
        cpuMax = Mathf.Max(cpuMax, cpu.Value); gpuMax = Mathf.Max(gpuMax, gpu.Value);
        stepGpuSum += gpu.Value; stepCpuSum += cpu.Value; stepGpuN++;
      }
    }

    if (Time.unscaledTime >= stepAt) {
      if (stepAt > 0 && EffectiveResolutionMode == ResAuto && hz > 0) AutoStep(hz);
      stepAt = Time.unscaledTime + 2f;
      stepFrames = stepSlow = 0; stepGpuSum = stepCpuSum = 0; stepGpuN = 0;
    }

    if (Time.unscaledTime < statsAt) return;
    if (statsAt > 0 && LogPolicy.Periodic)
      Debug.Log("[QuestPerformanceSetup] " + (statsFrames / 15f).ToString("F1") + " fps at " + hz + " Hz, " + slowFrames +
                " slow frame(s); render scale " + minScale.ToString("F2") + "-" + maxScale.ToString("F2") +
                " (" + ModeName(EffectiveResolutionMode).ToLower() + ")" +
                (timedFrames > 0 ? "; cpu " + (cpuSum / timedFrames).ToString("F1") + " ms (max " + cpuMax.ToString("F1") +
                 "), gpu " + (gpuSum / timedFrames).ToString("F1") + " ms (max " + gpuMax.ToString("F1") + ")" : "; no cpu/gpu times") +
                (OVRPlugin.gpuUtilSupported ? ", gpu util " + (OVRPlugin.gpuUtilLevel * 100).ToString("F0") + "%" : "") +
                ", budget " + (1000f / Mathf.Max(1f, hz)).ToString("F1") + " ms");
    statsAt = Time.unscaledTime + 15f;
    statsFrames = slowFrames = timedFrames = 0;
    minScale = 9; maxScale = 0; cpuSum = gpuSum = cpuMax = gpuMax = 0;
  }

  void AutoStep(float hz) {
    float budget = 1000f / hz;
    float gpu = stepGpuN > 0 ? stepGpuSum / stepGpuN : -1, cpu = stepGpuN > 0 ? stepCpuSum / stepGpuN : -1;
    bool missing = stepSlow > stepFrames / 20; // more than 5% of frames late
    // (without GPU times, assume the GPU). Not when the CPU is over budget too: then a
    // lower resolution doesn't help (2026-12-09: a 33-device scene, CPU 18-24 ms, sat at 0.7)
    bool gpuBound = (gpu < 0 || gpu > budget * .9f) && !(cpu > budget);
    if (missing && gpuBound && scaleStep > 0) {
      // well over budget (the glow just turned on, a big patch came into view): two steps
      scaleStep = Mathf.Max(0, scaleStep - (gpu > budget * 1.25f ? 2 : 1));
      roomyWindows = 0;
      SetScale(scaleSteps[scaleStep], "auto: " + stepSlow + " late frames, gpu " + gpu.ToString("F1") + " ms of " + budget.ToString("F1"));
    } else if (!missing && gpu >= 0 && gpu < budget * .7f && scaleStep < scaleSteps.Length - 1) {
      if (++roomyWindows >= 3) { // 6 s with room to spare
        scaleStep++;
        roomyWindows = 0;
        SetScale(scaleSteps[scaleStep], "auto: gpu " + gpu.ToString("F1") + " ms of " + budget.ToString("F1"));
      }
    } else {
      roomyWindows = 0;
    }
  }

  // Anti-aliasing setting (settings panel, 2026-11). The scene renders into an
  // MSAA'd HDR target for the glow, which costs ~6 ms of GPU per frame even with
  // nothing in view; this lets 4x / 2x / off be compared in the headset.
  public static readonly int[] msaaLevels = { 4, 2, 0 };

  public static int Msaa {
    get { return PlayerPrefs.GetInt("msaa", 2); }
  }

  public static void SetMsaa(int samples) {
    PlayerPrefs.SetInt("msaa", samples);
    ApplyMsaa();
  }

  public static void CycleMsaa() {
    int cur = System.Array.IndexOf(msaaLevels, Msaa);
    SetMsaa(msaaLevels[(cur + 1 + msaaLevels.Length) % msaaLevels.Length]);
  }

  static void ApplyMsaa() {
    int samples = Msaa;
    // (The old Oculus Integration's OVRManager reset MSAA to the headset's recommended 4x
    // every frame unless useRecommendedMSAALevel was turned off; Meta XR Core SDK 201
    // no longer has that setting.)
    QualitySettings.antiAliasing = samples;
    Camera main = Camera.main;
    if (main != null) main.allowMSAA = samples > 0;
    Debug.Log("[QuestPerformanceSetup] MSAA " + (samples > 0 ? samples + "x" : "off"));
  }
}
