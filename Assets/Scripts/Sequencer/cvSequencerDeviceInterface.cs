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
using System.Linq;

public class cvSequencerDeviceInterface : deviceInterface, INetBeatSync, INetPulseSync {

  // out generators are nested in the jackOutPrefabs! 
  public GameObject jackOutPrefab, cvJackOutPrefab;
  public GameObject touchDialPrefab, samplerPrefab;
  public Transform stretchNode;
  public xHandle stepSelect;
  public bool running = true;

  float swingPercent = 0;
  int beatSpeed = 0;

  public int[] dimensions = new int[] { 1, 1 };
  int[] curDimensions = new int[] { 0, 0 };

  public List<List<Transform>> cubeList;

  public List<Transform> jackList;
  public List<Transform> cvJackList;
  public List<sequencer> seqList; // trigger generators
  public List<cvSequencer> cvSeqList; // cv generators
  public List<clipPlayerSimple> samplerList;  // remove?

  public bool[][] cubeBools;  // keeps internal model seperate from UI prefabs!
  public List<List<dial>> cubeDials;
  
  public bool[] rowMute;  // -> mutes??
  public string[][] tapeList; // why 2-dimensional?

  float cubeConst = .04f;

  int max = 32; // limit for x and y, would have to change this for 64 steps!

  public sliderNotched beatSlider;
  public omniJack controlInput;
  public button playButton;

  dial swingDial;
  signalGenerator externalPulse;
  beatTracker _beatManager;

  PulseClock pulse = new PulseClock(); // started from the control input: the master clock minus an offset (Net/PulseClock.cs)
  double _sampleDuration = 0;
  float[] lastPlaySig = new float[] { 0, 0 };

  public TextMesh[] dimensionDisplays;

  public basicSwitch loopSwitch; // LOOP / ONCE (SequencerLoopSwitch, 2026-11)

  public override void Awake() {
    base.Awake();
    if (loopSwitch == null) loopSwitch = SequencerLoopSwitch.Create(transform);
    cubeList = new List<List<Transform>>();
    jackList = new List<Transform>();
    cvJackList = new List<Transform>();
    seqList = new List<sequencer>();
    cvSeqList = new List<cvSequencer>();
    samplerList = new List<clipPlayerSimple>();

    cubeBools = new bool[max][]; // init cubes horiztonally
    cubeDials = new List<List<dial>>();
    tapeList = new string[max][];
    rowMute = new bool[max];
    for (int i = 0; i < max; i++) {
      cubeBools[i] = new bool[max]; // init cubes vertically
      tapeList[i] = new string[] { "", "" };
    }

    beatSlider = GetComponentInChildren<sliderNotched>();
    swingDial = GetComponentInChildren<dial>();

    _sampleDuration = 1.0 / AudioSettings.outputSampleRate;
    _beatManager = ScriptableObject.CreateInstance<beatTracker>();

    for (int i = 0; i < dimensionDisplays.Length; i++) {
      dimensionDisplays[i].GetComponent<Renderer>().material.SetColor("_TintColor", Color.white);
      dimensionDisplays[i].gameObject.SetActive(false); // (2026-11-27: hidden until the grid is touched, as on the other sequencers)
    }

    dimensionDisplays[0].GetComponent<Renderer>().material.SetFloat("_EmissionGain", .3f);
    dimensionDisplays[1].GetComponent<Renderer>().material.SetFloat("_EmissionGain", .3f);

    // (2026-11-27) the prefab's corner handle wasn't wired to this device, so touching it
    // never showed the grid size ("8 X 12"); the drum machine's is
    xyHandle grow = stretchNode != null ? stretchNode.GetComponent<xyHandle>() : null;
    if (grow != null && grow._interface == null) grow._interface = this;
  }

