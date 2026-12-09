// Phone hand tracking (2026-12-09): MediaPipe Hand Landmarker, driven from Unity
// (Assets/Scripts/Desktop/PhoneHands.cs). Only in the phone build: PhoneBuild copies this
// file, the model (../hand_landmarker.task) and the MediaPipe dependency into the
// generated Gradle project, so the Quest and PC builds never see any of it.
//
// Unity sends a camera frame (RGBA, as ARCore's CPU image converted) with detect(); the
// result arrives on MediaPipe's thread and is kept as one float array for Unity to poll:
//   [0] number of hands (0 or 1)
//   then per hand: [handedness: 1 = MediaPipe "Right", 0 = "Left"], [score],
//   21 x (x, y, z) normalized image landmarks, 21 x (x, y, z) world landmarks (metres)
package com.hardlightlabs.soundstage;

import android.content.Context;
import android.graphics.Bitmap;
import android.util.Log;

import com.google.mediapipe.framework.image.BitmapImageBuilder;
import com.google.mediapipe.framework.image.MPImage;
import com.google.mediapipe.tasks.components.containers.Category;
import com.google.mediapipe.tasks.components.containers.Landmark;
import com.google.mediapipe.tasks.components.containers.NormalizedLandmark;
import com.google.mediapipe.tasks.core.BaseOptions;
import com.google.mediapipe.tasks.core.Delegate;
import com.google.mediapipe.tasks.vision.core.RunningMode;
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarker;
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarkerResult;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.util.List;

public class PhoneHands {
  static final String TAG = "PhoneHands";
  HandLandmarker landmarker;
  Bitmap bitmap;
  volatile boolean busy;
  volatile float[] latest = new float[] { 0 };
  volatile long latestStamp = -1, latestDoneAt;
  volatile long sentStamp = -1, sentAt;
  public volatile long lastMs; // detectAsync to result, ms
  volatile String error = "";
  public String delegate = "";

  public boolean start(Context ctx, boolean gpuFirst) {
    ByteBuffer model;
    try {
      InputStream in = ctx.getAssets().open("hand_landmarker.task");
      ByteArrayOutputStream out = new ByteArrayOutputStream();
      byte[] b = new byte[65536];
      int n;
      while ((n = in.read(b)) > 0) out.write(b, 0, n);
      in.close();
      byte[] all = out.toByteArray();
      model = ByteBuffer.allocateDirect(all.length).order(ByteOrder.nativeOrder());
      model.put(all);
      model.rewind();
    } catch (Exception e) {
      error = "model: " + e;
      Log.w(TAG, error);
      return false;
    }
    Delegate[] order = gpuFirst ? new Delegate[] { Delegate.GPU, Delegate.CPU } : new Delegate[] { Delegate.CPU, Delegate.GPU };
    for (Delegate d : order) {
      try {
        model.rewind();
        BaseOptions base = BaseOptions.builder().setModelAssetBuffer(model).setDelegate(d).build();
        HandLandmarker.HandLandmarkerOptions options = HandLandmarker.HandLandmarkerOptions.builder()
            .setBaseOptions(base)
            .setRunningMode(RunningMode.LIVE_STREAM)
            .setNumHands(1)
            .setMinHandDetectionConfidence(0.5f)
            .setMinHandPresenceConfidence(0.5f)
            .setMinTrackingConfidence(0.5f)
            .setResultListener(this::onResult)
            .setErrorListener(e -> { error = String.valueOf(e); busy = false; Log.w(TAG, "error: " + e); })
            .build();
        landmarker = HandLandmarker.createFromOptions(ctx, options);
        delegate = d.toString();
        Log.i(TAG, "hand landmarker started on " + delegate);
        return true;
      } catch (Throwable e) {
        error = d + ": " + e;
        Log.w(TAG, "couldn't start on " + d + ": " + e);
      }
    }
    return false;
  }

  public void stop() {
    if (landmarker != null) { try { landmarker.close(); } catch (Throwable e) { } }
    landmarker = null;
    busy = false;
  }

  // false while the previous frame is still being worked on (Unity tries again later)
  public boolean detect(byte[] rgba, int w, int h, long stampMs) {
    if (landmarker == null || busy) return false;
    try {
      if (bitmap == null || bitmap.getWidth() != w || bitmap.getHeight() != h)
        bitmap = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888);
      bitmap.copyPixelsFromBuffer(ByteBuffer.wrap(rgba));
      MPImage image = new BitmapImageBuilder(bitmap).build();
      busy = true;
      sentStamp = stampMs;
      sentAt = android.os.SystemClock.uptimeMillis();
      landmarker.detectAsync(image, stampMs);
      return true;
    } catch (Throwable e) {
      busy = false;
      error = "detect: " + e;
      return false;
    }
  }

  void onResult(HandLandmarkerResult r, MPImage input) {
    List<List<NormalizedLandmark>> img = r.landmarks();
    List<List<Landmark>> world = r.worldLandmarks();
    List<List<Category>> hand = r.handedness();
    int hands = Math.min(img.size(), world.size());
    if (hands > 1) hands = 1;
    float[] a = new float[1 + hands * (2 + 63 + 63)];
    a[0] = hands;
    int k = 1;
    for (int i = 0; i < hands; i++) {
      Category c = hand.size() > i && hand.get(i).size() > 0 ? hand.get(i).get(0) : null;
      a[k++] = c != null && "Right".equals(c.categoryName()) ? 1 : 0;
      a[k++] = c != null ? c.score() : 0;
      for (NormalizedLandmark l : img.get(i)) { a[k++] = l.x(); a[k++] = l.y(); a[k++] = l.z(); }
      for (Landmark l : world.get(i)) { a[k++] = l.x(); a[k++] = l.y(); a[k++] = l.z(); }
    }
    latest = a;
    latestStamp = r.timestampMs();
    latestDoneAt = android.os.SystemClock.uptimeMillis();
    lastMs = latestDoneAt - sentAt;
    busy = false;
  }

  public long getStamp() { return latestStamp; }
  public float[] getResult() { return latest; }
  public String getError() { return error; }
  public boolean isBusy() { return busy; }
}
