// Copyright 2017 Google LLC
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//      http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

// The Quest models the app says it supports (2026-12). The Meta plugin in the project
// (OVRPlugin 1.89) predates the Quest 3S, so the manifest it writes says
// "quest2|questpro|eureka" (eureka = Quest 3) and a Quest 3S runs SoundStage in
// compatibility mode, pretending to be a Quest 3. After the Meta processors have written
// the manifest, this rewrites the entry with Meta's current names:
// quest2|questpro|quest3|quest3s. A phone build (PhoneBuild.active) gets no entry at all;
// the Meta processor otherwise put it back after PhoneBuild stripped it.

using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEngine;

public class QuestSupportedDevices : IPostGenerateGradleAndroidProject {
  // after OVRGradleGeneration (99999) and the Oculus XR plugin's manifest step (10000)
  public int callbackOrder { get { return 200000; } }

  static readonly Regex Entry = new Regex(
    @"[ \t]*<meta-data\s[^>]*android:name=""com\.oculus\.supportedDevices""[^>]*/>[ \t]*\r?\n?", RegexOptions.Singleline);

  public void OnPostGenerateGradleAndroidProject(string path) {
    foreach (string m in new[] {
      Path.Combine(path, "src", "main", "AndroidManifest.xml"),
      Path.Combine(path, "..", "launcher", "src", "main", "AndroidManifest.xml") }) {
      if (!File.Exists(m)) continue;
      string text = File.ReadAllText(m);
      if (!Entry.IsMatch(text)) continue;
      string result;
      if (PhoneBuild.active) result = Entry.Replace(text, "");
      else result = Entry.Replace(text, x => Fix(x.Value));
      if (result == text) continue;
      File.WriteAllText(m, result);
      Debug.Log("[QuestSupportedDevices] " + (PhoneBuild.active ? "removed the Quest device list (phone build)" : "supported devices: " + Value(result)) +
                " in " + Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(m)))));
    }
  }

  static string Fix(string element) {
    Match v = Regex.Match(element, @"android:value=""([^""]*)""");
    if (!v.Success) return element;
    var list = new List<string>();
    foreach (string d in v.Groups[1].Value.Split('|')) {
      string n = d.Trim();
      if (n == "eureka") n = "quest3"; // the Quest 3's code name: Meta's docs use quest3
      if (n.Length > 0 && !list.Contains(n)) list.Add(n);
    }
    if (list.Contains("quest3") && !list.Contains("quest3s")) list.Add("quest3s");
    Group g = v.Groups[1];
    return element.Substring(0, g.Index) + string.Join("|", list) + element.Substring(g.Index + g.Length);
  }

  static string Value(string text) {
    Match e = Entry.Match(text);
    Match v = e.Success ? Regex.Match(e.Value, @"android:value=""([^""]*)""") : Match.Empty;
    return v.Success ? v.Groups[1].Value : "?";
  }
}