  // New sequencers start on ONCE (2026-11): that's how one started from the control
  // input always behaved, so big cabled patches keep working; someone playing it from
  // the front panel is at the device anyway and can flip it to LOOP. (basicSwitch
  // turns itself on in its Awake, so this has to wait for Start, and Load wins.)
  bool loopLoaded = false;

  void Start() {
    if (!loopLoaded && loopSwitch != null) loopSwitch.setSwitch(false);
    _beatManager.setTriggers(executeNextStep, resetSteps);
    _beatManager.updateBeatNoTriplets(beatSpeed);
    _beatManager.updateSwing(swingPercent);
    HelpCards.Attach(this, "cvseq", true); // a written card instead of the drum machine's video (2026-11-27)
  }

  public void SetDimensions(int dimX, int dimY) {
    dimensions[0] = dimX;
    dimensions[1] = dimY;
    Vector3 p = stretchNode.localPosition;
    p.x = dimX * -cubeConst - cubeConst * .75f;
    p.y = dimY * -cubeConst - cubeConst * .75f;

    stretchNode.localPosition = p;

    UpdateDimensions();
  }

  int targetStep = 0;
  public void SelectStep(int s, bool silent = false) {
    selectedStep = targetStep = s;

    if (silent) return;

    for (int i = 0; i < curDimensions[1]; i++) {

      seqList[i].setSignal(cubeBools[targetStep][i]); 
      cvSeqList[i].setSignal(cubeDials[i][targetStep].percent); // cubeDials is [row][step], cubeBools [step][row] (they're built differently)

      // Note: direct access to unity scene graph is not allowed from audio dsp calls!! 
      // save local copy of desired value or find the object outside of audio dsp
      //cvSeqList[i].setSignal(cubeList[targetStep][i].GetComponentInChildren<dial>().percent);

    }
  }

  void SelectStepUpdate() {
    if (targetStep == curStep) return;
    if (curStep < dimensions[0]) stepOff(curStep);
    curStep = targetStep;
    stepOn(curStep);
    stepSelect.updatePos(-cubeConst * curStep);
  }

  int curStep = 0;
  public bool silent = false;

  // ---- multiplayer (Net/NetBeatSync.cs): keep the step lined up with the host's ----
  public bool NetSyncable {
    get { return !stepSelect.HeldAnywhere && _beatManager != null && (externalPulse == null ? _beatManager.MC : masterControl.instance.BeatRunning) && _beatManager.Active && _beatManager.TicksPerMeasure > 0 && dimensions[0] > 0; }
  }
  public int NetConfig { get { return dimensions[0] * 1000 + _beatManager.TicksPerMeasure + (externalPulse != null ? 500000 : 0); } }
  public double NetAnchor() {
    return externalPulse != null ? NetBeat.StepAnchor(targetStep, pulse.Tick(_beatManager), dimensions[0])
                                 : NetBeat.StepAnchor(targetStep, _beatManager, dimensions[0]);
  }
  // started from the control input (Net/PulseClock.cs)
  public bool NetPulseDriven { get { return externalPulse != null; } }
  public bool NetPlaying { get { return _beatManager != null && _beatManager.Active; } }
  public void NetStartPlaying() { forcePlay(true); }
  public double NetPulseOffset { get { return pulse.Offset; } set { pulse.Offset = value; } }
  public double NetPeriod { get { return dimensions[0]; } }
  public double NetTolerance { get { return .5; } }
  public void NetShift(double d) {
    if (stepSelect.HeldAnywhere) return;
    int len = dimensions[0];
    SelectStep(((targetStep + (int)System.Math.Round(d)) % len + len) % len);
  }

  public void executeNextStep() {
    if (stepSelect.HeldAnywhere) return;

    int s = 1;

    bool minicheck = runningUpdated;
    if (runningUpdated) {
      s = 0;
      runningUpdated = false;
    }

    int next = (targetStep + s) % dimensions[0];

    bool looping = loopSwitch == null || loopSwitch.switchVal;
    if (next == 0 && !minicheck && !looping) forcePlay(false); // ONCE: one pass, whether started by PLAY or the input
    else SelectStep(next);


  }

