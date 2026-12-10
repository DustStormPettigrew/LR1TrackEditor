using LR1TrackEditor.Scene;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace LR1TrackEditor
{
    public partial class GameView
    {
        private void DrawSceneBillboards()
        {
            if (!this.doDrawStaticObj || this.sceneRenderData?.Billboards.Count is not > 0) return;
            Matrix camera = Matrix.Invert(this.basicEffect.View);
            var position = ToBillboardVector(this.cameraPosition);
            var right = ToBillboardVector(camera.Right);
            var up = ToBillboardVector(camera.Up);
            Matrix world = basicEffect.World;
            bool textureEnabled = basicEffect.TextureEnabled;
            Texture2D texture = basicEffect.Texture;
            bool vertexColors = basicEffect.VertexColorEnabled;
            bool lighting = basicEffect.LightingEnabled;
            float alpha = basicEffect.Alpha;
            Vector3 diffuse = basicEffect.DiffuseColor;
            try
            {
                basicEffect.World = Matrix.Identity;
                basicEffect.VertexColorEnabled = true;
                basicEffect.LightingEnabled = false;
                foreach (TrackRenderBillboard billboard in this.sceneRenderData.Billboards)
                {
                    if (!billboard.TryCreateQuad(position, right, up, out TrackBillboardQuad quad)
                        || !this.materials.TryGetValue(billboard.SampleMaterial(this.totalElapsedSeconds), out Material material)
                        || material?.texture == null) continue;
                    basicEffect.TextureEnabled = this.doTextures;
                    basicEffect.Texture = material.texture;
                    basicEffect.Alpha = material.alpha / 255f;
                    basicEffect.DiffuseColor = Utils.vectorfromcolor(material.diffusecolor);
                    this.modelRenderer.DrawBillboard(quad, this.basicEffect, material);
                }
            }
            finally
            {
                basicEffect.World = world;
                basicEffect.TextureEnabled = textureEnabled;
                basicEffect.Texture = texture;
                basicEffect.VertexColorEnabled = vertexColors;
                basicEffect.LightingEnabled = lighting;
                basicEffect.Alpha = alpha;
                basicEffect.DiffuseColor = diffuse;
            }
        }

        private static System.Numerics.Vector3 ToBillboardVector(Vector3 value) => new(value.X, value.Y, value.Z);
    }
}
