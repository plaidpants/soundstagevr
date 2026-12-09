// Phone AR VIEW (2026-12-09): the phone build sees the patch in the real room.
//
// AR VIEW (a PhoneMode button) starts ARCore through AR Foundation: the camera image is
// drawn behind the scene (ARCameraBackground on the main camera, the environment hidden
// as in passthrough), and the phone's tracked pose moves the view. Touch still works on
// controls; dragging to look, two-finger moves and double-tap flying are off (the phone
// itself is the view). AR VIEW again goes back to the touch view where it was.
//
// How the pose is applied: the OVRCameraRig's root becomes ARCore's session origin and
// the centre-eye camera's local pose is the phone's pose in the session, so
// world = rig * session. When tracking first starts the rig is placed (level) so the
// view stays where it was. NetRoom's ALIGN ROOM then works unchanged: it measures two
// spots in the world and moves the rig - here, the session origin - so they land on the
// room's spots. On the phone the spot is where the dot in the middle of the screen meets
// a surface ARCore has found (floor, table), marked with the MARK SPOT button.
//
// XR isn't started when the app opens (the phone build turns "initialize on startup" off
// and puts the ARCore loader on Android, Editor/PhoneBuild.cs): only AR VIEW starts it,
// so the camera permission is only asked for then. The Quest build never has the ARCore
// loader, so ARCore isn't even in its APK.

using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

public class PhoneAR : MonoBehaviour {
  public static PhoneAR instance;
  public static event System.Action Changed;

  // AR VIEW is on and drives the view (the phone's pose)
  public static bool Active { get { return instance != null && instance.on; } }
  public static bool Starting { get { return instance != null && instance.starting; } }
  public static string Status { get { return instance != null ? instance.status : ""; } }

  bool on, starting, placed;
  string status = "";
  GameObject sessionGO, originGO, reticle, markUI;
  ARCameraManager camMgr;
  AROcclusionManager occlusion; // ARCore depth, for the camera hand's distance (PhoneHands)

  // for PhoneHands: the camera's frames and intrinsics, ARCore depth, and the eye
  public static ARCameraManager CameraManager { get { return Active ? instance.camMgr : null; } }
  public static AROcclusionManager Depth { get { return Active ? instance.occlusion : null; } }
  public static Transform Eye { get { return Active && instance.rig != null ? instance.rig.centerEyeAnchor : null; } }
  ARCameraBackground background;
  ARRaycastManager raycaster;
  OVRCameraRig rig;
  Camera cam;
  Button markButton;
  bool markPressed;
  static readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
  static readonly List<InputDevice> devices = new List<InputDevice>();
  InputDevice poseDevice;
  int poseKind; // 1 colour camera, 2 centre eye, 3 device
  float poseSearchAt;

  public static void Toggle() {
    if (!Phone.Active) return;
    if (instance == null) {
      GameObject g = new GameObject("PhoneAR");
      DontDestroyOnLoad(g);
      instance = g.AddComponent<PhoneAR>();
    }
    if (instance.starting) return;
    if (Application.platform != RuntimePlatform.Android) { // (Phone Mode in the Editor: there's no ARCore here)
      instance.SetStatus("AR: PHONE ONLY");
      instance.Invoke(nameof(ClearStatus), 3f);
      return;
    }
    if (instance.on) instance.StopAR();
    else instance.StartCoroutine(instance.StartAR());
  }

  void SetStatus(string s) { status = s; Changed?.Invoke(); }

