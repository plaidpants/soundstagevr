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

// clipPlayer: base signal generator for anything that plays a loaded sample (sampler, drum
// pads, looper...). Holds the decoded samples (pinned for the native code), with OnLoaded
// and the waveform display for subclasses.

using UnityEngine;
using System.Collections;
using System.Runtime.InteropServices;
public class clipPlayer : signalGenerator {

  public bool loaded = false;
  public float[] clipSamples;
  public int clipChannels = 2;
  public int[] sampleBounds = new int[] { 0, 0 };
  public double floatingBufferCount = 0; // (2026-11-25) double: see ClipSignalGeneratorD in SoundStageNative's main.cpp
  public int bufferCount = 0;
  public Vector2 trackBounds = new Vector2(0, 1);

  // Clip swaps vs the audio thread (2026-12-12). The native player gets the clip's address
  // and sampleBounds, never its length, so it must never see a new clip with the old
  // bounds (or the old address after samplerLoad has let it go): a sample loaded or
  // removed mid-buffer could read past the end of the array, in native code, which is a
  // crash rather than an exception. The clip state changes, and the audio thread's use of
  // it (processBuffer, around the native call), are under clipLock; each holds it for
  // microseconds.
  protected readonly object clipLock = new object();

  public void UnloadClip() {
    StopUsingClip();
    toggleWaveDisplay(false);
  }

  // the audio thread won't touch the clip after this returns (safe to free its handle)
  public void StopUsingClip() {
    lock (clipLock) loaded = false;
  }

  // a deleted device is still pulled by the audio thread until its cables go (end of
  // frame), while samplerLoad frees the clip: stop first
  void OnDestroy() { StopUsingClip(); }

  // the clip's address for the native player, or zero if it was let go (checked under
  // clipLock before every native call; a freed handle's address is 0 on IL2CPP)
  protected System.IntPtr ClipAddress() {
    return loaded && m_ClipHandle.IsAllocated ? m_ClipHandle.AddrOfPinnedObject() : System.IntPtr.Zero;
  }

  public GCHandle m_ClipHandle; // pinned by samplerLoad: the native code reads clipSamples by address

  public void LoadSamples(float[] samples, GCHandle _cliphandle, int channels) {
    lock (clipLock) {
      m_ClipHandle = _cliphandle;
      clipChannels = channels;
      clipSamples = samples;
      sampleBounds[0] = (int)((clipSamples.Length / clipChannels - 1) * (trackBounds.x));
      sampleBounds[1] = (int)((clipSamples.Length / clipChannels - 1) * (trackBounds.y));
      floatingBufferCount = bufferCount = sampleBounds[0];
    }

    toggleWaveDisplay(true);
    DrawClipTex();
    loaded = true;
    OnLoaded();
  }

  protected virtual void OnLoaded() {
  }

  public virtual void toggleWaveDisplay(bool on) {
  }

  public virtual void DrawClipTex() {
  }
}
