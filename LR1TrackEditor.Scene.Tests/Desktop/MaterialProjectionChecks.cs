using System;
using System.IO;
using System.Linq;
using LibLR1;
using Microsoft.Xna.Framework;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class MaterialProjectionChecks
    {
        internal static void Run(string gameData)
        {
            string course = Path.Combine(gameData, "RACEC2R0");
            var materials = new MDB(Path.Combine(course, "COMBINED.MDB")).Materials;
            var textures = new TDB(Path.Combine(course, "COMBINED.TDB")).Textures;
            Material ray = Material.FromNative("ktltbm", materials["ktltbm"], textures["ktltbm"]);
            Check(ray.sourceBlend == MDB_BlendFactor.SourceAlpha && ray.destinationBlend == MDB_BlendFactor.InverseSourceAlpha,
                "RACEC2R0 light rays retain native source-alpha blending");
            var mesh = new GDB(Path.Combine(course, "KTLTBM.GDB"));
            Check(mesh.VertexColors.Select(vertex => vertex.Color.A).Distinct().OrderBy(alpha => alpha).SequenceEqual(new byte[] { 0, 128 }),
                "light ray opacity fades from zero to 128 in native vertex colors");
            Material skull = Material.FromNative("skulldh", materials["skulldh"], textures["skullhd"]);
            Check(!skull.flipTextureVertically && ray.flipTextureVertically,
                "skulls and light rays retain their distinct TDB flip flags");
            var bitmap = new BMP(Path.Combine(course, "SKULLHD.BMP"));
            Color[] normal = Loader.CreateBitmapPixels(bitmap, false);
            Color[] flipped = Loader.CreateBitmapPixels(bitmap, true);
            Check(!normal.SequenceEqual(flipped), "skull orientation fixture is asymmetric");
            for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
                if (normal[y * bitmap.Width + x] != flipped[(bitmap.Height - y - 1) * bitmap.Width + x])
                    throw new InvalidDataException("Native vertical flip changed horizontal coordinates or colors.");
            Check(skull.CloneWithTexture(null).flipTextureVertically == skull.flipTextureVertically
                && ray.CloneWithTexture(null).sourceBlend == ray.sourceBlend, "animation texture overrides retain render metadata");

            int count = 0, blends = 0, opacity = 0;
            foreach (string directory in Directory.GetDirectories(gameData).Where(path =>
                Path.GetFileName(path).StartsWith("RACEC", StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(path).Equals("COMMON", StringComparison.OrdinalIgnoreCase)))
            foreach (string path in Directory.GetFiles(directory, "*.MDB", SearchOption.TopDirectoryOnly))
            foreach (var pair in new MDB(path).Materials)
            {
                MDB_Material native = pair.Value;
                Material projected = Material.FromNative(pair.Key, native);
                int[] amounts = new[] { native.Alpha, native.Int4D, native.Int4E, native.Int4F, native.Int50 }
                    .Where(value => value.HasValue).Select(value => value.Value).ToArray();
                // The native parser applies these tokens in file order. The corpus
                // must not require guessing precedence between competing settings.
                if (amounts.Length > 1 || (amounts.Length > 0 && native.Blend != null))
                    throw new InvalidDataException("Conflicting material blend/opacity settings need ordered interpretation: " + path + ":" + pair.Key);
                if (amounts.Any(value => value < 0 || value > 255))
                    throw new InvalidDataException("Material opacity is outside the native byte range: " + path);
                if (native.Blend != null)
                {
                    Check(projected.sourceBlend == native.Blend.SourceFactor && projected.destinationBlend == native.Blend.DestinationFactor,
                        "native blend factors retained for " + pair.Key);
                    blends++;
                }
                if (amounts.Length == 1)
                {
                    if (projected.alpha != amounts[0]) throw new InvalidDataException("Material opacity changed: " + path);
                    opacity++;
                }
                count++;
            }
            Check(count > 0 && blends > 0 && opacity > 0, "native material corpus is nonempty");
            Console.WriteLine("PASS material projection audit: {0} materials, {1} blend settings, {2} opacity settings", count, blends, opacity);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Console.WriteLine("ok - " + message);
        }
    }
}