  IEnumerator StartAR() {
    starting = true;
    SetStatus("STARTING");
    rig = FindObjectOfType<OVRCameraRig>();
    cam = Camera.main;
    XRManagerSettings mgr = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
    if (rig == null || cam == null || mgr == null) { Fail("no camera rig or XR settings"); yield break; }
    if (mgr.activeLoader == null) {
      yield return mgr.InitializeLoader();
      if (mgr.activeLoader == null) { Fail("ARCore didn't start"); yield break; }
    }
    mgr.StartSubsystems();
    Debug.Log("[PhoneAR] XR started: " + mgr.activeLoader.name);

    // the session (it checks ARCore is there, asks to install it if needed, and asks for
    // the camera permission) and the origin its planes and hits live under
    sessionGO = new GameObject("AR Session");
    DontDestroyOnLoad(sessionGO);
    sessionGO.AddComponent<ARSession>();
    sessionGO.AddComponent<ARInputManager>();

    originGO = new GameObject("AR Origin");
    originGO.SetActive(false); // (XROrigin reads its fields in Awake: set them first)
    DontDestroyOnLoad(originGO);
    GameObject offset = new GameObject("Offset");
    offset.transform.SetParent(originGO.transform, false);
    GameObject dummy = new GameObject("Origin Camera (unused)");
    dummy.transform.SetParent(offset.transform, false);
    Camera dc = dummy.AddComponent<Camera>();
    dc.enabled = false; // (XROrigin wants a camera; the real one stays in the rig)
    XROrigin xo = originGO.AddComponent<XROrigin>();
    xo.Camera = dc;
    xo.CameraFloorOffsetObject = offset;
    ARPlaneManager planes = originGO.AddComponent<ARPlaneManager>();
    planes.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
    raycaster = originGO.AddComponent<ARRaycastManager>();
    originGO.SetActive(true);

    // wait for the session to get going (or fail)
    float give = Time.unscaledTime + 20f;
    while (ARSession.state < ARSessionState.SessionInitializing && Time.unscaledTime < give) {
      if (ARSession.state == ARSessionState.Unsupported) { Fail("this phone doesn't support ARCore"); yield break; }
      SetStatus(ARSession.state == ARSessionState.Installing || ARSession.state == ARSessionState.NeedsInstall ? "INSTALLING ARCORE" : "STARTING");
      yield return null;
    }
    if (ARSession.state < ARSessionState.SessionInitializing) { Fail("AR session didn't start (" + ARSession.state + ")"); yield break; }

    // the camera image behind the scene, the camera's projection from ARCore
    camMgr = cam.gameObject.AddComponent<ARCameraManager>();
    background = cam.gameObject.AddComponent<ARCameraBackground>();
    // ARCore depth (Depth API, where the phone has it; it's optional in ARCoreSettings):
    // only read by the camera hand, not used to hide the scene behind real things
    occlusion = cam.gameObject.AddComponent<AROcclusionManager>();
    occlusion.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
    occlusion.environmentDepthTemporalSmoothingRequested = true;
    occlusion.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.NoOcclusion;
    if (passthroughControl.instance != null) passthroughControl.instance.SetPassthrough(true, false); // sky and landscape off, clear to black

    placed = false;
    on = true;
    starting = false;
    Application.onBeforeRender += ApplyPose;
    SetStatus("MOVE THE PHONE");
    Debug.Log("[PhoneAR] AR VIEW on (session " + ARSession.state + ")");
    MakeMarkUI();
  }

  void Fail(string why) {
    Debug.LogWarning("[PhoneAR] " + why);
    starting = false;
    Cleanup();
    SetStatus("AR: " + why.ToUpper());
    Invoke(nameof(ClearStatus), 4f);
  }

  void ClearStatus() { if (!on && !starting) SetStatus(""); }

  void StopAR() {
    if (!on) return;
    on = false;
    // the touch view takes over from where the phone was looking (level)
    if (rig != null && rig.centerEyeAnchor != null) {
      Transform eye = rig.centerEyeAnchor;
      Vector3 pos = eye.position;
      Vector3 f = eye.forward;
      float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
      float pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
      eye.localPosition = Vector3.zero;
      eye.localRotation = Quaternion.identity;
      rig.transform.position = pos;
      if (NetSpectator.instance != null) NetSpectator.instance.SetLook(yaw, pitch);
    }
    if (NetRoom.InRoom) NetRoom.Leave(); // moving by touch would put the phone out of line with the room
    Cleanup();
    SetStatus("");
    Debug.Log("[PhoneAR] AR VIEW off");
  }