  void stepOff(int step) {
    for (int i = 0; i < curDimensions[1]; i++) {
      if (cubeList[i][step] != null) cubeList[i][step].GetComponent<button>().Highlight(false);
    }
  }

  void stepOn(int step) {
    for (int i = 0; i < curDimensions[1]; i++) {
      if (cubeList[i][step] != null) cubeList[i][step].GetComponent<button>().Highlight(true);
    }
  }

  void Update() {
    SelectStepUpdate();

    dimensions[0] = Mathf.CeilToInt((stretchNode.localPosition.x + cubeConst * .75f) / -cubeConst);
    dimensions[1] = Mathf.CeilToInt((stretchNode.localPosition.y + cubeConst * .75f) / -cubeConst);

    if (dimensions[0] < 1) dimensions[0] = 1;
    if (dimensions[1] < 1) dimensions[1] = 1;
    if (dimensions[0] > max) dimensions[0] = max;
    if (dimensions[1] > max) dimensions[1] = max;
    UpdateDimensions();
    UpdateStepSelect();

    if (beatSpeed != beatSlider.switchVal) {
      beatSpeed = beatSlider.switchVal;
      _beatManager.updateBeatNoTriplets(beatSpeed);
    }
    if (swingPercent != swingDial.percent) {
      swingPercent = swingDial.percent;
      _beatManager.updateSwing(swingPercent);
    }

    if (externalPulse != controlInput.signal) {
      externalPulse = controlInput.signal;
      _beatManager.toggleMC(externalPulse == null);
      if (externalPulse != null) forcePlay(false);
    }
  }

  public void forcePlay(bool on) {
    togglePlay(on);
    playButton.phantomHit(on);
  }

  void resetSteps() {
    SelectStep(0, true);
    runningUpdated = true;
  }

  float[] _scratch_playBuffer; // reused audio-thread scratch (see AudioBufferPool)
  private void OnAudioFilterRead(float[] buffer, int channels) {
    signalGenerator ext = externalPulse; // (read once: a cable pulled on the main thread can clear or swap these mid-buffer, 2026-12-12)
    if (ext == null) return;

    double dspTime = AudioSettings.dspTime;

    float[] playBuffer = AudioBufferPool.GetCleared(ref _scratch_playBuffer, buffer.Length);
    ext.Pull(playBuffer, dspTime, channels);
    if (pulse.BeginBuffer()) _beatManager.Resync(pulse.Frac); // took the host's start point

    for (int i = 0; i < playBuffer.Length; i += channels) {
      if (playBuffer[i] > lastPlaySig[1] && lastPlaySig[1] <= lastPlaySig[0]) {
        _beatManager.beatResetEvent();
        pulse.Pulse();
        forcePlay(true);
      }
      lastPlaySig[0] = lastPlaySig[1];
      lastPlaySig[1] = playBuffer[i];
    }

    for (int i = 0; i < buffer.Length; i += channels) {
      _beatManager.beatUpdateEvent(pulse.Advance(_sampleDuration));
    }
  }

  int selectedStep = 0;
  void UpdateStepSelect() {
    int s = (int)Mathf.Round(stepSelect.transform.localPosition.x / -cubeConst);
    if (s == selectedStep) return;
    stepSelect.pulse();
    selectedStep = s;
    SelectStep(s);
  }

  void UpdateDimensions() {
    if (dimensions[0] == curDimensions[0] && dimensions[1] == curDimensions[1]) return;

    stretchNode.GetComponent<xyHandle>().pulse();
    if (dimensions[0] > curDimensions[0]) {
      addColumns(dimensions[0] - curDimensions[0]);
    } else if (dimensions[0] < curDimensions[0]) {
      removeColumns(curDimensions[0] - dimensions[0]);
    }
    if (dimensions[1] > curDimensions[1]) {
      addRows(dimensions[1] - curDimensions[1]);
    } else if (dimensions[1] < curDimensions[1]) {
      removeRows(curDimensions[1] - dimensions[1]);
    }

    dimensionDisplays[0].text = curDimensions[0] + " X " + curDimensions[1];
    NetOrder();
  }

