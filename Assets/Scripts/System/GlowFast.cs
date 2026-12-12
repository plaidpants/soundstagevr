// Fast glow (GLOW QUALITY: FAST, 2026-12-09).
//
// The original glow (SENaturalBloomAndDirtyLens, HIGH / LOW) needs the whole scene
// rendered into a full-size, multisampled HDR texture that the bloom then reads and
// writes back to the headset's eye buffer. On the Quest 3S that path costs ~5 ms of GPU a
// frame, and it stops foveated rendering from working. Measured 2026-12-08 at 120 Hz:
// glow on ~9-11 ms GPU at render scale 0.9-1.0, glow off ~5 ms at scale 1.2.
//
// This one leaves the scene rendering straight into the eye buffer (LDR, MSAA, foveated)
// and builds the glow on the side, in the same frame:
//   1. before the main camera renders (OnPreCull), a hidden glow camera renders each eye
//      into a small HDR texture (1/4 of the eye texture per side, 4x MSAA so thin lines
//      don't break into beads), with the eye's exact view and projection from the XR
//      display. It uses Resources/Shaders/GlowFastReplace, so it draws only objects with
//      a glowing shader ("SSGlow" tag), each with its own original pass, and skips the
//      rest. Unity culls it like any camera, so new or changed objects glow at once.
//   2. each eye's image is blurred into halos of 6 sizes (dual filter: halved 5 times,
//      then enlarged back step by step, adding each size), like the bloom's 8 octaves;
//   3. after the scene, the halo goes over the eye buffer in one full-screen pass inside
//      the main camera (no change of render target there), blended like the bloom:
//      glow * k + scene * (1 - k), k = the GLOW LEVEL strength.
// Differences from the bloom: only glowing things glow (the bloom also blurred unlit
// surfaces a little), and a glowing part hidden behind a device still adds its halo.
//
// History (2026-12-09): drawing the glow inside the main camera's stereo pass broke the
// eye buffer (garbled picture); cam.GetStereoViewMatrix isn't current before rendering
// (glow stuck to the headset); a renderer list rescanned every 10 s made new glows late.
//
// masterControl creates and switches this component (setGlowQuality 3).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

[RequireComponent(typeof(Camera))]
public class GlowFast : MonoBehaviour {
  public float intensity = .05f; // set by masterControl: the bloom's bloomIntensity scale (0.05 = full glow)
  public float gain = 1f;        // extra strength, for matching the bloom's look
  public int downscale = 4;      // glow texture = eye texture / downscale per side
  public int msaa = 4;           // on the glow texture: smooth thin lines
  // (2026-12-09) the glow cameras cost ~1.5-2 ms of CPU a frame in small scenes and ~6 ms
  // with 33 devices (two extra renders), so only glowing objects within glowDistance of
  // the eyes are drawn into the glow: far halos are tiny anyway. (Tried first: each eye's
  // glow every other frame - halved the cost, but the halos lagged visibly.)
  public float glowDistance = 5f;
  // (2026-12-09, profiler: the two glow renders took ~15 ms in a 33-device patch, nearly all
  // of it draw calls - glowing parts ~6.6 ms, black blocking parts ~6 ms)
  // The range follows the CPU: maxGlowDistance while there's room, shrinking toward
  // minGlowDistance (half a metre a second) while the app's CPU time is over the frame
  // budget, growing back when it's well under. The fade moves with it, so no popping.
  public bool autoDistance = true;
  public float minGlowDistance = 2f, maxGlowDistance = 5f;
  // Small parts (labels, LEDs, knob caps: DeviceLOD's detail level) leave the glow image
  // sooner than the view: the glow cameras render with QualitySettings.lodBias scaled by
  // this, so they switch to the big-parts level at this fraction of the usual distance.
  // The parts themselves still glow; only their halo goes. Fewest-halo, most-draws parts.
  public float glowLodScale = .6f;
  float distTarget = -1, distCheckAt, cpuSum;
  int cpuN;
  // (2026-12-09) opaque objects are drawn black into the glow image too, so they hide the
  // glow behind them like the original bloom (halos showed through devices without it).
  // Costs extra draw calls (the opaque parts within glowDistance, per eye).
  public bool occluders = true;
  // (halos fade out from 60% of glowDistance to nothing at it: the glow shaders scale their
  // output by distance while _SSGlowFadeEnd is set, i.e. only in the glow cameras; a hard
  // cut-off made halos pop on and off like a bump when moving near 5 m)
  const int Levels = 6;

