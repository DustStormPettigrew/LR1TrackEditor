using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using LibLR1;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class TransparencyRenderingChecks
    {
        internal static void Run(string artifactDirectory)
        {
            // Hidden, process-local graphics fixture. No editor/game startup, source
            // writes, global error-reporting changes or visible desktop window.
            uint errorMode = SetErrorMode(2);
            IntPtr window = CreateWindowExW(0, "STATIC", "Track Editor render checks", 0x80000000,
                0, 0, 64, 64, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            try
            {
                if (window == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                using var device = new GraphicsDevice(GraphicsAdapter.DefaultAdapter, GraphicsProfile.Reach,
                    new PresentationParameters
                    {
                        BackBufferWidth = 64, BackBufferHeight = 64, DeviceWindowHandle = window,
                        BackBufferFormat = SurfaceFormat.Color, DepthStencilFormat = DepthFormat.Depth24,
                        IsFullScreen = false, PresentationInterval = PresentInterval.Immediate
                    });
                using var target = new RenderTarget2D(device, 32, 16, false, SurfaceFormat.Color, DepthFormat.Depth24);
                using var renderer = new SceneModelRenderer(device);
                using var effect = new BasicEffect(device)
                {
                    View = Matrix.Identity, Projection = Matrix.CreateOrthographic(2, 2, 0, 1),
                    TextureEnabled = true, VertexColorEnabled = true, DiffuseColor = Vector3.One
                };
                Model model = CreateQuad(device);
                using var mask = new Texture2D(device, 2, 1);
                mask.SetData(new[] { Color.Transparent, Color.Lime });
                using var red = Solid(device, Color.Red);
                using var blue = Solid(device, Color.Blue);
                // Runtime texture loading preserves straight RGB, independently of alpha.
                using var halfRed = Solid(device, new Color(255, 0, 0, 128));
                using var halfGreen = Solid(device, new Color(0, 255, 0, 128));
                try
                {
                    // Deliberately draw the foreground first to reproduce the old hole.
                    Begin(device, target, renderer);
                    Submit(renderer, model, effect, mask, -0.2f, false);
                    Submit(renderer, model, effect, red, -0.8f, false);
                    Finish(device, renderer);
                    var pixels = new Color[32 * 16];
                    target.GetData(pixels);
                    Check(pixels[8 * 32 + 8] == Color.Red && pixels[8 * 32 + 24] == Color.Lime,
                        "alpha-zero texels do not block opaque geometry drawn later");

                    Begin(device, target, renderer);
                    Submit(renderer, model, effect, mask, -0.2f, true);
                    Submit(renderer, model, effect, red, -0.8f, false);
                    Finish(device, renderer);
                    target.GetData(pixels);
                    Check(pixels[8 * 32 + 8] == Color.Red && pixels[8 * 32 + 24] == Color.Lime,
                        "color-keyed textures reveal the scene behind their cutouts");
                    Save(target, artifactDirectory, "cutout.png");

                    CheckCutoutSelfOcclusion(device, target, renderer, effect);
                    CheckReplacementTextureAlpha(device, target, renderer, effect, model, blue);

                    Begin(device, target, renderer);
                    Submit(renderer, model, effect, halfRed, -0.2f, true);
                    Submit(renderer, model, effect, halfGreen, -0.5f, true);
                    Submit(renderer, model, effect, blue, -0.8f, false);
                    Finish(device, renderer);
                    target.GetData(pixels);
                    Color result = pixels[8 * 32 + 16];
                    Check(Math.Abs(result.R - 128) <= 2 && Math.Abs(result.G - 64) <= 2 && Math.Abs(result.B - 63) <= 2,
                        "translucent parts blend back to front over the actual background");
                    Save(target, artifactDirectory, "translucent.png");

                    var nativeRay = Material.FromNative("ktltbm", new MDB(@"D:\Games\LEGO Racers\GAMEDATA\RACEC2R0\COMBINED.MDB").Materials["ktltbm"]);
                    Model faded = CreateQuad(device);
                    faded.DisposeBuffers();
                    for (int i = 0; i < faded.verticesC.Length; i++) faded.verticesC[i].Color = new Color(160, 120, 80, 128);
                    faded.CreateBuffers(device);
                    try
                    {
                        Begin(device, target, renderer);
                        effect.VertexColorEnabled = false;
                        Submit(renderer, faded, effect, red, -0.2f, true, nativeRay);
                        Submit(renderer, model, effect, blue, -0.8f, false);
                        Finish(device, renderer);
                        target.GetData(pixels);
                        result = pixels[8 * 32 + 16];
                        Check(Math.Abs(result.R - 128) <= 2 && Math.Abs(result.B - 127) <= 2,
                            "native light-ray vertex opacity survives disabling vertex color tinting");

                        Begin(device, target, renderer);
                        Submit(renderer, faded, effect, red, -0.2f, false, Material.FromNative("opaque", new MDB_Material()));
                        Submit(renderer, model, effect, blue, -0.8f, false);
                        Finish(device, renderer);
                        target.GetData(pixels);
                        Check(pixels[8 * 32 + 16] == Color.Red, "opaque native materials ignore unused vertex alpha");

                        Begin(device, target, renderer);
                        effect.VertexColorEnabled = true;
                        Submit(renderer, faded, effect, red, -0.2f, false, Material.FromNative("opaque", new MDB_Material()));
                        Submit(renderer, model, effect, blue, -0.8f, false);
                        Finish(device, renderer);
                        target.GetData(pixels);
                        Check(Math.Abs(pixels[8 * 32 + 16].R - 160) <= 1 && pixels[8 * 32 + 16].B == 0,
                            "opaque native materials preserve RGB tint while ignoring unused vertex alpha");
                        effect.VertexColorEnabled = false;

                        Begin(device, target, renderer);
                        Submit(renderer, faded, effect, red, -0.2f, true, Material.FromNative("opacity", new MDB_Material { Alpha = 128 }));
                        Submit(renderer, model, effect, blue, -0.8f, false);
                        Finish(device, renderer);
                        target.GetData(pixels);
                        Check(Math.Abs(pixels[8 * 32 + 16].R - 128) <= 2, "native constant alpha replaces vertex opacity");

                        Begin(device, target, renderer);
                        renderer.TextureTransparencyEnabled = false;
                        Submit(renderer, faded, effect, halfRed, -0.2f, true, nativeRay);
                        Submit(renderer, model, effect, blue, -0.8f, false);
                        Finish(device, renderer);
                        target.GetData(pixels);
                        Check(pixels[8 * 32 + 16] == Color.Red, "transparency toggle disables both vertex and texture opacity");
                    }
                    finally
                    {
                        faded.DisposeBuffers();
                        renderer.TextureTransparencyEnabled = true;
                        effect.VertexColorEnabled = true;
                    }

                    Begin(device, target, renderer);
                    Submit(renderer, model, effect, red, -0.2f, true, new Material { alpha = 128 });
                    Submit(renderer, model, effect, blue, -0.8f, false);
                    Finish(device, renderer);
                    target.GetData(pixels);
                    result = pixels[8 * 32 + 16];
                    Check(Math.Abs(result.R - 128) <= 2 && Math.Abs(result.B - 127) <= 2,
                        "constant material opacity is applied once without darkening straight RGB twice");

                    Begin(device, target, renderer);
                    Submit(renderer, model, effect, halfRed, -0.2f, true,
                        new Material { sourceBlend = MDB_BlendFactor.SourceAlpha, destinationBlend = MDB_BlendFactor.One });
                    Submit(renderer, model, effect, blue, -0.8f, false);
                    Finish(device, renderer);
                    target.GetData(pixels);
                    result = pixels[8 * 32 + 16];
                    Check(Math.Abs(result.R - 128) <= 2 && result.B == 255, "native additive blend retains the background contribution");

                    CheckNativeSkullTexture(device, artifactDirectory);

                    Begin(device, target, renderer);
                    Submit(renderer, model, effect, mask, -0.2f, true);
                    effect.World = Matrix.Identity;
                    effect.Texture = blue;
                    renderer.DrawBillboard(new Scene.TrackBillboardQuad
                    {
                        TopLeft = new(-1, 1, -0.5f), BottomLeft = new(-1, -1, -0.5f),
                        TopRight = new(1, 1, -0.5f), BottomRight = new(1, -1, -0.5f)
                    }, effect);
                    Submit(renderer, model, effect, red, -0.8f, false);
                    Finish(device, renderer);
                    target.GetData(pixels);
                    Check(pixels[8 * 32 + 8] == Color.Blue && pixels[8 * 32 + 24] == Color.Lime,
                        "sprites and transparent mesh parts share the same back-to-front pass");

                    // Normal-bearing GDBs have no vertex color element.
                    Model normalModel = CreateQuad(device);
                    normalModel.DisposeBuffers();
                    normalModel.normals = true;
                    normalModel.verticesN = Array.ConvertAll(normalModel.verticesC,
                        vertex => new VertexPTN(vertex.Position, vertex.TextureCoordinates, Vector3.UnitZ));
                    normalModel.CreateBuffers(device);
                    try
                    {
                        Begin(device, target, renderer);
                        effect.VertexColorEnabled = false;
                        Submit(renderer, normalModel, effect, mask, -0.2f, false);
                        Submit(renderer, normalModel, effect, red, -0.8f, false);
                        Finish(device, renderer);
                        target.GetData(pixels);
                        Check(pixels[8 * 32 + 8] == Color.Red && pixels[8 * 32 + 24] == Color.Lime,
                            "alpha testing supports normal-bearing GDB vertex layouts");
                    }
                    finally
                    {
                        normalModel.DisposeBuffers();
                        effect.VertexColorEnabled = true;
                    }

                    Begin(device, target, renderer);
                    Submit(renderer, model, effect, halfGreen, -0.8f, true);
                    Submit(renderer, model, effect, red, -0.2f, false);
                    Finish(device, renderer);
                    target.GetData(pixels);
                    Check(pixels[8 * 32 + 16] == Color.Red, "opaque foreground depth occludes transparent parts behind it");
                }
                finally
                {
                    model.DisposeBuffers();
                }
                Console.WriteLine("PASS offscreen transparency rendering checks");
            }
            finally
            {
                if (window != IntPtr.Zero) DestroyWindow(window);
                SetErrorMode(errorMode);
            }
        }

        private static void CheckCutoutSelfOcclusion(GraphicsDevice device, RenderTarget2D target,
            SceneModelRenderer renderer, BasicEffect effect)
        {
            using var mask = new Texture2D(device, 2, 1);
            mask.SetData(new[] { Color.Transparent, Color.White });
            const string course = @"D:\Games\LEGO Racers\GAMEDATA\RACEC2R1";
            var materials = Loader.loadmaterials(Path.Combine(course, "COMBINED.MDB"), device);
            Model stacked = CreateQuad(device);
            stacked.DisposeBuffers();
            var vertices = new VertexPTC[8];
            for (int i = 0; i < 4; i++)
            {
                VertexPTC front = stacked.verticesC[i];
                vertices[i] = new VertexPTC(front.Position + new Vector3(0, 0, -0.2f), front.TextureCoordinates, Color.Red);
                // Far faces are intentionally emitted after the near faces, in
                // the same draw part. Both use opaque texels on this plane.
                vertices[i + 4] = new VertexPTC(front.Position + new Vector3(0, 0, -0.8f), new Vector2(1, 0.5f), Color.Lime);
            }
            stacked.verticesC = vertices;
            stacked.numvertices = 8;
            stacked.indices = new ushort[] { 0, 1, 2, 2, 1, 3, 4, 5, 6, 6, 5, 7 };
            stacked.parts[0].numvertices = 8;
            stacked.parts[0].numindices = 4;
            stacked.CreateBuffers(device);
            try
            {
                Material bridge = materials["psbridge"].CloneWithTexture(mask);
                Check(bridge.hasTransparentColor && bridge.alpha == 255 && bridge.sourceBlend == null
                    && bridge.textureAlphaKnown && !bridge.hasFractionalTextureAlpha,
                    "PSBRIDGE is a color-keyed cutout without fractional material opacity");
                Begin(device, target, renderer);
                effect.World = Matrix.Identity;
                effect.Texture = mask;
                effect.Alpha = 1;
                effect.VertexColorEnabled = true;
                renderer.Draw(stacked, stacked.parts[0], effect, bridge);
                Finish(device, renderer);
                var pixels = new Color[32 * 16];
                target.GetData(pixels);
                Check(pixels[8 * 32 + 8] == Color.Lime && pixels[8 * 32 + 24] == Color.Red,
                    "PSBRIDGE cutouts retain near-face depth within a single draw part");
            }
            finally
            {
                stacked.DisposeBuffers();
                foreach (Material material in materials.Values) material.texture?.Dispose();
            }
        }

        private static void CheckReplacementTextureAlpha(GraphicsDevice device, RenderTarget2D target,
            SceneModelRenderer renderer, BasicEffect effect, Model model, Texture2D background)
        {
            const string course = @"D:\Games\LEGO Racers\GAMEDATA\RACEC2R1";
            string scratch = Path.Combine(Path.GetTempPath(), "lr1-texture-alpha-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try
            {
                foreach (string extension in new[] { "MDB", "TDB" })
                    File.Copy(Path.Combine(course, "COMBINED." + extension), Path.Combine(scratch, "COMBINED." + extension));
                // Replacement images may carry fractional alpha even when the
                // native material only specifies a binary color key.
                using (var image = Solid(device, new Color(255, 0, 0, 128)))
                using (var stream = File.Create(Path.Combine(scratch, "psbridge.BMP")))
                    image.SaveAsPng(stream, image.Width, image.Height);
                var materials = Loader.loadmaterials(Path.Combine(scratch, "COMBINED.MDB"), device);
                try
                {
                    Material replacement = materials["psbridge"];
                    Check(replacement.textureAlphaKnown && replacement.hasFractionalTextureAlpha,
                        "replacement image alpha is distinguished from native binary cutouts");
                    Check(replacement.CloneWithTexture(replacement.texture).hasFractionalTextureAlpha,
                        "animation texture overrides retain fractional alpha coverage");
                    Begin(device, target, renderer);
                    effect.VertexColorEnabled = false;
                    Submit(renderer, model, effect, replacement.texture, -0.2f, true, replacement);
                    Submit(renderer, model, effect, background, -0.8f, false);
                    Finish(device, renderer);
                    var pixels = new Color[32 * 16];
                    target.GetData(pixels);
                    Color result = pixels[8 * 32 + 16];
                    Check(Math.Abs(result.R - 128) <= 2 && Math.Abs(result.B - 127) <= 2,
                        "fractional replacement textures still blend over geometry submitted later");
                }
                finally
                {
                    foreach (Material material in materials.Values) material.texture?.Dispose();
                }
            }
            finally { Directory.Delete(scratch, true); }
        }

        private static void Begin(GraphicsDevice device, RenderTarget2D target, SceneModelRenderer renderer)
        {
            device.SetRenderTarget(target);
            device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.CornflowerBlue, 1, 0);
            device.DepthStencilState = DepthStencilState.Default;
            device.BlendState = BlendState.AlphaBlend;
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.PointClamp;
            renderer.BeginFrame(Vector3.Zero);
        }

        private static void Submit(SceneModelRenderer renderer, Model model, BasicEffect effect, Texture2D texture, float z, bool transparent, Material material = null)
        {
            effect.World = Matrix.CreateTranslation(0, 0, z);
            effect.Texture = texture;
            effect.Alpha = (material?.alpha ?? 255) / 255f;
            renderer.Draw(model, model.parts[0], effect, material ?? new Material { texture = texture, semitransparent = transparent });
        }

        private static void CheckNativeSkullTexture(GraphicsDevice device, string artifacts)
        {
            const string course = @"D:\Games\LEGO Racers\GAMEDATA\RACEC2R0";
            var materials = Loader.loadmaterials(Path.Combine(course, "COMBINED.MDB"), device);
            try
            {
                Material skull = materials["skulldh"];
                var expected = Loader.CreateBitmapPixels(new BMP(Path.Combine(course, "SKULLHD.BMP")), false);
                var actual = new Color[expected.Length];
                skull.texture.GetData(actual);
                for (int i = 0; i < expected.Length; i++)
                {
                    Color pixel = expected[i];
                    byte alpha = pixel.R == skull.transparentColor.R && pixel.G == skull.transparentColor.G && pixel.B == skull.transparentColor.B ? (byte)0 : (byte)255;
                    if (actual[i] != new Color(pixel.R, pixel.G, pixel.B, alpha))
                        throw new InvalidOperationException("Skull texture rows or chroma key changed at pixel " + i);
                }
                Check(true, "native skull GPU texture honors the unflipped TDB orientation and color key");
                if (!string.IsNullOrEmpty(artifacts))
                {
                    Directory.CreateDirectory(artifacts);
                    using var file = File.Create(Path.Combine(artifacts, "skull-native-orientation.png"));
                    skull.texture.SaveAsPng(file, skull.texture.Width, skull.texture.Height);
                }
            }
            finally
            {
                foreach (Material material in materials.Values) material.texture?.Dispose();
            }
        }

        private static void Finish(GraphicsDevice device, SceneModelRenderer renderer)
        {
            renderer.CompleteFrame();
            Check(device.DepthStencilState == DepthStencilState.Default, "transparent pass restores depth writes");
            device.SetRenderTarget(null);
        }

        private static Model CreateQuad(GraphicsDevice device)
        {
            var model = new Model
            {
                numvertices = 4,
                verticesC = new[]
                {
                    new VertexPTC(new Vector3(-1, 1, 0), new Vector2(0, 0), Color.White),
                    new VertexPTC(new Vector3(-1, -1, 0), new Vector2(0, 1), Color.White),
                    new VertexPTC(new Vector3(1, 1, 0), new Vector2(1, 0), Color.White),
                    new VertexPTC(new Vector3(1, -1, 0), new Vector2(1, 1), Color.White)
                },
                indices = new ushort[] { 0, 1, 2, 2, 1, 3 }
            };
            model.parts.Add(new ModelPart { numvertices = 4, numindices = 2 });
            model.CreateBuffers(device);
            return model;
        }

        private static Texture2D Solid(GraphicsDevice device, Color color)
        {
            var texture = new Texture2D(device, 1, 1);
            texture.SetData(new[] { color });
            return texture;
        }

        private static void Save(RenderTarget2D target, string directory, string name)
        {
            if (string.IsNullOrEmpty(directory)) return;
            Directory.CreateDirectory(directory);
            using var file = File.Create(Path.Combine(directory, name));
            target.SaveAsPng(file, target.Width, target.Height);
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            Console.WriteLine("ok - " + description);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowExW(uint exStyle, string className, string name, uint style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr window);
        [DllImport("kernel32.dll")]
        private static extern uint SetErrorMode(uint mode);
    }
}
