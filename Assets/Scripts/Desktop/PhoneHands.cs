// Phone hand tracking (2026-12-09): your hand, seen by the phone's camera in AR VIEW,
// plays and moves things like Quest hand tracking does.
//
// * MediaPipe's hand landmarker (PhoneExtras/android/PhoneHands.java, added to the phone
//   build only by PhoneBuild.PhoneHandsGradle) finds 21 points on the hand in ARCore's
//   camera frames, a few dozen times a second.
// * Distance: MediaPipe also gives the hand's shape in metres (for an average hand); the
//   hand is placed at the distance where that shape lines up with what the camera sees.
//   Where the phone has ARCore depth, the depth at the palm corrects that for the size of
//   your own hand (learned slowly, kept in PlayerPrefs "phoneHandScale").
// * Each result is placed with the phone's pose from when its frame was taken.
// * Fingertips: yellow FingertipPoker spheres press keys, buttons and pads.
// * Pinch (thumb + index): the trigger of the phone's hand (DesktopMode's manipulator),
//   which sits at the pinch in hands mode while the hand is seen and no finger is on the
//   screen - grab knobs, sliders, plugs and devices.
// * Others in the room see the hand as a palm and five fingertips (NetPlayer / NetHand).
//
// On by default in AR VIEW (PlayerPrefs "phoneHands"); one hand at a time.
//
// PRESENCE ONLY for now (2026-12-09): the hand is drawn on the phone and sent to the
// others, but doesn't press, grab or open the menu - touch does that. Measured on a
// Galaxy S20 Ultra (Snapdragon 865), GPU delegate, 320x240 frames:
//   * 10-12 results a second, 80-100 ms behind the real hand; MediaPipe itself 55-75 ms
//     a frame (the CPU delegate was slower, and 640x480 frames barely changed it)
//   * across the picture the hand is placed well; its distance wobbles by centimetres:
//     ARCore depth (160x90 here) near the fingers often hits what's behind them
//     (depth/hand ratios from 1.6 to 7.8 in one minute), and the hand-size learning ran to
//     its 2x limit (with that, the hand looked the right size and in the right place)
//   * James: "roughly in the right place but it sure isn't reliable enough to use to
//     control things. You can wave though."
// The control path is all here and works (fingertip pokers, pinch = trigger through
// DesktopMode, pinky pinch = menu through QuestInput): PlayerPrefs "phoneHandsControl" = 1
// turns it back on. Worth trying again on a newer phone (faster NPU/GPU, a better depth
// sensor or ARCore depth at a higher resolution) - compare the [PhoneHands] log line above.
// The other idea for control without exact depth: point and pinch - a ray from the camera
// through the index fingertip picks what it's over (the hand's place across the picture is
// the reliable part), pinch grabs, and a grabbed control follows the hand sideways.

using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

[DefaultExecutionOrder(-200)] // before DesktopMode and the manipulators read it
public class PhoneHands : MonoBehaviour {
  public static PhoneHands instance;

  public static bool Enabled {
    get { return PlayerPrefs.GetInt("phoneHands", 1) == 1; }
    set { PlayerPrefs.SetInt("phoneHands", value ? 1 : 0); }
  }

  // ---- what the rest of the app reads ----
  public static bool Tracking { get { return instance != null && instance.tracking; } }
  // presence only unless "phoneHandsControl" is on (see the top of this file)
  public static bool Control { get { return PlayerPrefs.GetInt("phoneHandsControl", 0) == 1; } }
  public static bool Driving { get { return Tracking && Control && !PointerInput.Held; } }
  public static bool Pinching { get { return instance != null && instance.pinching; } }
  public static bool IsRight { get { return instance == null || instance.isRight; } }
  public static Vector3 GrabPoint { get { return instance != null ? instance.grabPoint : Vector3.zero; } }
  public static Quaternion GrabRotation { get { return instance != null ? instance.handRot : Quaternion.identity; } }
  public static Vector3 PalmPosition { get { return instance != null ? instance.joints[9].position : Vector3.zero; } }
  public static Quaternion PalmRotation { get { return GrabRotation; } }
  public static Vector3[] TipsLocal {
    get {
      if (instance == null) return null;
      Quaternion inv = Quaternion.Inverse(instance.handRot);
      Vector3 palm = PalmPosition;
      for (int i = 0; i < 5; i++) instance.tipsLocal[i] = inv * (instance.joints[Tips[i]].position - palm);
      return instance.tipsLocal;
    }
  }
  // pinky pinch (thumb + little finger): the menu, as with Quest hands (QuestInput)
  public static bool MenuHeld { get { return Driving && instance.pinkyPinching; } }
  public static bool MenuDown { get { return Driving && instance.pinkyChangedFrame == Time.frameCount && instance.pinkyPinching; } }
  public static bool MenuUp { get { return instance != null && instance.pinkyChangedFrame == Time.frameCount && !instance.pinkyPinching; } }
  public static string Status { get { return instance != null ? instance.status : ""; } }

