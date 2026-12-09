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

// The sample library: builds the dictionary of categories and samples (built-ins, Custom,
// Recordings, Sessions), turns saved paths (APP/..., hashes) into files on this machine
// (parseFilename, via SampleIndex), and adds new recordings and imports.

using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ICSharpCode.SharpZipLib.Tar;
using ICSharpCode.SharpZipLib.GZip;

public class sampleManager : MonoBehaviour {
  public static sampleManager instance;

  public Dictionary<string, Dictionary<string, string>> sampleDictionary;

  List<string> customSamples = new List<string>();

  public void ClearCustomSamples() {
    for (int i = 0; i < customSamples.Count; i++) {
      samplerLoad[] samplers = FindObjectsOfType<samplerLoad>();
      for (int i2 = 0; i2 < samplers.Length; i2++) {
        if (samplers[i2].CurTapeLabel == customSamples[i]) {
          samplers[i2].ForceEject();
        }
      }

      sampleDictionary["Custom"].Remove(customSamples[i]);
    }

    PlayerPrefs.DeleteAll();
    customSamples.Clear();

    libraryDeviceInterface[] libs = FindObjectsOfType<libraryDeviceInterface>();
    for (int i2 = 0; i2 < libs.Length; i2++) {
      if (libs[i2].curPrimary == "Custom") libs[i2].updateSecondaryPanels("Custom");

    }
  }

  // A sample string ("APP\\Drums\\kick.wav", maybe with "|sha=<hash>" after it, see
  // SampleIndex) -> the local file to load. With a hash, a local file holding that content
  // wins over the path (renamed or moved samples, a sample saved under another name on
  // another machine).
  public string parseFilename(string f) {
    if (string.IsNullOrEmpty(f)) return "";
    SampleIndex.Split(f, out string path, out string hash);
    return SampleIndex.Resolve(ParsePath(path), hash);
  }

  // The path part only: "APP" / "DOC" prefixes -> this machine's folders.
  public string ParsePath(string f) {

    if (string.IsNullOrEmpty(f)) return "";
    // A sample's name is saved with this machine's folder separator ("APP\\Drums\\kick.wav"
    // on Windows). Patches and tapes from the PC reach the Quest (multiplayer, shared
    // patches), where '\\' is an ordinary character: use '/' there. (2026-11)
    if (Path.DirectorySeparatorChar == '/') f = f.Replace('\\', '/');

        if (f.Length < 3) return f;
        if (f.Substring(0, 3) == "APP") {
      f = f.Remove(0, 3);
      f = f.Insert(0, Directory.GetParent(Application.persistentDataPath).FullName + Path.DirectorySeparatorChar + "samples");
    } else if (f.Substring(0, 3) == "DOC") {
      f = f.Remove(0, 3);
      f = f.Insert(0, masterControl.instance.SaveDir + Path.DirectorySeparatorChar + "Samples");
    }

    return f;
  }

  public void AddSample(string newsample) {
    if (sampleDictionary["Custom"].ContainsKey(Path.GetFileNameWithoutExtension(newsample))) return;

    if (!File.Exists(newsample)) {
      return;
    }

    customSamples.Add(Path.GetFileNameWithoutExtension(newsample));

    sampleDictionary["Custom"][Path.GetFileNameWithoutExtension(newsample)] = newsample;

    libraryDeviceInterface[] libs = FindObjectsOfType<libraryDeviceInterface>();
    for (int i2 = 0; i2 < libs.Length; i2++) {
      if (libs[i2].curPrimary == "Custom") libs[i2].updateSecondaryPanels("Custom");
    }

    if (!inStartup) {
      customSampleCount++;
      PlayerPrefs.SetInt("sampCount", customSampleCount);
      PlayerPrefs.SetString("samp" + customSampleCount, newsample);
    }
  }

  public void AddRecording(string newsample) {
    if (sampleDictionary["Recordings"].ContainsKey(Path.GetFileNameWithoutExtension(newsample))) {
      return;
    }

    sampleDictionary["Recordings"][Path.GetFileNameWithoutExtension(newsample)] = newsample;

    libraryDeviceInterface[] libs = FindObjectsOfType<libraryDeviceInterface>();
    for (int i2 = 0; i2 < libs.Length; i2++) {
      if (libs[i2].curPrimary == "Recordings") libs[i2].updateSecondaryPanels("Recordings");
    }
  }