  // Multiplayer (2026-11-22): a size change is no longer shared as a whole new patch -
  // the corner handle's position is sent live and every headset grows or shrinks the grid
  // itself. Controls and jacks are named across headsets by their order in the device, so
  // put the cells, row jacks and row samplers in one fixed order, however the grid got here.
  void NetOrder() {
    foreach (List<Transform> row in cubeList) foreach (Transform t in row) if (t != null) t.SetAsLastSibling();
    foreach (Transform t in jackList) if (t != null) t.SetAsLastSibling();
    foreach (Transform t in cvJackList) if (t != null) t.SetAsLastSibling();
    foreach (clipPlayerSimple s in samplerList) if (s != null) s.transform.SetAsLastSibling();
    NetControls.Regridded();
  }

  void addColumns(int c) {
    for (int i = 0; i < c; i++) {
      for (int i2 = 0; i2 < curDimensions[1]; i2++) {
        Transform t = (Instantiate(touchDialPrefab, Vector3.zero, Quaternion.identity) as GameObject).transform;
        t.parent = transform;
        t.localRotation = Quaternion.identity;
        float xMult = curDimensions[0];
        float yMult = i2;
        t.localPosition = new Vector3(-cubeConst * xMult, -cubeConst * yMult, 0);

        t.localScale = Vector3.one;
        cubeList[i2].Add(t);
        cubeDials[i2].Add(t.GetComponentInChildren<dial>());

        float Hval = (float)i2 / max;
        t.GetComponent<button>().Setup(curDimensions[0], i2, cubeBools[curDimensions[0]][i2], Color.HSVToRGB(Hval, .9f, .05f));
        
        Vector3 pJ = jackList[i2].localPosition;
        pJ.x -= cubeConst;
        jackList[i2].localPosition = pJ;

        pJ = cvJackList[i2].localPosition;
        pJ.x -= cubeConst;
        cvJackList[i2].localPosition = pJ;

      }
      curDimensions[0]++;
    }
    stepSelect.xBounds.x = -cubeConst * (curDimensions[0] - 1);
    stepSelect.updatePos(stepSelect.transform.localPosition.x);
  }


  void removeColumns(int c) {
    for (int i = 0; i < c; i++) {
      for (int i2 = 0; i2 < curDimensions[1]; i2++) {
        Transform t = cubeList[i2].Last();
        cubeDials[i2].RemoveAt(cubeDials[i2].Count - 1);
        Destroy(t.gameObject);
        cubeList[i2].RemoveAt(cubeList[i2].Count - 1);

        Vector3 pJ = jackList[i2].localPosition;
        pJ.x += cubeConst;
        jackList[i2].localPosition = pJ;

        pJ = cvJackList[i2].localPosition;
        pJ.x += cubeConst;
        cvJackList[i2].localPosition = pJ;

      }
      curDimensions[0]--;
    }
    stepSelect.xBounds.x = -cubeConst * (curDimensions[0] - 1);
    stepSelect.updatePos(stepSelect.transform.localPosition.x);
  }

