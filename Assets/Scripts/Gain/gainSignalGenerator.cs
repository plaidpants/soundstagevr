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

using UnityEngine;
using System.Collections;
using System.Runtime.InteropServices;

public class gainSignalGenerator : signalGenerator {

  public signalGenerator incoming;
  public bool active = true;
  public float amp = 0f;

  float fader = 0f;
  

  public override void processBuffer(float[] buffer, double dspTime, int channels) {
    signalGenerator inc = incoming; // (read once: a cable pulled on the main thread can clear or swap these mid-buffer, 2026-12-12)

    if (inc != null) inc.Pull(buffer, dspTime, channels);

    bool clipped = false;
    for(int n = 0; n < buffer.Length; n++) 
    {
      fader = Mathf.Clamp01(fader + ( (!active || inc == null) ? -0.005f : 0.005f)); // fade out or in
      float v = buffer[n] * amp;
      if (v > 1f || v < -1f) { clipped = true; v = v > 0 ? 1f : -1f; }
      buffer[n] = v * fader;
    }
    // (2026-12) the gain clips at full scale, so its output never goes past 1: say so, and
    // its output cable flickers red (signalGenerator.MarkHot)
    if (clipped && fader > 0) MarkHot();

  }
}
