using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using LibLR1;
using LibLR1.Inspection;
using LibLR1.Utils;
using LR1Tools.Scene.Adapters;
using LR1Tools.Scene.Contracts;
using LR1Tools.Scene.Assembly;

namespace LR1TrackEditor.Scene.Tests
{
    internal static class Program
    {
        private static int s_passed;

        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--billboards-only")
            {
                try
                {
                    BillboardChecks.Run(args.Length > 1 ? args[1] : @"D:\Games\LEGO Racers\GAMEDATA", Assert);
                    Console.WriteLine("PASS " + s_passed + " billboard checks (no GUI startup; no source writes)");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("FAIL after " + s_passed + " checks: " + ex);
                    return 1;
                }
            }
            if (args.Length > 0 && string.Equals(args[0], "--history-only", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    TestAssetDirtyUndo();
                    Console.WriteLine("PASS " + s_passed + " edit-history checks");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("FAIL after " + s_passed + " checks: " + ex);
                    return 1;
                }
            }
            if (args.Length > 0 && string.Equals(args[0], "--assets-only", StringComparison.OrdinalIgnoreCase))
            {
                string assetRab = args.Length > 1 ? Path.GetFullPath(args[1]) : @"D:\Games\LEGO Racers\GAMEDATA\RACEC0R0\RACEC0R0.RAB";
                string assetTemp = Path.Combine(Path.GetTempPath(), "lr1-track-assets-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(assetTemp);
                try
                {
                    TestAssetAudit(TrackSceneDocument.Open(assetRab), assetTemp);
                    Console.WriteLine("PASS " + s_passed + " asset and issue checks");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("FAIL after " + s_passed + " checks: " + ex);
                    return 1;
                }
                finally
                {
                    Directory.Delete(assetTemp, true);
                }
            }
            if (args.Length > 0 && string.Equals(args[0], "--comparison-only", StringComparison.OrdinalIgnoreCase))
            {
                string comparisonRab = args.Length > 1 ? Path.GetFullPath(args[1]) : @"D:\Games\LEGO Racers\GAMEDATA\RACEC0R0\RACEC0R0.RAB";
                string comparisonTemp = Path.Combine(Path.GetTempPath(), "lr1-track-comparison-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(comparisonTemp);
                try
                {
                    TestStagedBuildComparison(comparisonRab, comparisonTemp);
                    Console.WriteLine("PASS " + s_passed + " staged-build comparison checks");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("FAIL after " + s_passed + " checks: " + ex);
                    return 1;
                }
                finally
                {
                    Directory.Delete(comparisonTemp, true);
                }
            }
            if (args.Length > 0 && string.Equals(args[0], "--race-only", StringComparison.OrdinalIgnoreCase))
            {
                string raceRab = args.Length > 1 ? Path.GetFullPath(args[1]) : @"D:\Games\LEGO Racers\GAMEDATA\RACEC0R0\RACEC0R0.RAB";
                try
                {
                    TestRaceInspection(raceRab);
                    Console.WriteLine("PASS " + s_passed + " race-inspection checks");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("FAIL after " + s_passed + " checks: " + ex);
                    return 1;
                }
            }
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
                TestAssetAudit(document, tempRoot);
                TestGeometry(document);
                CollisionDisplayChecks.Run(rabPath, args.Length > 1 ? Path.GetFullPath(args[1]) : null, Assert);
                TestGameplayInteractionProjection(document);
                TestGameplayInteractionCandidateSaves(document, tempRoot);
                TestGameplayProjections(document);
                TestGameplayInteractionEditing();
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

        private static void TestAssetAudit(TrackSceneDocument document, string tempRoot)
        {
            TrackAssetAuditResult retail = TrackAssetAudit.Analyze(document.Assets, document.Scene);
            Assert(!retail.HasBlockingIssues,
                "representative retail track has no false blocking native asset issue");
            Assert(retail.Issues.Any(issue => issue.Source == TrackIssueSource.NativeOutput && issue.Code == "NATIVE.ASSET.SKIPPED"),
                "intentionally skipped references remain distinct native-output findings");

            var missingRequired = new TrackAssetRecord
            {
                Role = "RequiredFixture", SourcePath = document.SourcePath, Reference = "missing-required.CPB",
                Format = "CPB", Status = TrackAssetStatus.Missing, Optional = false, Detail = "No candidate file resolved."
            };
            var missingOptional = new TrackAssetRecord
            {
                Role = "OptionalFixture", SourcePath = document.SourcePath, Reference = "missing-optional.SKB",
                Format = "SKB", Status = TrackAssetStatus.Missing, Optional = true, Detail = "No candidate file resolved."
            };
            var skipped = new TrackAssetRecord
            {
                Role = "SkippedFixture", SourcePath = document.SourcePath, Reference = "unused.TXT",
                Status = TrackAssetStatus.Skipped, Optional = true, Detail = "Outside the native scene layer."
            };
            TrackAssetAuditResult classified = TrackAssetAudit.Analyze(new[] { missingRequired, missingOptional, skipped }, new TrackScene());
            Assert(classified.Issues.Any(issue => issue.Code == "NATIVE.ASSET.MISSING_REQUIRED" && issue.Severity == TrackIssueSeverity.Error),
                "missing required reference has a stable blocking code");
            Assert(classified.Issues.Any(issue => issue.Code == "NATIVE.ASSET.MISSING_OPTIONAL" && issue.Severity == TrackIssueSeverity.Information),
                "absent optional reference remains non-blocking and distinct");
            Assert(classified.Issues.Any(issue => issue.Code == "NATIVE.ASSET.SKIPPED"),
                "intentionally skipped reference remains distinct from missing files");

            string malformedPath = Path.Combine(tempRoot, "malformed.CPB");
            File.WriteAllBytes(malformedPath, new byte[] { 0xff, 0x00, 0x13 });
            var malformed = new TrackAssetRecord
            {
                Role = "MalformedFixture", SourcePath = document.SourcePath, Reference = "malformed.CPB",
                Format = "CPB", ResolvedPath = malformedPath, Status = TrackAssetStatus.Resolved, Optional = false
            };
            TrackAssetAuditResult malformedAudit = TrackAssetAudit.Analyze(new[] { malformed }, new TrackScene());
            Assert(malformedAudit.Issues.Any(issue => issue.Code == "NATIVE.OUTPUT.PARSE_FAILED"),
                "malformed resolved file reports a native parse-safety issue");

            TrackAssetRecord cpbAsset = document.Assets.First(asset => asset.Status == TrackAssetStatus.Resolved && asset.Format == "CPB");
            string cpbPath = Path.Combine(tempRoot, "bad-links.CPB");
            var cpb = new CPB(cpbAsset.ResolvedPath);
            cpb.Checkpoints[0].NextLinks.NextPrimary = cpb.Checkpoints.Length + 20;
            cpb.Save(cpbPath);
            var badLinks = new TrackAssetRecord
            {
                Role = cpbAsset.Role, SourcePath = document.SourcePath, Reference = Path.GetFileName(cpbPath),
                Format = "CPB", ResolvedPath = cpbPath, Status = TrackAssetStatus.Resolved, Optional = false, Projected = true
            };
            TrackAssetAuditResult linkAudit = TrackAssetAudit.Analyze(new[] { badLinks }, new TrackScene());
            TrackAssetIssue linkIssue = linkAudit.Issues.Single(issue => issue.Code == "NATIVE.CPB.LINK_OUT_OF_RANGE");
            Assert(linkIssue.TargetCheckpointIndex == 0 && linkIssue.HasViewportTarget,
                "invalid checkpoint relationship has a stable code and selectable checkpoint target");
        }

        private static void TestStagedBuildComparison(string rabPath, string tempRoot)
        {
            string sourceHash = HashFile(rabPath);
            string sourceDirectory = Path.GetDirectoryName(rabPath);
            string stagingDirectory = Path.Combine(tempRoot, "staged");
            Directory.CreateDirectory(stagingDirectory);
            foreach (string file in Directory.GetFiles(sourceDirectory))
                File.Copy(file, Path.Combine(stagingDirectory, Path.GetFileName(file)));

            TrackSceneDocument sourceDocument = TrackSceneDocument.Open(rabPath);
            TrackAssetRecord cpbAsset = sourceDocument.Assets.First(asset => asset.Status == TrackAssetStatus.Resolved && asset.Format == "CPB");
            string stagedCpbPath = Path.Combine(stagingDirectory, Path.GetFileName(cpbAsset.ResolvedPath));
            if (!File.Exists(stagedCpbPath)) File.Copy(cpbAsset.ResolvedPath, stagedCpbPath);
            var stagedCpb = new CPB(stagedCpbPath);
            stagedCpb.Checkpoints[0].Location.X += 25f;
            stagedCpb.Save(stagedCpbPath);

            string manifestPath = Path.Combine(stagingDirectory, "lr1tools-build-manifest.json");
            WriteStagedManifest(manifestPath, stagingDirectory, Path.GetFileNameWithoutExtension(rabPath), "lr1tools.staged-build.v1", true);
            Dictionary<string, string> sourceHashes = Directory.GetFiles(sourceDirectory).ToDictionary(path => path, HashFile);
            Dictionary<string, string> stagingHashes = Directory.GetFiles(stagingDirectory).ToDictionary(path => path, HashFile);
            StagedBuildComparisonResult comparison = StagedBuildComparison.Open(manifestPath, rabPath);
            Assert(File.Exists(comparison.StagedRabPath) && comparison.SourceRabPath == Path.GetFullPath(rabPath),
                "validated staged manifest resolves explicit source and staged RAB files");
            Assert(comparison.Files.Any(file => file.Kind == StagedFileChangeKind.Changed &&
                    string.Equals(Path.GetFileName(file.RelativePath), Path.GetFileName(stagedCpbPath), StringComparison.OrdinalIgnoreCase)),
                "file comparison derives the changed CPB from source and staged hashes");
            Assert(comparison.Files.Any(file => file.Kind == StagedFileChangeKind.Unchanged &&
                    string.Equals(Path.GetExtension(file.RelativePath), ".RAB", StringComparison.OrdinalIgnoreCase)),
                "unchanged native files remain explicitly classified as unchanged");
            Assert(comparison.SemanticChanges.Any(change => change.Category == "Checkpoint" &&
                    change.Kind == StagedSemanticChangeKind.Changed && change.HasOverlay),
                "moved checkpoint produces a reliable semantic change with source and staged overlay positions");
            Assert(comparison.ManifestChangeRecordCount == 1 && comparison.Files.Count(file => file.Kind == StagedFileChangeKind.Changed) > 0,
                "manifest history is retained as metadata while the comparison computes its own baseline");

            StagedBuildComparisonResult directoryComparison = StagedBuildComparison.Open(manifestPath, sourceDirectory);
            Assert(directoryComparison.SourceRabPath == Path.GetFullPath(rabPath),
                "an explicitly selected source directory resolves the matching RAB");

            var uncertainSource = new TrackScene();
            uncertainSource.Objects.Add(new TrackObject { Id = "duplicate" });
            uncertainSource.Objects.Add(new TrackObject { Id = "duplicate" });
            var uncertainStage = new TrackScene();
            uncertainStage.Objects.Add(new TrackObject { Id = "duplicate" });
            Assert(StagedBuildComparison.CompareScenes(uncertainSource, uncertainStage)
                    .Any(change => change.Kind == StagedSemanticChangeKind.IdentityUncertain && !change.HasOverlay),
                "duplicate identities are reported as uncertain instead of precise semantic edits");

            TrackScene semanticSource = BuildSemanticFixture(Vector3.Zero);
            TrackScene semanticStage = BuildSemanticFixture(new Vector3(10, 0, 0));
            IReadOnlyList<StagedSemanticComparison> semanticChanges = StagedBuildComparison.CompareScenes(semanticSource, semanticStage);
            Assert(new[] { "Object", "Start", "Route", "Collision" }.All(category =>
                    semanticChanges.Any(change => change.Category == category && change.Kind == StagedSemanticChangeKind.Changed)),
                "stable objects, starts, routes, and collision receive semantic comparisons");

            var uncertainCollisionSource = new TrackScene();
            uncertainCollisionSource.Meshes.Add(BuildCollisionMesh("duplicate", Vector3.Zero));
            uncertainCollisionSource.Meshes.Add(BuildCollisionMesh("duplicate", Vector3.One));
            var uncertainCollisionStage = new TrackScene();
            uncertainCollisionStage.Meshes.Add(BuildCollisionMesh("duplicate", Vector3.Zero));
            Assert(StagedBuildComparison.CompareScenes(uncertainCollisionSource, uncertainCollisionStage)
                    .Any(change => change.Category == "Collision" && !change.IdentityReliable &&
                        change.Summary.Contains("vertices", StringComparison.OrdinalIgnoreCase)),
                "unmatched collision identity falls back to a clearly labelled geometry summary");

            string invalidManifest = Path.Combine(stagingDirectory, "invalid-schema.json");
            WriteStagedManifest(invalidManifest, stagingDirectory, "fixture", "unsupported.schema", false);
            AssertThrowsInvalidData(() => StagedBuildComparison.Open(invalidManifest, rabPath),
                "unsupported staged-build schemas are rejected before loading");

            string badHashManifest = Path.Combine(stagingDirectory, "bad-hash.json");
            WriteStagedManifest(badHashManifest, stagingDirectory, "fixture", "lr1tools.staged-build.v1", false, true);
            AssertThrowsInvalidData(() => StagedBuildComparison.Open(badHashManifest, rabPath),
                "staged file hash mismatches are rejected before comparison");
            string traversalManifest = Path.Combine(stagingDirectory, "traversal.json");
            File.WriteAllText(traversalManifest,
                "{\"schema\":\"lr1tools.staged-build.v1\",\"files\":{\"../escape.RAB\":{\"size\":0,\"sha256\":\"" +
                new string('0', 64) + "\"}}}");
            AssertThrowsInvalidData(() => StagedBuildComparison.Open(traversalManifest, rabPath),
                "manifest path traversal is rejected before touching files");
            Assert(HashFile(rabPath) == sourceHash && sourceHashes.All(pair => HashFile(pair.Key) == pair.Value),
                "staged comparison leaves every source file unchanged");
            Assert(stagingHashes.All(pair => HashFile(pair.Key) == pair.Value),
                "staged comparison leaves every inventoried staging file unchanged");
        }

        private static void WriteStagedManifest(string manifestPath, string stagingDirectory, string package,
            string schema, bool includeHistoricalChange, bool corruptFirstHash = false)
        {
            var files = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            bool first = true;
            foreach (string path in Directory.GetFiles(stagingDirectory)
                .Where(path => !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
            {
                string hash = HashFile(path);
                if (corruptFirstHash && first) hash = new string('0', 64);
                first = false;
                files[Path.GetFileName(path)] = new { size = new FileInfo(path).Length, sha256 = hash };
            }
            var manifest = new
            {
                schema,
                package,
                trackDoctor = Array.Empty<object>(),
                changes = includeHistoricalChange ? new object[] { new { path = "historical-only.CPB", state = "changed" } } : Array.Empty<object>(),
                files
            };
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        }

        private static TrackScene BuildSemanticFixture(Vector3 offset)
        {
            var scene = new TrackScene();
            scene.Objects.Add(new TrackObject
            {
                Id = "object", SourceFormat = "WDB", SourceId = "object", MeshName = "mesh",
                Transform = new TrackTransform { Position = offset, Rotation = Quaternion.Identity, Scale = Vector3.One }
            });
            scene.StartPositions.Add(new TrackObject
            {
                Id = "start", SourceFormat = "SPB", SourceIndex = 0,
                Transform = new TrackTransform { Position = offset, Rotation = Quaternion.Identity, Scale = Vector3.One }
            });
            var route = new TrackPath { Id = "route", SourceFormat = "RRB", SourceId = "route" };
            route.Nodes.Add(new TrackPathNode { Position = offset });
            scene.NpcPaths.Add(route);
            scene.Meshes.Add(BuildCollisionMesh("collision", offset));
            return scene;
        }

        private static TrackMesh BuildCollisionMesh(string id, Vector3 offset)
        {
            var mesh = new TrackMesh { Id = id, SourceFormat = "BVB", SourceId = id, IsCollisionMesh = true };
            mesh.Vertices.Add(new TrackVertex { Position = offset });
            mesh.Vertices.Add(new TrackVertex { Position = offset + Vector3.UnitX });
            mesh.Vertices.Add(new TrackVertex { Position = offset + Vector3.UnitY });
            mesh.Indices.AddRange(new[] { 0, 1, 2 });
            return mesh;
        }

        private static void TestRaceInspection(string rabPath)
        {
            string beforeHash = HashFile(rabPath);
            RaceInspectionResult retail = RaceInspection.Analyze(TrackSceneDocument.Open(rabPath));
            Assert(retail.Checkpoints.Count > 0 && retail.PrimaryCheckpointSequence.Count > 1 &&
                    retail.PrimaryCheckpointSequence[0] == 0,
                "representative retail track exposes its expected primary checkpoint sequence");
            Assert(retail.Starts.Count > 0 && retail.DrivingCollisionTriangleCount > 0,
                "representative retail track combines SPB grid and primary driving collision");
            Assert(retail.Paths.Any(path => path.Kind == RaceInspectionPathKind.RrbRoute) &&
                    retail.Paths.Any(path => path.Kind == RaceInspectionPathKind.GhbTimeTrialGhost),
                "RRB routes and GHB time-trial samples remain separate inspection paths");
            RaceInspectionPath ghost = retail.Paths.First(path => path.Kind == RaceInspectionPathKind.GhbTimeTrialGhost);
            Assert(ghost.Points.Count > 2 && ghost.Points[1].TimeMs == 250 && ghost.TimingBasis.Contains("250"),
                "GHB playback uses the matched 250 ms sample interval");
            RaceInspectionPath route = retail.Paths.First(path => path.Kind == RaceInspectionPathKind.RrbRoute);
            Assert(route.Points.Count > 2 && route.DurationMs > 0 && route.Sample(route.DurationMs / 2) != null,
                "RRB playback uses native segment durations and supports timeline sampling");
            Assert(retail.Paths.Sum(path => path.CheckpointCrossings.Count) > 0,
                "native route streams produce checkpoint-plane crossing markers");
            Assert(!retail.Issues.Any(issue => issue.Severity == TrackIssueSeverity.Error),
                "representative retail checkpoint graph has no blocking race-inspection issue");
            Assert(HashFile(rabPath) == beforeHash, "race inspection leaves the representative source RAB unchanged");

            CPB brokenCpb = BuildBrokenCpb();
            SPB overlappingStarts = BuildOverlappingStarts();
            TrackScene collisionScene = BuildRaceCollisionFixture();
            RaceInspectionPath brokenRoute = new RaceInspectionPath
            {
                Id = "broken-route",
                Name = "Broken route fixture",
                Kind = RaceInspectionPathKind.RrbRoute,
                Points = new[]
                {
                    new RaceInspectionPathPoint { Index = 0, TimeMs = 0, Position = new Vector3(0, 0, 4), Forward = Vector3.UnitX, Up = Vector3.UnitZ },
                    new RaceInspectionPathPoint { Index = 1, TimeMs = 32, Position = new Vector3(10, 0, 4), Forward = -Vector3.UnitX, Up = Vector3.UnitZ },
                    new RaceInspectionPathPoint { Index = 2, TimeMs = 64, Position = new Vector3(1000, 1000, 100), Forward = -Vector3.UnitX, Up = Vector3.UnitZ }
                }
            };
            RaceInspectionResult broken = RaceInspection.Analyze(brokenCpb, overlappingStarts, new[] { brokenRoute }, collisionScene);
            Assert(broken.Issues.Any(issue => issue.Code == "RACE.CPB.PRIMARY_REVERSED_LINK" && issue.HasViewportTarget),
                "reversed checkpoint links produce a stable selectable issue");
            Assert(broken.Issues.Any(issue => issue.Code == "RACE.CPB.PRIMARY_SEQUENCE_INCOMPLETE" && issue.HasViewportTarget),
                "an incomplete primary checkpoint sequence produces a selectable issue");
            Assert(broken.Issues.Any(issue => issue.Code == "RACE.RRB.ORIENTATION_JUMP_HEURISTIC" && issue.IsHeuristic),
                "abrupt route orientation changes are explicitly labelled heuristic warnings");
            Assert(broken.Issues.Any(issue => issue.Code == "RACE.RRB.OFF_SURFACE_HEURISTIC" && issue.HasViewportTarget),
                "off-surface route points produce a selectable heuristic warning");
            Assert(broken.Issues.Any(issue => issue.Code == "RACE.SPB.GRID_OVERLAP_HEURISTIC" && issue.HasViewportTarget),
                "obvious start-grid envelope overlap produces a selectable heuristic warning");
            Assert(broken.Paths.Single().CheckpointCrossings.Any(crossing => crossing.CheckpointIndex == 0),
                "broken fixture still exposes exact checkpoint-plane crossing markers");

            CPB missingLink = BuildBrokenCpb();
            missingLink.Checkpoints[0].NextLinks.NextPrimary = 255;
            RaceInspectionResult missing = RaceInspection.Analyze(missingLink, null, Array.Empty<RaceInspectionPath>(), new TrackScene());
            Assert(missing.Issues.Any(issue => issue.Code == "RACE.CPB.PRIMARY_MISSING" && issue.HasViewportTarget),
                "missing primary checkpoint links produce a stable selectable issue");
        }

        private static CPB BuildBrokenCpb()
        {
            CPB cpb = new CPB(new LibLR1.IO.LRBinaryReader(new MemoryStream(new byte[]
            {
                0x27, (byte)Token.LeftBracket, (byte)Token.Int32, 0, 0, 0, 0,
                (byte)Token.RightBracket, (byte)Token.LeftCurly, (byte)Token.RightCurly
            })));
            cpb.Checkpoints = new[]
            {
                Checkpoint(0, new Vector3(5, 0, 0), new Vector3(-1, 0, 0), 5f, 1),
                Checkpoint(1, new Vector3(15, 0, 0), new Vector3(-1, 0, 0), 15f, 0),
                Checkpoint(2, new Vector3(25, 0, 0), new Vector3(-1, 0, 0), 25f, 0)
            };
            return cpb;
        }

        private static CPB_Checkpoint Checkpoint(int index, Vector3 position, Vector3 normal, float offset, int next) =>
            new CPB_Checkpoint
            {
                Location = new LRVector3(position.X, position.Y, position.Z),
                Direction = new CPB_Checkpoint_Direction
                {
                    Normal = new LRVector3(normal.X, normal.Y, normal.Z),
                    PlaneOffset = offset
                },
                NextLinks = new CPB_Checkpoint_NextLinks
                {
                    NextPrimary = next,
                    NextAlternate1 = 255,
                    NextAlternate2 = 255,
                    UnusedNextLink = 255
                }
            };

        private static SPB BuildOverlappingStarts()
        {
            SPB spb = new SPB(new LibLR1.IO.LRBinaryReader(new MemoryStream(new byte[]
            {
                0x27, (byte)Token.LeftBracket, (byte)Token.Int32, 0, 0, 0, 0,
                (byte)Token.RightBracket, (byte)Token.LeftCurly, (byte)Token.RightCurly
            })));
            spb.StartPositions = new Dictionary<int, SPB_StartPosition>
            {
                [0] = Start(new Vector3(0, 0, 4)),
                [1] = Start(new Vector3(5, 0, 4))
            };
            return spb;
        }

        private static SPB_StartPosition Start(Vector3 position) => new SPB_StartPosition
        {
            Position = new LRVector3(position.X, position.Y, position.Z),
            Orientation = new[] { 1f, 0f, 0f, 0f, 0f, 1f }
        };

        private static TrackScene BuildRaceCollisionFixture()
        {
            var scene = new TrackScene();
            var mesh = new TrackMesh { Id = "driving", Name = "driving", IsCollisionMesh = true };
            mesh.Metadata["CeilingInferenceSource"] = "PrimaryTrackCollision";
            mesh.Vertices.Add(new TrackVertex { Position = new Vector3(-100, -100, 0) });
            mesh.Vertices.Add(new TrackVertex { Position = new Vector3(100, -100, 0) });
            mesh.Vertices.Add(new TrackVertex { Position = new Vector3(100, 100, 0) });
            mesh.Vertices.Add(new TrackVertex { Position = new Vector3(-100, 100, 0) });
            mesh.Indices.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
            scene.Meshes.Add(mesh);
            return scene;
        }

        private static string HashFile(string path)
        {
            using FileStream stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        private static void AssertThrowsInvalidData(Action action, string description)
        {
            try
            {
                action();
            }
            catch (InvalidDataException)
            {
                Assert(true, description);
                return;
            }
            throw new InvalidOperationException(description);
        }

        private static void TestGeometry(TrackSceneDocument document)
        {
            Assert(document.Assets.Any(asset => asset.Status == TrackAssetStatus.Resolved && asset.Format == "GDB"), "GDB geometry resolved");
            Assert(document.Assets.Any(asset => asset.Status == TrackAssetStatus.Resolved && asset.Format == "BVB"), "Bounding Volume geometry resolved");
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
			TrackAssetRecord tmbAsset = document.Assets.FirstOrDefault(asset => asset.Format == "TMB" && asset.Status == TrackAssetStatus.Resolved);
			if (tmbAsset != null && document.TryGetNativeAsset(tmbAsset.ResolvedPath, out TMB tmb))
			{
				int projectileSurfaceCount = tmb.Materials.Values.Count(material => material?.ProjectileEventId.HasValue == true);
				Assert(document.Scene.ProjectileInteractions.Count == projectileSurfaceCount,
					"TMB projectile surfaces project into interactive links");
				Assert(document.Scene.ProjectileTargets.Count == projectileSurfaceCount,
					"each projectile surface has an imported target marker");
			}
            if (!string.IsNullOrWhiteSpace(document.Header.Track.TrackGameplayRef))
			{
				Assert(document.Scene.TargetPoints.Count > 0, "RAB TGB target points projected");
				string tgbPath = document.Assets.First(asset => asset.Format == "TGB" && asset.Status == TrackAssetStatus.Resolved).ResolvedPath;
				Assert(document.TryGetNativeAsset(tgbPath, out TGB tgb), "native TGB retained for safe editing");
				Assert(document.Scene.TargetPoints.Count == tgb.Targets.Length, "TGB target-point count preserves native entries");
			}

            string spbPath = document.Assets.First(asset => asset.Format == "SPB" && asset.Status == TrackAssetStatus.Resolved).ResolvedPath;
            Assert(document.TryGetNativeAsset(spbPath, out SPB spb), "native SPB retained for safe editing");
            KeyValuePair<int, SPB_StartPosition> native = spb.StartPositions.First();
            TrackObject projected = document.Scene.StartPositions.First(item => item.SourceIndex == native.Key);
            Assert(Vector3.Distance(projected.Transform.Position, new Vector3(native.Value.Position.X, native.Value.Position.Y, native.Value.Position.Z)) < 0.0001f,
                "coordinate projection preserves SPB position");
        }

        private static void TestGameplayInteractionProjection(TrackSceneDocument document)
        {
            if (document.Scene.ShortcutInteractions.Count == 0) return;
            TrackAssetRecord hzbAsset = document.Assets.First(asset => asset.Format == "HZB" && asset.Status == TrackAssetStatus.Resolved);
            Assert(document.TryGetNativeAsset(hzbAsset.ResolvedPath, out HZB hzb), "gameplay interactions retain their native HZB");
            TRB environment = LoadReferencedTrigger(document, document.Header.Track.EnvironmentTriggerFileRef, out _);
            TRB main = LoadReferencedTrigger(document, document.Header.Track.MainTriggerFileRef, out _);
            IReadOnlyList<GameplayInteractionBinding> bindings = GameplayInteractionBinding.Bind(document.Scene, hzb, environment, main);
            Assert(bindings.Count == document.Scene.ShortcutInteractions.Count && bindings.All(item => item.Hazard != null),
                "shared gameplay relationships bind back to editable native HZB entries");
            Assert(bindings.Where(item => item.Interaction.TriggerObjectIds.Count > 0).All(item => item.Trigger != null),
                "gameplay relationships bind their resolved native TRB trigger records");
            Assert(bindings.Where(item => item.CanEditHazard).All(item => item.Trigger != null),
                "editable hazards fall back to their activation event when the shared trigger projection is absent");
        }

        private static void TestGameplayInteractionCandidateSaves(TrackSceneDocument document, string tempRoot)
        {
            if (document.Scene.ShortcutInteractions.Count == 0) return;
            TrackAssetRecord hzbAsset = document.Assets.First(asset => asset.Format == "HZB" && asset.Status == TrackAssetStatus.Resolved);
            document.TryGetNativeAsset(hzbAsset.ResolvedPath, out HZB hzb);
            TRB environment = null;
            TRB main = null;
            environment = LoadReferencedTrigger(document, document.Header.Track.EnvironmentTriggerFileRef, out string environmentPath);
            main = LoadReferencedTrigger(document, document.Header.Track.MainTriggerFileRef, out string mainPath);

            GameplayInteractionBinding editable = GameplayInteractionBinding.Bind(document.Scene, hzb, environment, main)
                .FirstOrDefault(item => item.CanEditHazard);
            if (editable == null) return;
            if (editable.IsLightning) editable.Hazard.SpinningData.Duration += 1;
            else if (editable.IsMagnet) editable.Hazard.FlyingParam1 += 1f;
            string hzbCandidate = Path.Combine(tempRoot, "gameplay.HZB");
            TrackSaveResult hzbResult = document.SaveCandidate(hzbAsset.ResolvedPath, hzbCandidate);
            Assert(hzbResult.ReloadValidated && hzbResult.SourceUnchanged && new HZB(hzbCandidate).Entries.Count == hzb.Entries.Count,
                "edited gameplay HZB saves through LibLR1 and reloads without touching the source");

            if (editable.Trigger == null) return;
            editable.Trigger.Radius += 1f;
            string triggerSourcePath = string.Equals(editable.TriggerSource, "MAIN", StringComparison.OrdinalIgnoreCase) ? mainPath : environmentPath;
            string trbCandidate = Path.Combine(tempRoot, "gameplay.TRB");
            FormatInspection.WriteRegistered("TRB", string.Equals(editable.TriggerSource, "MAIN", StringComparison.OrdinalIgnoreCase) ? main : environment, trbCandidate);
            FormatInspectionResult<object> trbResult = FormatInspection.ReadRegistered("TRB", trbCandidate);
            Assert(!string.IsNullOrWhiteSpace(triggerSourcePath) && trbResult.ParseSucceeded && trbResult.CanWrite
                && new TRB(trbCandidate).Triggers[editable.TriggerIndex].Radius == editable.Trigger.Radius,
                "edited gameplay TRB volume saves through LibLR1 and reloads without touching the source");
        }

        private static TRB LoadReferencedTrigger(TrackSceneDocument document, string reference, out string path)
        {
            path = null;
            if (string.IsNullOrWhiteSpace(reference)) return null;
            string directory = Path.GetDirectoryName(document.SourcePath);
            string direct = Path.Combine(directory, reference);
            string withExtension = Path.Combine(directory, Path.GetFileNameWithoutExtension(reference) + ".TRB");
            path = File.Exists(direct) ? direct : File.Exists(withExtension) ? withExtension : null;
            return path == null ? null : new TRB(path);
        }

        private static void TestAnimations(TrackSceneDocument document)
        {
            Assert(document.AnimationPackages.Any(package => package.SourceFormat == "ADB"), "object animation references projected");
            Assert(document.Scene.MaterialAnimations.Count > 0, "material animation references projected");
            Assert(document.Scene.Objects.Any(item => !string.IsNullOrWhiteSpace(item.AnimationRef) || !string.IsNullOrWhiteSpace(item.AnimationSourceName)),
                "animated WDB objects retain animation references");
        }

        private static void TestGameplayInteractionEditing()
        {
            TrackShortcutInteraction lightning = new TrackShortcutInteraction
            {
                Kind = "LightningTower",
                ActivationEventId = 9,
                GameplayEffect = "Lightning"
            };
            HZB_Entry lightningHazard = new HZB_Entry
            {
                SpinningData = new HZB_SpinningHazard
                {
                    Checkpoint = 9,
                    HasPosition = true,
                    Position = new LRVector3(10, 20, 30),
                    Duration = 2000,
                    Rotation = new LRVector3(MathF.PI, -0.1f, -0.4f)
                }
            };
            TRB_Unknown27 trigger = new TRB_Unknown27
            {
                HasPosition = true,
                Position = new LRVector3(1, 2, 3),
                Radius = 45,
                EventId = 9
            };
            GameplayInteractionBinding lightningBinding = new GameplayInteractionBinding
            {
                Interaction = lightning,
                Hazard = lightningHazard,
                HazardIndex = 0,
                Trigger = trigger,
                TriggerSource = "MAIN",
                TriggerIndex = 0
            };
            lightningBinding.SetActivationEventId(12);
            Assert(lightningHazard.SpinningData.Checkpoint == 12 && trigger.EventId == 12 && lightning.ActivationEventId == 12,
                "gameplay activation edits keep HZB, TRB, and relationship state synchronized");
            GameplayInteractionPreview lightningPreview = GameplayInteractionPreviewBuilder.Build(lightningBinding, _ => null, 0.5f);
            Assert(lightningPreview.Points.Count >= 2 && lightningPreview.Rings.Count == 1 && lightningPreview.Lines.Count >= 3,
                "lightning edits produce a live sweep and trigger-volume preview");

            TrackShortcutInteraction magnet = new TrackShortcutInteraction { Kind = "UfoMagnetBeam", GameplayEffect = "MagneticPull" };
            HZB_Entry magnetHazard = new HZB_Entry
            {
                FlyingModel = "ufofly1",
                FlyingParam1 = 800,
                FlyingParam2 = 85,
                FlyingParam3 = 200
            };
            GameplayInteractionBinding magnetBinding = new GameplayInteractionBinding { Interaction = magnet, Hazard = magnetHazard, HazardIndex = 1 };
            GameplayInteractionPreview magnetPreview = GameplayInteractionPreviewBuilder.Build(
                magnetBinding, _ => new Vector3(100, 200, 300), 3f);
            Assert(magnetPreview.Points.Count == 1 && magnetPreview.Rings.Single().Radius == 45f && magnetPreview.Lines.Count == 1,
                "magnet preview follows its linked object and reflects the active frame window");

            TrackShortcutInteraction curse = new TrackShortcutInteraction { Kind = "CurseDrop", GameplayEffect = "Curse" };
            curse.EffectPositions.Add(new Vector3(1, 2, 3));
            GameplayInteractionBinding curseBinding = new GameplayInteractionBinding { Interaction = curse, Hazard = new HZB_Entry() };
            Assert(!curseBinding.CanEditHazard && curseBinding.ReadOnlyReason.Contains("executable", StringComparison.OrdinalIgnoreCase),
                "executable-owned curse positions remain explicitly read-only");

            TrackShortcutInteraction shield = new TrackShortcutInteraction { Kind = "ShieldSecretPassage", GameplayEffect = "TemporaryCollisionIgnore" };
            GameplayInteractionBinding shieldBinding = new GameplayInteractionBinding { Interaction = shield, Hazard = new HZB_Entry() };
            Assert(!shieldBinding.CanEditHazard && shieldBinding.ReadOnlyReason.Contains("fixed", StringComparison.OrdinalIgnoreCase),
                "engine-owned shield passage wiring remains explicitly read-only");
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
            TrackRenderData renderData = TrackRenderData.FromScene(document.Scene);
            Assert(renderData.Meshes.Count == document.Scene.Meshes.Count, "render adapter receives every scene mesh");
            Assert(renderData.Objects.Count > 0, "render adapter exposes typed object inputs without GUI startup");
            Assert(renderData.Meshes.Any(mesh => mesh.IsCollision), "render adapter retains collision classification");
        }

        private static void TestDirtyUndo(TrackSceneDocument document)
        {
            TrackObject item = document.Scene.Powerups.First();
            Vector3 before = item.Transform.Position;
            Vector3 after = before + new Vector3(1f, 2f, 3f);
            TrackEditHistory edits = new TrackEditHistory();
            edits.Execute(new MoveTrackObjectCommand(item, after));
            Assert(edits.IsDirty && item.Transform.Position == after, "explicit edit command centralizes dirty state");
            Assert(edits.Undo() && item.Transform.Position == before, "edit command is undoable");
            edits.MarkSaved();
            Assert(!edits.IsDirty, "saved edit position clears dirty state");
            TestAssetDirtyUndo();
        }

        private static void TestAssetDirtyUndo()
        {
            int first = 0;
            int second = 0;
            TrackEditHistory edits = new TrackEditHistory();
            edits.Execute(new DelegateTrackEditCommand("First edit", () => first = 1, () => first = 0, new[] { "A.PWB" }));
            Assert(first == 1 && edits.GetDirtyAssetKeys().SequenceEqual(new[] { "A.PWB" }),
                "asset edit identifies its dirty native file");
            edits.MarkAssetSaved("A.PWB");
            Assert(!edits.IsDirty && edits.GetDirtyAssetKeys().Count == 0,
                "saving one asset marks only its current revision clean");

            edits.Execute(new DelegateTrackEditCommand("Second edit", () => second = 1, () => second = 0, new[] { "B.CPB" }));
            Assert(edits.GetDirtyAssetKeys().SequenceEqual(new[] { "B.CPB" }), "later edit dirties its own asset only");
            Assert(edits.Undo() && second == 0 && edits.GetDirtyAssetKeys().Count == 0,
                "undoing an unsaved asset edit restores its clean revision");
            Assert(edits.Undo() && first == 0 && edits.GetDirtyAssetKeys().SequenceEqual(new[] { "A.PWB" }),
                "undoing past a saved asset revision makes that asset dirty");
            Assert(edits.Redo() && first == 1 && edits.GetDirtyAssetKeys().Count == 0,
                "redoing to a saved asset revision restores its clean state");
            Assert(edits.Redo() && second == 1 && edits.GetDirtyAssetKeys().SequenceEqual(new[] { "B.CPB" }),
                "redo restores the later dirty asset edit");
            edits.MarkAssetSaved("B.CPB");
            Assert(!edits.IsDirty && edits.GetDirtyAssetKeys().Count == 0,
                "independent partial saves clear both current asset revisions");
            Assert(edits.Undo() && second == 0, "saved edits remain undoable");
            edits.Execute(new DelegateTrackEditCommand("Replacement second edit", () => second = 2, () => second = 0,
                new[] { "B.CPB" }));
            Assert(second == 2 && !edits.CanRedo && edits.GetDirtyAssetKeys().SequenceEqual(new[] { "B.CPB" }),
                "a new edit after undo invalidates redo and retains per-file dirty state");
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