  void addRows(int c) {
    for (int i = 0; i < c; i++) {
      cubeList.Add(new List<Transform>());
      cubeDials.Add(new List<dial>());
      
      for (int i2 = 0; i2 < curDimensions[0]; i2++) {
        Transform t = (Instantiate(touchDialPrefab, Vector3.zero, Quaternion.identity) as GameObject).transform;
        t.parent = transform;
        t.localRotation = Quaternion.identity;
        float yMult = curDimensions[1];
        float xMult = i2;
        t.localPosition = new Vector3(-cubeConst * xMult, -cubeConst * yMult, 0);
        t.localScale = Vector3.one;
        cubeList.Last().Add(t);
        cubeDials.Last().Add(t.GetComponentInChildren<dial>());
        
        float Hval = (float)curDimensions[1] / max;
        t.GetComponent<button>().Setup(i2, curDimensions[1], cubeBools[i2][curDimensions[1]], Color.HSVToRGB(Hval, .9f, .05f));
      }

      // jackOutPrefab for triggers
      Transform jack = (Instantiate(jackOutPrefab, Vector3.zero, Quaternion.identity) as GameObject).transform;
      jack.parent = transform;
      jack.localRotation = Quaternion.Euler(0, 0, -90);
      jack.localScale = Vector3.one;
      jack.localPosition = new Vector3(-cubeConst / 2f - .001f - cubeConst * (curDimensions[0] - 1), -cubeConst * curDimensions[1], -cubeConst);

      jackList.Add(jack);
      seqList.Add(jack.GetComponent<sequencer>());

      // cvJackOutPrefab for cvs
      Transform cvJack = (Instantiate(cvJackOutPrefab, Vector3.zero, Quaternion.identity) as GameObject).transform;
      cvJack.parent = transform;
      cvJack.localRotation = Quaternion.Euler(0, 0, -90);
      cvJack.localScale = Vector3.one;
      cvJack.localPosition = new Vector3(-cubeConst / 2f - .001f - cubeConst * (curDimensions[0] - 1), -cubeConst * curDimensions[1], 0);

      cvJackList.Add(cvJack);
      cvSeqList.Add(cvJack.GetComponent<cvSequencer>());


      clipPlayerSimple samp = (Instantiate(samplerPrefab, Vector3.zero, Quaternion.identity, transform) as GameObject).GetComponent<clipPlayerSimple>();
      samp.transform.localRotation = Quaternion.identity;
      samp.transform.localScale = Vector3.one;
      samp.transform.localPosition = new Vector3(.081f, -cubeConst * curDimensions[1], -.028f);
      samp.seqGen = jack.GetComponent<sequencer>();

      samp.gameObject.GetComponent<samplerLoad>().SetSample(tapeList[curDimensions[1]][0], tapeList[curDimensions[1]][1]);
      samp.gameObject.GetComponent<miniSamplerComponentInterface>().muteButton.startToggled = rowMute[curDimensions[1]];

      samplerList.Add(samp);
      curDimensions[1]++;
    }

    updateStepSelectVertical();
  }

  public void LoadSamplerInfo() {
    for (int i = 0; i < curDimensions[1]; i++) {
      samplerList[i].gameObject.GetComponent<samplerLoad>().SetSample(tapeList[curDimensions[i]][0], tapeList[curDimensions[i]][1]);
      samplerList[i].gameObject.GetComponent<miniSamplerComponentInterface>().muteButton.keyHit(rowMute[curDimensions[i]]);
    }
  }

  void updateStepSelectVertical() {
    Vector3 sPos = stepSelect.transform.localPosition;
    sPos.y = -cubeConst * (curDimensions[1]);
    stepSelect.transform.localPosition = sPos;
  }

  void removeRows(int c) {
    for (int i = 0; i < c; i++) {

      int z = cubeList.Count - 1;
      cubeDials.RemoveAt(z);
      for (int i2 = 0; i2 < cubeList[z].Count; i2++) {
        Transform t = cubeList[z][i2];
        Destroy(t.gameObject);
      }
      cubeList.RemoveAt(z);
      

      Transform j = jackList.Last();
      Destroy(j.gameObject);
      jackList.RemoveAt(jackList.Count - 1);
      seqList.RemoveAt(jackList.Count);

      j = cvJackList.Last();
      Destroy(j.gameObject);
      cvJackList.RemoveAt(cvJackList.Count - 1);
      cvSeqList.RemoveAt(cvJackList.Count);

      clipPlayerSimple clipTemp = samplerList.Last();
      int tempIndex = samplerList.Count - 1;
      clipTemp.gameObject.GetComponent<samplerLoad>().getTapeInfo(out tapeList[tempIndex][0], out tapeList[tempIndex][1]);
      rowMute[tempIndex] = clipTemp.gameObject.GetComponent<miniSamplerComponentInterface>().muteButton.isHit;

      Destroy(clipTemp.gameObject);
      samplerList.RemoveAt(tempIndex);

      curDimensions[1]--;
    }

    updateStepSelectVertical();
  }

