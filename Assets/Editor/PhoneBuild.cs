// The phone build (2026-11-25): see QuestBuildMenu (Build Phone ...) and
// Scripts/Desktop/PhoneMode.cs.
//
// Settings: for the length of the build, the Oculus XR loader is taken off Android (no VR
// start-up, no Meta manifest entries from the XR plug-in), the app gets its own package
// name (so it sits beside the Quest app and is never mistaken for it) and turns with
// the phone (landscape both ways, and portrait). Everything is put back afterwards, so
// ProjectSettings and the XR settings stay as the Quest build needs them.
//
// (2026-12-09) AR VIEW (Scripts/Desktop/PhoneAR.cs): the phone build also gets the ARCore
// loader on Android, with "initialize XR on startup" off (AR VIEW starts it), and both
// are put back afterwards. ARCore needs OpenGL ES 3 as the first graphics API (it fails
// the build on Vulkan), so the phone build is GLES3 only, also put back afterwards. ARCore's own build step only adds its libraries and manifest
// entries when its loader is on, so the Quest build has none of it.
//
// Manifest: Plugins/Android/AndroidManifest.xml is the Quest's. In a phone build the
// generated Gradle project's manifests lose the VR parts: the VR launcher category, the
// head-tracking requirement (a phone has none), the Quest-only meta-data and hand
// tracking, and "exclude from recents".
//
// SoundStage > Phone Mode in Editor: runs the phone's touch controls in Play mode
// (mouse as the finger), for trying them without a build.

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;

public static class PhoneBuild {
  public static bool active; // a phone build is running
  const string OculusLoader = "Unity.XR.Oculus.OculusLoader";
  const string ARCoreLoader = "UnityEngine.XR.ARCore.ARCoreLoader";
  const string PhoneSuffix = "Phone";

  public class Settings : IDisposable {
    readonly string oldId;
    readonly UIOrientation oldOrientation;
    readonly bool oldPL, oldPR, oldLL, oldLR;
    readonly bool loaderRemoved, arcoreAdded, oldInitOnStart;
    readonly UnityEngine.Rendering.GraphicsDeviceType[] oldApis;
    readonly bool oldAutoApi;
    readonly UnityEngine.Object[] oldPreloaded;
    readonly bool oldOverrideId;

    public Settings() {
      var target = NamedBuildTarget.Android;
      oldId = PlayerSettings.GetApplicationIdentifier(target);
      oldOrientation = PlayerSettings.defaultInterfaceOrientation;
      oldPL = PlayerSettings.allowedAutorotateToPortrait;
      oldPR = PlayerSettings.allowedAutorotateToPortraitUpsideDown;
      oldLL = PlayerSettings.allowedAutorotateToLandscapeLeft;
      oldLR = PlayerSettings.allowedAutorotateToLandscapeRight;
      oldPreloaded = PlayerSettings.GetPreloadedAssets();  // taking the loader off drops its settings from these
      oldOverrideId = OverrideId();                         // setting the package name turns this on

      if (!oldId.EndsWith(PhoneSuffix)) PlayerSettings.SetApplicationIdentifier(target, oldId + PhoneSuffix);
      PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
      PlayerSettings.allowedAutorotateToPortrait = true;
      PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
      PlayerSettings.allowedAutorotateToLandscapeLeft = true;
      PlayerSettings.allowedAutorotateToLandscapeRight = true;
      loaderRemoved = SetOculusLoader(false);
      arcoreAdded = SetLoader(ARCoreLoader, true);
      oldAutoApi = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android);
      oldApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
      PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
      PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
      oldInitOnStart = InitOnStart(false);
      active = true;
      Debug.Log("[PhoneBuild] " + PlayerSettings.GetApplicationIdentifier(target) + ", landscape and portrait, " +
                (loaderRemoved ? "Oculus loader off for this build" : "no Oculus loader was on") +
                (arcoreAdded ? ", ARCore loader on (started by AR VIEW, not at launch)" : ", ARCore loader not added") + ", OpenGL ES 3");
    }

