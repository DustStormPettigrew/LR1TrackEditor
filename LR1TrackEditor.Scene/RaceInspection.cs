using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using LibLR1;
using LR1Tools.Scene.Adapters;
using LR1Tools.Scene.Assembly;
using LR1Tools.Scene.Contracts;

namespace LR1TrackEditor.Scene
{
    public enum RaceInspectionPathKind
    {
        RrbRoute,
        GhbTimeTrialGhost
    }

    public sealed class RaceInspectionCheckpoint
    {
        public int Index { get; init; }
        public Vector3 Position { get; init; }
        public Vector3 PlaneNormal { get; init; }
        public Vector3 TravelDirection { get; init; }
        public float PlaneOffset { get; init; }
        public IReadOnlyList<int> Links { get; init; } = Array.Empty<int>();
    }

    public sealed class RaceInspectionStart
    {
        public int Index { get; init; }
        public Vector3 Position { get; init; }
        public Vector3 Forward { get; init; }
        public Vector3 Up { get; init; }
    }

    public sealed class RaceInspectionPathPoint
    {
        public int Index { get; init; }
        public int TimeMs { get; init; }
        public Vector3 Position { get; init; }
        public Vector3 Forward { get; init; }
        public Vector3 Up { get; init; }
    }

    public sealed class RaceCheckpointCrossing
    {
        public int CheckpointIndex { get; init; }
        public int TimeMs { get; init; }
        public Vector3 Position { get; init; }
    }

    public sealed class RaceInspectionSample
    {
        public int TimeMs { get; init; }
        public Vector3 Position { get; init; }
        public Vector3 Forward { get; init; }
        public Vector3 Up { get; init; }
        public int BeforePointIndex { get; init; }
        public int AfterPointIndex { get; init; }
    }

    public sealed class RaceInspectionPath
    {
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string SourcePath { get; init; } = string.Empty;
        public RaceInspectionPathKind Kind { get; init; }
        public IReadOnlyList<RaceInspectionPathPoint> Points { get; init; } = Array.Empty<RaceInspectionPathPoint>();
        public IReadOnlyList<RaceCheckpointCrossing> CheckpointCrossings { get; set; } = Array.Empty<RaceCheckpointCrossing>();
        public int DurationMs => Points.Count == 0 ? 0 : Points[^1].TimeMs;
        public string TimingBasis => Kind == RaceInspectionPathKind.GhbTimeTrialGhost
            ? "Matched 250 ms GHB samples" : "Native RRB segment durations";

        public RaceInspectionSample Sample(int timeMs)
        {
            if (Points.Count == 0) return null;
            int clamped = Math.Clamp(timeMs, 0, DurationMs);
            int after = 0;
            while (after < Points.Count && Points[after].TimeMs < clamped) after++;
            if (after <= 0) return FromPoint(Points[0], clamped);
            if (after >= Points.Count) return FromPoint(Points[^1], clamped);
            RaceInspectionPathPoint left = Points[after - 1];
            RaceInspectionPathPoint right = Points[after];
            int span = right.TimeMs - left.TimeMs;
            float amount = span <= 0 ? 1f : (clamped - left.TimeMs) / (float)span;
            return new RaceInspectionSample
            {
                TimeMs = clamped,
                Position = Vector3.Lerp(left.Position, right.Position, amount),
                Forward = Normalize(Vector3.Lerp(left.Forward, right.Forward, amount), Vector3.UnitX),
                Up = Normalize(Vector3.Lerp(left.Up, right.Up, amount), Vector3.UnitZ),
                BeforePointIndex = left.Index,
                AfterPointIndex = right.Index
            };
        }

        private static RaceInspectionSample FromPoint(RaceInspectionPathPoint point, int timeMs) => new RaceInspectionSample
        {
            TimeMs = timeMs,
            Position = point.Position,
            Forward = point.Forward,
            Up = point.Up,
            BeforePointIndex = point.Index,
            AfterPointIndex = point.Index
        };

        private static Vector3 Normalize(Vector3 value, Vector3 fallback) =>
            value.LengthSquared() < 0.000001f ? fallback : Vector3.Normalize(value);
    }

