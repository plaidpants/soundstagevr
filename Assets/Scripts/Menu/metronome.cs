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

// The metronome: BPM dial, play / stop / reset of masterControl's clock, and the output
// load LED beside the BPM (masterLimiter). Tempo changes are shared in multiplayer
// (NetClock).

using UnityEngine;
using System.Collections;

public class metronome : componentInterface {
  public dial bpmDial, volumeDial;

  float bpm = 120f;
  float bpmpercent = .1f;

  float volumepercent = 0;

  public Transform rod;
  public TextMesh txt;

  // ---- output load LED (2026-12) ----
  // A small red light beside the BPM number: dim when the sound output has room, brighter
  // as the audio thread fills up or the master limiter turns the mix down, full and
  // flickering when it has to clip. See masterLimiter.ReadUi.
  // where James placed it (2026-12-08), in the BPM text's parent's space
  public Vector3 ledLocalPosition = new Vector3(-.0259f, .0485f, .0111f);
  public Vector3 ledLocalEuler = new Vector3(0, -180f, 0);
  public float ledLocalScale = .0125f;
  Renderer led;
  MaterialPropertyBlock ledBlock;
  float ledLevel, ledHoldUntil;

  // Placing it: add a Sphere named "loadLED" anywhere under the metronome in the prefab
  // and move / scale it there; it's used as it is (its collider is removed so it can't
  // block grabbing, its material replaced). Without one, a sphere is made at
  // ledLocalPosition beside the BPM text.
  void MakeLed() {
    Transform placed = FindChild(transform, "loadLED");
    GameObject g;
    if (placed != null && placed.GetComponent<Renderer>() != null) {
      g = placed.gameObject;
      foreach (Collider c in g.GetComponents<Collider>()) Destroy(c);
    } else {
      g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
      g.name = "loadLED";
      Destroy(g.GetComponent<Collider>());
      g.transform.SetParent(txt.transform.parent, false);
      g.transform.localPosition = ledLocalPosition;
      g.transform.localEulerAngles = ledLocalEuler;
      g.transform.localScale = Vector3.one * ledLocalScale;
    }
    led = g.GetComponent<Renderer>();
    led.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
    led.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    led.receiveShadows = false;
    ledBlock = new MaterialPropertyBlock();
  }

  static Transform FindChild(Transform t, string n) {
    foreach (Transform c in t) {
      if (c.name == n) return c;
      Transform f = FindChild(c, n);
      if (f != null) return f;
    }
    return null;
  }

  void UpdateLed() {
    if (led == null) { if (txt == null) return; MakeLed(); }
    float target = masterLimiter.ReadUi();
    // quick to light up, held for 0.6 s, then a slow fade, so even a short peak is seen
    if (target >= ledLevel) { ledLevel = target; if (target > .3f) ledHoldUntil = Time.unscaledTime + .6f; }
    else if (Time.unscaledTime > ledHoldUntil) ledLevel = Mathf.MoveTowards(ledLevel, target, Time.unscaledDeltaTime * .8f);
    // nearly black when idle, full red when working hard, so it reads with the glow off too
    float v = ledLevel;
    if (ledLevel > .95f) v *= Random.Range(.75f, 1f); // clipping: flicker
    ledBlock.SetColor("_Color", new Color(.035f + .965f * v, .004f + .136f * v, .004f + .096f * v, 1f));
    led.SetPropertyBlock(ledBlock);
  }

  void Awake() {
    bpmDial = GetComponentInChildren<dial>();
  }

  public void Reset() {
    float targ = 120;
    bpmpercent = (targ - 40) / 160;
    bpmDial.setPercent(bpmpercent);
    UpdateBPM();
  }

  public void SetBPM(float targ) {
    bpmpercent = (targ - 40) / 160;
    bpmDial.setPercent(bpmpercent);
    UpdateBPM();
  }

  public override void hit(bool on, int ID = -1) {
    NetClock.LocalMetronome(ID, on); // multiplayer: start / stop / reset for everyone
    if (ID == 0) masterControl.instance.toggleBeatUpdate(on);
    if (ID == 1 && on) masterControl.instance.resetClock();
  }

  void OnEnable() {
    bpm = masterControl.instance.bpm;
    bpmpercent = (bpm - 40) / 160;

    bpmDial.setPercent(bpmpercent);
    txt.text = bpm.ToString();
  }

  bool rodDir = false;
  void Update() {
    UpdateLed();
    float cyc = Mathf.Repeat(masterControl.instance.curCycle * 4, 1);

    if (cyc < 0.5f) {
      rod.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(-80, 80, cyc * 2));
      if (!rodDir) {
        rodDir = true;
      }
    } else {
      rod.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(80, -80, (cyc - .5f) * 2));
      if (rodDir) {
        rodDir = false;
      }
    }

    if (volumepercent != volumeDial.percent) {
      volumepercent = volumeDial.percent;
      masterControl.instance.metronomeClick.volume = Mathf.Clamp01(volumepercent - .1f);
    }

    if (bpmpercent != bpmDial.percent) UpdateBPM();
  }

  void UpdateBPM() {
    bpmpercent = bpmDial.percent;
    bpm = bpmpercent * 160 + 40;
    masterControl.instance.setBPM(bpm);
    txt.text = bpm.ToString("N0");
  }
}
