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

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Runtime.InteropServices;

public class splitterSignalGenerator : signalGenerator {
  public signalGenerator incoming;
  public List<splitterNodeSignalGenerator> nodes;

  bool flow = true;

  double lastIncomingDspTime = -1;
  float[] curBuffer;

  const int MAX_COUNT = 16;
  float[][] mergeBuffers;

  [DllImport("SoundStageNative")]
  public static extern void CopyArray(float[] a, float[] b, int length);
  [DllImport("SoundStageNative")]
  public static extern void SetArrayToSingleValue(float[] a, int length, float val);
  [DllImport("SoundStageNative")]
  public static extern void AddArrays(float[] a, float[] b, int length);

  public override void Awake() {
    base.Awake();
    curBuffer = new float[MAX_BUFFER_LENGTH];
    mergeBuffers = new float[MAX_COUNT][];
    for (int i = 0; i < MAX_COUNT; ++i) {
      mergeBuffers[i] = new float[MAX_BUFFER_LENGTH];
    }
  }

  public void setFlow(bool on) {
    flow = on;
  }

  public override void processBuffer(float[] buffer, double dspTime, int channels) {
    signalGenerator inc = incoming; // (read once: a cable pulled on the main thread can clear or swap these mid-buffer, 2026-12-12)
    if (flow) {

      if (lastIncomingDspTime != dspTime) {
        lastIncomingDspTime = dspTime;
        if (buffer.Length != curBuffer.Length)
          System.Array.Resize(ref curBuffer, buffer.Length);

        if (inc == null) SetArrayToSingleValue(buffer, buffer.Length, 0.0f);
        else inc.Pull(buffer, dspTime, channels);

        SetArrayToSingleValue(curBuffer, buffer.Length, 0.0f);
        CopyArray(buffer, curBuffer, buffer.Length);
      } else CopyArray(curBuffer, buffer, buffer.Length);

    } else {
      if (inc == null) SetArrayToSingleValue(buffer, buffer.Length, 0.0f);
      else inc.Pull(buffer, dspTime, channels);

      int count = nodes.Count;

      for (int i = 0; i < count; i++) {
        if (buffer.Length != mergeBuffers[i].Length)
          System.Array.Resize(ref mergeBuffers[i], buffer.Length);

        SetArrayToSingleValue(mergeBuffers[i], buffer.Length, 0.0f);

        // (2026-12-12) the list changes on the main thread (outputs added or removed as the
        // splitter is stretched) while this runs on the audio thread: fetch each entry once, safely
        splitterNodeSignalGenerator node;
        try { node = nodes[i]; } catch (System.ArgumentOutOfRangeException) { continue; }
        if (node != null) node.Pull(mergeBuffers[i], dspTime, channels);
      }

      for (int i = 0; i < count; i++) AddArrays(buffer, mergeBuffers[i], buffer.Length);

    }
  }
}