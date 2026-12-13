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
using LR1TrackEditor.Scene;
using LR1Tools.Scene.Contracts;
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
        private bool m_updatingGameplayFields;
        private int m_openFileRequestPending;
        private readonly object m_editLock = new object();
        private readonly TrackEditHistory m_editHistory = new TrackEditHistory();
        private readonly Dictionary<object, string> m_assetKeys = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<string, (string Format, string Path)> m_editAssets = new Dictionary<string, (string, string)>();

        // SKB gradient colors (stored as Avalonia Color for display)
        private Avalonia.Media.Color m_color1 = Avalonia.Media.Color.FromRgb(100, 100, 100);
        private Avalonia.Media.Color m_color2 = Avalonia.Media.Color.FromRgb(100, 100, 100);
        private Avalonia.Media.Color m_color3 = Avalonia.Media.Color.FromRgb(100, 100, 100);

        // ── Construction ─────────────────────────────────────────────────────────
        public EditorWindow()
        {
            InitializeComponent();
            AddHandler(InputElement.KeyDownEvent, EditorWindow_KeyDown, RoutingStrategies.Tunnel);
            AddHandler(InputElement.KeyUpEvent, EditorWindow_KeyUp, RoutingStrategies.Tunnel);
            Closed += (_, _) => m_clipboardScreenshot?.Dispose();

            (int w, int h) = Settings.Default.GetWindowSize();
            Width = w;
            Height = h;

            Opened += (_, _) =>
            {
                m_containsFocus = true;
                m_ready.Set();
            };
            Activated += (_, _) => m_containsFocus = true;
            Deactivated += (_, _) =>
            {
                m_containsFocus = false;
                UpdateScreenshotShortcut(false, false);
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
        public bool IsTextureTransparencyChecked { get; private set; } = true;
        public bool IsVertexColorsChecked { get; private set; } = true;
        public bool IsPowerupsChecked { get; private set; } = true;
        public bool IsAIPathsChecked { get; private set; } = true;
        public bool IsGhostPathsChecked { get; private set; } = true;
        public bool IsStaticObjectsChecked { get; private set; } = false;
        public bool IsAnimatedObjectsChecked { get; private set; } = false;
        public bool IsCollisionChecked { get; private set; } = false;
        public bool IsCheckpointMeshesChecked { get; private set; } = true;
        public bool IsTriggerVolumesChecked { get; private set; } = true;
        public bool IsStartPositionsChecked { get; private set; } = true;
        public bool IsCheckpointsChecked { get; private set; } = true;
        public bool IsHazardsChecked { get; private set; } = true;
        public bool IsEmittersChecked { get; private set; } = true;
        private (bool Collision, bool Checkpoints, bool Triggers)? m_hiddenBoundingVolumeSelection;

        private void UpdateViewMenuChecks()
        {
            if (m_game != null)
            {
                IsSkyboxChecked = m_game.doDrawSKB;
                IsTexturesChecked = m_game.doTextures;
                IsTextureTransparencyChecked = m_game.doTextureTransparency;
                IsVertexColorsChecked = m_game.doVertexColors;
                IsPowerupsChecked = m_game.doDrawPWB;
                IsAIPathsChecked = m_game.doDrawRRB;
                IsGhostPathsChecked = m_game.doDrawGHB;
                IsStaticObjectsChecked = m_game.doDrawStaticObj;
                IsAnimatedObjectsChecked = m_game.doDrawAnimObj;
                IsCollisionChecked = m_game.doDrawCollision;
                IsCheckpointMeshesChecked = m_game.doDrawCheckpointCollision;
                IsTriggerVolumesChecked = m_game.doDrawTriggerCollision;
                IsStartPositionsChecked = m_game.doDrawSPB;
                IsCheckpointsChecked = m_game.doDrawCPB;
                IsHazardsChecked = m_game.doDrawHZB;
                IsEmittersChecked = m_game.doDrawEMB;
            }

            MenuSkybox.IsChecked = IsSkyboxChecked;
            MenuTextures.IsChecked = IsTexturesChecked;
            MenuTextureTransparency.IsChecked = IsTextureTransparencyChecked;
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
                    GeneralTexturesCheckBox.IsChecked = IsTexturesChecked;
                    GeneralTextureTransparencyCheckBox.IsChecked = IsTextureTransparencyChecked;
                    GeneralVertexColorsCheckBox.IsChecked = IsVertexColorsChecked;
                    GeneralSkyboxesCheckBox.IsChecked = IsSkyboxChecked;
                    int routeDisplayCount = (IsAIPathsChecked ? 1 : 0) + (IsGhostPathsChecked ? 1 : 0) +
                        (IsStartPositionsChecked ? 1 : 0) + (IsCheckpointsChecked ? 1 : 0) +
                        (IsCheckpointMeshesChecked ? 1 : 0);
                    GeneralAIPathsCheckBox.IsChecked = routeDisplayCount == 0 ? false : routeDisplayCount == 5 ? true : null;
                    int routeObjectCount = (IsStartPositionsChecked ? 1 : 0) +
                        (IsCheckpointsChecked ? 1 : 0) + (IsHazardsChecked ? 1 : 0);
                    GeneralRacerRouteObjectsCheckBox.IsChecked = routeObjectCount == 0 ? false : routeObjectCount == 3 ? true : null;
                    GeneralEmittersCheckBox.IsChecked = IsEmittersChecked;
                    CollisionVolumesCheckBox.IsChecked = IsCollisionChecked;
                    CheckpointVolumesCheckBox.IsChecked = IsCheckpointMeshesChecked;
                    TriggerVolumesCheckBox.IsChecked = IsTriggerVolumesChecked;
                    GeneralBoundingVolumesCheckBox.IsChecked = GetBoundingVolumesState();
                    if (m_game != null)
                    {
                        GeneralTriggerVolumesCheckBox.IsChecked = m_game.doDrawEnvironmentTRB == m_game.doDrawMainTRB
                            ? m_game.doDrawEnvironmentTRB : null;
                        TriggerEnvironmentCheckBox.IsChecked = m_game.doDrawEnvironmentTRB;
                        TriggerMainCheckBox.IsChecked = m_game.doDrawMainTRB;
                    }
                    GeneralPowerupBricksCheckBox.IsChecked = IsPowerupsChecked;
                    GeneralFoVTextBox.Text = Settings.Default.FoV.ToString(Ci);
                    GeneralRenderDistanceTextBox.Text = Settings.Default.RenderDistance.ToString(Ci);
                    GeneralShowConsoleCheckBox.IsChecked = Settings.Default.ShowConsole;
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
        public void updateCameraPosition(Microsoft.Xna.Framework.Vector3 position, float pitch, float yaw)
        {
            Dispatcher.UIThread.Post(() =>
            {
                CameraPositionLabel.Text = string.Format(Ci, "Camera: {0:F1}, {1:F1}, {2:F1}", position.X, position.Y, position.Z);
                // Camera controls store angles in multiples of pi; the view
                // uses a fixed Z-up vector and therefore has no camera roll.
                CameraOrientationLabel.Text = string.Format(Ci, "Pitch: {0:F1}°  Yaw: {1:F1}°  Roll: 0.0°",
                    pitch * 180f, MathF.IEEERemainder(yaw * 180f, 360f));
                CameraSpeedLabel.Text = string.Format(Ci, "Speed: {0:F2}", InputHandler.flyspeed);
            });
        }

        public void doTexturesChanged(bool value)
        {
            IsTexturesChecked = value;
            SaveDisplaySettings();
        }

        public void doVertexColorsChanged(bool value)
        {
            IsVertexColorsChecked = value;
            SaveDisplaySettings();
        }

        public void ClearEdits(string format = null)
        {
            lock (m_editLock)
            {
                if (format == null)
                {
                    // A full reload replaces native document instances. Commands against
                    // the old instances cannot safely be replayed into the new scene.
                    m_editHistory.Reset();
                    m_assetKeys.Clear();
                    m_editAssets.Clear();
                    ClearSaveSources();
                }
                else
                {
                    string[] keys = m_editAssets
                        .Where(item => string.Equals(item.Value.Format, format, StringComparison.OrdinalIgnoreCase))
                        .Select(item => item.Key)
                        .ToArray();
                    m_editHistory.ForgetAssetKeys(keys);
                    ForgetSaveSources(keys);
                    foreach (string key in keys) m_editAssets.Remove(key);
                    object[] assets = m_assetKeys.Where(item => keys.Contains(item.Value)).Select(item => item.Key).ToArray();
                    foreach (object asset in assets) m_assetKeys.Remove(asset);
                }
            }
            UpdateHistoryMenu();
        }

        public void RecordAppliedEdit(string format, object asset, string path, string description, Action redo, Action undo)
        {
            if (asset == null || redo == null || undo == null) return;
            RecordAppliedMultiEdit(new[] { (format, asset, path) }, description, redo, undo);
        }

        private void RecordAppliedMultiEdit(
            IEnumerable<(string Format, object Asset, string Path)> assets,
            string description, Action redo, Action undo)
        {
            List<(string Format, object Asset, string Path)> assetList = assets
                .Where(item => item.Asset != null).ToList();
            lock (m_editLock)
            {
                List<string> keys = new List<string>();
                foreach ((string format, object asset, string path) in assetList)
                {
                    if (!m_assetKeys.TryGetValue(asset, out string key))
                    {
                        key = Guid.NewGuid().ToString("N");
                        m_assetKeys.Add(asset, key);
                    }
                    m_editAssets[key] = (format, path ?? string.Empty);
                    RememberSaveSource(key, path);
                    keys.Add(key);
                }
                if (keys.Count == 0) return;
                m_editHistory.RecordApplied(new DelegateTrackEditCommand(description,
                    () => { redo(); foreach (string format in assetList.Select(item => item.Format).Distinct()) RefreshAfterEdit(format); },
                    () => { undo(); foreach (string format in assetList.Select(item => item.Format).Distinct()) RefreshAfterEdit(format); },
                    keys));
            }
            UpdateHistoryMenu();
        }

        private void RefreshAfterEdit(string format)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (format == "PWB") refreshPWB(false);
                else if (format == "RRB") RefreshSelectedRrbNode();
                else if (format == "WDB") refreshWDB();
                else if (format == "SKB") { UpdateSkyboxMesh(); refreshSKB(); }
                else if (format == "HZB" || format == "TRB") refreshTRB();
            });
        }

        private string[] GetDirtyFileLabels()
        {
            lock (m_editLock)
                return m_editHistory.GetDirtyAssetKeys()
                    .Where(m_editAssets.ContainsKey)
                    .Select(key => string.IsNullOrWhiteSpace(m_editAssets[key].Path)
                        ? m_editAssets[key].Format + " (unsaved)"
                        : Path.GetFileName(m_editAssets[key].Path))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
        }

        private void MarkAssetSaved(object asset, string path)
        {
            if (asset == null) return;
            lock (m_editLock)
            {
                if (!m_assetKeys.TryGetValue(asset, out string key)) return;
                (string format, _) = m_editAssets[key];
                m_editAssets[key] = (format, path ?? string.Empty);
                RememberSavedSource(key, path);
                m_editHistory.MarkAssetSaved(key);
            }
            UpdateHistoryMenu();
        }

        private void UpdateHistoryMenu()
        {
            Dispatcher.UIThread.Post(() =>
            {
                lock (m_editLock)
                {
                    MenuUndo.IsEnabled = m_editHistory.CanUndo;
                    MenuRedo.IsEnabled = m_editHistory.CanRedo;
                }
                string[] dirty = GetDirtyFileLabels();
                DirtyFilesLabel.Text = dirty.Length == 0 ? "" : "Unsaved: " + string.Join(", ", dirty);
            });
        }

        private void UndoEdit()
        {
            lock (m_editLock) m_editHistory.Undo();
            UpdateHistoryMenu();
        }

        private void RedoEdit()
        {
            lock (m_editLock) m_editHistory.Redo();
            UpdateHistoryMenu();
        }

        public void UndoFromViewer() => Dispatcher.UIThread.Post(UndoEdit);

        public void RedoFromViewer() => Dispatcher.UIThread.Post(RedoEdit);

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
            Dispatcher.UIThread.Post(() => MainTabControl.IsEnabled = value && m_loadRequestsPending == 0);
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
                TrackCameraPathVisibility(cameraPath);
                GeneralCameraPathCheckBox.DataContext = cameraPath;
                GeneralCameraPathCheckBox.IsEnabled = cameraPath != null;
                CameraPathStatusLabel.Text = m_game.sceneDocument?.Assets
                    .LastOrDefault(asset => asset.Role == "CameraRigBasename")?.Detail ?? "No track camera imported.";
            });
        }

        public async void refreshWDB()
        {
            refreshCameraPaths();
            if (m_game == null) return;
            try
            {
                await m_game.InvokeOnGameThreadAsync(() =>
                {
                    m_game.RebuildSceneObjects();
                    m_game.RebuildAnimatedObjects();
                    var staticItems = m_game.sceneObjects
                        .Where(item => item.ObjectType != AnimatedObjectType.AnimatedModel)
                        .OrderBy(item => item.SceneName, StringComparer.InvariantCultureIgnoreCase)
                        .ThenBy(item => item.ObjectName, StringComparer.InvariantCultureIgnoreCase).ToList();
                    var animatedItems = m_game.animatedObjects
                        .OrderBy(item => item.SceneName, StringComparer.InvariantCultureIgnoreCase)
                        .ThenBy(item => item.ObjectName, StringComparer.InvariantCultureIgnoreCase).ToList();
                    int animCount = m_game.GetAnimatedSceneModelCount();
                    // The UI binds completed snapshots; it never rebuilds render-owned collections.
                    Dispatcher.UIThread.Post(() =>
                    {
                        StaticObjectListBox.ItemsSource = staticItems;
                        StaticObjectStatusLabel.Text = staticItems.Count == 0 ? "No static objects loaded."
                            : staticItems.Count.ToString(Ci) + " static objects loaded.";
                        if (animCount > 0) animatedObjectsToolStripItemChecked = true;
                        AnimatedObjectListBox.ItemsSource = animatedItems;
                        AnimatedObjectAnimationComboBox.IsEnabled = false;
                        AnimatedObjectRunButton.IsEnabled = false;
                        AnimatedObjectStatusLabel.Text = animatedItems.Count == 0
                            ? (animCount > 0 ? animCount.ToString(Ci) + " animated scene models loaded. No resolvable animation data matched."
                                : "No animated scene models loaded.")
                            : animatedItems.Count.ToString(Ci) + " animatable objects loaded.\n"
                                + animCount.ToString(Ci) + " animated scene models visible.";
                        if (AnimatedObjectListBox.ItemCount > 0)
                            AnimatedObjectListBox.SelectedIndex = 0;
                    });
                });
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Scene object refresh failed: " + ex);
            }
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
                MainTabControl.SelectedItem = TriggersTabItem;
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
                    MainTabControl.SelectedItem = AnimatedObjectsTabItem;
                    AnimatedObjectListBox.SelectedItem = (AnimatedObjectListBox.ItemsSource as IEnumerable<AnimatedObjectEntry>)?.FirstOrDefault(entry =>
                        string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));
                    return;
                }

                MainTabControl.SelectedItem = StaticObjectsTabItem;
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
				TargetPointsCheckBox.IsChecked = m_game.doDrawTargetPoints;
                TriggerEnvironmentCheckBox.IsEnabled = m_game.environmentTriggerFile != null;
                TriggerMainCheckBox.IsEnabled = m_game.mainTriggerFile != null;
				TargetPointsCheckBox.IsEnabled = m_game.targetPointFile != null;
                TriggerEnvironmentStatusLabel.Text = m_game.environmentTriggerFile != null
                    ? "Loaded: " + (string.IsNullOrWhiteSpace(m_game.currentEnvironmentTriggerPath) ? "<unknown>" : Path.GetFileName(m_game.currentEnvironmentTriggerPath))
                    : "No environment trigger loaded.";
                TriggerMainStatusLabel.Text = m_game.mainTriggerFile != null
                    ? "Loaded: " + (string.IsNullOrWhiteSpace(m_game.currentMainTriggerPath) ? "<unknown>" : Path.GetFileName(m_game.currentMainTriggerPath))
                    : "No main trigger loaded.";
				TargetPointsStatusLabel.Text = m_game.targetPointFile != null
					? "Loaded: " + (string.IsNullOrWhiteSpace(m_game.currentTargetPointPath) ? "<unknown>" : Path.GetFileName(m_game.currentTargetPointPath))
					: "No target-point list loaded.";
                TriggerListBox.ItemsSource = BuildTriggerEntries();
                SyncDisplayGroupChecks();
				string selectedInteractionId = (GameplayInteractionListBox.SelectedItem as GameplayInteractionEntry)?.Binding?.Interaction?.Id;
				List<GameplayInteractionEntry> gameplayInteractions = GameplayInteractionBinding.Bind(
					m_game.sceneDocument?.Scene,
					m_game.hzb,
					m_game.environmentTriggerFile,
					m_game.mainTriggerFile)
					.Select(binding => new GameplayInteractionEntry { Binding = binding })
					.ToList();
				GameplayInteractionListBox.ItemsSource = gameplayInteractions;
				GameplayInteractionEntry selectedInteraction = gameplayInteractions.FirstOrDefault(item =>
					string.Equals(item.Binding.Interaction.Id, selectedInteractionId, StringComparison.OrdinalIgnoreCase));
				if (selectedInteraction != null) GameplayInteractionListBox.SelectedItem = selectedInteraction;
				else if (gameplayInteractions.Count > 0) GameplayInteractionListBox.SelectedIndex = 0;
				else
				{
					GameplayDetailsPanel.IsVisible = false;
					m_game.selectedGameplayInteraction = null;
				}
				List<ProjectileInteractionEntry> interactions = m_game.sceneDocument?.Scene?.ProjectileInteractions
					.Select(item => new ProjectileInteractionEntry { Interaction = item }).ToList() ?? new List<ProjectileInteractionEntry>();
				InteractiveListBox.ItemsSource = interactions;
				InteractiveStatusLabel.Text = gameplayInteractions.Count.ToString(Ci) + " gameplay interaction(s) and "
					+ interactions.Count.ToString(Ci) + " projectile-enabled surface(s) resolved.";
            });
        }

        private void GameplayInteraction_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            GameplayInteractionEntry selected = GameplayInteractionListBox.SelectedItem as GameplayInteractionEntry;
            m_game.selectedGameplayInteraction = selected?.Binding;
            PopulateGameplayFields(selected);
        }

        private void PopulateGameplayFields(GameplayInteractionEntry entry)
        {
            m_updatingGameplayFields = true;
            try
            {
                GameplayDetailsPanel.IsVisible = entry != null;
                if (entry == null) return;
                GameplayInteractionBinding binding = entry.Binding;
                TrackShortcutInteraction interaction = binding.Interaction;
                HZB_SpinningHazard spinning = binding.Hazard?.SpinningData;

                GameplayTitleLabel.Text = entry.Kind;
                GameplayEffectLabel.Text = "Effect: " + entry.EffectText;
                GameplaySourceLabel.Text = "Native source: " + entry.SourceText + " in " + Path.GetFileName(interaction.SourcePath)
                    + "\nTrigger: " + entry.TriggerText;
                GameplayReadOnlyLabel.Text = binding.ReadOnlyReason;
                GameplayReadOnlyLabel.IsVisible = !string.IsNullOrWhiteSpace(binding.ReadOnlyReason);
                GameplayHazardFieldsPanel.IsVisible = binding.CanEditHazard;
                GameplayEventTextBox.Text = binding.ActivationEventId.ToString(Ci);
                GameplayModelTextBox.Text = binding.IsLightning ? spinning?.Model ?? string.Empty
                    : binding.IsMagnet ? binding.Hazard?.FlyingModel ?? string.Empty : string.Empty;

                GameplayFixedPositionCheckBox.IsVisible = binding.IsLightning;
                GameplayFixedPositionCheckBox.IsChecked = spinning?.HasPosition == true;
                GameplayPositionPanel.IsVisible = binding.IsLightning && spinning?.HasPosition == true;
                GameplayPositionXTextBox.Text = (spinning?.Position?.X ?? 0f).ToString("R", Ci);
                GameplayPositionYTextBox.Text = (spinning?.Position?.Y ?? 0f).ToString("R", Ci);
                GameplayPositionZTextBox.Text = (spinning?.Position?.Z ?? 0f).ToString("R", Ci);

                GameplayLightningPanel.IsVisible = binding.IsLightning && binding.CanEditHazard;
                GameplayDurationTextBox.Text = (spinning?.Duration ?? 0).ToString(Ci);
                GameplaySweepTextBox.Text = (spinning?.Rotation?.X ?? 0f).ToString("R", Ci);
                GameplayVerticalRangeTextBox.Text = (spinning?.Rotation?.Y ?? 0f).ToString("R", Ci);
                GameplayVerticalBaseTextBox.Text = (spinning?.Rotation?.Z ?? 0f).ToString("R", Ci);

                GameplayMagnetPanel.IsVisible = binding.IsMagnet && binding.CanEditHazard;
                GameplayPullTextBox.Text = (binding.Hazard?.FlyingParam1 ?? 0f).ToString("R", Ci);
                GameplayFrameLowTextBox.Text = (binding.Hazard?.FlyingParam2 ?? 0f).ToString("R", Ci);
                GameplayFrameHighTextBox.Text = (binding.Hazard?.FlyingParam3 ?? 0f).ToString("R", Ci);

                GameplayTriggerPanel.IsVisible = binding.CanEditTrigger;
                GameplayTriggerLabel.Text = entry.TriggerText;
                GameplayTriggerXTextBox.Text = (binding.Trigger?.Position?.X ?? 0f).ToString("R", Ci);
                GameplayTriggerYTextBox.Text = (binding.Trigger?.Position?.Y ?? 0f).ToString("R", Ci);
                GameplayTriggerZTextBox.Text = (binding.Trigger?.Position?.Z ?? 0f).ToString("R", Ci);
                GameplayTriggerRadiusTextBox.Text = (binding.Trigger?.Radius ?? 0f).ToString("R", Ci);

                GameplayLinksLabel.Text = entry.RelationshipText;
                GameplayAudioLabel.Text = "Audio: " + entry.AudioText;
                GameplayOwnershipLabel.Text = "Source evidence: "
                    + (interaction.Metadata.TryGetValue("DefinitionSource", out string source) ? source : "native track data")
                    + "; audio ownership: "
                    + (interaction.Metadata.TryGetValue("AudioOwnership", out string audioOwner) ? audioOwner : "not resolved");
                GameplayGoToTriggerButton.IsEnabled = binding.Trigger != null;
                GameplayGoToObjectButton.IsEnabled = !string.IsNullOrWhiteSpace(entry.FirstLinkedObjectId);
                GameplaySaveHazardButton.IsEnabled = binding.CanEditHazard && !string.IsNullOrWhiteSpace(m_game.currentHZBfile);
                GameplaySaveTriggerButton.IsEnabled = binding.CanEditTrigger && !string.IsNullOrWhiteSpace(
                    string.Equals(binding.TriggerSource, "MAIN", StringComparison.OrdinalIgnoreCase)
                        ? m_game.currentMainTriggerPath : m_game.currentEnvironmentTriggerPath);
            }
            finally
            {
                m_updatingGameplayFields = false;
            }
        }

        private void GameplayField_Changed(object sender, RoutedEventArgs e)
        {
            if (m_updatingGameplayFields || GameplayInteractionListBox.SelectedItem is not GameplayInteractionEntry entry) return;
            GameplayInteractionBinding binding = entry.Binding;
            HazardEditState beforeHazard = HazardEditState.Capture(binding);
            TriggerEditState beforeTrigger = TriggerEditState.Capture(binding);

            if (binding.CanEditHazard)
            {
                if (int.TryParse(GameplayEventTextBox.Text, NumberStyles.Integer, Ci, out int eventId))
                {
                    binding.SetActivationEventId(eventId);
                }

                if (binding.IsLightning && binding.Hazard?.SpinningData != null)
                {
                    HZB_SpinningHazard spinning = binding.Hazard.SpinningData;
                    spinning.Model = string.IsNullOrWhiteSpace(GameplayModelTextBox.Text) ? null : GameplayModelTextBox.Text.Trim();
                    spinning.HasPosition = GameplayFixedPositionCheckBox.IsChecked == true;
                    spinning.Position ??= new LRVector3();
                    spinning.Rotation ??= new LRVector3();
                    if (TryFloat(GameplayPositionXTextBox.Text, out float x)) spinning.Position.X = x;
                    if (TryFloat(GameplayPositionYTextBox.Text, out float y)) spinning.Position.Y = y;
                    if (TryFloat(GameplayPositionZTextBox.Text, out float z)) spinning.Position.Z = z;
                    if (int.TryParse(GameplayDurationTextBox.Text, NumberStyles.Integer, Ci, out int duration) && duration > 0) spinning.Duration = duration;
                    if (TryFloat(GameplaySweepTextBox.Text, out float sweep)) spinning.Rotation.X = sweep;
                    if (TryFloat(GameplayVerticalRangeTextBox.Text, out float verticalRange)) spinning.Rotation.Y = verticalRange;
                    if (TryFloat(GameplayVerticalBaseTextBox.Text, out float verticalBase)) spinning.Rotation.Z = verticalBase;
                    GameplayPositionPanel.IsVisible = spinning.HasPosition;
                }
                else if (binding.IsMagnet && binding.Hazard != null)
                {
                    binding.Hazard.FlyingModel = string.IsNullOrWhiteSpace(GameplayModelTextBox.Text) ? string.Empty : GameplayModelTextBox.Text.Trim();
                    if (TryFloat(GameplayPullTextBox.Text, out float pull)) binding.Hazard.FlyingParam1 = pull;
                    if (TryFloat(GameplayFrameLowTextBox.Text, out float frameLow)) binding.Hazard.FlyingParam2 = frameLow;
                    if (TryFloat(GameplayFrameHighTextBox.Text, out float frameHigh)) binding.Hazard.FlyingParam3 = frameHigh;
                }
            }

            if (binding.Trigger?.HasPosition == true)
            {
                if (TryFloat(GameplayTriggerXTextBox.Text, out float triggerX)) binding.Trigger.Position.X = triggerX;
                if (TryFloat(GameplayTriggerYTextBox.Text, out float triggerY)) binding.Trigger.Position.Y = triggerY;
                if (TryFloat(GameplayTriggerZTextBox.Text, out float triggerZ)) binding.Trigger.Position.Z = triggerZ;
                if (TryFloat(GameplayTriggerRadiusTextBox.Text, out float radius) && radius >= 0f) binding.Trigger.Radius = radius;
            }

            HazardEditState afterHazard = HazardEditState.Capture(binding);
            TriggerEditState afterTrigger = TriggerEditState.Capture(binding);
            bool hazardChanged = beforeHazard != afterHazard;
            bool triggerChanged = beforeTrigger != afterTrigger;
            if (!hazardChanged && !triggerChanged) return;
            var assets = new List<(string Format, object Asset, string Path)>();
            if (hazardChanged) assets.Add(("HZB", m_game.hzb, m_game.currentHZBfile));
            if (triggerChanged)
            {
                bool main = string.Equals(binding.TriggerSource, "MAIN", StringComparison.OrdinalIgnoreCase);
                assets.Add(("TRB", main ? m_game.mainTriggerFile : m_game.environmentTriggerFile,
                    main ? m_game.currentMainTriggerPath : m_game.currentEnvironmentTriggerPath));
            }
            RecordAppliedMultiEdit(assets, "Edit gameplay interaction",
                () => { if (afterHazard != null) afterHazard.Apply(binding); if (afterTrigger != null) afterTrigger.Apply(binding); },
                () => { if (beforeHazard != null) beforeHazard.Apply(binding); if (beforeTrigger != null) beforeTrigger.Apply(binding); });
        }

        private static bool TryFloat(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, Ci, out value) && float.IsFinite(value);

        private void GameplayGoToTrigger_Click(object sender, RoutedEventArgs e)
        {
            if (GameplayInteractionListBox.SelectedItem is GameplayInteractionEntry entry && entry.Binding.Trigger != null)
                SelectTrigger(entry.Binding.TriggerSource, entry.Binding.TriggerIndex);
        }

        private void GameplayGoToObject_Click(object sender, RoutedEventArgs e)
        {
            if (GameplayInteractionListBox.SelectedItem is not GameplayInteractionEntry entry) return;
            SceneObjectEntry target = m_game.sceneObjects.FirstOrDefault(item =>
                string.Equals(item.Id, entry.FirstLinkedObjectId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.ObjectName, entry.FirstLinkedObjectId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.ModelName, entry.FirstLinkedObjectId, StringComparison.OrdinalIgnoreCase));
            if (target != null) SelectSceneObject(target.Id);
        }

        private async void GameplaySaveHazard_Click(object sender, RoutedEventArgs e) => await SaveHazardsAsync();
        private async void GameplaySaveTrigger_Click(object sender, RoutedEventArgs e)
        {
            if (GameplayInteractionListBox.SelectedItem is GameplayInteractionEntry entry)
                await SaveTriggerAsync(entry.Binding.TriggerSource);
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
                var colors = selected.Where(brick => brick.colored)
                    .Select(brick => (brick.index, Value: m_game.pwb.ColorBricks[brick.index])).ToArray();
                var whites = selected.Where(brick => !brick.colored)
                    .Select(brick => (brick.index, Value: m_game.pwb.WhiteBricks[brick.index])).ToArray();
                if (colors.Length == 0 && whites.Length == 0) return;
                var pwb = m_game.pwb;
                m_game.SelectedBrickIndices.Clear();
                void Delete()
                {
                    foreach (var brick in colors) pwb.ColorBricks.Remove(brick.Value);
                    foreach (var brick in whites) pwb.WhiteBricks.Remove(brick.Value);
                }
                void Restore()
                {
                    foreach (var brick in colors.OrderBy(item => item.index)) pwb.ColorBricks.Insert(brick.index, brick.Value);
                    foreach (var brick in whites.OrderBy(item => item.index)) pwb.WhiteBricks.Insert(brick.index, brick.Value);
                }
                Delete();
                RecordAppliedEdit("PWB", pwb, m_game.currentPWBfile, "Delete powerups", Delete, Restore);
                RefreshPWBCore(false);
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

        // Called when the user explicitly requests to open (via menu on Avalonia thread)
        private async Task OpenWithWarningAsync(int filterIndex)
        {
            string[] dirty = GetDirtyFileLabels();
            if (dirty.Length > 0)
            {
                bool ok = await ShowConfirmAsync("Warning", "You have unsaved changes in: " + string.Join(", ", dirty) + "\nDiscard and load anyway?");
                if (!ok) return;
            }
            await RequestOpenFileAsync(filterIndex);
        }

        public void OpenFileWithWarning()
        {
            // Avalonia key events and native-viewer polling can see the same shortcut.
            // Claim the request before posting so they cannot queue two dialogs.
            if (Interlocked.CompareExchange(ref m_openFileRequestPending, 1, 0) != 0)
                return;

            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    await OpenWithWarningAsync(1);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Open file failed: " + ex);
                    if (!m_forceClose)
                        await ShowMessageAsync("Open failed", ex.Message);
                }
                finally
                {
                    Interlocked.Exchange(ref m_openFileRequestPending, 0);
                }
            });
        }

        private void EditorWindow_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F12)
            {
                e.Handled = true;
                UpdateScreenshotShortcut(true, (e.KeyModifiers & KeyModifiers.Control) != 0);
                return;
            }
            if ((e.KeyModifiers & KeyModifiers.Control) != 0 && e.Key == Key.Z)
            {
                e.Handled = true;
                UndoEdit();
                return;
            }
            if ((e.KeyModifiers & KeyModifiers.Control) != 0 && e.Key == Key.Y)
            {
                e.Handled = true;
                RedoEdit();
                return;
            }
            if (e.Key == Key.O && (e.KeyModifiers & KeyModifiers.Control) != 0)
            {
                e.Handled = true;
                OpenFileWithWarning();
            }
        }

        public void ApplyRuntimeSettings()
        {
            if (m_game != null)
            {
                m_game.doTextures = Settings.Default.doTextures;
                m_game.doTextureTransparency = Settings.Default.doTextureTransparency;
                m_game.doVertexColors = Settings.Default.doVertexColors;
                m_game.doDrawSKB = Settings.Default.doSkybox;
                m_game.RefreshProjectionSettings();
            }
            UpdateViewMenuChecks();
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

            try
            {
                await LoadSelectedFileAsync(path, filterIndex);
                return path;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Open file failed: " + ex);
                if (!m_forceClose)
                    await ShowMessageAsync("Open failed", ex.Message);
                return null;
            }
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
            var all = new FilePickerFileType("Track Files") { Patterns = new[] { "*.RAB", "*.GDB", "*.WDB" } };
            return filterIndex switch
            {
                1 => new[] { new FilePickerFileType("Track Files") { Patterns = new[] { "*.RAB" } }, all },
                2 => new[] { new FilePickerFileType("3D Objects") { Patterns = new[] { "*.GDB" } }, all },
                4 => new[] { new FilePickerFileType("World Databases") { Patterns = new[] { "*.WDB" } }, all },
                _ => new[] { all }
            };
        }

        // ── Menu event handlers ───────────────────────────────────────────────────
        private void MenuOpen_Click(object sender, RoutedEventArgs e)
        {
            // Let the menu popup close before showing the native file picker.
            OpenFileWithWarning();
        }

        private void MenuUndo_Click(object sender, RoutedEventArgs e) => UndoEdit();

        private void MenuRedo_Click(object sender, RoutedEventArgs e) => RedoEdit();

        private async void MenuSaveOptions_Click(object sender, RoutedEventArgs e)
        {
            await ShowDirtySaveDialogAsync();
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
                    MarkAssetSaved(m_game.skb.Source, path);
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
                    MarkAssetSaved(m_game.skb.Source, path);
                }
            }
        }

        private async void MenuSavePowerups_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.pwb == null) { await ShowMessageAsync("Error", "No PWB loaded."); return; }
            if (!string.IsNullOrWhiteSpace(m_game.currentPWBfile))
            {
                if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("PWB", m_game.pwb, m_game.currentPWBfile)))
                    MarkAssetSaved(m_game.pwb, m_game.currentPWBfile);
            }
            else
            {
                string path = await RequestSaveFileAsync("Powerups|*.PWB", "POWERUP.PWB");
                if (path != null)
                {
                    if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("PWB", m_game.pwb, path)))
                    {
                        m_game.currentPWBfile = path;
                        MarkAssetSaved(m_game.pwb, path);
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
                    MarkAssetSaved(m_game.pwb, path);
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
            await SaveNativeBatchAsync(m_game.scenePaths
                .Where(item => !string.IsNullOrWhiteSpace(item.Value))
                .Select(item => ("WDB", (object)item.Key, item.Value)));
        }

        private async void MenuSaveObjectsAs_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.wdb == null) return;
            string path = await RequestSaveFileAsync("World Database|*.WDB", Path.GetFileName(m_game.currentWDBfile) ?? "TRACK.WDB");
            if (path != null)
            {
                if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("WDB", m_game.wdb, path)))
                {
                    m_game.currentWDBfile = path;
                    m_game.scenePaths[m_game.wdb] = path;
                    MarkAssetSaved(m_game.wdb, path);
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
                MarkAssetSaved(m_game.spb, m_game.currentSPBfile);
        }

        private async void MenuSaveCheckpoints_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.cpb == null || string.IsNullOrWhiteSpace(m_game.currentCPBfile))
            {
                await ShowMessageAsync("Error", "No writable CPB loaded.");
                return;
            }
            if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("CPB", m_game.cpb, m_game.currentCPBfile)))
                MarkAssetSaved(m_game.cpb, m_game.currentCPBfile);
        }

        private async void MenuSaveHazards_Click(object sender, RoutedEventArgs e) => await SaveHazardsAsync();

        private async Task SaveHazardsAsync()
        {
            if (m_game?.hzb == null || string.IsNullOrWhiteSpace(m_game.currentHZBfile))
            {
                await ShowMessageAsync("Error", "No writable HZB loaded.");
                return;
            }
            await SaveNativeBatchAsync(IncludeDirtyGameplayAssets(new[]
            {
                ("HZB", (object)m_game.hzb, m_game.currentHZBfile)
            }));
        }

        private async void MenuSaveTriggers_Click(object sender, RoutedEventArgs e)
        {
            var requested = new List<(string Format, object Asset, string Path)>();
            if (m_game?.environmentTriggerFile != null && !string.IsNullOrWhiteSpace(m_game.currentEnvironmentTriggerPath))
                requested.Add(("TRB", m_game.environmentTriggerFile, m_game.currentEnvironmentTriggerPath));
            if (m_game?.mainTriggerFile != null && !string.IsNullOrWhiteSpace(m_game.currentMainTriggerPath))
                requested.Add(("TRB", m_game.mainTriggerFile, m_game.currentMainTriggerPath));
            if (requested.Count == 0) { await ShowMessageAsync("Error", "No writable TRB loaded."); return; }
            await SaveNativeBatchAsync(IncludeDirtyGameplayAssets(requested));
        }

        private async Task SaveTriggerAsync(string source)
        {
            bool main = string.Equals(source, "MAIN", StringComparison.OrdinalIgnoreCase);
            TRB triggerFile = main ? m_game?.mainTriggerFile : m_game?.environmentTriggerFile;
            string path = main ? m_game?.currentMainTriggerPath : m_game?.currentEnvironmentTriggerPath;
            if (triggerFile == null || string.IsNullOrWhiteSpace(path))
            {
                await ShowMessageAsync("Error", "No writable " + source + " TRB loaded.");
                return;
            }
            await SaveNativeBatchAsync(IncludeDirtyGameplayAssets(new[]
            {
                ("TRB", (object)triggerFile, path)
            }));
        }

        private async void MenuSaveAiPaths_Click(object sender, RoutedEventArgs e)
        {
            if (m_game?.rrbs == null || m_game.rrbs.Count == 0)
            {
                await ShowMessageAsync("Error", "No writable RRB paths loaded.");
                return;
            }
            await SaveNativeBatchAsync(m_game.rrbs
                .Where(item => item?.rrbfile != null && !string.IsNullOrWhiteSpace(item.filepath))
                .Select(item => ("RRB", (object)item.rrbfile, item.filepath)));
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
            else if (mi == MenuTextureTransparency)
            {
                m_game.doTextureTransparency = newValue;
                IsTextureTransparencyChecked = newValue;
                Settings.Default.doTextureTransparency = newValue;
            }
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
            SaveDisplaySettings();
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
            SaveDisplaySettings();
        }

        private void GeneralDisplayGroup_Changed(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (m_updatingDisplayGroupChecks || m_game == null)
            {
                return;
            }

            if (sender == GeneralTexturesCheckBox)
            {
                bool value = GeneralTexturesCheckBox.IsChecked == true;
                m_game.doTextures = value;
                IsTexturesChecked = value;
                Settings.Default.doTextures = value;
                MenuTextures.IsChecked = value;
            }
            else if (sender == GeneralTextureTransparencyCheckBox)
            {
                bool value = GeneralTextureTransparencyCheckBox.IsChecked == true;
                m_game.doTextureTransparency = value;
                IsTextureTransparencyChecked = value;
                Settings.Default.doTextureTransparency = value;
                MenuTextureTransparency.IsChecked = value;
            }
            else if (sender == GeneralVertexColorsCheckBox)
            {
                bool value = GeneralVertexColorsCheckBox.IsChecked == true;
                m_game.doVertexColors = value;
                IsVertexColorsChecked = value;
                Settings.Default.doVertexColors = value;
                MenuVertexColors.IsChecked = value;
            }
            else if (sender == GeneralSkyboxesCheckBox)
            {
                bool value = GeneralSkyboxesCheckBox.IsChecked == true;
                m_game.doDrawSKB = value;
                IsSkyboxChecked = value;
                Settings.Default.doSkybox = value;
                MenuSkybox.IsChecked = value;
            }
            else if (sender == GeneralAIPathsCheckBox)
            {
                bool value = GeneralAIPathsCheckBox.IsChecked == true;
                m_game.doDrawRRB = value;
                m_game.doDrawGHB = value;
                m_game.doDrawSPB = value;
                m_game.doDrawCPB = value;
                SetBoundingVolumeVisibility(m_game.doDrawCollision, value, m_game.doDrawTriggerCollision);
                m_hiddenBoundingVolumeSelection = null;
                IsAIPathsChecked = value;
                IsGhostPathsChecked = value;
                IsStartPositionsChecked = value;
                IsCheckpointsChecked = value;
                MenuAIPaths.IsChecked = value;
                MenuStartPositions.IsChecked = value;
                MenuCheckpoints.IsChecked = value;
            }
            else if (sender == GeneralRacerRouteObjectsCheckBox)
            {
                bool value = GeneralRacerRouteObjectsCheckBox.IsChecked == true;
                m_game.doDrawSPB = value;
                m_game.doDrawCPB = value;
                m_game.doDrawHZB = value;
                IsStartPositionsChecked = value;
                IsCheckpointsChecked = value;
                IsHazardsChecked = value;
                MenuStartPositions.IsChecked = value;
                MenuCheckpoints.IsChecked = value;
                MenuHazards.IsChecked = value;
            }
            else if (sender == GeneralEmittersCheckBox)
            {
                bool value = GeneralEmittersCheckBox.IsChecked == true;
                m_game.doDrawEMB = value;
                IsEmittersChecked = value;
                MenuEmitters.IsChecked = value;
            }
            else if (sender == GeneralBoundingVolumesCheckBox)
            {
                ToggleBoundingVolumes();
                return;
            }
            else if (sender == GeneralTriggerVolumesCheckBox)
            {
                bool value = GeneralTriggerVolumesCheckBox.IsChecked == true;
                m_game.doDrawEnvironmentTRB = value;
                m_game.doDrawMainTRB = value;
            }
            else if (sender == GeneralPowerupBricksCheckBox)
            {
                bool value = GeneralPowerupBricksCheckBox.IsChecked == true;
                m_game.doDrawPWB = value;
                IsPowerupsChecked = value;
                MenuPowerups.IsChecked = value;
            }

            SyncDisplayGroupChecks();
            SaveDisplaySettings();
        }

        private void GeneralDisplayOption_Changed(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (m_updatingDisplayGroupChecks)
                return;

            if (sender == GeneralShowConsoleCheckBox)
                Settings.Default.ShowConsole = GeneralShowConsoleCheckBox.IsChecked == true;

            Settings.Default.Save();
        }

        private void GeneralDisplayOption_LostFocus(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (float.TryParse(GeneralFoVTextBox.Text, NumberStyles.Float, Ci, out float fov))
                Settings.Default.FoV = fov;
            if (float.TryParse(GeneralRenderDistanceTextBox.Text, NumberStyles.Float, Ci, out float distance))
                Settings.Default.RenderDistance = distance;

            Settings.Default.Save();
            ApplyRuntimeSettings();
        }

        private bool? GetBoundingVolumesState()
        {
            int visibleCount = (IsCollisionChecked ? 1 : 0) +
                (IsCheckpointMeshesChecked ? 1 : 0) +
                (IsTriggerVolumesChecked ? 1 : 0);
            return visibleCount == 0 ? false : visibleCount == 3 ? true : null;
        }

        private void SetBoundingVolumeVisibility(bool collision, bool checkpoints, bool triggers)
        {
            m_game.doDrawCollision = collision;
            m_game.doDrawCheckpointCollision = checkpoints;
            m_game.doDrawTriggerCollision = triggers;
            IsCollisionChecked = collision;
            IsCheckpointMeshesChecked = checkpoints;
            IsTriggerVolumesChecked = triggers;
            MenuCollision.IsChecked = collision;
            SkyboxCollisionCheckbox.IsChecked = collision;
        }

        public void ToggleBoundingVolumes()
        {
            if (m_game == null)
                return;

            bool collision = m_game.doDrawCollision;
            bool checkpoints = m_game.doDrawCheckpointCollision;
            bool triggers = m_game.doDrawTriggerCollision;
            if (collision || checkpoints || triggers)
            {
                m_hiddenBoundingVolumeSelection = (collision, checkpoints, triggers);
                SetBoundingVolumeVisibility(false, false, false);
            }
            else if (m_hiddenBoundingVolumeSelection is { } previous)
            {
                SetBoundingVolumeVisibility(previous.Collision, previous.Checkpoints, previous.Triggers);
                m_hiddenBoundingVolumeSelection = null;
            }
            else
            {
                SetBoundingVolumeVisibility(true, true, true);
            }
            SyncDisplayGroupChecks();
            SaveDisplaySettings();
        }

        private void VolumeDisplay_Changed(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (m_updatingDisplayGroupChecks || m_game == null) return;
            SetBoundingVolumeVisibility(
                CollisionVolumesCheckBox.IsChecked == true,
                CheckpointVolumesCheckBox.IsChecked == true,
                TriggerVolumesCheckBox.IsChecked == true);
            m_hiddenBoundingVolumeSelection = null;
            SyncDisplayGroupChecks();
            SaveDisplaySettings();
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
            string beforeInitial = m_game.skb.InitialState;
            float? beforeOffset = m_game.skb.HeightOffset;
            SKB_Gradient beforeGrad = selectedKey == null ? null : CloneGradient(m_game.skb.GetState(selectedKey));
            string afterInitial = DefaultSkyboxSelector.SelectedItem?.ToString() ?? beforeInitial;
            float? afterOffset;
            if (SkyboxFloatCheckbox.IsChecked == true)
            {
                if (float.TryParse(SkyboxFloatBox.Text, NumberStyles.Float, Ci, out float horizonOffset))
                    afterOffset = horizonOffset;
                else { await ShowMessageAsync("Error", "Invalid horizon offset value."); return; }
            }
            else
            {
                afterOffset = null;
            }
            if (beforeInitial == afterInitial && beforeOffset == afterOffset &&
                (selectedKey == null || GradientsEqual(beforeGrad, grad))) return;
            var skybox = m_game.skb;
            void Set(SKB_Gradient value, string initial, float? offset)
            {
                if (selectedKey != null) skybox.SetState(selectedKey, CloneGradient(value));
                skybox.InitialState = initial;
                skybox.HeightOffset = offset;
            }
            Set(grad, afterInitial, afterOffset);
            UpdateSkyboxMesh();
            RecordAppliedEdit("SKB", skybox.Source, m_game.currentSKBfile, "Edit skybox",
                () => Set(grad, afterInitial, afterOffset),
                () => Set(beforeGrad, beforeInitial, beforeOffset));
        }

        private static SKB_Gradient CloneGradient(SKB_Gradient source) => source == null ? null : new SKB_Gradient
        {
            TopColor = new LRColor(source.TopColor.R, source.TopColor.G, source.TopColor.B, source.TopColor.A),
            MiddleColor = new LRColor(source.MiddleColor.R, source.MiddleColor.G, source.MiddleColor.B, source.MiddleColor.A),
            BottomColor = new LRColor(source.BottomColor.R, source.BottomColor.G, source.BottomColor.B, source.BottomColor.A),
            DurationMs = source.DurationMs
        };

        private static bool GradientsEqual(SKB_Gradient left, SKB_Gradient right) =>
            left.DurationMs == right.DurationMs &&
            left.TopColor.R == right.TopColor.R && left.TopColor.G == right.TopColor.G && left.TopColor.B == right.TopColor.B &&
            left.MiddleColor.R == right.MiddleColor.R && left.MiddleColor.G == right.MiddleColor.G && left.MiddleColor.B == right.MiddleColor.B &&
            left.BottomColor.R == right.BottomColor.R && left.BottomColor.G == right.BottomColor.G && left.BottomColor.B == right.BottomColor.B;

        private void UpdateSkyboxMesh()
        {
            var defGrad = m_game.skb.GetState(m_game.skb.InitialState);
            m_game.skbmesh = Utils.GenerateSKBMesh(
                new Microsoft.Xna.Framework.Color(defGrad.TopColor.R, defGrad.TopColor.G, defGrad.TopColor.B),
                new Microsoft.Xna.Framework.Color(defGrad.MiddleColor.R, defGrad.MiddleColor.G, defGrad.MiddleColor.B),
                new Microsoft.Xna.Framework.Color(defGrad.BottomColor.R, defGrad.BottomColor.G, defGrad.BottomColor.B),
                m_game.skb.HeightOffset);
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

            var before = new LRVector3(currentPosition.X, currentPosition.Y, currentPosition.Z);
            var after = new LRVector3(x, y, z);
            void Set(LRVector3 value)
            {
                if (brick.colored) m_game.pwb.ColorBricks[brick.index].Position = new LRVector3(value.X, value.Y, value.Z);
                else m_game.pwb.WhiteBricks[brick.index].Position = new LRVector3(value.X, value.Y, value.Z);
            }
            Set(after);
            RecordAppliedEdit("PWB", m_game.pwb, m_game.currentPWBfile, "Move powerup",
                () => Set(after), () => Set(before));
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
            // Color selection does not yet mutate the native PWB.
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

        private async void RRBSaveSelected_Click(object sender, RoutedEventArgs e)
        {
            if (RRBListView.SelectedItem is not RrbEntry entry) return;
            var rrb = m_game.rrbs[entry.Index];
            string path = await RequestSaveFileAsync("Racer Route Records|*.RRB", Path.GetFileName(rrb.filepath) ?? "path.RRB");
            if (path != null)
            {
                if (await TryNativeSaveAsync(() => NativeSaveService.SaveAtomic("RRB", rrb.rrbfile, path)))
                {
                    rrb.filepath = path;
                    MarkAssetSaved(rrb.rrbfile, path);
                }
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
            if (m_updatingDisplayGroupChecks || m_game == null) return;
            if (sender == TriggerEnvironmentCheckBox) m_game.doDrawEnvironmentTRB = TriggerEnvironmentCheckBox.IsChecked == true;
            else if (sender == TriggerMainCheckBox) m_game.doDrawMainTRB = TriggerMainCheckBox.IsChecked == true;
			else if (sender == TargetPointsCheckBox) m_game.doDrawTargetPoints = TargetPointsCheckBox.IsChecked == true;
            SyncDisplayGroupChecks();
            SaveDisplaySettings();
        }

        private List<TriggerEntry> BuildTriggerEntries()
        {
            List<TriggerEntry> entries = new List<TriggerEntry>();
            AddTriggerEntries(entries, "ENVIRON", m_game?.environmentTriggerFile);
            AddTriggerEntries(entries, "MAIN", m_game?.mainTriggerFile);
			AddTargetPointEntries(entries, "TGB", m_game?.targetPointFile);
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

		private static void AddTargetPointEntries(List<TriggerEntry> p_entries, string p_source, TGB p_tgb)
		{
			if (p_tgb?.Targets == null) return;
			for (int i = 0; i < p_tgb.Targets.Length; i++)
			{
				TGB_Trigger target = p_tgb.Targets[i];
				if (target == null) continue;
				LRVector3 position = target.Position;
				p_entries.Add(new TriggerEntry
				{
					Source = p_source,
					Index = i,
					Class = "Target point",
					X = position != null ? position.X : (float?)null,
					Y = position != null ? position.Y : (float?)null,
					Z = position != null ? position.Z : (float?)null,
					Radius = 0f,
					Name = target.HasCheckpointId ? "Target index " + target.CheckpointId.ToString(Ci) : "",
					Int2B = target.HasCheckpointId ? target.CheckpointId : -1
				});
			}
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
            string[] dirty = GetDirtyFileLabels();
            if (dirty.Length > 0)
            {
                e.Cancel = true;
                bool ok = await ShowConfirmAsync("Warning", "You have unsaved changes in: " + string.Join(", ", dirty) + "\nDiscard and exit?");
                if (!ok)
                {
                    return;
                }

                m_game?.CaptureDisplaySettings(Settings.Default);
                Settings.Default.SetWindowSize((int)Width, (int)Height);
                Settings.Default.Save();
                ClearEdits();
                m_forceClose = true;
                m_game?.Exit();
                Dispatcher.UIThread.Post(Close);
            }
            else
            {
                m_game?.CaptureDisplaySettings(Settings.Default);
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
