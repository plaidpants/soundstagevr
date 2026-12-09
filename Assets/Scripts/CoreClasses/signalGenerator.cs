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

// signalGenerator: the base of everything that makes or changes sound. processBuffer fills
// a buffer on the audio thread; inputs are pulled from upstream generators through Pull
// (which also breaks cable loops). See docs/ARCHITECTURE.md ("Sound").

﻿using UnityEngine;
using System.Collections;

public class signalGenerator : MonoBehaviour
{
    public int index = 0;

    protected double _sampleRate;
    protected double _sampleDuration;
    public double _phase;

    public bool useNativeIfAvailable = true;


    protected const int MAX_BUFFER_LENGTH = 2048; // Very important to enforce this 

    public virtual void Awake()
    {
        _phase = 0;
        _sampleRate = AudioSettings.outputSampleRate;
        _sampleDuration = 1.0 / AudioSettings.outputSampleRate;
    }

    public virtual menuItem.deviceType queryDeviceType()
    {
        return menuItem.deviceType.Max;
    }

    public virtual void updateTape(string s)
    {
       
    }
  
    public virtual void trigger(int c)
    {
        
    }

    public virtual void trigger(int c, float f)
    {

    }

    public virtual void modBuffer(double dspTime, int channels, float[] buffer)
    {

    }

    public virtual void processBuffer(float[] buffer, double dspTime, int channels)
    {

    }

    // ---- pulling another device's signal (2026-11) ----
    // Devices get their inputs by calling the upstream generator. Cables that form a loop
    // (A feeds B feeds A - patched by a player, or by two players at once in multiplayer)
    // made that recursion endless: a stack overflow on the audio thread, which kills the
    // app. Every pull goes through here: a generator asked for its signal again while it
    // is still working out the same buffer (on the same thread) gives silence instead, so
    // a loop just breaks there. It's logged once per generator.
    int pullingThread; // 0 = not busy
    bool loopLogged;

    public void Pull(float[] buffer, double dspTime, int channels)
    {
        int me = System.Environment.CurrentManagedThreadId;
        if (pullingThread == me)
        {
            System.Array.Clear(buffer, 0, buffer.Length);
            if (!loopLogged)
            {
                loopLogged = true;
                Debug.LogWarning("[Audio] signal loop through " + GetType().Name + ": cables go round in a circle; the loop is cut here (silence)");
            }
            return;
        }
        int was = pullingThread;
        pullingThread = me;
        try { processBuffer(buffer, dspTime, channels); }
        finally { pullingThread = was; }
        CheckHot(buffer);
    }

    // ---- "too hot" (2026-12) ----
    // A cable whose signal goes past full scale (+-1) flickers red (omniPlug). Pitch
    // signals (a keyboard or sequencer note above the root octave) are meant to go past 1,
    // so those generators are left out.
    static readonly System.Collections.Generic.HashSet<string> pitchTypes =
        new System.Collections.Generic.HashSet<string> { "keyFrequencySignalGenerator", "scaleSeqSignalGenerator" };
    int pitchKind; // 0 unknown, 1 audio, 2 pitch
    long hotStamp; // Stopwatch time of the last buffer past full scale (audio thread)
    // the last time anything anywhere ran too hot (the metronome's LED)
    public static long lastHotAnywhere;

    // a device that clips its own output (the gain device), or a speaker turned up past
    // full scale, reports it here so the cable into it flickers too
    public void MarkHot()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        hotStamp = now;
        lastHotAnywhere = now;
    }

    void CheckHot(float[] buffer)
    {
        if (pitchKind == 0) pitchKind = pitchTypes.Contains(GetType().Name) ? 2 : 1;
        if (pitchKind == 2) return;
        for (int i = 0; i < buffer.Length; i++)
        {
            float v = buffer[i];
            if (v > 1f || v < -1f) { MarkHot(); return; }
        }
    }

    // went past full scale in the last quarter second
    public bool HotRecently
    {
        get
        {
            long t = hotStamp;
            return t != 0 && System.Diagnostics.Stopwatch.GetTimestamp() - t < System.Diagnostics.Stopwatch.Frequency / 4;
        }
    }

    public virtual float[] getBuffer(double dspTime, int channels, int bufferLength, bool modFreq = false, float requestedFreq = 440f, float detuneAmount = 0)
    {
        float[] buffer = new float[bufferLength];

        for (int i = 0; i < buffer.Length; i += channels)
        {
            double sample = Mathf.Sin((float)_phase * 2 * Mathf.PI);

            float frequency = 440;
            float amplitude = 0.5f;

            _phase += frequency * _sampleDuration;

            if (_phase > 1.0) _phase -= 1.0;

            buffer[i] = (float)sample * amplitude;
            buffer[i + 1] = (float)sample * amplitude;

            dspTime += _sampleDuration;
        }

        return buffer;
    }
}