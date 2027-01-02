using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text; using UnityEngine;
public class Rig : MonoBehaviour {
  static StringBuilder log = new StringBuilder(); static float t0;
  public static void Run() { UnityEditor.EditorSettings.enterPlayModeOptionsEnabled = true; UnityEditor.EditorSettings.enterPlayModeOptions = UnityEditor.EnterPlayModeOptions.DisableDomainReload | UnityEditor.EnterPlayModeOptions.DisableSceneReload; UnityEditor.EditorApplication.update += Wait; }
  static void Wait() { if (UnityEditor.EditorApplication.isCompiling) return; UnityEditor.EditorApplication.update -= Wait; UnityEditor.EditorApplication.EnterPlaymode(); }
  [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Go() { var g = new GameObject("Rig"); DontDestroyOnLoad(g); g.AddComponent<Rig>(); }
  static void P(string s) { log.AppendLine(s); Debug.Log("[RIG] " + s); }
  void Update() { if (Time.realtimeSinceStartup - t0 > 100) { P("WATCHDOG"); End(); } }
  static void End() { File.WriteAllText("result.txt", log.ToString()); UnityEditor.EditorApplication.Exit(0); }
  // one triangle; extra json per case
  static byte[] Glb(string nodes, string extra, float[] more) {
    var f = new List<float> { 0,0,0, 1,0,0, 0,1,0 }; if (more != null) f.AddRange(more);
    var bin = f.SelectMany(BitConverter.GetBytes).ToArray();
    int m = more == null ? 0 : more.Length;
    var acc = "{\"bufferView\":0,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\",\"min\":[0,0,0],\"max\":[1,1,0]}" + (m > 0 ? ",{\"bufferView\":1,\"componentType\":5126,\"count\":" + m + ",\"type\":\"SCALAR\"}" : "");
    var bv = "{\"buffer\":0,\"byteOffset\":0,\"byteLength\":36}" + (m > 0 ? ",{\"buffer\":0,\"byteOffset\":36,\"byteLength\":" + 4 * m + "}" : "");
    var j = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"buffers\":[{\"byteLength\":" + bin.Length + "}],\"bufferViews\":[" + bv + "],\"accessors\":[" + acc + "],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}],\"nodes\":[" + nodes + "]" + extra + "}";
    while (j.Length % 4 != 0) j += " "; var jb = Encoding.UTF8.GetBytes(j); var ms = new MemoryStream(); var w = new BinaryWriter(ms);
    w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(28 + jb.Length + bin.Length)); w.Write((uint)jb.Length); w.Write(0x4E4F534Au); w.Write(jb); w.Write((uint)bin.Length); w.Write(0x004E4942u); w.Write(bin); return ms.ToArray(); }
  const string Picture = ",\"images\":[{\"bufferView\":1,\"mimeType\":\"image/png\"}],\"textures\":[{\"source\":0}]";
  // the same file with one piece of its json changed
  static byte[] Edit(byte[] glb, string from, string to) {
    int n = BitConverter.ToInt32(glb, 12); var j = Encoding.UTF8.GetString(glb, 20, n).Replace(from, to);
    if (j.Contains("\"images\"")) j = j.Replace("\"byteLength\":36}]", "\"byteLength\":36},{\"buffer\":0,\"byteOffset\":0,\"byteLength\":100000000}]");
    while (j.Length % 4 != 0) j += " "; var jb = Encoding.UTF8.GetBytes(j);
    return glb.Take(12).Concat(BitConverter.GetBytes(jb.Length)).Concat(glb.Skip(16).Take(4)).Concat(jb).Concat(glb.Skip(20 + n)).ToArray(); }
  static byte[] LongHeader(byte[] glb) { BitConverter.GetBytes(100_000_000u).CopyTo(glb, 12); return glb; }
  static int Loose() => UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(false)).Count();
  IEnumerator Start() {
    t0 = Time.realtimeSinceStartup; int errors = 0; Application.logMessageReceived += (c, s, t) => { if (t == LogType.Exception) errors++; };
    const string N = "{\"name\":\"building\",\"mesh\":0}";
    var cases = new (string, byte[])[] {
      ("good", Glb(N, "", null)),
      ("morph animation on a mesh without morphs", Glb(N, ",\"animations\":[{\"samplers\":[{\"input\":1,\"output\":1}],\"channels\":[{\"sampler\":0,\"target\":{\"node\":0,\"path\":\"weights\"}}]}]", new float[] { 0, 1 })),
      ("animation channel without a node", Glb(N, ",\"animations\":[{\"samplers\":[{\"input\":1,\"output\":1}],\"channels\":[{\"sampler\":0,\"target\":{\"path\":\"translation\"}}]}]", new float[] { 0, 1 })),
      ("camera node that throws", Glb(N + ",{\"name\":\"cam\",\"camera\":3}", ",\"cameras\":[]", null)),
      ("node naming a missing mesh", Glb(N + ",{\"name\":\"bad\",\"mesh\":7}", "", null)),
      ("texture naming a missing image", Glb(N, ",\"textures\":[{\"source\":5}]", null)),
      ("header longer than the file", LongHeader(Glb(N, "", null))),
      ("no nodes", Glb("", "", null)),
      ("position count larger than the file", Edit(Glb(N, "", null), "\"count\":3,", "\"count\":30000000,")),
      ("sparse values without data", Edit(Glb(N, "", null), "{\"bufferView\":0,\"componentType\":5126,\"count\":3,", "{\"componentType\":5126,\"count\":3,\"sparse\":{\"count\":1,\"indices\":{\"bufferView\":0,\"componentType\":5121},\"values\":{\"bufferView\":0}},")),
      ("picture listed as longer than the file", Edit(Glb(N, Picture, null), "\"accessors\"", "\"accessors\"")),
    };
    foreach (var (name, bytes) in cases) foreach (var old in new[] { true, false }) {
      errors = 0; bool called = false; GameObject got = null; float s = Time.realtimeSinceStartup;
      if (old) OldGltf.Importer.ImportGLBAsync(bytes, new OldGltf.ImportSettings(), (g, a) => { called = true; got = g; });
      else Siccity.GLTFUtility.Importer.ImportGLBAsync(bytes, new Siccity.GLTFUtility.ImportSettings(), (g, a) => { called = true; got = g; });
      while (!called && Time.realtimeSinceStartup - s < 3) yield return null;
      if (got != null) DontDestroyOnLoad(got); /* delivered: the caller owns it */ yield return null; yield return null;
      P($"{(old ? "OLD" : "NEW")} | {name} | callback={(called ? (got ? "model" : "null") : "NEVER")} in {Time.realtimeSinceStartup - s:0.0}s | renderers left loose={Loose()} | uncaught={errors}");
      foreach (var r in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()) if (r.name != "[CoroutineRunner]") Destroy(r);
      yield return null; }
    End(); }
}
