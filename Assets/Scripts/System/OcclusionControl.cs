// Passthrough occlusion (Meta Depth API, added 2026-12-09).
//
// In passthrough on a Quest 3 / 3S, real things in front of the virtual ones (your
// hands, a phone you are holding, a table edge) hide them instead of being drawn over.
// The headset's depth sensors give a low-res depth map each frame; EnvironmentDepthManager
// (Meta XR Core SDK) uploads it and turns on the global shader keyword SOFT_OCCLUSION or
// HARD_OCCLUSION, and our shaders that include EnvironmentOcclusionBiRP.cginc fade out
// where the real depth is nearer. Off, or on a Quest 2/Pro, the keywords stay off and
// those shaders run exactly as before.
//
// Shaders with occlusion: the 7 glow shaders, 3D text / 3D UI, Unlit/NoCull. Materials
// on Unity's Standard / Standard (Specular setup) shaders (most device bodies) are
// switched to look-alike occlusion versions (Resources/Shaders/StandardOcclusion*) while
// occlusion runs, and back when it stops; materials loaded later are picked up every 3 s.
//
// Setting: PlayerPrefs("occlusion") 0 OFF, 1 SOFT (default), 2 HARD; the OCCLUSION
// button on the settings panel (headset only, shown when the headset supports it).
// Needs com.oculus.permission.USE_SCENE (manifest + asked for on first use).

using UnityEngine;
using System.Collections.Generic;
using Meta.XR.EnvironmentDepth;

public static class OcclusionControl {
  public const int Off = 0, Soft = 1, Hard = 2;

  static EnvironmentDepthManager manager;
  static bool asked;

  public static int Mode {
    get { return PlayerPrefs.GetInt("occlusion", Soft); }
    private set { PlayerPrefs.SetInt("occlusion", value); }
  }

  // The blue hand model while occlusion runs (the real hand is visible then and hides the
  // model in odd patches): HIDDEN (default; the yellow fingertip spheres stay), ON TOP
  // (never occluded) or SHOWN (occluded like everything else). Applied by HandFingertips.
  public const int HandsHidden = 0, HandsOnTop = 1, HandsShown = 2;
  public static int HandModel {
    get { return PlayerPrefs.GetInt("occlusionHands", HandsHidden); }
    private set { PlayerPrefs.SetInt("occlusionHands", value); }
  }
  public static string HandModelName(int m) { return m == HandsOnTop ? "ON TOP" : m == HandsShown ? "SHOWN" : "HIDDEN"; }
  // _EnvironmentDepthBias that keeps a material out of the occlusion (pulls it almost to
  // the eye for the depth test; the shader scales it by UNITY_NEAR_CLIP_VALUE: +1 with
  // reversed Z, -1 on GL). Used for ON TOP hands and the fingertip spheres.
  public static float OnTopBias { get { return SystemInfo.usesReversedZBuffer ? .99f : -.99f; } }
  public static void CycleHandModel() { HandModel = (HandModel + 1) % 3; }

  public static string ModeName(int m) { return m == Hard ? "HARD" : m == Soft ? "SOFT" : "OFF"; }

  // Quest 3 / 3S only (false in the editor, on PC, phone, Quest 2 / Pro)
  public static bool Supported {
    get {
#if UNITY_ANDROID && !UNITY_EDITOR
      if (Phone.Active) return false;
      try { return EnvironmentDepthManager.IsSupported; } catch { return false; }
#else
      return false;
#endif
    }
  }

  public static bool Running { get { return manager != null && manager.enabled && manager.IsDepthAvailable; } }

  public static void Cycle() {
    int m = Mode;
    Mode = m == Soft ? Hard : m == Hard ? Off : Soft;
    Apply();
  }

