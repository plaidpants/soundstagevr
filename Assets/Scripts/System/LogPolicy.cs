// How much the app logs (2026-12-11).
//
// Development builds (and the Editor) log everything. Release builds - the ones people
// run - keep every event line (joins, settings changes, errors, warnings) but skip the
// periodic status lines (fps / CPU / GPU every 15 s, the limiter, glow timing, network
// traffic, clock offsets...), and log without stack traces: Unity otherwise builds a
// script stack trace for every Debug.Log, the costliest part of logging on a Quest.
// Errors and exceptions keep their stack traces.
//
// PlayerPrefs "verboseLogs" = 1 (LogPolicy.SetVerbose) turns the periodic lines back on
// in a release build. Periodic log sites check LogPolicy.Periodic.

using UnityEngine;

public static class LogPolicy {
  static int verbose = -1;
  public static bool Periodic {
    get {
      if (Debug.isDebugBuild) return true;
      if (verbose < 0) verbose = PlayerPrefs.GetInt("verboseLogs", 0) == 1 ? 1 : 0;
      return verbose == 1;
    }
  }
  public static void SetVerbose(bool on) { verbose = on ? 1 : 0; PlayerPrefs.SetInt("verboseLogs", verbose); }

  [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
  static void Boot() {
    if (Debug.isDebugBuild) return;
    Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
    Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
  }
}