  Camera cam, glowCam;
  Material mat;
  Shader replace;
  CommandBuffer blurCb, overCb; // blurCb: executed right away in OnPreCull; overCb: on the main camera
  readonly RenderTexture[][] down = { new RenderTexture[Levels], new RenderTexture[Levels] }; // [eye][size]
  readonly RenderTexture[][] up = { new RenderTexture[Levels - 1], new RenderTexture[Levels - 1] };
  int eyes = 1, rtW, rtH;
  float logAt, renderMsSum;
  int framesSum;
  string eyeSource;

  static readonly int idSrc = Shader.PropertyToID("_GlowSrc"), idBase = Shader.PropertyToID("_GlowBase"),
    idTexel = Shader.PropertyToID("_GlowSrcTexel"), idIntensity = Shader.PropertyToID("_GlowIntensity"),
    idAlpha = Shader.PropertyToID("_GlowAlpha"), idL = Shader.PropertyToID("_GlowL"), idR = Shader.PropertyToID("_GlowR"),
    idFadeEnd = Shader.PropertyToID("_SSGlowFadeEnd");

  void OnEnable() {
    cam = GetComponent<Camera>();
    if (mat == null) {
      Shader s = Shader.Find("Hidden/SoundStage/GlowFast");
      replace = Shader.Find("Hidden/SoundStage/GlowFastReplace");
      if (s == null || !s.isSupported || replace == null || !replace.isSupported) {
        Debug.LogWarning("[GlowFast] shaders missing or not supported: no glow");
        enabled = false;
        return;
      }
      mat = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
    }
    if (glowCam == null) {
      GameObject go = new GameObject("GlowFast camera") { hideFlags = HideFlags.HideAndDontSave };
      glowCam = go.AddComponent<Camera>();
      glowCam.enabled = false; // rendered by hand, per eye
      glowCam.stereoTargetEye = StereoTargetEyeMask.None;
      glowCam.clearFlags = CameraClearFlags.SolidColor;
      glowCam.backgroundColor = Color.clear;
      glowCam.allowHDR = true;
      glowCam.allowMSAA = true;
      glowCam.useOcclusionCulling = false;
      glowCam.renderingPath = RenderingPath.Forward;
      glowCam.depthTextureMode = DepthTextureMode.None;
      glowCam.SetReplacementShader(replace, occluders ? "RenderType" : "SSGlow");
    }
    blurCb = new CommandBuffer { name = "GlowFast blur" };
    overCb = new CommandBuffer { name = "GlowFast over the scene" };
    cam.AddCommandBuffer(CameraEvent.AfterForwardAlpha, overCb);
    Debug.Log("[GlowFast] on");
  }

