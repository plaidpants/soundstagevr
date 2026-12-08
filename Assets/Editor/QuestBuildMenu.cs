// Quest build menu (2026-11-23): SoundStage > Build Quest ...
//
// Development builds with the fast IL2CPP settings (Debug C++, smaller/faster-to-build
// code), and the release build with the project's own settings - without changing
// ProjectSettings: the dev settings are set for the build and put back afterwards, so
// they can't end up in a commit or in a store build.
//
//   Build Quest (dev, fast) + Run    a full development APK, installed and started
//   Patch Quest (dev, fast) + Run    only what changed since the last dev build (the dev
//                                    APK from "Build Quest (dev)" must be on the headset)
//   Build Quest (release)            the store APK, project settings untouched
//
//   Build Phone (dev) + Run          the phone version (Desktop/PhoneMode.cs) on an Android
//   Build Phone (release)            phone over USB: the same project built without VR, with
//                                    SOUNDSTAGE_PHONE defined, as its own app
//                                    (com.HardLightLabsLLC.SoundStagePhone), landscape. The
//                                    Oculus loader, package name and orientation are set for
//                                    the build and put back afterwards (PhoneBuild.cs).
//
// Output: BuildQuest/soundstage-dev.apk and BuildQuest/soundstage.apk;
//         BuildPhone/soundstage-phone-dev.apk and BuildPhone/soundstage-phone.apk.
// The Editor must already be on Android (File > Build Settings): switching platform
// reimports the whole project, so it's never done from here.

