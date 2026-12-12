string dir = @"C:\Users\pgu51\AppData\Local\Temp\claude\c130df3771ba611e\b4a0f9e4-11b6-4185-8487-2670ea84c63c\scratchpad\";
System.Func<string, Texture3D> LoadSdf = (path) =>
{
    var bytes = System.IO.File.ReadAllBytes(path);
    int nx = System.BitConverter.ToInt32(bytes, 0), ny = System.BitConverter.ToInt32(bytes, 4), nz = System.BitConverter.ToInt32(bytes, 8);
    var tx = new Texture3D(nx, ny, nz, TextureFormat.RHalf, false); tx.wrapMode = TextureWrapMode.Clamp; tx.filterMode = FilterMode.Bilinear;
    var raw = new byte[bytes.Length - 36]; System.Buffer.BlockCopy(bytes, 36, raw, 0, raw.Length); tx.SetPixelData(raw, 0); tx.Apply(false, true); return tx;
};
var hb = System.IO.File.ReadAllBytes(dir + "mx/sdf_fractal.bin");
var bmin = new Vector4(System.BitConverter.ToSingle(hb, 12), System.BitConverter.ToSingle(hb, 16), System.BitConverter.ToSingle(hb, 20), 0);
var bmax = new Vector4(System.BitConverter.ToSingle(hb, 24), System.BitConverter.ToSingle(hb, 28), System.BitConverter.ToSingle(hb, 32), 0);
var hi = LoadSdf(dir + "mx/sdf_fractal.bin"); var lo = LoadSdf(dir + "mx/sdf_frac_v09.bin");
var sh = ShaderUtil.CreateShaderAsset(System.IO.File.ReadAllText(dir + "field.shader"), true);
if (ShaderUtil.ShaderHasError(sh)) { var sb0 = new System.Text.StringBuilder(); foreach (var m in ShaderUtil.GetShaderMessages(sh)) sb0.AppendLine(m.message + " line " + m.line); return "SHADER ERR " + sb0; }
var mat = new Material(sh);
mat.SetTexture("_SDF", hi); mat.SetTexture("_SDFLo", lo); mat.SetVector("_BMin", bmin); mat.SetVector("_BMax", bmax);
var sb = new System.Text.StringBuilder();
var probe = new Texture2D(1, 1, TextureFormat.RGBAFloat, false);
string glob = "";
foreach (var rawLine in System.IO.File.ReadAllLines(dir + "field_jobs.txt"))
{
    var line = rawLine.Trim(); if (line.Length == 0 || line.StartsWith("#")) continue;
    if (line.StartsWith("GLOBAL ")) { glob = line.Substring(7); continue; }
    var kv = new System.Collections.Generic.Dictionary<string, string>();
    foreach (var part in (glob + ";" + line).Split(';')) { var p = part.Trim(); if (p.Length == 0) continue; int e = p.IndexOf('='); kv[p.Substring(0, e).Trim()] = p.Substring(e + 1).Trim(); }
    foreach (var pair in kv)
    {
        if (pair.Key.StartsWith("_"))
        {
            var f = pair.Value.Split(',');
            if (f.Length == 1) mat.SetFloat(pair.Key, float.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture));
            else { var v = new Vector4(); for (int k = 0; k < f.Length && k < 4; k++) v[k] = float.Parse(f[k], System.Globalization.CultureInfo.InvariantCulture); mat.SetVector(pair.Key, v); }
        }
    }
    var cv = kv["view"].Split(','); var ci = System.Globalization.CultureInfo.InvariantCulture;
    var pos = new Vector3(float.Parse(cv[0], ci), float.Parse(cv[1], ci), float.Parse(cv[2], ci));
    float yaw = float.Parse(cv[3], ci) * Mathf.Deg2Rad, pitch = float.Parse(cv[4], ci) * Mathf.Deg2Rad;
    var F = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch));
    var R = Vector3.Cross(F, Vector3.forward).normalized; var U = Vector3.Cross(R, F).normalized;
    mat.SetVector("_CamPos", pos); mat.SetVector("_CamF", F); mat.SetVector("_CamR", R); mat.SetVector("_CamU", U);
    var sunv = kv["sun"].Split(','); float saz = float.Parse(sunv[0], ci) * Mathf.Deg2Rad, sel = float.Parse(sunv[1], ci) * Mathf.Deg2Rad;
    mat.SetVector("_SunL", new Vector3(Mathf.Sin(saz) * Mathf.Cos(sel), Mathf.Cos(saz) * Mathf.Cos(sel), Mathf.Sin(sel)));
    int W = int.Parse(kv["W"]), H = int.Parse(kv["H"]);
    mat.SetFloat("_Aspect", (float)W / H);
    var rt = new RenderTexture(W, H, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear); rt.Create();
    var img = new Texture2D(W, H, TextureFormat.RGBAFloat, false);
    System.Func<Color[]> Grab = () => { RenderTexture.active = rt; img.ReadPixels(new Rect(0, 0, W, H), 0, 0); img.Apply(); RenderTexture.active = null; return img.GetPixels(); };
    string info = "";
    if (kv.ContainsKey("rampAuto") && kv["rampAuto"] == "1")
    {   // set ramp stop positions to percentiles of the light key over cloud pixels (histogram matching to concept zones)
        mat.SetFloat("_Mode", 1); mat.SetFloat("_Debug", 2); Graphics.Blit(null, rt, mat); var px = Grab();
        var xs = new System.Collections.Generic.List<float>(); foreach (var c in px) if (c.g > 0.9f) xs.Add(c.r);
        xs.Sort(); System.Func<float, float> P = (q) => xs.Count == 0 ? q : xs[Mathf.Clamp((int)(q * xs.Count), 0, xs.Count - 1)];
        bool r6 = kv.ContainsKey("_Ramp6") && kv["_Ramp6"] == "1";
        if (r6) { float[] q6 = { P(0.05f), P(0.20f), P(0.40f), P(0.60f), P(0.80f), P(0.95f) }; for (int k = 1; k < 6; k++) if (q6[k] <= q6[k - 1]) q6[k] = q6[k - 1] + 1e-3f; mat.SetVector("_PPos", new Vector4(q6[0], q6[1], q6[2], q6[3])); mat.SetVector("_PPos2", new Vector4(q6[4], q6[5], 0, 0)); mat.SetFloat("_Debug", 0); info += " ramp6"; }
        var pp = new Vector4(P(0.05f), P(0.40f), P(0.80f), P(0.97f)); if (pp.y <= pp.x) pp.y = pp.x + 1e-3f; if (pp.z <= pp.y) pp.z = pp.y + 1e-3f; if (pp.w <= pp.z) pp.w = pp.z + 1e-3f;
        if (!r6) mat.SetVector("_PPos", pp); mat.SetFloat("_Debug", 0); info += " ppos=" + pp.ToString("F3");
    }
    mat.SetFloat("_Debug", 0);
    for (int i = 0; i < 2; i++) Graphics.Blit(null, rt, mat);
    double ms = -1;
    if (kv.ContainsKey("time") && kv["time"] == "1")
    {
        RenderTexture.active = rt; probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); probe.Apply(); RenderTexture.active = null;
        int N = 30; var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < N; i++) Graphics.Blit(null, rt, mat);
        RenderTexture.active = rt; probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); probe.Apply(); RenderTexture.active = null;
        ms = sw.Elapsed.TotalMilliseconds / N;
    }
    var col = Grab();
    var o = new Color32[col.Length]; var om = new Color32[col.Length];
    for (int k = 0; k < col.Length; k++) { var c = col[k]; o[k] = new Color32((byte)(Mathf.Clamp01(c.r) * 255), (byte)(Mathf.Clamp01(c.g) * 255), (byte)(Mathf.Clamp01(c.b) * 255), 255); byte a = (byte)(Mathf.Clamp01(c.a) * 255); om[k] = new Color32(a, a, a, 255); }
    var outImg = new Texture2D(W, H, TextureFormat.RGB24, false); outImg.SetPixels32(o); outImg.Apply();
    System.IO.File.WriteAllBytes(dir + @"fx\" + kv["name"] + ".png", outImg.EncodeToPNG());
    outImg.SetPixels32(om); outImg.Apply(); System.IO.File.WriteAllBytes(dir + @"fx\" + kv["name"] + "_a.png", outImg.EncodeToPNG());
    UnityEngine.Object.DestroyImmediate(outImg);
    if (kv.ContainsKey("steps") && kv["steps"] == "1")
    {
        mat.SetFloat("_Debug", 1); Graphics.Blit(null, rt, mat); var sp = Grab(); double s = 0; float mx = 0;
        foreach (var c in sp) { s += c.r; mx = Mathf.Max(mx, c.r); }
        float MS = mat.GetFloat("_MaxSteps"); info += " avgSteps=" + (s / sp.Length * MS).ToString("F1") + " maxSteps=" + (mx * MS).ToString("F0"); mat.SetFloat("_Debug", 0);
    }
    sb.AppendLine(kv["name"] + " " + W + "x" + H + (ms >= 0 ? " " + ms.ToString("F2") + "ms" : "") + info);
    UnityEngine.Object.DestroyImmediate(img); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
}
UnityEngine.Object.DestroyImmediate(probe); UnityEngine.Object.DestroyImmediate(mat); UnityEngine.Object.DestroyImmediate(sh); UnityEngine.Object.DestroyImmediate(hi); UnityEngine.Object.DestroyImmediate(lo);
return sb.ToString();