  void OnDisable() {
    if (cam != null && overCb != null) cam.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, overCb);
    if (blurCb != null) blurCb.Release();
    if (overCb != null) overCb.Release();
    blurCb = overCb = null;
    if (glowCam != null) glowCam.targetTexture = null;
    ReleaseTargets();
  }

  void OnDestroy() {
    if (mat != null) Destroy(mat);
    if (glowCam != null) Destroy(glowCam.gameObject);
  }

  void EnsureTargets() {
    bool xr = cam.stereoEnabled && XRSettings.eyeTextureWidth > 0;
    int ew = xr ? XRSettings.eyeTextureWidth : cam.pixelWidth, eh = xr ? XRSettings.eyeTextureHeight : cam.pixelHeight;
    int n = xr ? 2 : 1;
    int w = Mathf.Max(16, ew / downscale), h = Mathf.Max(16, eh / downscale);
    if (down[0][0] != null && w == rtW && h == rtH && n == eyes) return;
    ReleaseTargets();
    rtW = w; rtH = h; eyes = n;
    RenderTextureFormat f = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
      ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.ARGBHalf;
    for (int e = 0; e < eyes; e++)
      for (int i = 0; i < Levels; i++) {
        // the first size is what the glow camera renders into: depth for the emissive
        // surfaces, MSAA for thin lines (resolved when the blur reads it)
        RenderTextureDescriptor d = new RenderTextureDescriptor(Mathf.Max(1, w >> i), Mathf.Max(1, h >> i), f, i == 0 ? 16 : 0) {
          msaaSamples = i == 0 ? Mathf.Max(1, msaa) : 1, useMipMap = false, autoGenerateMips = false, sRGB = false };
        down[e][i] = Make(d, "GlowFast down " + e + "." + i);
        if (i < Levels - 1) {
          d.depthBufferBits = 0;
          d.msaaSamples = 1;
          up[e][i] = Make(d, "GlowFast up " + e + "." + i);
        }
      }
    Debug.Log("[GlowFast] glow texture " + w + "x" + h + " x" + eyes + " eye(s) " + f + ", MSAA " + msaa + ", " + Levels + " sizes");
  }

  static RenderTexture Make(RenderTextureDescriptor d, string name) {
    RenderTexture rt = new RenderTexture(d) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
    rt.Create();
    return rt;
  }

  void ReleaseTargets() {
    for (int e = 0; e < 2; e++)
      for (int i = 0; i < Levels; i++) {
        if (down[e][i] != null) { down[e][i].Release(); Destroy(down[e][i]); down[e][i] = null; }
        if (i < Levels - 1 && up[e][i] != null) { up[e][i].Release(); Destroy(up[e][i]); up[e][i] = null; }
      }
  }

  void Blur(RenderTexture src, RenderTexture dst, int pass, RenderTexture baseTex) {
    blurCb.SetGlobalTexture(idSrc, src);
    blurCb.SetGlobalVector(idTexel, new Vector4(1f / src.width, 1f / src.height, src.width, src.height));
    if (baseTex != null) blurCb.SetGlobalTexture(idBase, baseTex);
    blurCb.SetRenderTarget(dst, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
    blurCb.DrawProcedural(Matrix4x4.identity, mat, pass, MeshTopology.Triangles, 3, 1);
  }

  static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
  float displaysAt, ipd = .063f, ipdAt;

  // Eye e's view and projection for this frame from the running XR display (its render
  // passes: one with two eyes under Multiview, or one per eye)
  bool XrEye(int e, out Matrix4x4 view, out Matrix4x4 proj) {
    view = proj = Matrix4x4.identity;
    if (displays.Count == 0 && Time.unscaledTime >= displaysAt) {
      SubsystemManager.GetInstances(displays);
      displaysAt = Time.unscaledTime + 5f;
    }
    foreach (XRDisplaySubsystem d in displays) {
      if (d == null || !d.running) continue;
      int n = 0;
      for (int p = 0; p < d.GetRenderPassCount(); p++) {
        d.GetRenderPass(p, out XRDisplaySubsystem.XRRenderPass pass);
        for (int k = 0; k < pass.GetRenderParameterCount(); k++, n++) {
          if (n != e) continue;
          pass.GetRenderParameter(cam, k, out XRDisplaySubsystem.XRRenderParameter rp);
          view = rp.view;
          proj = rp.projection;
          return true;
        }
      }
    }
    return false;
  }

  // The distance between the eyes from the headset (the IPD setting), 63 mm if unknown
  static float Ipd() {
    InputDevice d = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
    if (d.isValid && d.TryGetFeatureValue(CommonUsages.leftEyePosition, out Vector3 l) &&
        d.TryGetFeatureValue(CommonUsages.rightEyePosition, out Vector3 r)) {
      float v = (r - l).magnitude;
      if (v > .04f && v < .09f) return v;
    }
    return .063f;
  }

  void EyeMatrices(int e, out Matrix4x4 view, out Matrix4x4 proj) {
    string src;
    if (eyes == 1) {
      view = cam.worldToCameraMatrix;
      proj = cam.projectionMatrix;
      src = "camera";
    } else if (XrEye(e, out view, out proj)) {
      src = "XR display";
    } else { // fallback: the camera's tracked pose, half the IPD sideways (a little off)
      if (Time.unscaledTime >= ipdAt) { ipd = Ipd(); ipdAt = Time.unscaledTime + 5f; }
      view = Matrix4x4.Translate(new Vector3(e == 0 ? ipd * .5f : -ipd * .5f, 0, 0)) * cam.worldToCameraMatrix;
      proj = cam.GetStereoProjectionMatrix(e == 0 ? Camera.StereoscopicEye.Left : Camera.StereoscopicEye.Right);
      src = "camera + IPD";
    }
    if (src != eyeSource) {
      eyeSource = src;
      Debug.Log("[GlowFast] eye views from the " + src);
    }
  }

  // The CPU-driven range (see autoDistance). The app's CPU time per frame comes from the
  // headset's performance metrics; elsewhere (phone, PC) the range stays at its maximum.
  void AutoDistance() {
    if (distTarget < 0) distTarget = maxGlowDistance;
    if (autoDistance && eyes == 2) {
      float? cpu = OVRPlugin.GetPerfMetricsFloat(OVRPlugin.PerfMetrics.App_CpuTime_Float);
      if (cpu != null) { cpuSum += cpu.Value < 1f ? cpu.Value * 1000f : cpu.Value; cpuN++; }
      if (Time.unscaledTime >= distCheckAt) {
        distCheckAt = Time.unscaledTime + 1f;
        float hz = OVRPlugin.systemDisplayFrequency;
        if (cpuN > 0 && hz > 0) {
          float avg = cpuSum / cpuN, budget = 1000f / hz;
          if (avg > budget * .95f) distTarget = Mathf.Max(minGlowDistance, distTarget - .5f);
          else if (avg < budget * .8f) distTarget = Mathf.Min(maxGlowDistance, distTarget + .5f);
        }
        cpuSum = 0; cpuN = 0;
      }
    } else {
      distTarget = maxGlowDistance;
    }
    // glide there (about half a metre a second), so halos fade rather than jump
    glowDistance = Mathf.MoveTowards(glowDistance, distTarget, .5f * Time.unscaledDeltaTime);
  }

  // A perspective projection with its far plane moved to far (near kept), for culling
  static Matrix4x4 WithFar(Matrix4x4 p, float far) {
    float a = p.m22, b = p.m23; // -(f+n)/(f-n), -2fn/(f-n)
    if (Mathf.Abs(a - 1f) < 1e-6f || Mathf.Abs(a + 1f) < 1e-6f) return p;
    float n = b / (a - 1f), f = b / (a + 1f);
    if (n <= 0f || far <= n || far >= f) return p;
    p.m22 = -(far + n) / (far - n);
    p.m23 = -2f * far * n / (far - n);
    return p;
  }

  // Before the main camera culls and renders: this frame's glow textures
  void OnPreCull() {
    if (blurCb == null || glowCam == null) return;
    EnsureTargets();
    blurCb.Clear();
    overCb.Clear();
    if (down[0][0] == null) return;

    float t0 = Time.realtimeSinceStartup;
    AutoDistance();
    float lodBias = QualitySettings.lodBias;
    QualitySettings.lodBias = lodBias * glowLodScale;
    Shader.SetGlobalFloat(idFadeEnd, glowDistance);
    try {
      glowCam.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
      glowCam.cullingMask = cam.cullingMask;
      glowCam.nearClipPlane = cam.nearClipPlane;
      glowCam.farClipPlane = cam.farClipPlane;
      // Same field of view as the main camera: LODGroups (DeviceLOD: labels and small
      // parts dropped at a distance) pick their level from it, so with Unity's default
      // 60 degrees the glow kept parts the headset had already dropped (2026-12-09)
      glowCam.fieldOfView = cam.fieldOfView;
      glowCam.aspect = cam.aspect;
      for (int e = 0; e < eyes; e++) {
        // 1. this eye's glowing objects alone, within glowDistance (the culling uses a
        // projection with its far plane there; drawing keeps the eye's own projection)
        EyeMatrices(e, out Matrix4x4 view, out Matrix4x4 proj);
        glowCam.worldToCameraMatrix = view;
        glowCam.projectionMatrix = proj;
        glowCam.cullingMatrix = WithFar(proj, glowDistance) * view;
        glowCam.targetTexture = down[e][0];
        glowCam.Render();
        // 2. halos: down to 1/32 of the glow texture, then back up adding each size
        for (int i = 1; i < Levels; i++) Blur(down[e][i - 1], down[e][i], 0, null);
        RenderTexture src = down[e][Levels - 1];
        for (int i = Levels - 2; i >= 0; i--) { Blur(src, up[e][i], 1, down[e][i]); src = up[e][i]; }
      }
      glowCam.targetTexture = null;
    } finally {
      Shader.SetGlobalFloat(idFadeEnd, 0f); // (the glow shaders fade only in the glow cameras)
      QualitySettings.lodBias = lodBias;
    }
    Graphics.ExecuteCommandBuffer(blurCb);
    renderMsSum += (Time.realtimeSinceStartup - t0) * 1000f;

    // 3. over the scene, inside the main camera's pass: the same strength curve as the
    // bloom (exp(intensity) - 1), the sum of the 6 sizes averaged
    float k = (Mathf.Exp(intensity) - 1f) * gain;
    bool passthrough = masterControl.instance != null && masterControl.instance.passthroughActive;
    overCb.SetGlobalTexture(idL, up[0][0]);
    overCb.SetGlobalTexture(idR, up[eyes - 1][0]);
    overCb.SetGlobalFloat(idIntensity, k / Levels);
    overCb.SetGlobalFloat(idAlpha, Mathf.Clamp01(k));
    overCb.DrawProcedural(Matrix4x4.identity, mat, passthrough ? 3 : 2, MeshTopology.Triangles, 3, 1);

    framesSum++;
    if (Time.unscaledTime >= logAt) {
      if (logAt > 0 && framesSum > 0 && LogPolicy.Periodic)
        Debug.Log("[GlowFast] glow cameras + blur " + (renderMsSum / framesSum).ToString("F2") + " ms CPU a frame (within " +
                  glowDistance.ToString("F1") + " m" + (autoDistance ? ", auto " + minGlowDistance.ToString("F0") + "-" + maxGlowDistance.ToString("F0") + " m" : "") +
                  ", detail x" + glowLodScale.ToString("F1") + ")" +
                  (passthrough ? " (passthrough)" : ""));
      logAt = Time.unscaledTime + 15f;
      renderMsSum = 0;
      framesSum = 0;
    }
  }
}
