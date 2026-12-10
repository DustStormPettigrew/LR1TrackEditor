namespace LR1TrackEditor
{
    using LibLR1;
    using LibLR1.Utils;
    using Microsoft.Xna.Framework;
    using Microsoft.Xna.Framework.Graphics;
    using Microsoft.Xna.Framework.Input;
using LR1TrackEditor.Scene;
using LR1Tools.Scene.Assembly;
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Threading.Tasks;

    public enum ViewerSelectionType
    {
        None,
        PowerupBrick,
        StartPosition,
        Checkpoint,
        SceneObject
    }

    public partial class GameView : Game
    {
        private SceneModelRenderer modelRenderer;

        internal void DrawModelPart(Model model, ModelPart part, BasicEffect effect, Material material)
        {
            this.modelRenderer.Draw(model, part, effect, material);
        }
        private const int SW_HIDE = 0;
        private const int SW_SHOW = 5;
        private readonly GraphicsDeviceManager graphics;
        private readonly GameThreadDispatcher m_gameThread = new GameThreadDispatcher();
        private int m_screenshotPending;
        public BasicEffect basicEffect;
        private BasicEffect backgrnd;
        public RasterizerState rasterizerstate;
        public Vector3 cameraPosition;
        public VertexPTC[] skbmesh;
        public LR1TrackEditor.Model pupbrick = null;
        public LR1TrackEditor.Model puptrail = null;
        public LR1TrackEditor.Model enhabrick = null;
        public LR1TrackEditor.Model enhatrail = null;
        public float brickrotation = 0f;
        public Dictionary<string, Material> corematerials = new Dictionary<string, Material>();
        public bool mouselock = false;
        public bool fullscreen = false;
        public bool track = false;
        public bool doTextures;
        public bool doTextureTransparency = true;
        public bool doVertexColors;
        public bool doDrawPWB = true;
        public bool doDrawRRB = true;
        public bool doDrawGHB = true;
        public bool doDrawSKB = true;
        public bool doDrawStaticObj = false;
        public bool doDrawAnimObj = false;
        public bool doDrawCollision = false;
        public bool doDrawCheckpointCollision = !LR1TrackEditor.Settings.IsFirstLaunch;
        public bool doDrawTriggerCollision = !LR1TrackEditor.Settings.IsFirstLaunch;
        public bool doDrawSPB = true;
        public bool doDrawCPB = true;
        public bool doDrawHZB = true;
        public bool doDrawEMB = true;
        public bool doDrawEnvironmentTRB = true;
        public bool doDrawMainTRB = true;
		public bool doDrawTargetPoints = true;
        public LR1TrackEditor.Model loadedmodel = null;
        public string currentGDBfile = "";
        public string currentPWBfile = "";
        public string currentWDBfile = "";
        public string currentRABfile = "";
        public string currentSKBfile = "";
        public string currentSPBfile = "";
        public string currentCPBfile = "";
        public string currentHZBfile = "";
        public Dictionary<string, Material> materials = new Dictionary<string, Material>();
        public Dictionary<string, LR1TrackEditor.Model> models = new Dictionary<string, LR1TrackEditor.Model>();
        public string currentmatfile = "";
        public float Pitch = 0f;
        public float Yaw = 0f;
        public int height = 0;
        public int width = 0;
        public PWB pwb = null;
        public SkyboxView skb = null;
        public WDB wdb = null;
        public RAB rab = null;
        public TrackSceneDocument sceneDocument = null;
        public RaceInspectionResult raceInspection = null;
        public RaceInspectionPath selectedRaceInspectionPath = null;
        public RaceInspectionSample raceInspectionSample = null;
        public RaceInspectionIssue selectedRaceInspectionIssue = null;
        public bool raceInspectionOverlayVisible = true;
        public StagedBuildComparisonResult stagedComparison = null;
        public StagedComparisonOverlayMode stagedComparisonOverlayMode = StagedComparisonOverlayMode.Both;
        public StagedSemanticComparison selectedStagedComparison = null;
        public CameraPathEntry[] cameraPaths = Array.Empty<CameraPathEntry>();
        public TrackRenderData sceneRenderData = null;
        public SPB spb = null;
        public CPB cpb = null;
        public HZB hzb = null;
        public EVB evb = null;
        public TRB environmentTriggerFile = null;
        public TRB mainTriggerFile = null;
		public TGB targetPointFile = null;
        public List<EMB> embs = new List<EMB>();
        public List<LoadedEmitterDefinition> emitterDefinitions = new List<LoadedEmitterDefinition>();
        public List<CollisionModelInstance> collisionModels = new List<CollisionModelInstance>();
        public List<WDB> extraWdbScenes = new List<WDB>();
        public Dictionary<WDB, string> scenePaths = new Dictionary<WDB, string>();
        public Dictionary<WDB, List<LoadedMabDefinition>> sceneMabs = new Dictionary<WDB, List<LoadedMabDefinition>>();
        public Dictionary<WDB, List<LoadedAdbDefinition>> sceneAdbs = new Dictionary<WDB, List<LoadedAdbDefinition>>();
        public Dictionary<WDB, List<LoadedSdbDefinition>> sceneSdbs = new Dictionary<WDB, List<LoadedSdbDefinition>>();
        public List<AnimatedObjectEntry> animatedObjects = new List<AnimatedObjectEntry>();
        public List<SceneObjectEntry> sceneObjects = new List<SceneObjectEntry>();
        public Dictionary<string, AnimatedObjectPlayback> animatedObjectPlaybacks = new Dictionary<string, AnimatedObjectPlayback>(StringComparer.InvariantCultureIgnoreCase);
        public List<RRBFile> rrbs = new List<RRBFile>();
        public int editingRRBindex = -1;
        public int selectedRRBPointIndex = -1;
        public bool rrbEditMode = false;
        public string gamedir = "";
        public string currentEnvironmentTriggerPath = "";
        public string currentMainTriggerPath = "";
		public string currentTargetPointPath = "";
        public IntPtr drawsurface = IntPtr.Zero;
        private IntPtr m_pendingSurface = IntPtr.Zero;
        private int m_pendingSurfaceWidth;
        private int m_pendingSurfaceHeight;
        private bool m_pendingSurfaceReset;
        private bool m_graphicsReady;
        private readonly object m_surfaceLock = new object();
        public EditorWindow form;
        private readonly Dictionary<byte, string> brickcolors;
        public int editmode;
        public List<bool> SelectedBricksColored;
        public List<int> SelectedBrickIndices;
        public bool placing;
        public int placed;
        public LR1TrackEditor.Model placingmodel;
        public Vector3? placingposition;
        public BoundingBox[] dragarrowhitboxes;
        public ViewerSelectionType selectedViewerObject = ViewerSelectionType.None;
        public string selectedTriggerSource = string.Empty;
        public int selectedTriggerIndex = -1;
        public int selectedStartPositionKey = -1;
        public int selectedCheckpointIndex = -1;
        public string selectedSceneObjectId = string.Empty;
        public GameplayInteractionBinding selectedGameplayInteraction = null;
        private float totalElapsedSeconds = 0f;

        public GameView()
        {
            Dictionary<byte, string> dictionary = new Dictionary<byte, string> {
                {
                    0x2a,
                    "pbrickP"
                },
                {
                    0x2c,
                    "pbrickS"
                },
                {
                    0x2d,
                    "pbrickT"
                },
                {
                    0x2b,
                    "pbrickM"
                }
            };
            this.brickcolors = dictionary;
            this.editmode = 0;
            List<bool> list = new List<bool> { false };
            this.SelectedBricksColored = list;
            this.SelectedBrickIndices = new List<int>();
            this.placing = false;
            this.placed = 0;
            this.placingmodel = null;
            this.placingposition = null;
            this.dragarrowhitboxes = new BoundingBox[3];
            this.ClearViewerSelection();
            if (LR1TrackEditor.Settings.Default.NeedsUpdate)
            {
                LR1TrackEditor.Settings.Default.Upgrade();
                LR1TrackEditor.Settings.Default.NeedsUpdate = false;
                LR1TrackEditor.Settings.Default.Save();
            }
            base.IsMouseVisible = true;
            this.graphics = new GraphicsDeviceManager(this);
            base.Content.RootDirectory = "Content";
            this.doTextures = LR1TrackEditor.Settings.Default.doTextures;
            this.doTextureTransparency = LR1TrackEditor.Settings.Default.doTextureTransparency;
            this.doVertexColors = LR1TrackEditor.Settings.Default.doVertexColors;
            this.doDrawSKB = LR1TrackEditor.Settings.Default.doSkybox;
            this.graphics.PreparingDeviceSettings += graphics_PreparingDeviceSettings;
            HideDefaultGameWindow();
        }

        private void graphics_PreparingDeviceSettings(object sender, PreparingDeviceSettingsEventArgs e)
        {
            if (drawsurface == IntPtr.Zero)
                return;

            e.GraphicsDeviceInformation.PresentationParameters.DeviceWindowHandle = drawsurface;
            e.GraphicsDeviceInformation.PresentationParameters.BackBufferWidth = Math.Max(1, width);
            e.GraphicsDeviceInformation.PresentationParameters.BackBufferHeight = Math.Max(1, height);
        }

        private void HideDefaultGameWindow()
        {
            if (!OperatingSystem.IsWindows() || Window?.Handle == IntPtr.Zero)
            {
                return;
            }

            if (fullscreen)
            {
                ShowWindow(Window.Handle, SW_SHOW);
                return;
            }

            ShowWindow(Window.Handle, SW_HIDE);
        }

        protected override void Draw(GameTime gameTime)
        {
            LRVector3 position;
            this.basicEffect.World = Matrix.Identity;
            this.modelRenderer.TextureTransparencyEnabled = this.doTextureTransparency;
            this.modelRenderer.BeginFrame(this.cameraPosition);
            base.GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            Microsoft.Xna.Framework.Color color = LR1TrackEditor.Settings.Default.BackgroundXnaColor;
            if ((this.skbmesh != null) && this.doDrawSKB)
            {
                color = this.skbmesh[0].Color;
            }
            base.GraphicsDevice.Clear(color);
            bool flag = (this.skbmesh == null) || !this.doDrawSKB;
            if (!flag)
            {
                base.GraphicsDevice.RasterizerState = RasterizerState.CullClockwise;
                foreach (EffectPass pass in this.backgrnd.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.TriangleStrip, this.skbmesh, 0, this.skbmesh.Length - 2, VertexPTC.VertexDeclaration);
                }
            }
            base.GraphicsDevice.RasterizerState = this.rasterizerstate;
            this.loadedmodel?.Draw(this, this.basicEffect);
            if ((this.pwb != null) && this.doDrawPWB)
            {
                Matrix[] transforms = new Matrix[this.pwb.ColorBricks.Count];
                Material[] mats = new Material[this.pwb.ColorBricks.Count];
                int index = 0;
                while (true)
                {
                    flag = index < this.pwb.ColorBricks.Count;
                    if (!flag)
                    {
                        this.pupbrick.DrawMultiple(this, this.basicEffect, transforms, mats);
                        transforms = new Matrix[this.pwb.WhiteBricks.Count];
                        mats = new Material[this.pwb.WhiteBricks.Count];
                        index = 0;
                        while (true)
                        {
                            flag = index < this.pwb.WhiteBricks.Count;
                            if (!flag)
                            {
                                this.enhabrick.DrawMultiple(this, this.basicEffect, transforms, mats);
                                if (this.placing || this.SelectedBrickIndices.Count > 0)
                                {
                                    if ((this.placing && LR1TrackEditor.Settings.Default.GhostPlacing) && (this.placingposition != null))
                                    {
                                        Material mat = new Material
                                        {
                                            ambientcolor = this.corematerials["pbrickP"].ambientcolor,
                                            diffusecolor = this.corematerials["pbrickP"].diffusecolor,
                                            texture = this.corematerials["pbrickP"].texture,
                                            alpha = 100
                                        };
                                        this.placingmodel.Draw(this, this.basicEffect, Matrix.CreateTranslation(this.placingposition.Value), mat);
                                    }
                                    index = 0;
                                    while (true)
                                    {
                                        flag = index < this.SelectedBrickIndices.Count;
                                        if (!flag)
                                        {
                                            break;
                                        }
                                        if (this.SelectedBricksColored[index])
                                        {
                                            PWB_ColorBrick brick = this.pwb.ColorBricks[this.SelectedBrickIndices[index]];
                                            Matrix matrix = Matrix.CreateTranslation(brick.Position.X, brick.Position.Y, brick.Position.Z);
                                            this.pupbrick.DrawBoundingBox(this, this.basicEffect, matrix);
                                        }
                                        else
                                        {
                                            PWB_WhiteBrick brick2 = this.pwb.WhiteBricks[this.SelectedBrickIndices[index]];
                                            Matrix matrix = Matrix.CreateTranslation(brick2.Position.X, brick2.Position.Y, brick2.Position.Z);
                                            this.enhabrick.DrawBoundingBox(this, this.basicEffect, matrix);
                                        }
                                        if (index == (this.SelectedBrickIndices.Count - 1))
                                        {
                                            position = !this.SelectedBricksColored[index] ? this.pwb.WhiteBricks[this.SelectedBrickIndices[index]].Position : this.pwb.ColorBricks[this.SelectedBrickIndices[index]].Position;
                                            base.GraphicsDevice.DepthStencilState = DepthStencilState.None;
                                            this.DrawMoveArrows(position.toXNAVector());
                                            base.GraphicsDevice.DepthStencilState = DepthStencilState.Default;
                                        }
                                        index++;
                                    }
                                }
                                break;
                            }
                            transforms[index] = Matrix.CreateFromYawPitchRoll(0f, 0f, this.brickrotation * 3.141593f) * Matrix.CreateTranslation(this.pwb.WhiteBricks[index].Position.X, this.pwb.WhiteBricks[index].Position.Y, this.pwb.WhiteBricks[index].Position.Z);
                            mats[index] = this.corematerials["pubrickw"];
                            index++;
                        }
                        break;
                    }
                    transforms[index] = Matrix.CreateFromYawPitchRoll(0f, 0f, this.brickrotation * 3.141593f) * Matrix.CreateTranslation(this.pwb.ColorBricks[index].Position.X, this.pwb.ColorBricks[index].Position.Y, this.pwb.ColorBricks[index].Position.Z);
                    mats[index] = this.corematerials[this.brickcolors[this.pwb.ColorBricks[index].Color]];
                    index++;
                }
            }
            DrawCameraPaths();
            RRBFile[] rrbSnapshot = this.rrbs.ToArray();
            flag = (rrbSnapshot.Length <= 0) || !this.doDrawRRB;
            if (!flag)
            {
                this.PrepareVertexColorEffect();
                for (int rrbIndex = 0; rrbIndex < rrbSnapshot.Length; rrbIndex++)
                {
                    RRBFile current = rrbSnapshot[rrbIndex];
                    flag = current == null || !current.display;
                    if (!flag)
                    {
                        bool selectedPath = rrbIndex == this.editingRRBindex;
                        if (selectedPath)
                        {
                            DrawSelectedRrbPath(current, this.totalElapsedSeconds);
                        }
                        else
                        {
                            VertexPTC[] pathPoints = current.points.ToArray();
                            foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
                            {
                                pass.Apply();
                                base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineStrip, pathPoints, 0, pathPoints.Length - 1, VertexPTC.VertexDeclaration);
                            }
                        }

                        if (selectedPath && (this.rrbEditMode || this.selectedRRBPointIndex >= 0))
                        {
                            DrawRrbNodeMarkers(current, this.selectedRRBPointIndex, this.totalElapsedSeconds);
                        }
                        else if (selectedPath)
                        {
                            DrawRrbSecondaryPoseMarker(current, this.selectedRRBPointIndex, this.totalElapsedSeconds);
                        }
                    }
                }
            }
            if (!(this.wdb is null))
            {
                this.DrawScene(this.wdb);
                foreach (WDB extraScene in this.extraWdbScenes.ToArray())
                {
                    this.DrawScene(extraScene);
                }
            }
            this.DrawSceneBillboards();
            this.modelRenderer.CompleteFrame();
            this.DrawSelectedSceneObjectBounds();
            this.DrawStagedComparisonOverlay();
            this.DrawRaceInspectionOverlay();
            CollisionModelInstance[] collisionModelSnapshot = this.collisionModels.ToArray();
            if (collisionModelSnapshot.Length > 0 && (this.doDrawCollision || this.doDrawCheckpointCollision || this.doDrawTriggerCollision))
            {
                RasterizerState previousRasterizerState = base.GraphicsDevice.RasterizerState;
                DepthStencilState previousDepthStencilState = base.GraphicsDevice.DepthStencilState;
                Material collisionMaterial = new Material
                {
                    ambientcolor = new Microsoft.Xna.Framework.Color(255, 160, 64),
                    diffusecolor = new Microsoft.Xna.Framework.Color(255, 160, 64),
                    alpha = 255
                };
                Material checkpointCollisionMaterial = new Material
                {
                    ambientcolor = Microsoft.Xna.Framework.Color.Magenta,
                    diffusecolor = Microsoft.Xna.Framework.Color.Magenta,
                    alpha = 255
                };
                Material auxiliaryCheckpointTriggerMaterial = new Material
                {
                    ambientcolor = Microsoft.Xna.Framework.Color.Cyan,
                    diffusecolor = Microsoft.Xna.Framework.Color.Cyan,
                    alpha = 255
                };
                Material selectedCheckpointCollisionMaterial = new Material
                {
                    ambientcolor = Microsoft.Xna.Framework.Color.White,
                    diffusecolor = Microsoft.Xna.Framework.Color.White,
                    alpha = 255
                };
                Material linkedCheckpointCollisionMaterial = new Material
                {
                    ambientcolor = Microsoft.Xna.Framework.Color.White,
                    diffusecolor = Microsoft.Xna.Framework.Color.White,
                    alpha = 255
                };
                HashSet<int> linkedCheckpointIndices = this.GetSelectedCheckpointLinks();
                RasterizerState collisionRasterizerState = new RasterizerState
                {
                    CullMode = CullMode.None,
                    FillMode = FillMode.WireFrame
                };
                base.GraphicsDevice.RasterizerState = collisionRasterizerState;
                base.GraphicsDevice.DepthStencilState = DepthStencilState.None;
                foreach (CollisionModelInstance collisionModel in collisionModelSnapshot)
                {
                    if (collisionModel == null || !TrackCollisionDisplay.IsVisible(collisionModel.Role,
                        this.doDrawCollision, this.doDrawCheckpointCollision, this.doDrawTriggerCollision))
                    {
                        continue;
                    }

                    if (collisionModel.Role != TrackCollisionRole.Collision)
                    {
                        Dictionary<string, Material> checkpointMaterialOverrides = new Dictionary<string, Material>(StringComparer.InvariantCultureIgnoreCase);
                        foreach (ModelPart part in collisionModel.Model?.parts ?? Enumerable.Empty<ModelPart>())
                        {
                            Material partMaterial = auxiliaryCheckpointTriggerMaterial;
                            if (part.material != null && collisionModel.CheckpointBindings.TryGetValue(part.material, out int checkpointIndex))
                            {
                                partMaterial = checkpointCollisionMaterial;
                                if (this.selectedViewerObject == ViewerSelectionType.Checkpoint && checkpointIndex == this.selectedCheckpointIndex)
                                {
                                    partMaterial = selectedCheckpointCollisionMaterial;
                                }
                                else if (linkedCheckpointIndices.Contains(checkpointIndex))
                                {
                                    partMaterial = linkedCheckpointCollisionMaterial;
                                }
                            }

                            if (part.material != null)
                            {
                                checkpointMaterialOverrides[part.material] = partMaterial;
                            }
                        }
                        collisionModel.Model?.Draw(this, this.basicEffect, collisionModel.Transform, null, checkpointMaterialOverrides, null, true);
                    }
                    else
                    {
                        collisionModel.Model?.Draw(this, this.basicEffect, collisionModel.Transform, collisionMaterial, null, null, true);
                    }
                }
                base.GraphicsDevice.DepthStencilState = previousDepthStencilState;
                base.GraphicsDevice.RasterizerState = previousRasterizerState;
            }

            // Draw SPB start positions
            if (this.spb != null && this.doDrawSPB && this.spb.StartPositions != null)
            {
                foreach (var kvp in this.spb.StartPositions)
                {
                    SPB_StartPosition sp = kvp.Value;
                    Vector3 startPosition = new Vector3(sp.Position.X, sp.Position.Y, sp.Position.Z);
                    Microsoft.Xna.Framework.Color racerColor = Loader.GetNpcBaseColor(kvp.Key);
                    DrawPositionMarkers(new List<Vector3> { startPosition }, racerColor, 5f);

                    if (sp.Orientation != null && sp.Orientation.Length >= 3)
                    {
                        DrawVectorLine(startPosition, new Vector3(sp.Orientation[0], sp.Orientation[1], sp.Orientation[2]), racerColor, 16f);
                    }

                    if (sp.Orientation != null && sp.Orientation.Length >= 6)
                    {
                        DrawVectorLine(startPosition, new Vector3(sp.Orientation[3], sp.Orientation[4], sp.Orientation[5]), Loader.LightenColor(racerColor, 0.45f), 12f);
                    }
                }
            }

            // Draw CPB checkpoints
            if (this.cpb != null && this.doDrawCPB && this.cpb.Checkpoints != null)
            {
                List<Vector3> positions = new List<Vector3>();
                List<Vector3> normals = new List<Vector3>();
                foreach (CPB_Checkpoint cp in this.cpb.Checkpoints)
                {
                    positions.Add(new Vector3(cp.Location.X, cp.Location.Y, cp.Location.Z));
                    if (cp.Direction != null && cp.Direction.Normal != null)
                    {
                        normals.Add(new Vector3(cp.Direction.Normal.X, cp.Direction.Normal.Y, cp.Direction.Normal.Z));
                    }
                    else
                    {
                        normals.Add(Vector3.Zero);
                    }
                }
                DrawPositionMarkers(positions, new Microsoft.Xna.Framework.Color(255, 255, 0), 8f);
                // Draw checkpoint direction normals
                this.basicEffect.TextureEnabled = false;
                this.basicEffect.VertexColorEnabled = true;
                List<VertexPTC> normLines = new List<VertexPTC>();
                for (int i = 0; i < positions.Count; i++)
                {
                    if (normals[i] != Vector3.Zero)
                    {
                        normLines.Add(new VertexPTC(positions[i], new Microsoft.Xna.Framework.Color(200, 200, 0)));
                        normLines.Add(new VertexPTC(positions[i] + normals[i] * 20f, new Microsoft.Xna.Framework.Color(200, 200, 0)));
                    }
                }
                if (normLines.Count >= 2)
                {
                    foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineList, normLines.ToArray(), 0, normLines.Count / 2, VertexPTC.VertexDeclaration);
                    }
                }
            }

            // Draw HZB hazard positions
            if (this.hzb != null && this.doDrawHZB && this.hzb.Entries != null)
            {
                List<Vector3> positions = new List<Vector3>();
                foreach (HZB_Entry entry in this.hzb.Entries)
                {
                    if (entry.PathData != null)
                    {
                        if (entry.PathData.Position1 != null)
                            positions.Add(new Vector3(entry.PathData.Position1.X, entry.PathData.Position1.Y, entry.PathData.Position1.Z));
                        if (entry.PathData.HasPosition2)
                            positions.Add(new Vector3(entry.PathData.Position2.X, entry.PathData.Position2.Y, entry.PathData.Position2.Z));
                        if (entry.PathData.HasPosition3)
                            positions.Add(new Vector3(entry.PathData.Position3.X, entry.PathData.Position3.Y, entry.PathData.Position3.Z));
                    }
                    if (entry.SpinningData != null && entry.SpinningData.HasPosition)
                    {
                        positions.Add(new Vector3(entry.SpinningData.Position.X, entry.SpinningData.Position.Y, entry.SpinningData.Position.Z));
                    }
                    if (entry.WaterZoneData != null && entry.WaterZoneData.Path != null && entry.WaterZoneData.Path.Position1 != null)
                    {
                        positions.Add(new Vector3(entry.WaterZoneData.Path.Position1.X, entry.WaterZoneData.Path.Position1.Y, entry.WaterZoneData.Path.Position1.Z));
                    }
                }
                DrawPositionMarkers(positions, new Microsoft.Xna.Framework.Color(255, 50, 50), 6f);
            }

            if (this.selectedGameplayInteraction != null)
            {
                DrawGameplayInteractionPreview(this.selectedGameplayInteraction);
            }

            if (this.environmentTriggerFile != null && this.doDrawEnvironmentTRB)
            {
                DrawTriggers(this.environmentTriggerFile, "ENVIRON", new Microsoft.Xna.Framework.Color(128, 128, 128), 7f);
            }

            if (this.mainTriggerFile != null && this.doDrawMainTRB)
            {
                DrawTriggers(this.mainTriggerFile, "MAIN", new Microsoft.Xna.Framework.Color(128, 128, 128), 7f);
            }

			if (this.targetPointFile != null && this.doDrawTargetPoints)
			{
				DrawTargetPoints(this.targetPointFile, "TGB", Microsoft.Xna.Framework.Color.Red, 7f);
			}

            // Draw EMB emitter positions and textured billboards when supported.
            LoadedEmitterDefinition[] emitterDefinitionSnapshot = this.emitterDefinitions.ToArray();
            if (emitterDefinitionSnapshot.Length > 0 && this.doDrawEMB)
            {
                List<Vector3> positions = new List<Vector3>();
                foreach (LoadedEmitterDefinition emitterDefinition in emitterDefinitionSnapshot)
                {
                    if (emitterDefinition?.Source?.Emitters == null)
                    {
                        continue;
                    }

                    foreach (var kvp in emitterDefinition.Source.Emitters)
                    {
                        EMB_Emitter em = kvp.Value;
                        List<Vector3> anchorPositions = this.GetEmitterAnchorPositions(kvp.Key);
                        // EMB positions are local spawn offsets. Unanchored entries, including
                        // the COMMON emitter bank, are runtime templates rather than map placements.
                        if (anchorPositions.Count == 0 || em?.Points == null)
                        {
                            continue;
                        }

                        foreach (Vector3 anchorPosition in anchorPositions)
                        {
                            foreach (LRVector3 localPosition in em.Points)
                            {
                                Vector3 worldPosition = anchorPosition + new Vector3(localPosition.X, localPosition.Y, localPosition.Z);
                                positions.Add(worldPosition);
                                this.DrawEmitterBillboard(worldPosition, em, emitterDefinition);
                            }
                        }
                    }
                }
                DrawPositionMarkers(positions, new Microsoft.Xna.Framework.Color(0, 200, 255), 4f);
            }

            Vector3? selectedViewerPosition = this.GetSelectedViewerPosition();
            if (selectedViewerPosition != null && this.IsSelectedViewerVisible())
            {
                Microsoft.Xna.Framework.Color selectionColor = Microsoft.Xna.Framework.Color.White;
                this.DrawPositionMarkers(new List<Vector3> { selectedViewerPosition.Value }, selectionColor, 12f);
                base.GraphicsDevice.DepthStencilState = DepthStencilState.None;
                this.DrawMoveArrows(selectedViewerPosition.Value);
                base.GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            }

            base.Draw(gameTime);
            SavePendingScreenshot();
        }

        public void RequestScreenshot(bool copyToClipboard = false)
        {
            // Capture on the render thread once the next completed frame is available.
            Interlocked.Or(ref m_screenshotPending, copyToClipboard ? 2 : 1);
        }

        public Task InvokeOnGameThreadAsync(Action action) => m_gameThread.InvokeAsync(action);

        public Task LoadFileAsync(string path, int filterIndex)
        {
            return InvokeOnGameThreadAsync(() =>
            {
                try
                {
                    Utils.LoadFile(path, filterIndex);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Failed to load " + path + ": " + ex);
                    ClearTrackData();
                    form?.ClearEdits(null);
                    form?.refreshPWB(false);
                    form?.refreshRRB();
                    form?.refreshTRB();
                    form?.refreshWDB();
                    throw;
                }
            });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                m_gameThread.Dispose();
                this.modelRenderer?.Dispose();
            }
            base.Dispose(disposing);
        }

        private void SavePendingScreenshot()
        {
            int requests = Interlocked.Exchange(ref m_screenshotPending, 0);
            if (requests == 0)
                return;
            try
            {
                byte[] png = ViewportScreenshot.Capture(GraphicsDevice);
                if ((requests & 2) != 0)
                    form?.CopyScreenshotToClipboard(png);
                if ((requests & 1) != 0)
                {
                    string path = ViewportScreenshot.Save(png, currentRABfile);
                    Console.WriteLine("Screenshot saved: " + path);
                    form?.ReportScreenshot(path);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Screenshot failed: " + ex);
                form?.ReportScreenshot(null, ex.Message);
            }
        }

        private HashSet<int> GetSelectedCheckpointLinks()
        {
            HashSet<int> links = new HashSet<int>();
            if (this.selectedViewerObject != ViewerSelectionType.Checkpoint ||
                this.cpb?.Checkpoints == null ||
                this.selectedCheckpointIndex < 0 ||
                this.selectedCheckpointIndex >= this.cpb.Checkpoints.Length)
            {
                return links;
            }

            CPB_Checkpoint_NextLinks nextLinks = this.cpb.Checkpoints[this.selectedCheckpointIndex].NextLinks;
            if (nextLinks == null)
            {
                return links;
            }

            AddValidCheckpointLink(links, nextLinks.NextPrimary, this.cpb.Checkpoints.Length);
            AddValidCheckpointLink(links, nextLinks.NextAlternate1, this.cpb.Checkpoints.Length);
            AddValidCheckpointLink(links, nextLinks.NextAlternate2, this.cpb.Checkpoints.Length);
            return links;
        }

        private static void AddValidCheckpointLink(HashSet<int> links, int checkpointIndex, int checkpointCount)
        {
            if (checkpointIndex >= 0 && checkpointIndex < checkpointCount)
            {
                links.Add(checkpointIndex);
            }
        }

        private void PrepareVertexColorEffect()
        {
            this.basicEffect.World = Matrix.Identity;
            this.basicEffect.TextureEnabled = false;
            this.basicEffect.Texture = null;
            this.basicEffect.VertexColorEnabled = true;
            this.basicEffect.Alpha = 1f;
            this.basicEffect.AmbientLightColor = Vector3.One;
            this.basicEffect.DiffuseColor = Vector3.One;
            this.basicEffect.EmissiveColor = Vector3.Zero;
        }

        private void DrawPositionMarkers(List<Vector3> positions, Microsoft.Xna.Framework.Color color, float size)
        {
            if (positions.Count == 0) return;
            this.PrepareVertexColorEffect();
            List<VertexPTC> lines = new List<VertexPTC>();
            foreach (Vector3 pos in positions)
            {
                lines.Add(new VertexPTC(pos + new Vector3(-size, 0, 0), color));
                lines.Add(new VertexPTC(pos + new Vector3(size, 0, 0), color));
                lines.Add(new VertexPTC(pos + new Vector3(0, -size, 0), color));
                lines.Add(new VertexPTC(pos + new Vector3(0, size, 0), color));
                lines.Add(new VertexPTC(pos + new Vector3(0, 0, -size), color));
                lines.Add(new VertexPTC(pos + new Vector3(0, 0, size), color));
            }
            foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineList, lines.ToArray(), 0, lines.Count / 2, VertexPTC.VertexDeclaration);
            }
        }

        private void DrawStagedComparisonOverlay()
        {
            StagedSemanticComparison[] changes = this.stagedComparison?.SemanticChanges
                .Where(change => change.HasOverlay).ToArray() ?? Array.Empty<StagedSemanticComparison>();
            if (changes.Length == 0 || this.basicEffect == null) return;

            DepthStencilState previousDepth = base.GraphicsDevice.DepthStencilState;
            base.GraphicsDevice.DepthStencilState = DepthStencilState.None;
            try
            {
                bool showSource = this.stagedComparisonOverlayMode != StagedComparisonOverlayMode.Staged;
                bool showStaged = this.stagedComparisonOverlayMode != StagedComparisonOverlayMode.Source;
                var connectors = new List<VertexPTC>();
                foreach (StagedSemanticComparison change in changes)
                {
                    bool selected = ReferenceEquals(change, this.selectedStagedComparison);
                    float size = selected ? 14f : 7f;
                    if (showSource && change.SourcePosition.HasValue)
                        DrawPositionMarkers(new List<Vector3> { ToXnaVector(change.SourcePosition.Value) },
                            selected ? Microsoft.Xna.Framework.Color.White : Microsoft.Xna.Framework.Color.OrangeRed, size);
                    if (showStaged && change.StagedPosition.HasValue)
                        DrawPositionMarkers(new List<Vector3> { ToXnaVector(change.StagedPosition.Value) },
                            selected ? Microsoft.Xna.Framework.Color.Yellow : Microsoft.Xna.Framework.Color.Cyan, size);
                    if (showSource && showStaged && change.SourcePosition.HasValue && change.StagedPosition.HasValue &&
                        change.SourcePosition.Value != change.StagedPosition.Value)
                    {
                        connectors.Add(new VertexPTC(ToXnaVector(change.SourcePosition.Value), Microsoft.Xna.Framework.Color.OrangeRed));
                        connectors.Add(new VertexPTC(ToXnaVector(change.StagedPosition.Value), Microsoft.Xna.Framework.Color.Cyan));
                    }
                }
                if (connectors.Count > 0)
                {
                    PrepareVertexColorEffect();
                    foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineList, connectors.ToArray(), 0,
                            connectors.Count / 2, VertexPTC.VertexDeclaration);
                    }
                }
            }
            finally
            {
                base.GraphicsDevice.DepthStencilState = previousDepth;
            }
        }

        private void DrawRaceInspectionOverlay()
        {
            if (!this.raceInspectionOverlayVisible || this.raceInspection == null || this.basicEffect == null) return;
            DepthStencilState previousDepth = base.GraphicsDevice.DepthStencilState;
            base.GraphicsDevice.DepthStencilState = DepthStencilState.None;
            try
            {
                if (this.doDrawCPB)
                {
                    var graphLines = new List<VertexPTC>();
                    foreach (RaceInspectionCheckpoint checkpoint in this.raceInspection.Checkpoints)
                    {
                        Vector3 position = ToXnaVector(checkpoint.Position);
                        DrawPositionMarkers(new List<Vector3> { position }, new Microsoft.Xna.Framework.Color(255, 185, 40),
                            checkpoint.Index == this.selectedCheckpointIndex ? 12f : 5f);
                        if (checkpoint.TravelDirection.LengthSquared() > 0.0001f)
                            DrawVectorLine(position, ToXnaVector(checkpoint.TravelDirection),
                                new Microsoft.Xna.Framework.Color(255, 120, 35), 18f);
                        for (int slot = 0; slot < Math.Min(3, checkpoint.Links.Count); slot++)
                        {
                            int target = checkpoint.Links[slot];
                            if (target < 0 || target >= this.raceInspection.Checkpoints.Count) continue;
                            Microsoft.Xna.Framework.Color color = slot == 0
                                ? new Microsoft.Xna.Framework.Color(255, 210, 60)
                                : new Microsoft.Xna.Framework.Color(185, 120, 255);
                            graphLines.Add(new VertexPTC(position, color));
                            graphLines.Add(new VertexPTC(ToXnaVector(this.raceInspection.Checkpoints[target].Position), color));
                        }
                    }
                    DrawLineList(graphLines);
                }

                if (this.doDrawSPB)
                {
                    foreach (RaceInspectionStart start in this.raceInspection.Starts)
                    {
                        Microsoft.Xna.Framework.Color color = start.Index == this.selectedStartPositionKey
                            ? Microsoft.Xna.Framework.Color.White : new Microsoft.Xna.Framework.Color(70, 190, 255);
                        DrawWireBox(ToXnaVector(start.Position), ToXnaVector(RaceInspection.HeuristicKartHalfExtents), color);
                    }
                }

                RaceInspectionPath path = this.selectedRaceInspectionPath;
                bool pathVisible = this.IsRaceInspectionPathVisible(path);
                if (pathVisible && path.Points.Count > 1)
                {
                    Microsoft.Xna.Framework.Color pathColor = path.Kind == RaceInspectionPathKind.RrbRoute
                        ? new Microsoft.Xna.Framework.Color(80, 240, 120)
                        : new Microsoft.Xna.Framework.Color(235, 95, 255);
                    VertexPTC[] pathVertices = path.Points.Select(point => new VertexPTC(ToXnaVector(point.Position), pathColor)).ToArray();
                    PrepareVertexColorEffect();
                    foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineStrip, pathVertices, 0,
                            pathVertices.Length - 1, VertexPTC.VertexDeclaration);
                    }
                    if (this.doDrawCPB)
                        DrawPositionMarkers(path.CheckpointCrossings.Select(crossing => ToXnaVector(crossing.Position)).ToList(),
                            Microsoft.Xna.Framework.Color.Yellow, 6f);
                }

                if (pathVisible && this.raceInspectionSample != null)
                {
                    Vector3 position = ToXnaVector(this.raceInspectionSample.Position);
                    DrawPositionMarkers(new List<Vector3> { position }, Microsoft.Xna.Framework.Color.White, 12f);
                    DrawVectorLine(position, ToXnaVector(this.raceInspectionSample.Forward), Microsoft.Xna.Framework.Color.White, 22f);
                    DrawWireBox(position, ToXnaVector(RaceInspection.HeuristicKartHalfExtents),
                        new Microsoft.Xna.Framework.Color(180, 230, 255));
                }

                if (this.IsRaceInspectionIssueVisible(this.selectedRaceInspectionIssue) &&
                    this.selectedRaceInspectionIssue?.Position is System.Numerics.Vector3 issuePosition)
                    DrawPositionMarkers(new List<Vector3> { ToXnaVector(issuePosition) }, Microsoft.Xna.Framework.Color.Red, 18f);
            }
            finally
            {
                base.GraphicsDevice.DepthStencilState = previousDepth;
            }
        }

        private bool IsRaceInspectionPathVisible(RaceInspectionPath path)
        {
            if (path == null) return false;
            if (path.Kind == RaceInspectionPathKind.GhbTimeTrialGhost) return this.doDrawGHB;
            if (path.Kind != RaceInspectionPathKind.RrbRoute) return true;
            return this.doDrawRRB && this.rrbs.Any(route => route?.display == true &&
                string.Equals(route.filepath, path.SourcePath, StringComparison.OrdinalIgnoreCase));
        }

        private bool IsRaceInspectionIssueVisible(RaceInspectionIssue issue)
        {
            if (issue == null) return false;
            if (issue.CheckpointIndex.HasValue && !this.doDrawCPB) return false;
            if (issue.StartIndex.HasValue && !this.doDrawSPB) return false;
            return string.IsNullOrWhiteSpace(issue.PathId) || this.IsRaceInspectionPathVisible(
                this.raceInspection?.Paths.FirstOrDefault(path => path.Id == issue.PathId));
        }

        private bool IsSelectedViewerVisible()
        {
            if (this.editingRRBindex >= 0 && this.editingRRBindex < this.rrbs.Count && this.selectedRRBPointIndex != -1)
                return this.doDrawRRB && this.rrbs[this.editingRRBindex]?.display == true;
            return this.selectedViewerObject switch
            {
                ViewerSelectionType.StartPosition => this.doDrawSPB,
                ViewerSelectionType.Checkpoint => this.doDrawCPB,
                _ => true
            };
        }

        private void DrawLineList(List<VertexPTC> lines)
        {
            if (lines == null || lines.Count < 2) return;
            PrepareVertexColorEffect();
            foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineList, lines.ToArray(), 0,
                    lines.Count / 2, VertexPTC.VertexDeclaration);
            }
        }

        private void DrawWireBox(Vector3 center, Vector3 half, Microsoft.Xna.Framework.Color color)
        {
            Vector3[] corners =
            {
                center + new Vector3(-half.X, -half.Y, -half.Z), center + new Vector3(half.X, -half.Y, -half.Z),
                center + new Vector3(half.X, half.Y, -half.Z), center + new Vector3(-half.X, half.Y, -half.Z),
                center + new Vector3(-half.X, -half.Y, half.Z), center + new Vector3(half.X, -half.Y, half.Z),
                center + new Vector3(half.X, half.Y, half.Z), center + new Vector3(-half.X, half.Y, half.Z)
            };
            int[] edges = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
            var lines = new List<VertexPTC>(edges.Length);
            foreach (int index in edges) lines.Add(new VertexPTC(corners[index], color));
            DrawLineList(lines);
        }

        private void DrawGameplayInteractionPreview(GameplayInteractionBinding binding)
        {
            GameplayInteractionPreview preview = GameplayInteractionPreviewBuilder.Build(
                binding,
                ResolveGameplayObjectPosition,
                this.totalElapsedSeconds);
            Microsoft.Xna.Framework.Color color = PulseColor(new Microsoft.Xna.Framework.Color(90, 235, 255), this.totalElapsedSeconds);
            DrawPositionMarkers(preview.Points.Select(ToXnaVector).ToList(), color, 11f);
            foreach (GameplayPreviewRing ring in preview.Rings)
            {
                DrawRadiusRing(ToXnaVector(ring.Center), ring.Radius, color);
            }
            if (preview.Lines.Count == 0) return;

            List<VertexPTC> vertices = new List<VertexPTC>(preview.Lines.Count * 2);
            foreach (GameplayPreviewLine line in preview.Lines)
            {
                vertices.Add(new VertexPTC(ToXnaVector(line.Start), color));
                vertices.Add(new VertexPTC(ToXnaVector(line.End), color));
            }
            PrepareVertexColorEffect();
            foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineList, vertices.ToArray(), 0, vertices.Count / 2, VertexPTC.VertexDeclaration);
            }
        }

        private System.Numerics.Vector3? ResolveGameplayObjectPosition(string objectIdOrName)
        {
            if (string.IsNullOrWhiteSpace(objectIdOrName)) return null;
            SceneObjectEntry entry = this.sceneObjects.FirstOrDefault(item =>
                string.Equals(item.Id, objectIdOrName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.ObjectName, objectIdOrName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.ModelName, objectIdOrName, StringComparison.OrdinalIgnoreCase));
            if (entry != null)
            {
                Matrix world = GetSceneObjectWorldMatrix(entry);
                return new System.Numerics.Vector3(world.Translation.X, world.Translation.Y, world.Translation.Z);
            }

            LR1Tools.Scene.Contracts.TrackObject projected = this.sceneDocument?.Scene?.Objects.FirstOrDefault(item =>
                string.Equals(item.Id, objectIdOrName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Name, objectIdOrName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.SourceId, objectIdOrName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.SourceName, objectIdOrName, StringComparison.OrdinalIgnoreCase));
            return projected?.Transform.Position;
        }

        private static Vector3 ToXnaVector(System.Numerics.Vector3 value) => new Vector3(value.X, value.Y, value.Z);

        private static VertexPTC[] BuildPulsedPathPoints(List<VertexPTC> points, Microsoft.Xna.Framework.Color baseColor, float seconds)
        {
            Microsoft.Xna.Framework.Color pulseColor = PulseColor(baseColor, seconds);
            VertexPTC[] result = new VertexPTC[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                result[i] = new VertexPTC(points[i].Position, pulseColor);
            }

            return result;
        }

        private void DrawCameraPaths()
        {
            foreach (CameraPathEntry path in this.cameraPaths)
            {
                if (!path.Visible || path.Vertices.Length == 0) continue;
                this.PrepareVertexColorEffect();
                if (path.Vertices.Length > 1)
                {
                    foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        this.GraphicsDevice.DrawUserPrimitives(PrimitiveType.LineStrip, path.Vertices, 0,
                            path.Vertices.Length - 1, VertexPTC.VertexDeclaration);
                    }
                }
                DrawPositionMarkers(new List<Vector3> { path.Vertices[0].Position }, CameraPathEntry.PathColor, 5f);
                DrawPositionMarkers(new List<Vector3> { path.Vertices[path.Vertices.Length - 1].Position }, Color.Yellow, 5f);
            }
        }

        private void DrawSelectedRrbPath(RRBFile rrb, float seconds)
        {
            if (rrb?.points == null || rrb.points.Count < 2)
            {
                return;
            }

            Microsoft.Xna.Framework.Color pulseColor = PulseColor(rrb.color, seconds);
            const float thickness = 3.5f;

            Vector3[] offsets = new[]
            {
                Vector3.Zero,
                new Vector3(thickness, 0f, 0f),
                new Vector3(-thickness, 0f, 0f),
                new Vector3(0f, thickness, 0f),
                new Vector3(0f, -thickness, 0f),
                new Vector3(thickness * 0.7f, thickness * 0.7f, 0f),
                new Vector3(-thickness * 0.7f, thickness * 0.7f, 0f),
                new Vector3(thickness * 0.7f, -thickness * 0.7f, 0f),
                new Vector3(-thickness * 0.7f, -thickness * 0.7f, 0f)
            };

            foreach (Vector3 offset in offsets)
            {
                VertexPTC[] path = new VertexPTC[rrb.points.Count];
                for (int i = 0; i < rrb.points.Count; i++)
                {
                    path[i] = new VertexPTC(rrb.points[i].Position + offset, pulseColor);
                }

                foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineStrip, path, 0, path.Length - 1, VertexPTC.VertexDeclaration);
                }
            }
        }

        private void DrawRrbNodeMarkers(RRBFile rrb, int selectedPointIndex, float seconds)
        {
            if (rrb?.points == null || rrb.points.Count == 0)
            {
                return;
            }

            float pulse = (float)((Math.Sin(seconds * 4.0) + 1.0) * 0.5);
            DrawPositionMarkers(rrb.points.Select(p => p.Position).ToList(), rrb.color, 5f + pulse * 2f);
            if (selectedPointIndex >= 0 && selectedPointIndex < rrb.points.Count)
            {
                DrawSelectionOrb(rrb.points[selectedPointIndex].Position, rrb.color, 8f);
                DrawPositionMarkers(new List<Vector3> { rrb.points[selectedPointIndex].Position }, PulseColor(rrb.color, seconds), 11f + pulse * 5f);
                base.GraphicsDevice.DepthStencilState = DepthStencilState.None;
                this.DrawMoveArrows(rrb.points[selectedPointIndex].Position);
                base.GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            }

            DrawRrbSecondaryPoseMarker(rrb, selectedPointIndex, seconds);
        }

        private void DrawSelectionOrb(Vector3 center, Microsoft.Xna.Framework.Color color, float radius)
        {
            const int latitudeSegments = 8;
            const int longitudeSegments = 16;
            Microsoft.Xna.Framework.Color transparentColor = new Microsoft.Xna.Framework.Color(color.R, color.G, color.B, (byte)96);
            List<VertexPTC> vertices = new List<VertexPTC>(latitudeSegments * longitudeSegments * 6);

            Vector3 SpherePoint(float latitude, float longitude)
            {
                float latitudeCos = (float)Math.Cos(latitude);
                return center + (new Vector3(
                    latitudeCos * (float)Math.Cos(longitude),
                    latitudeCos * (float)Math.Sin(longitude),
                    (float)Math.Sin(latitude)) * radius);
            }

            for (int latitudeIndex = 0; latitudeIndex < latitudeSegments; latitudeIndex++)
            {
                float latitudeA = -MathHelper.PiOver2 + (MathHelper.Pi * latitudeIndex / latitudeSegments);
                float latitudeB = -MathHelper.PiOver2 + (MathHelper.Pi * (latitudeIndex + 1) / latitudeSegments);
                for (int longitudeIndex = 0; longitudeIndex < longitudeSegments; longitudeIndex++)
                {
                    float longitudeA = MathHelper.TwoPi * longitudeIndex / longitudeSegments;
                    float longitudeB = MathHelper.TwoPi * (longitudeIndex + 1) / longitudeSegments;
                    Vector3 bottomLeft = SpherePoint(latitudeA, longitudeA);
                    Vector3 bottomRight = SpherePoint(latitudeA, longitudeB);
                    Vector3 topLeft = SpherePoint(latitudeB, longitudeA);
                    Vector3 topRight = SpherePoint(latitudeB, longitudeB);

                    vertices.Add(new VertexPTC(bottomLeft, transparentColor));
                    vertices.Add(new VertexPTC(topLeft, transparentColor));
                    vertices.Add(new VertexPTC(topRight, transparentColor));
                    vertices.Add(new VertexPTC(bottomLeft, transparentColor));
                    vertices.Add(new VertexPTC(topRight, transparentColor));
                    vertices.Add(new VertexPTC(bottomRight, transparentColor));
                }
            }

            BlendState previousBlendState = base.GraphicsDevice.BlendState;
            DepthStencilState previousDepthStencilState = base.GraphicsDevice.DepthStencilState;
            RasterizerState previousRasterizerState = base.GraphicsDevice.RasterizerState;
            bool previousTextureEnabled = this.basicEffect.TextureEnabled;
            bool previousVertexColorEnabled = this.basicEffect.VertexColorEnabled;
            float previousAlpha = this.basicEffect.Alpha;
            base.GraphicsDevice.BlendState = BlendState.AlphaBlend;
            base.GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
            base.GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            this.basicEffect.TextureEnabled = false;
            this.basicEffect.VertexColorEnabled = true;
            this.basicEffect.Alpha = 1f;
            foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.TriangleList, vertices.ToArray(), 0, vertices.Count / 3, VertexPTC.VertexDeclaration);
            }
            this.basicEffect.TextureEnabled = previousTextureEnabled;
            this.basicEffect.VertexColorEnabled = previousVertexColorEnabled;
            this.basicEffect.Alpha = previousAlpha;
            base.GraphicsDevice.BlendState = previousBlendState;
            base.GraphicsDevice.DepthStencilState = previousDepthStencilState;
            base.GraphicsDevice.RasterizerState = previousRasterizerState;
        }

        private void DrawRrbSecondaryPoseMarker(RRBFile rrb, int selectedPointIndex, float seconds)
        {
            if (rrb == null)
            {
                return;
            }

            Microsoft.Xna.Framework.Color secondaryColor = new Microsoft.Xna.Framework.Color(255, 176, 48);
            float pulse = (float)((Math.Sin(seconds * 4.0) + 1.0) * 0.5);
            Vector3 position = rrb.LoopPosition;
            DrawPositionMarkers(new List<Vector3> { position }, secondaryColor, selectedPointIndex == RRBFile.SecondaryPosePointIndex ? 12f + pulse * 4f : 6f);
            DrawQuaternionVector(position, rrb.rrbfile.LoopRotation, secondaryColor, 18f);
            if (selectedPointIndex == RRBFile.SecondaryPosePointIndex)
            {
                base.GraphicsDevice.DepthStencilState = DepthStencilState.None;
                this.DrawMoveArrows(position);
                base.GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            }
        }

        private void DrawQuaternionVector(Vector3 position, LRQuaternion rotation, Microsoft.Xna.Framework.Color color, float length)
        {
            if (rotation == null)
            {
                return;
            }

            Quaternion quaternion = new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W);
            Vector3 direction = Vector3.Transform(Vector3.UnitX, quaternion);
            if (direction.LengthSquared() <= 1E-05f)
            {
                return;
            }

            direction.Normalize();
            DrawVectorLine(position, direction, color, length);
        }

        private void DrawVectorLine(Vector3 position, Vector3 direction, Microsoft.Xna.Framework.Color color, float length)
        {
            if (direction.LengthSquared() <= 1E-05f)
            {
                return;
            }

            direction.Normalize();
            VertexPTC[] line =
            {
                new VertexPTC(position, color),
                new VertexPTC(position + direction * length, color)
            };

            this.PrepareVertexColorEffect();
            foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineList, line, 0, 1, VertexPTC.VertexDeclaration);
            }
        }

        private static Microsoft.Xna.Framework.Color PulseColor(Microsoft.Xna.Framework.Color color, float seconds)
        {
            float pulse = (float)((Math.Sin(seconds * 4.0) + 1.0) * 0.5);
            byte r = (byte)MathHelper.Clamp(color.R + ((255 - color.R) * (0.25f + pulse * 0.45f)), 0f, 255f);
            byte g = (byte)MathHelper.Clamp(color.G + ((255 - color.G) * (0.25f + pulse * 0.45f)), 0f, 255f);
            byte b = (byte)MathHelper.Clamp(color.B + ((255 - color.B) * (0.25f + pulse * 0.45f)), 0f, 255f);
            return new Microsoft.Xna.Framework.Color(r, g, b);
        }

        private void DrawTriggers(TRB triggerFile, string source, Microsoft.Xna.Framework.Color color, float markerSize)
        {
            List<Vector3> positions = new List<Vector3>();
            if (triggerFile?.Triggers == null)
            {
                return;
            }

            for (int i = 0; i < triggerFile.Triggers.Length; i++)
            {
                TRB_Unknown27 entry = triggerFile.Triggers[i];
                if (entry != null && entry.HasPosition)
                {
                    Vector3 position = entry.Position.toXNAVector();
                    positions.Add(position);
                    if (entry.Radius > 0f)
                    {
                        DrawRadiusRing(position, entry.Radius,
                            IsTriggerSelected(source, i) ? Microsoft.Xna.Framework.Color.White : color);
                    }
                }
            }

            DrawPositionMarkers(positions, color, markerSize);
            if (this.selectedTriggerIndex >= 0 && IsTriggerSelected(source, this.selectedTriggerIndex) &&
                this.selectedTriggerIndex < triggerFile.Triggers.Length && triggerFile.Triggers[this.selectedTriggerIndex]?.HasPosition == true)
            {
                DrawPositionMarkers(new List<Vector3> { triggerFile.Triggers[this.selectedTriggerIndex].Position.toXNAVector() },
                    Microsoft.Xna.Framework.Color.White, markerSize + 2f);
            }
        }

		private void DrawTargetPoints(TGB targetFile, string source, Microsoft.Xna.Framework.Color color, float markerSize)
		{
			if (targetFile?.Targets == null) return;
			List<Vector3> positions = new List<Vector3>();
			for (int i = 0; i < targetFile.Targets.Length; i++)
			{
				TGB_Trigger target = targetFile.Targets[i];
				if (target?.Position == null) continue;
				Vector3 position = target.Position.toXNAVector();
				positions.Add(position);
				if (IsTriggerSelected(source, i))
					DrawPositionMarkers(new List<Vector3> { position }, Microsoft.Xna.Framework.Color.White, markerSize + 2f);
			}
			DrawPositionMarkers(positions, color, markerSize);
		}

        private bool IsTriggerSelected(string source, int index) =>
            this.selectedTriggerIndex == index && string.Equals(this.selectedTriggerSource, source, StringComparison.OrdinalIgnoreCase);

        private void DrawRadiusRing(Vector3 center, float radius, Microsoft.Xna.Framework.Color color)
        {
            const int segments = 64;
            if (radius <= 0f)
            {
                return;
            }

            this.PrepareVertexColorEffect();
            List<VertexPTC> lines = new List<VertexPTC>(segments * 2);
            for (int i = 0; i < segments; i++)
            {
                float angleA = MathHelper.TwoPi * i / segments;
                float angleB = MathHelper.TwoPi * (i + 1) / segments;
                lines.Add(new VertexPTC(center + new Vector3((float)Math.Cos(angleA) * radius, (float)Math.Sin(angleA) * radius, 0f), color));
                lines.Add(new VertexPTC(center + new Vector3((float)Math.Cos(angleB) * radius, (float)Math.Sin(angleB) * radius, 0f), color));
            }

            foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineList, lines.ToArray(), 0, lines.Count / 2, VertexPTC.VertexDeclaration);
            }
        }

        private List<Vector3> GetEmitterAnchorPositions(string emitterName)
        {
            List<Vector3> positions = new List<Vector3>();
            if (string.IsNullOrWhiteSpace(emitterName) || this.evb?.Particles == null)
            {
                return positions;
            }

            foreach (EVB_ParticleResource model in this.evb.Particles)
            {
                if (model == null ||
                    model.Position == null ||
                    !string.Equals(model.ParticleName, emitterName, StringComparison.InvariantCultureIgnoreCase))
                {
                    continue;
                }

                positions.Add(model.Position.toXNAVector());
            }

            return positions;
        }

        private void DrawEmitterBillboard(Vector3 center, EMB_Emitter emitter, LoadedEmitterDefinition emitterDefinition)
        {
            Material material = this.ResolveEmitterMaterial(emitter, emitterDefinition);
            if (material?.texture == null)
            {
                return;
            }

            float size = Math.Max(Math.Max(emitter?.StartSizeUp ?? 0f, emitter?.StartSizeForward ?? 0f), 1f);
            Vector3 worldUp = new Vector3(0f, 0f, 1f);
            Vector3 toCamera = this.cameraPosition - center;
            if (toCamera.LengthSquared() <= 0.0001f)
            {
                return;
            }

            toCamera.Normalize();
            Vector3 right = Vector3.Cross(worldUp, toCamera);
            if (right.LengthSquared() <= 0.0001f)
            {
                right = Vector3.Right;
            }
            else
            {
                right.Normalize();
            }

            Vector3 up = Vector3.Cross(toCamera, right);
            if (up.LengthSquared() <= 0.0001f)
            {
                up = worldUp;
            }
            else
            {
                up.Normalize();
            }

            float halfWidth = size * 0.5f;
            float halfHeight = size * 0.5f;
            Vector3 topLeft = center - (right * halfWidth) + (up * halfHeight);
            Vector3 topRight = center + (right * halfWidth) + (up * halfHeight);
            Vector3 bottomLeft = center - (right * halfWidth) - (up * halfHeight);
            Vector3 bottomRight = center + (right * halfWidth) - (up * halfHeight);
            Microsoft.Xna.Framework.Color tint = material.diffusecolor == default ? Microsoft.Xna.Framework.Color.White : material.diffusecolor;
            VertexPTC[] vertices = new VertexPTC[]
            {
                new VertexPTC(topLeft, new Vector2(0f, 0f), tint),
                new VertexPTC(bottomLeft, new Vector2(0f, 1f), tint),
                new VertexPTC(topRight, new Vector2(1f, 0f), tint),
                new VertexPTC(topRight, new Vector2(1f, 0f), tint),
                new VertexPTC(bottomLeft, new Vector2(0f, 1f), tint),
                new VertexPTC(bottomRight, new Vector2(1f, 1f), tint)
            };

            this.basicEffect.World = Matrix.Identity;
            this.basicEffect.TextureEnabled = this.doTextures;
            this.basicEffect.Texture = material.texture;
            this.basicEffect.VertexColorEnabled = true;
            this.basicEffect.Alpha = ((float)material.alpha) / 255f;
            this.basicEffect.AmbientLightColor = Utils.vectorfromcolor(material.ambientcolor);
            this.basicEffect.DiffuseColor = Vector3.One;
            foreach (EffectPass pass in this.basicEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.TriangleList, vertices, 0, 2, VertexPTC.VertexDeclaration);
            }
        }

        private Material ResolveEmitterMaterial(EMB_Emitter emitter, LoadedEmitterDefinition emitterDefinition)
        {
            if (emitterDefinition == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(emitter?.MaterialName))
            {
                if (emitterDefinition.Materials.TryGetValue(emitter.MaterialName, out Material explicitMaterial))
                {
                    return explicitMaterial;
                }

                foreach (Material candidate in emitterDefinition.Materials.Values)
                {
                    if (string.Equals(candidate.textureName, emitter.MaterialName, StringComparison.InvariantCultureIgnoreCase))
                    {
                        return candidate;
                    }
                }
            }

            if (emitterDefinition.MaterialAnimations.Count == 1)
            {
                MabAnimationDefinition animation = emitterDefinition.MaterialAnimations[0].Animations.FirstOrDefault();
                if (animation != null && animation.SequenceFrames.Count > 0)
                {
                    int frameIndex = (int)(this.totalElapsedSeconds * Math.Max(animation.Speed, 1));
                    foreach (MabFrameDefinition frame in animation.GetPlaybackFrame(frameIndex))
                    {
                        if (string.IsNullOrWhiteSpace(frame.MaterialName))
                        {
                            continue;
                        }

                        if (emitterDefinition.Materials.TryGetValue(frame.MaterialName, out Material animatedMaterial))
                        {
                            return animatedMaterial;
                        }

                        foreach (Material candidate in emitterDefinition.Materials.Values)
                        {
                            if (string.Equals(candidate.textureName, frame.MaterialName, StringComparison.InvariantCultureIgnoreCase))
                            {
                                return candidate;
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(emitter?.MaterialName) &&
                            emitterDefinition.Materials.TryGetValue(emitter.MaterialName, out Material baseAnimatedMaterial))
                        {
                            Material resolvedFrameMaterial = Loader.ResolveAnimatedMaterialFrame(baseAnimatedMaterial, base.GraphicsDevice, frame.FrameIndex);
                            if (resolvedFrameMaterial != null)
                            {
                                return resolvedFrameMaterial;
                            }
                        }
                    }
                }
            }

            return null;
        }

        private void DrawMoveArrows(Vector3 pos)
        {
            this.PrepareVertexColorEffect();
            Vector3 vector = base.GraphicsDevice.Viewport.Unproject(new Vector3(((float)this.width) / 2f, ((float)this.height) / 2f, 0f), this.basicEffect.Projection, this.basicEffect.View, Matrix.Identity);
            float x = MathHelper.Min((pos - vector).Length(), 250f) * 0.2f;
            List<VertexPTC> list = new List<VertexPTC> {
                new VertexPTC(pos, Microsoft.Xna.Framework.Color.Orange),
                new VertexPTC(pos + new Vector3(x, 0f, 0f), Microsoft.Xna.Framework.Color.Orange),
                new VertexPTC(pos, Microsoft.Xna.Framework.Color.Orange),
                new VertexPTC(pos + new Vector3(0f, x, 0f), Microsoft.Xna.Framework.Color.Orange),
                new VertexPTC(pos, Microsoft.Xna.Framework.Color.Orange),
                new VertexPTC(pos + new Vector3(0f, 0f, x), Microsoft.Xna.Framework.Color.Orange)
            };
            base.GraphicsDevice.DrawUserPrimitives<VertexPTC>(PrimitiveType.LineList, list.ToArray(), 0, list.Count / 2, VertexPTC.VertexDeclaration);
            float y = x * 0.05f;
            list.Clear();
            list.Add(new VertexPTC(pos + new Vector3(x, y, -y), new Microsoft.Xna.Framework.Color(150, 0, 0)));
            list.Add(new VertexPTC(pos + new Vector3(x, -y, -y), new Microsoft.Xna.Framework.Color(180, 0, 0)));
            list.Add(new VertexPTC(pos + new Vector3(x, 0f, y), new Microsoft.Xna.Framework.Color(240, 0, 0)));
            list.Add(new VertexPTC(pos + new Vector3(x + (3f * y), 0f, 0f), new Microsoft.Xna.Framework.Color(0xff, 5, 5)));
            this.dragarrowhitboxes[0] = new BoundingBox(pos + new Vector3(x, -y, -y), pos + new Vector3(x + (3f * y), y, y));
            list.Add(new VertexPTC(pos + new Vector3(y, x, -y), new Microsoft.Xna.Framework.Color(0, 0, 150)));
            list.Add(new VertexPTC(pos + new Vector3(-y, x, -y), new Microsoft.Xna.Framework.Color(0, 0, 180)));
            list.Add(new VertexPTC(pos + new Vector3(0f, x, y), new Microsoft.Xna.Framework.Color(0, 0, 240)));
            list.Add(new VertexPTC(pos + new Vector3(0f, x + (3f * y), 0f), new Microsoft.Xna.Framework.Color(5, 5, 0xff)));
            this.dragarrowhitboxes[1] = new BoundingBox(pos + new Vector3(-y, x, -y), pos + new Vector3(y, x + (3f * y), y));
            list.Add(new VertexPTC(pos + new Vector3(0f, y, x), new Microsoft.Xna.Framework.Color(0, 150, 0)));
            list.Add(new VertexPTC(pos + new Vector3(y, 0f, x), new Microsoft.Xna.Framework.Color(0, 180, 0)));
            list.Add(new VertexPTC(pos + new Vector3(-y, -y, x), new Microsoft.Xna.Framework.Color(0, 240, 0)));
            list.Add(new VertexPTC(pos + new Vector3(0f, 0f, x + (3f * y)), new Microsoft.Xna.Framework.Color(5, 0xff, 5)));
            this.dragarrowhitboxes[2] = new BoundingBox(pos + new Vector3(-y, -y, x), pos + new Vector3(y, y, x + (3f * y)));
            short[] indexData = new short[] {
                0, 1, 2, 0, 3, 1, 1, 3, 2, 2, 3, 0, 4, 5, 6, 4,
                7, 5, 5, 7, 6, 6, 7, 4, 8, 9, 10, 8, 11, 9, 9, 11,
                10, 10, 11, 8
            };
            base.GraphicsDevice.DrawUserIndexedPrimitives<VertexPTC>(PrimitiveType.TriangleList, list.ToArray(), 0, list.Count, indexData, 0, indexData.Length / 3, VertexPTC.VertexDeclaration);
        }

        public GraphicsDeviceManager getGraphics() =>
            this.graphics;

        public void SetSurface(IntPtr surfaceHandle, int surfaceWidth, int surfaceHeight, bool reset)
        {
            surfaceWidth = Math.Max(1, surfaceWidth);
            surfaceHeight = Math.Max(1, surfaceHeight);

            if (OperatingSystem.IsLinux())
            {
                LinuxWindowEmbedder.Attach(Window.Handle, surfaceHandle, surfaceWidth, surfaceHeight);
                surfaceHandle = Window.Handle;
            }

            if (!reset || !m_graphicsReady)
            {
                drawsurface = surfaceHandle;
                width = surfaceWidth;
                height = surfaceHeight;
                return;
            }

            lock (m_surfaceLock)
            {
                m_pendingSurface = surfaceHandle;
                m_pendingSurfaceWidth = surfaceWidth;
                m_pendingSurfaceHeight = surfaceHeight;
                m_pendingSurfaceReset = true;
            }
        }

        public void FocusSurface()
        {
            if (OperatingSystem.IsLinux() && Window?.Handle != IntPtr.Zero)
                LinuxWindowEmbedder.Focus(Window.Handle);
        }

        private void ApplyPendingSurfaceReset()
        {
            IntPtr surfaceHandle;
            int surfaceWidth;
            int surfaceHeight;

            lock (m_surfaceLock)
            {
                if (!m_pendingSurfaceReset)
                    return;

                surfaceHandle = m_pendingSurface;
                surfaceWidth = m_pendingSurfaceWidth;
                surfaceHeight = m_pendingSurfaceHeight;
                m_pendingSurfaceReset = false;
            }

            if (surfaceHandle == IntPtr.Zero || GraphicsDevice == null)
                return;

            PresentationParameters presentationParameters = GraphicsDevice.PresentationParameters;
            presentationParameters.DeviceWindowHandle = surfaceHandle;
            presentationParameters.BackBufferWidth = surfaceWidth;
            presentationParameters.BackBufferHeight = surfaceHeight;
            drawsurface = surfaceHandle;
            width = surfaceWidth;
            height = surfaceHeight;
            graphics.GraphicsDevice.Reset(presentationParameters);
            RefreshProjectionSettings();
        }

        protected override void Initialize()
        {
            this.height = base.GraphicsDevice.Viewport.Height;
            this.width = base.GraphicsDevice.Viewport.Width;
            this.rasterizerstate = RasterizerState.CullClockwise;
            this.basicEffect = new BasicEffect(base.GraphicsDevice);
            this.modelRenderer = new SceneModelRenderer(base.GraphicsDevice);
            this.RefreshProjectionSettings();
            this.cameraPosition = new Vector3(200f, -200f, 20f);
            this.backgrnd = new BasicEffect(base.GraphicsDevice)
            {
                View = Matrix.CreateLookAt(new Vector3(0f, 4f, 2.5f), new Vector3(0f, 1f, 2.5f), new Vector3(0f, 0f, 1f)),
                Projection = Matrix.CreatePerspective(5f, 3.7f, 1f, 4f),
                VertexColorEnabled = true,
                TextureEnabled = false,
                LightingEnabled = false
            };
            m_graphicsReady = true;
            HideDefaultGameWindow();
            base.Initialize();
        }

        public void loadModel(string modelpath)
        {
            string str4;
            Action<KeyValuePair<string, Material>> action = null;
            Action<KeyValuePair<string, Material>> action2 = null;
            Action<KeyValuePair<string, Material>> action3 = null;
            this.form.ClearEdits(null);
            this.ClearTrackData();
            this.form.refreshTRB();
            DisposeModelBuffers(this.loadedmodel);
            this.loadedmodel = null;
            if (this.gamedir == "")
            {
                string str;
                this.gamedir = Utils.getGamedir(modelpath);
                if ((this.gamedir != "") && File.Exists(str = Path.Combine(this.gamedir, @"GAMEDATA\COMMON\PUBRICKY.GDB")))
                {
                    Console.WriteLine("Gamedir found at " + this.gamedir);
                    Console.WriteLine(@"Loading powerup models\textures");
                    this.pupbrick = Loader.loadmodel(this, str, false);
                    this.enhabrick = Loader.loadmodel(this, Path.Combine(Path.GetDirectoryName(str), "ENHABRIK.GDB"), false);
                    if (action == null)
                    {
                        action = x => this.corematerials[x.Key] = x.Value;
                    }
                    Loader.loadmaterials(Path.Combine(this.gamedir, @"GAMEDATA\COMMON\POWERUP.MDB"), base.GraphicsDevice).ToList<KeyValuePair<string, Material>>().ForEach(action);
                }
            }
            this.track = true;
            string directoryName = Path.GetDirectoryName(modelpath);
            Console.WriteLine("Loading model");
            string path = Path.Combine(directoryName, Path.GetFileNameWithoutExtension(modelpath) + ".MDB");
            if (File.Exists(path) && File.Exists(path.Substring(0, path.Length - 3) + "TDB"))
            {
                if (this.currentmatfile != path)
                {
                    this.materials.Clear();
                    if (action2 == null)
                    {
                        action2 = x => this.materials[x.Key] = x.Value;
                    }
                    Loader.loadmaterials(Path.Combine(directoryName, Path.GetFileNameWithoutExtension(modelpath) + ".MDB"), base.GraphicsDevice).ToList<KeyValuePair<string, Material>>().ForEach(action2);
                    this.currentmatfile = path;
                }
            }
            else
            {
                path = Path.Combine(directoryName, "COMBINED.MDB");
                if ((File.Exists(path) && File.Exists(Path.Combine(directoryName, "COMBINED.TDB"))) && (this.currentmatfile != path))
                {
                    this.materials.Clear();
                    if (action3 == null)
                    {
                        action3 = x => this.materials[x.Key] = x.Value;
                    }
                    Loader.loadmaterials(path, base.GraphicsDevice).ToList<KeyValuePair<string, Material>>().ForEach(action3);
                    this.currentmatfile = path;
                }
            }
            this.loadedmodel = Loader.loadmodel(this, modelpath, false);
            HashSet<string> set = new HashSet<string>();
            using (List<ModelPart>.Enumerator enumerator = this.loadedmodel.parts.GetEnumerator())
            {
                while (true)
                {
                    if (!enumerator.MoveNext())
                    {
                        break;
                    }
                    ModelPart current = enumerator.Current;
                    if (!(this.materials.ContainsKey(current.material) || set.Contains(current.material)))
                    {
                        set.Add(current.material);
                        Utils.WriteLine("Material " + current.material + " not found", ConsoleColor.Yellow);
                    }
                }
            }
            this.currentGDBfile = modelpath;
            if (File.Exists(Path.Combine(directoryName, "BACKGRND.SKB")))
            {
                this.skb = Loader.loadSKB(Path.Combine(directoryName, "BACKGRND.SKB"));
                SKB_Gradient gradient = this.skb.GetState(this.skb.InitialState);
                this.skbmesh = Utils.GenerateSKBMesh(new Microsoft.Xna.Framework.Color(gradient.TopColor.R, gradient.TopColor.G, gradient.TopColor.B), new Microsoft.Xna.Framework.Color(gradient.MiddleColor.R, gradient.MiddleColor.G, gradient.MiddleColor.B), new Microsoft.Xna.Framework.Color(gradient.BottomColor.R, gradient.BottomColor.G, gradient.BottomColor.B), this.skb.HeightOffset);
                this.form.refreshSKB();
            }
            if (!LR1TrackEditor.Settings.Default.AutoloadPowerup)
            {
                this.form.PWBToolStripItemChecked = false;
            }
            else
            {
                str4 = Path.Combine(Path.GetDirectoryName(this.currentGDBfile), "POWERUP.PWB");
                if (File.Exists(str4))
                {
                    this.pwb = Loader.loadPWB(this, str4);
                    this.form.refreshPWB(false);
                }
            }
            if (!LR1TrackEditor.Settings.Default.AutoloadObject)
            {
                this.form.staticObjectsToolStripItemChecked = false;
            }
            else
            {
                str4 = Path.Combine(Path.GetDirectoryName(this.currentGDBfile), "TEST.WDB");
                if (File.Exists(str4))
                {
                    try
                    {
                        this.wdb = Loader.loadWDB(this, str4);
                    }
                    catch (Exception ex)
                    {
                        Utils.WriteLine("Failed to load WDB: " + ex.Message, ConsoleColor.Red);
                        this.wdb = null;
                        this.form.staticObjectsToolStripItemChecked = false;
                    }
                }
            }
            this.form.SetTabControlEnabled(true);
        }

        public void Place(bool keepplacing = false)
        {
            if (this.placingposition != null)
            {
                this.placed++;
                LRVector3 position = new LRVector3(this.placingposition.Value.X, this.placingposition.Value.Y, this.placingposition.Value.Z);
                if (this.editmode == 1)
                {
                    PWB_ColorBrick item = new PWB_ColorBrick(position, 0x2a);
                    this.pwb.ColorBricks.Add(item);
                    this.form.RecordAppliedEdit("PWB", this.pwb, this.currentPWBfile, "Add powerup",
                        () => this.pwb.ColorBricks.Add(item),
                        () => this.pwb.ColorBricks.Remove(item));
                }
                if (!keepplacing)
                {
                    this.form.StopPlacing();
                }
            }
        }

        public void Reload()
        {
            if (this.currentRABfile != "")
            {
                string rabpath = this.currentRABfile;
                this.form.ClearEdits(null);
                this.ClearTrackData();
                this.form.refreshPWB(false);
                this.form.refreshRRB();
                this.form.refreshTRB();
                Loader.ensureGamedir(this, rabpath);
                Loader.loadRAB(this, rabpath);
                this.track = true;
                this.form.refreshSKB();
                this.form.refreshWDB();
                this.form.PWBToolStripItemChecked = this.pwb != null;
                this.form.staticObjectsToolStripItemChecked = this.wdb != null;
                this.form.refreshTRB();
                this.form.SetTabControlEnabled(true);
                return;
            }
            if (this.currentGDBfile != "")
            {
                this.currentmatfile = "";
                this.loadModel(this.currentGDBfile);
            }
            if (!((this.currentPWBfile == "") || LR1TrackEditor.Settings.Default.AutoloadPowerup))
            {
                this.pwb = Loader.loadPWB(this, this.currentPWBfile);
            }
            bool flag = this.rrbs.Count <= 0;
            if (!flag)
            {
                using (List<RRBFile>.Enumerator enumerator = this.rrbs.GetEnumerator())
                {
                    while (true)
                    {
                        flag = enumerator.MoveNext();
                        if (!flag)
                        {
                            break;
                        }
                        RRBFile current = enumerator.Current;
                        current.rrbfile = Loader.loadRRB(current.filepath);
                        current.generatePoints();
                    }
                }
            }
        }

        private static void DisposeModelBuffers(LR1TrackEditor.Model model)
        {
            model?.DisposeBuffers();
        }

        public void RefreshProjectionSettings()
        {
            if (this.basicEffect == null || this.height <= 0 || this.width <= 0)
            {
                return;
            }

            float nearPlane = 1f;
            float farPlane = Math.Max(LR1TrackEditor.Settings.Default.RenderDistance, nearPlane + 0.01f);
            float aspectRatio = ((float)this.width) / ((float)this.height);
            this.basicEffect.Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(LR1TrackEditor.Settings.Default.FoV), aspectRatio, nearPlane, farPlane);
        }

        public void RegisterSceneResources(WDB scene, string scenePath, List<LoadedMabDefinition> loadedMabs, List<LoadedAdbDefinition> loadedAdbs, List<LoadedSdbDefinition> loadedSdbs, bool clearExisting)
        {
            if (clearExisting)
            {
                this.scenePaths.Clear();
                this.sceneMabs.Clear();
                this.sceneAdbs.Clear();
                this.sceneSdbs.Clear();
                this.animatedObjects = new List<AnimatedObjectEntry>();
                this.animatedObjectPlaybacks.Clear();
            }

            if (scene == null)
            {
                return;
            }

            this.scenePaths[scene] = scenePath ?? string.Empty;
            this.sceneMabs[scene] = loadedMabs ?? new List<LoadedMabDefinition>();
            this.sceneAdbs[scene] = loadedAdbs ?? new List<LoadedAdbDefinition>();
            this.sceneSdbs[scene] = loadedSdbs ?? new List<LoadedSdbDefinition>();
        }

        public void ClearViewerSelection()
        {
            this.selectedViewerObject = ViewerSelectionType.None;
            this.selectedStartPositionKey = -1;
            this.selectedCheckpointIndex = -1;
            this.selectedRRBPointIndex = -1;
            this.selectedSceneObjectId = string.Empty;
            this.selectedTriggerSource = string.Empty;
            this.selectedTriggerIndex = -1;
        }

        public bool HasDraggableSelection()
        {
            return (this.SelectedBrickIndices.Count > 0) ||
                   (this.editingRRBindex >= 0 && this.selectedRRBPointIndex != -1) ||
                   (this.selectedViewerObject != ViewerSelectionType.None);
        }

        public Vector3? GetSelectedViewerPosition()
        {
            if (this.editingRRBindex >= 0 &&
                this.editingRRBindex < this.rrbs.Count &&
                this.selectedRRBPointIndex != -1)
            {
                RRBFile rrb = this.rrbs[this.editingRRBindex];
                if (rrb != null &&
                    (this.selectedRRBPointIndex == RRBFile.SecondaryPosePointIndex ||
                     (rrb.points != null && this.selectedRRBPointIndex >= 0 && this.selectedRRBPointIndex < rrb.points.Count)))
                {
                    return rrb.GetEditablePointPosition(this.selectedRRBPointIndex);
                }
            }

            if (this.selectedViewerObject == ViewerSelectionType.StartPosition &&
                this.spb?.StartPositions != null &&
                this.spb.StartPositions.ContainsKey(this.selectedStartPositionKey))
            {
                LRVector3 position = this.spb.StartPositions[this.selectedStartPositionKey].Position;
                return new Vector3(position.X, position.Y, position.Z);
            }

            if (this.selectedViewerObject == ViewerSelectionType.Checkpoint &&
                this.cpb?.Checkpoints != null &&
                this.selectedCheckpointIndex >= 0 &&
                this.selectedCheckpointIndex < this.cpb.Checkpoints.Length)
            {
                LRVector3 position = this.cpb.Checkpoints[this.selectedCheckpointIndex].Location;
                return new Vector3(position.X, position.Y, position.Z);
            }

            if (this.selectedViewerObject == ViewerSelectionType.SceneObject)
            {
                return this.GetSceneObjectPosition(this.selectedSceneObjectId);
            }

            return null;
        }

        public Action CaptureViewerDragEdit()
        {
            if (pwb != null && SelectedBrickIndices.Count > 0)
            {
                var selected = SelectedBrickIndices.Select((index, selection) =>
                {
                    bool colored = SelectedBricksColored[selection];
                    PWB_ColorBrick color = colored ? pwb.ColorBricks[index] : null;
                    PWB_WhiteBrick white = colored ? null : pwb.WhiteBricks[index];
                    LRVector3 position = colored ? color.Position : white.Position;
                    return (color, white, Before: new Vector3(position.X, position.Y, position.Z));
                }).ToArray();
                var asset = pwb;
                string path = currentPWBfile;
                return () =>
                {
                    Vector3[] after = selected.Select(item =>
                    {
                        LRVector3 position = item.color?.Position ?? item.white.Position;
                        return new Vector3(position.X, position.Y, position.Z);
                    }).ToArray();
                    if (selected.Select((item, index) => item.Before != after[index]).All(changed => !changed)) return;
                    void Set(bool useAfter)
                    {
                        for (int index = 0; index < selected.Length; index++)
                        {
                            Vector3 value = useAfter ? after[index] : selected[index].Before;
                            LRVector3 position = new LRVector3(value.X, value.Y, value.Z);
                            if (selected[index].color != null) selected[index].color.Position = position;
                            else selected[index].white.Position = position;
                        }
                    }
                    form.RecordAppliedEdit("PWB", asset, path, "Move powerups", () => Set(true), () => Set(false));
                };
            }
            if (editingRRBindex >= 0 && editingRRBindex < rrbs.Count && selectedRRBPointIndex != -1)
            {
                RRBFile route = rrbs[editingRRBindex];
                RRBFile.PositionState before = route.CapturePositionState();
                return () =>
                {
                    RRBFile.PositionState after = route.CapturePositionState();
                    if (before.SameAs(after)) return;
                    form.RecordAppliedEdit("RRB", route.rrbfile, route.filepath, "Move route point",
                        () => route.RestorePositionState(after), () => route.RestorePositionState(before));
                };
            }
            if (selectedViewerObject == ViewerSelectionType.StartPosition &&
                spb?.StartPositions?.TryGetValue(selectedStartPositionKey, out SPB_StartPosition start) == true)
            {
                SPB asset = spb;
                string path = currentSPBfile;
                Vector3 before = start.Position.toXNAVector();
                return () =>
                {
                    Vector3 after = start.Position.toXNAVector();
                    if (before == after) return;
                    void Set(Vector3 position) => start.Position = new LRVector3(position.X, position.Y, position.Z);
                    form.RecordAppliedEdit("SPB", asset, path, "Move start position", () => Set(after), () => Set(before));
                };
            }
            if (selectedViewerObject == ViewerSelectionType.Checkpoint && cpb?.Checkpoints != null &&
                selectedCheckpointIndex >= 0 && selectedCheckpointIndex < cpb.Checkpoints.Length)
            {
                CPB asset = cpb;
                string path = currentCPBfile;
                CPB_Checkpoint checkpoint = cpb.Checkpoints[selectedCheckpointIndex];
                Vector3 before = checkpoint.Location.toXNAVector();
                return () =>
                {
                    Vector3 after = checkpoint.Location.toXNAVector();
                    if (before == after) return;
                    void Set(Vector3 position) => checkpoint.Location = new LRVector3(position.X, position.Y, position.Z);
                    form.RecordAppliedEdit("CPB", asset, path, "Move checkpoint", () => Set(after), () => Set(before));
                };
            }
            if (selectedViewerObject == ViewerSelectionType.SceneObject)
            {
                string objectId = selectedSceneObjectId;
                SceneObjectEntry entry = GetSelectedSceneObject();
                Vector3? before = GetSceneObjectPosition(objectId);
                if (entry == null || before == null) return null;
                WDB asset = entry.Scene;
                string path = GetScenePath(asset);
                return () =>
                {
                    Vector3? after = GetSceneObjectPosition(objectId);
                    if (after == null || before.Value == after.Value) return;
                    void Set(Vector3 position)
                    {
                        Vector3? current = GetSceneObjectPosition(objectId);
                        if (current != null) MoveSceneObject(objectId, position - current.Value);
                    }
                    form.RecordAppliedEdit("WDB", asset, path, "Move scene object",
                        () => Set(after.Value), () => Set(before.Value));
                };
            }
            return null;
        }

        public void ApplyViewerDragDelta(int axis, float delta)
        {
            if (this.editingRRBindex >= 0 &&
                this.editingRRBindex < this.rrbs.Count &&
                this.selectedRRBPointIndex != -1)
            {
                Vector3 move = Vector3.Zero;
                if (axis == 1)
                {
                    move.X = delta;
                }
                else if (axis == 2)
                {
                    move.Y = delta;
                }
                else if (axis == 3)
                {
                    move.Z = delta;
                }

                this.rrbs[this.editingRRBindex].MoveEditablePoint(this.selectedRRBPointIndex, move);
                this.form.RefreshSelectedRrbNode();
            }
            else if (this.selectedViewerObject == ViewerSelectionType.StartPosition &&
                this.spb?.StartPositions != null &&
                this.spb.StartPositions.ContainsKey(this.selectedStartPositionKey))
            {
                LRVector3 position = this.spb.StartPositions[this.selectedStartPositionKey].Position;
                if (axis == 1)
                {
                    position.X += delta;
                }
                else if (axis == 2)
                {
                    position.Y += delta;
                }
                else if (axis == 3)
                {
                    position.Z += delta;
                }
                this.spb.StartPositions[this.selectedStartPositionKey].Position = position;
            }
            else if (this.selectedViewerObject == ViewerSelectionType.Checkpoint &&
                     this.cpb?.Checkpoints != null &&
                     this.selectedCheckpointIndex >= 0 &&
                     this.selectedCheckpointIndex < this.cpb.Checkpoints.Length)
            {
                LRVector3 position = this.cpb.Checkpoints[this.selectedCheckpointIndex].Location;
                if (axis == 1)
                {
                    position.X += delta;
                }
                else if (axis == 2)
                {
                    position.Y += delta;
                }
                else if (axis == 3)
                {
                    position.Z += delta;
                }
                this.cpb.Checkpoints[this.selectedCheckpointIndex].Location = position;
            }
            else if (this.selectedViewerObject == ViewerSelectionType.SceneObject)
            {
                Vector3 move = Vector3.Zero;
                if (axis == 1)
                {
                    move.X = delta;
                }
                else if (axis == 2)
                {
                    move.Y = delta;
                }
                else if (axis == 3)
                {
                    move.Z = delta;
                }

                this.MoveSceneObject(this.selectedSceneObjectId, move);
            }
        }

        private string GetScenePath(WDB scene)
        {
            return scene != null && this.scenePaths.ContainsKey(scene) ? this.scenePaths[scene] : string.Empty;
        }

        private string GetSceneName(WDB scene)
        {
            string scenePath = this.GetScenePath(scene);
            return string.IsNullOrWhiteSpace(scenePath) ? "Scene" : Path.GetFileNameWithoutExtension(scenePath);
        }

        private string GetAnimatedObjectId(WDB scene, string objectName, AnimatedObjectType objectType)
        {
            string scenePath = this.GetScenePath(scene);
            string sceneName = this.GetSceneName(scene);
            return (scenePath ?? sceneName) + "::" + objectType + "::" + objectName;
        }

        private SceneObjectEntry GetSelectedSceneObject()
        {
            if (string.IsNullOrWhiteSpace(this.selectedSceneObjectId))
            {
                return null;
            }

            return this.sceneObjects.FirstOrDefault(entry =>
                string.Equals(entry.Id, this.selectedSceneObjectId, StringComparison.InvariantCultureIgnoreCase));
        }

        private Vector3? GetSceneObjectPosition(string objectId)
        {
            SceneObjectEntry entry = this.sceneObjects.FirstOrDefault(item =>
                string.Equals(item.Id, objectId, StringComparison.InvariantCultureIgnoreCase));
            if (entry == null)
            {
                return null;
            }

            LRVector3 position = GetSceneObjectPosition(entry);
            return position == null ? null : new Vector3(position.X, position.Y, position.Z);
        }

        private static LRVector3 GetSceneObjectPosition(SceneObjectEntry entry)
        {
            return entry?.Model switch
            {
                WDB_StaticModel model => model.Position,
                WDB_BDBModel model => model.Position,
                WDB_AnimatedModel model => model.Position,
                _ => null
            };
        }

        private static void SetSceneObjectPosition(SceneObjectEntry entry, LRVector3 position)
        {
            switch (entry?.Model)
            {
                case WDB_StaticModel model:
                    model.Position = position;
                    break;
                case WDB_BDBModel model:
                    model.Position = position;
                    break;
                case WDB_AnimatedModel model:
                    model.Position = position;
                    break;
            }
        }

        private static LRVector3 GetSceneObjectForward(SceneObjectEntry entry)
        {
            return entry?.Model switch
            {
                WDB_StaticModel model => model.RotationFwd,
                WDB_BDBModel model => model.RotationFwd,
                WDB_AnimatedModel model => model.RotationFwd,
                _ => null
            };
        }

        private static LRVector3 GetSceneObjectUp(SceneObjectEntry entry)
        {
            return entry?.Model switch
            {
                WDB_StaticModel model => model.RotationUp,
                WDB_BDBModel model => model.RotationUp,
                WDB_AnimatedModel model => model.RotationUp,
                _ => null
            };
        }

        private void MoveSceneObject(string objectId, Vector3 delta)
        {
            SceneObjectEntry entry = this.sceneObjects.FirstOrDefault(item =>
                string.Equals(item.Id, objectId, StringComparison.InvariantCultureIgnoreCase));
            if (entry == null)
            {
                return;
            }

            LRVector3 position = GetSceneObjectPosition(entry) ?? new LRVector3();
            position.X += delta.X;
            position.Y += delta.Y;
            position.Z += delta.Z;
            SetSceneObjectPosition(entry, position);

            AnimatedObjectEntry animatedEntry = this.animatedObjects.FirstOrDefault(item =>
                string.Equals(item.Id, entry.Id, StringComparison.InvariantCultureIgnoreCase));
            if (animatedEntry != null)
            {
                animatedEntry.WorldMatrix = CreateWorldMatrix(position, GetSceneObjectForward(entry), GetSceneObjectUp(entry));
            }
        }

        private List<string> GetModelMaterialNames(string modelName)
        {
            if (string.IsNullOrWhiteSpace(modelName) || !this.models.ContainsKey(modelName))
            {
                return new List<string>();
            }

            return this.models[modelName].parts
                .Where(part => !string.IsNullOrWhiteSpace(part.material))
                .Select(part => part.material)
                .Distinct(StringComparer.InvariantCultureIgnoreCase)
                .ToList();
        }

        private List<MabAnimationDefinition> GetAnimationsForMaterials(List<LoadedMabDefinition> loadedMabs, IEnumerable<string> materialNames)
        {
            HashSet<string> materialSet = new HashSet<string>(materialNames ?? Enumerable.Empty<string>(), StringComparer.InvariantCultureIgnoreCase);
            List<MabAnimationDefinition> matches = new List<MabAnimationDefinition>();
            if (loadedMabs == null || loadedMabs.Count == 0)
            {
                return matches;
            }

            foreach (LoadedMabDefinition mab in loadedMabs)
            {
                foreach (MabAnimationDefinition animation in mab.Animations)
                {
                    if (animation == null)
                    {
                        continue;
                    }

                    if (animation.ReferencedMaterials.Count == 0 || animation.ReferencedMaterials.Overlaps(materialSet))
                    {
                        matches.Add(animation);
                    }
                }
            }

            return matches;
        }

        private LoadedAdbDefinition GetLoadedAdb(List<LoadedAdbDefinition> loadedAdbs, int? adbIndex)
        {
            if (!adbIndex.HasValue || loadedAdbs == null)
            {
                return null;
            }

            int index = adbIndex.Value;
            return index >= 0 && index < loadedAdbs.Count ? loadedAdbs[index] : null;
        }

        private LoadedSdbDefinition GetLoadedSdb(List<LoadedSdbDefinition> loadedSdbs, int? sdbIndex)
        {
            if (!sdbIndex.HasValue || loadedSdbs == null)
            {
                return null;
            }

            int index = sdbIndex.Value;
            return index >= 0 && index < loadedSdbs.Count ? loadedSdbs[index] : null;
        }

        public int GetAnimatedSceneModelCount()
        {
            int count = 0;
            if (this.wdb?.AnimatedModels != null)
            {
                count += this.wdb.AnimatedModels.Count;
            }

            foreach (WDB scene in this.extraWdbScenes.Where(scene => scene?.AnimatedModels != null))
            {
                count += scene.AnimatedModels.Count;
            }

            return count;
        }

        public void RebuildSceneObjects()
        {
            var entries = new List<SceneObjectEntry>();
            List<WDB> scenes = new List<WDB>();
            if (this.wdb != null)
            {
                scenes.Add(this.wdb);
            }
            scenes.AddRange(this.extraWdbScenes.Where(scene => scene != null));

            foreach (WDB scene in scenes)
            {
                string scenePath = this.GetScenePath(scene);
                string sceneName = this.GetSceneName(scene);

                void AddEntry(string objectName, string modelName, AnimatedObjectType objectType, object model)
                {
                    if (string.IsNullOrWhiteSpace(objectName))
                    {
                        return;
                    }

                    entries.Add(new SceneObjectEntry
                    {
                        Id = this.GetAnimatedObjectId(scene, objectName, objectType),
                        ObjectName = objectName,
                        SceneName = sceneName,
                        ModelName = modelName ?? string.Empty,
                        SourcePath = scenePath ?? string.Empty,
                        Scene = scene,
                        ObjectType = objectType,
                        Model = model
                    });
                }

                foreach (KeyValuePair<string, WDB_StaticModel> current in scene.StaticModels)
                {
                    string modelName = string.Empty;
                    if (current.Value?.ModelRef != null &&
                        current.Value.ModelRef.IndexGDB >= 0 &&
                        current.Value.ModelRef.IndexGDB < scene.GDBs.Length)
                    {
                        modelName = scene.GDBs[current.Value.ModelRef.IndexGDB];
                    }

                    AddEntry(current.Key, modelName, AnimatedObjectType.StaticModel, current.Value);
                }

                foreach (KeyValuePair<string, WDB_BDBModel> current in scene.BDBModels)
                {
                    string modelName = string.Empty;
                    if (current.Value?.ModelRef != null &&
                        current.Value.ModelRef.IndexGDB >= 0 &&
                        current.Value.ModelRef.IndexGDB < scene.GDBs.Length)
                    {
                        modelName = scene.GDBs[current.Value.ModelRef.IndexGDB];
                    }

                    AddEntry(current.Key, modelName, AnimatedObjectType.BdbModel, current.Value);
                }

                foreach (KeyValuePair<string, WDB_AnimatedModel> current in scene.AnimatedModels)
                {
                    string modelName = string.Empty;
                    if (current.Value?.ModelRef != null &&
                        current.Value.ModelRef.IndexGDB.HasValue &&
                        current.Value.ModelRef.IndexGDB.Value >= 0 &&
                        current.Value.ModelRef.IndexGDB.Value < scene.GDBs.Length)
                    {
                        modelName = scene.GDBs[current.Value.ModelRef.IndexGDB.Value];
                    }

                    AddEntry(current.Key, modelName, AnimatedObjectType.AnimatedModel, current.Value);
                }
            }
            this.sceneObjects = entries;
        }

        public void RebuildAnimatedObjects()
        {
            var entries = new List<AnimatedObjectEntry>();
            HashSet<string> addedIds = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
            List<WDB> scenes = new List<WDB>();
            if (this.wdb != null)
            {
                scenes.Add(this.wdb);
            }
            scenes.AddRange(this.extraWdbScenes.Where(scene => scene != null));

            foreach (WDB scene in scenes)
            {
                string scenePath = this.GetScenePath(scene);
                string sceneName = this.GetSceneName(scene);
                List<LoadedMabDefinition> loadedMabs = this.sceneMabs.ContainsKey(scene) ? this.sceneMabs[scene] : new List<LoadedMabDefinition>();
                List<LoadedAdbDefinition> loadedAdbs = this.sceneAdbs.ContainsKey(scene) ? this.sceneAdbs[scene] : new List<LoadedAdbDefinition>();
                List<LoadedSdbDefinition> loadedSdbs = this.sceneSdbs.ContainsKey(scene) ? this.sceneSdbs[scene] : new List<LoadedSdbDefinition>();

                void AddEntry(string objectName, string modelName, Matrix worldMatrix, AnimatedObjectType objectType, int? adbIndex = null, int? sdbIndex = null)
                {
                    if (string.IsNullOrWhiteSpace(objectName) || string.IsNullOrWhiteSpace(modelName) || !this.models.ContainsKey(modelName))
                    {
                        return;
                    }

                    List<string> materialNames = this.GetModelMaterialNames(modelName);
                    List<MabAnimationDefinition> matchingAnimations = this.GetAnimationsForMaterials(loadedMabs, materialNames);
                    LoadedAdbDefinition linkedAdb = this.GetLoadedAdb(loadedAdbs, adbIndex);
                    LoadedSdbDefinition linkedSdb = this.GetLoadedSdb(loadedSdbs, sdbIndex);

                    AnimatedObjectEntry entry = new AnimatedObjectEntry
                    {
                        Id = this.GetAnimatedObjectId(scene, objectName, objectType),
                        ObjectName = objectName,
                        SceneName = sceneName,
                        ModelName = modelName,
                        SourcePath = scenePath ?? string.Empty,
                        SceneKey = scenePath ?? sceneName,
                        ObjectType = objectType,
                        WorldMatrix = worldMatrix,
                        Scene = scene,
                        AdbIndex = adbIndex,
                        SdbIndex = sdbIndex,
                        AdbDefinition = linkedAdb,
                        SdbDefinition = linkedSdb
                    };

                    foreach (string materialName in materialNames)
                    {
                        entry.MaterialNames.Add(materialName);
                    }

                    foreach (MabAnimationDefinition animation in matchingAnimations)
                    {
                        entry.Animations.Add(animation);
                        entry.AvailableAnimations.Add(new AnimatedObjectAnimationOption
                        {
                            Id = entry.Id + "::mat::" + animation.Id,
                            DisplayName = "Material: " + animation.DisplayName,
                            Kind = AnimatedObjectAnimationKind.Material,
                            MaterialAnimation = animation
                        });
                    }

                    if (linkedAdb?.Animations != null)
                    {
                        foreach (AdbAnimationDefinition animation in linkedAdb.Animations)
                        {
                            entry.AvailableAnimations.Add(new AnimatedObjectAnimationOption
                            {
                                Id = entry.Id + "::adb::" + animation.Id,
                                DisplayName = "Transform: " + animation.DisplayName,
                                Kind = AnimatedObjectAnimationKind.Transform,
                                TransformAnimation = animation
                            });
                        }
                    }

                    if (entry.AvailableAnimations.Count == 0 && linkedSdb?.Source?.Nodes?.Count is not > 0)
                    {
                        return;
                    }

                    if (!addedIds.Add(entry.Id))
                    {
                        return;
                    }

                    entries.Add(entry);
                }

                foreach (KeyValuePair<string, WDB_StaticModel> current in scene.StaticModels)
                {
                    if (current.Value?.ModelRef == null)
                    {
                        continue;
                    }

                    int gdbIndex = current.Value.ModelRef.IndexGDB;
                    if (gdbIndex < 0 || gdbIndex >= scene.GDBs.Length)
                    {
                        continue;
                    }

                    AddEntry(
                        current.Key,
                        scene.GDBs[gdbIndex],
                        CreateWorldMatrix(current.Value.Position, current.Value.RotationFwd, current.Value.RotationUp),
                        AnimatedObjectType.StaticModel);
                }

                foreach (KeyValuePair<string, WDB_BDBModel> current in scene.BDBModels)
                {
                    if (current.Value?.ModelRef == null)
                    {
                        continue;
                    }

                    int gdbIndex = current.Value.ModelRef.IndexGDB;
                    if (gdbIndex < 0 || gdbIndex >= scene.GDBs.Length)
                    {
                        continue;
                    }

                    AddEntry(
                        current.Key,
                        scene.GDBs[gdbIndex],
                        CreateWorldMatrix(current.Value.Position, current.Value.RotationFwd, current.Value.RotationUp),
                        AnimatedObjectType.BdbModel);
                }

                foreach (KeyValuePair<string, WDB_AnimatedModel> current in scene.AnimatedModels)
                {
                    if (current.Value?.ModelRef == null || !current.Value.ModelRef.IndexGDB.HasValue)
                    {
                        continue;
                    }

                    int gdbIndex = current.Value.ModelRef.IndexGDB.Value;
                    if (gdbIndex < 0 || gdbIndex >= scene.GDBs.Length)
                    {
                        continue;
                    }

                    AddEntry(
                        current.Key,
                        scene.GDBs[gdbIndex],
                        CreateWorldMatrix(current.Value.Position, current.Value.RotationFwd, current.Value.RotationUp),
                        AnimatedObjectType.AnimatedModel,
                        current.Value.ModelRef.IndexADB,
                        current.Value.ModelRef.IndexSDB);
                }
            }

            this.animatedObjects = entries;
            HashSet<string> validIds = new HashSet<string>(entries.Select(entry => entry.Id), StringComparer.InvariantCultureIgnoreCase);
            foreach (string key in this.animatedObjectPlaybacks.Keys.Where(key => !validIds.Contains(key)).ToList())
            {
                this.animatedObjectPlaybacks.Remove(key);
            }
        }

        public void PlayAnimatedObject(AnimatedObjectEntry entry, AnimatedObjectAnimationOption animationOption, bool loop)
        {
            if (entry == null || animationOption == null)
            {
                return;
            }

            this.animatedObjectPlaybacks[entry.Id] = new AnimatedObjectPlayback
            {
                Entry = entry,
                AnimationOption = animationOption,
                Loop = loop,
                ElapsedSeconds = 0f
            };
        }

        private int GetAnimationSequenceStep(AnimatedObjectPlayback playback)
        {
            MabAnimationDefinition animation = playback?.MaterialAnimation;
            if (animation == null || animation.SequenceFrames.Count == 0)
            {
                return 0;
            }

            int logicalFrameCount = Math.Max(animation.LogicalFrameCount, 1);
            int currentFrame = playback.GetCurrentFrameIndex();
            if (logicalFrameCount <= 1 || animation.SequenceFrames.Count == 1)
            {
                return 0;
            }

            return Math.Min((currentFrame * animation.SequenceFrames.Count) / logicalFrameCount, animation.SequenceFrames.Count - 1);
        }

        private Material ResolveAnimatedOverrideMaterial(string baseMaterialName, MabFrameDefinition frame)
        {
            if (frame == null)
            {
                return null;
            }

            Material baseMaterial = null;
            if (!string.IsNullOrWhiteSpace(baseMaterialName))
            {
                this.materials.TryGetValue(baseMaterialName, out baseMaterial);
            }

            if (baseMaterial != null &&
                string.Equals(baseMaterialName, frame.MaterialName, StringComparison.InvariantCultureIgnoreCase))
            {
                return Loader.ResolveAnimatedMaterialFrame(baseMaterial, base.GraphicsDevice, frame.FrameIndex);
            }

            if (!string.IsNullOrWhiteSpace(frame.MaterialName) &&
                this.materials.TryGetValue(frame.MaterialName, out Material swappedMaterial))
            {
                return swappedMaterial;
            }

            return baseMaterial == null
                ? null
                : Loader.ResolveAnimatedMaterialFrame(baseMaterial, base.GraphicsDevice, frame.FrameIndex);
        }

        private Dictionary<string, Material> GetAnimatedMaterialOverrides(AnimatedObjectEntry entry)
        {
            if (entry == null || !this.animatedObjectPlaybacks.TryGetValue(entry.Id, out AnimatedObjectPlayback playback))
            {
                return null;
            }

            MabAnimationDefinition animation = playback.MaterialAnimation;
            if (animation == null)
            {
                return null;
            }

            List<string> animatedMaterials = entry.MaterialNames
                .Where(name => !string.IsNullOrWhiteSpace(name) && animation.ReferencedMaterials.Contains(name))
                .Distinct(StringComparer.InvariantCultureIgnoreCase)
                .ToList();

            if (animatedMaterials.Count == 0)
            {
                animatedMaterials = animation.SequenceFrames
                    .Select(frame => frame.MaterialName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct(StringComparer.InvariantCultureIgnoreCase)
                    .ToList();
            }

            if (animatedMaterials.Count == 0 || animation.SequenceFrames.Count == 0)
            {
                return null;
            }

            Dictionary<string, Material> overrides = new Dictionary<string, Material>(StringComparer.InvariantCultureIgnoreCase);
            int animationStep = this.GetAnimationSequenceStep(playback);
            for (int materialIndex = 0; materialIndex < animatedMaterials.Count; materialIndex++)
            {
                MabFrameDefinition frame = animation.SequenceFrames[(animationStep + materialIndex) % animation.SequenceFrames.Count];
                string baseMaterialName = animatedMaterials[materialIndex];
                Material resolvedMaterial = this.ResolveAnimatedOverrideMaterial(baseMaterialName, frame);
                if (resolvedMaterial == null)
                {
                    continue;
                }

                overrides[baseMaterialName] = resolvedMaterial;
            }

            return overrides.Count == 0 ? null : overrides;
        }

        private Matrix GetAnimatedObjectMatrix(AnimatedObjectEntry entry)
        {
            this.animatedObjectPlaybacks.TryGetValue(entry.Id, out AnimatedObjectPlayback playback);
            return AnimatedObjectPose.GetEntityWorldMatrix(entry, playback);
        }

        private Dictionary<ushort, Matrix> GetAnimatedBoneTransforms(AnimatedObjectEntry entry, float modelScale)
        {
            if (entry == null)
            {
                return null;
            }

            this.animatedObjectPlaybacks.TryGetValue(entry.Id, out AnimatedObjectPlayback playback);
            return AnimatedObjectPose.Evaluate(entry, playback, modelScale);
        }

        private void DrawScene(WDB scene)
        {
            if (scene == null)
            {
                return;
            }

            if (this.doDrawStaticObj)
            {
                HashSet<int> referencedGdbIndices = new HashSet<int>();
                foreach (KeyValuePair<string, WDB_StaticModel> current in scene.StaticModels)
                {
                    if (current.Value?.ModelRef == null)
                    {
                        continue;
                    }

                    int gdbIndex = current.Value.ModelRef.IndexGDB;
                    if (gdbIndex < 0 || gdbIndex >= scene.GDBs.Length)
                    {
                        continue;
                    }

                    string gdbName = scene.GDBs[gdbIndex];
                    if (!this.models.ContainsKey(gdbName))
                    {
                        continue;
                    }

                    referencedGdbIndices.Add(gdbIndex);
                    AnimatedObjectEntry entry = this.animatedObjects.FirstOrDefault(item => string.Equals(item.Id, this.GetAnimatedObjectId(scene, current.Key, AnimatedObjectType.StaticModel), StringComparison.InvariantCultureIgnoreCase));
                    this.models[gdbName].Draw(this, this.basicEffect, entry?.WorldMatrix ?? CreateWorldMatrix(current.Value.Position, current.Value.RotationFwd, current.Value.RotationUp), null, this.GetAnimatedMaterialOverrides(entry));
                }

                foreach (KeyValuePair<string, WDB_BDBModel> current in scene.BDBModels)
                {
                    if (current.Value?.ModelRef == null)
                    {
                        continue;
                    }

                    int gdbIndex = current.Value.ModelRef.IndexGDB;
                    if (gdbIndex < 0 || gdbIndex >= scene.GDBs.Length)
                    {
                        continue;
                    }

                    string gdbName = scene.GDBs[gdbIndex];
                    if (!this.models.ContainsKey(gdbName))
                    {
                        continue;
                    }

                    referencedGdbIndices.Add(gdbIndex);
                    AnimatedObjectEntry entry = this.animatedObjects.FirstOrDefault(item => string.Equals(item.Id, this.GetAnimatedObjectId(scene, current.Key, AnimatedObjectType.BdbModel), StringComparison.InvariantCultureIgnoreCase));
                    this.models[gdbName].Draw(this, this.basicEffect, entry?.WorldMatrix ?? CreateWorldMatrix(current.Value.Position, current.Value.RotationFwd, current.Value.RotationUp), null, this.GetAnimatedMaterialOverrides(entry));
                }

                foreach (WDB_AnimatedModel animatedModel in scene.AnimatedModels.Values)
                {
                    if (animatedModel?.ModelRef?.IndexGDB is int animatedGdbIndex &&
                        animatedGdbIndex >= 0 &&
                        animatedGdbIndex < scene.GDBs.Length)
                    {
                        referencedGdbIndices.Add(animatedGdbIndex);
                    }
                }

                for (int i = 0; i < scene.GDBs.Length; i++)
                {
                    if (!referencedGdbIndices.Contains(i) && this.models.ContainsKey(scene.GDBs[i]))
                    {
                        this.models[scene.GDBs[i]].Draw(this, this.basicEffect);
                    }
                }
            }

            if (this.doDrawAnimObj)
            {
                foreach (KeyValuePair<string, WDB_AnimatedModel> current in scene.AnimatedModels)
                {
                    if (current.Value?.ModelRef == null || !current.Value.ModelRef.IndexGDB.HasValue)
                    {
                        continue;
                    }

                    int gdbIndex = current.Value.ModelRef.IndexGDB.Value;
                    if (gdbIndex < 0 || gdbIndex >= scene.GDBs.Length)
                    {
                        continue;
                    }

                    string gdbName = scene.GDBs[gdbIndex];
                    if (!this.models.ContainsKey(gdbName))
                    {
                        continue;
                    }

                    AnimatedObjectEntry entry = this.animatedObjects.FirstOrDefault(item => string.Equals(item.Id, this.GetAnimatedObjectId(scene, current.Key, AnimatedObjectType.AnimatedModel), StringComparison.InvariantCultureIgnoreCase));
                    Matrix worldMatrix = entry == null
                        ? CreateWorldMatrix(current.Value.Position, current.Value.RotationFwd, current.Value.RotationUp)
                        : this.GetAnimatedObjectMatrix(entry);
                    Dictionary<ushort, Matrix> boneTransforms = this.GetAnimatedBoneTransforms(entry, this.models[gdbName].scale);
                    this.models[gdbName].Draw(this, this.basicEffect, worldMatrix, null, this.GetAnimatedMaterialOverrides(entry), boneTransforms);
                }
            }
        }

        private void DrawSelectedSceneObjectBounds()
        {
            SceneObjectEntry entry = this.GetSelectedSceneObject();
            if (this.selectedViewerObject != ViewerSelectionType.SceneObject || entry == null ||
                string.IsNullOrWhiteSpace(entry.ModelName) || !this.models.TryGetValue(entry.ModelName, out Model model) ||
                model.parts.Count == 0)
            {
                return;
            }

            model.DrawBoundingBox(this, this.basicEffect, this.GetSceneObjectWorldMatrix(entry), this.GetSceneObjectBoneTransforms(entry, model));
        }

        private Dictionary<ushort, Matrix> GetSceneObjectBoneTransforms(SceneObjectEntry entry, Model model)
        {
            if (entry.ObjectType != AnimatedObjectType.AnimatedModel)
                return null;
            AnimatedObjectEntry animated = this.animatedObjects.FirstOrDefault(item =>
                string.Equals(item.Id, entry.Id, StringComparison.InvariantCultureIgnoreCase));
            return this.GetAnimatedBoneTransforms(animated, model.scale);
        }

        private Matrix GetSceneObjectWorldMatrix(SceneObjectEntry entry)
        {
            Matrix matrix = CreateWorldMatrix(GetSceneObjectPosition(entry), GetSceneObjectForward(entry), GetSceneObjectUp(entry));
            AnimatedObjectEntry animated = this.animatedObjects.FirstOrDefault(item =>
                string.Equals(item.Id, entry?.Id, StringComparison.InvariantCultureIgnoreCase));
            return animated != null && entry.ObjectType == AnimatedObjectType.AnimatedModel
                ? this.GetAnimatedObjectMatrix(animated)
                : matrix;
        }

        private static Matrix CreateWorldMatrix(LRVector3 position, LRVector3 rotationFwd, LRVector3 rotationUp)
        {
            return Utils.CreateWorldMatrix(position, rotationFwd, rotationUp);
        }

        public void ClearTrackData()
        {
            this.track = false;
            this.rab = null;
            this.sceneDocument = null;
            this.raceInspection = null;
            this.selectedRaceInspectionPath = null;
            this.raceInspectionSample = null;
            this.selectedRaceInspectionIssue = null;
            this.form?.ClearRaceInspection();
            this.stagedComparison = null;
            this.selectedStagedComparison = null;
            this.form?.ClearStagedComparison();
            this.cameraPaths = Array.Empty<CameraPathEntry>();
            this.form?.refreshCameraPaths();
            this.form?.refreshAssets();
            this.sceneRenderData = null;
            this.pwb = null;
            this.wdb = null;
            this.extraWdbScenes.Clear();
            this.scenePaths.Clear();
            this.sceneMabs.Clear();
            this.sceneAdbs.Clear();
            this.sceneSdbs.Clear();
            this.animatedObjects = new List<AnimatedObjectEntry>();
            this.animatedObjectPlaybacks.Clear();
            this.spb = null;
            this.cpb = null;
            this.hzb = null;
            this.evb = null;
            this.environmentTriggerFile = null;
            this.mainTriggerFile = null;
			this.targetPointFile = null;
            this.skb = null;
            this.skbmesh = null;
            this.embs.Clear();
            this.emitterDefinitions.Clear();
            this.rrbs.Clear();
            this.currentEnvironmentTriggerPath = string.Empty;
            this.currentMainTriggerPath = string.Empty;
			this.currentTargetPointPath = string.Empty;
            this.totalElapsedSeconds = 0f;
            foreach (LR1TrackEditor.Model model in this.models.Values)
            {
                DisposeModelBuffers(model);
            }
            this.models.Clear();
            this.materials.Clear();
            foreach (CollisionModelInstance collisionModel in this.collisionModels)
            {
                DisposeModelBuffers(collisionModel?.Model);
            }
            this.collisionModels.Clear();
            this.sceneObjects = new List<SceneObjectEntry>();
            this.animatedObjects = new List<AnimatedObjectEntry>();
            this.animatedObjectPlaybacks.Clear();
            this.currentPWBfile = "";
            this.currentWDBfile = "";
            this.currentRABfile = "";
            this.form?.SetLoadedCourse(null);
            this.currentGDBfile = "";
            this.currentmatfile = "";
            this.currentSKBfile = "";
            this.currentSPBfile = "";
            this.currentCPBfile = "";
            this.currentHZBfile = "";
            this.gamedir = "";
            this.editingRRBindex = -1;
            this.selectedRRBPointIndex = -1;
            this.ClearViewerSelection();
            this.selectedGameplayInteraction = null;

            DisposeModelBuffers(this.loadedmodel);
            DisposeModelBuffers(this.pupbrick);
            DisposeModelBuffers(this.puptrail);
            DisposeModelBuffers(this.enhabrick);
            DisposeModelBuffers(this.enhatrail);
            this.loadedmodel = null;
            this.pupbrick = null;
            this.puptrail = null;
            this.enhabrick = null;
            this.enhatrail = null;
            this.corematerials.Clear();
        }

        public void Select(int mousex, int mousey, bool multiselect)
        {
            this.ClearTriggerSelection();
            Vector3 position = base.GraphicsDevice.Viewport.Unproject(new Vector3((float)mousex, (float)mousey, 0f), this.basicEffect.Projection, this.basicEffect.View, Matrix.Identity);
            Vector3 direction = base.GraphicsDevice.Viewport.Unproject(new Vector3((float)mousex, (float)mousey, 1f), this.basicEffect.Projection, this.basicEffect.View, Matrix.Identity) - position;
            direction.Normalize();
            Ray input = new Ray(position, direction);
            float maxValue = float.MaxValue;
            if (this.editmode == 2 && this.rrbEditMode && this.doDrawRRB)
            {
                int selectedPathIndex = -1;
                int selectedPointIndex = -1;
                for (int pathIndex = 0; pathIndex < this.rrbs.Count; pathIndex++)
                {
                    RRBFile rrb = this.rrbs[pathIndex];
                    if (rrb?.display != true || rrb.points == null)
                    {
                        continue;
                    }

                    for (int pointIndex = 0; pointIndex < rrb.points.Count; pointIndex++)
                    {
                        Vector3 markerPosition = rrb.points[pointIndex].Position;
                        BoundingBox box = new BoundingBox(markerPosition - new Vector3(9f), markerPosition + new Vector3(9f));
                        float? hit = input.Intersects(box);
                        if (hit != null && hit.Value < maxValue)
                        {
                            maxValue = hit.Value;
                            selectedPathIndex = pathIndex;
                            selectedPointIndex = pointIndex;
                        }
                    }

                    Vector3 secondaryPosition = rrb.LoopPosition;
                    BoundingBox secondaryBox = new BoundingBox(secondaryPosition - new Vector3(9f), secondaryPosition + new Vector3(9f));
                    float? secondaryHit = input.Intersects(secondaryBox);
                    if (secondaryHit != null && secondaryHit.Value < maxValue)
                    {
                        maxValue = secondaryHit.Value;
                        selectedPathIndex = pathIndex;
                        selectedPointIndex = RRBFile.SecondaryPosePointIndex;
                    }
                }

                if (selectedPathIndex >= 0)
                {
                    this.editingRRBindex = selectedPathIndex;
                    this.selectedRRBPointIndex = selectedPointIndex;
                    this.selectedViewerObject = ViewerSelectionType.None;
                    this.ClearTriggerSelection();
                    this.form.SelectRrbNode(selectedPathIndex, selectedPointIndex);
                }
                else
                {
                    this.selectedRRBPointIndex = -1;
                    this.form.SelectRrbNode(this.editingRRBindex, -1);
                }
            }
            else if ((this.editmode != 1) || (this.pwb is null))
            {
                ViewerSelectionType selectedType = ViewerSelectionType.None;
                int selectedIndex = -1;
                if (this.doDrawSPB && this.spb?.StartPositions != null)
                {
                    foreach (KeyValuePair<int, SPB_StartPosition> current in this.spb.StartPositions)
                    {
                        Vector3 markerPosition = current.Value.Position.toXNAVector();
                        BoundingBox box = new BoundingBox(markerPosition - new Vector3(8f), markerPosition + new Vector3(8f));
                        float? hit = input.Intersects(box);
                        if (hit != null && hit.Value < maxValue)
                        {
                            maxValue = hit.Value;
                            selectedType = ViewerSelectionType.StartPosition;
                            selectedIndex = current.Key;
                        }
                    }
                }

                if (this.doDrawCPB && this.cpb?.Checkpoints != null)
                {
                    for (int i = 0; i < this.cpb.Checkpoints.Length; i++)
                    {
                        Vector3 markerPosition = this.cpb.Checkpoints[i].Location.toXNAVector();
                        BoundingBox box = new BoundingBox(markerPosition - new Vector3(10f), markerPosition + new Vector3(10f));
                        float? hit = input.Intersects(box);
                        if (hit != null && hit.Value < maxValue)
                        {
                            maxValue = hit.Value;
                            selectedType = ViewerSelectionType.Checkpoint;
                            selectedIndex = i;
                        }
                    }
                }

                string hitTriggerSource = string.Empty;
                int hitTriggerIndex = -1;
                if (this.doDrawEnvironmentTRB)
                    ConsiderTriggerHit(this.environmentTriggerFile, "ENVIRON", input, ref maxValue, ref hitTriggerSource, ref hitTriggerIndex);
                if (this.doDrawMainTRB)
                    ConsiderTriggerHit(this.mainTriggerFile, "MAIN", input, ref maxValue, ref hitTriggerSource, ref hitTriggerIndex);
				if (this.doDrawTargetPoints)
					ConsiderTargetPointHit(this.targetPointFile, "TGB", input, ref maxValue, ref hitTriggerSource, ref hitTriggerIndex);

                foreach (SceneObjectEntry entry in this.sceneObjects)
                {
                    if (string.IsNullOrWhiteSpace(entry.ModelName) || !this.models.TryGetValue(entry.ModelName, out Model model) || model.parts.Count == 0)
                        continue;
                    Matrix objectMatrix = GetSceneObjectWorldMatrix(entry);
                    float? hit = input.Intersects(model.GetWorldBoundingBox(objectMatrix, this.GetSceneObjectBoneTransforms(entry, model)));
                    if (hit != null && hit.Value < maxValue)
                    {
                        maxValue = hit.Value;
                        selectedType = ViewerSelectionType.SceneObject;
                        selectedIndex = this.sceneObjects.IndexOf(entry);
                    }
                }

                if (hitTriggerIndex >= 0 && selectedType == ViewerSelectionType.None)
                {
                    this.selectedTriggerSource = hitTriggerSource;
                    this.selectedTriggerIndex = hitTriggerIndex;
                    this.ClearViewerSelectionExceptTrigger();
                    this.form.SelectTrigger(hitTriggerSource, hitTriggerIndex);
                }
                else if (selectedType == ViewerSelectionType.StartPosition)
                {
                    this.ClearTriggerSelection();
                    this.selectedViewerObject = ViewerSelectionType.StartPosition;
                    this.selectedStartPositionKey = selectedIndex;
                    this.selectedCheckpointIndex = -1;
                }
                else if (selectedType == ViewerSelectionType.Checkpoint)
                {
                    this.ClearTriggerSelection();
                    this.selectedViewerObject = ViewerSelectionType.Checkpoint;
                    this.selectedCheckpointIndex = selectedIndex;
                    this.selectedStartPositionKey = -1;
                }
                else if (selectedType == ViewerSelectionType.SceneObject)
                {
                    this.ClearTriggerSelection();
                    SceneObjectEntry entry = this.sceneObjects[selectedIndex];
                    this.selectedViewerObject = ViewerSelectionType.SceneObject;
                    this.selectedSceneObjectId = entry.Id;
                    this.selectedStartPositionKey = -1;
                    this.selectedCheckpointIndex = -1;
                    this.form.SelectSceneObject(entry.Id);
                }
                else
                {
                    this.ClearViewerSelection();
                }
            }
            else
            {
                int item = -1;
                bool flag = false;
                int num3 = 0;
                while (true)
                {
                    BoundingBox box;
                    float? nullable;
                    bool flag2 = num3 < this.pwb.ColorBricks.Count;
                    if (!flag2)
                    {
                        num3 = 0;
                        while (true)
                        {
                            flag2 = num3 < this.pwb.WhiteBricks.Count;
                            if (!flag2)
                            {
                                bool flag1;
                                if (maxValue == float.MaxValue)
                                {
                                    flag1 = true;
                                }
                                else if (InputHandler.fillmode != 0)
                                {
                                    flag1 = false;
                                }
                                else
                                {
                                    float? nullable2 = Utils.distanceToTriangle(input);
                                    float num5 = maxValue;
                                    flag1 = (nullable2.GetValueOrDefault() < num5) && (nullable2 != null);
                                }
                                if (flag1)
                                {
                                    if (!multiselect)
                                    {
                                        this.form.DeselectBricks();
                                    }
                                }
                                else if (!multiselect)
                                {
                                    this.form.SelectBricks(new int[] { item }, new bool[] { flag });
                                }
                                else
                                {
                                    int index = -1;
                                    num3 = 0;
                                    while (true)
                                    {
                                        flag2 = num3 < this.SelectedBrickIndices.Count;
                                        if (flag2)
                                        {
                                            if ((this.SelectedBrickIndices[num3] != item) || (this.SelectedBricksColored[num3] != flag))
                                            {
                                                num3++;
                                                continue;
                                            }
                                            index = num3;
                                        }
                                        if (index != -1)
                                        {
                                            this.SelectedBrickIndices.RemoveAt(index);
                                            this.SelectedBricksColored.RemoveAt(index);
                                        }
                                        else
                                        {
                                            this.SelectedBrickIndices.Add(item);
                                            this.SelectedBricksColored.Add(flag);
                                        }
                                        this.form.SelectBricks(this.SelectedBrickIndices.ToArray(), this.SelectedBricksColored.ToArray());
                                        break;
                                    }
                                }
                                break;
                            }
                            PWB_WhiteBrick brick2 = this.pwb.WhiteBricks[num3];
                            Vector3 vector4 = brick2.Position.toXNAVector();
                            box = this.enhabrick.boundingbox.Transform(Matrix.CreateTranslation(vector4));
                            nullable = input.Intersects(box);
                            if ((nullable != null) && (nullable.Value < maxValue))
                            {
                                maxValue = nullable.Value;
                                flag = false;
                                item = num3;
                            }
                            num3++;
                        }
                        break;
                    }
                    PWB_ColorBrick brick = this.pwb.ColorBricks[num3];
                    Matrix transform = Matrix.CreateTranslation(brick.Position.X, brick.Position.Y, brick.Position.Z);
                    box = this.pupbrick.boundingbox.Transform(transform);
                    nullable = input.Intersects(box);
                    if ((nullable != null) && (nullable.Value < maxValue))
                    {
                        maxValue = nullable.Value;
                        flag = true;
                        item = num3;
                    }
                    num3++;
                }
            }
        }

        public void ClearTriggerSelection()
        {
            this.selectedTriggerSource = string.Empty;
            this.selectedTriggerIndex = -1;
        }

        public void ClearViewerSelectionExceptTrigger()
        {
            this.selectedViewerObject = ViewerSelectionType.None;
            this.selectedStartPositionKey = -1;
            this.selectedCheckpointIndex = -1;
            this.selectedRRBPointIndex = -1;
            this.selectedSceneObjectId = string.Empty;
        }

        private static void ConsiderTriggerHit(TRB triggerFile, string source, Ray ray, ref float maxValue, ref string selectedSource, ref int selectedIndex)
        {
            if (triggerFile?.Triggers == null) return;
            for (int i = 0; i < triggerFile.Triggers.Length; i++)
            {
                TRB_Unknown27 trigger = triggerFile.Triggers[i];
                if (trigger?.HasPosition != true) continue;
                Vector3 position = trigger.Position.toXNAVector();
                float size = Math.Max(7f, trigger.Radius);
                float? hit = ray.Intersects(new BoundingBox(position - new Vector3(size), position + new Vector3(size)));
                if (hit != null && hit.Value < maxValue)
                {
                    maxValue = hit.Value;
                    selectedSource = source;
                    selectedIndex = i;
                }
            }
        }

		private static void ConsiderTargetPointHit(TGB targetFile, string source, Ray ray, ref float maxValue, ref string selectedSource, ref int selectedIndex)
		{
			if (targetFile?.Targets == null) return;
			for (int i = 0; i < targetFile.Targets.Length; i++)
			{
				TGB_Trigger target = targetFile.Targets[i];
				if (target?.Position == null) continue;
				Vector3 position = target.Position.toXNAVector();
				float? hit = ray.Intersects(new BoundingBox(position - new Vector3(7f), position + new Vector3(7f)));
				if (hit != null && hit.Value < maxValue)
				{
					maxValue = hit.Value;
					selectedSource = source;
					selectedIndex = i;
				}
			}
		}

        public void ToggleFullscreen()
        {
            Console.WriteLine("Toggling fullscreen");
            this.fullscreen = !this.fullscreen;
            this.graphics.IsFullScreen = this.fullscreen;
            this.graphics.ApplyChanges();
            this.width = base.GraphicsDevice.Viewport.Width;
            this.height = base.GraphicsDevice.Viewport.Height;
            this.RefreshProjectionSettings();

            if (this.fullscreen)
            {
                MouseHelper.SetPosition(IntPtr.Zero, this.width / 2, this.height / 2);
                base.IsMouseVisible = false;
                this.mouselock = true;
            }
            else
            {
                this.mouselock = false;
                base.IsMouseVisible = true;
            }
        }

        protected override void Update(GameTime gameTime)
        {
            HideDefaultGameWindow();
            ApplyPendingSurfaceReset();
            m_gameThread.RunPending();
            InputHandler.handleinput(this);
            this.form.updateCameraPosition(this.cameraPosition);
            Vector3 vector = new Vector3((float)(Math.Sin(3.1415926535897931 * this.Yaw) * Math.Cos(3.1415926535897931 * this.Pitch)), (float)(Math.Cos(3.1415926535897931 * this.Yaw) * Math.Cos(3.1415926535897931 * this.Pitch)), (float)Math.Sin(3.1415926535897931 * this.Pitch));
            this.basicEffect.View = Matrix.CreateLookAt(this.cameraPosition, this.cameraPosition + vector, new Vector3(0f, 0f, 1f));
            Vector3 vector2 = new Vector3(0f, 0f, -5f + (27f * ((float)Math.Min((double)this.Pitch, 0.18))));
            this.backgrnd.View = Matrix.CreateLookAt(new Vector3(0f, 4f, 2.5f) + vector2, new Vector3(0f, 1f, 2.5f) + vector2, new Vector3(0f, 0f, 1f));
            this.brickrotation += 0.04f;
            if (this.brickrotation >= 2f)
            {
                this.brickrotation -= 2f;
            }
            this.totalElapsedSeconds += (float)gameTime.ElapsedGameTime.TotalSeconds;
            this.UpdateAnimatedObjects((float)gameTime.ElapsedGameTime.TotalSeconds);
            base.Update(gameTime);
        }

        private void UpdateAnimatedObjects(float elapsedSeconds)
        {
            foreach (KeyValuePair<string, AnimatedObjectPlayback> current in this.animatedObjectPlaybacks.ToList())
            {
                current.Value.ElapsedSeconds += elapsedSeconds;
                // Keep a completed transform's final pose until Stop/restart; material previews still expire.
                if (current.Value.IsFinished() && current.Value.TransformAnimation == null)
                    this.animatedObjectPlaybacks.Remove(current.Key);
            }
        }

        public bool gameFormFocused => this.IsActive;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetParent(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int X,
            int Y,
            int cx,
            int cy,
            uint uFlags);
    }
}
