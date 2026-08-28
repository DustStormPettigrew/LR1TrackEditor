using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LibLR1;
using LibLR1.Inspection;
using LR1Tools.Adapters;
using LR1Tools.Contracts;

namespace LR1TrackEditor.Scene
{
    internal sealed class TrackSceneAssembler
    {
        private readonly TrackDocumentOptions m_options;
        private readonly List<TrackAssetRecord> m_assets = new List<TrackAssetRecord>();
        private readonly List<TrackAnimationPackage> m_animations = new List<TrackAnimationPackage>();
        private readonly Dictionary<string, TrackNativeAsset> m_nativeAssets = new Dictionary<string, TrackNativeAsset>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> m_projectedAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly TrackScene m_scene = new TrackScene();
        private string m_rabDirectory;
        private string m_commonDirectory;

        public TrackSceneAssembler(TrackDocumentOptions options)
        {
            m_options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public TrackSceneDocument Open(string rabPath)
        {
            if (string.IsNullOrWhiteSpace(rabPath)) throw new ArgumentException("A RAB path is required.", nameof(rabPath));
            string sourcePath = Path.GetFullPath(rabPath);
            if (!File.Exists(sourcePath)) throw new FileNotFoundException("RAB file not found.", sourcePath);

            m_rabDirectory = Path.GetDirectoryName(sourcePath) ?? string.Empty;
            m_commonDirectory = FindCommonDirectory(m_rabDirectory);
            FormatInspectionResult<object> rabInspection = ReadRegistered("RAB", sourcePath);
            RAB rab = (RAB)rabInspection.Document;
            m_nativeAssets[sourcePath] = new TrackNativeAsset("RAB", rabInspection);
            Observe(new TrackAssetRecord
            {
                Role = "RAB",
                SourcePath = sourcePath,
                Reference = Path.GetFileName(sourcePath),
                Format = "RAB",
                ResolvedPath = sourcePath,
                Status = TrackAssetStatus.Resolved,
                Projected = true,
                Detail = "Parsed by LibLR1.RAB."
            });

            m_scene.Id = Path.GetFileNameWithoutExtension(sourcePath);
            m_scene.SourceId = sourcePath;
            m_scene.Name = rab.TrackTitle ?? m_scene.Id;
            m_scene.SourceName = Path.GetFileName(sourcePath);
            m_scene.SourceFormat = "RAB";
            m_scene.SourcePath = sourcePath;
            m_scene.Metadata["SourceSha256"] = TrackSceneDocument.HashFile(sourcePath);
            m_scene.Metadata["SourcePolicy"] = "LibLR1 native parsing; LR1Tools read-only scene projection";

            if (rab.Track == null)
                throw new InvalidDataException("RAB does not contain a track record: " + sourcePath);

            AssembleTrack(rab.Track, sourcePath);
            WDBAdapter.ResolveMeshReferences(m_scene);
            RecordTotals();

            return new TrackSceneDocument(
                sourcePath,
                m_scene.Metadata["SourceSha256"],
                rab,
                m_scene,
                m_animations,
                m_assets,
                m_nativeAssets);
        }

        private void AssembleTrack(RAB_Track track, string rabPath)
        {
            ProcessWdb("TrackScene", rabPath, track.TrackScene, optional: false, collision: false);
            ProcessFlyInCamera(track, rabPath);
            if (m_options.IncludeBackgroundScenes)
            {
                ProcessWdb("BackgroundScene", rabPath, track.BackgroundScene, optional: true, collision: false);
                ProcessWdb("BlendedScene", rabPath, track.BlendedScene, optional: true, collision: false);
                ProcessWdb("GlobalWdfRef", rabPath, track.GlobalWdfRef, optional: true, collision: false);
                ProcessWdb("LocalWdfRef", rabPath, track.LocalWdfRef, optional: true, collision: false);
                ProcessWdb("ProjectedShadowScene", rabPath, track.ProjectedShadowScene, optional: true, collision: false);
                ProcessArrayItem("PowerupFiles[2]", rabPath, track.PowerupFiles, 2, true,
                    value => ProcessWdb("PowerupFiles[2]", rabPath, value, true, false));
            }

            if (m_options.IncludeCollision)
            {
                ProcessCollisionArray(track.CollisionMeshes, rabPath, "CollisionMeshes");
                ProcessArrayItem("CheckpointFiles[1]", rabPath, track.CheckpointFiles, 1, true,
                    value => ProcessCollision("CheckpointFiles[1]", rabPath, value, true));
            }

            if (m_options.IncludeGameplayObjects)
            {
                ProcessSkb(rabPath, track.SkyBoxFile);
                ProcessPwb(rabPath, GetArrayValue(track.PowerupFiles, 0));
                ProcessSpb(rabPath, track.StartPosFile);
                ProcessCpb(rabPath, GetArrayValue(track.CheckpointFiles, 0));
                ProcessHzb(rabPath, track.HazardFile);
                ProcessEmbArray(rabPath, track.EmitterFiles);
            }

            if (m_options.IncludeRouteRecords)
                ProcessRouteRecords(rabPath);

            if (m_options.IncludeUnsupportedReferences)
                RecordNonSceneReferences(track, rabPath);
        }

        private void ProcessWdb(string role, string sourcePath, string reference, bool optional, bool collision)
        {
            ResolvedAsset resolved = ResolveAndLoad(role, sourcePath, reference, optional, true, "WDB");
            if (resolved?.Value is not WDB wdb) return;
            ProcessResolvedWdb(role, resolved.Path, wdb, collision);
        }

        private void ProcessFlyInCamera(RAB_Track track, string rabPath)
        {
            string resolvedPath = string.Empty;
            string detail = "No fly-in camera is named by the RAB.";
            bool projected = false;
            if (string.IsNullOrWhiteSpace(track.CameraRigBasename))
            {
                ObserveSkipped("CameraRigBasename", rabPath, track.CameraRigBasename, true, detail);
                return;
            }
            try
            {
                TrackAssetRecord mainScene = m_assets.LastOrDefault(asset => asset.Role == "TrackScene" && asset.Status == TrackAssetStatus.Resolved);
                if (mainScene == null) throw new InvalidDataException("The main WDB is unavailable for camera lookup.");
                resolvedPath = mainScene.ResolvedPath;
                WDB wdb = (WDB)m_nativeAssets[mainScene.ResolvedPath].Inspection.Document;
                WDB_Camera camera = wdb.Cameras.FirstOrDefault(entry => string.Equals(entry.Key, track.CameraRigBasename, StringComparison.OrdinalIgnoreCase)).Value;
                if (camera?.Model == null) throw new InvalidDataException("The named WDB camera has no animated rig.");
                int modelIndex = camera.Model.AnimatedModelId;
                if (modelIndex < 0 || modelIndex >= wdb.AnimatedModels.Count)
                    throw new InvalidDataException("The camera's animated model index is out of range.");
                WDB_AnimatedModel model = wdb.AnimatedModels.Values.ElementAt(modelIndex);
                if (model.ModelRef == null) throw new InvalidDataException("The camera model has no ADB/SDB references.");
                ResolvedAsset adb = ResolveAndLoad("Camera.ADB", mainScene.ResolvedPath,
                    GetArrayValue(wdb.ADBs, model.ModelRef.IndexADB), true, true, "ADB");
                ResolvedAsset sdb = ResolveAndLoad("Camera.SDB", mainScene.ResolvedPath,
                    GetArrayValue(wdb.SDBs, model.ModelRef.IndexSDB), true, true, "SDB");
                if (adb?.Value is not ADB animation || sdb?.Value is not SDB skeleton)
                    throw new InvalidDataException("The camera ADB or SDB could not be resolved.");
                List<TrackPath> paths = FlyInCameraPathAdapter.ToPaths(camera, model, animation, skeleton, track.CameraRigBasename);
                foreach (TrackPath path in paths)
                {
                    path.SourcePath = mainScene.ResolvedPath;
                    path.Metadata["AnimationSourcePath"] = adb.Path;
                    path.Metadata["SkeletonSourcePath"] = sdb.Path;
                    m_scene.Paths.Add(path);
                }
                projected = true;
                detail = "Read-only fly-in camera path segments projected from WDB, ADB part zero and SDB.";
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is NotSupportedException || ex is OverflowException)
            {
                detail = "Camera path unavailable: " + ex.Message;
            }
            Observe(new TrackAssetRecord
            {
                Role = "CameraRigBasename", SourcePath = rabPath, Reference = track.CameraRigBasename,
                Format = "WDB", Optional = true, ResolvedPath = resolvedPath, Projected = projected,
                Status = projected ? TrackAssetStatus.Resolved : TrackAssetStatus.Skipped, Detail = detail
            });
        }

        private void ProcessResolvedWdb(string role, string resolvedPath, WDB wdb, bool collision)
        {
            if (!m_projectedAssets.Add(resolvedPath + "|WDB|" + collision)) return;

            TrackScene projected = WDBAdapter.ToScene(wdb, Path.GetFileNameWithoutExtension(resolvedPath));
            StampScene(projected, resolvedPath, role);
            foreach (TrackMesh mesh in projected.Meshes) mesh.IsCollisionMesh |= collision;
            MergeScene(projected);

            ProcessWdbArray(resolvedPath, wdb.GDBs, "GDB", collision);
            ProcessWdbArray(resolvedPath, wdb.GDB2s, "GDB2", collision);
            ProcessWdbArray(resolvedPath, wdb.BVBs, "BVB", true);
            ProcessMaterialArray(resolvedPath, wdb.MDBs);
            ProcessMabArray(resolvedPath, wdb.MABs);
            ProcessAdbArray(resolvedPath, wdb.ADBs);
            ProcessResolvedOnlyArray(resolvedPath, wdb.TDBs, "TDB");
            ProcessResolvedOnlyArray(resolvedPath, wdb.SDBs, "SDB");
            ProcessResolvedOnlyArray(resolvedPath, wdb.BDBs, "BDB");
        }

        private void ProcessWdbArray(string wdbPath, string[] references, string rolePrefix, bool collision)
        {
            string format = rolePrefix == "BVB" ? "BVB" : "GDB";
            string[] values = references ?? Array.Empty<string>();
            for (int i = 0; i < values.Length; i++)
            {
                string role = rolePrefix + "[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                ResolvedAsset resolved = ResolveAndLoad(role, wdbPath, values[i], false, true, format);
                if (resolved == null || !m_projectedAssets.Add(resolved.Path + "|" + format + "|" + collision)) continue;

                TrackScene projected = format == "BVB"
                    ? BVBAdapter.ToScene((BVB)resolved.Value, Path.GetFileNameWithoutExtension(resolved.Path))
                    : GDBAdapter.ToScene((GDB)resolved.Value, Path.GetFileNameWithoutExtension(resolved.Path));
                StampScene(projected, resolved.Path, role);
                foreach (TrackMesh mesh in projected.Meshes) mesh.IsCollisionMesh |= collision;
                MergeScene(projected);
            }
        }

        private void ProcessMaterialArray(string wdbPath, string[] references)
        {
            string[] values = references ?? Array.Empty<string>();
            for (int i = 0; i < values.Length; i++)
            {
                ResolvedAsset resolved = ResolveAndLoad("MDB[" + i + "]", wdbPath, values[i], false, true, "MDB");
                if (resolved?.Value is not MDB mdb || !m_projectedAssets.Add(resolved.Path + "|MDB")) continue;
                foreach (TrackMaterial material in MDBAdapter.ToMaterials(mdb))
                {
                    material.SourcePath = resolved.Path;
                    m_scene.Materials.Add(material);
                }
            }
        }

        private void ProcessMabArray(string wdbPath, string[] references)
        {
            string[] values = references ?? Array.Empty<string>();
            for (int i = 0; i < values.Length; i++)
            {
                ResolvedAsset resolved = ResolveAndLoad("MAB[" + i + "]", wdbPath, values[i], false, true, "MAB");
                if (resolved?.Value is not MAB mab || !m_projectedAssets.Add(resolved.Path + "|MAB")) continue;
                string name = Path.GetFileNameWithoutExtension(resolved.Path);
                foreach (TrackMaterialAnimation animation in MABAdapter.ToMaterialAnimations(mab, name))
                {
                    animation.SourcePath = resolved.Path;
                    m_scene.MaterialAnimations.Add(animation);
                }
                AddAnimationPackage(name, resolved.Path, "MAB", MABAdapter.ToAnimationClips(mab, name));
            }
        }

        private void ProcessAdbArray(string wdbPath, string[] references)
        {
            string[] values = references ?? Array.Empty<string>();
            for (int i = 0; i < values.Length; i++)
            {
                ResolvedAsset resolved = ResolveAndLoad("ADB[" + i + "]", wdbPath, values[i], false, true, "ADB");
                if (resolved?.Value is not ADB adb || !m_projectedAssets.Add(resolved.Path + "|ADB")) continue;
                string name = Path.GetFileNameWithoutExtension(resolved.Path);
                AddAnimationPackage(name, resolved.Path, "ADB", ADBAdapter.ToAnimationClips(adb, name));
            }
        }

        private void AddAnimationPackage(string name, string path, string format, IList<TrackAnimationClip> clips)
        {
            TrackAnimationPackage package = new TrackAnimationPackage
            {
                Id = path,
                SourceId = path,
                Name = name,
                SourceName = Path.GetFileName(path),
                SourceFormat = format,
                SourcePath = path
            };
            foreach (TrackAnimationClip clip in clips)
            {
                clip.SourcePath = path;
                package.Clips.Add(clip);
            }
            m_animations.Add(package);
        }

        private void ProcessResolvedOnlyArray(string wdbPath, string[] references, string format)
        {
            string[] values = references ?? Array.Empty<string>();
            for (int i = 0; i < values.Length; i++)
                ResolveAndLoad(format + "[" + i + "]", wdbPath, values[i], false, false, format);
        }

        private void ProcessCollisionArray(string[] references, string rabPath, string prefix)
        {
            string[] values = references ?? Array.Empty<string>();
            if (values.Length == 0)
                ObserveSkipped(prefix, rabPath, string.Empty, true, "RAB contains no collision references.");
            for (int i = 0; i < values.Length; i++)
                ProcessCollision(prefix + "[" + i + "]", rabPath, values[i], i > 0);
        }

        private void ProcessCollision(string role, string sourcePath, string reference, bool optional)
        {
            ResolvedAsset resolved = ResolveAndLoad(role, sourcePath, reference, optional, true, "WDB", "BVB", "GDB");
            if (resolved == null) return;
            if (resolved.Value is WDB wdb)
                ProcessResolvedWdb(role, resolved.Path, wdb, true);
            else if (resolved.Value is BVB bvb && m_projectedAssets.Add(resolved.Path + "|BVB|collision"))
            {
                TrackScene projected = BVBAdapter.ToScene(bvb, Path.GetFileNameWithoutExtension(resolved.Path));
                StampScene(projected, resolved.Path, role);
                foreach (TrackMesh mesh in projected.Meshes) mesh.IsCollisionMesh = true;
                MergeScene(projected);
            }
            else if (resolved.Value is GDB gdb && m_projectedAssets.Add(resolved.Path + "|GDB|collision"))
            {
                TrackScene projected = GDBAdapter.ToScene(gdb, Path.GetFileNameWithoutExtension(resolved.Path));
                StampScene(projected, resolved.Path, role);
                foreach (TrackMesh mesh in projected.Meshes) mesh.IsCollisionMesh = true;
                MergeScene(projected);
            }
        }

        private void ProcessSkb(string sourcePath, string reference)
        {
            ResolvedAsset resolved = ResolveAndLoad("SkyBoxFile", sourcePath, reference, true, true, "SKB");
            if (resolved?.Value is not SKB skb || !m_projectedAssets.Add(resolved.Path + "|SKB")) return;
            TrackScene projected = SKBAdapter.ToScene(skb, Path.GetFileNameWithoutExtension(resolved.Path));
            StampScene(projected, resolved.Path, "SkyBoxFile");
            MergeScene(projected);
        }

        private void ProcessPwb(string sourcePath, string reference)
        {
            ResolvedAsset resolved = ResolveAndLoad("PowerupFiles[0]", sourcePath, reference, true, true, "PWB");
            if (resolved?.Value is not PWB pwb || !m_projectedAssets.Add(resolved.Path + "|PWB")) return;
            foreach (TrackObject item in PWBAdapter.ToPowerups(pwb, "Powerup"))
            {
                item.SourcePath = resolved.Path;
                m_scene.Powerups.Add(item);
            }
        }

        private void ProcessSpb(string sourcePath, string reference)
        {
            ResolvedAsset resolved = ResolveAndLoad("StartPosFile", sourcePath, reference, false, true, "SPB");
            if (resolved?.Value is not SPB spb || !m_projectedAssets.Add(resolved.Path + "|SPB")) return;
            foreach (TrackObject item in SPBAdapter.ToStartPositions(spb, "StartPosition"))
            {
                item.SourcePath = resolved.Path;
                m_scene.StartPositions.Add(item);
            }
        }

        private void ProcessCpb(string sourcePath, string reference)
        {
            ResolvedAsset resolved = ResolveAndLoad("CheckpointFiles[0]", sourcePath, reference, false, true, "CPB");
            if (resolved?.Value is not CPB cpb || !m_projectedAssets.Add(resolved.Path + "|CPB")) return;
            foreach (TrackObject item in CPBAdapter.ToCheckpoints(cpb, "Checkpoint"))
            {
                item.SourcePath = resolved.Path;
                m_scene.Checkpoints.Add(item);
            }
        }

        private void ProcessHzb(string sourcePath, string reference)
        {
            ResolvedAsset resolved = ResolveAndLoad("HazardFile", sourcePath, reference, true, true, "HZB");
            if (resolved?.Value is not HZB hzb || !m_projectedAssets.Add(resolved.Path + "|HZB")) return;
            foreach (TrackObject item in HZBAdapter.ToHazards(hzb, "Hazard"))
            {
                item.SourcePath = resolved.Path;
                m_scene.Hazards.Add(item);
            }
        }

        private void ProcessEmbArray(string sourcePath, string[] references)
        {
            string[] values = references ?? Array.Empty<string>();
            for (int i = 0; i < values.Length; i++)
            {
                ResolvedAsset resolved = ResolveAndLoad("EmitterFiles[" + i + "]", sourcePath, values[i], true, true, "EMB");
                if (resolved?.Value is not EMB emb || !m_projectedAssets.Add(resolved.Path + "|EMB")) continue;
                foreach (TrackObject item in EMBAdapter.ToEmitters(emb, Path.GetFileNameWithoutExtension(resolved.Path)))
                {
                    item.SourcePath = resolved.Path;
                    m_scene.Emitters.Add(item);
                }
            }
            if (values.Length == 0) ObserveSkipped("EmitterFiles", sourcePath, string.Empty, true, "RAB contains no emitter references.");
        }

        private void ProcessRouteRecords(string sourcePath)
        {
            string[] files = Directory.Exists(m_rabDirectory)
                ? Directory.GetFiles(m_rabDirectory, "*.RRB", SearchOption.TopDirectoryOnly)
                : Array.Empty<string>();
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            if (files.Length == 0)
            {
                ObserveSkipped("RouteRecords", sourcePath, "R[0-5]_[FMS]_*.RRB", true, "No route records are present in the track directory.");
                return;
            }

            for (int i = 0; i < files.Length; i++)
            {
                string path = Path.GetFullPath(files[i]);
                string role = "RouteRecord[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                ResolvedAsset resolved = LoadResolvedPath(role, sourcePath, path, false, true, "RRB", SearchDirectories(sourcePath));
                if (resolved?.Value is not RRB rrb || !m_projectedAssets.Add(path + "|RRB")) continue;
                TrackScene projected = RRBAdapter.ToScene(rrb, Path.GetFileNameWithoutExtension(path));
                StampScene(projected, path, role);
                foreach (TrackPath trackPath in projected.Paths) m_scene.NpcPaths.Add(trackPath);
                foreach (TrackMesh mesh in projected.Meshes) m_scene.Meshes.Add(mesh);
            }
        }

        private void RecordNonSceneReferences(RAB_Track track, string sourcePath)
        {
            SkipReference("EventScriptFile", sourcePath, track.EventScriptFile, true, "EVB runtime behavior remains in the application loader; no LR1Tools scene adapter exists.");
            SkipReference("EnvironmentTriggerFileRef", sourcePath, track.EnvironmentTriggerFileRef, true, "TRB trigger visualization remains an application-owned read-only view.");
            SkipReference("TimerFileRef", sourcePath, track.TimerFileRef, true, "TIB timers have no scene projection.");
            SkipReference("MainTriggerFileRef", sourcePath, track.MainTriggerFileRef, true, "TRB trigger visualization remains an application-owned read-only view.");
            SkipReference("FontFileRef", sourcePath, track.FontFileRef, true, "Font assets are outside the track scene layer.");
            SkipReference("HudImagesFile", sourcePath, track.HudImagesFile, true, "HUD assets are outside the track scene layer.");
            SkipReference("MusicListFile", sourcePath, track.MusicListFile, true, "Music assets are outside the track scene layer.");
            SkipReference("TrackObjectsFile", sourcePath, track.TrackObjectsFile, true, "Matched source retains token 0x31 as an unused string.");
            SkipReference("PathFile", sourcePath, track.PathFile, true, "Matched source retains token 0x32 as an unused string.");
            SkipReference("CommonSoundsFile", sourcePath, track.CommonSoundsFile, true, "Sound assets are outside the track scene layer.");
            SkipReference("VoiceBank", sourcePath, track.VoiceBank, true, "Voice assets are outside the track scene layer.");
            SkipReference("SoundListFile", sourcePath, track.SoundListFile, true, "Sound assets are outside the track scene layer.");
            SkipReference("TrackMaterial", sourcePath, track.TrackMaterial, true, "TMB physics surfaces are not render geometry.");
            SkipReference("TrackGameplayRef", sourcePath, track.TrackGameplayRef, true, "TGB gameplay targets have no LR1Tools scene adapter.");
            ProcessArrayItem("PowerupFiles[1]", sourcePath, track.PowerupFiles, 1, true,
                value => SkipReference("PowerupFiles[1]", sourcePath, value, true, "Powerup MAB is retained as a runtime reference; WDB-owned MABs are projected."));
        }

        private void SkipReference(string role, string sourcePath, string reference, bool optional, string detail)
        {
            ObserveSkipped(role, sourcePath, reference, optional, detail);
        }

        private void ObserveSkipped(string role, string sourcePath, string reference, bool optional, string detail)
        {
            Observe(new TrackAssetRecord
            {
                Role = role,
                SourcePath = sourcePath,
                Reference = reference ?? string.Empty,
                Status = TrackAssetStatus.Skipped,
                Optional = optional,
                Projected = false,
                Detail = detail,
                SearchDirectories = SearchDirectories(sourcePath)
            });
        }

        private ResolvedAsset ResolveAndLoad(string role, string sourcePath, string reference, bool optional, bool projected, params string[] formats)
        {
            IReadOnlyList<string> directories = SearchDirectories(sourcePath);
            if (string.IsNullOrWhiteSpace(reference))
            {
                Observe(new TrackAssetRecord
                {
                    Role = role,
                    SourcePath = sourcePath,
                    Reference = string.Empty,
                    Status = TrackAssetStatus.Skipped,
                    Optional = optional,
                    Projected = false,
                    Detail = "No reference is present.",
                    SearchDirectories = directories
                });
                return null;
            }

            (string Path, string Format) found = ResolvePath(reference, directories, formats);
            if (string.IsNullOrEmpty(found.Path))
            {
                Observe(new TrackAssetRecord
                {
                    Role = role,
                    SourcePath = sourcePath,
                    Reference = reference,
                    Format = string.Join("|", formats),
                    Status = TrackAssetStatus.Missing,
                    Optional = optional,
                    Projected = false,
                    Detail = "No candidate file resolved.",
                    SearchDirectories = directories
                });
                return null;
            }
            return LoadResolvedPath(role, sourcePath, found.Path, optional, projected, found.Format, directories, reference);
        }

        private ResolvedAsset LoadResolvedPath(string role, string sourcePath, string path, bool optional, bool projected, string format, IReadOnlyList<string> directories, string reference = null)
        {
            string fullPath = Path.GetFullPath(path);
            try
            {
                if (!m_nativeAssets.TryGetValue(fullPath, out TrackNativeAsset nativeAsset))
                {
                    nativeAsset = new TrackNativeAsset(format, ReadRegistered(format, fullPath));
                    m_nativeAssets[fullPath] = nativeAsset;
                }
                object value = nativeAsset.Inspection.Document;
                Observe(new TrackAssetRecord
                {
                    Role = role,
                    SourcePath = sourcePath,
                    Reference = reference ?? Path.GetFileName(fullPath),
                    Format = format,
                    ResolvedPath = fullPath,
                    Status = TrackAssetStatus.Resolved,
                    Optional = optional,
                    Projected = projected,
                    Detail = projected ? "Parsed by LibLR1 and projected through LR1Tools." : "Parsed by LibLR1; retained as a read-only dependency.",
                    SearchDirectories = directories
                });
                return new ResolvedAsset(fullPath, format, value);
            }
            catch (Exception ex)
            {
                Observe(new TrackAssetRecord
                {
                    Role = role,
                    SourcePath = sourcePath,
                    Reference = reference ?? Path.GetFileName(fullPath),
                    Format = format,
                    ResolvedPath = fullPath,
                    Status = TrackAssetStatus.Failed,
                    Optional = optional,
                    Projected = false,
                    Detail = ex.GetType().Name + ": " + ex.Message,
                    SearchDirectories = directories
                });
                return null;
            }
        }

        private static FormatInspectionResult<object> ReadRegistered(string format, string path)
        {
            FormatInspectionResult<object> inspection = FormatInspection.ReadRegistered(format, path);
            if (inspection.ParseSucceeded) return inspection;
            throw new InvalidDataException(
                "LibLR1 registered inspection could not parse " + format + ": " + path,
                inspection.ParseException);
        }

        private (string Path, string Format) ResolvePath(string reference, IReadOnlyList<string> directories, string[] formats)
        {
            if (Path.IsPathRooted(reference) && File.Exists(reference))
                return (Path.GetFullPath(reference), SelectFormat(reference, formats));

            foreach (string directory in directories)
            {
                if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) continue;
                string exact = Path.Combine(directory, reference);
                if (File.Exists(exact)) return (Path.GetFullPath(exact), SelectFormat(exact, formats));

                string stem = Path.GetFileNameWithoutExtension(reference);
                foreach (string format in formats)
                {
                    string candidate = Path.Combine(directory, stem + "." + format);
                    if (File.Exists(candidate)) return (Path.GetFullPath(candidate), format);
                }
            }
            return (string.Empty, string.Empty);
        }

