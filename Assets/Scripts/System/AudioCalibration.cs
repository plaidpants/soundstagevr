// AUDIO DELAY calibration (2026-11-30): CALIBRATE in the settings panel times how long
// this device's sound takes from the audio engine to its own speaker, with its own
// microphone, and sets AUDIO DELAY from it (AudioLatency; - and + then fine-tune it).
// Multiplayer lines up what every device's speakers play with that delay (NetClock).
//
// How: for about 4 s everything the app plays is replaced by silence and 8 short clicks
// 0.4 s apart. On the audio thread each click's mixing time is noted on the monotonic
// clock; the microphone (AAudio, SoundStageMic.cpp) records with timestamps saying when
// each sample reached it. The first loud sample after each click, minus the click's
// mixing time, is that click's delay; the middle of the 8 is the result. The mic's own
// delay doesn't count: its timestamps are when the sound arrived.
//
// Needs Android's AAudio microphone (Quest, phones): elsewhere it says to set AUDIO DELAY
// by ear. Needs the built-in speaker and mic (no headphones or Bluetooth), the volume up
// and a quiet room. On a Quest the headset stays on: the Quest mutes its microphone the
// moment it's taken off (logcat: "AS.AudioService: Mic mute true", then the recording is
// all zeros), so whoever wears it holds still and keeps quiet for the few seconds.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AudioCalibration : MonoBehaviour {
  public static AudioCalibration instance;
  public static bool Busy { get { return instance != null && instance.busy; } }
  public static event System.Action Changed; // the panel's labels

  const int Clicks = 8;
  const double Gap = .4, Lead = .6;       // seconds between clicks, before the first
  const double ClickSeconds = .004;
  const int MicPreset = 9;                // "unprocessed": no echo cancelling or noise suppression
  const double MaxDelay = .45;            // a click heard later than this isn't counted

  bool busy, cancel;

  // ---- audio thread ---- (volatile: shared with the main thread's coroutine without locks)
  volatile bool muting;
  volatile int armed;                     // 1: place the clicks from the next buffer on
  long sampleCount, firstClick, gapSamples;
  int rate, clickLen;
  float[] click;
  readonly long[] mixedAt = new long[Clicks];  // monotonic ns of each click's first sample
  volatile int clicksMixed;

  public static void Toggle() {
    if (Busy) { instance.cancel = true; return; }
    AudioListener l = FindObjectOfType<AudioListener>();
    if (l == null) { NetNotice.Show("AUDIO DELAY", "No audio listener: can't calibrate here.", 0, 8f); return; }
    if (instance == null || instance.gameObject != l.gameObject) {
      if (instance != null) Destroy(instance);
      instance = l.gameObject.AddComponent<AudioCalibration>(); // last on the listener: after everything else, so it can silence the mix
    }
    instance.StartCoroutine(instance.Run());
  }

  void OnAudioFilterRead(float[] data, int channels) {
    int frames = data.Length / channels;
    if (!muting) { sampleCount += frames; return; }
    long t0 = MicNative.NowNanos();
    if (armed == 1) {
      firstClick = sampleCount + (long)(Lead * rate);
      armed = 2;
    }
    System.Array.Clear(data, 0, data.Length);
    for (int k = 0; k < Clicks; k++) {
      long start = firstClick + k * gapSamples;
      if (start + clickLen <= sampleCount || start >= sampleCount + frames) continue;
      if (start >= sampleCount) { mixedAt[k] = t0 + (start - sampleCount) * 1000000000L / rate; clicksMixed = k + 1; }
      for (int f = 0; f < frames; f++) {
        long i = sampleCount + f - start;
        if (i < 0 || i >= clickLen) continue;
        for (int c = 0; c < channels; c++) data[f * channels + c] = click[i];
      }
    }
    sampleCount += frames;
  }

  void Changes() { Changed?.Invoke(); }

  IEnumerator Run() {
    busy = true; cancel = false;
    Changes();
    try {
      // ---- can it be done here? ----
      if (Application.platform != RuntimePlatform.Android || !MicNative.Available) {
        Fail("Calibrating needs the headset's or phone's own microphone (Android). Here, set AUDIO DELAY by ear with - and +: turn it up if this device sounds late against the others.", "not Android");
        yield break;
      }
      float askedAt = Time.unscaledTime;
      while (!MicCapture.PermissionReady()) {
        if (Time.unscaledTime - askedAt > 20f) { Fail("Allow SoundStage to use the microphone, then press CALIBRATE again.", "no permission"); yield break; }
        yield return null;
      }

      // ---- instructions ----
      bool headset = UnityEngine.XR.XRSettings.isDeviceActive;
      string how =
        "Times how late this device's speakers play, with its own mic.\n" +
        "Built-in speakers only - no headphones or Bluetooth.\n" +
        "Turn the volume up and keep the room quiet.\n" +
        "Your scene goes quiet for 5 s while it clicks.\n";
      if (headset) {
        // (keep it on: the Quest mutes the mic when the headset comes off)
        NetNotice.Show("AUDIO DELAY: CALIBRATE", how + "Keep the headset ON, hold still and don't talk. Starting in {0}.\n(CALIBRATE again cancels.)", 6, 7f);
        yield return Wait(6f);
        if (!OVRPlugin.userPresent && !cancel) { Fail("Keep the headset on while it calibrates: the Quest turns its microphone off when it's taken off.", "headset off"); yield break; }
      } else {
        NetNotice.Show("AUDIO DELAY: CALIBRATE", how + "Set the device down. Starting in {0}. (CALIBRATE again cancels.)", 5, 6f);
        yield return Wait(5f);
      }
      if (cancel) { Fail("Cancelled.", "cancelled"); yield break; }
      NetNotice.Hide();

      // ---- the microphone ----
      bool opened = false;
      if (!MicNative.Running) {
        int r = MicNative.Start(MicPreset, false);
        if (r <= 0) r = MicNative.Start(6, false);
        if (r <= 0) { Fail("The microphone didn't open (" + MicNative.ErrorText(r) + "). Set AUDIO DELAY by ear with - and +.", "mic didn't open: " + r); yield break; }
        opened = true;
      }
      try {
        yield return Measure();
      } finally {
        muting = false;
        if (opened) MicNative.Stop();
      }
    } finally {
      busy = false;
      muting = false;
      Changes();
    }
  }

  IEnumerator Wait(float s) {
    float end = Time.unscaledTime + s;
    while (Time.unscaledTime < end && !cancel) yield return null;
  }

  // ---- recording ----
  float[] rec;
  int recLen;
  long recFrom;
  readonly List<long> stampFrame = new List<long>(), stampNs = new List<long>();
  readonly float[] chunk = new float[8192];

  void Pull() {
    while (recLen < rec.Length) {
      int n = MicNative.Copy(recFrom + recLen, chunk, Mathf.Min(chunk.Length, rec.Length - recLen));
      if (n <= 0) break;
      System.Array.Copy(chunk, 0, rec, recLen, n);
      recLen += n;
    }
    if (MicNative.Timestamp(out long f, out long t) && f > 0) { stampFrame.Add(f); stampNs.Add(t); }
  }

  IEnumerator Measure() {
    // wait for the mic to deliver
    long w0 = MicNative.Written();
    float t0 = Time.unscaledTime;
    while (MicNative.Written() <= w0 + 512) {
      if (Time.unscaledTime - t0 > 2f || cancel) { Fail("The microphone isn't delivering sound. Set AUDIO DELAY by ear with - and +.", "no mic data"); yield break; }
      yield return null;
    }
    int micRate = MicNative.Info()[0];
    rate = AudioSettings.outputSampleRate;
    clickLen = Mathf.Max(16, (int)(ClickSeconds * rate));
    click = new float[clickLen];
    for (int i = 0; i < clickLen; i++) click[i] = .9f * Mathf.Sin(2 * Mathf.PI * 2500f * i / rate); // a sharp 2.5 kHz tick
    gapSamples = (long)(Gap * rate);
    double total = Lead + Gap * (Clicks - 1) + MaxDelay + .3;
    rec = new float[(int)((total + .5) * micRate)];
    recLen = 0; stampFrame.Clear(); stampNs.Clear();
    recFrom = MicNative.Written();
    clicksMixed = 0;
    armed = 1;
    muting = true;
    float end = Time.unscaledTime + (float)total;
    while (Time.unscaledTime < end) {
      if (cancel) { Fail("Cancelled.", "cancelled"); yield break; }
      Pull();
      yield return null;
    }
    Pull();
    muting = false;
    Analyse(micRate);
  }

  // ---- working it out ----
  void Analyse(int micRate) {
    int mixed = clicksMixed;
    if (mixed < Clicks || stampFrame.Count < 3 || recLen < micRate) {
      Fail("Something went wrong while it clicked (" + mixed + " clicks played, " + stampFrame.Count + " mic timestamps). Try again, or set AUDIO DELAY by ear.", "clicks " + mixed + ", stamps " + stampFrame.Count + ", recorded " + recLen);
      return;
    }
    // frame -> time: the timestamps' middle offset
    double nsPerFrame = 1e9 / micRate;
    var offs = new List<double>();
    for (int i = 0; i < stampFrame.Count; i++) offs.Add(stampNs[i] - stampFrame[i] * nsPerFrame);
    offs.Sort();
    double off = offs[offs.Count / 2];
    System.Func<long, double> frameToNs = f => off + f * nsPerFrame;
    System.Func<double, long> nsToFrame = ns => (long)((ns - off) / nsPerFrame);

    // the room's noise: before the first click
    long quietEnd = nsToFrame(mixedAt[0]) - recFrom;
    double noise = 0; int nn = 0;
    for (long i = 0; i < quietEnd && i < recLen; i++) { noise += rec[i] * rec[i]; nn++; }
    noise = nn > 0 ? System.Math.Sqrt(noise / nn) : 0;

    var delays = new List<double>();
    float loudest = 0;
    for (int k = 0; k < Clicks; k++) {
      long from = nsToFrame(mixedAt[k]) - recFrom, to = nsToFrame(mixedAt[k] + MaxDelay * 1e9) - recFrom;
      from = System.Math.Max(0, from); to = System.Math.Min(recLen, to);
      if (to <= from) continue;
      float peak = 0;
      for (long i = from; i < to; i++) peak = Mathf.Max(peak, Mathf.Abs(rec[i]));
      loudest = Mathf.Max(loudest, peak);
      if (peak < 6 * noise || peak < .01f) continue; // not heard over the room
      float thr = (float)System.Math.Max(4 * noise, .3 * peak);
      for (long i = from; i < to; i++) {
        if (Mathf.Abs(rec[i]) < thr) continue;
        double heard = frameToNs(recFrom + i);
        delays.Add((heard - mixedAt[k]) / 1e6); // ms
        break;
      }
    }
    delays.Sort();
    string list = string.Join(", ", delays.ConvertAll(d => d.ToString("F1")));
    Debug.Log("[AudioCalibration] mic " + micRate + " Hz, noise " + noise.ToString("F4") + ", loudest " + loudest.ToString("F3") +
              ", heard " + delays.Count + " of " + Clicks + " clicks, delays (ms): " + list);
    if (loudest == 0 && noise == 0) {
      Fail("The microphone recorded nothing but silence - it's muted (on a Quest: while the headset is off). Keep it on and try again, or set AUDIO DELAY by ear.", "the mic delivered zeros");
      return;
    }
    if (delays.Count < 5) {
      Fail("Couldn't hear the clicks clearly (" + delays.Count + " of " + Clicks + "). Turn the volume up, quiet the room, no headphones - then try again, or set AUDIO DELAY by ear.", "heard " + delays.Count);
      return;
    }
    // the middle ones should agree
    int a = delays.Count / 4, b = delays.Count - 1 - delays.Count / 4;
    double spread = delays[b] - delays[a], median = delays[delays.Count / 2];
    if (spread > 15 || median < 3 || median > 400) {
      Fail("The clicks didn't agree (" + list + " ms). Quiet the room and try again, or set AUDIO DELAY by ear.", "spread " + spread.ToString("F1") + " ms, median " + median.ToString("F1"));
      return;
    }
    double measuredMs = AudioLatency.MeasuredSeconds * 1000;
    int delay = AudioLatency.DelayStepMs * Mathf.RoundToInt((float)((median - measuredMs) / AudioLatency.DelayStepMs));
    AudioLatency.SetDelay(delay, "calibrated: " + median.ToString("F0") + " ms to the speaker, Android and Unity say " + measuredMs.ToString("F0"));
    NetNotice.Show("AUDIO DELAY " + (delay > 0 ? "+" : "") + delay + " MS",
      "Sound leaves this device's speaker " + median.ToString("F0") + " ms after it's played\n(" + delays.Count + " of " + Clicks + " clicks heard, within " + spread.ToString("F0") + " ms).\nFine-tune it by ear with - and + if needed.", 0, 25f);
  }

  void Fail(string text, string why) {
    Debug.Log("[AudioCalibration] not set: " + why);
    NetNotice.Show("AUDIO DELAY: NOT SET", text, 0, 25f);
  }
}