using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class QuestBuildMenu {
  const string DevApk = "BuildQuest/soundstage-dev.apk";
  const string ReleaseApk = "BuildQuest/soundstage.apk";

  [MenuItem("SoundStage/Build Quest (dev, fast) + Run", false, 100)]
  static void BuildDev() { Dev(false); }

  [MenuItem("SoundStage/Patch Quest (dev, fast) + Run", false, 101)]
  static void PatchDev() { Dev(true); }

  [MenuItem("SoundStage/Build Quest (release)", false, 120)]
  static void BuildRelease() {
    if (!OnAndroid()) return;
    if (!EditorUtility.DisplayDialog("Build Quest (release)",
          "Build the store APK with the project's settings?\n\n" +
          "Signed with: " + KeyDescription() + "\n" +
          "IL2CPP: " + PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.Android) + ", " +
          PlayerSettings.GetIl2CppCodeGeneration(NamedBuildTarget.Android) + "\n" +
          "Output: " + ReleaseApk, "Build", "Cancel")) return;
    Build(ReleaseApk, BuildOptions.None, "release");
  }

  static void Dev(bool patch) {
    if (!OnAndroid()) return;
    if (patch && !File.Exists(DevApk)) {
      EditorUtility.DisplayDialog("Patch Quest", "There's no dev build yet: use Build Quest (dev, fast) first, " +
        "and have that APK installed on the headset.", "OK");
      return;
    }
    var target = NamedBuildTarget.Android;
    Il2CppCompilerConfiguration oldConfig = PlayerSettings.GetIl2CppCompilerConfiguration(target);
    Il2CppCodeGeneration oldCodeGen = PlayerSettings.GetIl2CppCodeGeneration(target);
    try {
      PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Debug);
      PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize); // "Faster (smaller) builds"
      BuildOptions o = BuildOptions.Development | BuildOptions.AutoRunPlayer;
      if (patch) o |= BuildOptions.PatchPackage;
      Build(DevApk, o, patch ? "dev patch" : "dev");
    } finally {
      // put the project's own settings back, whatever happened
      PlayerSettings.SetIl2CppCompilerConfiguration(target, oldConfig);
      PlayerSettings.SetIl2CppCodeGeneration(target, oldCodeGen);
    }
  }

  static bool Build(string path, BuildOptions options, string kind, string[] defines = null) {
    Directory.CreateDirectory(Path.GetDirectoryName(path));
    bool oldBundle = EditorUserBuildSettings.buildAppBundle;
    EditorUserBuildSettings.buildAppBundle = false; // an APK, for the headset and for Meta
    CheckTextureFormat();
    try {
      var bpo = new BuildPlayerOptions {
        scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
        locationPathName = path,
        target = BuildTarget.Android,
        targetGroup = BuildTargetGroup.Android,
        options = options,
        extraScriptingDefines = defines,
      };
      float start = (float)EditorApplication.timeSinceStartup;
      BuildReport r = BuildPipeline.BuildPlayer(bpo);
      float secs = (float)EditorApplication.timeSinceStartup - start;
      BuildSummary s = r.summary;
      string msg = "[QuestBuild] " + kind + " build " + s.result + " in " + secs.ToString("F0") + " s: " + path +
                   (s.result == BuildResult.Succeeded ? " (" + (s.totalSize / (1024 * 1024)) + " MB)" : "") +
                   ", " + s.totalErrors + " error(s), " + s.totalWarnings + " warning(s); textures " +
                   TextureFormat() + "; signed with " + KeyDescription();
      if (s.result == BuildResult.Succeeded) Debug.Log(msg); else Debug.LogError(msg);
      return s.result == BuildResult.Succeeded;
    } finally {
      EditorUserBuildSettings.buildAppBundle = oldBundle;
    }
  }

  // ---- phone ----

  const string PhoneDevApk = "BuildPhone/soundstage-phone-dev.apk";
  const string PhoneApk = "BuildPhone/soundstage-phone.apk";

  [MenuItem("SoundStage/Build Phone (dev) + Run", false, 140)]
  static void BuildPhoneDev() { BuildPhone(true); }

  [MenuItem("SoundStage/Build Phone (release)", false, 141)]
  static void BuildPhoneRelease() {
    if (!OnAndroid()) return;
    if (!EditorUtility.DisplayDialog("Build Phone (release)",
          "Build the phone APK (no VR, touch controls)?\n\nSigned with: " + KeyDescription() + "\nOutput: " + PhoneApk, "Build", "Cancel")) return;
    BuildPhone(false);
  }

  static void BuildPhone(bool dev) {
    if (!OnAndroid()) return;
    var target = NamedBuildTarget.Android;
    Il2CppCompilerConfiguration oldConfig = PlayerSettings.GetIl2CppCompilerConfiguration(target);
    Il2CppCodeGeneration oldCodeGen = PlayerSettings.GetIl2CppCodeGeneration(target);
    using (new PhoneBuild.Settings()) {
      try {
        BuildOptions o = BuildOptions.None;
        if (dev) {
          PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Debug);
          PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
          o = BuildOptions.Development | BuildOptions.AutoRunPlayer;
        }
        bool ok = Build(dev ? PhoneDevApk : PhoneApk, o, dev ? "phone dev" : "phone release", new[] { "SOUNDSTAGE_PHONE" });
        if (ok && !dev) ZipPhoneRelease();
      } finally {
        PlayerSettings.SetIl2CppCompilerConfiguration(target, oldConfig);
        PlayerSettings.SetIl2CppCodeGeneration(target, oldCodeGen);
      }
    }
  }

  // (2026-11-30) the release goes out as a zip, not a bare .apk: SideQuest offers any .apk
  // attached to a GitHub release to Quest users, and this one has no VR
  static void ZipPhoneRelease() {
    string zip = "BuildPhone/SoundStage-" + PlayerSettings.bundleVersion + "-android-phone.zip";
    try {
      if (File.Exists(zip)) File.Delete(zip);
      using (var fs = new FileStream(zip, FileMode.CreateNew))
      using (var archive = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create)) {
        var apk = archive.CreateEntry("SoundStage-" + PlayerSettings.bundleVersion + "-phone.apk", System.IO.Compression.CompressionLevel.NoCompression);
        using (Stream to = apk.Open()) using (var from = File.OpenRead(PhoneApk)) from.CopyTo(to);
        var readme = archive.CreateEntry("README.txt");
        using (var w = new StreamWriter(readme.Open()))
          w.Write("SoundStage " + PlayerSettings.bundleVersion + " for Android phones\r\n\r\n" +
            "This is the phone version: touch controls, no VR. It is not for the Meta Quest -\r\n" +
            "on a Quest, install SoundStage from the Meta store or the Quest APK.\r\n\r\n" +
            "To install: copy the .apk to the phone and open it (allow installing apps from\r\n" +
            "that source when asked), or with USB debugging on: adb install <the .apk>\r\n\r\n" +
            "It installs as its own app (com.HardLightLabsLLC.SoundStagePhone).\r\n");
      }
      Debug.Log("[QuestBuild] phone release zipped: " + zip + " (" + (new FileInfo(zip).Length / (1024 * 1024)) + " MB)");
      EditorUtility.RevealInFinder(zip);
    } catch (System.Exception e) {
      Debug.LogError("[QuestBuild] couldn't zip the phone release: " + e.Message);
    }
  }

  // (2026-12-08) textures go into every Android build (Quest and phone) as ASTC instead of
  // the ETC2 default: Meta's recommended format, supported by every Quest and any recent
  // phone, sharper on the skybox gradients and about half the size for textures with
  // alpha. It's set in Player Settings > Android > Other Settings > Texture compression
  // formats (ProjectSettings.asset, so it's in git). The old Build Settings > Texture
  // Compression switch is ignored when set from a script in 2022.3, but a value picked
  // there by hand would override Player Settings, so both are checked before a build.
  static readonly string[] formatNames = { "Unknown", "ETC", "ETC2", "ASTC", "PVRTC", "DXTC", "BPTC", "DXTC_RGTC" };

  static string TextureFormat() {
    if (EditorUserBuildSettings.androidBuildSubtarget != MobileTextureSubtarget.Generic)
      return EditorUserBuildSettings.androidBuildSubtarget + " (Build Settings override)";
    try {
      Object[] ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
      if (ps == null || ps.Length == 0) return "unknown";
      SerializedProperty list = new SerializedObject(ps[0]).FindProperty("m_BuildTargetDefaultTextureCompressionFormat");
      if (list == null) return "unknown";
      for (int i = 0; i < list.arraySize; i++) {
        SerializedProperty e = list.GetArrayElementAtIndex(i);
        SerializedProperty t = e.FindPropertyRelative("m_BuildTarget"), f = e.FindPropertyRelative("m_Format");
        if (t != null && f != null && t.stringValue == "Android")
          return f.intValue >= 0 && f.intValue < formatNames.Length ? formatNames[f.intValue] : "format " + f.intValue;
      }
      return "ETC2 (default)";
    } catch (System.Exception ex) {
      return "unknown (" + ex.Message + ")";
    }
  }

  static void CheckTextureFormat() {
    string f = TextureFormat();
    if (f != "ASTC")
      Debug.LogWarning("[QuestBuild] textures will be " + f + ", not ASTC: set Player Settings > Android > Other Settings > " +
                       "Texture compression formats to ASTC (and File > Build Settings > Texture Compression to Use Player Settings)");
  }

  static bool OnAndroid() {
    if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android) return true;
    EditorUtility.DisplayDialog("Build Quest", "The Editor is on " + EditorUserBuildSettings.activeBuildTarget +
      ". Switch to Android in File > Build Settings first (it reimports the project, so this menu won't do it).", "OK");
    return false;
  }

  static string KeyDescription() {
    return PlayerSettings.Android.useCustomKeystore
      ? "keystore " + Path.GetFileName(PlayerSettings.Android.keystoreName) + " (alias " + PlayerSettings.Android.keyaliasName + ")"
      : "the Android debug key (.android/debug.keystore)";
  }
}