        private static string SelectFormat(string path, string[] formats)
        {
            string extension = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
            if (formats.Contains(extension, StringComparer.OrdinalIgnoreCase)) return extension;
            if (extension.EndsWith("F", StringComparison.OrdinalIgnoreCase))
            {
                string binary = extension.Substring(0, extension.Length - 1) + "B";
                if (formats.Contains(binary, StringComparer.OrdinalIgnoreCase)) return binary;
            }
            return formats.FirstOrDefault() ?? extension;
        }

        private IReadOnlyList<string> SearchDirectories(string sourcePath)
        {
            List<string> output = new List<string>();
            AddDirectory(output, Path.GetDirectoryName(sourcePath));
            AddDirectory(output, m_rabDirectory);
            AddDirectory(output, m_commonDirectory);
            foreach (string directory in m_options.AdditionalSearchDirectories) AddDirectory(output, directory);
            return output;
        }

        private static void AddDirectory(List<string> values, string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) return;
            string fullPath = Path.GetFullPath(directory);
            if (!values.Contains(fullPath, StringComparer.OrdinalIgnoreCase)) values.Add(fullPath);
        }

        private static string FindCommonDirectory(string startDirectory)
        {
            DirectoryInfo current = new DirectoryInfo(startDirectory);
            while (current != null)
            {
                if (string.Equals(current.Name, "GAMEDATA", StringComparison.OrdinalIgnoreCase))
                {
                    string common = Path.Combine(current.FullName, "COMMON");
                    return Directory.Exists(common) ? common : string.Empty;
                }
                current = current.Parent;
            }
            return string.Empty;
        }

