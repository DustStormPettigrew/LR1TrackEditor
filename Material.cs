namespace LR1TrackEditor
{
    using Microsoft.Xna.Framework;
    using Microsoft.Xna.Framework.Graphics;
    using System;
    using System.Collections.Generic;
    using LibLR1;

    public class Material
    {
        public Texture2D texture;
        public Color diffusecolor = Color.White;
        public Color ambientcolor = Color.White;
        public byte alpha = 0xff;
        public bool semitransparent = false;
        public bool textureAlphaKnown;
        public bool hasFractionalTextureAlpha;
        public bool flipTextureVertically;
        public bool vertexAlphaEnabled = true;
        public MDB_BlendFactor? sourceBlend;
        public MDB_BlendFactor? destinationBlend;
        public string name = string.Empty;
        public string textureName = string.Empty;
        public string textureDirectory = string.Empty;
        public bool hasTransparentColor = false;
        public Microsoft.Xna.Framework.Color transparentColor = Microsoft.Xna.Framework.Color.Transparent;
        public Dictionary<int, Texture2D> animationFrameTextures = new Dictionary<int, Texture2D>();

        public static Material FromNative(string name, MDB_Material source, TDB_Texture texture = null)
        {
            // Matched GolMaterialLibrary::Load (GOLDP 0x10026270): the
            // transparency variants set constant alpha; Blend selects factors.
            return new Material
            {
                name = name,
                textureName = source.TextureName ?? string.Empty,
                alpha = (byte)Math.Clamp(source.Int50 ?? source.Int4F ?? source.Int4E ?? source.Int4D ?? source.Alpha ?? 255, 0, 255),
                sourceBlend = source.Blend?.SourceFactor,
                destinationBlend = source.Blend?.DestinationFactor,
                vertexAlphaEnabled = source.Blend != null,
                flipTextureVertically = texture?.FlipVertical ?? false,
                hasTransparentColor = texture?.HasChromaKey == true,
                transparentColor = texture?.ChromaKey == null ? Color.Transparent
                    : new Color(texture.ChromaKey.R, texture.ChromaKey.G, texture.ChromaKey.B),
                ambientcolor = source.AmbientColor == null ? Color.White
                    : new Color(source.AmbientColor.R, source.AmbientColor.G, source.AmbientColor.B, source.AmbientColor.A),
                diffusecolor = source.DiffuseColor == null ? Color.White
                    : new Color(source.DiffuseColor.R, source.DiffuseColor.G, source.DiffuseColor.B, source.DiffuseColor.A)
            };
        }

        public Material CloneWithTexture(Texture2D overrideTexture)
        {
            return new Material
            {
                texture = overrideTexture,
                diffusecolor = this.diffusecolor,
                ambientcolor = this.ambientcolor,
                alpha = this.alpha,
                semitransparent = this.semitransparent,
                textureAlphaKnown = this.textureAlphaKnown,
                hasFractionalTextureAlpha = this.hasFractionalTextureAlpha,
                flipTextureVertically = this.flipTextureVertically,
                sourceBlend = this.sourceBlend,
                destinationBlend = this.destinationBlend,
                vertexAlphaEnabled = this.vertexAlphaEnabled,
                name = this.name,
                textureName = this.textureName,
                textureDirectory = this.textureDirectory,
                hasTransparentColor = this.hasTransparentColor,
                transparentColor = this.transparentColor,
                animationFrameTextures = this.animationFrameTextures
            };
        }
    }
}