    public void Dispose() {
      active = false;
      var target = NamedBuildTarget.Android;
      PlayerSettings.SetApplicationIdentifier(target, oldId);
      PlayerSettings.defaultInterfaceOrientation = oldOrientation;
      PlayerSettings.allowedAutorotateToPortrait = oldPL;
      PlayerSettings.allowedAutorotateToPortraitUpsideDown = oldPR;
      PlayerSettings.allowedAutorotateToLandscapeLeft = oldLL;
      PlayerSettings.allowedAutorotateToLandscapeRight = oldLR;
      if (arcoreAdded) SetLoader(ARCoreLoader, false);
      PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, oldApis);
      PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, oldAutoApi);
      InitOnStart(oldInitOnStart);
      if (loaderRemoved) SetOculusLoader(true);
      PlayerSettings.SetPreloadedAssets(oldPreloaded);
      OverrideId(oldOverrideId);
      AssetDatabase.SaveAssets();
      Debug.Log("[PhoneBuild] Quest settings back: " + oldId + (loaderRemoved ? ", Oculus loader on" : ""));
    }
  }

  // ProjectSettings' overrideDefaultApplicationIdentifier (no PlayerSettings API for it)
  static SerializedObject PlayerSettingsObject() {
    UnityEngine.Object ps = Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings");
    return ps != null ? new SerializedObject(ps) : null;
  }
  static bool OverrideId() {
    SerializedProperty p = PlayerSettingsObject()?.FindProperty("overrideDefaultApplicationIdentifier");
    return p != null && p.boolValue;
  }
  static void OverrideId(bool on) {
    SerializedObject so = PlayerSettingsObject();
    SerializedProperty p = so?.FindProperty("overrideDefaultApplicationIdentifier");
    if (p == null || p.boolValue == on) return;
    p.boolValue = on;
    so.ApplyModifiedPropertiesWithoutUndo();
  }

  // on: put the Oculus loader (back) on Android; off: take it off. Returns whether it changed.
  static bool SetOculusLoader(bool on) { return SetLoader(OculusLoader, on); }

  static bool SetLoader(string loader, bool on) {
    XRGeneralSettings_Get(out var manager);
    if (manager == null) { Debug.LogWarning("[PhoneBuild] no XR settings for Android"); return false; }
    bool has = manager.activeLoaders.Any(l => l != null && l.GetType().FullName == loader);
    if (on == has) return false;
    bool ok = on ? XRPackageMetadataStore.AssignLoader(manager, loader, BuildTargetGroup.Android)
                 : XRPackageMetadataStore.RemoveLoader(manager, loader, BuildTargetGroup.Android);
    if (!ok) Debug.LogWarning("[PhoneBuild] couldn't " + (on ? "add" : "remove") + " " + loader);
    return ok;
  }

  // Android's "initialize XR on startup"; returns what it was
  static bool InitOnStart(bool on) {
    var s = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
    if (s == null) return on;
    bool was = s.InitManagerOnStart;
    if (was != on) { s.InitManagerOnStart = on; EditorUtility.SetDirty(s); }
    return was;
  }

  static void XRGeneralSettings_Get(out UnityEngine.XR.Management.XRManagerSettings manager) {
    var s = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
    manager = s != null ? s.Manager : null;
  }

  // ---- the generated manifests ----

  public class Manifest : IPostGenerateGradleAndroidProject {
    public int callbackOrder { get { return 10000; } } // after the Meta / Oculus processors
    public void OnPostGenerateGradleAndroidProject(string path) {
      if (!active) return;
      foreach (string m in new[] {
        Path.Combine(path, "src", "main", "AndroidManifest.xml"),
        Path.Combine(path, "..", "launcher", "src", "main", "AndroidManifest.xml") }) {
        if (File.Exists(m)) Strip(m);
      }
    }

    static readonly string[] removeLinesWith = {
      "com.oculus.intent.category.VR",
      "android.hardware.vr.headtracking",
      "com.samsung.android.vr.application.mode",
      "com.oculus.supportedDevices",
      "com.oculus.vr.focusaware",
      "com.oculus.handtracking",
      "oculus.software.handtracking",
      "com.oculus.permission.HAND_TRACKING",
    };

    static void Strip(string file) {
      string text = File.ReadAllText(file);
      int before = text.Length;
      // whole elements that mention a VR-only name (they're one tag each)
      foreach (string key in removeLinesWith)
        text = Regex.Replace(text, @"[ \t]*<[^<>]*" + Regex.Escape(key) + @"[^<>]*/>[ \t]*\r?\n?", "");
      text = text.Replace("android:excludeFromRecents=\"true\"", "android:excludeFromRecents=\"false\"");
      text = Regex.Replace(text, "android:screenOrientation=\"[^\"]*\"", "android:screenOrientation=\"fullUser\""); // turns with the phone, unless rotation is locked
      File.WriteAllText(file, text);
      Debug.Log("[PhoneBuild] " + Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(file)))) +
                " manifest: VR entries removed (" + (before - text.Length) + " characters)");
    }
  }

  // ---- hand tracking (2026-12-09, Scripts/Desktop/PhoneHands.cs) ----
  // MediaPipe's hand landmarker: the Gradle dependency, the Java bridge and the model are
  // added to the generated project of a phone build only, from PhoneExtras/ (outside
  // Assets, so no other build sees them). Gradle downloads MediaPipe from Google's Maven
  // repository the first time.

  public const string MediaPipe = "com.google.mediapipe:tasks-vision:0.10.14";

  public class PhoneHandsGradle : IPostGenerateGradleAndroidProject {
    public int callbackOrder { get { return 10001; } }
    public void OnPostGenerateGradleAndroidProject(string path) {
      if (!active) {
        // Unity reuses the Gradle project between builds: take out what a phone build left
        // (2026-12-09: the Quest build failed compiling a leftover PhoneHands.java)
        foreach (string f in new[] {
          Path.Combine(path, "src", "main", "java", "com", "hardlightlabs", "soundstage", "PhoneHands.java"),
          Path.Combine(path, "src", "main", "assets", "hand_landmarker.task") }) {
          if (File.Exists(f)) { File.Delete(f); Debug.Log("[PhoneBuild] removed phone-only " + Path.GetFileName(f) + " from the Gradle project"); }
        }
        return;
      }
      string extras = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "PhoneExtras"));
      string gradle = Path.Combine(path, "build.gradle");
      if (File.Exists(gradle)) {
        string text = File.ReadAllText(gradle);
        if (!text.Contains(MediaPipe)) {
          text += "\n// phone hand tracking (PhoneBuild.PhoneHandsGradle)\ndependencies {\n    implementation '" + MediaPipe + "'\n}\n";
          File.WriteAllText(gradle, text);
        }
      } else Debug.LogError("[PhoneBuild] no " + gradle + ": hand tracking left out");
      string java = Path.Combine(extras, "android", "PhoneHands.java");
      string javaDir = Path.Combine(path, "src", "main", "java", "com", "hardlightlabs", "soundstage");
      Directory.CreateDirectory(javaDir);
      File.Copy(java, Path.Combine(javaDir, "PhoneHands.java"), true);
      string model = Path.Combine(extras, "hand_landmarker.task");
      if (File.Exists(model)) {
        string assets = Path.Combine(path, "src", "main", "assets");
        Directory.CreateDirectory(assets);
        File.Copy(model, Path.Combine(assets, "hand_landmarker.task"), true);
        Debug.Log("[PhoneBuild] hand tracking added (MediaPipe " + MediaPipe.Substring(MediaPipe.LastIndexOf(':') + 1) + ", model " + new FileInfo(model).Length / 1024 + " KB)");
      } else {
        Debug.LogError("[PhoneBuild] PhoneExtras/hand_landmarker.task is missing: the phone build works but hand tracking won't start. " +
                       "Download it from https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/latest/hand_landmarker.task");
      }
    }
  }

  // ---- trying it in the Editor ----

  const string EditorPref = "phoneModeInEditor"; // read by Phone.Active (Scripts/Desktop/PhoneMode.cs)

  [MenuItem("SoundStage/Phone Mode in Editor", false, 160)]
  static void ToggleEditor() {
    PlayerPrefs.SetInt(EditorPref, PlayerPrefs.GetInt(EditorPref, 0) == 1 ? 0 : 1);
    PlayerPrefs.Save();
    Debug.Log("[PhoneBuild] Phone Mode in Editor " + (PlayerPrefs.GetInt(EditorPref) == 1 ? "on" : "off") + " (from the next Play)");
  }

  [MenuItem("SoundStage/Phone Mode in Editor", true)]
  static bool ToggleEditorCheck() {
    Menu.SetChecked("SoundStage/Phone Mode in Editor", PlayerPrefs.GetInt(EditorPref, 0) == 1);
    return true;
  }
}
