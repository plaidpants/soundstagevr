using UnityEngine;

// Audio output latency on Android (2026-11-26). The project's DSP buffer is 512 samples
// ("Good latency"), which on the Quest queues about 43 ms of audio (512 x 4 at 48 kHz).
// The Quest's audio thread is only ~6-7% busy, so on Android it runs at 256 ("Best
// latency"): about 21 ms, and every instrument - and the microphone - answers sooner.
// The PC keeps the project setting. Set once at startup, before anything plays
// (AudioSettings.Reset restarts the audio system). PlayerPrefs "dspBufferSize" overrides
// it (0 = leave the project setting). Logged as "[Audio]"; masterLimiter's "[masterLimiter]"
// lines show the audio thread's load to compare.
public static class AudioLatency {
  public static int androidBuffer = 256;

  // (2026-11-30) How long after the audio engine mixes a sample it comes out of the
  // speaker: Unity's queued buffers plus, on Android, the system's own output path
  // (AudioManager.getOutputLatency, a hidden call: on phones often 100-200 ms more than
  // on a Quest). Multiplayer lines up what everyone hears with it (NetClock): the device
  // with the longer delay used to play behind by the difference. PlayerPrefs
  // "audioOutputLatencyMs" (>= 0) overrides the estimate.
  static double output = -1;
  public static double OutputSeconds {
    get {
      if (output < 0) {
        output = MeasureOutput();
        delayMs = PlayerPrefs.GetInt("audioDelayMs", DefaultDelayMs);
        Debug.Log("[Audio] AUDIO DELAY " + (delayMs > 0 ? "+" : "") + delayMs + " ms" + (PlayerPrefs.HasKey("audioDelayMs") ? " (set in the panel)" : " (this device's default)") + Headset);
      }
      return output + delayMs / 1000.0;
    }
  }

  // AUDIO DELAY in the settings panel (2026-11-30): per device, on top of the measured
  // delay - Android's figure can be off (a Quest's sound goes through Meta's audio system
  // after it). CALIBRATE measures it with the device's own mic (AudioCalibration); - and +
  // nudge it by 5 ms by ear: if this device sounds late against the others, turn it up;
  // early, down. Saved.
  public const int DelayStepMs = 5, DelayMinMs = -200, DelayMaxMs = 400;
  static int delayMs;
  // How much later a Quest's sound comes out than Android says, by model (what CALIBRATE
  // measured): a Quest 3 85 ms to the speaker against Android and Unity's 29, so +55; a
  // Quest 2 0; a Quest 3S also +55 (2026-12-03). (A phone measured 121 against its 130, -10.)
  // The Meta plugin in the project has no Quest 3S entry, so a standalone headset newer
  // than the Quest 3 (a type number above Meta_Quest_3, below the Link ones) gets the
  // Quest 3's figure too. Other models start at 0, as do phones and PCs, until calibrated
  // or set by hand.
  public const int Quest3DelayMs = 55;
  // ", headset Meta_Quest_3" on a Quest (for the log), else ""
  static string Headset {
    get {
#if UNITY_ANDROID && !UNITY_EDITOR
      try {
        var h = OVRPlugin.GetSystemHeadsetType();
        if (h != OVRPlugin.SystemHeadset.None) return ", headset " + h + " (\"" + OVRPlugin.productName + "\")";
      } catch (System.Exception) { }
#endif
      return "";
    }
  }
  static int DefaultDelayMs {
    get {
#if UNITY_ANDROID && !UNITY_EDITOR
      try {
        var h = OVRPlugin.GetSystemHeadsetType();
        if (h == OVRPlugin.SystemHeadset.Meta_Quest_3 || h == OVRPlugin.SystemHeadset.Meta_Quest_3S) return Quest3DelayMs;
        // (2026-12-08) The old Oculus Integration (OVRPlugin 1.89) predated the 3S and called
        // it Oculus_Quest_2, with product name "Meta Quest 3S"; Meta XR Core SDK 201 names it
        // Meta_Quest_3S (product name just "Meta Quest"). Both kept in case of an older plugin.
        string product = OVRPlugin.productName ?? "";
        if (product.IndexOf("Quest 3", System.StringComparison.OrdinalIgnoreCase) >= 0) return Quest3DelayMs;
        int n = (int)h;
        if (n > (int)OVRPlugin.SystemHeadset.Meta_Quest_3 && n < (int)OVRPlugin.SystemHeadset.Rift_DK1) return Quest3DelayMs; // Quest 3S and newer
      } catch (System.Exception) { }
#endif
      return 0;
    }
  }
  public static int DelayMs { get { if (output < 0) _ = OutputSeconds; return delayMs; } }
  // the estimate without AUDIO DELAY (Unity's buffers + Android's figure)
  public static double MeasuredSeconds { get { if (output < 0) _ = OutputSeconds; return output; } }

