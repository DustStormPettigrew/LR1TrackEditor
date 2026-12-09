using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LR1TrackEditor
{
    public static class ViewportScreenshot
    {
        public static byte[] Capture(GraphicsDevice device)
        {
            // Called on the render thread after drawing and before presenting the backbuffer.
            Rectangle bounds = device.Viewport.Bounds;
            var pixels = new Color[checked(bounds.Width * bounds.Height)];
            device.GetBackBufferData(bounds, pixels, 0, pixels.Length);
            using var texture = new Texture2D(device, bounds.Width, bounds.Height, false, device.PresentationParameters.BackBufferFormat);
            texture.SetData(pixels);
            using var stream = new MemoryStream();
            texture.SaveAsPng(stream, bounds.Width, bounds.Height);
            return stream.ToArray();
        }

        public static string Save(byte[] png, string coursePath)
        {
            string directory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrWhiteSpace(directory))
                directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
            Directory.CreateDirectory(directory);
            string course = string.IsNullOrWhiteSpace(coursePath) ? "Viewport" : Path.GetFileNameWithoutExtension(coursePath);
            char[] invalid = Path.GetInvalidFileNameChars();
            course = new string(course.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
            string path = Path.Combine(directory, "LR1TrackEditor-" + course + "-"
                + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                stream.Write(png);
            return path;
        }
    }
}