    public sealed class RaceInspectionIssue
    {
        public string Code { get; init; } = string.Empty;
        public TrackIssueSeverity Severity { get; init; }
        public bool IsHeuristic { get; init; }
        public string Message { get; init; } = string.Empty;
        public int? CheckpointIndex { get; init; }
        public int? StartIndex { get; init; }
        public string PathId { get; init; } = string.Empty;
        public int? PathPointIndex { get; init; }
        public Vector3? Position { get; init; }
        public bool HasViewportTarget => Position.HasValue;
    }

    public sealed class RaceInspectionResult
    {
        public IReadOnlyList<RaceInspectionCheckpoint> Checkpoints { get; init; } = Array.Empty<RaceInspectionCheckpoint>();
        public IReadOnlyList<int> PrimaryCheckpointSequence { get; init; } = Array.Empty<int>();
        public IReadOnlyList<RaceInspectionStart> Starts { get; init; } = Array.Empty<RaceInspectionStart>();
        public IReadOnlyList<RaceInspectionPath> Paths { get; init; } = Array.Empty<RaceInspectionPath>();
        public IReadOnlyList<RaceInspectionIssue> Issues { get; init; } = Array.Empty<RaceInspectionIssue>();
        public int DrivingCollisionTriangleCount { get; init; }
        public string ScopeNote { get; init; } = "Read-only native-data inspection. Route playback is interpolation only; it does not simulate retail handling or lap logic.";
    }

    public static class RaceInspection
    {
        // These dimensions and warning thresholds are editor heuristics. They are deliberately
        // conservative and are never presented as retail kart physics or collision limits.
        public static readonly Vector3 HeuristicKartHalfExtents = new Vector3(10f, 6f, 5f);
        public const float HeuristicSurfaceTolerance = 24f;
        public const float HeuristicOrientationJumpDegrees = 75f;

        public static RaceInspectionResult Analyze(TrackSceneDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            CPB cpb = FindNative<CPB>(document, "CPB");
            SPB spb = FindNative<SPB>(document, "SPB");
            var paths = new List<RaceInspectionPath>();
            foreach (TrackPath projected in document.Scene.NpcPaths)
            {
                if (document.TryGetNativeAsset(projected.SourcePath, out RRB route))
                    paths.Add(CreateRrbPath(route, projected.Name, projected.SourcePath));
            }
            string ghostPath = FindGhostPath(Path.GetDirectoryName(document.SourcePath));
            if (!string.IsNullOrWhiteSpace(ghostPath))
                paths.Add(CreateGhbPath(new GHB(ghostPath), Path.GetFileNameWithoutExtension(ghostPath), ghostPath));
            else
                foreach (TrackPath projected in document.Scene.TimeTrialNpcPaths)
                    paths.Add(CreateProjectedGhostPath(projected));
            return Analyze(cpb, spb, paths, document.Scene);
        }

        public static RaceInspectionResult Analyze(CPB cpb, SPB spb, IEnumerable<RaceInspectionPath> paths, TrackScene scene)
        {
            List<RaceInspectionCheckpoint> checkpoints = BuildCheckpoints(cpb);
            List<RaceInspectionStart> starts = BuildStarts(spb);
            List<RaceInspectionPath> inspectedPaths = paths?.Where(path => path != null).ToList() ?? new List<RaceInspectionPath>();
            List<CollisionTriangle> collision = BuildDrivingCollision(scene);
            var collisionIndex = new CollisionSurfaceIndex(collision);
            var issues = new List<RaceInspectionIssue>();
            List<int> primarySequence = InspectCheckpointGraph(checkpoints, issues);
            foreach (RaceInspectionPath path in inspectedPaths)
            {
                path.CheckpointCrossings = FindCrossings(path, checkpoints);
                InspectOrientation(path, issues);
                InspectSurface(path, collisionIndex, issues);
            }
            InspectStarts(starts, collisionIndex, issues);
            if (collision.Count == 0)
            {
                issues.Add(new RaceInspectionIssue
                {
                    Code = "RACE.COLLISION.DRIVING_SURFACE_UNAVAILABLE",
                    Severity = TrackIssueSeverity.Information,
                    Message = "Primary driving collision was unavailable, so surface and start-clearance checks were skipped."
                });
            }
            return new RaceInspectionResult
            {
                Checkpoints = checkpoints,
                PrimaryCheckpointSequence = primarySequence,
                Starts = starts,
                Paths = inspectedPaths,
                Issues = issues,
                DrivingCollisionTriangleCount = collision.Count
            };
        }