        private void StampScene(TrackScene scene, string sourcePath, string role)
        {
            scene.SourcePath = sourcePath;
            scene.Metadata["RABRole"] = role;
            foreach (TrackMesh item in scene.Meshes) item.SourcePath = sourcePath;
            foreach (TrackMaterial item in scene.Materials) item.SourcePath = sourcePath;
            foreach (TrackTexture item in scene.Textures) item.SourcePath = sourcePath;
            foreach (TrackObject item in scene.Objects) item.SourcePath = sourcePath;
            foreach (TrackObject item in scene.StartPositions) item.SourcePath = sourcePath;
            foreach (TrackObject item in scene.Checkpoints) item.SourcePath = sourcePath;
            foreach (TrackObject item in scene.Powerups) item.SourcePath = sourcePath;
            foreach (TrackObject item in scene.Hazards) item.SourcePath = sourcePath;
            foreach (TrackObject item in scene.Emitters) item.SourcePath = sourcePath;
            foreach (TrackPath item in scene.Paths) item.SourcePath = sourcePath;
            foreach (TrackPath item in scene.NpcPaths) item.SourcePath = sourcePath;
            foreach (TrackMaterialAnimation item in scene.MaterialAnimations) item.SourcePath = sourcePath;
            foreach (TrackGradient item in scene.Gradients) item.SourcePath = sourcePath;
        }

