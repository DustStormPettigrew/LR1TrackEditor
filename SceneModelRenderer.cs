using System;
using System.Collections.Generic;
using LR1TrackEditor.Scene;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace LR1TrackEditor
{
    public sealed class SceneModelRenderer : IDisposable
    {
        private readonly GraphicsDevice device;
        private readonly AlphaTestEffect cutoutEffect;
        private readonly List<DrawPart> transparent = new();
        private readonly VertexPTC[] spriteVertices = new VertexPTC[6];
        private Vector3 cameraPosition;
        private bool collecting;

        public SceneModelRenderer(GraphicsDevice device)
        {
            this.device = device;
            this.cutoutEffect = new AlphaTestEffect(device)
            {
                AlphaFunction = CompareFunction.Greater,
                ReferenceAlpha = 0
            };
        }

        public void BeginFrame(Vector3 cameraPosition)
        {
            this.transparent.Clear();
            this.cameraPosition = cameraPosition;
            this.collecting = true;
        }

        public void Draw(Model model, ModelPart part, BasicEffect effect, Material material)
        {
            var command = new DrawPart(model, part, effect);
            if (this.collecting && (effect.Alpha < 1f || (effect.TextureEnabled && material?.semitransparent == true)))
            {
                Vector3 center = model.GetPartCenter(part, effect.World);
                command.Distance = Vector3.DistanceSquared(this.cameraPosition, center);
                command.Order = this.transparent.Count;
                this.transparent.Add(command);
                return;
            }
            DrawNow(command);
        }

        public void CompleteFrame()
        {
            this.collecting = false;
            DepthStencilState depth = this.device.DepthStencilState;
            BlendState blend = this.device.BlendState;
            this.transparent.Sort((left, right) =>
            {
                int distance = right.Distance.CompareTo(left.Distance);
                return distance != 0 ? distance : left.Order.CompareTo(right.Order);
            });
            try
            {
                this.device.DepthStencilState = DepthStencilState.DepthRead;
                this.device.BlendState = BlendState.AlphaBlend;
                foreach (DrawPart command in this.transparent) DrawNow(command);
            }
            finally
            {
                this.device.DepthStencilState = depth;
                this.device.BlendState = blend;
                this.transparent.Clear();
            }
        }

        public void DrawBillboard(TrackBillboardQuad quad, BasicEffect effect)
        {
            var center = (quad.TopLeft + quad.BottomRight) * 0.5f;
            var command = new DrawPart(null, null, effect)
            {
                Quad = quad,
                Distance = Vector3.DistanceSquared(this.cameraPosition, new Vector3(center.X, center.Y, center.Z)),
                Order = this.transparent.Count
            };
            if (this.collecting) this.transparent.Add(command);
            else DrawNow(command);
        }

        private void DrawNow(DrawPart command)
        {
            if (command.Model != null)
            {
                this.device.Indices = command.Model.indexbuffer;
                this.device.SetVertexBuffer(command.Model.vertexbuffer);
            }
            // BasicEffect blends alpha-zero texels but still writes their depth.
            // AlphaTestEffect discards those pixels before either buffer is updated.
            // Both effects are unlit in the editor's model rendering path.
            Effect drawEffect;
            if (command.TextureEnabled && command.Texture != null)
            {
                this.cutoutEffect.World = command.World;
                this.cutoutEffect.View = command.View;
                this.cutoutEffect.Projection = command.Projection;
                this.cutoutEffect.Texture = command.Texture;
                this.cutoutEffect.VertexColorEnabled = command.VertexColors;
                this.cutoutEffect.DiffuseColor = command.Diffuse;
                this.cutoutEffect.Alpha = command.Alpha;
                this.cutoutEffect.FogEnabled = command.Effect.FogEnabled;
                this.cutoutEffect.FogStart = command.Effect.FogStart;
                this.cutoutEffect.FogEnd = command.Effect.FogEnd;
                this.cutoutEffect.FogColor = command.Effect.FogColor;
                drawEffect = this.cutoutEffect;
            }
            else
            {
                // The shared BasicEffect may have changed since a translucent
                // part was queued. Restore its captured state for this draw.
                Matrix world = command.Effect.World;
                bool textureEnabled = command.Effect.TextureEnabled, vertexColors = command.Effect.VertexColorEnabled;
                Vector3 diffuse = command.Effect.DiffuseColor;
                float alpha = command.Effect.Alpha;
                try
                {
                    command.Effect.World = command.World;
                    command.Effect.TextureEnabled = false;
                    command.Effect.VertexColorEnabled = command.VertexColors;
                    command.Effect.DiffuseColor = command.Diffuse;
                    command.Effect.Alpha = command.Alpha;
                    foreach (EffectPass pass in command.Effect.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        DrawGeometry(command);
                    }
                }
                finally
                {
                    command.Effect.World = world;
                    command.Effect.TextureEnabled = textureEnabled;
                    command.Effect.VertexColorEnabled = vertexColors;
                    command.Effect.DiffuseColor = diffuse;
                    command.Effect.Alpha = alpha;
                }
                return;
            }
            foreach (EffectPass pass in drawEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                DrawGeometry(command);
            }
        }

        private void DrawGeometry(DrawPart command)
        {
            if (command.Model != null)
            {
                this.device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, command.Part.indexstart * 3, command.Part.numindices);
                return;
            }
            this.spriteVertices[0] = SpriteVertex(command.Quad.TopLeft, 0, 0);
            this.spriteVertices[1] = SpriteVertex(command.Quad.BottomLeft, 0, 1);
            this.spriteVertices[2] = SpriteVertex(command.Quad.TopRight, 1, 0);
            this.spriteVertices[3] = this.spriteVertices[2];
            this.spriteVertices[4] = this.spriteVertices[1];
            this.spriteVertices[5] = SpriteVertex(command.Quad.BottomRight, 1, 1);
            RasterizerState rasterizer = this.device.RasterizerState;
            try
            {
                this.device.RasterizerState = RasterizerState.CullNone;
                this.device.DrawUserPrimitives(PrimitiveType.TriangleList, this.spriteVertices, 0, 2, VertexPTC.VertexDeclaration);
            }
            finally { this.device.RasterizerState = rasterizer; }
        }

        private static VertexPTC SpriteVertex(System.Numerics.Vector3 value, float u, float v) =>
            new(new Vector3(value.X, value.Y, value.Z), new Vector2(u, v), Color.White);

        public void Dispose() => this.cutoutEffect.Dispose();

        private struct DrawPart
        {
            public readonly Model Model;
            public readonly ModelPart Part;
            public readonly BasicEffect Effect;
            public readonly Matrix World, View, Projection;
            public readonly Texture2D Texture;
            public readonly bool TextureEnabled, VertexColors;
            public readonly Vector3 Diffuse;
            public readonly float Alpha;
            public float Distance;
            public int Order;
            public TrackBillboardQuad Quad;

            public DrawPart(Model model, ModelPart part, BasicEffect effect)
            {
                this.Model = model; this.Part = part; this.Effect = effect;
                this.World = effect.World; this.View = effect.View; this.Projection = effect.Projection;
                this.Texture = effect.Texture; this.TextureEnabled = effect.TextureEnabled;
                this.VertexColors = effect.VertexColorEnabled; this.Diffuse = effect.DiffuseColor; this.Alpha = effect.Alpha;
                this.Distance = 0; this.Order = 0; this.Quad = default;
            }
        }
    }
}