  void Cleanup() {
    Application.onBeforeRender -= ApplyPose;
    if (occlusion != null) Destroy(occlusion);
    if (background != null) Destroy(background);
    if (camMgr != null) Destroy(camMgr);
    if (cam != null) cam.ResetProjectionMatrix();
    if (sessionGO != null) Destroy(sessionGO);
    if (originGO != null) Destroy(originGO);
    if (reticle != null) Destroy(reticle);
    if (markUI != null) Destroy(markUI);
    background = null; camMgr = null; raycaster = null; occlusion = null;
    poseDevice = default;
    if (passthroughControl.instance != null && passthroughControl.instance.isOn &&
        PlayerPrefs.GetInt("passthrough", 0) == 0) passthroughControl.instance.SetPassthrough(false, false);
    XRManagerSettings mgr = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
    if (mgr != null && mgr.activeLoader != null) {
      mgr.StopSubsystems();
      mgr.DeinitializeLoader();
    }
  }

  // ---- the phone's pose ----

  bool ReadPose(out Vector3 p, out Quaternion q) {
    p = Vector3.zero; q = Quaternion.identity;
    if (!poseDevice.isValid && Time.unscaledTime >= poseSearchAt) FindPoseDevice();
    if (!poseDevice.isValid) return false;
    switch (poseKind) {
      case 1: return poseDevice.TryGetFeatureValue(CommonUsages.colorCameraPosition, out p) && poseDevice.TryGetFeatureValue(CommonUsages.colorCameraRotation, out q);
      case 2: return poseDevice.TryGetFeatureValue(CommonUsages.centerEyePosition, out p) && poseDevice.TryGetFeatureValue(CommonUsages.centerEyeRotation, out q);
      default: return poseDevice.TryGetFeatureValue(CommonUsages.devicePosition, out p) && poseDevice.TryGetFeatureValue(CommonUsages.deviceRotation, out q);
    }
  }