        private void MergeScene(TrackScene source)
        {
            m_scene.Meshes.AddRange(source.Meshes);
            m_scene.Materials.AddRange(source.Materials);
            m_scene.Textures.AddRange(source.Textures);
            m_scene.Objects.AddRange(source.Objects);
            m_scene.StartPositions.AddRange(source.StartPositions);
            m_scene.Checkpoints.AddRange(source.Checkpoints);
            m_scene.Powerups.AddRange(source.Powerups);
            m_scene.Hazards.AddRange(source.Hazards);
            m_scene.Emitters.AddRange(source.Emitters);
            m_scene.Paths.AddRange(source.Paths);
            m_scene.NpcPaths.AddRange(source.NpcPaths);
            m_scene.MaterialAnimations.AddRange(source.MaterialAnimations);
            m_scene.Gradients.AddRange(source.Gradients);
        }

        private void RecordTotals()
        {
            foreach (TrackAssetStatus status in Enum.GetValues<TrackAssetStatus>())
                m_scene.Metadata["Assets." + status] = m_assets.Count(asset => asset.Status == status).ToString(CultureInfo.InvariantCulture);
            m_scene.Metadata["MeshCount"] = m_scene.Meshes.Count.ToString(CultureInfo.InvariantCulture);
            m_scene.Metadata["ObjectCount"] = m_scene.Objects.Count.ToString(CultureInfo.InvariantCulture);
            m_scene.Metadata["CollisionMeshCount"] = m_scene.Meshes.Count(mesh => mesh.IsCollisionMesh).ToString(CultureInfo.InvariantCulture);
            m_scene.Metadata["AnimationPackageCount"] = m_animations.Count.ToString(CultureInfo.InvariantCulture);
        }

        private void Observe(TrackAssetRecord record)
        {
            m_assets.Add(record);
            m_options.AssetObserved?.Invoke(record);
        }

        private static string GetArrayValue(string[] values, int index)
        {
            return values != null && index >= 0 && index < values.Length ? values[index] : null;
        }

        private void ProcessArrayItem(string role, string sourcePath, string[] values, int index, bool optional, Action<string> process)
        {
            if (values == null || index < 0 || index >= values.Length)
            {
                ObserveSkipped(role, sourcePath, string.Empty, optional, "The indexed RAB reference is absent.");
                return;
            }
            process(values[index]);
        }

        private sealed class ResolvedAsset
        {
            public string Path { get; }
            public string Format { get; }
            public object Value { get; }

            public ResolvedAsset(string path, string format, object value)
            {
                Path = path;
                Format = format;
                Value = value;
            }
        }
    }
}