        public static RaceInspectionPath CreateRrbPath(RRB route, string name, string sourcePath = null)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            RRB_Node[] nodes = route.PathPoints ?? Array.Empty<RRB_Node>();
            Vector3[] positions = RRBAdapter.GetNodePositions(route);
            var points = new List<RaceInspectionPathPoint>();
            Vector3 initialForward = nodes.Length == 0 ? Vector3.UnitX : RotateForward(nodes[0]);
            Vector3 initialUp = nodes.Length == 0 ? Vector3.UnitZ : RotateUp(nodes[0]);
            points.Add(new RaceInspectionPathPoint
            {
                Index = -1,
                TimeMs = 0,
                Position = ToVector(route.StartPosition),
                Forward = initialForward,
                Up = initialUp
            });
            int time = 0;
            for (int index = 0; index < nodes.Length; index++)
            {
                time = checked(time + nodes[index].SegmentDurationMs);
                points.Add(new RaceInspectionPathPoint
                {
                    Index = index,
                    TimeMs = time,
                    Position = positions[index],
                    Forward = RotateForward(nodes[index]),
                    Up = RotateUp(nodes[index])
                });
            }
            return new RaceInspectionPath
            {
                Id = "RRB|" + (sourcePath ?? name ?? string.Empty),
                Name = string.IsNullOrWhiteSpace(name) ? "RRB route" : name,
                SourcePath = sourcePath ?? string.Empty,
                Kind = RaceInspectionPathKind.RrbRoute,
                Points = points
            };
        }

        public static RaceInspectionPath CreateGhbPath(GHB ghost, string name, string sourcePath = null)
        {
            if (ghost?.GhostPath == null) throw new ArgumentException("The GHB contains no ghost path.", nameof(ghost));
            GHB_GhostPath native = ghost.GhostPath;
            GHB_Node[] nodes = native.Nodes ?? Array.Empty<GHB_Node>();
            var points = new List<RaceInspectionPathPoint>
            {
                new RaceInspectionPathPoint
                {
                    Index = -1,
                    TimeMs = 0,
                    Position = ToVector(native.InitialPosition),
                    Forward = RotateForward(native.InitialRotation),
                    Up = RotateUp(native.InitialRotation)
                }
            };
            for (int index = 0; index < nodes.Length; index++)
            {
                Quaternion rotation = NormalizeQuaternion(new Quaternion(nodes[index].RotationX, nodes[index].RotationY,
                    nodes[index].RotationZ, nodes[index].RotationW));
                points.Add(new RaceInspectionPathPoint
                {
                    Index = index,
                    TimeMs = checked((index + 1) * 250),
                    Position = new Vector3(nodes[index].PositionX, nodes[index].PositionY, nodes[index].PositionZ),
                    Forward = Vector3.Transform(Vector3.UnitX, rotation),
                    Up = Vector3.Transform(Vector3.UnitZ, rotation)
                });
            }
            return new RaceInspectionPath
            {
                Id = "GHB|" + (sourcePath ?? name ?? string.Empty),
                Name = string.IsNullOrWhiteSpace(name) ? "Time-trial ghost" : name,
                SourcePath = sourcePath ?? string.Empty,
                Kind = RaceInspectionPathKind.GhbTimeTrialGhost,
                Points = points
            };
        }

        private static RaceInspectionPath CreateProjectedGhostPath(TrackPath path)
        {
            int interval = path.Metadata.TryGetValue("SampleIntervalMs", out string value) && int.TryParse(value, out int parsed)
                ? parsed : 250;
            return new RaceInspectionPath
            {
                Id = "GHB|" + path.SourcePath,
                Name = path.Name,
                SourcePath = path.SourcePath,
                Kind = RaceInspectionPathKind.GhbTimeTrialGhost,
                Points = path.Nodes.Select((node, index) => new RaceInspectionPathPoint
                {
                    Index = index,
                    TimeMs = index * interval,
                    Position = node.Position,
                    Forward = node.Forward,
                    Up = node.Up
                }).ToArray()
            };
        }

