using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using System;
using System.Globalization;

namespace LR1TrackEditor
{
    public class OptionsWindow : Window
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        private readonly EditorWindow m_editor;
        private readonly GameView m_game;

        private CheckBox cbTextures, cbVertexColors, cbSkyboxes, cbPowerups, cbObjects;
        private CheckBox cbGhost, cbConsole;
        private CheckBox cbTrackPowerups, cbTrackRacerPaths, cbTrackCollision, cbTrackCheckpoints;
        private CheckBox cbTrackEmitters, cbTrackStartPositions, cbTrackHazards, cbTrackSkybox;
        private TextBox tbRenderDist, tbFlySpeed, tbFoV;
        private TextBox tbBgR, tbBgG, tbBgB;
        private Border bgColorPreview;

        public OptionsWindow(EditorWindow editor, GameView game)
        {
            m_editor = editor;
            m_game = game;

            Title = "Options";
            Width = 480;
            SizeToContent = SizeToContent.Height;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            BuildUI();
            LoadSettings();
        }

        private void BuildUI()
        {
            var root = new StackPanel { Margin = new Thickness(16), Spacing = 8 };

            root.Children.Add(SectionLabel("Display defaults"));

            cbTextures = new CheckBox { Content = "Display textures" };
            cbVertexColors = new CheckBox { Content = "Display vertex colors" };
            cbSkyboxes = new CheckBox { Content = "Display skyboxes" };
            cbPowerups = new CheckBox { Content = "Auto-load powerups" };
            cbObjects = new CheckBox { Content = "Auto-load static objects" };
            cbGhost = new CheckBox { Content = "Show ghost when placing brick" };
            cbConsole = new CheckBox { Content = "Show console" };

            root.Children.Add(cbTextures);
            root.Children.Add(cbVertexColors);
            root.Children.Add(cbSkyboxes);
            root.Children.Add(cbPowerups);
            root.Children.Add(cbObjects);
            root.Children.Add(cbGhost);
            root.Children.Add(cbConsole);

            root.Children.Add(SectionLabel("Render settings"));
            root.Children.Add(LabelledBox("Render distance:", out tbRenderDist, "1000"));
            root.Children.Add(LabelledBox("Fly speed:", out tbFlySpeed, "2"));
            root.Children.Add(LabelledBox("Field of view:", out tbFoV, "60"));

            root.Children.Add(SectionLabel("Background color (when skybox is hidden)"));
            var colorRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            bgColorPreview = new Border { Width = 36, Height = 24, BorderBrush = Avalonia.Media.Brushes.Black, BorderThickness = new Thickness(1) };
            tbBgR = NumBox(); tbBgG = NumBox(); tbBgB = NumBox();
            tbBgR.LostFocus += UpdateBgPreview;
            tbBgG.LostFocus += UpdateBgPreview;
            tbBgB.LostFocus += UpdateBgPreview;
            colorRow.Children.Add(bgColorPreview);
            colorRow.Children.Add(new TextBlock { Text = "R:", VerticalAlignment = VerticalAlignment.Center });
            colorRow.Children.Add(tbBgR);
            colorRow.Children.Add(new TextBlock { Text = "G:", VerticalAlignment = VerticalAlignment.Center });
            colorRow.Children.Add(tbBgG);
            colorRow.Children.Add(new TextBlock { Text = "B:", VerticalAlignment = VerticalAlignment.Center });
            colorRow.Children.Add(tbBgB);
            root.Children.Add(colorRow);

            root.Children.Add(SectionLabel("Load when opening a track (.RAB)"));
            cbTrackPowerups = new CheckBox { Content = "Power Up Blocks" };
            cbTrackRacerPaths = new CheckBox { Content = "Racer Paths" };
            cbTrackCollision = new CheckBox { Content = "Collision Geometry" };
            cbTrackCheckpoints = new CheckBox { Content = "Checkpoints" };
            cbTrackEmitters = new CheckBox { Content = "Emitters" };
            cbTrackStartPositions = new CheckBox { Content = "Start Positions" };
            cbTrackHazards = new CheckBox { Content = "Hazards" };
            cbTrackSkybox = new CheckBox { Content = "Skybox" };

            var trackGrid = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var cb in new[] { cbTrackPowerups, cbTrackRacerPaths, cbTrackCollision, cbTrackCheckpoints, cbTrackEmitters, cbTrackStartPositions, cbTrackHazards, cbTrackSkybox })
            {
                cb.Margin = new Thickness(0, 0, 16, 4);
                trackGrid.Children.Add(cb);
            }
            root.Children.Add(trackGrid);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 8, Margin = new Thickness(0, 12, 0, 0) };
            var btnSave = new Button { Content = "Save", MinWidth = 80 };
            var btnCancel = new Button { Content = "Cancel", MinWidth = 80 };
            btnSave.Click += Save_Click;
            btnCancel.Click += (_, _) => Close();
            btnRow.Children.Add(btnSave);
            btnRow.Children.Add(btnCancel);
            root.Children.Add(btnRow);

            Content = new ScrollViewer { Content = root };
        }

        private static TextBlock SectionLabel(string text) =>
            new TextBlock { Text = text, FontWeight = Avalonia.Media.FontWeight.Bold, Margin = new Thickness(0, 6, 0, 0) };

        private static Control LabelledBox(string label, out TextBox box, string def)
        {
            box = new TextBox { Width = 80, Text = def };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Width = 140 });
            row.Children.Add(box);
            return row;
        }

        private static TextBox NumBox() => new TextBox { Width = 50 };

        private void LoadSettings()
        {
            cbTextures.IsChecked = Settings.Default.doTextures;
            cbVertexColors.IsChecked = Settings.Default.doVertexColors;
            cbSkyboxes.IsChecked = Settings.Default.doSkybox;
            cbPowerups.IsChecked = Settings.Default.AutoloadPowerup;
            cbObjects.IsChecked = Settings.Default.AutoloadObject;
            cbGhost.IsChecked = Settings.Default.GhostPlacing;
            cbConsole.IsChecked = Settings.Default.ShowConsole;
            cbTrackPowerups.IsChecked = Settings.Default.TrackLoadPowerups;
            cbTrackRacerPaths.IsChecked = Settings.Default.TrackLoadRacerPaths;
            cbTrackCollision.IsChecked = Settings.Default.TrackLoadCollisionGeometry;
            cbTrackCheckpoints.IsChecked = Settings.Default.TrackLoadCheckpoints;
            cbTrackEmitters.IsChecked = Settings.Default.TrackLoadEmitters;
            cbTrackStartPositions.IsChecked = Settings.Default.TrackLoadStartPositions;
            cbTrackHazards.IsChecked = Settings.Default.TrackLoadHazards;
            cbTrackSkybox.IsChecked = Settings.Default.TrackLoadSkybox;
            tbRenderDist.Text = Settings.Default.RenderDistance.ToString(Ci);
            tbFlySpeed.Text = Settings.Default.FlySpeed.ToString(Ci);
            tbFoV.Text = Settings.Default.FoV.ToString(Ci);

            var xnaColor = Settings.Default.BackgroundXnaColor;
            tbBgR.Text = xnaColor.R.ToString();
            tbBgG.Text = xnaColor.G.ToString();
            tbBgB.Text = xnaColor.B.ToString();
            RefreshBgPreviewFromFields();
        }

        private void UpdateBgPreview(object sender, Avalonia.Interactivity.RoutedEventArgs e) =>
            RefreshBgPreviewFromFields();

        private void RefreshBgPreviewFromFields()
        {
            byte.TryParse(tbBgR.Text, out byte r);
            byte.TryParse(tbBgG.Text, out byte g);
            byte.TryParse(tbBgB.Text, out byte b);
            bgColorPreview.Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromRgb(r, g, b));
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            Settings.Default.doTextures = cbTextures.IsChecked == true;
            Settings.Default.doVertexColors = cbVertexColors.IsChecked == true;
            Settings.Default.doSkybox = cbSkyboxes.IsChecked == true;
            Settings.Default.AutoloadPowerup = cbPowerups.IsChecked == true;
            Settings.Default.AutoloadObject = cbObjects.IsChecked == true;
            Settings.Default.GhostPlacing = cbGhost.IsChecked == true;
            Settings.Default.ShowConsole = cbConsole.IsChecked == true;
            Settings.Default.TrackLoadPowerups = cbTrackPowerups.IsChecked == true;
            Settings.Default.TrackLoadRacerPaths = cbTrackRacerPaths.IsChecked == true;
            Settings.Default.TrackLoadCollisionGeometry = cbTrackCollision.IsChecked == true;
            Settings.Default.TrackLoadCheckpoints = cbTrackCheckpoints.IsChecked == true;
            Settings.Default.TrackLoadEmitters = cbTrackEmitters.IsChecked == true;
            Settings.Default.TrackLoadStartPositions = cbTrackStartPositions.IsChecked == true;
            Settings.Default.TrackLoadHazards = cbTrackHazards.IsChecked == true;
            Settings.Default.TrackLoadSkybox = cbTrackSkybox.IsChecked == true;

            if (float.TryParse(tbRenderDist.Text, NumberStyles.Float, Ci, out float rd))
                Settings.Default.RenderDistance = rd;
            if (float.TryParse(tbFlySpeed.Text, NumberStyles.Float, Ci, out float fs))
                Settings.Default.FlySpeed = fs;
            if (float.TryParse(tbFoV.Text, NumberStyles.Float, Ci, out float fov))
                Settings.Default.FoV = fov;

            byte.TryParse(tbBgR.Text, out byte bgR);
            byte.TryParse(tbBgG.Text, out byte bgG);
            byte.TryParse(tbBgB.Text, out byte bgB);
            Settings.Default.BackgroundColorRgb = bgR + "," + bgG + "," + bgB;

            Settings.Default.Save();
            m_editor?.ApplyRuntimeSettings();
            Console.WriteLine("Settings saved.");
            Close();
        }
    }
}