  void FindPoseDevice() {
    poseSearchAt = Time.unscaledTime + .5f;
    InputDevices.GetDevices(devices);
    for (int kind = 1; kind <= 3; kind++) {
      foreach (InputDevice d in devices) {
        bool ok = kind == 1 ? d.TryGetFeatureValue(CommonUsages.colorCameraPosition, out Vector3 _) :
                  kind == 2 ? d.TryGetFeatureValue(CommonUsages.centerEyePosition, out Vector3 _) :
                              d.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 _);
        if (!ok) continue;
        poseDevice = d; poseKind = kind;
        Debug.Log("[PhoneAR] pose from \"" + d.name + "\" (" + (kind == 1 ? "colour camera" : kind == 2 ? "centre eye" : "device") + ")");
        return;
      }
    }
  }

  void Update() {
    if (!on) return;
    ApplyPose();
    UpdateReticle();
    if (!placed) SetStatus(ARSession.state == ARSessionState.SessionTracking ? "AR" : "MOVE THE PHONE");
  }

  void ApplyPose() {
    if (!on || rig == null || rig.centerEyeAnchor == null) return;
    if (!ReadPose(out Vector3 p, out Quaternion q)) return;
    Transform eye = rig.centerEyeAnchor;
    if (!placed) {
      if (ARSession.state != ARSessionState.SessionTracking) return;
      // keep the view where it was: the eye at the same place, the same heading, level
      Vector3 f = eye.forward;
      float eyeYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
      Vector3 pf = q * Vector3.forward;
      float poseYaw = Mathf.Atan2(pf.x, pf.z) * Mathf.Rad2Deg;
      Vector3 eyePos = eye.position;
      if (rig.trackingSpace != null) { rig.trackingSpace.localPosition = Vector3.zero; rig.trackingSpace.localRotation = Quaternion.identity; }
      rig.transform.rotation = Quaternion.Euler(0, eyeYaw - poseYaw, 0);
      rig.transform.position = eyePos - rig.transform.rotation * p;
      placed = true;
      SetStatus("AR");
      Debug.Log("[PhoneAR] tracking: view placed where it was");
    }
    eye.localPosition = p;
    eye.localRotation = q;
  }

  // ---- marking room spots (NetRoom's ALIGN ROOM) ----

  // where the middle of the screen meets a surface ARCore has found, in the world
  public bool SpotAtCentre(out Vector3 world) {
    world = Vector3.zero;
    if (!on || !placed || raycaster == null || cam == null || rig == null) return false;
    Ray r = cam.ViewportPointToRay(new Vector3(.5f, .5f, 0));
    Transform t = rig.transform;
    Ray sr = new Ray(t.InverseTransformPoint(r.origin), t.InverseTransformDirection(r.direction)); // session space
    if (!raycaster.Raycast(sr, hits, TrackableType.PlaneWithinPolygon | TrackableType.PlaneEstimated)) return false;
    world = t.TransformPoint(hits[0].pose.position);
    return true;
  }

  // NetRoom asks: the spot to mark, and whether MARK SPOT was pressed (once)
  public static bool Aligning { get { return Active && NetRoom.Aligning; } }
  public static bool TakeMark() {
    if (instance == null || !instance.markPressed) return false;
    instance.markPressed = false;
    return true;
  }

  void UpdateReticle() {
    bool show = NetRoom.Aligning;
    if (markUI != null) markUI.SetActive(show);
    bool hit = SpotAtCentre(out Vector3 spot);
    if (markButton != null) markButton.interactable = hit;
    if (!show || !hit) { if (reticle != null) reticle.SetActive(false); return; }
    if (reticle == null) {
      reticle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
      Destroy(reticle.GetComponent<Collider>());
      reticle.name = "AR spot";
      reticle.transform.localScale = Vector3.one * .03f;
      Shader sh = Shader.Find("Sprites/Default");
      if (sh != null) reticle.GetComponent<Renderer>().material = new Material(sh) { color = new Color(.3f, 1f, 1f, .9f) };
    }
    reticle.SetActive(true);
    reticle.transform.position = spot;
  }

  // a dot in the middle of the screen and a MARK SPOT button, while aligning
  void MakeMarkUI() {
    if (markUI != null) return;
    markUI = new GameObject("PhoneAR UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
    DontDestroyOnLoad(markUI);
    Canvas c = markUI.GetComponent<Canvas>();
    c.renderMode = RenderMode.ScreenSpaceOverlay;
    c.sortingOrder = 110;
    CanvasScaler cs = markUI.GetComponent<CanvasScaler>();
    cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
    cs.referenceResolution = new Vector2(1920, 1080);
    cs.matchWidthOrHeight = .5f;

    GameObject dot = new GameObject("Dot", typeof(RectTransform), typeof(Image));
    dot.transform.SetParent(markUI.transform, false);
    RectTransform dr = dot.GetComponent<RectTransform>();
    dr.anchorMin = dr.anchorMax = dr.pivot = new Vector2(.5f, .5f);
    dr.sizeDelta = new Vector2(16, 16);
    Image di = dot.GetComponent<Image>();
    di.color = new Color(.3f, 1f, 1f, .9f);
    di.raycastTarget = false;

    GameObject b = new GameObject("MARK SPOT", typeof(RectTransform), typeof(Image), typeof(Button));
    b.transform.SetParent(markUI.transform, false);
    RectTransform br = b.GetComponent<RectTransform>();
    br.anchorMin = br.anchorMax = br.pivot = new Vector2(.5f, 0);
    br.anchoredPosition = new Vector2(0, 40);
    br.sizeDelta = new Vector2(360, 120);
    b.GetComponent<Image>().color = new Color(0f, .35f, .45f, .75f);
    markButton = b.GetComponent<Button>();
    markButton.onClick.AddListener(() => { markPressed = true; });
    GameObject tg = new GameObject("Label", typeof(RectTransform), typeof(Text));
    tg.transform.SetParent(b.transform, false);
    RectTransform tr = tg.GetComponent<RectTransform>();
    tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
    Text t = tg.GetComponent<Text>();
    t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    t.text = "MARK SPOT";
    t.fontSize = 44;
    t.alignment = TextAnchor.MiddleCenter;
    t.color = new Color(.6f, 1f, 1f, .95f);
    t.raycastTarget = false;
    markUI.SetActive(false);
  }

  void OnApplicationPause(bool paused) {
    // back from the background: ARCore re-localises; keep the placement (its origin holds)
  }

  void OnDestroy() {
    Application.onBeforeRender -= ApplyPose;
  }
}
