using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LibLR1;
using LibLR1.Utils;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LR1TrackEditor
{
    public partial class EditorWindow : Window
    {
        // ── Singleton ────────────────────────────────────────────────────────────
        private static EditorWindow s_instance;
        private static readonly ManualResetEventSlim s_instanceCreated = new ManualResetEventSlim(false);
        public static EditorWindow Instance => s_instance;

        public static EditorWindow CreateInstance()
        {
            if (s_instance == null)
            {
                s_instance = new EditorWindow();
                s_instanceCreated.Set();
            }
            return s_instance;
        }

        public static EditorWindow WaitForInstance()
        {
            s_instanceCreated.Wait();
            return s_instance;
        }

        // ── State ─────────────────────────────────────────────────────────────────
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        private GameView m_game;
        private readonly ManualResetEventSlim m_ready = new ManualResetEventSlim(false);
        private readonly ManualResetEventSlim m_gameSurfaceReady = new ManualResetEventSlim(false);
        private bool m_forceClose;
        private bool m_refreshingSelectionFields;
        private bool m_updatingDisplayGroupChecks;
        private readonly List<string> m_edits = new List<string>();

        // SKB gradient colors (stored as Avalonia Color for display)
        private Avalonia.Media.Color m_color1 = Avalonia.Media.Color.FromRgb(100, 100, 100);
        private Avalonia.Media.Color m_color2 = Avalonia.Media.Color.FromRgb(100, 100, 100);
        private Avalonia.Media.Color m_color3 = Avalonia.Media.Color.FromRgb(100, 100, 100);

        // ── Construction ─────────────────────────────────────────────────────────
        public EditorWindow()
        {
            InitializeComponent();

            (int w, int h) = Settings.Default.GetWindowSize();
            Width = w;
            Height = h;

            Opened += (_, _) => m_ready.Set();
            Activated += (_, _) => m_containsFocus = true;
            Deactivated += (_, _) =>
            {
                m_containsFocus = false;
                m_gameSurfaceInputActive = false;
                if (m_game != null)
                    InputHandler.ReleaseViewerInput(m_game);
            };
            MainTabControl.GotFocus += (_, _) =>
            {
                m_tabControlFocused = true;
                m_gameSurfaceInputActive = false;
            };
            MainTabControl.LostFocus += (_, _) => m_tabControlFocused = false;
            EditorMenu.PropertyChanged += (_, e) =>
            {
                if (e.Property == MenuBase.IsOpenProperty)
                {
                    m_menuInputActive = EditorMenu.IsOpen;
                    if (m_menuInputActive) m_gameSurfaceInputActive = false;
                }
            };
            GameSurface.GotFocus += (_, _) => ActivateGameSurfaceInput();
            GameSurface.PointerPressed += (_, _) => ActivateGameSurfaceInput();
            GameSurface.PointerWheelChanged += (_, _) => ActivateGameSurfaceInput();
            GameSurface.NativeHandleCreated += (_, _) =>
            {
                m_gameSurfaceReady.Set();
                ConfigureGameSurface(reset: false);
            };
            GameSurface.PropertyChanged += (_, e) =>
            {
                if (e.Property == BoundsProperty)
                    ConfigureGameSurface(reset: true);
            };
            RRBEditCheckBox.PropertyChanged += (_, e) =>
            {
                if (e.Property.Name == nameof(RRBEditCheckBox.IsChecked))
                    RRBEditMode_Changed();
            };

            // Populate brick color choices
            BrickColorComboBox.ItemsSource = new[] { "White", "Red", "Orange", "Yellow", "Green", "Blue", "Purple" };

            // Initialize view toggle state from settings/defaults
            UpdateViewMenuChecks();
        }

        public void SetGame(GameView game)
        {
            m_game = game;
            game.form = this;
            Utils.game = game;
            InputHandler.form = this;
            Utils.form = this;
            RunOnUiThread(() =>
            {
                ConfigureGameSurface(reset: false);
                UpdateViewMenuChecks();
            });
        }

        public void WaitUntilReady() => m_ready.Wait();
        public void WaitUntilGameSurfaceReady()
        {
            if (GameSurface.NativeHandle != IntPtr.Zero)
                return;

            m_gameSurfaceReady.Wait();
        }

        public void RequestShutdown()
        {
            Dispatcher.UIThread.Post(() =>
            {
                m_forceClose = true;
                Close();
            });
        }

        private static void RunOnUiThread(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess())
                action();
            else
                Dispatcher.UIThread.Invoke(action);
        }

        // ── Focus properties (called from MonoGame thread) ────────────────────────
        // volatile bools updated on UI thread; safe to read from MonoGame thread.
        private volatile bool m_containsFocus;
        private volatile bool m_tabControlFocused;
        private volatile bool m_gameSurfaceInputActive;
        private volatile bool m_menuInputActive;

        public bool ContainsFocus => m_containsFocus;
        public bool TabControlFocused => m_tabControlFocused;
        public bool MenuInputActive => m_menuInputActive;
        public bool GameSurfaceInputActive => m_containsFocus && m_gameSurfaceInputActive && !m_tabControlFocused && !m_menuInputActive;

        private void ActivateGameSurfaceInput()
        {
            // A polled viewer click may have been queued just before the menu opened.
            if (EditorMenu.IsOpen) return;

            m_gameSurfaceInputActive = true;
            m_tabControlFocused = false;
            GameSurface.Focus();
            GameSurface.FocusNativeControl();
            m_game?.FocusSurface();
        }

        public void CaptureGameSurfaceInput() => RunOnUiThread(ActivateGameSurfaceInput);

        private void ConfigureGameSurface(bool reset)
        {
            if (m_game == null || GameSurface.NativeHandle == IntPtr.Zero)
                return;

            int width = Math.Max(1, (int)GameSurface.Bounds.Width);
            int height = Math.Max(1, (int)GameSurface.Bounds.Height);
            m_game.SetSurface(GameSurface.NativeHandle, width, height, reset);
        }

        // ── View toggle state ────────────────────────────────────────────────────
        public bool IsSkyboxChecked { get; private set; } = true;
        public bool IsTexturesChecked { get; private set; } = true;
        public bool IsVertexColorsChecked { get; private set; } = true;
        public bool IsPowerupsChecked { get; private set; } = true;
        public bool IsAIPathsChecked { get; private set; } = true;
        public bool IsStaticObjectsChecked { get; private set; } = false;
        public bool IsAnimatedObjectsChecked { get; private set; } = false;
        public bool IsCollisionChecked { get; private set; } = false;
        public bool IsCheckpointMeshesChecked { get; private set; } = true;
        public bool IsStartPositionsChecked { get; private set; } = true;
        public bool IsCheckpointsChecked { get; private set; } = true;
        public bool IsHazardsChecked { get; private set; } = true;
        public bool IsEmittersChecked { get; private set; } = true;

        private void UpdateViewMenuChecks()
        {
            if (m_game != null)
            {
                IsSkyboxChecked = m_game.doDrawSKB;
                IsTexturesChecked = m_game.doTextures;
                IsVertexColorsChecked = m_game.doVertexColors;
                IsPowerupsChecked = m_game.doDrawPWB;
                IsAIPathsChecked = m_game.doDrawRRB;
                IsStaticObjectsChecked = m_game.doDrawStaticObj;
                IsAnimatedObjectsChecked = m_game.doDrawAnimObj;
                IsCollisionChecked = m_game.doDrawCollision;
                IsCheckpointMeshesChecked = m_game.doDrawCheckpointCollision;
                IsStartPositionsChecked = m_game.doDrawSPB;
                IsCheckpointsChecked = m_game.doDrawCPB;
                IsHazardsChecked = m_game.doDrawHZB;
                IsEmittersChecked = m_game.doDrawEMB;
            }

            MenuSkybox.IsChecked = IsSkyboxChecked;
            MenuTextures.IsChecked = IsTexturesChecked;
            MenuVertexColors.IsChecked = IsVertexColorsChecked;
            MenuPowerups.IsChecked = IsPowerupsChecked;
            MenuAIPaths.IsChecked = IsAIPathsChecked;
            MenuStaticObjects.IsChecked = IsStaticObjectsChecked;
            MenuAnimatedObjects.IsChecked = IsAnimatedObjectsChecked;
            MenuCollision.IsChecked = IsCollisionChecked;
            MenuStartPositions.IsChecked = IsStartPositionsChecked;
            MenuCheckpoints.IsChecked = IsCheckpointsChecked;
            MenuHazards.IsChecked = IsHazardsChecked;
            MenuEmitters.IsChecked = IsEmittersChecked;
            SkyboxCollisionCheckbox.IsChecked = IsCollisionChecked;

            SyncDisplayGroupChecks();
        }

        private void SyncDisplayGroupChecks()
        {
            RunOnUiThread(() =>
            {
                m_updatingDisplayGroupChecks = true;
                try
                {
                    GeneralAIPathsCheckBox.IsChecked = IsAIPathsChecked;
                    GeneralEmittersCheckBox.IsChecked = IsEmittersChecked;
                    GeneralCollisionCheckBox.IsChecked = IsCollisionChecked;
                    GeneralCheckpointMeshesCheckBox.IsChecked = IsCheckpointMeshesChecked;
                    GeneralPowerupBricksCheckBox.IsChecked = IsPowerupsChecked;
                }
                finally
                {
                    m_updatingDisplayGroupChecks = false;
                }
            });
        }

        // ── Properties needed by Utils/InputHandler ───────────────────────────────
        public bool PWBToolStripItemChecked
        {
            get => IsPowerupsChecked;
            set
            {
                IsPowerupsChecked = value;
                if (m_game != null) m_game.doDrawPWB = value;
                SyncDisplayGroupChecks();
            }
        }

        public bool staticObjectsToolStripItemChecked
        {
            get => IsStaticObjectsChecked;
            set
            {
                IsStaticObjectsChecked = value;
                if (m_game != null) m_game.doDrawStaticObj = value;
            }
        }

        public bool animatedObjectsToolStripItemChecked
        {
            get => IsAnimatedObjectsChecked;
            set
            {
                IsAnimatedObjectsChecked = value;
                if (m_game != null) m_game.doDrawAnimObj = value;
            }
        }

        public bool CollisionGeometryVisible
        {
            get => IsCollisionChecked;
            set
            {
                IsCollisionChecked = value;
                if (m_game != null) m_game.doDrawCollision = value;
                SyncDisplayGroupChecks();
            }
        }

        // ── Methods called from game thread → must dispatch to UI thread ──────────
        public void updateCameraPosition(Microsoft.Xna.Framework.Vector3 position)
        {
            Dispatcher.UIThread.Post(() =>
            {
                CameraPositionLabel.Text = string.Format(Ci, "Camera: {0:F1}, {1:F1}, {2:F1}", position.X, position.Y, position.Z);
                CameraSpeedLabel.Text = string.Format(Ci, "Speed: {0:F2}", InputHandler.flyspeed);
            });
        }

        public void doTexturesChanged(bool value)
        {
            IsTexturesChecked = value;
        }

        public void doVertexColorsChanged(bool value)
        {
            IsVertexColorsChecked = value;
        }

        public void MarkPwbEdited()
        {
            MarkEdited("PWB");
        }

        public void MarkEdited(string format)
        {
            if (!string.IsNullOrWhiteSpace(format) && !m_edits.Contains(format))
                m_edits.Add(format);
        }

        public void ClearEdits(string format = null)
        {
            if (format == null)
                m_edits.Clear();
            else
                m_edits.Remove(format);
        }

        private async Task<bool> TryNativeSaveAsync(Action save)
        {
            try
            {
                save();
                return true;
            }
            catch (Exception ex)
            {
                await ShowMessageAsync("Save failed", ex.Message);
                return false;
            }
        }

        public void SetTabControlEnabled(bool value)
        {
            Dispatcher.UIThread.Post(() => MainTabControl.IsEnabled = value);
        }

        public void refreshPWB(bool reselect = false)
        {
            Dispatcher.UIThread.Post(() => RefreshPWBCore(reselect));
        }

        private void RefreshPWBCore(bool reselect)
        {
            if (m_game == null) return;

            var prevSelected = reselect
                ? PWBListBox.SelectedItems?.Cast<Brick>().ToList()
                : null;

            PWBListBox.ItemsSource = null;
            var items = new List<Brick>();

            if (m_game.pwb == null)
            {
                PWBListBox.IsEnabled = false;
                PWBListBox.ItemsSource = new[] { new Brick { Color = "No PWB Loaded", Position = new LRVector3() } };
                return;
            }

            PWBListBox.IsEnabled = true;
            foreach (var b in m_game.pwb.ColorBricks.Select((cb, i) => new Brick { Position = cb.Position, colored = true, Color = cb.ColorString(), index = i }))
                items.Add(b);
            foreach (var b in m_game.pwb.WhiteBricks.Select((wb, i) => new Brick { Position = wb.Position, colored = false, Color = "White", index = i }))
                items.Add(b);

            PWBListBox.ItemsSource = items;

            if (reselect && prevSelected != null)
            {
                foreach (var brick in items)
                {
                    if (prevSelected.Any(p => p.index == brick.index && p.colored == brick.colored))
                        PWBListBox.SelectedItems.Add(brick);
                }
            }
        }

        public void refreshRRB()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (m_game == null) return;
                RRBListView.ItemsSource = m_game.rrbs
                    .Select((rrb, i) => new RrbEntry
                    {
                        Index = i,
                        Name = rrb.getname(),
                        Display = rrb.display,
                        Color = rrb.color,
                        LoopPointIndex = rrb.rrbfile.LoopPointIndex,
                        ActivePointCount = rrb.points?.Count ?? 0,
                        NativeNodeCount = rrb.rrbfile?.PathPoints?.Length ?? 0
                    })
                    .ToList();
                if (m_game.editingRRBindex >= 0 && m_game.editingRRBindex < RRBListView.ItemCount)
                    RRBListView.SelectedIndex = m_game.editingRRBindex;
            });
        }

        public void refreshSKB()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (m_game?.skb == null) return;
                SkyboxSelector.ItemsSource = null;
                DefaultSkyboxSelector.ItemsSource = null;
                var keys = m_game.skb.StateNames.ToList();
                SkyboxSelector.ItemsSource = keys;
                DefaultSkyboxSelector.ItemsSource = keys;
                string def = m_game.skb.InitialState;
                DefaultSkyboxSelector.SelectedItem = def;
                SkyboxSelector.SelectedItem = def;
                LoadGradient(m_game.skb.GetState(def));
                SkyboxFloatCheckbox.IsChecked = m_game.skb.HeightOffset.HasValue;
                if (m_game.skb.HeightOffset.HasValue)
                    SkyboxFloatBox.Text = m_game.skb.HeightOffset.Value.ToString(Ci);
                else
                    SkyboxFloatBox.Text = "";
            });
        }

        public void refreshCameraPaths()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (m_game == null) return;
                CameraPathListBox.ItemsSource = m_game.cameraPaths;
                // A RAB names one fly-in camera. Both tabs share its observable visibility state.
                CameraPathEntry cameraPath = m_game.cameraPaths.FirstOrDefault();
                GeneralCameraPathCheckBox.DataContext = cameraPath;
                GeneralCameraPathCheckBox.IsEnabled = cameraPath != null;
                CameraPathStatusLabel.Text = m_game.sceneDocument?.Assets
                    .LastOrDefault(asset => asset.Role == "CameraRigBasename")?.Detail ?? "No track camera imported.";
            });
        }

        public void refreshWDB()
        {
            refreshCameraPaths();
            Dispatcher.UIThread.Post(() =>
            {
                if (m_game == null) return;
                m_game.RebuildSceneObjects();
                refreshStaticObjects();
                m_game.RebuildAnimatedObjects();
                int animCount = m_game.GetAnimatedSceneModelCount();
                if (animCount > 0) animatedObjectsToolStripItemChecked = true;

                AnimatedObjectListBox.ItemsSource = m_game.animatedObjects
                    .OrderBy(e => e.SceneName, StringComparer.InvariantCultureIgnoreCase)
                    .ThenBy(e => e.ObjectName, StringComparer.InvariantCultureIgnoreCase)
                    .ToList();

                AnimatedObjectAnimationComboBox.IsEnabled = false;
                AnimatedObjectRunButton.IsEnabled = false;

                if (m_game.animatedObjects.Count == 0)
                {
                    AnimatedObjectStatusLabel.Text = animCount > 0
                        ? animCount.ToString(Ci) + " animated scene models loaded. No resolvable animation data matched."
                        : "No animated scene models loaded.";
                    return;
                }
                AnimatedObjectStatusLabel.Text =
                    m_game.animatedObjects.Count.ToString(Ci) + " animatable objects loaded.\n" +
                    animCount.ToString(Ci) + " animated scene models visible.";
                if (AnimatedObjectListBox.ItemCount > 0)
                    AnimatedObjectListBox.SelectedIndex = 0;
            });
        }

        public void refreshStaticObjects()
        {
            if (m_game == null) return;
            var items = m_game.sceneObjects
                .Where(item => item.ObjectType != AnimatedObjectType.AnimatedModel)
                .OrderBy(item => item.SceneName, StringComparer.InvariantCultureIgnoreCase)
                .ThenBy(item => item.ObjectName, StringComparer.InvariantCultureIgnoreCase)
                .ToList();
            StaticObjectListBox.ItemsSource = items;
            StaticObjectStatusLabel.Text = items.Count == 0 ? "No static objects loaded." : items.Count.ToString(Ci) + " static objects loaded.";
        }

        private void StaticObjectList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (m_game == null) return;
            if (StaticObjectListBox.SelectedItem is SceneObjectEntry selectedEntry)
            {
                m_game.ClearTriggerSelection();
                m_game.selectedViewerObject = ViewerSelectionType.SceneObject;
                m_game.selectedSceneObjectId = selectedEntry.Id;
                m_game.selectedStartPositionKey = -1;
                m_game.selectedCheckpointIndex = -1;
                m_game.selectedRRBPointIndex = -1;
            }
        }

        private void TriggerList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (m_game == null || TriggerListBox.SelectedItem is not TriggerEntry selectedEntry)
                return;

            m_game.ClearViewerSelectionExceptTrigger();
            m_game.selectedTriggerSource = selectedEntry.Source;
            m_game.selectedTriggerIndex = selectedEntry.Index;
        }

        public void SelectTrigger(string source, int index)
        {
            Dispatcher.UIThread.Post(() =>
            {
                TriggerEntry selected = (TriggerListBox.ItemsSource as IEnumerable<TriggerEntry>)?.FirstOrDefault(entry =>
                    entry.Index == index && string.Equals(entry.Source, source, StringComparison.OrdinalIgnoreCase));
                if (selected == null)
                    return;
                MainTabControl.SelectedIndex = 5;
                TriggerListBox.SelectedItem = selected;
            });
        }

        public void SelectSceneObject(string id)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (m_game == null || string.IsNullOrWhiteSpace(id))
                    return;

                AnimatedObjectEntry animated = m_game.animatedObjects.FirstOrDefault(entry =>
                    string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));
                if (animated != null)
                {
                    MainTabControl.SelectedIndex = 7;
                    AnimatedObjectListBox.SelectedItem = (AnimatedObjectListBox.ItemsSource as IEnumerable<AnimatedObjectEntry>)?.FirstOrDefault(entry =>
                        string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));
                    return;
                }

                MainTabControl.SelectedIndex = 6;
                StaticObjectListBox.SelectedItem = (StaticObjectListBox.ItemsSource as IEnumerable<SceneObjectEntry>)?.FirstOrDefault(entry =>
                    string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));
            });
        }

        public void refreshTRB()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (m_game == null) return;
                TriggerEnvironmentCheckBox.IsChecked = m_game.doDrawEnvironmentTRB;
                TriggerMainCheckBox.IsChecked = m_game.doDrawMainTRB;
                TriggerEnvironmentCheckBox.IsEnabled = m_game.environmentTriggerFile != null;
                TriggerMainCheckBox.IsEnabled = m_game.mainTriggerFile != null;
                TriggerEnvironmentStatusLabel.Text = m_game.environmentTriggerFile != null
                    ? "Loaded: " + (string.IsNullOrWhiteSpace(m_game.currentEnvironmentTriggerPath) ? "<unknown>" : Path.GetFileName(m_game.currentEnvironmentTriggerPath))
                    : "No environment trigger loaded.";
                TriggerMainStatusLabel.Text = m_game.mainTriggerFile != null
                    ? "Loaded: " + (string.IsNullOrWhiteSpace(m_game.currentMainTriggerPath) ? "<unknown>" : Path.GetFileName(m_game.currentMainTriggerPath))
                    : "No main trigger loaded.";
                TriggerListBox.ItemsSource = BuildTriggerEntries();
            });
        }

        public void SelectBricks(int[] indices, bool[] colored)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (m_game?.pwb == null) return;
                PWBListBox.UnselectAll();
                var items = (PWBListBox.ItemsSource as IList<Brick>) ?? new List<Brick>();
                for (int i = 0; i < indices.Length; i++)
                {
                    int listIndex = indices[i];
                    if (!colored[i])
                        listIndex += m_game.pwb.ColorBricks.Count;
                    if (listIndex >= 0 && listIndex < items.Count)
                        PWBListBox.SelectedItems.Add(items[listIndex]);
                }
            });
        }

        public void DeselectBricks()
        {
            Dispatcher.UIThread.Post(() => PWBListBox.UnselectAll());
        }

        public void DeleteSelectedBricks()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (m_game?.pwb == null) return;
                var selected = PWBListBox.SelectedItems.Cast<Brick>().ToList();
                int colorOffset = 0, whiteOffset = 0;
                m_game.SelectedBrickIndices.Clear();
                foreach (var brick in selected)
                {
                    if (brick.colored)
                    {
                        m_game.pwb.ColorBricks.RemoveAt(brick.index - colorOffset);
                        colorOffset++;
                    }
                    else
                    {
                        m_game.pwb.WhiteBricks.RemoveAt(brick.index - whiteOffset);
                        whiteOffset++;
                    }
                }
                RefreshPWBCore(false);
                if (!m_edits.Contains("PWB")) m_edits.Add("PWB");
            });
        }

        public void RefreshSelectedBrickFields()
        {
            Dispatcher.UIThread.Post(() =>
            {
                m_refreshingSelectionFields = true;
                var sel = PWBListBox.SelectedItems?.Cast<Brick>().ToList() ?? new List<Brick>();
                try
                {
                    if (sel.Count == 1)
                    {
                        var b = sel[0];
                        BrickColorComboBox.SelectedItem = b.Color;
                        BrickXtextBox.Text = b.Position.X.ToString(Ci);
                        BrickYtextBox.Text = b.Position.Y.ToString(Ci);
                        BrickZtextBox.Text = b.Position.Z.ToString(Ci);
                    }
                    else if (sel.Count == 0)
                    {
                        BrickColorComboBox.SelectedIndex = -1;
                        BrickXtextBox.Text = BrickYtextBox.Text = BrickZtextBox.Text = "";
                    }
                    else
                    {
                        BrickXtextBox.Text = BrickYtextBox.Text = BrickZtextBox.Text = "";
                        bool sameColor = sel.Select(b => b.Color).Distinct().Count() == 1;
                        BrickColorComboBox.SelectedItem = sameColor ? sel[0].Color : null;
                    }
                }
                finally
                {
                    m_refreshingSelectionFields = false;
                }
            });
        }

        // ── OpenWarning — synchronous for no-edit case, async otherwise ───────────
        public bool OpenWarning()
        {
            if (m_edits.Count == 0) return true;
            // Can't block MonoGame thread; schedule dialog and return false.
            // The dialog will call the opener if confirmed.
            return false;
        }

        // Called when the user explicitly requests to open (via menu on Avalonia thread)
        private async Task OpenWithWarningAsync(int filterIndex)
        {
            if (m_edits.Count > 0)
            {
                bool ok = await ShowConfirmAsync("Warning", "You have unsaved changes in: " + string.Join(", ", m_edits) + "\nDiscard and load anyway?");
                if (!ok) return;
            }
            await RequestOpenFileAsync(filterIndex);
        }

        public void ApplyRuntimeSettings()
        {
            m_game?.RefreshProjectionSettings();
        }

        // ── File dialogs (Avalonia StorageProvider) ──────────────────────────────
        public async Task<string> RequestOpenFileAsync(int filterIndex)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return null;

            var filters = BuildOpenFilters(filterIndex);
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open File",
                FileTypeFilter = filters,
                AllowMultiple = false
            });

            if (files.Count == 0) return null;
            string path = files[0].TryGetLocalPath();
            if (path == null) return null;

            await Task.Run(() => Utils.LoadFile(path, filterIndex));
            return path;
        }

        public async Task<string> RequestSaveFileAsync(string filter, string defaultName)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return null;

            var filterParts = filter.Split('|');
            var fileType = filterParts.Length >= 2
                ? new FilePickerFileType(filterParts[0]) { Patterns = filterParts[1].Split(';') }
                : new FilePickerFileType("Files") { Patterns = new[] { "*.*" } };

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save File",
                SuggestedFileName = defaultName,
                FileTypeChoices = new[] { fileType }
            });

            return file?.TryGetLocalPath();
        }

        private static FilePickerFileType[] BuildOpenFilters(int filterIndex)
        {
            var all = new FilePickerFileType("Track Files") { Patterns = new[] { "*.RAB", "*.GDB", "*.PWB", "*.RRB", "*.WDB" } };
            return filterIndex switch
            {
                1 => new[] { new FilePickerFileType("Track Files") { Patterns = new[] { "*.RAB" } }, all },
                2 => new[] { new FilePickerFileType("3D Objects") { Patterns = new[] { "*.GDB" } }, all },
                3 => new[] { new FilePickerFileType("AI Paths") { Patterns = new[] { "*.RRB" } }, all },
                4 => new[] { new FilePickerFileType("3D Scenes") { Patterns = new[] { "*.WDB" } }, all },
                _ => new[] { all }
            };
        }

        // ── Menu event handlers ───────────────────────────────────────────────────
        private void MenuOpen_Click(object sender, RoutedEventArgs e)
        {
            // Let the menu popup close before showing the native file picker.
            Dispatcher.UIThread.Post(async () => await OpenWithWarningAsync(1));
        }

        private void MenuReload_Click(object sender, RoutedEventArgs e)
        {
            m_game?.Reload();
        }

        private async void MenuSaveSkybox_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.skb == null) { await ShowMessageAsync("Error", "No SKB loaded."); return; }
            string path = m_game.currentSKBfile;
            if (string.IsNullOrWhiteSpace(path) && !string.IsNullOrWhiteSpace(m_game.currentGDBfile))
                path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(m_game.currentGDBfile), "BACKGRND.SKB");
            if (string.IsNullOrWhiteSpace(path))
                path = await RequestSaveFileAsync("Skybox|*.SKB", "BACKGRND.SKB");
            if (path != null)
            {
                if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("SKB", m_game.skb.Source, path)))
                {
                    m_game.currentSKBfile = path;
                    m_edits.Remove("SKB");
                }
            }
        }

        private async void MenuSaveSkyboxAs_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.skb == null) return;
            string path = await RequestSaveFileAsync("Skybox|*.SKB", "BACKGRND.SKB");
            if (path != null)
            {
                if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("SKB", m_game.skb.Source, path)))
                {
                    m_game.currentSKBfile = path;
                    m_edits.Remove("SKB");
                }
            }
        }

        private async void MenuSavePowerups_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.pwb == null) { await ShowMessageAsync("Error", "No PWB loaded."); return; }
            if (!string.IsNullOrWhiteSpace(m_game.currentPWBfile))
            {
                if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("PWB", m_game.pwb, m_game.currentPWBfile)))
                    m_edits.Remove("PWB");
            }
            else
            {
                string path = await RequestSaveFileAsync("Powerups|*.PWB", "POWERUP.PWB");
                if (path != null)
                {
                    if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("PWB", m_game.pwb, path)))
                    {
                        m_game.currentPWBfile = path;
                        m_edits.Remove("PWB");
                    }
                }
            }
        }

        private async void MenuSavePowerupsAs_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.pwb == null) return;
            string path = await RequestSaveFileAsync("Powerups|*.PWB", "POWERUP.PWB");
            if (path != null)
            {
                if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("PWB", m_game.pwb, path)))
                {
                    m_game.currentPWBfile = path;
                    m_edits.Remove("PWB");
                }
            }
        }

        private async void MenuSaveObjects_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.scenePaths == null || m_game.scenePaths.Count == 0)
            {
                await ShowMessageAsync("Error", "No WDB scene loaded.");
                return;
            }
            if (await TryNativeSaveAsync(() =>
            {
                foreach (KeyValuePair<WDB, string> scene in m_game.scenePaths.Where(item => !string.IsNullOrWhiteSpace(item.Value)))
                    NativeSaveService.SaveAtomic("WDB", scene.Key, scene.Value);
            })) m_edits.Remove("WDB");
        }

        private async void MenuSaveObjectsAs_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.wdb == null) return;
            string path = await RequestSaveFileAsync("World database|*.WDB", Path.GetFileName(m_game.currentWDBfile) ?? "TRACK.WDB");
            if (path != null)
            {
                if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("WDB", m_game.wdb, path)))
                {
                    m_game.currentWDBfile = path;
                    m_game.scenePaths[m_game.wdb] = path;
                    m_edits.Remove("WDB");
                }
            }
        }

        private async void MenuSaveStartPositions_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.spb == null || string.IsNullOrWhiteSpace(m_game.currentSPBfile))
            {
                await ShowMessageAsync("Error", "No writable SPB loaded.");
                return;
            }
            if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("SPB", m_game.spb, m_game.currentSPBfile)))
                m_edits.Remove("SPB");
        }

        private async void MenuSaveCheckpoints_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.cpb == null || string.IsNullOrWhiteSpace(m_game.currentCPBfile))
            {
                await ShowMessageAsync("Error", "No writable CPB loaded.");
                return;
            }
            if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("CPB", m_game.cpb, m_game.currentCPBfile)))
                m_edits.Remove("CPB");
        }

        private async void MenuSaveAiPaths_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.rrbs == null || m_game.rrbs.Count == 0)
            {
                await ShowMessageAsync("Error", "No writable RRB paths loaded.");
                return;
            }
            if (await TryNativeSaveAsync(() =>
            {
                foreach (RRBFile path in m_game.rrbs.Where(item => item?.rrbfile != null && !string.IsNullOrWhiteSpace(item.filepath)))
                    NativeSaveService.SaveAtomic("RRB", path.rrbfile, path.filepath);
            })) m_edits.Remove("RRB");
        }

        private void MenuExit_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void MenuViewToggle_Click(object sender, RoutedEventArgs e)
        {
            if (m_game == null || sender is not MenuItem mi) return;
            bool newValue = !((mi.IsChecked));
            mi.IsChecked = newValue;

            if (mi == MenuSkybox) { m_game.doDrawSKB = newValue; IsSkyboxChecked = newValue; }
            else if (mi == MenuTextures) { m_game.doTextures = newValue; IsTexturesChecked = newValue; }
            else if (mi == MenuVertexColors) { m_game.doVertexColors = newValue; IsVertexColorsChecked = newValue; }
            else if (mi == MenuPowerups) { m_game.doDrawPWB = newValue; IsPowerupsChecked = newValue; }
            else if (mi == MenuAIPaths)
            {
                m_game.doDrawRRB = newValue;
                m_game.doDrawSPB = newValue;
                IsAIPathsChecked = newValue;
                IsStartPositionsChecked = newValue;
                MenuStartPositions.IsChecked = newValue;
            }
            else if (mi == MenuStaticObjects) { m_game.doDrawStaticObj = newValue; IsStaticObjectsChecked = newValue; }
            else if (mi == MenuAnimatedObjects) { m_game.doDrawAnimObj = newValue; IsAnimatedObjectsChecked = newValue; }
            else if (mi == MenuCollision) { m_game.doDrawCollision = newValue; IsCollisionChecked = newValue; SkyboxCollisionCheckbox.IsChecked = newValue; }
            else if (mi == MenuStartPositions) { m_game.doDrawSPB = newValue; IsStartPositionsChecked = newValue; }
            else if (mi == MenuCheckpoints) { m_game.doDrawCPB = newValue; IsCheckpointsChecked = newValue; }
            else if (mi == MenuHazards) { m_game.doDrawHZB = newValue; IsHazardsChecked = newValue; }
            else if (mi == MenuEmitters) { m_game.doDrawEMB = newValue; IsEmittersChecked = newValue; }
            SyncDisplayGroupChecks();
        }

        private async void MenuOptions_Click(object sender, RoutedEventArgs e)
        {
            var opts = new OptionsWindow(this, m_game);
            await opts.ShowDialog(this);
        }

        private async void MenuAbout_Click(object sender, RoutedEventArgs e)
        {
            var about = new AboutWindow();
            await about.ShowDialog(this);
        }

        // ── Lock mouse button ────────────────────────────────────────────────────
        private void LockMouse_Click(object sender, RoutedEventArgs e)
        {
            if (m_game == null) return;
            m_game.IsMouseVisible = false;
            MouseHelper.SetPosition(m_game.drawsurface, m_game.width / 2, m_game.height / 2);
            m_game.mouselock = true;
        }

        // ── SKB tab handlers ──────────────────────────────────────────────────────
        private void LoadGradient(SKB_Gradient grad)
        {
            m_color1 = Avalonia.Media.Color.FromRgb(grad.BottomColor.R, grad.BottomColor.G, grad.BottomColor.B);
            m_color2 = Avalonia.Media.Color.FromRgb(grad.MiddleColor.R, grad.MiddleColor.G, grad.MiddleColor.B);
            m_color3 = Avalonia.Media.Color.FromRgb(grad.TopColor.R, grad.TopColor.G, grad.TopColor.B);
            ApplyColorToBox(Color1Box, Color1BoxR, Color1BoxG, Color1BoxB, m_color1);
            ApplyColorToBox(Color2Box, Color2BoxR, Color2BoxG, Color2BoxB, m_color2);
            ApplyColorToBox(Color3Box, Color3BoxR, Color3BoxG, Color3BoxB, m_color3);
            if (grad.DurationMs.HasValue) { SkyboxIntCheckbox.IsChecked = true; SkyboxIntBox.Text = grad.DurationMs.Value.ToString(); }
            else { SkyboxIntCheckbox.IsChecked = false; }
        }

        private static void ApplyColorToBox(Border box, TextBox r, TextBox g, TextBox b, Avalonia.Media.Color c)
        {
            box.Background = new SolidColorBrush(c);
            r.Text = c.R.ToString();
            g.Text = c.G.ToString();
            b.Text = c.B.ToString();
        }

        private void ColorBox_Click(object sender, PointerPressedEventArgs e)
        {
            // Color picking not available without a color picker package;
            // rely on text box entry instead.
        }

        private void ColorTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is not TextBox tb) return;
            string tag = tb.Tag?.ToString() ?? "";
            if (!byte.TryParse(tb.Text, out byte val)) { val = 100; tb.Text = "100"; }

            if (tag.StartsWith("1")) UpdateColorFromBoxes(1);
            else if (tag.StartsWith("2")) UpdateColorFromBoxes(2);
            else if (tag.StartsWith("3")) UpdateColorFromBoxes(3);
        }

        private void UpdateColorFromBoxes(int row)
        {
            byte.TryParse(row == 1 ? Color1BoxR.Text : row == 2 ? Color2BoxR.Text : Color3BoxR.Text, out byte r);
            byte.TryParse(row == 1 ? Color1BoxG.Text : row == 2 ? Color2BoxG.Text : Color3BoxG.Text, out byte g);
            byte.TryParse(row == 1 ? Color1BoxB.Text : row == 2 ? Color2BoxB.Text : Color3BoxB.Text, out byte b);
            var color = Avalonia.Media.Color.FromRgb(r, g, b);
            if (row == 1) { m_color1 = color; Color1Box.Background = new SolidColorBrush(color); }
            else if (row == 2) { m_color2 = color; Color2Box.Background = new SolidColorBrush(color); }
            else { m_color3 = color; Color3Box.Background = new SolidColorBrush(color); }
        }

        private void SkyboxCollision_Changed(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (m_game == null) return;
            bool val = SkyboxCollisionCheckbox.IsChecked == true;
            m_game.doDrawCollision = val;
            IsCollisionChecked = val;
            MenuCollision.IsChecked = val;
            SyncDisplayGroupChecks();
        }

        private void GeneralDisplayGroup_Changed(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (m_updatingDisplayGroupChecks || m_game == null)
            {
                return;
            }

            if (sender == GeneralAIPathsCheckBox)
            {
                bool value = GeneralAIPathsCheckBox.IsChecked == true;
                m_game.doDrawRRB = value;
                m_game.doDrawSPB = value;
                IsAIPathsChecked = value;
                IsStartPositionsChecked = value;
                MenuAIPaths.IsChecked = value;
                MenuStartPositions.IsChecked = value;
            }
            else if (sender == GeneralEmittersCheckBox)
            {
                bool value = GeneralEmittersCheckBox.IsChecked == true;
                m_game.doDrawEMB = value;
                IsEmittersChecked = value;
                MenuEmitters.IsChecked = value;
            }
            else if (sender == GeneralCollisionCheckBox)
            {
                bool value = GeneralCollisionCheckBox.IsChecked == true;
                m_game.doDrawCollision = value;
                IsCollisionChecked = value;
                MenuCollision.IsChecked = value;
                SkyboxCollisionCheckbox.IsChecked = value;
            }
            else if (sender == GeneralCheckpointMeshesCheckBox)
            {
                bool value = GeneralCheckpointMeshesCheckBox.IsChecked == true;
                m_game.doDrawCheckpointCollision = value;
                IsCheckpointMeshesChecked = value;
            }
            else if (sender == GeneralPowerupBricksCheckBox)
            {
                bool value = GeneralPowerupBricksCheckBox.IsChecked == true;
                m_game.doDrawPWB = value;
                IsPowerupsChecked = value;
                MenuPowerups.IsChecked = value;
            }

            SyncDisplayGroupChecks();
        }

        private async void SkyboxApply_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.skb == null) { await ShowMessageAsync("Error", "No SKB loaded."); return; }

            var grad = new SKB_Gradient
            {
                BottomColor = new LRColor(m_color1.R, m_color1.G, m_color1.B, m_color1.A),
                MiddleColor = new LRColor(m_color2.R, m_color2.G, m_color2.B, m_color2.A),
                TopColor = new LRColor(m_color3.R, m_color3.G, m_color3.B, m_color3.A)
            };
            if (SkyboxIntCheckbox.IsChecked == true)
            {
                if (int.TryParse(SkyboxIntBox.Text, out int intVal))
                    grad.DurationMs = intVal;
                else { await ShowMessageAsync("Error", "Invalid int value."); return; }
            }

            string selectedKey = SkyboxSelector.SelectedItem?.ToString();
            if (selectedKey != null)
                m_game.skb.SetState(selectedKey, grad);
            m_game.skb.InitialState = DefaultSkyboxSelector.SelectedItem?.ToString() ?? m_game.skb.InitialState;
            if (SkyboxFloatCheckbox.IsChecked == true)
            {
                if (float.TryParse(SkyboxFloatBox.Text, NumberStyles.Float, Ci, out float horizonOffset))
                    m_game.skb.HeightOffset = horizonOffset;
                else { await ShowMessageAsync("Error", "Invalid horizon offset value."); return; }
            }
            else
            {
                m_game.skb.HeightOffset = null;
            }
            var defGrad = m_game.skb.GetState(m_game.skb.InitialState);
            m_game.skbmesh = Utils.GenerateSKBMesh(
                new Microsoft.Xna.Framework.Color(defGrad.TopColor.R, defGrad.TopColor.G, defGrad.TopColor.B),
                new Microsoft.Xna.Framework.Color(defGrad.MiddleColor.R, defGrad.MiddleColor.G, defGrad.MiddleColor.B),
                new Microsoft.Xna.Framework.Color(defGrad.BottomColor.R, defGrad.BottomColor.G, defGrad.BottomColor.B),
                m_game.skb.HeightOffset);
            if (!m_edits.Contains("SKB")) m_edits.Add("SKB");
        }

        // ── PWB tab handlers ──────────────────────────────────────────────────────
        private void PWBList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (m_game == null) return;
            var selected = PWBListBox.SelectedItems?.Cast<Brick>().Where(b => b != null).ToList() ?? new List<Brick>();
            m_game.SelectedBrickIndices = selected.Select(b => b.index).ToList();
            m_game.SelectedBricksColored = selected.Select(b => b.colored).ToList();
            RefreshSelectedBrickFields();
        }

        private void BrickPos_LostFocus(object sender, RoutedEventArgs e)
        {
            if (m_game?.pwb == null) return;
            var sel = PWBListBox.SelectedItems?.Cast<Brick>().ToList();
            if (sel?.Count != 1) return;
            var brick = sel[0];
            if (!float.TryParse(BrickXtextBox.Text, NumberStyles.Float, Ci, out float x)) return;
            if (!float.TryParse(BrickYtextBox.Text, NumberStyles.Float, Ci, out float y)) return;
            if (!float.TryParse(BrickZtextBox.Text, NumberStyles.Float, Ci, out float z)) return;
            LRVector3 currentPosition = brick.colored
                ? m_game.pwb.ColorBricks[brick.index].Position
                : m_game.pwb.WhiteBricks[brick.index].Position;
            if (currentPosition != null &&
                Math.Abs(currentPosition.X - x) < 0.0001f &&
                Math.Abs(currentPosition.Y - y) < 0.0001f &&
                Math.Abs(currentPosition.Z - z) < 0.0001f)
            {
                return;
            }

            if (brick.colored) m_game.pwb.ColorBricks[brick.index].Position = new LRVector3(x, y, z);
            else m_game.pwb.WhiteBricks[brick.index].Position = new LRVector3(x, y, z);
            MarkPwbEdited();
            RefreshPWBCore(true);
        }

        private void BrickColor_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (m_refreshingSelectionFields) return;
            if (m_game?.pwb == null) return;
            var sel = PWBListBox.SelectedItems?.Cast<Brick>().ToList();
            if (sel == null || sel.Count == 0) return;
            string newColor = BrickColorComboBox.SelectedItem?.ToString();
            if (newColor == null) return;
            // Changing colors not fully implemented here; mark as edited
            MarkPwbEdited();
        }

        private void BrickDelete_Click(object sender, RoutedEventArgs e) => DeleteSelectedBricks();

        private async void BrickAdd_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.pwb == null) { await ShowMessageAsync("Error", "No PWB loaded."); return; }
            m_game.placing = true;
            m_game.placingmodel = m_game.pupbrick;
            BrickplaceStopButton.IsVisible = true;
            Brickplacelabel.IsVisible = true;
            MainTabControl.IsEnabled = false;
        }

        private void BrickplaceStop_Click(object sender, RoutedEventArgs e) => StopPlacing();

        public void StopPlacing()
        {
            if (m_game == null) return;
            m_game.placing = false;
            Dispatcher.UIThread.Post(() =>
            {
                BrickplaceStopButton.IsVisible = false;
                Brickplacelabel.IsVisible = false;
                MainTabControl.IsEnabled = true;
                RefreshPWBCore(false);
            });
        }

        // ── RRB tab handlers ──────────────────────────────────────────────────────
        private void RRBList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (m_game == null) return;
            if (RRBListView.SelectedItem is not RrbEntry entry)
            {
                m_game.editingRRBindex = -1;
                m_game.selectedRRBPointIndex = -1;
                RRBNodeListBox.ItemsSource = null;
                return;
            }

            m_game.editingRRBindex = entry.Index;
            m_game.selectedRRBPointIndex = -1;
            if (entry.Index >= 0 && entry.Index < m_game.rrbs.Count)
            {
                var rrb = m_game.rrbs[entry.Index];
                RRBNodeListBox.ItemsSource = BuildRrbNodeEntries(rrb);
            }
        }

        private void RRBNodeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (m_game == null) return;
            if (RRBNodeListBox.SelectedItem is RrbNodeEntry node)
            {
                m_game.selectedRRBPointIndex = node.DisplayPointIndex;
            }
            else
            {
                m_game.selectedRRBPointIndex = -1;
            }
        }

        public void SelectRrbNode(int pathIndex, int pointIndex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (pathIndex >= 0 && pathIndex < RRBListView.ItemCount)
                    RRBListView.SelectedIndex = pathIndex;

                if (pointIndex != -1 && RRBNodeListBox.ItemsSource is IList<RrbNodeEntry> nodes)
                {
                    int rowIndex = nodes.Select((node, index) => new { node, index })
                        .FirstOrDefault(item => item.node.DisplayPointIndex == pointIndex)?.index ?? -1;
                    RRBNodeListBox.SelectedIndex = rowIndex;
                }
                else
                {
                    RRBNodeListBox.SelectedIndex = -1;
                }
            });
        }

        public void RefreshSelectedRrbNode()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (m_game == null ||
                    m_game.editingRRBindex < 0 ||
                    m_game.editingRRBindex >= m_game.rrbs.Count)
                {
                    return;
                }

                int selectedPoint = m_game.selectedRRBPointIndex;
                RRBNodeListBox.ItemsSource = BuildRrbNodeEntries(m_game.rrbs[m_game.editingRRBindex]);
                if (selectedPoint != -1 && RRBNodeListBox.ItemsSource is IList<RrbNodeEntry> nodes)
                {
                    int rowIndex = nodes.Select((node, index) => new { node, index })
                        .FirstOrDefault(item => item.node.DisplayPointIndex == selectedPoint)?.index ?? -1;
                    RRBNodeListBox.SelectedIndex = rowIndex;
                }
            });
        }

        private static List<RrbNodeEntry> BuildRrbNodeEntries(RRBFile p_rrb)
        {
            List<RrbNodeEntry> entries = p_rrb.points?
                .Select((p, i) => BuildRrbNodeEntry(p_rrb, p, i))
                .ToList() ?? new List<RrbNodeEntry>();
            entries.Add(new RrbNodeEntry
            {
                DisplayPointIndex = RRBFile.SecondaryPosePointIndex,
                Kind = "0x2A",
                NativeNodeIndex = "loop position",
                X = p_rrb.LoopPosition.X,
                Y = p_rrb.LoopPosition.Y,
                Z = p_rrb.LoopPosition.Z
            });
            return entries;
        }

        private static RrbNodeEntry BuildRrbNodeEntry(RRBFile p_rrb, VertexPTC p_point, int p_pathIndex)
        {
            string nativeIndex = p_pathIndex == 0
                ? "origin"
                : (p_pathIndex - 1).ToString(Ci);
            return new RrbNodeEntry
            {
                DisplayPointIndex = p_pathIndex,
                Kind = p_pathIndex == 0 ? "0x29" : "node",
                NativeNodeIndex = nativeIndex,
                X = p_point.Position.X,
                Y = p_point.Position.Y,
                Z = p_point.Position.Z
            };
        }

        private async void RRBAddNew_Click(object sender, RoutedEventArgs e)
        {
            var filters = new[] { new FilePickerFileType("AI Paths") { Patterns = new[] { "*.RRB" } } };
            var topLevel = TopLevel.GetTopLevel(this);
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open RRB", FileTypeFilter = filters });
            if (files.Count > 0)
            {
                string path = files[0].TryGetLocalPath();
                if (path != null)
                {
                    if (m_game.rrbs.Any(r => r.filepath == path)) { await ShowMessageAsync("Notice", "That RRB file is already loaded."); return; }
                    m_game.rrbs.Add(Loader.loadRRBFile(path));
                    refreshRRB();
                }
            }
        }

        private async void RRBSaveSelected_Click(object sender, RoutedEventArgs e)
        {
            if (RRBListView.SelectedItem is not RrbEntry entry) return;
            var rrb = m_game.rrbs[entry.Index];
            string path = await RequestSaveFileAsync("AI Paths|*.RRB", Path.GetFileName(rrb.filepath) ?? "path.RRB");
            if (path != null)
            {
                if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("RRB", rrb.rrbfile, path)))
                    rrb.filepath = path;
            }
        }

        private void RRBEditMode_Changed()
        {
            if (m_game == null) return;
            m_game.rrbEditMode = RRBEditCheckBox.IsChecked == true;
            if (!m_game.rrbEditMode)
                m_game.selectedRRBPointIndex = -1;
        }

        private async void RRBEditColor_Click(object sender, RoutedEventArgs e)
        {
            if (RRBListView.SelectedItem is not RrbEntry entry) return;
            if (entry.Index < 0 || entry.Index >= m_game.rrbs.Count) return;
            RRBFile rrb = m_game.rrbs[entry.Index];
            bool accepted = await ShowRrbColorDialog(rrb);
            if (!accepted) return;
            rrb.generatePoints();
            RRBNodeListBox.ItemsSource = BuildRrbNodeEntries(rrb);
        }

        private async Task<bool> ShowRrbColorDialog(RRBFile p_rrb)
        {
            Slider redSlider = new Slider { Minimum = 0, Maximum = 255, Value = p_rrb.color.R, Width = 180 };
            Slider greenSlider = new Slider { Minimum = 0, Maximum = 255, Value = p_rrb.color.G, Width = 180 };
            Slider blueSlider = new Slider { Minimum = 0, Maximum = 255, Value = p_rrb.color.B, Width = 180 };
            TextBox redBox = new TextBox { Width = 56, Text = p_rrb.color.R.ToString(Ci) };
            TextBox greenBox = new TextBox { Width = 56, Text = p_rrb.color.G.ToString(Ci) };
            TextBox blueBox = new TextBox { Width = 56, Text = p_rrb.color.B.ToString(Ci) };
            Border preview = new Border
            {
                Height = 32,
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Avalonia.Media.Color.FromRgb(p_rrb.color.R, p_rrb.color.G, p_rrb.color.B))
            };
            TextBlock errorText = new TextBlock { Foreground = Brushes.Red, TextWrapping = TextWrapping.Wrap };
            bool result = false;

            Window dlg = new Window
            {
                Title = "Edit AI Path Color",
                Width = 390,
                Height = 280,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false
            };

            Grid fields = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                RowDefinitions = new RowDefinitions("Auto,Auto,Auto")
            };
            Action updatePreview = () =>
            {
                byte r = (byte)Math.Round(redSlider.Value);
                byte g = (byte)Math.Round(greenSlider.Value);
                byte b = (byte)Math.Round(blueSlider.Value);
                preview.Background = new SolidColorBrush(Avalonia.Media.Color.FromRgb(r, g, b));
                redBox.Text = r.ToString(Ci);
                greenBox.Text = g.ToString(Ci);
                blueBox.Text = b.ToString(Ci);
            };
            AddColorPickerRow(fields, "R", redSlider, redBox, 0, updatePreview);
            AddColorPickerRow(fields, "G", greenSlider, greenBox, 1, updatePreview);
            AddColorPickerRow(fields, "B", blueSlider, blueBox, 2, updatePreview);

            Button okButton = new Button { Content = "OK", MinWidth = 75, Margin = new Thickness(4) };
            Button cancelButton = new Button { Content = "Cancel", MinWidth = 75, Margin = new Thickness(4) };
            okButton.Click += (_, _) =>
            {
                if (!TryReadByte(redBox.Text, out byte r) ||
                    !TryReadByte(greenBox.Text, out byte g) ||
                    !TryReadByte(blueBox.Text, out byte b))
                {
                    errorText.Text = "Enter RGB values from 0 to 255.";
                    return;
                }

                p_rrb.color = new Microsoft.Xna.Framework.Color(r, g, b);
                result = true;
                dlg.Close();
            };
            cancelButton.Click += (_, _) => dlg.Close();

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(okButton);
            buttons.Children.Add(cancelButton);

            StackPanel panel = new StackPanel { Margin = new Thickness(20), Spacing = 8 };
            panel.Children.Add(fields);
            panel.Children.Add(preview);
            panel.Children.Add(errorText);
            panel.Children.Add(buttons);
            dlg.Content = panel;
            await dlg.ShowDialog(this);
            return result;
        }

        private static void AddColorPickerRow(Grid p_grid, string p_label, Slider p_slider, TextBox p_textBox, int p_row, Action p_updatePreview)
        {
            TextBlock label = new TextBlock { Text = p_label + ":", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) };
            p_slider.Margin = new Thickness(0, 0, 8, 4);
            p_textBox.Margin = new Thickness(0, 0, 0, 4);
            p_slider.ValueChanged += (_, _) => p_updatePreview();
            p_textBox.LostFocus += (_, _) =>
            {
                if (!TryReadByte(p_textBox.Text, out byte value))
                {
                    value = (byte)Math.Round(p_slider.Value);
                    p_textBox.Text = value.ToString(Ci);
                }

                p_slider.Value = value;
                p_updatePreview();
            };
            Grid.SetColumn(label, 0);
            Grid.SetRow(label, p_row);
            Grid.SetColumn(p_slider, 1);
            Grid.SetRow(p_slider, p_row);
            Grid.SetColumn(p_textBox, 2);
            Grid.SetRow(p_textBox, p_row);
            p_grid.Children.Add(label);
            p_grid.Children.Add(p_slider);
            p_grid.Children.Add(p_textBox);
        }

        private static bool TryReadByte(string p_text, out byte p_value)
        {
            p_value = 0;
            return int.TryParse(p_text, NumberStyles.Integer, Ci, out int value) &&
                value >= byte.MinValue &&
                value <= byte.MaxValue &&
                (p_value = (byte)value) == value;
        }

        private void RRBUnloadSelected_Click(object sender, RoutedEventArgs e)
        {
            if (RRBListView.SelectedItem is not RrbEntry entry) return;
            m_game.rrbs.RemoveAt(entry.Index);
            m_game.editingRRBindex = -1;
            m_game.selectedRRBPointIndex = -1;
            refreshRRB();
        }

        private void RRBUnloadAll_Click(object sender, RoutedEventArgs e)
        {
            m_game.rrbs.Clear();
            m_game.editingRRBindex = -1;
            m_game.selectedRRBPointIndex = -1;
            refreshRRB();
        }

        // ── Triggers tab handlers ─────────────────────────────────────────────────
        private void TriggerDisplay_Changed(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (m_game == null) return;
            if (sender == TriggerEnvironmentCheckBox) m_game.doDrawEnvironmentTRB = TriggerEnvironmentCheckBox.IsChecked == true;
            else if (sender == TriggerMainCheckBox) m_game.doDrawMainTRB = TriggerMainCheckBox.IsChecked == true;
        }

        private List<TriggerEntry> BuildTriggerEntries()
        {
            List<TriggerEntry> entries = new List<TriggerEntry>();
            AddTriggerEntries(entries, "ENVIRON", m_game?.environmentTriggerFile);
            AddTriggerEntries(entries, "MAIN", m_game?.mainTriggerFile);
            return entries;
        }

        private static void AddTriggerEntries(List<TriggerEntry> p_entries, string p_source, TRB p_trb)
        {
            if (p_trb?.Triggers == null)
            {
                return;
            }

            for (int i = 0; i < p_trb.Triggers.Length; i++)
            {
                TRB_Unknown27 record = p_trb.Triggers[i];
                if (record == null)
                {
                    continue;
                }

                LRVector3 position = record.HasPosition ? record.Position : null;
                p_entries.Add(new TriggerEntry
                {
                    Source = p_source,
                    Index = i,
                    Class = GetTriggerClass(record),
                    X = position != null ? position.X : (float?)null,
                    Y = position != null ? position.Y : (float?)null,
                    Z = position != null ? position.Z : (float?)null,
                    Radius = record.Radius,
                    Name = string.IsNullOrWhiteSpace(record.Name) ? "" : record.Name,
                    Int2B = record.EventId
                });
            }
        }

        private static string GetTriggerClass(TRB_Unknown27 p_record)
        {
            if (!string.IsNullOrWhiteSpace(p_record.Name))
            {
                return "Named";
            }
            if (p_record.MirrorRegistration)
            {
                return "Ambient";
            }
            return "Main";
        }

        // ── Animated objects tab handlers ─────────────────────────────────────────
        private void AnimatedObjectList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            AnimatedObjectAnimationComboBox.ItemsSource = null;
            AnimatedObjectAnimationComboBox.IsEnabled = false;
            AnimatedObjectRunButton.IsEnabled = false;

            if (AnimatedObjectListBox.SelectedItem is not AnimatedObjectEntry selectedEntry)
            {
                AnimatedObjectStatusLabel.Text = "No animated object selected.";
                return;
            }

            if (m_game != null)
            {
                m_game.ClearTriggerSelection();
                m_game.selectedViewerObject = ViewerSelectionType.SceneObject;
                m_game.selectedSceneObjectId = selectedEntry.Id;
                m_game.selectedStartPositionKey = -1;
                m_game.selectedCheckpointIndex = -1;
                m_game.selectedRRBPointIndex = -1;
            }

            AnimatedObjectAnimationComboBox.ItemsSource = selectedEntry.AvailableAnimations;
            AnimatedObjectAnimationComboBox.IsEnabled = selectedEntry.AvailableAnimations.Count > 0;
            AnimatedObjectRunButton.IsEnabled = selectedEntry.AvailableAnimations.Count > 0;

            if (selectedEntry.AvailableAnimations.Count > 0)
            {
                var preferred = selectedEntry.ObjectType == AnimatedObjectType.AnimatedModel
                    ? selectedEntry.AvailableAnimations.FirstOrDefault(a => a.Kind == AnimatedObjectAnimationKind.Transform)
                    : null;
                AnimatedObjectAnimationComboBox.SelectedItem = preferred ?? selectedEntry.AvailableAnimations[0];
            }

            AnimatedObjectStatusLabel.Text =
                selectedEntry.ObjectName + "\nModel: " + selectedEntry.ModelName +
                "\nType: " + selectedEntry.ObjectType +
                "\nAnimations: " + selectedEntry.AvailableAnimations.Count.ToString(Ci);
        }

        private void AnimatedObjectAnimation_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

        private void AnimatedObjectRun_Click(object sender, RoutedEventArgs e)
        {
            if (m_game == null) return;
            if (AnimatedObjectListBox.SelectedItem is not AnimatedObjectEntry selectedEntry) return;
            if (AnimatedObjectAnimationComboBox.SelectedItem is not AnimatedObjectAnimationOption selectedAnim) return;
            m_game.PlayAnimatedObject(selectedEntry, selectedAnim, AnimatedObjectLoopCheckBox.IsChecked == true);
            if (selectedEntry.ObjectType == AnimatedObjectType.AnimatedModel) animatedObjectsToolStripItemChecked = true;
            else staticObjectsToolStripItemChecked = true;
            AnimatedObjectStatusLabel.Text = "Running " + selectedAnim.DisplayName + "\nObject: " + selectedEntry.ObjectName + "\nLoop: " + (AnimatedObjectLoopCheckBox.IsChecked == true ? "Yes" : "No");
        }

        // ── Debug tab handlers ────────────────────────────────────────────────────
        private void DebugLoadParts_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.loadedmodel?.parts == null) return;
            DebugListView.ItemsSource = m_game.loadedmodel.parts
                .Select((p, i) => new DebugPartItem { Index = i, Name = "Part " + i, Visible = p.visible })
                .ToList();
        }

        private void DebugApplyVisibility_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.loadedmodel?.parts == null) return;
            var items = (DebugListView.ItemsSource as IEnumerable<DebugPartItem>)?.ToList();
            if (items == null) return;
            foreach (var item in items)
            {
                if (item.Index < m_game.loadedmodel.parts.Count)
                    m_game.loadedmodel.parts[item.Index].visible = item.Visible;
            }
        }

        // ── Tab selection → editmode ──────────────────────────────────────────────
        private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ReferenceEquals(e.Source, MainTabControl)) return;
            if (m_game == null) return;
            m_game.editmode = MainTabControl.SelectedIndex switch
            {
                2 => 1, // Powerups
                3 => 2, // AI Paths
                _ => 0
            };
            m_game.placing = false;
            DeselectBricks();
            m_game.ClearViewerSelection();
        }

        // ── Window closing ────────────────────────────────────────────────────────
        private async void Window_Closing(object sender, WindowClosingEventArgs e)
        {
            if (m_forceClose) return;
            if (m_edits.Count > 0)
            {
                e.Cancel = true;
                bool ok = await ShowConfirmAsync("Warning", "You have unsaved changes in: " + string.Join(", ", m_edits) + "\nDiscard and exit?");
                if (!ok)
                {
                    return;
                }

                Settings.Default.SetWindowSize((int)Width, (int)Height);
                Settings.Default.Save();
                m_edits.Clear();
                m_forceClose = true;
                m_game?.Exit();
                Dispatcher.UIThread.Post(Close);
            }
            else
            {
                Settings.Default.SetWindowSize((int)Width, (int)Height);
                Settings.Default.Save();
                m_forceClose = true;
                m_game?.Exit();
                Dispatcher.UIThread.Post(Close);
            }
        }

        // ── Dialog helpers ────────────────────────────────────────────────────────
        private Task ShowMessageAsync(string title, string message) => ShowDialogInternal(title, message, false);
        private Task<bool> ShowConfirmAsync(string title, string message) => ShowDialogInternal(title, message, true);

        private async Task<bool> ShowDialogInternal(string title, string message, bool isConfirm)
        {
            bool result = false;
            var dlg = new Window
            {
                Title = title,
                Width = 400,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false
            };
            var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            var btnOk = new Button { Content = isConfirm ? "Yes" : "OK", MinWidth = 75, Margin = new Thickness(4) };
            btnOk.Click += (_, _) => { result = true; dlg.Close(); };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            buttons.Children.Add(btnOk);
            if (isConfirm)
            {
                var btnNo = new Button { Content = "No", MinWidth = 75, Margin = new Thickness(4) };
                btnNo.Click += (_, _) => { result = false; dlg.Close(); };
                buttons.Children.Add(btnNo);
            }
            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(text);
            panel.Children.Add(buttons);
            dlg.Content = panel;
            await dlg.ShowDialog(this);
            return result;
        }

        // ── Helper types ──────────────────────────────────────────────────────────
        public class DebugPartItem
        {
            public int Index { get; set; }
            public string Name { get; set; }
            public bool Visible { get; set; }
            public override string ToString() => Name + (Visible ? " [visible]" : " [hidden]");
        }

    }
}
