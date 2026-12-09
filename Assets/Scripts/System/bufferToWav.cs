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

// Writes recorded audio (recorder, looper SAVE) to a 16-bit WAV file in the background,
// with the header.

﻿using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;

public class bufferToWav : MonoBehaviour {
    public static bufferToWav instance;

    [DllImport("SoundStageNative")]
    public static extern void CompressClip(float[] clip, int length);

    void Awake()
    {
        instance = this;
    }

    public bool savingInProgress = false;
    public Coroutine Save(string filename, float[] clip, int channels, int length, TextMesh txt, signalGenerator sig)
    {
        savingInProgress = true;

        if (!filename.ToLower().EndsWith(".wav")) filename += ".wav";
        return StartCoroutine(SaveRoutine(filename, clip, length, txt, sig));
    }

    void WavHeader(BinaryWriter b, int length)
    {
        // the rate the audio was recorded at (2026-11-22): this said 44.1 kHz always, so a
        // recording made on the Quest (48 kHz) played back slow and low
        int _samplerate = AudioSettings.outputSampleRate;
        int _channels = 2;
        int _samplelength = 2; //2 bytes
       
        b.Write(Encoding.ASCII.GetBytes("RIFF")); // chunkid
        b.Write(36 + length * _samplelength); // chunksize = (length * _samplelength) + 36???
        b.Write(Encoding.ASCII.GetBytes("WAVE")); // format
        b.Write(Encoding.ASCII.GetBytes("fmt "));  // subchunk1 ID (fmt)
        b.Write(16); // subchunk1 size -- constant size
        b.Write((short)1);  // udioformat
        b.Write((short)_channels); //   // channels
        b.Write(_samplerate);  // samplerate
        b.Write(_samplerate * _samplelength * _channels);    //byterate
        b.Write((short)(_samplelength * _channels)); // block align
        b.Write((short)(8 * _samplelength)); // bits per sample
        b.Write(Encoding.ASCII.GetBytes("data"));  // subchunk2 ID (data)    
        b.Write(length * _samplelength); // subchunk 2 size
    }

    // (2026-11) The looper or recorder can be deleted while it saves: its label (txt) and
    // signal (sig) are then gone. That threw half-way, left the file open and
    // savingInProgress stuck on, so nothing could be saved again. Now the file is always
    // closed, a missing label or device is skipped, and the recording is still added.
    IEnumerator SaveRoutine(string filename, float[] clip, int length, TextMesh txt, signalGenerator sig)
    {
        if (txt != null) { txt.gameObject.SetActive(true); txt.text = "Saving..."; }

        FileStream _filestream = new FileStream(filename, FileMode.Create);
        BinaryWriter _binarystream = new BinaryWriter(_filestream);
        bool done = false;
        try
        {
            WavHeader(_binarystream, length);

            CompressClip(clip, clip.Length);

            int counter = 0;
            for (int i = 0; i < length; i++)
            {
                Int16 sample = Convert.ToInt16( Mathf.Clamp(clip[i],-1f,1f) * 32760 );
                _binarystream.Write((short)sample);
                counter++;

                if (counter > 10000)
                {
                    counter = 0;
                    if (txt != null) txt.text = "Saving... " + (int)(100 * (float)i / length) + "% Complete";
                    yield return null;
                }
            }
            done = true;
        }
        finally
        {
            _binarystream.Close();
            _filestream.Close();
            savingInProgress = false;
        }
        if (!done) yield break;

        sampleManager.instance.AddRecording(filename);
        if (txt != null) { txt.text = "Saved"; txt.gameObject.SetActive(false); }
        if (sig != null) sig.updateTape(filename);
        yield return new WaitForSeconds(1.5f);
    }    
}