  [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
  static void Boot() {
    if (!Phone.Active || instance != null) return;
    GameObject g = new GameObject("PhoneHands");
    DontDestroyOnLoad(g);
    instance = g.AddComponent<PhoneHands>();
  }

  static readonly int[] Tips = { 4, 8, 12, 16, 20 };
  static readonly int[] Palm = { 0, 5, 9, 13, 17 };
  static readonly int[][] Chains = {
    new[] { 0, 1, 2, 3, 4 }, new[] { 5, 6, 7, 8 }, new[] { 9, 10, 11, 12 }, new[] { 13, 14, 15, 16 }, new[] { 17, 18, 19, 20 },
    new[] { 0, 5, 9, 13, 17, 0 } };

  public float pinchOn = .03f, pinchOff = .045f;   // thumb-index tip distance, metres
  public float lostAfter = .4f;                      // hold the hand this long after it's last seen
  public float smoothing = .5f;                      // per-joint blend towards each new result
  public int axesFix;                                 // extra quarter turns if the hand shows up rotated (PlayerPrefs "phoneHandAxes")

  bool running, tracking, pinching, pinkyPinching, isRight = true;
  int pinkyChangedFrame = -1;
  string status = "";
  AndroidJavaObject bridge;
  float lastSeen = -10;
  float handScale = 1f;
  Vector3 grabPoint;
  Quaternion handRot = Quaternion.identity;
  readonly Vector3[] tipsLocal = new Vector3[5];

  // the frame being worked on
  long inFlight = -1;
  int frameW, frameH;
  float fx, fy, cx, cy;
  Vector3 eyePos; Quaternion eyeRot;
  ScreenOrientation orientation;
  sbyte[] rgba; // (sbyte: what Unity passes to Java as a byte[])
  string depthWhy = "";
  byte[] depthBytes; int depthW, depthH, depthStride, depthPixel; bool depthFloat, depthOk;

  // results
  readonly Vector3[] imgPts = new Vector3[21], worldPts = new Vector3[21], cam = new Vector3[21];
  readonly Vector3[] target = new Vector3[21];
  readonly Transform[] joints = new Transform[21];
  GameObject handRoot;
  LineRenderer[] lines;
  readonly List<FingertipPoker> pokers = new List<FingertipPoker>();
  manipulator owner;

  // stats
  int results, framesSent, depthUsed, depthSamples; float statsAt, latencySum, mpSum, lastK;
  string intrText = "";

  void Awake() {
    handScale = Mathf.Clamp(PlayerPrefs.GetFloat("phoneHandScale", 1f), .6f, 2.5f);
    axesFix = PlayerPrefs.GetInt("phoneHandAxes", 0);
  }

  void Update() {
    bool want = Enabled && PhoneAR.Active && PhoneAR.CameraManager != null;
    if (want && !running) StartTracking();
    if (!want && running) StopTracking();
    if (!running) { SetTracked(false); return; }
    Poll();
    if (tracking && Time.unscaledTime - lastSeen > lostAfter) SetTracked(false);
    HandInput.external = Driving;
    HandInput.externalHands[1] = new HandInput.Hand {
      tracked = tracking, inputValid = tracking, pinchIndex = pinching ? 1f : 0f,
      pointerPosition = grabPoint, pointerRotation = handRot };
    if (inFlight < 0) Send();
    if (Time.unscaledTime - statsAt > 10f) Stats();
  }

  // ---- start / stop ----

  void StartTracking() {
    running = true;
    status = "HANDS: STARTING";
#if SOUNDSTAGE_PHONE && UNITY_ANDROID && !UNITY_EDITOR
    try {
      using (AndroidJavaClass up = new AndroidJavaClass("com.unity3d.player.UnityPlayer")) {
        AndroidJavaObject activity = up.GetStatic<AndroidJavaObject>("currentActivity");
        bridge = new AndroidJavaObject("com.hardlightlabs.soundstage.PhoneHands");
        // GPU first (2026-12-09: GPU ~11 results/s, CPU ~8 at 640x480); PlayerPrefs "phoneHandsGpu" = 0 for CPU first
        if (!bridge.Call<bool>("start", activity, PlayerPrefs.GetInt("phoneHandsGpu", 1) == 1)) {
          status = "HANDS: " + bridge.Call<string>("getError");
          Debug.LogWarning("[PhoneHands] didn't start: " + bridge.Call<string>("getError"));
          bridge = null;
          return;
        }
        Debug.Log("[PhoneHands] hand tracking on (" + bridge.Get<string>("delegate") + "), hand scale " + handScale.ToString("F2") +
                  (Control ? ", controls things (phoneHandsControl)" : ", shown only"));
      }
    } catch (System.Exception e) {
      Debug.LogWarning("[PhoneHands] no hand tracking in this build: " + e.Message);
      bridge = null;
      status = "HANDS: NOT IN THIS BUILD";
      return;
    }
#else
    Debug.Log("[PhoneHands] hand tracking needs the phone build");
    status = "HANDS: PHONE BUILD ONLY";
    return;
#endif
    BuildHand();
    status = "";
    inFlight = -1;
    statsAt = Time.unscaledTime;
  }

  void StopTracking() {
    running = false;
    SetTracked(false);
    HandInput.external = false;
    if (bridge != null) { try { bridge.Call("stop"); } catch { } bridge.Dispose(); bridge = null; }
    if (handRoot != null) Destroy(handRoot);
    handRoot = null;
    pokers.Clear();
    PlayerPrefs.SetFloat("phoneHandScale", handScale);
    status = "";
    Debug.Log("[PhoneHands] hand tracking off");
  }

  void OnDestroy() { if (running) StopTracking(); }

  // ---- the hand ----

  void BuildHand() {
    handRoot = new GameObject("PhoneHand");
    DontDestroyOnLoad(handRoot);
    for (int i = 0; i < 21; i++) {
      joints[i] = new GameObject("j" + i).transform;
      joints[i].SetParent(handRoot.transform, false);
    }
    Shader sh = Shader.Find("Sonic Ether/Particles/Additive");
    Material m = sh != null ? new Material(sh) : new Material(Shader.Find("Sprites/Default"));
    m.SetColor("_TintColor", new Color(.05f, .1f, .2f, .5f));
    m.SetFloat("_EmissionGain", .3f);
    lines = new LineRenderer[Chains.Length];
    for (int c = 0; c < Chains.Length; c++) {
      LineRenderer l = new GameObject("bones" + c).AddComponent<LineRenderer>();
      l.transform.SetParent(handRoot.transform, false);
      l.sharedMaterial = m;
      l.widthMultiplier = .006f;
      l.positionCount = Chains[c].Length;
      l.useWorldSpace = true;
      lines[c] = l;
    }
    foreach (manipulator mp in FindObjectsOfType<manipulator>(true)) if (mp.ControllerIndex == 1) owner = mp;
    if (!Control) { } // presence only: no fingertip pokers
    else if (owner != null) foreach (int t in Tips) pokers.Add(FingertipPoker.Create(joints[t], owner, .008f));
    else Debug.LogWarning("[PhoneHands] no manipulator for the fingertips");
    handRoot.SetActive(false);
  }

  void SetTracked(bool on) {
    if (on == tracking) return;
    tracking = on;
    if (!on) { pinching = false; if (pinkyPinching) { pinkyPinching = false; pinkyChangedFrame = Time.frameCount; } }
    if (handRoot != null) handRoot.SetActive(on);
  }

  // ---- frames in ----

  void Send() {
    ARCameraManager cm = PhoneAR.CameraManager;
    Transform eye = PhoneAR.Eye;
    if (bridge == null || cm == null || eye == null) return;
    if (!cm.TryGetIntrinsics(out XRCameraIntrinsics intr)) return;
    if (!cm.TryAcquireLatestCpuImage(out XRCpuImage image)) return;
    try {
      // smaller frames are much quicker to convert and hand over; MediaPipe works on
      // 192-224 px views of the hand anyway (PlayerPrefs "phoneHandsWidth", default 320)
      int div = Mathf.Max(1, Mathf.RoundToInt((float)image.width / PlayerPrefs.GetInt("phoneHandsWidth", 320)));
      var conv = new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32, XRCpuImage.Transformation.None);
      conv.outputDimensions = new Vector2Int(image.width / div, image.height / div);
      int size = image.GetConvertedDataSize(conv);
      using (var buf = new NativeArray<byte>(size, Allocator.Temp)) {
        image.Convert(conv, buf);
        if (rgba == null || rgba.Length != size) rgba = new sbyte[size];
        buf.Reinterpret<sbyte>(1).CopyTo(rgba);
      }
      frameW = conv.outputDimensions.x; frameH = conv.outputDimensions.y;
      float sx = (float)frameW / intr.resolution.x, sy = (float)frameH / intr.resolution.y;
      fx = intr.focalLength.x * sx; fy = intr.focalLength.y * sy;
      cx = intr.principalPoint.x * sx; cy = intr.principalPoint.y * sy;
      intrText = "camera " + image.width + "x" + image.height + ", intrinsics f " + intr.focalLength.ToString("F0") + " c " + intr.principalPoint.ToString("F0") + " for " + intr.resolution;
    } finally { image.Dispose(); }
    eyePos = eye.position; eyeRot = eye.rotation;
    orientation = Screen.orientation;
    GrabDepth();
    long stamp = (long)(Time.realtimeSinceStartupAsDouble * 1000.0);
    if (stamp <= inFlight) stamp = inFlight + 1;
    bool ok;
    try { ok = bridge.Call<bool>("detect", rgba, frameW, frameH, stamp); } catch (System.Exception e) { Debug.LogWarning("[PhoneHands] " + e.Message); ok = false; }
    if (ok) { inFlight = stamp; framesSent++; }
  }