  public static void Nudge(int ms) { SetDelay(DelayMs + ms, "set by hand"); }

  public static void SetDelay(int ms, string how) {
    if (output < 0) _ = OutputSeconds;
    delayMs = Mathf.Clamp(ms, DelayMinMs, DelayMaxMs);
    PlayerPrefs.SetInt("audioDelayMs", delayMs);
    PlayerPrefs.Save();
    Debug.Log("[Audio] AUDIO DELAY " + (delayMs > 0 ? "+" : "") + delayMs + " ms (" + how + "): lined up as " +
              Mathf.RoundToInt((float)(OutputSeconds * 1000)) + " ms from engine to speaker");
  }

  static double MeasureOutput() {
    AudioSettings.GetDSPBufferSize(out int len, out int num);
    int rate = Mathf.Max(1, AudioSettings.outputSampleRate);
    double unity = (double)len * num / rate;
    int overrideMs = PlayerPrefs.GetInt("audioOutputLatencyMs", -1);
    if (overrideMs >= 0) {
      Debug.Log("[Audio] output latency " + overrideMs + " ms (set by audioOutputLatencyMs)");
      return overrideMs / 1000.0;
    }
    double system = 0;
    string how = "no system figure";
#if UNITY_ANDROID && !UNITY_EDITOR
    try {
      using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
      using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
      using (var am = activity.Call<AndroidJavaObject>("getSystemService", "audio")) {
        int ms = am.Call<int>("getOutputLatency", 3); // STREAM_MUSIC
        if (ms > 0 && ms < 1000) { system = ms / 1000.0; how = "Android says " + ms + " ms"; }
        else how = "Android said " + ms + " ms (not used)";
      }
    } catch (System.Exception e) { how = "Android's figure not available (" + e.GetType().Name + ")"; }
#endif
    double total = unity + system;
    Debug.Log("[Audio] output latency about " + Mathf.RoundToInt((float)(total * 1000)) + " ms: Unity's buffers " +
              Mathf.RoundToInt((float)(unity * 1000)) + " ms (" + len + " x " + num + " at " + rate + " Hz), " + how);
    return total;
  }

  [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
  static void Boot() {
#if UNITY_ANDROID && !UNITY_EDITOR
    int want = PlayerPrefs.GetInt("dspBufferSize", androidBuffer);
    AudioSettings.GetDSPBufferSize(out int len, out int num);
    if (want <= 0 || want == len) {
      Debug.Log("[Audio] DSP buffer " + len + " x " + num + " at " + AudioSettings.outputSampleRate + " Hz (unchanged)");
      return;
    }
    AudioConfiguration c = AudioSettings.GetConfiguration();
    c.dspBufferSize = want;
    bool ok = AudioSettings.Reset(c); // restarts the whole audio system: only at start-up, before anything plays
    AudioSettings.GetDSPBufferSize(out int len2, out int num2);
    Debug.Log("[Audio] DSP buffer " + len + " x " + num + " -> " + len2 + " x " + num2 + " at " + AudioSettings.outputSampleRate +
              " Hz (" + (ok ? "ok" : "Reset failed") + "), about " + Mathf.RoundToInt(len2 * num2 * 1000f / AudioSettings.outputSampleRate) + " ms queued");
#endif
  }
}