  public void saveRowSampler(int r) {
    samplerList[r].gameObject.GetComponent<samplerLoad>().getTapeInfo(out tapeList[r][0], out tapeList[r][1]);
    rowMute[r] = samplerList[r].gameObject.GetComponent<miniSamplerComponentInterface>().muteButton.isHit;
  }

  bool runningUpdated = false;
  public void togglePlay(bool on) {
    _beatManager.toggle(on);
    if (!on) SelectStep(0, true);
    else runningUpdated = true;
  }

  public override void hit(bool on, int ID = -1) {
    togglePlay(on);
  }

  public override void hit(bool on, int IDx, int IDy) {
    cubeBools[IDx][IDy] = on;
  }

  void OnDestroy() {
    Destroy(_beatManager);
  }

  public override void onSelect(bool on, int IDx, int IDy) {
    if (!on) dimensionDisplays[1].gameObject.SetActive(false);
    else {
      dimensionDisplays[1].text = ((IDx + 1) + "X" + (IDy + 1)).ToString();
      dimensionDisplays[1].gameObject.SetActive(true);
      Vector3 pos = cubeList[IDy][IDx].localPosition;
      pos.z = .021f;
      dimensionDisplays[1].transform.localPosition = pos;
    }

  }
  Coroutine _rowDisplayFadeRoutine;
  public override void onSelect(bool on, int ID = -1) {
    if (_rowDisplayFadeRoutine != null) StopCoroutine(_rowDisplayFadeRoutine);

    if (on) {
      dimensionDisplays[0].GetComponent<Renderer>().material.SetColor("_TintColor", Color.white);
      dimensionDisplays[0].gameObject.SetActive(true);
    } else {
      _rowDisplayFadeRoutine = StartCoroutine(rowDisplayFadeRoutine());
    }
  }

  IEnumerator rowDisplayFadeRoutine() {
    float t = 0;
    while (t < 1) {
      t = Mathf.Clamp01(t + Time.deltaTime);
      dimensionDisplays[0].GetComponent<Renderer>().material.SetColor("_TintColor", Color.Lerp(Color.white, Color.black, t));
      yield return null;
    }
    dimensionDisplays[0].gameObject.SetActive(false); // (2026-11-27: faded to black is still drawn - and visible on the Quest)
  }

  public override InstrumentData GetData() {
    cvSequencerData data = new cvSequencerData();
    data.deviceType = menuItem.deviceType.CVSequencer;
    GetTransformData(data);
    data.speedMult = beatSlider.switchVal;

    data.onSwitch = externalPulse == null && playButton.isHit; // (no: a cable in the control input plays it)
    data.jackInID = controlInput.transform.GetInstanceID();
    data.pulseOffset = pulse.Offset;

    data.dimensions = dimensions;
    data.cubeStates = cubeBools;

    data.jackOutIDs = new int[jackList.Count];
    for (int i = 0; i < jackList.Count; i++) {
      data.jackOutIDs[i] = jackList[i].GetChild(0).GetInstanceID();
    }

    for (int i = 0; i < dimensions[1]; i++) {
      saveRowSampler(i);
    }

    data.rowSamples = tapeList;
    data.rowMute = rowMute;
    data.swing = swingDial.percent;
    data.loop = loopSwitch == null || loopSwitch.switchVal;
    data.loopSpecified = true;

    data.sampleJackOutIDs = new int[samplerList.Count];
    for (int i = 0; i < samplerList.Count; i++) {
      data.sampleJackOutIDs[i] = samplerList[i].gameObject.GetComponent<miniSamplerComponentInterface>().jackout.transform.GetInstanceID();
    }

    // CV dial values and CV jacks (2026-11; the fork didn't save these)
    data.dialValues = new float[cubeDials.Count][];
    for (int r = 0; r < cubeDials.Count; r++) {
      data.dialValues[r] = new float[cubeDials[r].Count];
      for (int c = 0; c < cubeDials[r].Count; c++) data.dialValues[r][c] = cubeDials[r][c].percent;
    }
    data.cvJackOutIDs = new int[cvJackList.Count];
    for (int i = 0; i < cvJackList.Count; i++) {
      data.cvJackOutIDs[i] = cvJackList[i].GetComponentInChildren<omniJack>().transform.GetInstanceID();
    }

    return data;
  }