  int customSampleCount = 0;
  bool inStartup = false;
  void AddCustomSamples() {
    inStartup = true;

    if (!PlayerPrefs.HasKey("sampCount")) PlayerPrefs.SetInt("sampCount", 0);

    customSampleCount = PlayerPrefs.GetInt("sampCount");
    for (int i = 0; i < customSampleCount; i++) {

      AddSample(PlayerPrefs.GetString("samp" + (i + 1)));
    }
    inStartup = false;
  }

  void loadSampleDictionary(string dir, string pathtype) {
    if (Directory.Exists(dir)) {
      string[] subdirs = Directory.GetDirectories(dir);
      for (int i = 0; i < subdirs.Length; i++) {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                string s = subdirs[i].Replace(dir + "\\", "");
#elif UNITY_ANDROID
                string s = subdirs[i].Replace(dir + "/", "");
#endif
                sampleDictionary[s] = new Dictionary<string, string>();

        for (int i2 = 0; i2 < 3; i2++) {
          string[] subdirFiles = Directory.GetFiles(subdirs[i], fileEndings[i2]);
          foreach (string d in subdirFiles) {
            sampleDictionary[s][Path.GetFileNameWithoutExtension(d)] = pathtype + Path.DirectorySeparatorChar + s + Path.DirectorySeparatorChar + Path.GetFileName(d);
          }
        }
      }

    } else {
      Debug.Log("NO SAMPLES FOLDER FOUND");
    }
  }

    string[] fileEndings = new string[] { "*.wav", "*.ogg", "*.mp3" };

  // a first unpack of the built-in samples is under way (BuiltinSamples leaves the library alone)
  public static bool FirstUnpack { get; private set; }

  public void Init() {
    instance = this;

    // The app's own library: unpacked from Samples.tgz the first time (the Quest, and the
    // Windows build since 2026-11-18 - a PC that never had SoundStage had no samples).
    // Later builds add only new built-ins, in the background (BuiltinSamples).
    // (2026-11-26) The first unpack runs in the background too: it took ~20 s on the
    // main thread, with no frames - the "Made with Unity" screen froze in the headset.
    // sampleDictionary stays null until it's done (SampleIndex and the start example wait).
    string lib = BuiltinSamples.LibraryDir;
    if (lib != null && !Directory.Exists(lib)) {
      Directory.CreateDirectory(lib);
      FirstUnpack = true;
      StartCoroutine(UnpackThenLoad(lib));
      return;
    }
    LoadDictionary();
  }

  IEnumerator UnpackThenLoad(string lib) {
    float t0 = Time.realtimeSinceStartup;
    yield return null; // let the first frame out
    NetNotice.Show("UNPACKING SAMPLES", "first start only", 0, 120f);
    byte[] tgz = null;
    yield return BuiltinSamples.ReadArchive(b => tgz = b);
    if (tgz != null) {
      string stamp = BuiltinSamples.BuildStamp;
      Task work = Task.Run(() => BuiltinSamples.UpdateLibrary(lib, true, tgz, stamp));
      while (!work.IsCompleted) yield return null;
      if (work.Exception != null) Debug.LogWarning("[sampleManager] unpacking the samples failed: " + work.Exception.GetBaseException().Message);
    }
    tgz = null;
    NetNotice.Hide();
    Debug.Log("[sampleManager] first unpack of the built-in samples took " + (Time.realtimeSinceStartup - t0).ToString("F1") + " s (in the background)");
    FirstUnpack = false;
    LoadDictionary();
  }

  void LoadDictionary() {
    var dict = new Dictionary<string, Dictionary<string, string>>();
    sampleDictionary = dict;

    string dir = Directory.GetParent(Application.persistentDataPath).FullName + Path.DirectorySeparatorChar + "Samples";
    loadSampleDictionary(dir, "APP");


    dir = masterControl.instance.SaveDir + Path.DirectorySeparatorChar + "Samples";
    Directory.CreateDirectory(dir + Path.DirectorySeparatorChar + "Custom");
    Directory.CreateDirectory(dir + Path.DirectorySeparatorChar + "Recordings");
    Directory.CreateDirectory(dir + Path.DirectorySeparatorChar + SessionSamples.Category); // samples from multiplayer sessions
    loadSampleDictionary(dir, "DOC");
    AddCustomSamples();
    SessionSamples.Sync(); // samples received from other players, still in the cache

  }
}
