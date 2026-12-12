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

﻿using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class oscillatorSignalGenerator : signalGenerator
{
    public signalGenerator freqGen, ampGen;
    public waveViz viz;

    public bool lfo = false;
    public float frequency = 220f;
    public float amplitude = 1;
    public float analogWave = 0;

    double lastIncomingDspTime = -1;
    float keyMultConst = Mathf.Pow(2, 1f / 12);

    float prevAmplitude;
    [DllImport("SoundStageNative")]
    public static extern void OscillatorSignalGenerator(float[] buffer, int length, int channels, ref double _phase, float analogWave, float frequency, float amplitude, float prevAmplitude
                                , float[] frequencyBuffer, float[] amplitudeBuffer, bool bFreqGen, bool bAmpGen, double _sampleDuration, ref double dspTime);

    float[] _scratch_frequencyBuffer; // reused audio-thread scratch (see AudioBufferPool)
    float[] _scratch_amplitudeBuffer; // reused audio-thread scratch (see AudioBufferPool)
    public override void processBuffer(float[] buffer, double dspTime, int channels)
    {
        signalGenerator fg = freqGen, ag = ampGen; // (read once: a cable pulled on the main thread can clear or swap these mid-buffer, 2026-12-12)
        lastIncomingDspTime = dspTime;
    
        float[] frequencyBuffer = AudioBufferPool.GetCleared(ref _scratch_frequencyBuffer, buffer.Length);
        float[] amplitudeBuffer = AudioBufferPool.GetCleared(ref _scratch_amplitudeBuffer, buffer.Length);

        if (fg != null) fg.Pull(frequencyBuffer, dspTime, channels);
        if (ag != null) ag.Pull(amplitudeBuffer, dspTime, channels);

        // operates on every buffer pair
        OscillatorSignalGenerator(buffer, buffer.Length, channels, ref _phase, analogWave, frequency, amplitude, prevAmplitude, frequencyBuffer, amplitudeBuffer
            , fg != null, ag != null, _sampleDuration, ref dspTime);

        // wave viz if there
        if (viz != null) viz.UpdateViz(buffer);

        // memory for next go around
        prevAmplitude = amplitude;
    }
}