        private static T FindNative<T>(TrackSceneDocument document, string format) where T : class
        {
            TrackAssetRecord asset = document.Assets.FirstOrDefault(item => item.Status == TrackAssetStatus.Resolved &&
                string.Equals(item.Format, format, StringComparison.OrdinalIgnoreCase));
            return asset != null && document.TryGetNativeAsset(asset.ResolvedPath, out T value) ? value : null;
        }

        private static string FindGhostPath(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return string.Empty;
            string[] candidates = Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly)
                .Where(path => string.Equals(Path.GetExtension(path), ".GHB", StringComparison.OrdinalIgnoreCase)).ToArray();
            return candidates.FirstOrDefault(path => string.Equals(Path.GetFileName(path), "GHOST.GHB", StringComparison.OrdinalIgnoreCase))
                ?? (candidates.Length == 1 ? candidates[0] : string.Empty);
        }

        private static List<RaceInspectionCheckpoint> BuildCheckpoints(CPB cpb)
        {
            CPB_Checkpoint[] source = cpb?.Checkpoints ?? Array.Empty<CPB_Checkpoint>();
            var result = new List<RaceInspectionCheckpoint>(source.Length);
            for (int index = 0; index < source.Length; index++)
            {
                CPB_Checkpoint item = source[index];
                Vector3 normal = Normalize(ToVector(item?.Direction?.Normal), Vector3.Zero);
                result.Add(new RaceInspectionCheckpoint
                {
                    Index = index,
                    Position = ToVector(item?.Location),
                    PlaneNormal = normal,
                    TravelDirection = -normal,
                    PlaneOffset = item?.Direction?.PlaneOffset ?? 0f,
                    Links = item?.NextLinks == null ? Array.Empty<int>() : new[]
                    {
                        item.NextLinks.NextPrimary, item.NextLinks.NextAlternate1,
                        item.NextLinks.NextAlternate2, item.NextLinks.UnusedNextLink
                    }
                });
            }
            return result;
        }

        private static List<RaceInspectionStart> BuildStarts(SPB spb) => (spb?.StartPositions ??
            new Dictionary<int, SPB_StartPosition>()).OrderBy(pair => pair.Key).Select(pair => new RaceInspectionStart
            {
                Index = pair.Key,
                Position = ToVector(pair.Value?.Position),
                Forward = Normalize(ToVector(pair.Value?.Direction), Vector3.UnitX),
                Up = Normalize(ToVector(pair.Value?.Up), Vector3.UnitZ)
            }).ToList();

        private static List<int> InspectCheckpointGraph(IReadOnlyList<RaceInspectionCheckpoint> checkpoints,
            IList<RaceInspectionIssue> issues)
        {
            var sequence = new List<int>();
            if (checkpoints.Count == 0) return sequence;
            foreach (RaceInspectionCheckpoint checkpoint in checkpoints)
            {
                if (checkpoint.Links.Count == 0)
                {
                    AddCheckpointIssue(issues, "RACE.CPB.LINKS_MISSING", TrackIssueSeverity.Error,
                        "Checkpoint " + checkpoint.Index + " has no link record.", checkpoint);
                    continue;
                }
                int next = checkpoint.Links[0];
                if (next == 255)
                {
                    AddCheckpointIssue(issues, "RACE.CPB.PRIMARY_MISSING", TrackIssueSeverity.Warning,
                        "Checkpoint " + checkpoint.Index + " has no primary next checkpoint.", checkpoint);
                    continue;
                }
                if (next < 0 || next >= checkpoints.Count)
                {
                    AddCheckpointIssue(issues, "RACE.CPB.PRIMARY_OUT_OF_RANGE", TrackIssueSeverity.Error,
                        "Checkpoint " + checkpoint.Index + " primary link targets " + next + ".", checkpoint);
                    continue;
                }
                if (next != 0 && checkpoints.Count > 2 && checkpoints[next].Links.Count > 0 &&
                    checkpoints[next].Links[0] == checkpoint.Index)
                {
                    AddCheckpointIssue(issues, "RACE.CPB.PRIMARY_REVERSED_LINK", TrackIssueSeverity.Error,
                        "Checkpoint " + checkpoint.Index + " and checkpoint " + next + " point their primary links at each other.", checkpoint);
                }
                Vector3 travel = checkpoints[next].Position - checkpoint.Position;
                if (travel.LengthSquared() > 0.0001f && checkpoint.TravelDirection.LengthSquared() > 0.0001f &&
                    Vector3.Dot(Vector3.Normalize(travel), checkpoint.TravelDirection) < -0.25f)
                {
                    AddCheckpointIssue(issues, new RaceInspectionIssue
                    {
                        Code = "RACE.CPB.PLANE_DIRECTION_HEURISTIC",
                        Severity = TrackIssueSeverity.Warning,
                        IsHeuristic = true,
                        Message = "Checkpoint " + checkpoint.Index +
                            " travel direction points away from its primary target. This center-to-center check is heuristic.",
                        CheckpointIndex = checkpoint.Index,
                        Position = checkpoint.Position
                    });
                }
            }
            var visited = new HashSet<int>();
            int current = 0;
            while (current >= 0 && current < checkpoints.Count && visited.Add(current))
            {
                sequence.Add(current);
                RaceInspectionCheckpoint checkpoint = checkpoints[current];
                if (checkpoint.Links.Count == 0)
                {
                    break;
                }
                int next = checkpoint.Links[0];
                if (next == 255)
                {
                    break;
                }
                if (next < 0 || next >= checkpoints.Count)
                {
                    break;
                }
                if (next != 0 && visited.Contains(next))
                {
                    AddCheckpointIssue(issues, "RACE.CPB.PRIMARY_REVERSED_OR_SHORT_CYCLE", TrackIssueSeverity.Error,
                        "Checkpoint " + current + " primary link returns to already visited checkpoint " + next + " before checkpoint 0.", checkpoint);
                    break;
                }
                if (next != 0 && checkpoints.Count > 2 && checkpoints[next].Links.Count > 0 &&
                    checkpoints[next].Links[0] == current)
                {
                    break;
                }
                current = next;
                if (current == 0) break;
            }
            HashSet<int> reachable = ReachableCheckpoints(checkpoints);
            if (reachable.Count < checkpoints.Count && !issues.Any(issue => issue.Code == "RACE.CPB.PRIMARY_SEQUENCE_INCOMPLETE"))
            {
                RaceInspectionCheckpoint target = checkpoints.First(item => !reachable.Contains(item.Index));
                AddCheckpointIssue(issues, "RACE.CPB.PRIMARY_SEQUENCE_INCOMPLETE", TrackIssueSeverity.Error,
                    "The checkpoint graph from checkpoint 0 does not reach checkpoint " + target.Index + ".", target);
            }
            return sequence;
        }

        private static HashSet<int> ReachableCheckpoints(IReadOnlyList<RaceInspectionCheckpoint> checkpoints)
        {
            var visited = new HashSet<int>();
            if (checkpoints.Count == 0) return visited;
            var pending = new Queue<int>();
            pending.Enqueue(0);
            while (pending.Count > 0)
            {
                int index = pending.Dequeue();
                if (index < 0 || index >= checkpoints.Count || !visited.Add(index)) continue;
                foreach (int link in checkpoints[index].Links.Take(3))
                    if (link >= 0 && link < checkpoints.Count && !visited.Contains(link)) pending.Enqueue(link);
            }
            return visited;
        }

        private static RaceInspectionIssue CheckpointIssue(string code, TrackIssueSeverity severity, string message,
            RaceInspectionCheckpoint checkpoint) => new RaceInspectionIssue
        {
            Code = code,
            Severity = severity,
            Message = message,
            CheckpointIndex = checkpoint.Index,
            Position = checkpoint.Position
        };

        private static void AddCheckpointIssue(IList<RaceInspectionIssue> issues, string code,
            TrackIssueSeverity severity, string message, RaceInspectionCheckpoint checkpoint) =>
            AddCheckpointIssue(issues, CheckpointIssue(code, severity, message, checkpoint));

        private static void AddCheckpointIssue(IList<RaceInspectionIssue> issues, RaceInspectionIssue issue)
        {
            if (!issues.Any(existing => existing.Code == issue.Code && existing.CheckpointIndex == issue.CheckpointIndex))
                issues.Add(issue);
        }

        private static void InspectOrientation(RaceInspectionPath path, IList<RaceInspectionIssue> issues)
        {
            RaceInspectionPathPoint first = null;
            float maximum = 0f;
            int count = 0;
            for (int index = 1; index < path.Points.Count; index++)
            {
                Vector3 left = Normalize(path.Points[index - 1].Forward, Vector3.UnitX);
                Vector3 right = Normalize(path.Points[index].Forward, Vector3.UnitX);
                float angle = MathF.Acos(Math.Clamp(Vector3.Dot(left, right), -1f, 1f)) * 180f / MathF.PI;
                if (angle <= HeuristicOrientationJumpDegrees) continue;
                first ??= path.Points[index];
                maximum = Math.Max(maximum, angle);
                count++;
            }
            if (first == null) return;
            issues.Add(new RaceInspectionIssue
            {
                Code = path.Kind == RaceInspectionPathKind.RrbRoute
                    ? "RACE.RRB.ORIENTATION_JUMP_HEURISTIC" : "RACE.GHB.ORIENTATION_JUMP_HEURISTIC",
                Severity = TrackIssueSeverity.Warning,
                IsHeuristic = true,
                Message = path.Name + " has " + count + " facing change(s) above 75 degrees (maximum " +
                    maximum.ToString("0.0") + " degrees); the threshold is an editor heuristic.",
                PathId = path.Id,
                PathPointIndex = first.Index,
                Position = first.Position
            });
        }

        private static void InspectSurface(RaceInspectionPath path, CollisionSurfaceIndex collision,
            IList<RaceInspectionIssue> issues)
        {
            if (collision.Count == 0 || path.Points.Count == 0) return;
            RaceInspectionPathPoint first = null;
            int count = 0;
            foreach (RaceInspectionPathPoint point in path.Points)
            {
                float? distance = collision.VerticalDistance(point.Position);
                if (distance.HasValue && distance.Value <= HeuristicSurfaceTolerance) continue;
                first ??= point;
                count++;
            }
            if (first == null) return;
            issues.Add(new RaceInspectionIssue
            {
                Code = path.Kind == RaceInspectionPathKind.RrbRoute
                    ? "RACE.RRB.OFF_SURFACE_HEURISTIC" : "RACE.GHB.OFF_SURFACE_HEURISTIC",
                Severity = TrackIssueSeverity.Warning,
                IsHeuristic = true,
                Message = path.Name + " has " + count + " point(s) without primary driving collision within " +
                    HeuristicSurfaceTolerance + " vertical units; this is an editor heuristic.",
                PathId = path.Id,
                PathPointIndex = first.Index,
                Position = first.Position
            });
        }

        private static void InspectStarts(IReadOnlyList<RaceInspectionStart> starts, CollisionSurfaceIndex collision,
            IList<RaceInspectionIssue> issues)
        {
            for (int left = 0; left < starts.Count; left++)
            {
                if (collision.Count > 0)
                {
                    float? distance = collision.VerticalDistance(starts[left].Position);
                    if (!distance.HasValue || distance.Value > HeuristicSurfaceTolerance)
                    {
                        issues.Add(new RaceInspectionIssue
                        {
                            Code = "RACE.SPB.SURFACE_CLEARANCE_HEURISTIC",
                            Severity = TrackIssueSeverity.Warning,
                            IsHeuristic = true,
                            Message = "Start " + starts[left].Index + " has no primary driving collision within " +
                                HeuristicSurfaceTolerance + " vertical units; this is an editor heuristic.",
                            StartIndex = starts[left].Index,
                            Position = starts[left].Position
                        });
                    }
                }
                for (int right = left + 1; right < starts.Count; right++)
                {
                    Vector3 delta = Vector3.Abs(starts[left].Position - starts[right].Position);
                    Vector3 combined = HeuristicKartHalfExtents * 2f;
                    if (delta.X >= combined.X || delta.Y >= combined.Y || delta.Z >= combined.Z) continue;
                    issues.Add(new RaceInspectionIssue
                    {
                        Code = "RACE.SPB.GRID_OVERLAP_HEURISTIC",
                        Severity = TrackIssueSeverity.Warning,
                        IsHeuristic = true,
                        Message = "Start envelopes " + starts[left].Index + " and " + starts[right].Index +
                            " overlap using the editor's conservative kart envelope.",
                        StartIndex = starts[left].Index,
                        Position = starts[left].Position
                    });
                }
            }
        }

        private static IReadOnlyList<RaceCheckpointCrossing> FindCrossings(RaceInspectionPath path,
            IReadOnlyList<RaceInspectionCheckpoint> checkpoints)
        {
            var result = new List<RaceCheckpointCrossing>();
            for (int pointIndex = 1; pointIndex < path.Points.Count; pointIndex++)
            {
                RaceInspectionPathPoint left = path.Points[pointIndex - 1];
                RaceInspectionPathPoint right = path.Points[pointIndex];
                Vector3 movement = right.Position - left.Position;
                foreach (RaceInspectionCheckpoint checkpoint in checkpoints)
                {
                    if (checkpoint.PlaneNormal.LengthSquared() < 0.0001f ||
                        Vector3.Dot(movement, checkpoint.TravelDirection) <= 0f) continue;
                    float a = Vector3.Dot(checkpoint.PlaneNormal, left.Position) + checkpoint.PlaneOffset;
                    float b = Vector3.Dot(checkpoint.PlaneNormal, right.Position) + checkpoint.PlaneOffset;
                    if ((a < 0f && b < 0f) || (a > 0f && b > 0f) || MathF.Abs(a - b) < 0.000001f) continue;
                    float amount = Math.Clamp(a / (a - b), 0f, 1f);
                    result.Add(new RaceCheckpointCrossing
                    {
                        CheckpointIndex = checkpoint.Index,
                        TimeMs = (int)MathF.Round(left.TimeMs + (right.TimeMs - left.TimeMs) * amount),
                        Position = Vector3.Lerp(left.Position, right.Position, amount)
                    });
                }
            }
            return result.OrderBy(item => item.TimeMs).ToArray();
        }

        private static List<CollisionTriangle> BuildDrivingCollision(TrackScene scene)
        {
            if (scene == null) return new List<CollisionTriangle>();
            TrackMesh[] meshes = scene.Meshes.Where(mesh => mesh.IsCollisionMesh &&
                mesh.Metadata.TryGetValue("CeilingInferenceSource", out string value) && value == "PrimaryTrackCollision").ToArray();
            var result = new List<CollisionTriangle>();
            foreach (TrackMesh mesh in meshes)
            {
                TrackObject[] instances = scene.Objects.Where(item => string.Equals(item.MeshName, mesh.Name,
                    StringComparison.OrdinalIgnoreCase)).ToArray();
                if (instances.Length == 0)
                    AddTriangles(mesh, Matrix4x4.Identity, result);
                else
                    foreach (TrackObject instance in instances) AddTriangles(mesh, Matrix(instance.Transform), result);
            }
            return result;
        }

        private static void AddTriangles(TrackMesh mesh, Matrix4x4 transform, ICollection<CollisionTriangle> result)
        {
            for (int index = 0; index + 2 < mesh.Indices.Count; index += 3)
            {
                int a = mesh.Indices[index];
                int b = mesh.Indices[index + 1];
                int c = mesh.Indices[index + 2];
                if (a < 0 || b < 0 || c < 0 || a >= mesh.Vertices.Count || b >= mesh.Vertices.Count || c >= mesh.Vertices.Count) continue;
                result.Add(new CollisionTriangle(
                    Vector3.Transform(mesh.Vertices[a].Position, transform),
                    Vector3.Transform(mesh.Vertices[b].Position, transform),
                    Vector3.Transform(mesh.Vertices[c].Position, transform)));
            }
        }

        private static Matrix4x4 Matrix(TrackTransform transform)
        {
            if (transform == null) return Matrix4x4.Identity;
            return Matrix4x4.CreateScale(transform.Scale) * Matrix4x4.CreateFromQuaternion(transform.Rotation) *
                Matrix4x4.CreateTranslation(transform.Position);
        }

        private static bool TryHeightAt(CollisionTriangle triangle, float x, float y, out float height)
        {
            float denominator = (triangle.B.Y - triangle.C.Y) * (triangle.A.X - triangle.C.X) +
                (triangle.C.X - triangle.B.X) * (triangle.A.Y - triangle.C.Y);
            if (MathF.Abs(denominator) < 0.000001f)
            {
                height = 0f;
                return false;
            }
            float a = ((triangle.B.Y - triangle.C.Y) * (x - triangle.C.X) +
                (triangle.C.X - triangle.B.X) * (y - triangle.C.Y)) / denominator;
            float b = ((triangle.C.Y - triangle.A.Y) * (x - triangle.C.X) +
                (triangle.A.X - triangle.C.X) * (y - triangle.C.Y)) / denominator;
            float c = 1f - a - b;
            if (a < -0.0001f || b < -0.0001f || c < -0.0001f)
            {
                height = 0f;
                return false;
            }
            height = a * triangle.A.Z + b * triangle.B.Z + c * triangle.C.Z;
            return true;
        }

        private static Vector3 RotateForward(RRB_Node node) => RotateForward(new Quaternion(node.RotationX,
            node.RotationY, node.RotationZ, node.RotationW));

        private static Vector3 RotateUp(RRB_Node node) => RotateUp(new Quaternion(node.RotationX,
            node.RotationY, node.RotationZ, node.RotationW));

        private static Vector3 RotateForward(LibLR1.Utils.LRQuaternion value) => RotateForward(value == null
            ? Quaternion.Identity : new Quaternion(value.X, value.Y, value.Z, value.W));

        private static Vector3 RotateUp(LibLR1.Utils.LRQuaternion value) => RotateUp(value == null
            ? Quaternion.Identity : new Quaternion(value.X, value.Y, value.Z, value.W));

        private static Vector3 RotateForward(Quaternion value) => Vector3.Transform(Vector3.UnitX, NormalizeQuaternion(value));
        private static Vector3 RotateUp(Quaternion value) => Vector3.Transform(Vector3.UnitZ, NormalizeQuaternion(value));

        private static Quaternion NormalizeQuaternion(Quaternion value) => value.LengthSquared() < 0.000001f
            ? Quaternion.Identity : Quaternion.Normalize(value);

        private static Vector3 Normalize(Vector3 value, Vector3 fallback) => value.LengthSquared() < 0.000001f
            ? fallback : Vector3.Normalize(value);

        private static Vector3 ToVector(LibLR1.Utils.LRVector3 value) => value == null
            ? Vector3.Zero : new Vector3(value.X, value.Y, value.Z);

        private readonly struct CollisionTriangle
        {
            public Vector3 A { get; }
            public Vector3 B { get; }
            public Vector3 C { get; }

            public CollisionTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                A = a;
                B = b;
                C = c;
            }
        }

        private sealed class CollisionSurfaceIndex
        {
            private const float CellSize = 128f;
            private readonly Dictionary<(int X, int Y), List<CollisionTriangle>> m_cells =
                new Dictionary<(int X, int Y), List<CollisionTriangle>>();

            public int Count { get; }

            public CollisionSurfaceIndex(IReadOnlyList<CollisionTriangle> triangles)
            {
                Count = triangles.Count;
                foreach (CollisionTriangle triangle in triangles)
                {
                    int minX = Cell(triangle.A.X, triangle.B.X, triangle.C.X, true);
                    int maxX = Cell(triangle.A.X, triangle.B.X, triangle.C.X, false);
                    int minY = Cell(triangle.A.Y, triangle.B.Y, triangle.C.Y, true);
                    int maxY = Cell(triangle.A.Y, triangle.B.Y, triangle.C.Y, false);
                    for (int x = minX; x <= maxX; x++)
                    for (int y = minY; y <= maxY; y++)
                    {
                        if (!m_cells.TryGetValue((x, y), out List<CollisionTriangle> cell))
                            m_cells[(x, y)] = cell = new List<CollisionTriangle>();
                        cell.Add(triangle);
                    }
                }
            }

            public float? VerticalDistance(Vector3 point)
            {
                if (!m_cells.TryGetValue(((int)MathF.Floor(point.X / CellSize),
                    (int)MathF.Floor(point.Y / CellSize)), out List<CollisionTriangle> triangles)) return null;
                float? best = null;
                foreach (CollisionTriangle triangle in triangles)
                {
                    if (!TryHeightAt(triangle, point.X, point.Y, out float height)) continue;
                    float distance = MathF.Abs(point.Z - height);
                    if (!best.HasValue || distance < best.Value) best = distance;
                }
                return best;
            }

            private static int Cell(float a, float b, float c, bool minimum)
            {
                float value = minimum ? MathF.Min(a, MathF.Min(b, c)) : MathF.Max(a, MathF.Max(b, c));
                return (int)MathF.Floor(value / CellSize);
            }
        }
    }
}
