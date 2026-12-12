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
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;

public class VideoPlayerDeviceInterface : componentInterface {

    public string vidFilename;
    public Renderer videoSurface;
    public GameObject vidQuad;
    //AudioSource source;
    //MovieTexture movieTexture;
    VideoPlayer vidPlayer;
    VideoPlayerUI vidUI;

    static readonly HashSet<VideoPlayerDeviceInterface> activePlayers = new HashSet<VideoPlayerDeviceInterface>();

    bool loading = false;
    bool loaded = false;
    public bool playing = false;

    void BeginAudioDucking() {
        activePlayers.Add(this);
        if (masterControl.instance != null) {
            masterControl.instance.toggleInstrumentVolume(false);
        }
    }

    void EndAudioDucking() {
        activePlayers.RemoveWhere(p => p == null);
        if (activePlayers.Remove(this) && activePlayers.Count == 0 && masterControl.instance != null) {
            masterControl.instance.toggleInstrumentVolume(true);
        }
    }

    void Awake() {
        //source = GetComponent<AudioSource>();
        vidUI = GetComponentInChildren<VideoPlayerUI>();
        vidPlayer = GetComponentInChildren<VideoPlayer>();
    }

    RenderTexture vidTexture;

    void OnDestroy() {
        EndAudioDucking();
        if (vidTexture != null) { vidTexture.Release(); Destroy(vidTexture); } // (2026-12-12) Destroy too: Release only frees the pixels
    }

    tooltips _tooltip;
    public void Autoplay(string file, tooltips _t) {
        videoSurface.material.SetColor("_TintColor", new Color32(0x9A, 0x9A, 0x9A, 0x80));
        _tooltip = _t;
        vidFilename = file;
        togglePlay();
        vidUI.updateControlQuad();
        vidUI.controlQuad.SetActive(false);
        vidUI.controlRends[0].material.SetFloat("_EmissionGain", 0f);
    }

    void Update() {
        if (loaded && playing) {
            //if (!movieTexture.isPlaying) {
            if (!vidPlayer.isPlaying) {
                endPlayback();
            }
        }
    }

    void endPlayback() {
        playing = false;
        loading = false;
        loaded = false;
        //movieTexture.Stop();
        vidPlayer.Stop();
        vidQuad.SetActive(false);
        vidUI.Reset();
        EndAudioDucking();
        if (_tooltip != null) _tooltip.ToggleVideo(false);
    }

    public void togglePlay() {
        playing = !playing;
        if (playing) {
            if (loaded) {
                vidQuad.SetActive(true);
                //movieTexture.Play();
                //source.Play();
                vidPlayer.Play();
                BeginAudioDucking();
            } else if (!loading) StartCoroutine(movieRoutine());
        } else if (loaded) {
            //movieTexture.Pause();
            vidPlayer.Pause();
            EndAudioDucking();
        }
    }

    void OnDisable() {
        //   if (movieTexture != null) {
        endPlayback();
        //videoSurface.material.mainTexture = null;
        //      movieTexture = null;
        //    }
        loading = false;
        loaded = false;
        playing = false;
    }
    
    IEnumerator movieRoutine() {
        loading = true;
        //WWW www = new WWW("file:///" + Application.streamingAssetsPath + System.IO.Path.DirectorySeparatorChar + vidFilename);
        //movieTexture = www.movie;
        vidFilename = vidFilename.Replace(".ogv", ".mp4");
        vidPlayer.url = Application.streamingAssetsPath + "/" + vidFilename;
        vidPlayer.Prepare();

        //while (!movieTexture.isReadyToPlay) {
        while (!vidPlayer.isPrepared) {
                yield return new WaitForSeconds(.1f); ;
        }

        // Render into our own RenderTexture instead of MaterialOverride. On Quest (GLES,
        // multiview) MaterialOverride playback crashed the render thread in
        // ApiGLES::ClearBufferSubData (matches Unity issue UUM-85194); this takes the
        // plainer VideoPlayer -> RenderTexture path. Diagnostic logs so the next logcat
        // shows how far playback got.
        int w = (int)vidPlayer.width, h = (int)vidPlayer.height;
        if (w <= 0 || h <= 0) { w = 1280; h = 720; }
        if (vidTexture == null || vidTexture.width != w || vidTexture.height != h) {
            if (vidTexture != null) vidTexture.Release();
            vidTexture = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
            vidTexture.name = "TooltipVideo";
            vidTexture.Create();
        }
        vidPlayer.renderMode = UnityEngine.Video.VideoRenderMode.RenderTexture;
        vidPlayer.targetTexture = vidTexture;
        vidQuad.GetComponent<Renderer>().material.SetTexture("_MainTex", vidTexture);
        Debug.Log("[VideoPlayer] prepared " + vidFilename + " " + w + "x" + h + ", rendering to RenderTexture");
        //videoSurface.material.mainTexture = movieTexture;.GetComponent<Renderer>();
        //source.clip = movieTexture.audioClip;
        if (playing) {
            vidQuad.SetActive(true);

            //movieTexture.Play();
            //source.Play();
            vidPlayer.Play();
            BeginAudioDucking();
        } else {
            vidQuad.SetActive(false);
        }
        loading = false;
        loaded = true;
}
}
