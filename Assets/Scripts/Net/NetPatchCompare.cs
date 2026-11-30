// Is a device here set up the same as at the host? (2026-11-28)
// Compares two devices' saved data member by member - what the XML serializer would
// write - instead of serializing both to XML and comparing the text, which took about
// half a second per sequencer on the Quest and made every rejoin hitch.
// Skipped: where the device stands and its own ID (the root's ID / position / rotation /
// scale), and anything per headset or lined up elsewhere: members named ...ID (jack IDs,
// but a bare "ID" inside, like MIDI In's CC number, counts), ...IDs and ...jacks (lists of
// jack IDs), and pulseOffset (NetClock lines it up). Sample strings compare by content
// (SampleIndex.Normalize). Null and empty lists count as the same.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Xml.Serialization;

public static class NetPatchCompare {
  // null when the same, otherwise where they first differ ("SequencerData.onSwitch: here True, host False")
  public static string FirstDifference(object mine, object theirs) {
    if (mine == null || theirs == null) return mine == theirs ? null : (mine == null ? "no data here" : "no data at the host");
    if (mine.GetType() != theirs.GetType()) return "a " + mine.GetType().Name + " here, a " + theirs.GetType().Name + " at the host";
    return Members(mine, theirs, mine.GetType().Name, true, 0);
  }

  static readonly HashSet<string> rootOnly = new HashSet<string> { "ID", "position", "rotation", "scale" };

  static bool Skip(string name) {
    return (name.Length > 2 && name.EndsWith("ID", StringComparison.Ordinal))
        || name.EndsWith("IDs", StringComparison.Ordinal)
        || name.EndsWith("jacks", StringComparison.Ordinal) || name.EndsWith("Jacks", StringComparison.Ordinal)
        || name == "pulseOffset";
  }

  static string Members(object a, object b, string path, bool root, int depth) {
    if (depth > 16) return null;
    foreach (Member m in MembersOf(a.GetType())) {
      if (root && rootOnly.Contains(m.name)) continue;
      if (Skip(m.name)) continue;
      string d = Values(m.Get(a), m.Get(b), path + "." + m.name, depth + 1);
      if (d != null) return d;
    }
    return null;
  }

  static string Values(object a, object b, string path, int depth) {
    if (a is string || b is string) {
      string x = Text(a as string), y = Text(b as string);
      return x == y ? null : path + ": here " + Show(a) + ", host " + Show(b);
    }
    if (a is IList || b is IList) {
      IList la = a as IList, lb = b as IList;
      int na = la != null ? la.Count : 0, nb = lb != null ? lb.Count : 0;
      if (na != nb) return path + ": " + na + " items here, " + nb + " at the host";
      for (int i = 0; i < na; i++) {
        string d = Values(la[i], lb[i], path + "[" + i + "]", depth + 1);
        if (d != null) return d;
      }
      return null;
    }
    if (a == null || b == null) return a == b ? null : path + ": here " + Show(a) + ", host " + Show(b);
    Type t = a.GetType();
    if (t != b.GetType()) return path + ": a " + t.Name + " here, a " + b.GetType().Name + " at the host";
    if (t.IsPrimitive || t.IsEnum || t == typeof(decimal) || t == typeof(DateTime))
      return a.Equals(b) ? null : path + ": here " + Show(a) + ", host " + Show(b);
    return Members(a, b, path, false, depth);
  }

  // as the XML round trip leaves it: line ends become \n; samples compare by content
  static string Text(string s) {
    if (string.IsNullOrEmpty(s)) return "";
    if (s.IndexOf('\r') >= 0) s = s.Replace("\r\n", "\n").Replace('\r', '\n');
    return SampleIndex.Normalize(s);
  }

  static string Show(object o) {
    if (o == null) return "(none)";
    string s = o is IList l ? "(" + l.Count + " items)" : o.ToString();
    return s.Length > 60 ? s.Substring(0, 60) + "..." : s;
  }

  // ---- what the XML serializer writes: public fields and read/write properties ----
  struct Member {
    public string name; public FieldInfo field; public PropertyInfo prop;
    public object Get(object o) { return field != null ? field.GetValue(o) : prop.GetValue(o, null); }
  }
  static readonly Dictionary<Type, Member[]> cache = new Dictionary<Type, Member[]>();

  static Member[] MembersOf(Type t) {
    if (cache.TryGetValue(t, out Member[] list)) return list;
    var l = new List<Member>();
    foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) {
      if (f.IsInitOnly || f.IsDefined(typeof(XmlIgnoreAttribute), true)) continue;
      l.Add(new Member { name = f.Name, field = f });
    }
    // Unity's own structs (Vector3, Quaternion...): their fields say it all
    // (Quaternion.eulerAngles is a read/write property worked out from them)
    if (t.Namespace != "UnityEngine") {
      foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance)) {
        if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length > 0) continue;
        if (p.IsDefined(typeof(XmlIgnoreAttribute), true)) continue;
        l.Add(new Member { name = p.Name, prop = p });
      }
    }
    list = l.ToArray();
    cache[t] = list;
    return list;
  }
}
