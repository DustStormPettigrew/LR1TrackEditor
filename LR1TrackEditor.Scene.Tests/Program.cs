using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using LibLR1;
using LibLR1.Inspection;
using LibLR1.Utils;
using LR1Tools.Adapters;
using LR1Tools.Contracts;

namespace LR1TrackEditor.Scene.Tests
{
    internal static class Program
    {
        private static int s_passed;

        private static int Main(string[] args)
        {
            string rabPath = args.Length > 0
                ? Path.GetFullPath(args[0])
                : @"D:\Games\LEGO Racers\GAMEDATA\RACEC0R0\RACEC0R0.RAB";
            if (!File.Exists(rabPath))
            {
                Console.Error.WriteLine("Representative RAB not found: " + rabPath);
                return 2;
            }

            string tempRoot = Path.Combine(Path.GetTempPath(), "lr1-track-scene-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                TrackSceneDocument document = TrackSceneDocument.Open(rabPath);
                TestAssemblyBoundary();
                TestAssembly(document);
                TestGeometry(document);
                TestGameplayProjections(document);
                TestAnimations(document);
                TestFlyInCamera(document);
                TestRouteProjection(document);
                if (args.Length > 1)
                {
                    TestRouteCorpus(Path.GetFullPath(args[1]));
                    TestCameraCorpus(Path.GetFullPath(args[1]));
                }
                TestProvenance(document);
                TestRenderInput(document);
                TestDirtyUndo(document);
                TestCandidateSaves(document, tempRoot);
                TestMissingReferences(rabPath, tempRoot);
                Console.WriteLine("PASS " + s_passed + " headless Track Editor checks");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL after " + s_passed + " checks: " + ex);
                return 1;
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        private static void TestAssemblyBoundary()
        {
            string[] references = typeof(TrackSceneDocument).Assembly.GetReferencedAssemblies().Select(value => value.Name).ToArray();
            Assert(!references.Any(name => name.Contains("MonoGame", StringComparison.OrdinalIgnoreCase)), "headless assembly has no MonoGame dependency");
            Assert(!references.Any(name => name.Contains("Avalonia", StringComparison.OrdinalIgnoreCase)), "headless assembly has no Avalonia dependency");
        }

        private static void TestAssembly(TrackSceneDocument document)
        {
            Assert(document.Header?.Track != null, "RAB parsed through LibLR1");
            Assert(document.Assets.Any(asset => asset.Status == TrackAssetStatus.Resolved && asset.Format == "WDB"), "WDB references resolved");
            Assert(document.Assets.Any(asset => asset.Status == TrackAssetStatus.Skipped), "non-scene references classified as skipped");
            Assert(document.Assets.All(asset => asset.Status != TrackAssetStatus.Failed), "representative scene has no failed asset parses");
        }

        private static void TestGeometry(TrackSceneDocument document)
        {
            Assert(document.Assets.Any(asset => asset.Status == TrackAssetStatus.Resolved && asset.Format == "GDB"), "GDB geometry resolved");
            Assert(document.Assets.Any(asset => asset.Status == TrackAssetStatus.Resolved && asset.Format == "BVB"), "BVB geometry resolved");
            Assert(document.Scene.Meshes.Count > 0, "scene contains reusable meshes");
            Assert(document.Scene.Meshes.Any(mesh => mesh.IsCollisionMesh), "collision meshes classified");
            Assert(document.Scene.Meshes.Where(mesh => mesh.Vertices.Count > 0).All(mesh => !string.IsNullOrWhiteSpace(mesh.SourcePath)), "mesh provenance retained");
        }

        private static void TestGameplayProjections(TrackSceneDocument document)
        {
            Assert(document.Scene.StartPositions.Count > 0, "SPB start positions projected");
            Assert(document.Scene.Checkpoints.Count > 0, "CPB checkpoints projected");
            Assert(document.Scene.Powerups.Count > 0, "PWB powerups projected");
            Assert(document.Scene.Hazards.Count > 0, "HZB hazards projected");
            Assert(document.Scene.Emitters.Count > 0, "EMB emitters projected");
            Assert(document.Scene.NpcPaths.Count > 0, "RRB paths projected");
            Assert(document.Scene.Gradients.Count > 0, "SKB gradients projected through LibLR1");

            string spbPath = document.Assets.First(asset => asset.Format == "SPB" && asset.Status == TrackAssetStatus.Resolved).ResolvedPath;
            Assert(document.TryGetNativeAsset(spbPath, out SPB spb), "native SPB retained for safe editing");
            KeyValuePair<int, SPB_StartPosition> native = spb.StartPositions.First();
            TrackObject projected = document.Scene.StartPositions.First(item => item.SourceIndex == native.Key);
            Assert(Vector3.Distance(projected.Transform.Position, new Vector3(native.Value.Position.X, native.Value.Position.Y, native.Value.Position.Z)) < 0.0001f,
                "coordinate projection preserves SPB position");
        }

        private static void TestAnimations(TrackSceneDocument document)
        {
            Assert(document.AnimationPackages.Any(package => package.SourceFormat == "ADB"), "object animation references projected");
            Assert(document.Scene.MaterialAnimations.Count > 0, "material animation references projected");
            Assert(document.Scene.Objects.Any(item => !string.IsNullOrWhiteSpace(item.AnimationRef) || !string.IsNullOrWhiteSpace(item.AnimationSourceName)),
                "animated WDB objects retain animation references");
        }

        private static void TestRouteProjection(TrackSceneDocument document)
        {
            foreach (TrackPath path in document.Scene.NpcPaths)
            {
                Assert(document.TryGetNativeAsset(path.SourcePath, out RRB route), "route projection retains native source");
                Vector3[] positions = RRBAdapter.GetNodePositions(route);
                Assert(path.Nodes.Count == route.PathPoints.Length && positions.Length == path.Nodes.Count,
                    "RRB projection retains leading nodes before the loop index");
                Assert(path.Nodes.Select(node => node.Position).SequenceEqual(positions), "shared and desktop RRB coordinates agree");
                Vector3 first = new Vector3(route.StartPosition.X + route.PathPoints[0].DeltaX.AsFloat,
                    route.StartPosition.Y + route.PathPoints[0].DeltaY.AsFloat, route.StartPosition.Z + route.PathPoints[0].DeltaZ.AsFloat);
                Assert(Vector3.Distance(first, positions[0]) < 0.0001f, "RRB starts with native node zero, not the loop node");
            }
        }

        private static void TestRouteCorpus(string root)
        {
            string[] files = Directory.GetFiles(root, "*.RRB", SearchOption.AllDirectories);
            float maximumError = 0;
            foreach (string file in files)
            {
                RRB route = new RRB(file);
                Vector3[] positions = RRBAdapter.GetNodePositions(route);
                if (route.LoopPointIndex < 0 || route.LoopPointIndex >= positions.Length)
                    throw new Exception("Invalid loop index: " + file);
                float error = Vector3.Distance(positions[route.LoopPointIndex],
                    new Vector3(route.LoopPosition.X, route.LoopPosition.Y, route.LoopPosition.Z));
                maximumError = Math.Max(maximumError, error);
            }
            Assert(files.Length > 0 && maximumError < 0.002f,
                files.Length + " corpus RRB loop anchors agree with cumulative positions; max error=" + maximumError);
        }

        private static void TestCameraCorpus(string root)
        {
            int named = 0, absent = 0;
            foreach (string file in Directory.GetFiles(root, "*.RAB", SearchOption.AllDirectories))
            {
                TrackSceneDocument document = TrackSceneDocument.Open(file, new TrackDocumentOptions
                {
                    IncludeBackgroundScenes = false, IncludeCollision = false, IncludeGameplayObjects = false,
                    IncludeRouteRecords = false, IncludeUnsupportedReferences = false
                });
                bool hasCamera = !string.IsNullOrWhiteSpace(document.Header.Track.CameraRigBasename);
                TrackPath[] paths = document.Scene.Paths.Where(path => path.Metadata.TryGetValue("Kind", out string kind) && kind == "FlyInCamera").ToArray();
                if (hasCamera)
                {
                    if (paths.Length != 1 || paths[0].Nodes.Count == 0)
                        throw new Exception("Named fly-in camera not projected: " + file);
                    named++;
                }
                else
                {
                    if (paths.Length != 0) throw new Exception("Invented fly-in camera for: " + file);
                    absent++;
                }
            }
            Assert(named > 0, named + " named corpus fly-in cameras imported; " + absent + " unnamed tracks remain without a camera path");
        }

        private static void TestFlyInCamera(TrackSceneDocument document)
        {
            if (string.IsNullOrWhiteSpace(document.Header.Track.CameraRigBasename)) return;
            TrackPath path = document.Scene.Paths.Single(item => item.Metadata.TryGetValue("Kind", out string kind) && kind == "FlyInCamera");
            Assert(path.Name == document.Header.Track.CameraRigBasename && path.Nodes.Count > 1, "RAB-named fly-in camera imported as a path");
            Assert(path.Metadata["ReadOnly"] == "true" && !document.IsEditable(path.Metadata["AnimationSourcePath"])
                && !document.IsEditable(path.Metadata["SkeletonSourcePath"]), "camera rig dependencies remain read-only");
            Assert(document.Assets.Any(asset => asset.Role == "CameraRigBasename" && asset.Projected), "camera import has explicit asset status");

            // Replace data only in fresh in-memory native objects; never write corpus files.
            ADB animation = new ADB(path.Metadata["AnimationSourcePath"]);
            SDB skeleton = new SDB(path.Metadata["SkeletonSourcePath"]);
            ADB_Meta part = animation.Parts.Values.First();
            part.TrackIndex = 0;
            part.FrameCount = 3;
            part.Velocity = new LRVector3();
            animation.Tracks = new[] { new ADB_Pointer(), new ADB_Pointer { PositionKeyCount = 2 } };
            animation.TrackData.Vertices = new[] { new LRVector3(1, 0, 0), new LRVector3(3, 0, 0) };
            animation.TrackData.Keys = new[] { 0, 2 };
            Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
            skeleton.Nodes = new Dictionary<string, SDB_Bone>
            {
                ["root"] = new SDB_Bone(new LRVector3(10, 0, 0), new LRQuaternion(turn.X, turn.Y, turn.Z, turn.W), false, ""),
                ["camera"] = new SDB_Bone(new LRVector3(999, 0, 0), new LRQuaternion(0, 0, 0, 1), true, "root")
            };
            var camera = new WDB_Camera { Model = new WDB_Ref_CameraModel { AnimatedModelId = 0, BoneId = 1 } };
            var model = new WDB_AnimatedModel { Position = new LRVector3(100, 0, 0),
                RotationFwd = new LRVector3(1, 0, 0), RotationUp = new LRVector3(0, 0, 1) };
            TrackPath preview = FlyInCameraPathAdapter.ToPath(camera, model, animation, skeleton, "fixture");
            Assert(preview.Nodes.Count == 9 && !preview.Closed, "camera preview samples non-looping part through frame count minus one");
            Assert(Vector3.Distance(preview.Nodes[0].Position, new Vector3(110, 1, 0)) < 0.0001f,
                "camera animation replaces child position and composes parent and entity transforms once");
            Assert(Vector3.Distance(preview.Nodes[4].Position, new Vector3(110, 2, 0)) < 0.0001f
                && Vector3.Distance(preview.Nodes[^1].Position, new Vector3(110, 3, 0)) < 0.0001f,
                "camera interpolation and endpoint follow the selected bone");
            animation.Tracks[1].PositionFrameIndex = 99;
            bool rejected = false;
            try { FlyInCameraPathAdapter.ToPath(camera, model, animation, skeleton, "invalid"); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "invalid camera channel indices are rejected without guessed positions");
        }

        private static void TestProvenance(TrackSceneDocument document)
        {
            IEnumerable<TrackObject> objects = document.Scene.Objects
                .Concat(document.Scene.StartPositions)
                .Concat(document.Scene.Checkpoints)
                .Concat(document.Scene.Powerups)
                .Concat(document.Scene.Hazards)
                .Concat(document.Scene.Emitters);
            Assert(objects.All(item => !string.IsNullOrWhiteSpace(item.SourceFormat)), "object source formats retained");
            Assert(objects.All(item => !string.IsNullOrWhiteSpace(item.SourcePath)), "object source paths retained");
        }

        private static void TestRenderInput(TrackSceneDocument document)
        {
            TrackRenderData renderData = document.RenderData;
            Assert(renderData.Meshes.Count == document.Scene.Meshes.Count, "render adapter receives every scene mesh");
            Assert(renderData.Objects.Count > 0, "render adapter exposes typed object inputs without GUI startup");
            Assert(renderData.Meshes.Any(mesh => mesh.IsCollision), "render adapter retains collision classification");
        }

        private static void TestDirtyUndo(TrackSceneDocument document)
        {
            TrackObject item = document.Scene.Powerups.First();
            Vector3 before = item.Transform.Position;
            Vector3 after = before + new Vector3(1f, 2f, 3f);
            document.Edits.Execute(new MoveTrackObjectCommand(item, after));
            Assert(document.IsDirty && item.Transform.Position == after, "explicit edit command centralizes dirty state");
            Assert(document.Edits.Undo() && item.Transform.Position == before, "edit command is undoable");
            document.Edits.MarkSaved();
            Assert(!document.IsDirty, "saved edit position clears dirty state");
        }

        private static void TestCandidateSaves(TrackSceneDocument document, string tempRoot)
        {
            string rabCandidate = Path.Combine(tempRoot, "candidate.RAB");
            TrackSaveResult rabResult = document.SaveCandidate(document.SourcePath, rabCandidate);
            Assert(rabResult.ReloadValidated && rabResult.SourceUnchanged && File.Exists(rabCandidate), "RAB candidate save reloads without source mutation");
            Assert(FormatInspection.ReadRegistered("RAB", rabCandidate).CanWrite, "RAB candidate passes the registered LibLR1 write-safety gate");

            TrackAssetRecord skbAsset = document.Assets.First(asset => asset.Format == "SKB" && asset.Status == TrackAssetStatus.Resolved);
            string skbCandidate = Path.Combine(tempRoot, "candidate.SKB");
            TrackSaveResult skbResult = document.SaveCandidate(skbAsset.ResolvedPath, skbCandidate);
            Assert(skbResult.ReloadValidated && skbResult.SourceUnchanged && File.Exists(skbCandidate), "SKB saves only through LibLR1 and reloads");
            Assert(FormatInspection.ReadRegistered("SKB", skbCandidate).CanWrite, "SKB candidate passes the registered LibLR1 write-safety gate");
        }

        private static void TestMissingReferences(string rabPath, string tempRoot)
        {
            string isolated = Path.Combine(tempRoot, "isolated");
            Directory.CreateDirectory(isolated);
            string copiedRab = Path.Combine(isolated, Path.GetFileName(rabPath));
            File.Copy(rabPath, copiedRab);
            TrackSceneDocument document = TrackSceneDocument.Open(copiedRab);
            Assert(document.Assets.Any(asset => asset.Status == TrackAssetStatus.Missing), "missing referenced assets are classified without aborting RAB load");
            Assert(document.Scene != null, "partial scene remains actionable when optional assets are absent");
        }

        private static void Assert(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            s_passed++;
            Console.WriteLine("ok " + s_passed + " - " + description);
        }
    }
}
