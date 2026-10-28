using System.IO;
using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>오프라인 비교에서 선형 HDRP 최종 타깃을 디스플레이용 sRGB PNG로 저장합니다.</summary>
    public static class CloudDisplayCapture
    {
        /// <summary>선형 float로 읽어 암부 정밀도를 보존한 뒤 한 번 인코딩합니다. 물리 L/T나 성능 계측에서는 호출하지 않습니다.</summary>
        public static void Save(RenderTexture target, string path)
        {
            RenderTexture previous = RenderTexture.active;
            Texture2D reader = new Texture2D(target.width, target.height, TextureFormat.RGBAFloat, false, true);
            Texture2D image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false, true);
            try
            {
                RenderTexture.active = target;
                reader.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                reader.Apply();
                Color[] pixels = reader.GetPixels();
                bool encode = QualitySettings.activeColorSpace == ColorSpace.Linear && !target.sRGB;
                for (int index = 0; index < pixels.Length; index++)
                {
                    if (encode)
                    {
                        pixels[index] = pixels[index].gamma;
                    }
                    pixels[index].a = 1f;
                }
                image.SetPixels(pixels);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(reader);
                Object.DestroyImmediate(image);
            }
        }
    }
}
