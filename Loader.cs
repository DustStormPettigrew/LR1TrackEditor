namespace LR1TrackEditor
{
    using LibLR1;
    using LibLR1.Utils;
using LR1TrackEditor.Scene;
using LR1Tools.Scene.Assembly;
    using Microsoft.Xna.Framework;
    using Microsoft.Xna.Framework.Graphics;
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Runtime.InteropServices;
    using System.Text.RegularExpressions;

    public static class Loader
    {
        public const byte PROPERTY_MATERIAL_ID = 0x27;
        public const byte PROPERTY_INDICES_META = 0x2d;
        public const byte PROPERTY_VERTEX_META = 0x31;
        public const byte PROPERTY_BONE_ID = 50;
        public static CultureInfo ci = CultureInfo.InvariantCulture;
        private static readonly Regex NpcPathFileNameRegex = new Regex(@"^R(?<racer>[0-5])_[A-Z]_(?<path>\d+)\.RRB$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static List<Block> getBlocks(GDB_Meta[] input)
        {
            ushort length;
            List<Block> list = new List<Block>();
            ushort matid = 0;
            ushort boneid = 0xffff;
            ushort vstart = length = 0;
            byte vertexoffset = 0;
            if (input == null || input.Length == 0)
            {
                return list;
            }
            foreach (GDB_Meta meta in input)
            {
                if (meta.Type == 0x27)
                {
                    matid = ((GDB_Meta_Material)meta).MaterialId;
                }
                else if (meta.Type == 50)
                {
                    boneid = ((GDB_Meta_Bone)meta).BoneId;
                }
                else if (meta.Type == 0x31)
                {
                    GDB_Meta_Vertices vertices = (GDB_Meta_Vertices)meta;
                    vstart = vertices.Offset;
                    length = vertices.Length;
                    vertexoffset = vertices.VertexIndexOffset;
                }
                else if (meta.Type == 0x2d)
                {
                    GDB_Meta_Indices indices = (GDB_Meta_Indices)meta;
                    list.Add(new Block(matid, boneid, vertexoffset, vstart, length, indices.Offset, indices.Length));
                }
            }
            return list;
        }

        public static Dictionary<string, Material> loadmaterials(string mdbpath, GraphicsDevice gd)
        {
            Utils.WriteLine("Loading MDB: " + mdbpath, ConsoleColor.Cyan);
            Dictionary<string, Material> dictionary = new Dictionary<string, Material>();
            string directoryName = Path.GetDirectoryName(mdbpath);
            string str2 = Path.Combine(directoryName, Path.GetFileNameWithoutExtension(mdbpath) + ".TDB");
            Utils.WriteLine("Loading TDB: " + str2, ConsoleColor.DarkCyan);
            TDB tdb = new TDB(str2);
            foreach (KeyValuePair<string, MDB_Material> current in new MDB(mdbpath).Materials)
            {
                MDB_Material material = current.Value;
                Material material2 = new Material
                {
                    name = current.Key
                };
                if (material.Alpha != null)
                {
                    material2.alpha = (byte)material.Alpha.Value;
                }
                if (material.AmbientColor is object)
                {
                    material2.ambientcolor = new Microsoft.Xna.Framework.Color(material.AmbientColor.R, material.AmbientColor.G, material.AmbientColor.B, material.AmbientColor.A);
                }
                if (material.DiffuseColor is object)
                {
                    material2.diffusecolor = new Microsoft.Xna.Framework.Color(material.DiffuseColor.R, material.DiffuseColor.G, material.DiffuseColor.B, material.DiffuseColor.A);
                }
                if (!string.IsNullOrWhiteSpace(material.TextureName) && tdb.Textures.ContainsKey(material.TextureName))
                {
                    TDB_Texture texture = tdb.Textures[material.TextureName];
                    material2.textureName = material.TextureName;
                    material2.textureDirectory = directoryName;
                    if (texture.HasChromaKey)
                    {
                        material2.hasTransparentColor = true;
                        material2.transparentColor = new Microsoft.Xna.Framework.Color(texture.ChromaKey.R, texture.ChromaKey.G, texture.ChromaKey.B);
                    }
                    if (!texture.IsBitmap)
                    {
                        Utils.WriteLine("Not loading TGA: " + Path.Combine(directoryName, material.TextureName + ".TGA"), ConsoleColor.Red);
                    }
                    else
                    {
                        material2.texture = LoadTextureFromPath(Path.Combine(directoryName, material.TextureName + ".BMP"), gd, material2, true);
                    }
                }
                dictionary.Add(current.Key, material2);
            }
            return dictionary;
        }

        private static Texture2D LoadTextureFromPath(string path, GraphicsDevice gd, Material material, bool logLoad)
        {
            if (!File.Exists(path))
            {
                return null;
            }

            BMP bmp = null;
            bool isLegoBitmap = true;
            try { bmp = new BMP(path); }
            catch (InvalidDataException) { isLegoBitmap = false; }

            if (!isLegoBitmap)
            {
                if (logLoad) Utils.WriteLine("Loading Win BMP: " + path, ConsoleColor.DarkMagenta);
                Texture2D texture;
                using (var fs = File.OpenRead(path))
                    texture = Texture2D.FromStream(gd, fs);
                // The original code used Rotate180FlipX = vertical flip
                material.semitransparent |= FlipTextureVertically(texture);
                if (material.hasTransparentColor)
                {
                    ApplyTransparency(texture, material.transparentColor);
                    material.semitransparent = true;
                }
                return texture;
            }

            if (logLoad) Utils.WriteLine("Loading LR BMP: " + path, ConsoleColor.DarkMagenta);
            int w = bmp.Width, h = bmp.Height;
            var pixels = new Microsoft.Xna.Framework.Color[w * h];
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    BitmapColor pixel = bmp.GetPixel(x, y);
                    pixels[(h - y - 1) * w + x] = new Microsoft.Xna.Framework.Color(pixel.r, pixel.g, pixel.b);
                }
            }
            if (material.hasTransparentColor)
            {
                ApplyTransparencyToPixels(pixels, material.transparentColor);
                material.semitransparent = true;
            }
            var tex = new Texture2D(gd, w, h);
            tex.SetData(pixels);
            return tex;
        }

        private static bool FlipTextureVertically(Texture2D texture)
        {
            var pixels = new Microsoft.Xna.Framework.Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            int w = texture.Width, h = texture.Height;
            for (int y = 0; y < h / 2; y++)
            {
                int top = y * w;
                int bot = (h - y - 1) * w;
                for (int x = 0; x < w; x++)
                {
                    var tmp = pixels[top + x];
                    pixels[top + x] = pixels[bot + x];
                    pixels[bot + x] = tmp;
                }
            }
            texture.SetData(pixels);
            return pixels.Any(pixel => pixel.A < 255);
        }

        private static void FlipTextureHorizontally(Texture2D texture)
        {
            var pixels = new Microsoft.Xna.Framework.Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            int w = texture.Width, h = texture.Height;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w / 2; x++)
                {
                    var tmp = pixels[row + x];
                    pixels[row + x] = pixels[row + w - x - 1];
                    pixels[row + w - x - 1] = tmp;
                }
            }
            texture.SetData(pixels);
        }

        private static void ApplyTransparency(Texture2D texture, Microsoft.Xna.Framework.Color key)
        {
            var pixels = new Microsoft.Xna.Framework.Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            ApplyTransparencyToPixels(pixels, key);
            texture.SetData(pixels);
        }

        private static void ApplyTransparencyToPixels(Microsoft.Xna.Framework.Color[] pixels, Microsoft.Xna.Framework.Color key)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].R == key.R && pixels[i].G == key.G && pixels[i].B == key.B)
                    pixels[i] = Microsoft.Xna.Framework.Color.Transparent;
            }
        }

        private static IEnumerable<string> GetTextureFrameNameCandidates(string textureName, int frameIndex)
        {
            HashSet<string> candidates = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
            if (string.IsNullOrWhiteSpace(textureName))
            {
                yield break;
            }

            string trimmed = textureName.Trim();
            if (frameIndex <= 0)
            {
                yield return trimmed;
                yield break;
            }

            Match trailingDigits = Regex.Match(trimmed, @"^(.*?)(\d+)$");
            if (trailingDigits.Success)
            {
                string prefix = trailingDigits.Groups[1].Value;
                int width = trailingDigits.Groups[2].Value.Length;
                string replaced = prefix + frameIndex.ToString(new string('0', width), CultureInfo.InvariantCulture);
                if (candidates.Add(replaced))
                {
                    yield return replaced;
                }
            }

            string appended = trimmed + frameIndex.ToString(CultureInfo.InvariantCulture);
            if (candidates.Add(appended))
            {
                yield return appended;
            }

            for (int width = 2; width <= 4; width++)
            {
                string padded = trimmed + frameIndex.ToString(new string('0', width), CultureInfo.InvariantCulture);
                if (candidates.Add(padded))
                {
                    yield return padded;
                }
            }
        }

        public static Material ResolveAnimatedMaterialFrame(Material source, GraphicsDevice gd, int frameIndex)
        {
            if (source == null || source.texture == null || frameIndex <= 0)
            {
                return source;
            }

            if (source.animationFrameTextures.TryGetValue(frameIndex, out Texture2D cachedTexture))
            {
                return cachedTexture == null ? source : source.CloneWithTexture(cachedTexture);
            }

            foreach (string candidate in GetTextureFrameNameCandidates(source.textureName, frameIndex))
            {
                string path = Path.Combine(source.textureDirectory, candidate + ".BMP");
                Texture2D texture = LoadTextureFromPath(path, gd, source, false);
                if (texture != null)
                {
                    source.animationFrameTextures[frameIndex] = texture;
                    return source.CloneWithTexture(texture);
                }
            }

            source.animationFrameTextures[frameIndex] = null;
            return source;
        }

        public static LR1TrackEditor.Model loadmodel(GameView game, string modelpath, bool rotatingboundingbox = false)
        {
            Utils.WriteLine("Loading GDB: " + modelpath, ConsoleColor.DarkYellow);
            LR1TrackEditor.Model model = CreateModel(new GDB(modelpath), rotatingboundingbox);
            if (model.parts.Count == 0)
                Utils.WriteLine("Skipping empty GDB: " + modelpath, ConsoleColor.Yellow);
            model.parts = (from part in model.parts
                           orderby ((part.material != null) && game.materials.ContainsKey(part.material)) && game.materials[part.material].semitransparent
                           select part).ToList<ModelPart>();
            if (model.numvertices > 0 && model.indices.Length > 0)
            {
                model.CreateBuffers(game.GraphicsDevice);
            }
            return model;
        }

        // CPU-side desktop projection, shared by rendering and headless selection regressions.
        public static LR1TrackEditor.Model CreateModel(GDB gdb, bool rotatingboundingbox = false)
        {
            ArgumentNullException.ThrowIfNull(gdb);
            LR1TrackEditor.Model model = new LR1TrackEditor.Model();
            {
                model.normals = gdb.VertexColors.Length == 0;
                model.scale = gdb.Scale;
                List<Block> list = getBlocks(gdb.Meta);
                if (list.Count == 0)
                {
                    model.indices = Array.Empty<ushort>();
                    model.verticesC = Array.Empty<VertexPTC>();
                    model.verticesN = Array.Empty<VertexPTN>();
                    model.numvertices = 0;
                    model.boundingbox = new BoundingBox(Vector3.Zero, Vector3.Zero);
                    return model;
                }
                List<ushort> list2 = new List<ushort>();
                // Resolved polygon indices address the original GDB vertex arrays. Vertex-load
                // ranges can leave gaps, so concatenating those ranges changes the addresses.
                List<GDB_Vertex_Color> input = new List<GDB_Vertex_Color>(gdb.VertexColors);
                List<GDB_Vertex_Normal> list4 = new List<GDB_Vertex_Normal>(gdb.VertexNormals);
                int num = 0;
                while (true)
                {
                    Block current;
                    bool flag = num < list.Count;
                    if (!flag)
                    {
                        model.indices = list2.ToArray();
                        flag = !model.normals;
                        if (!flag)
                        {
                            model.verticesN = toPTNarray(list4);
                            model.numvertices = model.verticesN.Length;
                        }
                        else
                        {
                            model.verticesC = toPTCarray(input);
                            model.numvertices = model.verticesC.Length;
                        }
                        int vertexstart = 0;
                        int num7 = 0;
                        int vertexlength = 0;
                        int indexlength = 0;
                        int materialid = list[0].materialid;
                        ushort boneid = list[0].boneid;
                        ModelPart item = new ModelPart();
                        using (List<Block>.Enumerator enumerator = list.GetEnumerator())
                        {
                            while (true)
                            {
                                flag = enumerator.MoveNext();
                                if (!flag)
                                {
                                    break;
                                }
                                current = enumerator.Current;
                                if (current.materialid == materialid && current.boneid == boneid)
                                {
                                    vertexlength += current.vertexlength;
                                    indexlength += current.indexlength;
                                    continue;
                                }
                                item.material = gdb.Materials[materialid];
                                item.boneid = boneid;
                                item.indexstart = num7;
                                item.vertexstart = vertexstart;
                                item.numvertices = vertexlength;
                                item.numindices = indexlength;
                                model.parts.Add(item);
                                item = new ModelPart();
                                // Parts address our packed triangle buffer, not the GDB vertex cache.
                                num7 += indexlength;
                                vertexlength = current.vertexlength;
                                indexlength = current.indexlength;
                                vertexstart = current.vertexstart;
                                materialid = current.materialid;
                                boneid = current.boneid;
                            }
                        }
                        item.material = gdb.Materials[materialid];
                        item.boneid = boneid;
                        item.indexstart = num7;
                        item.vertexstart = vertexstart;
                        item.numvertices = vertexlength;
                        item.numindices = indexlength;
                        model.parts.Add(item);
                        break;
                    }
                    current = list[num];
                    Block block2 = null;
                    if (num > 0)
                    {
                        block2 = list[num - 1];
                    }
                    int num2 = 0;
                    while (true)
                    {
                        if (num2 >= current.indexlength)
                        {
                            num++;
                            break;
                        }
                        GDB_Polygon polygon = gdb.Polygons[num2 + current.indexstart];
                        int[] numArray = new int[] { polygon.V0, polygon.V1, polygon.V2 };
                        int index = 0;
                        while (true)
                        {
                            flag = index < 3;
                            if (!flag)
                            {
                                num2++;
                                break;
                            }
                            int num4 = numArray[index];
                            int num5 = num4 - current.vertexoffset;
                            if (num5 >= current.vertexlength)
                            {
                                list2.Add((ushort)(block2.vertexstart + (num4 - block2.vertexoffset)));
                            }
                            else if (num5 < 0)
                            {
                                list2.Add((ushort)(block2.vertexstart + num4));
                            }
                            else
                            {
                                list2.Add((ushort)(current.vertexstart + num5));
                            }
                            index++;
                        }
                    }
                }
            }
            model.generateBoundingBox(rotatingboundingbox);
            return model;
        }

        private static LR1TrackEditor.Model LoadBoundingVolume(GameView game, string boundingVolumePath, out string[] materialNames)
        {
            Utils.WriteLine("Loading Bounding Volume (.BVB): " + boundingVolumePath, ConsoleColor.DarkYellow);
            BVB boundingVolume = new BVB(boundingVolumePath);
            materialNames = boundingVolume.Materials ?? Array.Empty<string>();
            LR1TrackEditor.Model model = new LR1TrackEditor.Model
            {
                normals = false,
                scale = 1f
            };

            model.verticesC = boundingVolume.Vertices.Select(vertex => new VertexPTC(vertex.toXNAVector(), Microsoft.Xna.Framework.Color.White)).ToArray();
            model.numvertices = model.verticesC.Length;
            List<ushort> indices = new List<ushort>(boundingVolume.Triangles.Length * 3);
            foreach (IGrouping<int, BVB_Triangle> polygonsByMaterial in boundingVolume.Triangles.GroupBy(polygon => polygon.Material))
            {
                int firstPolygonIndex = indices.Count / 3;
                foreach (BVB_Triangle polygon in polygonsByMaterial)
                {
                    indices.Add((ushort)polygon.V0);
                    indices.Add((ushort)polygon.V1);
                    indices.Add((ushort)polygon.V2);
                }

                string materialName = polygonsByMaterial.Key >= 0 && polygonsByMaterial.Key < boundingVolume.Materials.Length
                    ? boundingVolume.Materials[polygonsByMaterial.Key]
                    : null;
                model.parts.Add(new ModelPart
                {
                    material = materialName,
                    boneid = ushort.MaxValue,
                    indexstart = firstPolygonIndex,
                    vertexstart = 0,
                    numvertices = model.numvertices,
                    numindices = polygonsByMaterial.Count()
                });
            }
            model.indices = indices.ToArray();
            model.CreateBuffers(game.GraphicsDevice);
            model.generateBoundingBox(false);
            return model;
        }

        private static Matrix CreateWorldMatrix(LRVector3 position, LRVector3 rotationFwd, LRVector3 rotationUp)
        {
            return Utils.CreateWorldMatrix(position, rotationFwd, rotationUp);
        }

        public static PWB loadPWB(GameView game, string pwbpath)
        {
            Action<KeyValuePair<string, Material>> action = null;
            PWB pwb;
            game.form.ClearEdits("PWB");
            game.SelectedBrickIndices.Clear();
            game.currentPWBfile = pwbpath;
            Utils.WriteLine("Loading PWB " + pwbpath, ConsoleColor.DarkGreen);
            if (game.pupbrick is object)
            {
                pwb = new PWB(pwbpath);
            }
            else
            {
                string str2;
                string str = Utils.getGamedir(pwbpath);
                if (!((str != "") && File.Exists(str2 = Path.Combine(str, @"GAMEDATA\COMMON\PUBRICKY.GDB"))))
                {
                    Utils.WriteLine("ERROR: could not find coremodels, please read coremodels\readme.txt", ConsoleColor.Red);
                    pwb = null;
                }
                else
                {
                    Console.WriteLine("Gamedir found at " + str);
                    Console.WriteLine(@"Loading powerup models\textures");
                    game.pupbrick = loadmodel(game, str2, false);
                    game.puptrail = loadmodel(game, Path.Combine(Path.GetDirectoryName(str2), "PUTRAILY.GDB"), false);
                    game.enhabrick = loadmodel(game, Path.Combine(Path.GetDirectoryName(str2), "ENHABRIK.GDB"), false);
                    game.enhatrail = loadmodel(game, Path.Combine(Path.GetDirectoryName(str2), "ENHANER.GDB"), false);
                    if (action == null)
                    {
                        action = delegate (KeyValuePair<string, Material> x)
                        {
                            game.corematerials[x.Key] = x.Value;
                        };
                    }
                    loadmaterials(Path.Combine(str, @"GAMEDATA\COMMON\POWERUP.MDB"), game.GraphicsDevice).ToList<KeyValuePair<string, Material>>().ForEach(action);
                    pwb = new PWB(pwbpath);
                }
            }
            return pwb;
        }

        public static RRB loadRRB(string rrbpath)
        {
            Utils.WriteLine("Loading RRB: " + rrbpath, ConsoleColor.Yellow);
            return new RRB(rrbpath);
        }

        public static RRBFile loadRRBFile(string rrbpath)
        {
            RRBFile file = new RRBFile(loadRRB(rrbpath), rrbpath)
            {
                color = GetRRBColor(rrbpath)
            };
            file.generatePoints();
            return file;
        }

        public static SkyboxView loadSKB(string skbpath)
        {
            Utils.WriteLine("Loading SKB: " + skbpath, ConsoleColor.White);
            return new SkyboxView(skbpath);
        }

        public static SPB loadSPB(string spbpath)
        {
            Utils.WriteLine("Loading SPB: " + spbpath, ConsoleColor.Green);
            return new SPB(spbpath);
        }

        public static CPB loadCPB(string cpbpath)
        {
            Utils.WriteLine("Loading CPB: " + cpbpath, ConsoleColor.Yellow);
            return new CPB(cpbpath);
        }

        public static HZB loadHZB(string hzbpath)
        {
            Utils.WriteLine("Loading HZB: " + hzbpath, ConsoleColor.Red);
            return new HZB(hzbpath);
        }

        public static EMB loadEMB(string embpath)
        {
            Utils.WriteLine("Loading EMB: " + embpath, ConsoleColor.DarkCyan);
            return new EMB(embpath);
        }

        public static EVB loadEVB(string evbpath)
        {
            Utils.WriteLine("Loading EVB: " + evbpath, ConsoleColor.DarkBlue);
            return new EVB(evbpath);
        }

        public static TRB loadTRB(string trbpath)
        {
            Utils.WriteLine("Loading TRB: " + trbpath, ConsoleColor.DarkYellow);
            return new TRB(trbpath);
        }

		public static TGB loadTGB(string tgbpath)
		{
			Utils.WriteLine("Loading TGB: " + tgbpath, ConsoleColor.DarkCyan);
			return new TGB(tgbpath);
		}

        /// <summary>
        /// Resolves a RAB file reference to a real file path.
        /// RAB references may have explicit extensions or need common ones tried.
        /// </summary>
        private static string ResolveRABPath(string directory, string reference, params string[] fallbackExtensions)
        {
            return ResolveRABPath(GetSearchDirectories(directory), reference, fallbackExtensions);
        }

        private static string ResolveRABPath(IEnumerable<string> directories, string reference, params string[] fallbackExtensions)
        {
            if (reference == null)
            {
                return null;
            }

            if (Path.IsPathRooted(reference) && File.Exists(reference))
            {
                return reference;
            }

            string baseName = Path.GetFileNameWithoutExtension(reference);
            foreach (string directory in directories)
            {
                string path = Path.Combine(directory, reference);
                if (File.Exists(path))
                {
                    return path;
                }

                foreach (string ext in fallbackExtensions)
                {
                    path = Path.Combine(directory, baseName + ext);
                    if (File.Exists(path))
                    {
                        return path;
                    }
                }

                foreach (string alias in GetAssetStemAliases(baseName))
                {
                    foreach (string ext in fallbackExtensions)
                    {
                        path = Path.Combine(directory, alias + ext);
                        if (File.Exists(path))
                        {
                            return path;
                        }
                    }
                }
            }

            return null;
        }

        private static IEnumerable<string> GetSearchDirectories(params string[] directories)
        {
            HashSet<string> uniqueDirectories = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
            foreach (string directory in directories)
            {
                if (string.IsNullOrWhiteSpace(directory))
                {
                    continue;
                }

                string fullPath = Path.GetFullPath(directory);
                if (uniqueDirectories.Add(fullPath))
                {
                    yield return fullPath;
                }
            }
        }

        private static IEnumerable<string> GetCollisionSearchDirectories(GameView game, params string[] directories)
        {
            foreach (string directory in GetSearchDirectories(directories))
            {
                yield return directory;
            }

            if (!string.IsNullOrWhiteSpace(game?.gamedir))
            {
                string commonDirectory = Path.Combine(game.gamedir, "GAMEDATA", "COMMON");
                foreach (string directory in GetSearchDirectories(commonDirectory))
                {
                    yield return directory;
                }
            }
        }

        private static IEnumerable<string> GetAssetStemAliases(string stem)
        {
            if (string.IsNullOrWhiteSpace(stem))
            {
                yield break;
            }

            if (string.Equals(stem, "strtlne", StringComparison.InvariantCultureIgnoreCase))
            {
                yield return "startfin";
                yield return "starfin";
                yield break;
            }

            if (string.Equals(stem, "startfin", StringComparison.InvariantCultureIgnoreCase))
            {
                yield return "strtlne";
                yield return "starfin";
                yield break;
            }

            if (string.Equals(stem, "starfin", StringComparison.InvariantCultureIgnoreCase))
            {
                yield return "startfin";
                yield return "strtlne";
            }
        }

        private static bool TryParseNpcRRBFileName(string filepath, out int racerIndex, out int pathIndex)
        {
            Match match = NpcPathFileNameRegex.Match(Path.GetFileName(filepath));
            if (!match.Success)
            {
                racerIndex = 0;
                pathIndex = 0;
                return false;
            }

            racerIndex = int.Parse(match.Groups["racer"].Value, CultureInfo.InvariantCulture);
            pathIndex = int.Parse(match.Groups["path"].Value, CultureInfo.InvariantCulture);
            return true;
        }

        internal static Microsoft.Xna.Framework.Color LightenColor(Microsoft.Xna.Framework.Color color, float amount)
        {
            byte Lighten(byte channel) => (byte)Math.Clamp((int)Math.Round(channel + ((255 - channel) * amount)), 0, 255);
            return new Microsoft.Xna.Framework.Color(Lighten(color.R), Lighten(color.G), Lighten(color.B));
        }

        private static Microsoft.Xna.Framework.Color DarkenColor(Microsoft.Xna.Framework.Color color, float amount)
        {
            byte Darken(byte channel) => (byte)Math.Clamp((int)Math.Round(channel * (1f - amount)), 0, 255);
            return new Microsoft.Xna.Framework.Color(Darken(color.R), Darken(color.G), Darken(color.B));
        }

        internal static Microsoft.Xna.Framework.Color GetNpcBaseColor(int racerIndex)
        {
            switch (racerIndex)
            {
                case 1:
                    return new Microsoft.Xna.Framework.Color(160, 160, 160);

                case 2:
                    return new Microsoft.Xna.Framework.Color(224, 64, 64);

                case 3:
                    return new Microsoft.Xna.Framework.Color(255, 220, 0);

                case 4:
                    return new Microsoft.Xna.Framework.Color(48, 192, 96);

                case 5:
                    return new Microsoft.Xna.Framework.Color(64, 128, 255);
            }
            return Microsoft.Xna.Framework.Color.White;
        }

        private static Microsoft.Xna.Framework.Color GetRRBColor(string rrbpath)
        {
            if (!TryParseNpcRRBFileName(rrbpath, out int racerIndex, out int pathIndex))
            {
                return Microsoft.Xna.Framework.Color.White;
            }

            Microsoft.Xna.Framework.Color baseColor = GetNpcBaseColor(racerIndex);
            switch (pathIndex)
            {
                case 1:
                    return LightenColor(baseColor, 0.35f);

                case 2:
                    return DarkenColor(baseColor, 0.35f);

                default:
                    return baseColor;
            }
        }

        private static IEnumerable<string> GetRABTrackStringValues(RAB_Track track)
        {
            foreach (FieldInfo field in typeof(RAB_Track).GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                if (field.FieldType == typeof(string))
                {
                    string value = field.GetValue(track) as string;
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        yield return value;
                    }
                }
                else if (field.FieldType == typeof(string[]))
                {
                    string[] values = field.GetValue(track) as string[];
                    if (values == null)
                    {
                        continue;
                    }

                    foreach (string value in values)
                    {
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            yield return value;
                        }
                    }
                }
            }
        }

        private static IEnumerable<string> FindNpcRRBPaths(string directory, RAB_Track track)
        {
            HashSet<string> paths = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
            List<string> orderedPaths = new List<string>();

            foreach (string reference in GetRABTrackStringValues(track))
            {
                string resolvedPath = ResolveRABPath(directory, reference, ".RRB");
                if ((resolvedPath != null) &&
                    Path.GetExtension(resolvedPath).Equals(".RRB", StringComparison.InvariantCultureIgnoreCase) &&
                    TryParseNpcRRBFileName(resolvedPath, out int racerIndex, out _) &&
                    (racerIndex >= 1) &&
                    (racerIndex <= 5) &&
                    paths.Add(resolvedPath))
                {
                    orderedPaths.Add(resolvedPath);
                }
            }

            foreach (string path in Directory.EnumerateFiles(directory, "*.RRB"))
            {
                if (TryParseNpcRRBFileName(path, out int racerIndex, out _) &&
                    (racerIndex >= 1) &&
                    (racerIndex <= 5) &&
                    paths.Add(path))
                {
                    orderedPaths.Add(path);
                }
            }

            foreach (string path in orderedPaths
                .OrderBy(path =>
                {
                    TryParseNpcRRBFileName(path, out int racerIndex, out int pathIndex);
                    return racerIndex;
                })
                .ThenBy(path =>
                {
                    TryParseNpcRRBFileName(path, out int racerIndex, out int pathIndex);
                    return pathIndex;
                })
                .ThenBy(path => Path.GetFileName(path), StringComparer.InvariantCultureIgnoreCase))
            {
                yield return path;
            }
        }

        private static void LoadCollisionReference(GameView game, string directory, RAB_Track track,
            IReadOnlyDictionary<string, TMB_Material> surfaces)
        {
            string collisionRef = track.TriggerModelName;
            if (string.IsNullOrWhiteSpace(collisionRef))
            {
                return;
            }

            string[] collisionSearchDirectories = GetCollisionSearchDirectories(game, directory).ToArray();
            string wdbPath = ResolveRABPath(collisionSearchDirectories, collisionRef, ".WDB", ".WDF");
            if (wdbPath != null)
            {
                WDB collisionScene = new WDB(wdbPath);
                string collisionDirectory = Path.GetDirectoryName(wdbPath);
                string[] nestedSearchDirectories = GetCollisionSearchDirectories(game, collisionDirectory, directory).ToArray();
                Dictionary<int, LR1TrackEditor.Model> gdbModels = new Dictionary<int, LR1TrackEditor.Model>();
                Dictionary<string, LR1TrackEditor.Model> cachedModels = new Dictionary<string, LR1TrackEditor.Model>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < (collisionScene.GDBs ?? Array.Empty<string>()).Length; i++)
                {
                    string gdbName = collisionScene.GDBs[i];
                    string gdbPath = ResolveRABPath(nestedSearchDirectories, gdbName, ".GDB");
                    if (gdbPath != null)
                    {
                        if (!cachedModels.TryGetValue(gdbPath, out LR1TrackEditor.Model model))
                            cachedModels[gdbPath] = model = loadmodel(game, gdbPath, false);
                        gdbModels[i] = model;
                    }
                    else if (gdbPath == null)
                    {
                        Utils.WriteLine("Could not resolve collision GDB: " + gdbName + " referenced by " + wdbPath, ConsoleColor.Yellow);
                    }
                }

                HashSet<int> referencedGdbIndices = new HashSet<int>();
                foreach (KeyValuePair<string, WDB_StaticModel> current in collisionScene.StaticModels)
                {
                    if (current.Value?.ModelRef == null || !gdbModels.ContainsKey(current.Value.ModelRef.IndexGDB))
                    {
                        continue;
                    }

                    referencedGdbIndices.Add(current.Value.ModelRef.IndexGDB);
                    game.collisionModels.Add(new CollisionModelInstance
                    {
                        Model = gdbModels[current.Value.ModelRef.IndexGDB],
                        Transform = CreateWorldMatrix(current.Value.Position, current.Value.RotationFwd, current.Value.RotationUp),
                        SourcePath = wdbPath,
                        Role = TrackCollisionDisplay.Classify(track, current.Key, null)
                    });
                }

                for (int i = 0; i < (collisionScene.GDBs ?? Array.Empty<string>()).Length; i++)
                {
                    if (gdbModels.ContainsKey(i) && !referencedGdbIndices.Contains(i))
                    {
                        game.collisionModels.Add(new CollisionModelInstance
                        {
                            Model = gdbModels[i],
                            Transform = Matrix.Identity,
                            SourcePath = wdbPath,
                            Role = TrackCollisionRole.Collision
                        });
                    }
                }

                Dictionary<int, LR1TrackEditor.Model> boundingVolumeModels = new Dictionary<int, LR1TrackEditor.Model>();
                Dictionary<string, string[]> cachedMaterialNames = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                Dictionary<int, string[]> boundingVolumeMaterialNames = new Dictionary<int, string[]>();
                for (int i = 0; i < (collisionScene.BVBs ?? Array.Empty<string>()).Length; i++)
                {
                    string boundingVolumeName = collisionScene.BVBs[i];
                    string boundingVolumePath = ResolveRABPath(nestedSearchDirectories, boundingVolumeName, ".BVB");
                    if (boundingVolumePath != null)
                    {
                        if (!cachedModels.TryGetValue(boundingVolumePath, out LR1TrackEditor.Model model))
                        {
                            cachedModels[boundingVolumePath] = model = LoadBoundingVolume(game, boundingVolumePath, out string[] materialNames);
                            cachedMaterialNames[boundingVolumePath] = materialNames;
                        }
                        boundingVolumeModels[i] = model;
                        boundingVolumeMaterialNames[i] = cachedMaterialNames[boundingVolumePath];
                    }
                    else if (boundingVolumePath == null)
                    {
                        Utils.WriteLine("Could not resolve collision Bounding Volume (.BVB): " + boundingVolumeName + " referenced by " + wdbPath, ConsoleColor.Yellow);
                    }
                }

                HashSet<int> referencedBoundingVolumeIndices = new HashSet<int>();
                foreach (KeyValuePair<string, WDB_BVBModel> current in collisionScene.BVBModels)
                {
                    if (current.Value == null || !boundingVolumeModels.ContainsKey(current.Value.ModelRef))
                    {
                        continue;
                    }

                    referencedBoundingVolumeIndices.Add(current.Value.ModelRef);
                    string[] materialNames = boundingVolumeMaterialNames[current.Value.ModelRef];
                    TrackCollisionRole role = TrackCollisionDisplay.Classify(track, current.Key, materialNames, surfaces);
                    game.collisionModels.Add(new CollisionModelInstance
                    {
                        Model = boundingVolumeModels[current.Value.ModelRef],
                        Transform = CreateWorldMatrix(current.Value.Position, current.Value.RotationFwd, current.Value.RotationUp),
                        SourcePath = wdbPath,
                        Role = role,
                        CheckpointBindings = TrackCollisionDisplay.CheckpointBindings(role, materialNames)
                    });
                }

                for (int i = 0; i < (collisionScene.BVBs ?? Array.Empty<string>()).Length; i++)
                {
                    if (boundingVolumeModels.ContainsKey(i) && !referencedBoundingVolumeIndices.Contains(i))
                    {
                        game.collisionModels.Add(new CollisionModelInstance
                        {
                            Model = boundingVolumeModels[i],
                            Transform = Matrix.Identity,
                            SourcePath = wdbPath,
                            Role = TrackCollisionDisplay.Classify(null, null, boundingVolumeMaterialNames[i], surfaces)
                        });
                    }
                }
                return;
            }
            Utils.WriteLine("Could not resolve collision/trigger WDB: " + collisionRef, ConsoleColor.Yellow);
        }

        public static void ensureGamedir(GameView game, string filepath)
        {
            if (game.gamedir == "")
            {
                game.gamedir = Utils.getGamedir(filepath);
                if (game.gamedir != "")
                {
                    string commonDir = Path.Combine(game.gamedir, "GAMEDATA", "COMMON");
                    string pubricky = Path.Combine(commonDir, "PUBRICKY.GDB");
                    if (File.Exists(pubricky))
                    {
                        Console.WriteLine("Gamedir found at " + game.gamedir);
                        Console.WriteLine("Loading powerup models/textures");
                        game.pupbrick = loadmodel(game, pubricky, false);
                        game.enhabrick = loadmodel(game, Path.Combine(commonDir, "ENHABRIK.GDB"), false);
                        foreach (var kvp in loadmaterials(Path.Combine(commonDir, "POWERUP.MDB"), game.GraphicsDevice))
                        {
                            game.corematerials[kvp.Key] = kvp.Value;
                        }
                    }
                }
            }
        }

        private static void DisposeSceneModels(GameView game)
        {
            foreach (LR1TrackEditor.Model model in game.models.Values)
            {
                model?.vertexbuffer?.Dispose();
                model?.indexbuffer?.Dispose();
            }
        }

        private static void MergeMaterials(GameView game, string mdbPath)
        {
            foreach (KeyValuePair<string, Material> kvp in loadmaterials(mdbPath, game.GraphicsDevice))
            {
                game.materials[kvp.Key] = kvp.Value;
            }
            game.currentmatfile = mdbPath;
        }

        private static void LoadSceneMaterials(GameView game, string wdbPath, bool clearExisting)
        {
            string directory = Path.GetDirectoryName(wdbPath);
            string stem = Path.GetFileNameWithoutExtension(wdbPath);
            string sceneMaterialPath = Path.Combine(directory, stem + ".MDB");
            string sceneTextureDbPath = Path.Combine(directory, stem + ".TDB");
            string combinedMaterialPath = Path.Combine(directory, "COMBINED.MDB");
            string combinedTextureDbPath = Path.Combine(directory, "COMBINED.TDB");

            if (clearExisting)
            {
                game.materials.Clear();
            }

            if (File.Exists(sceneMaterialPath) && File.Exists(sceneTextureDbPath))
            {
                MergeMaterials(game, sceneMaterialPath);
                return;
            }

            if (File.Exists(combinedMaterialPath) && File.Exists(combinedTextureDbPath))
            {
                if (!string.Equals(game.currentmatfile, combinedMaterialPath, StringComparison.InvariantCultureIgnoreCase) || clearExisting)
                {
                    MergeMaterials(game, combinedMaterialPath);
                }
            }
        }

        private static List<LoadedMabDefinition> LoadSceneMabs(string wdbPath, WDB scene)
        {
            List<LoadedMabDefinition> loadedMabs = new List<LoadedMabDefinition>();
            if (scene?.MABs == null || scene.MABs.Length == 0)
            {
                return loadedMabs;
            }

            string directory = Path.GetDirectoryName(wdbPath);
            foreach (string mabRef in scene.MABs)
            {
                string mabPath = ResolveRABPath(directory, mabRef, ".MAB", ".MAF");
                if (mabPath == null)
                {
                    continue;
                }

                loadedMabs.AddRange(LoadMabsFromPaths(new[] { mabPath }));
            }

            return loadedMabs;
        }

        private static List<LoadedMabDefinition> LoadMabsFromPaths(IEnumerable<string> mabPaths)
        {
            List<LoadedMabDefinition> loadedMabs = new List<LoadedMabDefinition>();
            foreach (string mabPath in mabPaths.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.InvariantCultureIgnoreCase))
            {
                try
                {
                    Utils.WriteLine("Loading MAB: " + mabPath, ConsoleColor.DarkGreen);
                    MAB mab = new MAB(mabPath);
                    LoadedMabDefinition loaded = new LoadedMabDefinition
                    {
                        SourcePath = mabPath,
                        DisplayName = Path.GetFileNameWithoutExtension(mabPath)
                    };

                    MAB_MaterialFrame[] materialFrames = mab.MaterialFrames ?? Array.Empty<MAB_MaterialFrame>();
                    MAB_Animation[] animations = mab.Animations ?? Array.Empty<MAB_Animation>();
                    for (int animationIndex = 0; animationIndex < animations.Length; animationIndex++)
                    {
                        MAB_Animation sourceAnimation = animations[animationIndex];
                        MabAnimationDefinition animation = new MabAnimationDefinition
                        {
                            Id = loaded.DisplayName + "@Animation" + animationIndex.ToString(CultureInfo.InvariantCulture),
                            DisplayName = loaded.DisplayName + " Animation " + animationIndex.ToString(CultureInfo.InvariantCulture),
                            SourceName = loaded.DisplayName,
                            SourceIndex = animationIndex,
                            Speed = sourceAnimation?.Speed ?? 0,
                            LogicalFrameCount = Math.Max(sourceAnimation?.Frames ?? 0, 1)
                        };

                        if (sourceAnimation != null)
                        {
                            for (int sequenceIndex = 0; sequenceIndex < sourceAnimation.AnimationLength; sequenceIndex++)
                            {
                                int sourceFrameIndex = sourceAnimation.AnimationOffset + sequenceIndex;
                                if (sourceFrameIndex < 0 || sourceFrameIndex >= materialFrames.Length)
                                {
                                    continue;
                                }

                                MAB_MaterialFrame sourceFrame = materialFrames[sourceFrameIndex];
                                if (sourceFrame == null)
                                {
                                    continue;
                                }

                                MabFrameDefinition frame = new MabFrameDefinition
                                {
                                    MaterialName = sourceFrame.Material ?? string.Empty,
                                    FrameIndex = sourceFrame.Frame
                                };
                                animation.SequenceFrames.Add(frame);
                                if (!string.IsNullOrWhiteSpace(frame.MaterialName))
                                {
                                    animation.ReferencedMaterials.Add(frame.MaterialName);
                                }
                            }
                        }

                        loaded.Animations.Add(animation);
                    }

                    loadedMabs.Add(loaded);
                }
                catch (Exception ex)
                {
                    Utils.WriteLine("Failed to load MAB: " + ex.Message, ConsoleColor.Red);
                }
            }

            return loadedMabs;
        }

        private static List<LoadedAdbDefinition> LoadSceneAdbs(string wdbPath, WDB scene)
        {
            List<LoadedAdbDefinition> loadedAdbs = new List<LoadedAdbDefinition>();
            if (scene?.ADBs == null || scene.ADBs.Length == 0)
            {
                return loadedAdbs;
            }

            for (int i = 0; i < scene.ADBs.Length; i++)
            {
                loadedAdbs.Add(null);
            }

            string directory = Path.GetDirectoryName(wdbPath);
            for (int adbIndex = 0; adbIndex < scene.ADBs.Length; adbIndex++)
            {
                string adbRef = scene.ADBs[adbIndex];
                string adbPath = ResolveRABPath(directory, adbRef, ".ADB", ".ADF");
                if (adbPath == null)
                {
                    continue;
                }

                try
                {
                    Utils.WriteLine("Loading ADB: " + adbPath, ConsoleColor.DarkYellow);
                    ADB adb = new ADB(adbPath);
                    LoadedAdbDefinition loaded = new LoadedAdbDefinition
                    {
                        SourcePath = adbPath,
                        DisplayName = Path.GetFileNameWithoutExtension(adbPath),
                        Source = adb
                    };

                    int animationIndex = 0;
                    foreach (KeyValuePair<string, ADB_Meta> current in adb.Parts ?? new Dictionary<string, ADB_Meta>())
                    {
                        loaded.Animations.Add(new AdbAnimationDefinition
                        {
                            Id = loaded.DisplayName + "@Animation" + animationIndex.ToString(CultureInfo.InvariantCulture),
                            DisplayName = loaded.DisplayName + " :: " + current.Key,
                            SourceName = loaded.DisplayName,
                            AnimationName = current.Key,
                            SourceIndex = animationIndex,
                            Meta = current.Value,
                            SourceDefinition = loaded
                        });
                        animationIndex++;
                    }

                    loadedAdbs[adbIndex] = loaded;
                }
                catch (Exception ex)
                {
                    Utils.WriteLine("Failed to load ADB: " + ex.Message, ConsoleColor.Red);
                }
            }

            return loadedAdbs;
        }

        private static List<LoadedSdbDefinition> LoadSceneSdbs(string wdbPath, WDB scene)
        {
            List<LoadedSdbDefinition> loadedSdbs = new List<LoadedSdbDefinition>();
            if (scene?.SDBs == null || scene.SDBs.Length == 0)
            {
                return loadedSdbs;
            }

            for (int i = 0; i < scene.SDBs.Length; i++)
            {
                loadedSdbs.Add(null);
            }

            string directory = Path.GetDirectoryName(wdbPath);
            for (int sdbIndex = 0; sdbIndex < scene.SDBs.Length; sdbIndex++)
            {
                string sdbRef = scene.SDBs[sdbIndex];
                string sdbPath = ResolveRABPath(directory, sdbRef, ".SDB");
                if (sdbPath == null)
                {
                    continue;
                }

                try
                {
                    Utils.WriteLine("Loading SDB: " + sdbPath, ConsoleColor.DarkYellow);
                    loadedSdbs[sdbIndex] = new LoadedSdbDefinition
                    {
                        SourcePath = sdbPath,
                        DisplayName = Path.GetFileNameWithoutExtension(sdbPath),
                        Source = new SDB(sdbPath)
                    };
                }
                catch (Exception ex)
                {
                    Utils.WriteLine("Failed to load SDB: " + ex.Message, ConsoleColor.Red);
                }
            }

            return loadedSdbs;
        }

        private static LoadedEmitterDefinition LoadEmitterDefinition(GameView game, string embPath, EMB emb = null)
        {
            emb ??= loadEMB(embPath);
            LoadedEmitterDefinition loaded = new LoadedEmitterDefinition
            {
                SourcePath = embPath,
                DisplayName = Path.GetFileNameWithoutExtension(embPath),
                Source = emb
            };

            string directory = Path.GetDirectoryName(embPath);
            IEnumerable<string> mdbCandidates = Directory.Exists(directory)
                ? Directory.GetFiles(directory, "EMIT*.MDB", SearchOption.TopDirectoryOnly)
                : Array.Empty<string>();
            foreach (string mdbPath in mdbCandidates.Distinct(StringComparer.InvariantCultureIgnoreCase))
            {
                try
                {
                    foreach (KeyValuePair<string, Material> materialEntry in loadmaterials(mdbPath, game.GraphicsDevice))
                    {
                        if (!loaded.Materials.ContainsKey(materialEntry.Key))
                        {
                            loaded.Materials[materialEntry.Key] = materialEntry.Value;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Utils.WriteLine("Failed to load emitter MDB: " + ex.Message, ConsoleColor.Red);
                }
            }

            IEnumerable<string> mabCandidates = Directory.Exists(directory)
                ? Directory.GetFiles(directory, "EMIT*.MAB", SearchOption.TopDirectoryOnly)
                : Array.Empty<string>();
            loaded.MaterialAnimations.AddRange(LoadMabsFromPaths(mabCandidates));
            return loaded;
        }

        private static HashSet<string> GetReferencedEmitterNames(EVB evb)
        {
            HashSet<string> output = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
            foreach (EVB_ParticleResource particle in evb?.Particles ?? new List<EVB_ParticleResource>())
            {
                if (particle != null && !string.IsNullOrWhiteSpace(particle.ParticleName))
                {
                    output.Add(particle.ParticleName.Trim());
                }
            }
            return output;
        }

        private static bool IsDirectoryPath(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            {
                return false;
            }

            return string.Equals(
                Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.InvariantCultureIgnoreCase);
        }

        private static IEnumerable<string> GetAdditionalSceneReferences(RAB_Track track)
        {
            if (!string.IsNullOrWhiteSpace(track.BackgroundScene))
            {
                yield return track.BackgroundScene;
            }

            if (!string.IsNullOrWhiteSpace(track.ProjectedShadowScene))
            {
                yield return track.ProjectedShadowScene;
            }

            if (!string.IsNullOrWhiteSpace(track.BlendedScene))
            {
                yield return track.BlendedScene;
            }

            if (!string.IsNullOrWhiteSpace(track.GlobalWdfRef))
            {
                yield return track.GlobalWdfRef;
            }

            if (!string.IsNullOrWhiteSpace(track.LocalWdfRef))
            {
                yield return track.LocalWdfRef;
            }
        }

        public static void loadRAB(GameView game, string rabpath)
        {
            Utils.WriteLine("Loading RAB: " + rabpath, ConsoleColor.White);
            RAB rab;
            try
            {
                game.sceneDocument = TrackSceneDocument.Open(rabpath);
                game.sceneRenderData = TrackRenderData.FromScene(game.sceneDocument.Scene);
                game.cameraPaths = game.sceneDocument.Scene.Paths
                    .Where(path => path.Metadata.TryGetValue("Kind", out string kind) && kind == "FlyInCamera")
                    .Select(path => new CameraPathEntry(path.Name, path.Nodes.Select(node => node.Position)) { Visible = !Settings.IsFirstLaunch }).ToArray();
                rab = game.sceneDocument.Header;
                Utils.WriteLine(
                    "Headless scene: " + game.sceneRenderData.Meshes.Count + " meshes, " +
                    game.sceneRenderData.Objects.Count + " objects, " +
                    game.sceneRenderData.Billboards.Count + " billboards, " +
                    game.sceneDocument.Assets.Count + " classified assets.",
                    ConsoleColor.DarkCyan);
            }
            catch (Exception ex)
            {
                game.sceneDocument = null;
                game.cameraPaths = Array.Empty<CameraPathEntry>();
                game.sceneRenderData = null;
                Utils.WriteLine("Headless scene assembly failed; native RAB view remains available: " + ex.Message, ConsoleColor.Red);
                rab = new RAB(rabpath);
            }
            game.rab = rab;
            game.currentRABfile = rabpath;

            string dir = Path.GetDirectoryName(rabpath);
            string gamedir = Utils.getGamedir(rabpath);
            string commonDir = (gamedir != "") ? Path.Combine(gamedir, "GAMEDATA", "COMMON") : null;
            RAB_Track track = rab.Track;
            // Load materials and WDB scene
            if (track.TrackScene != null)
            {
                string wdbPath = ResolveRABPath(dir, track.TrackScene, ".WDB", ".WDF");
                if (wdbPath != null)
                {
                    try
                    {
                        LoadSceneMaterials(game, wdbPath, true);
                        game.wdb = loadWDB(game, wdbPath, true);
                        game.currentWDBfile = wdbPath;
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load WDB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

            HashSet<string> loadedScenePaths = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
            if (!string.IsNullOrWhiteSpace(game.currentWDBfile))
            {
                loadedScenePaths.Add(game.currentWDBfile);
            }

            foreach (string sceneReference in GetAdditionalSceneReferences(track))
            {
                string extraWdbPath = ResolveRABPath(dir, sceneReference, ".WDB", ".WDF");
                if (extraWdbPath == null || !loadedScenePaths.Add(extraWdbPath))
                {
                    continue;
                }

                try
                {
                    LoadSceneMaterials(game, extraWdbPath, false);
                    game.extraWdbScenes.Add(loadWDB(game, extraWdbPath, false));
                }
                catch (Exception ex)
                {
                    Utils.WriteLine("Failed to load extra WDB scene: " + ex.Message, ConsoleColor.Red);
                }
            }

            // The RAB names one WDB and separate bounded-entity roles within it.
            if (!string.IsNullOrWhiteSpace(track.TriggerModelName))
            {
                IReadOnlyDictionary<string, TMB_Material> surfaces = null;
                string surfacePath = ResolveRABPath(dir, track.SurfaceFileName, ".TMB");
                if (surfacePath != null)
                {
                    try
                    {
                        surfaces = new Dictionary<string, TMB_Material>(new TMB(surfacePath).Materials, StringComparer.OrdinalIgnoreCase);
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Could not load surface metadata for collision display: " + ex.Message, ConsoleColor.Yellow);
                    }
                }
                try
                {
                    LoadCollisionReference(game, dir, track, surfaces);
                }
                catch (Exception ex)
                {
                    Utils.WriteLine("Failed to load collision/trigger geometry: " + ex.Message, ConsoleColor.Red);
                }

                Utils.WriteLine("Loaded Bounding Volumes: " + game.collisionModels.Count.ToString(CultureInfo.InvariantCulture), ConsoleColor.DarkYellow);
                if (game.collisionModels.Count > 0 && !Settings.IsFirstLaunch)
                {
                    game.form.CollisionGeometryVisible = true;
                }
            }
            // Load skybox
            if (track.SkyBoxFile != null)
            {
                string skbPath = ResolveRABPath(dir, track.SkyBoxFile, ".SKB");
                if (skbPath != null)
                {
                    try
                    {
                        game.skb = loadSKB(skbPath);
                        game.currentSKBfile = skbPath;
                        SKB_Gradient gradient = game.skb.GetState(game.skb.InitialState);
                        game.skbmesh = Utils.GenerateSKBMesh(
                            new Microsoft.Xna.Framework.Color(gradient.TopColor.R, gradient.TopColor.G, gradient.TopColor.B),
                            new Microsoft.Xna.Framework.Color(gradient.MiddleColor.R, gradient.MiddleColor.G, gradient.MiddleColor.B),
                            new Microsoft.Xna.Framework.Color(gradient.BottomColor.R, gradient.BottomColor.G, gradient.BottomColor.B),
                            game.skb.HeightOffset);
                        game.form.refreshSKB();
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load SKB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

            // Load powerups (need core models first)
            if (track.PowerupFiles != null && track.PowerupFiles.Length > 0)
            {
                string pwbPath = ResolveRABPath(dir, track.PowerupFiles[0], ".PWB", ".PWF");
                if (pwbPath != null)
                {
                    try
                    {
                        game.pwb = loadPWB(game, pwbPath);
                        if (game.pwb != null)
                        {
                            game.form.PWBToolStripItemChecked = true;
                            game.form.refreshPWB(false);
                        }
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load PWB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

            // Load start positions
            if (track.StartPosFile != null)
            {
                string spbPath = ResolveRABPath(dir, track.StartPosFile, ".SPB", ".SPF");
                if (spbPath != null)
                {
                    try
                    {
                        game.spb = loadSPB(spbPath);
                        game.currentSPBfile = spbPath;
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load SPB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

            // Load checkpoints
            if (track.CheckpointFiles != null && track.CheckpointFiles.Length > 0)
            {
                string cpbPath = ResolveRABPath(dir, track.CheckpointFiles[0], ".CPB", ".CPF");
                if (cpbPath != null)
                {
                    try
                    {
                        game.cpb = loadCPB(cpbPath);
                        game.currentCPBfile = cpbPath;
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load CPB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

            // Load hazards
            if (track.HazardFile != null)
            {
                string hzbPath = ResolveRABPath(dir, track.HazardFile, ".HZB", ".HZF");
                if (hzbPath != null)
                {
                    try
                    {
                        game.hzb = loadHZB(hzbPath);
                        game.currentHZBfile = hzbPath;
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load HZB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

            game.environmentTriggerFile = null;
            game.mainTriggerFile = null;
            game.currentEnvironmentTriggerPath = string.Empty;
            game.currentMainTriggerPath = string.Empty;
			game.targetPointFile = null;
			game.currentTargetPointPath = string.Empty;
            if (track.EnvironmentTriggerFileRef != null)
            {
                string environmentTriggerPath = ResolveRABPath(dir, track.EnvironmentTriggerFileRef, ".TRB", ".TRG");
                if (environmentTriggerPath != null)
                {
                    try
                    {
                        game.environmentTriggerFile = loadTRB(environmentTriggerPath);
                        game.currentEnvironmentTriggerPath = environmentTriggerPath;
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load environment TRB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

            if (track.MainTriggerFileRef != null)
            {
                string mainTriggerPath = ResolveRABPath(dir, track.MainTriggerFileRef, ".TRB", ".TRG");
                if (mainTriggerPath != null)
                {
                    try
                    {
                        game.mainTriggerFile = loadTRB(mainTriggerPath);
                        game.currentMainTriggerPath = mainTriggerPath;
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load main TRB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

			if (track.TrackGameplayRef != null)
			{
				string targetPointPath = ResolveRABPath(dir, track.TrackGameplayRef, ".TGB", ".TGF");
				if (targetPointPath != null)
				{
					try
					{
						game.targetPointFile = loadTGB(targetPointPath);
						game.currentTargetPointPath = targetPointPath;
					}
					catch (Exception ex)
					{
						Utils.WriteLine("Failed to load TGB target points: " + ex.Message, ConsoleColor.Red);
					}
				}
			}

            game.evb = null;
            string evbPath = null;
            if (track.EventScriptFile != null)
            {
                evbPath = ResolveRABPath(dir, track.EventScriptFile, ".EVB", ".EVT");
                if (evbPath != null)
                {
                    try
                    {
                        game.evb = loadEVB(evbPath);
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load EVB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

            PopulateGameplaySoundRelationships(game, track, dir, commonDir, evbPath);

            // Load emitters
            game.embs.Clear();
            game.emitterDefinitions.Clear();
            if (track.EmitterFiles != null)
            {
                List<KeyValuePair<string, EMB>> emitterBanks = new List<KeyValuePair<string, EMB>>();
                HashSet<string> loadedEmitterPaths = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
                foreach (string emRef in track.EmitterFiles)
                {
                    if (string.IsNullOrWhiteSpace(emRef)) continue;
                    // Track-specific emitters are in level dir, global ones in COMMON
                    string embPath = ResolveRABPath(dir, emRef, ".EMB", ".EMT");
                    if (embPath == null && commonDir != null)
                    {
                        embPath = ResolveRABPath(commonDir, emRef, ".EMB", ".EMT");
                    }
                    if (embPath != null && loadedEmitterPaths.Add(Path.GetFullPath(embPath)))
                    {
                        try
                        {
                            emitterBanks.Add(new KeyValuePair<string, EMB>(embPath, loadEMB(embPath)));
                        }
                        catch (Exception ex)
                        {
                            Utils.WriteLine("Failed to load EMB: " + ex.Message, ConsoleColor.Red);
                        }
                    }
                }

                HashSet<string> referencedEmitterNames = GetReferencedEmitterNames(game.evb);
                HashSet<string> trackEmitterNames = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
                foreach (KeyValuePair<string, EMB> bank in emitterBanks)
                {
                    if (IsDirectoryPath(Path.GetDirectoryName(bank.Key), commonDir) || bank.Value?.Emitters == null)
                    {
                        continue;
                    }

                    foreach (string emitterName in bank.Value.Emitters.Keys)
                    {
                        trackEmitterNames.Add(emitterName);
                    }
                }

                foreach (KeyValuePair<string, EMB> bank in emitterBanks)
                {
                    EMB emb = bank.Value;
                    if (IsDirectoryPath(Path.GetDirectoryName(bank.Key), commonDir))
                    {
                        Dictionary<string, EMB_Emitter> selectedDefinitions = new Dictionary<string, EMB_Emitter>(StringComparer.InvariantCultureIgnoreCase);
                        foreach (KeyValuePair<string, EMB_Emitter> definition in emb.Emitters)
                        {
                            if (referencedEmitterNames.Contains(definition.Key) && !trackEmitterNames.Contains(definition.Key))
                            {
                                selectedDefinitions.Add(definition.Key, definition.Value);
                            }
                        }

                        // COMMON/EMITTER.EMB is a definition bank. Do not add its
                        // generic templates unless the track EVB explicitly names one.
                        if (selectedDefinitions.Count == 0)
                        {
                            continue;
                        }
                        emb.Emitters = selectedDefinitions;
                    }

                    try
                    {
                        LoadedEmitterDefinition emitterDefinition = LoadEmitterDefinition(game, bank.Key, emb);
                        if (emitterDefinition?.Source != null)
                        {
                            game.embs.Add(emitterDefinition.Source);
                            game.emitterDefinitions.Add(emitterDefinition);
                        }
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load EMB: " + ex.Message, ConsoleColor.Red);
                    }
                }
            }

            int importedNpcPaths = 0;
            foreach (string rrbPath in FindNpcRRBPaths(dir, track))
                {
                    if (game.rrbs.Any(x => string.Equals(x.filepath, rrbPath, StringComparison.InvariantCultureIgnoreCase)))
                    {
                        continue;
                    }

                    try
                    {
                        game.rrbs.Add(loadRRBFile(rrbPath));
                        importedNpcPaths++;
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load NPC RRB: " + ex.Message, ConsoleColor.Red);
                    }
            }

            if (importedNpcPaths > 0)
            {
                Utils.WriteLine("Loaded Racer Route Records: " + importedNpcPaths, ConsoleColor.Yellow);
            }

            game.form.refreshRRB();
            game.form.refreshTRB();
            game.form.refreshAssets();
            game.form.refreshRaceInspection();
            game.form.SetLoadedCourse(rabpath);
        }

        private static void PopulateGameplaySoundRelationships(GameView game, RAB_Track track, string trackDirectory, string commonDirectory, string evbPath)
        {
            if (game?.sceneDocument?.Scene == null || game.evb == null) return;
            SBK common = LoadOptionalSoundBank(trackDirectory, commonDirectory, track.CommonSoundsFile);
            SBK ambient = LoadOptionalSoundBank(trackDirectory, commonDirectory, track.SoundListFile);
            GameplaySoundRelationships.Populate(game.sceneDocument.Scene, game.evb, common, ambient, evbPath);
        }

        private static SBK LoadOptionalSoundBank(string trackDirectory, string commonDirectory, string reference)
        {
            if (string.IsNullOrWhiteSpace(reference)) return null;
            string path = ResolveRABPath(GetSearchDirectories(trackDirectory, commonDirectory), reference, ".SBK");
            if (path == null) return null;
            try
            {
                return new SBK(path);
            }
            catch (Exception ex)
            {
                Utils.WriteLine("Failed to load sound bank " + path + ": " + ex.Message, ConsoleColor.Yellow);
                return null;
            }
        }

        public static WDB loadWDB(GameView game, string wdbpath, bool clearExistingModels = true)
        {
            WDB wdb = new WDB(wdbpath);
            Utils.WriteLine("Loading WDB: " + wdbpath, ConsoleColor.Magenta);
            if (clearExistingModels)
            {
                DisposeSceneModels(game);
                game.models.Clear();
            }
            string directoryName = Path.GetDirectoryName(wdbpath);
            Utils.WriteLine("WDB GDBs[" + wdb.GDBs.Length + "]: " + string.Join(", ", wdb.GDBs), ConsoleColor.Magenta);
            Utils.WriteLine("WDB GDB2s[" + wdb.GDB2s.Length + "]: " + string.Join(", ", wdb.GDB2s), ConsoleColor.Magenta);
            foreach (string str2 in wdb.GDBs)
            {
                if (!game.models.ContainsKey(str2))
                {
                    game.models[str2] = loadmodel(game, Path.Combine(directoryName, str2 + ".gdb"), false);
                }
            }
            foreach (string str2 in wdb.GDB2s)
            {
                if (!game.models.ContainsKey(str2))
                {
                    game.models[str2] = loadmodel(game, Path.Combine(directoryName, str2 + ".gdb"), false);
                }
            }
            foreach (var kvp in wdb.StaticModels)
            {
                string refGdb = (kvp.Value.ModelRef != null && kvp.Value.ModelRef.IndexGDB >= 0 && kvp.Value.ModelRef.IndexGDB < wdb.GDBs.Length)
                    ? wdb.GDBs[kvp.Value.ModelRef.IndexGDB] : "null";
                Utils.WriteLine("  Static: " + kvp.Key + " -> GDB index " + (kvp.Value.ModelRef?.IndexGDB.ToString() ?? "null") + " = " + refGdb, ConsoleColor.DarkMagenta);
            }
            foreach (var kvp in wdb.BDBModels)
            {
                string refGdb = (kvp.Value.ModelRef != null && kvp.Value.ModelRef.IndexGDB >= 0 && kvp.Value.ModelRef.IndexGDB < wdb.GDBs.Length)
                    ? wdb.GDBs[kvp.Value.ModelRef.IndexGDB] : "null";
                string refBdb = (kvp.Value.ModelRef != null && kvp.Value.ModelRef.IndexBDB >= 0 && kvp.Value.ModelRef.IndexBDB < wdb.BDBs.Length)
                    ? wdb.BDBs[kvp.Value.ModelRef.IndexBDB] : "null";
                Utils.WriteLine("  BDB: " + kvp.Key + " -> GDB index " + (kvp.Value.ModelRef?.IndexGDB.ToString() ?? "null") + " = " + refGdb + ", BDB = " + refBdb, ConsoleColor.DarkMagenta);
            }
            game.RegisterSceneResources(wdb, wdbpath, LoadSceneMabs(wdbpath, wdb), LoadSceneAdbs(wdbpath, wdb), LoadSceneSdbs(wdbpath, wdb), clearExistingModels);
            return wdb;
        }

        private static VertexPTC[] toPTCarray(List<GDB_Vertex_Color> input)
        {
            VertexPTC[] xptcArray = new VertexPTC[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                xptcArray[i] = new VertexPTC(input[i].Position.toXNAVector(), input[i].TexCoords.toXNAVector(), new Microsoft.Xna.Framework.Color(input[i].Color.R, input[i].Color.G, input[i].Color.B, input[i].Color.A));
            }
            return xptcArray;
        }

        private static VertexPTN[] toPTNarray(List<GDB_Vertex_Normal> input)
        {
            VertexPTN[] xptnArray = new VertexPTN[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                xptnArray[i] = new VertexPTN(input[i].Position.toXNAVector(), input[i].TexCoords.toXNAVector(), input[i].Normal.toXNAVector());
            }
            return xptnArray;
        }

        public class Block
        {
            public ushort materialid;
            public ushort boneid;
            public byte vertexoffset;
            public ushort vertexstart;
            public ushort vertexlength;
            public ushort indexstart;
            public ushort indexlength;

            public Block(ushort matid, ushort boneid, byte vertexoffset, ushort vstart, ushort vlength, ushort istart, ushort ilength)
            {
                this.materialid = matid;
                this.boneid = boneid;
                this.vertexoffset = vertexoffset;
                this.vertexstart = vstart;
                this.vertexlength = vlength;
                this.indexstart = istart;
                this.indexlength = ilength;
            }

            public override string ToString()
            {
                string[] strArray = new string[] { this.materialid.ToString(), this.boneid.ToString(), this.vertexoffset.ToString(), this.vertexstart.ToString(), this.vertexlength.ToString(), this.indexstart.ToString(), this.indexlength.ToString(), "" };
                return string.Join(Environment.NewLine, strArray);
            }
        }
    }
}