  void GrabDepth() {
    depthOk = false;
    AROcclusionManager oc = PhoneAR.Depth;
    if (oc == null) { depthWhy = "no manager"; return; }
    if (!oc.TryAcquireEnvironmentDepthCpuImage(out XRCpuImage d)) {
      depthWhy = "no image (mode " + oc.currentEnvironmentDepthMode + ", subsystem " + (oc.subsystem != null && oc.subsystem.running ? "running" : "off") + ")";
      return;
    }
    try {
      if (d.format != XRCpuImage.Format.DepthUint16 && d.format != XRCpuImage.Format.DepthFloat32) { depthWhy = "format " + d.format; return; }
      depthWhy = "";
      XRCpuImage.Plane p = d.GetPlane(0);
      if (depthBytes == null || depthBytes.Length != p.data.Length) depthBytes = new byte[p.data.Length];
      p.data.CopyTo(depthBytes);
      depthW = d.width; depthH = d.height; depthStride = p.rowStride; depthPixel = p.pixelStride;
      depthFloat = d.format == XRCpuImage.Format.DepthFloat32;
      depthOk = true;
    } finally { d.Dispose(); }
  }

  // metres at a point of the camera frame, or 0
  float DepthAt(float u, float v) {
    if (!depthOk) return 0;
    // the depth image can have another shape than the camera frame (2026-12-09: 160x90
    // against 640x480): same width of view, cropped top and bottom (or the sides)
    float s = Mathf.Max((float)depthW / frameW, (float)depthH / frameH);
    float xOff = (frameW - depthW / s) * .5f, yOff = (frameH - depthH / s) * .5f;
    int x = (int)((u - xOff) * s), y = (int)((v - yOff) * s);
    if (x < 0 || y < 0 || x >= depthW || y >= depthH) return 0;
    int i = y * depthStride + x * depthPixel;
    if (depthFloat) return i + 3 < depthBytes.Length ? System.BitConverter.ToSingle(depthBytes, i) : 0;
    return i + 1 < depthBytes.Length ? (depthBytes[i] | (depthBytes[i + 1] << 8)) * .001f : 0;
  }

