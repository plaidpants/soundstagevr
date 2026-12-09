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
using System.Collections.Generic;

public class microphoneDeviceInterface : deviceInterface {

  MicrophoneSignalGenerator signal;
  omniJack output;
  omniPlug outputplug;
  dial ampDial;

  float amp = .25f;
  button enableButton;
  microphoneGrip grip;

  // (2026-11-30) the switch's light says who has the microphone, once it's on:
  //   red     - live here: you're holding it (or you're not in a session, where it's
  //             always live)
  //   amber   - another player is holding it: live for them, not here
  //   grey    - in a session and nobody's holding it: pick it up to be heard
  static readonly Color LiveHereColor = Color.HSVToRGB(0f, .5f, .25f); // the switch's own colour
  static readonly Color OtherHolderColor = Color.HSVToRGB(.1f, .6f, .25f);
  static readonly Color NobodyColor = Color.HSVToRGB(0f, 0f, .2f);

  public override void Awake() {
    base.Awake();
    signal = GetComponent<MicrophoneSignalGenerator>();
    output = GetComponentInChildren<omniJack>();
    ampDial = GetComponentInChildren<dial>();
    enableButton = GetComponentInChildren<button>(true);
    grip = GetComponentInChildren<microphoneGrip>(true);
    // (2026-11-22) a new microphone no longer deletes the one already in the scene: they
    // share the headset's microphone (MicrophoneSignalGenerator / MicCapture), and in
    // multiplayer each player can hold their own
  }

  void Update() {
    if (output.near != outputplug) {
      outputplug = output.near;
      if (outputplug == null) {
        signal.freqBuffers.Clear();
        System.GC.Collect(); // (original) free the mic's buffers at once; a short hitch, only when its cable is pulled
      }
    }

    if (amp != ampDial.percent) {
      amp = ampDial.percent;
      signal.amp = amp * 4;
    }

    if (enableButton != null)
      enableButton.SetGlowColor(signal.LiveHere ? LiveHereColor
                              : grip != null && grip.NetHeld ? OtherHolderColor : NobodyColor);
  }

  public override void hit(bool on, int ID = -1) {
    signal.active = on; // (the input is chosen in the settings menu: MIC, MicCapture)
  }

  public override InstrumentData GetData() {
    MicrophoneData data = new MicrophoneData();
    data.deviceType = menuItem.deviceType.Microphone;
    GetTransformData(data);
    data.jackOutID = output.transform.GetInstanceID();
    data.amp = amp;
    return data;
  }

  public override void Load(InstrumentData d) {
    MicrophoneData data = d as MicrophoneData;
    base.Load(data);
    output.ID = data.jackOutID;
    ampDial.setPercent(data.amp);
  }
}

public class MicrophoneData : InstrumentData {
  public int jackOutID;
  public float amp;
}