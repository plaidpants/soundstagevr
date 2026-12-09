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

// omniJack: a socket on a device. An outgoing jack carries its own device's signal
// generator (homesignal); an incoming jack's `signal` becomes the generator carried by the
// cable plugged into it, and its device pulls audio from that (signalGenerator.Pull).
// Grabbing a jack pulls out a new cable (two omniPlugs); grabbing a plugged jack takes
// its plug. Jack colours come from a shared palette (MaterialCache). See
// docs/ARCHITECTURE.md ("Sound").

using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

public class omniJack : manipObject {
  public bool outgoing = true;
  public bool plugged = false;

  public GameObject plugPrefab;
  public GameObject plugRep;
  public int ID = -1;

  public signalGenerator signal, homesignal;
  // Jack colour comes from a 10-hue palette and uses a shared material (MaterialCache,
  // 2026-11); the flash animation uses a property block so it doesn't copy the material.
  Renderer jackRend;
  Material jackBase;
  MaterialPropertyBlock flashBlock;
  static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
  Renderer jackRepRend;

  // 3 reds, 4 greens, 3 blues (the old random ranges were 0-.14, .15-.44, .45-.7).
  public static readonly float[] paletteHues = { .02f, .07f, .12f, .19f, .27f, .35f, .42f, .49f, .58f, .67f };

  public static float QuantizeHue(float h) {
    float best = paletteHues[0], bestD = 2f;
    foreach (float p in paletteHues) {
      float d = Mathf.Abs(Mathf.DeltaAngle(h * 360f, p * 360f));
      if (d < bestD) { bestD = d; best = p; }
    }
    return best;
  }

  void SetJackEmission(Color c) {
    if (jackRend == null) return;
    if (flashBlock != null) jackRend.SetPropertyBlock(null);
    jackRend.sharedMaterial = MaterialCache.Get(jackBase, EmissionColorId, c);
  }

  public omniPlug far, near;

  public soundUtils.Hue jackHue = soundUtils.Hue.Red;

  Color jackColor = Color.white;
  float jackTargetHue = 0.5f;

  public override void Awake() {
    base.Awake();
    gameObject.layer = 12; //jacks
    jackRend = GetComponent<Renderer>();
    jackBase = jackRend.sharedMaterial;
    jackRepRend = plugRep.GetComponent<Renderer>();
    jackTargetHue = findHue();
    jackColor = Color.HSVToRGB(jackTargetHue, 0.8f, 0.5f);
    if (homesignal == null) homesignal = transform.parent.GetComponent<signalGenerator>();
    SetJackEmission(jackColor);

    if (masterControl.instance != null) {
      if (!masterControl.instance.jacksEnabled) GetComponent<Collider>().enabled = false;
    }
  }

  public void setColor(Color c) {
    SetJackEmission(c);
  }

  public override void setState(manipState state) {
    if (curState == state) return;
    curState = state;

    if (curState == manipState.grabbed) {
      if (near != null) {
        manipulatorObj.GetComponent<manipulator>().ForceGrab(near);
      } else {

        if (manipulatorObjScript != null) manipulatorObjScript.hapticPulse(750);

        GameObject j = Instantiate(plugPrefab, manipulatorObj.position, manipulatorObj.rotation) as GameObject;
        near = j.GetComponent<omniPlug>();
        near.transform.parent = transform;
        near.transform.localPosition = new Vector3(0, -.0175f, 0);
        near.transform.localRotation = Quaternion.Euler(-90, 0, 0);
        near.transform.localScale = Vector3.one;
        near.connected = this;
        near.signal = homesignal;

        j = Instantiate(plugPrefab, manipulatorObj.position, manipulatorObj.rotation) as GameObject;
        far = j.GetComponent<omniPlug>();
        far.Setup(jackTargetHue, outgoing, near);
        near.Setup(jackTargetHue, !outgoing, far);
        manipulatorObj.GetComponent<manipulator>().ForceGrab(far);

        plugRep.SetActive(false);
      }
    }

    if (curState == manipState.none) {
      if (near == null) dimCoroutine = StartCoroutine(dimRoutine());
      else near.mouseoverEvent(false);
    } else if (curState == manipState.selected) {
      if (dimCoroutine != null) StopCoroutine(dimCoroutine);
      jackColor = Color.HSVToRGB(findHue(), 0.8f, 0.2f);
      jackRepRend.material.SetFloat("_EmissionGain", .3f);
      jackRepRend.material.SetColor("_TintColor", jackColor);

      if (near == null) plugRep.SetActive(true);
      else near.mouseoverEvent(true);
    }
  }

  void Update() {
    if (outgoing) return;
    if (near == null) {
      signal = null;
      return;
    }

    if (near.otherPlug.connected == null) signal = null;
    else if (signal != near.otherPlug.signal) signal = near.otherPlug.signal;
  }

  public void endConnection() {
    near = null;
    far = null;
  }


  public void beginConnection(omniPlug plug) {
    near = plug;
    far = plug.otherPlug;

    if (!outgoing && near.otherPlug.signal != null) {
      signal = near.otherPlug.signal;
    }
  }

  float findHue() {
    if (jackHue == soundUtils.Hue.Red) return paletteHues[Random.Range(0, 3)];
    else if (jackHue == soundUtils.Hue.Green) return paletteHues[Random.Range(3, 7)];
    else return paletteHues[Random.Range(7, 10)];
  }


  Coroutine dimCoroutine;
  IEnumerator dimRoutine() {
    float t = 0;
    while (t < 1) {
      t = Mathf.Clamp01(t + Time.deltaTime * 2);
      jackRepRend.material.SetFloat("_EmissionGain", Mathf.Lerp(.3f, 0, t));
      jackRepRend.material.SetColor("_TintColor", Color.Lerp(jackColor, Color.black, t));
      yield return null;
    }
    plugRep.SetActive(false);
  }


  Coroutine flashCoroutine;
  public void flash(Color c) {
    if (flashCoroutine != null)
      StopCoroutine(flashCoroutine);
    SetJackEmission(jackColor);
    if (c != Color.black) {
      targColor = c;
      flashCoroutine = StartCoroutine(flashRoutine());
    }
  }

  Color targColor = new Color(.5f, .5f, 1f);
  IEnumerator flashRoutine() {
    float t = 0;
    while (true) {
      t += Time.deltaTime * 6;
      if (flashBlock == null) flashBlock = new MaterialPropertyBlock();
      flashBlock.SetColor(EmissionColorId, Color.Lerp(Color.black, targColor, Mathf.Abs(Mathf.Sin(t))));
      jackRend.SetPropertyBlock(flashBlock);
      yield return null;
    }
  }
}
