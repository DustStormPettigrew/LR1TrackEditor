namespace LR1TrackEditor
{
    using Microsoft.Xna.Framework;
    using Microsoft.Xna.Framework.Graphics;
    using System;
    using System.Collections.Generic;
    using System.Runtime.InteropServices;

    public class Model
    {
        public List<ModelPart> parts = new List<ModelPart>();
        public bool normals = false;
        public ushort[] indices;
        public int numvertices;
        public VertexPTC[] verticesC;
        public VertexPTN[] verticesN;
        public float scale = 1f;
        public VertexBuffer vertexbuffer;
        public VertexBuffer alphaVertexBuffer;
        public VertexBuffer opaqueVertexBuffer;
        public bool hasVertexAlpha;
        public IndexBuffer indexbuffer;
        public BoundingBox boundingbox;

        public void CreateBuffers(GraphicsDevice gd)
        {
            this.hasVertexAlpha = false;
            this.indexbuffer = new IndexBuffer(gd, IndexElementSize.SixteenBits, this.indices.Length, BufferUsage.None);
            this.indexbuffer.SetData<ushort>(this.indices);
            this.vertexbuffer = new VertexBuffer(gd, this.getVertexDeclaration(), this.numvertices, BufferUsage.None);
            if (this.normals)
            {
                this.vertexbuffer.SetData<VertexPTN>(this.verticesN);
            }
            else
            {
                this.vertexbuffer.SetData<VertexPTC>(this.verticesC);
                this.hasVertexAlpha = Array.Exists(this.verticesC, vertex => vertex.Color.A < 255);
            }
        }

        public VertexBuffer GetVertexColorVariant(bool alphaOnly)
        {
            VertexBuffer buffer = alphaOnly ? this.alphaVertexBuffer : this.opaqueVertexBuffer;
            if (buffer != null) return buffer;
            var vertices = Array.ConvertAll(this.verticesC, vertex => new VertexPTC(vertex.Position, vertex.TextureCoordinates,
                alphaOnly ? new Color(255, 255, 255, (int)vertex.Color.A)
                    : new Color(vertex.Color.R, vertex.Color.G, vertex.Color.B, (byte)255)));
            buffer = new VertexBuffer(this.vertexbuffer.GraphicsDevice, getVertexDeclaration(), this.numvertices, BufferUsage.None);
            buffer.SetData(vertices);
            if (alphaOnly) this.alphaVertexBuffer = buffer;
            else this.opaqueVertexBuffer = buffer;
            return buffer;
        }

        public void DisposeBuffers()
        {
            this.vertexbuffer?.Dispose();
            this.alphaVertexBuffer?.Dispose();
            this.opaqueVertexBuffer?.Dispose();
            this.indexbuffer?.Dispose();
            this.vertexbuffer = null; this.alphaVertexBuffer = null; this.opaqueVertexBuffer = null; this.indexbuffer = null;
        }

        public void Draw(GameView game, BasicEffect basicEffect)
        {
            this.Draw(game, basicEffect, Matrix.Identity, null);
        }

        public void Draw(GameView game, BasicEffect basicEffect, Matrix transform, Material mat = null)
        {
            this.Draw(game, basicEffect, transform, mat, null);
        }

        public void Draw(GameView game, BasicEffect basicEffect, Matrix transform, Material mat, Dictionary<string, Material> materialOverrides, Dictionary<ushort, Matrix> boneTransforms = null, bool useMaterialDiffuseColor = false)
        {
            if (this.vertexbuffer == null || this.indexbuffer == null || this.parts.Count == 0)
            {
                return;
            }

            basicEffect.VertexColorEnabled = !this.normals && game.doVertexColors;
            game.GraphicsDevice.Indices = this.indexbuffer;
            game.GraphicsDevice.SetVertexBuffer(this.vertexbuffer);
            game.GraphicsDevice.BlendState = BlendState.AlphaBlend;
            using (List<ModelPart>.Enumerator enumerator = this.parts.GetEnumerator())
            {
                while (true)
                {
                    if (!enumerator.MoveNext())
                    {
                        break;
                    }
                    ModelPart current = enumerator.Current;
                    if (current.visible)
                    {
                        // Skeleton matrices already include model scale at the entity parent.
                        basicEffect.World = this.GetPartWorldMatrix(current, transform, boneTransforms);
                        Material resolvedMaterial = mat;
                        if (resolvedMaterial == null && materialOverrides != null &&
                                 current.material != null &&
                                 materialOverrides.TryGetValue(current.material, out Material overriddenMaterial) &&
                                 overriddenMaterial != null)
                        {
                            resolvedMaterial = overriddenMaterial;
                        }
                        if (resolvedMaterial == null && current.material != null)
                            game.materials.TryGetValue(current.material, out resolvedMaterial);
                        if (resolvedMaterial == null)
                        {
                            basicEffect.TextureEnabled = false;
                            basicEffect.Alpha = 1f;
                            basicEffect.AmbientLightColor = new Vector3(1f, 1f, 1f);
                            basicEffect.DiffuseColor = new Vector3(1f, 1f, 1f);
                        }
                        else
                        {
                            if ((resolvedMaterial.texture == null) || !game.doTextures)
                            {
                                basicEffect.TextureEnabled = false;
                            }
                            else
                            {
                                basicEffect.TextureEnabled = true;
                                basicEffect.Texture = resolvedMaterial.texture;
                            }
                            basicEffect.Alpha = ((float)resolvedMaterial.alpha) / 255f;
                            basicEffect.AmbientLightColor = Utils.vectorfromcolor(resolvedMaterial.ambientcolor);
                            basicEffect.DiffuseColor = useMaterialDiffuseColor
                                ? Utils.vectorfromcolor(resolvedMaterial.diffusecolor)
                                : Vector3.One;
                        }
                        game.DrawModelPart(this, current, basicEffect, resolvedMaterial);
                    }
                }
            }
            basicEffect.World = Matrix.Identity;
        }

        public Vector3 GetPartCenter(ModelPart part, Matrix world)
        {
            Vector3 min = new Vector3(float.MaxValue), max = new Vector3(float.MinValue);
            bool found = false;
            int start = Math.Max(0, part.indexstart * 3);
            int end = Math.Min(this.indices.Length, start + part.numindices * 3);
            for (int i = start; i < end; i++)
            {
                int index = this.indices[i];
                Vector3 point = this.normals ? this.verticesN[index].Position : this.verticesC[index].Position;
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
                found = true;
            }
            return Vector3.Transform(found ? (min + max) * 0.5f : Vector3.Zero, world);
        }

        public Matrix GetPartWorldMatrix(ModelPart part, Matrix transform, Dictionary<ushort, Matrix> boneTransforms = null)
        {
            return part.boneid != ushort.MaxValue && boneTransforms != null &&
                boneTransforms.TryGetValue(part.boneid, out Matrix boneWorld)
                ? boneWorld : Matrix.CreateScale(this.scale) * transform;
        }

        public BoundingBox GetWorldBoundingBox(Matrix transform, Dictionary<ushort, Matrix> boneTransforms = null)
        {
            if (boneTransforms == null || this.indices == null)
                return this.boundingbox.Transform(transform);

            Vector3 min = new Vector3(float.PositiveInfinity);
            Vector3 max = new Vector3(float.NegativeInfinity);
            bool hasVertex = false;
            foreach (ModelPart part in this.parts)
            {
                if (!part.visible)
                    continue;
                Matrix world = this.GetPartWorldMatrix(part, transform, boneTransforms);
                for (int index = part.indexstart * 3; index < (part.indexstart + part.numindices) * 3; index++)
                {
                    int vertexIndex = this.indices[index];
                    Vector3 local = this.normals ? this.verticesN[vertexIndex].Position : this.verticesC[vertexIndex].Position;
                    Vector3 position = Vector3.Transform(local, world);
                    min = Vector3.Min(min, position);
                    max = Vector3.Max(max, position);
                    hasVertex = true;
                }
            }
            return hasVertex ? new BoundingBox(min, max) : this.boundingbox.Transform(transform);
        }

        public void DrawBoundingBox(GameView game, BasicEffect basicEffect, Matrix transform, Dictionary<ushort, Matrix> boneTransforms = null)
        {
            basicEffect.TextureEnabled = false;
            basicEffect.VertexColorEnabled = true;
            List<VertexPTC> input = new List<VertexPTC>();
            Vector3[] corners = this.GetWorldBoundingBox(transform, boneTransforms).GetCorners();
            input.Add(new VertexPTC(corners[0], Color.White));
            input.AddTwice(new VertexPTC(corners[1], Color.White));
            input.AddTwice(new VertexPTC(corners[2], Color.White));
            input.AddTwice(new VertexPTC(corners[3], Color.White));
            input.Add(new VertexPTC(corners[0], Color.White));
            input.Add(new VertexPTC(corners[4], Color.White));
            input.AddTwice(new VertexPTC(corners[5], Color.White));
            input.AddTwice(new VertexPTC(corners[6], Color.White));
            input.AddTwice(new VertexPTC(corners[7], Color.White));
            input.Add(new VertexPTC(corners[4], Color.White));
            input.Add(new VertexPTC(corners[0], Color.White));
            input.Add(new VertexPTC(corners[4], Color.White));
            input.Add(new VertexPTC(corners[1], Color.White));
            input.Add(new VertexPTC(corners[5], Color.White));
            input.Add(new VertexPTC(corners[2], Color.White));
            input.Add(new VertexPTC(corners[6], Color.White));
            input.Add(new VertexPTC(corners[3], Color.White));
            input.Add(new VertexPTC(corners[7], Color.White));
            foreach (EffectPass pass in basicEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                game.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineList, input.ToArray(), 0, 12, VertexPTC.VertexDeclaration);
            }
        }

        public void DrawMultiple(GameView game, BasicEffect basicEffect, Matrix[] transforms, Material[] mats = null)
        {
            if (this.vertexbuffer == null || this.indexbuffer == null || this.parts.Count == 0)
            {
                return;
            }

            game.GraphicsDevice.Indices = this.indexbuffer;
            game.GraphicsDevice.SetVertexBuffer(this.vertexbuffer);
            basicEffect.VertexColorEnabled = !this.normals;
            Matrix matrix = Matrix.CreateScale(this.scale);
            int index = 0;
            while (true)
            {
                if (index >= transforms.Length)
                {
                    basicEffect.World = Matrix.Identity;
                    return;
                }
                basicEffect.World = matrix * transforms[index];
                using (List<ModelPart>.Enumerator enumerator = this.parts.GetEnumerator())
                {
                    while (true)
                    {
                        if (!enumerator.MoveNext())
                        {
                            break;
                        }
                        ModelPart current = enumerator.Current;
                        if (mats != null)
                        {
                            if ((mats[index].texture == null) || !game.doTextures)
                            {
                                basicEffect.TextureEnabled = false;
                            }
                            else
                            {
                                basicEffect.TextureEnabled = true;
                                basicEffect.Texture = mats[index].texture;
                            }
                            basicEffect.Alpha = ((float)mats[index].alpha) / 255f;
                            basicEffect.AmbientLightColor = Utils.vectorfromcolor(mats[index].ambientcolor);
                        }
                        else if ((current.material == null) || !game.materials.ContainsKey(current.material))
                        {
                            basicEffect.TextureEnabled = false;
                            basicEffect.Alpha = 1f;
                            basicEffect.AmbientLightColor = new Vector3(1f, 1f, 1f);
                            basicEffect.DiffuseColor = new Vector3(1f, 1f, 1f);
                        }
                        else
                        {
                            if ((game.materials[current.material].texture == null) || !game.doTextures)
                            {
                                basicEffect.TextureEnabled = false;
                            }
                            else
                            {
                                basicEffect.TextureEnabled = true;
                                basicEffect.Texture = game.materials[current.material].texture;
                            }
                            basicEffect.Alpha = ((float)game.materials[current.material].alpha) / 255f;
                            basicEffect.AmbientLightColor = Utils.vectorfromcolor(game.materials[current.material].ambientcolor);
                        }
                        foreach (EffectPass pass in basicEffect.CurrentTechnique.Passes)
                        {
                            pass.Apply();
                            game.GraphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, current.indexstart * 3, current.numindices);
                        }
                    }
                    index++;
                    continue;
                }
            }
        }

        public void generateBoundingBox(bool rotating)
        {
            int num;
            Vector3 zero = Vector3.Zero;
            Vector3 min = Vector3.Zero;
            if (this.normals)
            {
                VertexPTN[] verticesN = this.verticesN;
                num = 0;
                while (true)
                {
                    if (num >= verticesN.Length)
                    {
                        break;
                    }
                    VertexPTN xptn = verticesN[num];
                    if (xptn.Position.X > zero.X)
                    {
                        zero.X = xptn.Position.X;
                    }
                    if (xptn.Position.Y > zero.Y)
                    {
                        zero.Y = xptn.Position.Y;
                    }
                    if (xptn.Position.Z > zero.Z)
                    {
                        zero.Z = xptn.Position.Z;
                    }
                    if (xptn.Position.X < min.X)
                    {
                        min.X = xptn.Position.X;
                    }
                    if (xptn.Position.Y < min.Y)
                    {
                        min.Y = xptn.Position.Y;
                    }
                    if (xptn.Position.Z < min.Z)
                    {
                        min.Z = xptn.Position.Z;
                    }
                    num++;
                }
            }
            else
            {
                VertexPTC[] verticesC = this.verticesC;
                num = 0;
                while (true)
                {
                    if (num >= verticesC.Length)
                    {
                        break;
                    }
                    VertexPTC xptc = verticesC[num];
                    if (xptc.Position.X > zero.X)
                    {
                        zero.X = xptc.Position.X;
                    }
                    if (xptc.Position.Y > zero.Y)
                    {
                        zero.Y = xptc.Position.Y;
                    }
                    if (xptc.Position.Z > zero.Z)
                    {
                        zero.Z = xptc.Position.Z;
                    }
                    if (xptc.Position.X < min.X)
                    {
                        min.X = xptc.Position.X;
                    }
                    if (xptc.Position.Y < min.Y)
                    {
                        min.Y = xptc.Position.Y;
                    }
                    if (xptc.Position.Z < min.Z)
                    {
                        min.Z = xptc.Position.Z;
                    }
                    num++;
                }
            }
            if (!rotating)
            {
                this.boundingbox = new BoundingBox(min, zero);
            }
            else
            {
                Vector3 vector3 = new Vector3(Math.Max(zero.X, Math.Abs(min.X)), Math.Max(zero.Y, Math.Abs(min.Y)), Math.Max(zero.Z, Math.Abs(min.Z)));
                this.boundingbox = new BoundingBox(vector3, -vector3);
            }
            this.boundingbox = this.boundingbox.Transform(Matrix.CreateScale(this.scale));
        }

        public List<Vector3> GetPoints()
        {
            int num;
            List<Vector3> list = new List<Vector3>();
            if (this.normals)
            {
                VertexPTN[] verticesN = this.verticesN;
                num = 0;
                while (true)
                {
                    if (num >= verticesN.Length)
                    {
                        break;
                    }
                    VertexPTN xptn = verticesN[num];
                    list.Add(xptn.Position);
                    num++;
                }
            }
            else
            {
                VertexPTC[] verticesC = this.verticesC;
                num = 0;
                while (true)
                {
                    if (num >= verticesC.Length)
                    {
                        break;
                    }
                    VertexPTC xptc = verticesC[num];
                    list.Add(xptc.Position);
                    num++;
                }
            }
            return list;
        }

        public VertexDeclaration getVertexDeclaration() =>
            !this.normals ? VertexPTC.VertexDeclaration : VertexPTN.VertexDeclaration;
    }
}

