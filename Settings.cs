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
        public bool doDrawPWB { get; set; } = true;
        public bool doDrawRRB { get; set; } = true;
        public bool doDrawGHB { get; set; } = true;
        public bool doDrawSPB { get; set; } = true;
        public bool doDrawCPB { get; set; } = true;
        public bool doDrawHZB { get; set; } = true;
        public bool doDrawEMB { get; set; } = true;
        public bool doDrawCollision { get; set; } = !IsFirstLaunch;
        public bool doDrawCheckpointCollision { get; set; } = !IsFirstLaunch;
        public bool doDrawTriggerCollision { get; set; } = !IsFirstLaunch;
        public bool doDrawEnvironmentTRB { get; set; } = true;
        public bool doDrawMainTRB { get; set; } = true;
        public bool doDrawCameraPath { get; set; } = !IsFirstLaunch;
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
            Save(SettingsPath);
        }

        internal void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temporaryPath = path + ".tmp";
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
                    Value("doDrawPWB", doDrawPWB),
                    Value("doDrawRRB", doDrawRRB),
                    Value("doDrawGHB", doDrawGHB),
                    Value("doDrawSPB", doDrawSPB),
                    Value("doDrawCPB", doDrawCPB),
                    Value("doDrawHZB", doDrawHZB),
                    Value("doDrawEMB", doDrawEMB),
                    Value("doDrawCollision", doDrawCollision),
                    Value("doDrawCheckpointCollision", doDrawCheckpointCollision),
                    Value("doDrawTriggerCollision", doDrawTriggerCollision),
                    Value("doDrawEnvironmentTRB", doDrawEnvironmentTRB),
                    Value("doDrawMainTRB", doDrawMainTRB),
                    Value("doDrawCameraPath", doDrawCameraPath),
                    Value("AutoloadPowerup", AutoloadPowerup),
                    Value("AutoloadObject", AutoloadObject),
                    Value("ShowConsole", ShowConsole),
                    Value("GhostPlacing", GhostPlacing),
                    Value("NeedsUpdate", NeedsUpdate),
                    Value("WindowSize", WindowSize),
                    Value("Setting", Setting)));
            document.Save(temporaryPath);
            File.Move(temporaryPath, path, true);
        }

        private static XElement Value<T>(string name, T value) =>
            new XElement(name, Convert.ToString(value, Ci));

        private static Settings Load()
        {
            return Load(SettingsPath);
        }

        internal static Settings Load(string path)
        {
            Settings settings = new Settings();
            if (!File.Exists(path))
                return settings;

            try
            {
                XElement root = XDocument.Load(path).Root;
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
                settings.doDrawPWB = Read(root, "doDrawPWB", settings.doDrawPWB);
                settings.doDrawRRB = Read(root, "doDrawRRB", settings.doDrawRRB);
                settings.doDrawGHB = Read(root, "doDrawGHB", settings.doDrawGHB);
                settings.doDrawSPB = Read(root, "doDrawSPB", settings.doDrawSPB);
                settings.doDrawCPB = Read(root, "doDrawCPB", settings.doDrawCPB);
                settings.doDrawHZB = Read(root, "doDrawHZB", settings.doDrawHZB);
                settings.doDrawEMB = Read(root, "doDrawEMB", settings.doDrawEMB);
                settings.doDrawCollision = Read(root, "doDrawCollision", settings.doDrawCollision);
                settings.doDrawCheckpointCollision = Read(root, "doDrawCheckpointCollision", settings.doDrawCheckpointCollision);
                settings.doDrawTriggerCollision = Read(root, "doDrawTriggerCollision", settings.doDrawTriggerCollision);
                settings.doDrawEnvironmentTRB = Read(root, "doDrawEnvironmentTRB", settings.doDrawEnvironmentTRB);
                settings.doDrawMainTRB = Read(root, "doDrawMainTRB", settings.doDrawMainTRB);
                settings.doDrawCameraPath = Read(root, "doDrawCameraPath", settings.doDrawCameraPath);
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