  // ---- results out ----

  void Poll() {
    if (bridge == null || inFlight < 0) return;
    long stamp = bridge.Call<long>("getStamp");
    if (stamp != inFlight) {
      if (!bridge.Call<bool>("isBusy") && stamp < inFlight) { // dropped (an error): send again
        if ((long)(Time.realtimeSinceStartupAsDouble * 1000.0) - inFlight > 500) inFlight = -1;
      }
      return;
    }
    float[] a = bridge.Call<float[]>("getResult");
    latencySum += (float)(Time.realtimeSinceStartupAsDouble * 1000.0 - inFlight);
    try { mpSum += bridge.Get<long>("lastMs"); } catch { }
    results++;
    inFlight = -1;
    if (a == null || a.Length < 1 + 2 + 126 || a[0] < 1) return;
    // (2026-12-09: a right hand came out as MediaPipe's "Right" from the back camera, so no flip)
    isRight = a[1] > .5f;
    for (int i = 0; i < 21; i++) {
      imgPts[i] = new Vector3(a[3 + i * 3], a[4 + i * 3], a[5 + i * 3]);
      worldPts[i] = new Vector3(a[66 + i * 3], a[67 + i * 3], a[68 + i * 3]);
    }
    if (!Place()) return;
    lastSeen = Time.unscaledTime;
    bool first = !tracking;
    SetTracked(true);
    for (int i = 0; i < 21; i++) {
      Vector3 p = joints[i].position;
      joints[i].position = first || (target[i] - p).sqrMagnitude > .05f * .05f ? target[i] : Vector3.Lerp(p, target[i], smoothing);
    }
    for (int c = 0; c < Chains.Length; c++)
      for (int k = 0; k < Chains[c].Length; k++) lines[c].SetPosition(k, joints[Chains[c][k]].position);

    Vector3 w = joints[0].position, i5 = joints[5].position, p17 = joints[17].position;
    Vector3 fwd = (i5 + p17) * .5f - w, side = i5 - p17;
    Vector3 up = Vector3.Cross(side, fwd);
    if (!isRight) up = -up;
    if (fwd.sqrMagnitude > 1e-6f && up.sqrMagnitude > 1e-8f) handRot = Quaternion.LookRotation(fwd.normalized, up.normalized);
    float pinchDist = (worldPts[4] - worldPts[8]).magnitude * handScale;
    pinching = pinching ? pinchDist < pinchOff : pinchDist < pinchOn;
    float pinkyDist = (worldPts[4] - worldPts[20]).magnitude * handScale;
    bool pinky = !pinching && (pinkyPinching ? pinkyDist < pinchOff : pinkyDist < pinchOn);
    if (pinky != pinkyPinching) { pinkyPinching = pinky; pinkyChangedFrame = Time.frameCount; }
    grabPoint = (joints[4].position + joints[8].position) * .5f;
  }

