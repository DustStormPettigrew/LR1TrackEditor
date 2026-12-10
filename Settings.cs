namespace LR1TrackEditor
{
    using System;
    using System.Globalization;
    using System.IO;
    using System.Xml.Linq;
    using Microsoft.Xna.Framework;

    internal sealed class Settings
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        private static readonly string SettingsPath = Path.Combine(AppContext.BaseDirectory, "LR1TrackEditor.settings.xml");
        public static bool IsFirstLaunch { get; } = !File.Exists(SettingsPath);
        private static readonly Settings defaultInstance = Load();

        private Settings()
        {
        }

        public static Settings Default => defaultInstance;

        public bool doTextures { get; set; } = true;
        public bool doTextureTransparency { get; set; } = true;
        public float FoV { get; set; } = 60;
        public float RenderDistance { get; set; } = 1000;
        public float FlySpeed { get; set; } = 2;
        public bool doVertexColors { get; set; } = true;
        public string BackgroundColorRgb { get; set; } = "100,149,237";
        public bool doSkybox { get; set; } = true;
        public bool AutoloadPowerup { get; set; }
        public bool AutoloadObject { get; set; }
        public bool ShowConsole { get; set; } = true;
        public bool GhostPlacing { get; set; } = true;
        public bool NeedsUpdate { get; set; } = true;
        public string WindowSize { get; set; } = "1084,637";

        // Retained for compatibility with older callers. It is not currently used.
        public string Setting { get; set; } = string.Empty;

        public Color BackgroundXnaColor
        {
            get
            {
                string raw = BackgroundColorRgb ?? "100,149,237";
                string[] parts = raw.Split(',');
                if (parts.Length == 3 &&
                    byte.TryParse(parts[0].Trim(), out byte r) &&
                    byte.TryParse(parts[1].Trim(), out byte g) &&
                    byte.TryParse(parts[2].Trim(), out byte b))
                {
                    return new Color(r, g, b);
                }
                return Color.CornflowerBlue;
            }
            set => BackgroundColorRgb = value.R.ToString(Ci) + "," + value.G.ToString(Ci) + "," + value.B.ToString(Ci);
        }

        public (int Width, int Height) GetWindowSize()
        {
            string raw = WindowSize ?? "1084,637";
            string[] parts = raw.Split(',');
            if (parts.Length == 2 &&
                int.TryParse(parts[0].Trim(), out int w) &&
                int.TryParse(parts[1].Trim(), out int h) &&
                w > 0 && h > 0)
            {
                return (w, h);
            }
            return (1084, 637);
        }

        public void SetWindowSize(int width, int height)
        {
            WindowSize = width.ToString(Ci) + "," + height.ToString(Ci);
        }

        // Kept as a migration hook for the existing startup call. The explicit file
        // is version-independent, so no provider upgrade is required.
        public void Upgrade()
        {
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            string temporaryPath = SettingsPath + ".tmp";
            XDocument document = new XDocument(
                new XElement("settings",
                    Value("doTextures", doTextures),
                    Value("doTextureTransparency", doTextureTransparency),
                    Value("FoV", FoV),
                    Value("RenderDistance", RenderDistance),
                    Value("FlySpeed", FlySpeed),
                    Value("doVertexColors", doVertexColors),
                    Value("BackgroundColorRgb", BackgroundColorRgb),
                    Value("doSkybox", doSkybox),
                    Value("AutoloadPowerup", AutoloadPowerup),
                    Value("AutoloadObject", AutoloadObject),
                    Value("ShowConsole", ShowConsole),
                    Value("GhostPlacing", GhostPlacing),
                    Value("NeedsUpdate", NeedsUpdate),
                    Value("WindowSize", WindowSize),
                    Value("Setting", Setting)));
            document.Save(temporaryPath);
            File.Move(temporaryPath, SettingsPath, true);
        }

        private static XElement Value<T>(string name, T value) =>
            new XElement(name, Convert.ToString(value, Ci));

        private static Settings Load()
        {
            Settings settings = new Settings();
            if (!File.Exists(SettingsPath))
                return settings;

            try
            {
                XElement root = XDocument.Load(SettingsPath).Root;
                if (root == null)
                    return settings;

                settings.doTextures = Read(root, "doTextures", settings.doTextures);
                settings.doTextureTransparency = Read(root, "doTextureTransparency", settings.doTextureTransparency);
                settings.FoV = Read(root, "FoV", settings.FoV);
                settings.RenderDistance = Read(root, "RenderDistance", settings.RenderDistance);
                settings.FlySpeed = Read(root, "FlySpeed", settings.FlySpeed);
                settings.doVertexColors = Read(root, "doVertexColors", settings.doVertexColors);
                settings.BackgroundColorRgb = Read(root, "BackgroundColorRgb", settings.BackgroundColorRgb);
                settings.doSkybox = Read(root, "doSkybox", settings.doSkybox);
                settings.AutoloadPowerup = Read(root, "AutoloadPowerup", settings.AutoloadPowerup);
                settings.AutoloadObject = Read(root, "AutoloadObject", settings.AutoloadObject);
                settings.ShowConsole = Read(root, "ShowConsole", settings.ShowConsole);
                settings.GhostPlacing = Read(root, "GhostPlacing", settings.GhostPlacing);
                settings.NeedsUpdate = Read(root, "NeedsUpdate", settings.NeedsUpdate);
                settings.WindowSize = Read(root, "WindowSize", settings.WindowSize);
                settings.Setting = Read(root, "Setting", settings.Setting);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Xml.XmlException)
            {
                // A damaged or inaccessible settings file falls back to defaults.
            }
            return settings;
        }

        private static T Read<T>(XElement root, string name, T fallback)
        {
            string value = root.Element(name)?.Value;
            if (string.IsNullOrEmpty(value))
                return fallback;
            try
            {
                return (T)Convert.ChangeType(value, typeof(T), Ci);
            }
            catch (FormatException)
            {
                return fallback;
            }
            catch (OverflowException)
            {
                return fallback;
            }
        }
    }
}