  // Called by passthroughControl whenever passthrough changes, and by Cycle.
  public static void Apply() {
    if (!Supported) return;
    bool want = passthroughControl.instance != null && passthroughControl.instance.isOn && Mode != Off;
    if (!want) {
      if (manager != null && manager.enabled) {
        manager.enabled = false; // (its OnDisable turns the keywords off and stops depth)
        SwapStandard(false);
        Debug.Log("[OcclusionControl] off");
      }
      return;
    }
    if (!asked && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission)) {
      asked = true;
      OVRPermissionsRequester.Request(new[] { OVRPermissionsRequester.Permission.Scene }); // (the manager waits for it)
    }
    if (manager == null) {
      OVRCameraRig rig = Object.FindObjectOfType<OVRCameraRig>();
      if (rig == null) return;
      // added disabled so its settings are in place before OnEnable starts depth
      GameObject g = new GameObject("EnvironmentDepth");
      g.SetActive(false);
      g.transform.SetParent(rig.transform, false);
      manager = g.AddComponent<EnvironmentDepthManager>();
      manager.CustomTrackingSpace = rig.trackingSpace;
      manager.RemoveHands = false; // hands are what we most want in front
      g.AddComponent<StandardSwapRunner>();
      g.SetActive(true);
    }
    manager.OcclusionShadersMode = Mode == Hard ? OcclusionShadersMode.HardOcclusion : OcclusionShadersMode.SoftOcclusion;
    manager.enabled = true;
    SwapStandard(true);
    Debug.Log("[OcclusionControl] " + ModeName(Mode));
  }

  // ---- Standard materials ----
  // Matched by shader name (Shader.Find of the built-in Standard shaders isn't reliable in
  // a player build); each swapped material keeps its own shader and keywords to go back to.
  static Shader occ, occSpec;
  class Original { public Shader shader; public string[] keywords; }
  static readonly Dictionary<Material, Original> originals = new Dictionary<Material, Original>();
  static readonly int useEmissionID = Shader.PropertyToID("_SSUseEmission");

  internal static bool Swapping { get { return manager != null && manager.enabled; } }

  internal static void SwapStandard(bool on) {
    if (occ == null) {
      occ = Shader.Find("Hidden/SoundStage/StandardOcclusion"); occSpec = Shader.Find("Hidden/SoundStage/StandardSpecularOcclusion");
      if (occ == null || occSpec == null) { Debug.LogWarning("[OcclusionControl] occlusion Standard shaders missing"); return; }
    }
    int n = 0;
    if (on) {
      foreach (Material m in Resources.FindObjectsOfTypeAll<Material>()) {
        if (m == null || m.shader == null) continue;
        string name = m.shader.name;
        Shader to = name == "Standard" ? occ : name == "Standard (Specular setup)" ? occSpec : null;
        if (to == null) continue;
        int q = m.renderQueue;
        originals[m] = new Original { shader = m.shader, keywords = m.shaderKeywords };
        m.SetFloat(useEmissionID, m.IsKeywordEnabled("_EMISSION") ? 1 : 0);
        m.shader = to;
        m.renderQueue = q; // setting .shader resets the queue to the shader's own; transparent Standard materials need theirs (3000)
        n++;
      }
    } else {
      foreach (KeyValuePair<Material, Original> kv in originals) {
        Material m = kv.Key;
        if (m == null || (m.shader != occ && m.shader != occSpec)) continue;
        int q = m.renderQueue;
        m.shader = kv.Value.shader;
        m.shaderKeywords = kv.Value.keywords;
        m.renderQueue = q;
        n++;
      }
      // copies made from swapped materials while it ran (renderer.material) have no entry
      foreach (Material m in Resources.FindObjectsOfTypeAll<Material>()) {
        if (m == null || originals.ContainsKey(m) || (m.shader != occ && m.shader != occSpec)) continue;
        Shader back = Shader.Find(m.shader == occ ? "Standard" : "Standard (Specular setup)");
        if (back == null) continue;
        int q = m.renderQueue;
        m.shader = back;
        if (m.GetFloat(useEmissionID) > .5f) m.EnableKeyword("_EMISSION");
        m.renderQueue = q;
        n++;
      }
      originals.Clear();
    }
    if (n > 0 || !on) Debug.Log("[OcclusionControl] " + (on ? "occlusion shader on " : "Standard shader back on ") + n + " materials");
  }
}

// Picks up Standard materials loaded after occlusion started (new devices, menus).
class StandardSwapRunner : MonoBehaviour {
  void Start() { InvokeRepeating("Rescan", 3f, 3f); }
  void Rescan() { if (OcclusionControl.Swapping) OcclusionControl.SwapStandard(true); }
}
