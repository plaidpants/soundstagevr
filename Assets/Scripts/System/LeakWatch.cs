// Finds what stays in memory after it's gone (2026-12-12, for the memory test).
//
// Unity frees a destroyed object's native side, but its C# object (and everything it
// points to: sample arrays, buffers, other devices) stays in memory while anything still
// refers to it - a static list, an event it never left, another object's field. During a
// test harness run, devices, cable plugs and decoded sample arrays that are let go are
// registered here with a weak reference (which doesn't keep them alive), and the
// harness's memory line reports how many are still alive after a full collection, by
// kind. A number that keeps growing names the leak; finding who holds it is the next step.
// Only while the harness runs: otherwise nothing is recorded.

using System;
using System.Collections.Generic;
using System.Text;

public static class LeakWatch {
  class Entry { public WeakReference obj; public string kind; public long bytes; }
  static readonly List<Entry> entries = new List<Entry>();

  public static void Watch(object o, string kind, long bytes = 0) {
    if (o == null || !TestHarness.Running) return;
    lock (entries) entries.Add(new Entry { obj = new WeakReference(o), kind = kind, bytes = bytes });
  }

  // after GC.Collect: what's still alive, by kind ("" when nothing is)
  public static string Report() {
    var count = new Dictionary<string, int>();
    var bytes = new Dictionary<string, long>();
    lock (entries) {
      entries.RemoveAll(e => !e.obj.IsAlive);
      foreach (Entry e in entries) {
        count.TryGetValue(e.kind, out int c); count[e.kind] = c + 1;
        bytes.TryGetValue(e.kind, out long b); bytes[e.kind] = b + e.bytes;
      }
    }
    if (count.Count == 0) return "";
    var keys = new List<string>(count.Keys);
    keys.Sort((a, b) => count[b].CompareTo(count[a]));
    var sb = new StringBuilder(" | still held after destroy:");
    foreach (string k in keys) {
      sb.Append(' ').Append(k).Append(' ').Append(count[k]);
      if (bytes[k] > 0) sb.Append(" (").Append(bytes[k] >> 20).Append(" MB)");
      sb.Append(',');
    }
    sb.Length--;
    return sb.ToString();
  }
}