  public override void Load(InstrumentData d) {
    cvSequencerData data = d as cvSequencerData;
    base.Load(data);
    pulse.Offset = data.pulseOffset; // where a control-input start left it (0 in older scenes)

    playButton.startToggled = data.onSwitch;

    tapeList = data.rowSamples;
    rowMute = data.rowMute;

    controlInput.ID = data.jackInID;
    SetDimensions(data.dimensions[0], data.dimensions[1]);

    for (int i = 0; i < data.cubeStates.Length; i++) {
      for (int i2 = 0; i2 < data.cubeStates[i].Length; i2++) {
        cubeBools[i][i2] = data.cubeStates[i][i2];
      }
    }

    for (int i = 0; i < data.dimensions[0]; i++) {
      for (int i2 = 0; i2 < data.dimensions[1]; i2++) {
        if (data.cubeStates[i][i2]) {
          cubeList[i2][i].GetComponent<button>().keyHit(true);
        }
      }
    }
    for (int i = 0; i < jackList.Count; i++) {
      jackList[i].GetComponentInChildren<omniJack>().ID = data.jackOutIDs[i];
    }
    beatSlider.setVal(data.speedMult);

    swingDial.setPercent(data.swing);
    if (loopSwitch != null) loopSwitch.setSwitch(data.loop);
    loopLoaded = true;

    for (int i = 0; i < samplerList.Count; i++) {
      samplerList[i].gameObject.GetComponent<miniSamplerComponentInterface>().jackout.ID = data.sampleJackOutIDs[i];
    }

    if (data.dialValues != null) {
      for (int r = 0; r < data.dialValues.Length && r < cubeDials.Count; r++) {
        for (int c = 0; c < data.dialValues[r].Length && c < cubeDials[r].Count; c++) cubeDials[r][c].setPercent(data.dialValues[r][c]);
      }
    }
    if (data.cvJackOutIDs != null) {
      for (int i = 0; i < data.cvJackOutIDs.Length && i < cvJackList.Count; i++) {
        cvJackList[i].GetComponentInChildren<omniJack>().ID = data.cvJackOutIDs[i];
      }
    }
  }
}

public class cvSequencerData : InstrumentData {
  public bool onSwitch;
  public int jackInID;
  public double pulseOffset; // master-clock measures at the last control-input start (PulseClock)
  public int[] dimensions;
  public bool[][] cubeStates;

  public int[] jackOutIDs;

  public int speedMult;
  public string[][] rowSamples;
  public int[] sampleJackOutIDs;
  public bool[] rowMute;
  public float swing;
  public bool loop = false; // LOOP / ONCE switch (2026-11)
  // true when the file had a <loop> element; files from before the switch don't, and
  // SaveLoadInterface.UpgradeOldData then sets LOOP unless the control input is cabled
  [System.Xml.Serialization.XmlIgnore] public bool loopSpecified;

  public float[][] dialValues; // [row][step]
  public int[] cvJackOutIDs;
}