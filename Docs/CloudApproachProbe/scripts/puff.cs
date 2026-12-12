string dir = @"C:\Users\pgu51\AppData\Local\Temp\claude\c130df3771ba611e\b4a0f9e4-11b6-4185-8487-2670ea84c63c\scratchpad\";
var bytes = System.IO.File.ReadAllBytes(dir + @"mx\__BIN__");
int nx = System.BitConverter.ToInt32(bytes, 0), ny = System.BitConverter.ToInt32(bytes, 4), nz = System.BitConverter.ToInt32(bytes, 8);
var bmin = new Vector4(System.BitConverter.ToSingle(bytes, 12), System.BitConverter.ToSingle(bytes, 16), System.BitConverter.ToSingle(bytes, 20), 0);
var bmax = new Vector4(System.BitConverter.ToSingle(bytes, 24), System.BitConverter.ToSingle(bytes, 28), System.BitConverter.ToSingle(bytes, 32), 0);
var tex = new Texture3D(nx, ny, nz, TextureFormat.RHalf, false);
tex.wrapMode = TextureWrapMode.Clamp; tex.filterMode = FilterMode.Bilinear;
var raw = new byte[bytes.Length - 36]; System.Buffer.BlockCopy(bytes, 36, raw, 0, raw.Length);
tex.SetPixelData(raw, 0); tex.Apply(false, true);
Texture3D tile = null;
if (__USETILE__ > 0) { var tb = System.IO.File.ReadAllBytes(dir + "mx/tile.bin"); int tn = System.BitConverter.ToInt32(tb, 0); tile = new Texture3D(tn, tn, tn, TextureFormat.RHalf, false); tile.wrapMode = TextureWrapMode.Repeat; tile.filterMode = FilterMode.Bilinear; var tr = new byte[tb.Length - 36]; System.Buffer.BlockCopy(tb, 36, tr, 0, tr.Length); tile.SetPixelData(tr, 0); tile.Apply(false, true); }
var sh = ShaderUtil.CreateShaderAsset(System.IO.File.ReadAllText(dir + "puff.shader"), true);
if (ShaderUtil.ShaderHasError(sh)) { var sb0 = new System.Text.StringBuilder(); foreach (var m in ShaderUtil.GetShaderMessages(sh)) sb0.AppendLine(m.message + " line " + m.line); return "SHADER ERR " + sb0; }
var mat = new Material(sh);
mat.SetTexture("_SDF", tex); if (tile != null) mat.SetTexture("_Tile", tile); mat.SetFloat("_UseTile", __USETILE__); mat.SetFloat("_TileP", 2.0f); mat.SetFloat("_Band", __BAND__f); mat.SetFloat("_Shrink", __SHRINK__f); mat.SetVector("_BMin", bmin); mat.SetVector("_BMax", bmax);
float pitch = 8f * Mathf.Deg2Rad;
mat.SetVector("_CamPos", new Vector4(0, -17f, -3f, 0));
mat.SetVector("_CamF", new Vector4(0, Mathf.Cos(pitch), Mathf.Sin(pitch), 0));
mat.SetVector("_CamR", new Vector4(1, 0, 0, 0));
mat.SetVector("_CamU", new Vector4(0, -Mathf.Sin(pitch), Mathf.Cos(pitch), 0));
mat.SetFloat("_TanHalf", 18f / 32f);
var sun = new Vector3(-0.919f, -0.246f, 0.309f).normalized;
mat.SetVector("_SunL", sun);
float sunE = __SUNE__f;
mat.SetVector("_SunC", new Vector4(sunE * 1f, sunE * 0.62f, sunE * 0.32f, 0));
mat.SetVector("_SkyH", new Vector4(0.05f, 0.16f, 0.55f, 0)); mat.SetVector("_SkyZ", new Vector4(0.01f, 0.04f, 0.22f, 0));
mat.SetVector("_AmbC", new Vector4(0.034f, 0.112f, 0.418f, 0) * __AMB__f);
mat.SetFloat("_Sigma", __SIGMA__f); mat.SetFloat("_Soft", __SOFT__f); mat.SetFloat("_MaxSteps", __MAXSTEPS__f); mat.SetFloat("_MinStep", __MINSTEP__f);
mat.SetFloat("_AmbK", __AMBK__f); mat.SetFloat("_Exposure", __EXPO__f); mat.SetFloat("_CamSky", 0.45f); mat.SetFloat("_FlipY", __FLIP__f); mat.SetFloat("_G", 0.6f);
var sb = new System.Text.StringBuilder();
int[][] sizes = new int[][] { new int[] { 1200, 675 }, new int[] { 1920, 1080 } };
var probe = new Texture2D(1, 1, TextureFormat.RGBAFloat, false);
foreach (var sz in sizes)
{
    int W = sz[0], H = sz[1];
    mat.SetFloat("_Aspect", (float)W / H);
    var rt = new RenderTexture(W, H, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
    rt.Create();
    for (int i = 0; i < 3; i++) Graphics.Blit(null, rt, mat);
    RenderTexture.active = rt; probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); probe.Apply(); RenderTexture.active = null;
    int N = 40; var sw = System.Diagnostics.Stopwatch.StartNew();
    for (int i = 0; i < N; i++) Graphics.Blit(null, rt, mat);
    RenderTexture.active = rt; probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); probe.Apply(); RenderTexture.active = null;
    sw.Stop();
    double ms = sw.Elapsed.TotalMilliseconds / N;
    RenderTexture.active = rt; var img = new Texture2D(W, H, TextureFormat.RGBAFloat, false); img.ReadPixels(new Rect(0, 0, W, H), 0, 0); img.Apply(); RenderTexture.active = null;
    var px = img.GetPixels(); double stepSum = 0; float stepMax = 0;
    var outImg = new Texture2D(W, H, TextureFormat.RGB24, false); var o = new Color32[px.Length];
    for (int k = 0; k < px.Length; k++) { stepSum += px[k].a; stepMax = Mathf.Max(stepMax, px[k].a); var c = px[k]; o[k] = new Color32((byte)(Mathf.Clamp01(c.r) * 255), (byte)(Mathf.Clamp01(c.g) * 255), (byte)(Mathf.Clamp01(c.b) * 255), 255); }
    outImg.SetPixels32(o); outImg.Apply();
    System.IO.File.WriteAllBytes(dir + @"mx\unity___NAME___" + W + ".png", outImg.EncodeToPNG());
    sb.AppendLine(W + "x" + H + ": " + ms.ToString("F2") + " ms/frame (wall, incl. editor overhead), avg steps " + (stepSum / px.Length * __MAXSTEPS__).ToString("F1") + ", max steps " + (stepMax * __MAXSTEPS__).ToString("F0"));
    UnityEngine.Object.DestroyImmediate(img); UnityEngine.Object.DestroyImmediate(outImg); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
}
UnityEngine.Object.DestroyImmediate(probe); UnityEngine.Object.DestroyImmediate(mat); UnityEngine.Object.DestroyImmediate(sh); UnityEngine.Object.DestroyImmediate(tex); if (tile != null) UnityEngine.Object.DestroyImmediate(tile);
return "grid " + nx + "x" + ny + "x" + nz + "\n" + sb;
