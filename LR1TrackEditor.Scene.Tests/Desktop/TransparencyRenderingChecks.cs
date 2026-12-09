using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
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
                using var halfRed = Solid(device, new Color(128, 0, 0, 128));
                using var halfGreen = Solid(device, new Color(0, 128, 0, 128));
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
                    normalModel.vertexbuffer.Dispose();
                    normalModel.indexbuffer.Dispose();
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
                        normalModel.vertexbuffer.Dispose(); normalModel.indexbuffer.Dispose();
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
                    model.vertexbuffer.Dispose();
                    model.indexbuffer.Dispose();
                }
                Console.WriteLine("PASS offscreen transparency rendering checks");
            }
            finally
            {
                if (window != IntPtr.Zero) DestroyWindow(window);
                SetErrorMode(errorMode);
            }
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

        private static void Submit(SceneModelRenderer renderer, Model model, BasicEffect effect, Texture2D texture, float z, bool transparent)
        {
            effect.World = Matrix.CreateTranslation(0, 0, z);
            effect.Texture = texture;
            renderer.Draw(model, model.parts[0], effect, new Material { texture = texture, semitransparent = transparent });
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