  // the hand's points in the world, from this result (false if it makes no sense)
  bool Place() {
    // the hand's offset T from the camera so its metric shape (world landmarks) projects
    // onto the image points: (u - cx)(z + Tz) = fx (x + Tx), same for v - linear, least squares
    double a00 = 0, a02 = 0, a11 = 0, a12 = 0, a22 = 0, b0 = 0, b1 = 0, b2 = 0;
    for (int i = 0; i < 21; i++) {
      double du = imgPts[i].x * frameW - cx, dv = imgPts[i].y * frameH - cy;
      Vector3 w = worldPts[i];
      double r1 = du * w.z - fx * w.x, r2 = dv * w.z - fy * w.y;
      // row1 = (fx, 0, -du), row2 = (0, fy, -dv)
      a00 += fx * fx; a02 += -fx * du; a11 += fy * fy; a12 += -fy * dv; a22 += du * du + dv * dv;
      b0 += fx * r1; b1 += fy * r2; b2 += -du * r1 - dv * r2;
    }
    // solve [[a00, 0, a02], [0, a11, a12], [a02, a12, a22]] t = b (Cramer)
    double[,] m = { { a00, 0, a02 }, { 0, a11, a12 }, { a02, a12, a22 } };
    double det = Det3(m, null, -1);
    if (System.Math.Abs(det) < 1e-9) return false;
    double[] bv = { b0, b1, b2 };
    double tx = Det3(m, bv, 0) / det, ty = Det3(m, bv, 1) / det, tz = Det3(m, bv, 2) / det;
    if (tz < .05 || tz > 2.5) return false;
    Vector3 T = new Vector3((float)tx, (float)ty, (float)tz);
    for (int i = 0; i < 21; i++) cam[i] = worldPts[i] + T;

    // ARCore depth at the palm: learn how big this hand really is
    if (depthOk) {
      float sumK = 0; int n = 0;
      foreach (int i in Palm) {
        float d = DepthAt(imgPts[i].x * frameW, imgPts[i].y * frameH);
        if (d < .08f || d > 2.5f) continue;
        float k = d / (cam[i].z * handScale);
        depthSamples++; lastK = k;
        if (k < .5f || k > 2f) continue; // something in front of / behind the hand there
        sumK += k; n++;
      }
      if (n >= 3) {
        handScale = Mathf.Clamp(handScale * Mathf.Lerp(1f, sumK / n, .1f), .6f, 2.5f);
        depthUsed++;
      }
    }

    // camera frame (sensor image: x right, y down, z forward) to the Unity camera, which
    // turns with the screen, then the world as the phone was when the frame was taken
    int quarter;
    switch (orientation) {
      case ScreenOrientation.LandscapeLeft: quarter = 0; break;
      case ScreenOrientation.PortraitUpsideDown: quarter = 1; break;
      case ScreenOrientation.LandscapeRight: quarter = 2; break;
      default: quarter = 3; break; // portrait
    }
    quarter = (quarter + axesFix) & 3;
    for (int i = 0; i < 21; i++) {
      Vector3 c = cam[i] * handScale;
      float x = c.x, y = -c.y, rx, ry;
      switch (quarter) {
        case 1: rx = -y; ry = x; break;
        case 2: rx = -x; ry = -y; break;
        case 3: rx = y; ry = -x; break;
        default: rx = x; ry = y; break;
      }
      target[i] = eyePos + eyeRot * new Vector3(rx, ry, c.z);
    }
    return true;
  }

