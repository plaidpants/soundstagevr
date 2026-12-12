// Frees leftover materials, meshes and textures now and then (2026-12-12).
//
// Much of the original code makes its own copies at run time - renderer.material,
// meshFilter.mesh, new Texture2D - and Unity doesn't free those when their GameObject is
// destroyed. A scene unload would, but SoundStage never unloads its scene, so every
// deleted device and cable left its copies behind: the test harness counted thousands
// of extra materials after half an hour (text labels, glow parts, cords...).
// Resources.UnloadUnusedAssets frees every one that nothing alive refers to. It walks
// all objects, so it's a short hitch (measured 46-72 ms on the Quest 3S and an S21 Ultra
// with ~5,000 objects): run it only once enough has been deleted (20 devices), at most
// every 5 minutes, or at once after a big clear-out (100, e.g. loading a patch).

using System.Diagnostics;
using UnityEngine;

public class AssetSweeper : MonoBehaviour {
  public static int deletedSinceSweep;
  static AssetSweeper instance;
  float lastSweep;
  AsyncOperation op;
  Stopwatch sw;

  // a device went (NetDevice.OnDestroy)
  public static void DeviceDeleted() {
    deletedSinceSweep++;
    if (instance == null && Application.isPlaying && !NetSync.quitting) {
      GameObject g = new GameObject("AssetSweeper");
      DontDestroyOnLoad(g);
      instance = g.AddComponent<AssetSweeper>();
      instance.lastSweep = Time.realtimeSinceStartup;
    }
  }

  void Update() {
    if (op != null) {
      if (!op.isDone) return;
      if (LogPolicy.Periodic || TestHarness.Running)
        UnityEngine.Debug.Log("[AssetSweeper] freed unused materials / meshes / textures in " + sw.ElapsedMilliseconds + " ms");
      op = null;
      return;
    }
    float since = Time.realtimeSinceStartup - lastSweep;
    bool due = deletedSinceSweep >= 100 || (deletedSinceSweep >= 20 && since >= 300f);
    if (!due) return;
    deletedSinceSweep = 0;
    lastSweep = Time.realtimeSinceStartup;
    sw = Stopwatch.StartNew();
    op = Resources.UnloadUnusedAssets();
  }
}
