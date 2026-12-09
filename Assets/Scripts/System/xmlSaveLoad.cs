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

// xmlSaveLoad: a saved patch - the scene settings (BPM, glow, environment...), every
// device's InstrumentData (InstrumentList) and every cable (PlugList) - and its XML file
// format (XmlSerializer; the device data classes are listed with [XmlInclude] in
// SaveLoadInterface.cs). ToBytes / FromBytes give the gzipped form multiplayer sends.
// Old saves are brought up to date by xmlUpdate.cs.

using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Serialization;
using System.IO;
using System.Text;

[XmlRoot("SynthSet")]
public class xmlSaveLoad {
  // (2026-11-28) one serializer, made once and shared: building one walks every device's
  // data class, which took a good part of a second on the Quest - on every save, every
  // patch sent and every rejoin. Warmed up off the main thread at start.
  static XmlSerializer cached;
  static readonly object cacheGate = new object();
  public static XmlSerializer Serializer {
    get { lock (cacheGate) { if (cached == null) cached = new XmlSerializer(typeof(xmlSaveLoad)); return cached; } }
  }
  // An XmlSerializer for a type takes about a second to build the first time (it generates
  // code for it). Built in the background at start-up, so the first save, load or
  // multiplayer join doesn't freeze the picture.
  [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
  static void WarmUp() {
    System.Threading.ThreadPool.QueueUserWorkItem(_ => {
      try {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        XmlSerializer s = Serializer;
        Debug.Log("[xmlSaveLoad] patch serializer ready (" + sw.ElapsedMilliseconds + " ms, off the main thread)");
      } catch (System.Exception e) { Debug.LogWarning("[xmlSaveLoad] serializer warm-up: " + e.Message); }
    });
  }

  [XmlArray("Instruments"), XmlArrayItem("Instruments")]
  public List<InstrumentData> InstrumentList = new List<InstrumentData>();

  [XmlArray("Plugs"), XmlArrayItem("Plugs")]
  public List<PlugData> PlugList = new List<PlugData>();

  [XmlArray("Systems"), XmlArrayItem("Systems")]
  public List<SystemData> SystemList = new List<SystemData>();

  public static xmlSaveLoad LoadFromFile(string path) {
    XmlSerializer serializer = Serializer;
    using (var stream = new FileStream(path, FileMode.Open)) {
      return serializer.Deserialize(stream) as xmlSaveLoad;
    }
  }

  // Multiplayer: the patch as gzipped XML bytes and back.
  // (network only: every sample path gets its hash, SampleIndex.AddHashes)
  public byte[] ToBytes() {
    XmlSerializer serializer = Serializer;
    string xml;
    using (var sw = new Utf8StringWriter()) { serializer.Serialize(sw, this); xml = sw.ToString(); }
    xml = SampleIndex.AddHashes(xml);
    using (var ms = new MemoryStream()) {
      using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest, true))
      using (var w = new StreamWriter(gz, new UTF8Encoding(false))) w.Write(xml);
      return ms.ToArray();
    }
  }

  public class Utf8StringWriter : StringWriter { public override Encoding Encoding { get { return new UTF8Encoding(false); } } }

  public static xmlSaveLoad FromBytes(byte[] data) {
    XmlSerializer serializer = Serializer;
    using (var ms = new MemoryStream(data))
    using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Decompress))
      return serializer.Deserialize(gz) as xmlSaveLoad;
  }

  public void SaveToFile(string path) {
    XmlSerializer serializer = Serializer;
    using (StreamWriter stream = new StreamWriter(path, false, Encoding.GetEncoding("UTF-8"))) {
      serializer.Serialize(stream, this);
    }
  }

}