  // determinant of m, with column col replaced by b (col < 0: m itself)
  static double Det3(double[,] m, double[] b, int col) {
    double E(int r, int c) { return c == col ? b[r] : m[r, c]; }
    return E(0, 0) * (E(1, 1) * E(2, 2) - E(1, 2) * E(2, 1))
         - E(0, 1) * (E(1, 0) * E(2, 2) - E(1, 2) * E(2, 0))
         + E(0, 2) * (E(1, 0) * E(2, 1) - E(1, 1) * E(2, 0));
  }

  void Stats() {
    if ((results > 0 || framesSent > 0) && LogPolicy.Periodic)
      Debug.Log("[PhoneHands] " + (results / Mathf.Max(1f, Time.unscaledTime - statsAt)).ToString("F1") + " results/s, " +
                (latencySum / Mathf.Max(1, results)).ToString("F0") + " ms each, " + (tracking ? (isRight ? "right" : "left") + " hand seen" : "no hand") +
                ", frame " + frameW + "x" + frameH + ", depth " + (depthOk ? depthW + "x" + depthH : "none: " + depthWhy) + " (used " + depthUsed + "x), hand scale " + handScale.ToString("F2") +
                (pinching ? ", pinching" : "") + "; MediaPipe " + (mpSum / Mathf.Max(1, results)).ToString("F0") + " ms; depth samples " + depthSamples +
                " (last depth/hand " + lastK.ToString("F2") + "); " + intrText);
    statsAt = Time.unscaledTime; results = 0; framesSent = 0; latencySum = 0; depthUsed = 0; mpSum = 0; depthSamples = 0;
  }
}
