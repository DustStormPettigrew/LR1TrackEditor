using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using LR1Tools.Scene.Assembly;
using LR1Tools.Scene.Contracts;

namespace LR1TrackEditor.Scene
{
    public enum StagedFileChangeKind
    {
        Added,
        Removed,
        Changed,
        Unchanged
    }

    public enum StagedSemanticChangeKind
    {
        Added,
        Removed,
        Changed,
        IdentityUncertain
    }

    public enum StagedComparisonOverlayMode
    {
        Source,
        Staged,
        Both
    }

    public sealed class StagedFileComparison
    {
        public string RelativePath { get; init; } = string.Empty;
        public string SourcePath { get; init; } = string.Empty;
        public string StagedPath { get; init; } = string.Empty;
        public string SourceSha256 { get; init; } = string.Empty;
        public string StagedSha256 { get; init; } = string.Empty;
        public StagedFileChangeKind Kind { get; init; }
    }

    public sealed class StagedSemanticComparison
    {
        public string Category { get; init; } = string.Empty;
        public string Identity { get; init; } = string.Empty;
        public string Summary { get; init; } = string.Empty;
        public StagedSemanticChangeKind Kind { get; init; }
        public bool IdentityReliable { get; init; }
        public Vector3? SourcePosition { get; init; }
        public Vector3? StagedPosition { get; init; }
        public string SourceObjectId { get; init; } = string.Empty;
        public bool HasOverlay => IdentityReliable && (SourcePosition.HasValue || StagedPosition.HasValue);
    }

    public sealed class StagedBuildComparisonResult
    {
        public string ManifestPath { get; init; } = string.Empty;
        public string StagingDirectory { get; init; } = string.Empty;
        public string SourceDirectory { get; init; } = string.Empty;
        public string SourceRabPath { get; init; } = string.Empty;
        public string StagedRabPath { get; init; } = string.Empty;
        public string PackageName { get; init; } = string.Empty;
        public int ManifestChangeRecordCount { get; init; }
        public int TrackDoctorIssueCount { get; init; }
        public IReadOnlyList<StagedFileComparison> Files { get; init; } = Array.Empty<StagedFileComparison>();
        public IReadOnlyList<StagedSemanticComparison> SemanticChanges { get; init; } = Array.Empty<StagedSemanticComparison>();
        public TrackSceneDocument SourceDocument { get; init; }
        public TrackSceneDocument StagedDocument { get; init; }
    }

    public static class StagedBuildComparison
    {
        private const string SupportedSchema = "lr1tools.staged-build.v1";
        private static readonly HashSet<string> s_nativeExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".RAB", ".WDB", ".GDB", ".BVB", ".TMB", ".SPB", ".CPB", ".PWB", ".TRB", ".TGB",
            ".RRB", ".GHB", ".ADB", ".SKB", ".HZB", ".EVB", ".EMB", ".MDB", ".BDB", ".GCB",
            ".SDB", ".MAB", ".CDB", ".CEB", ".BMP", ".TGA", ".DBM", ".SBK"
        };

        public static StagedBuildComparisonResult Open(string manifestPath, string sourceRabOrDirectory)
        {
            if (string.IsNullOrWhiteSpace(manifestPath)) throw new ArgumentException("Choose a staged-build manifest.", nameof(manifestPath));
            if (string.IsNullOrWhiteSpace(sourceRabOrDirectory)) throw new ArgumentException("Choose a source RAB or directory.", nameof(sourceRabOrDirectory));

            string fullManifestPath = Path.GetFullPath(manifestPath);
            if (!File.Exists(fullManifestPath)) throw new FileNotFoundException("The staged-build manifest was not found.", fullManifestPath);
            string stagingDirectory = Path.GetDirectoryName(fullManifestPath) ?? throw new InvalidDataException("The manifest has no parent directory.");
            StagedManifest manifest = ReadAndValidateManifest(fullManifestPath, stagingDirectory);
            string stagedRabPath = ResolveStagedRab(manifest, stagingDirectory);
            string sourceRabPath = ResolveSourceRab(sourceRabOrDirectory, manifest, stagedRabPath);
            string sourceDirectory = Path.GetDirectoryName(sourceRabPath) ?? throw new InvalidDataException("The source RAB has no parent directory.");

            TrackSceneDocument sourceDocument = TrackSceneDocument.Open(sourceRabPath);
            TrackSceneDocument stagedDocument = TrackSceneDocument.Open(stagedRabPath);
            return new StagedBuildComparisonResult
            {
                ManifestPath = fullManifestPath,
                StagingDirectory = stagingDirectory,
                SourceDirectory = sourceDirectory,
                SourceRabPath = sourceRabPath,
                StagedRabPath = stagedRabPath,
                PackageName = manifest.Package ?? string.Empty,
                ManifestChangeRecordCount = manifest.Changes?.Count ?? 0,
                TrackDoctorIssueCount = manifest.TrackDoctor?.Count ?? 0,
                Files = CompareFiles(sourceDirectory, stagingDirectory, manifest),
                SemanticChanges = CompareScenes(sourceDocument.Scene, stagedDocument.Scene),
                SourceDocument = sourceDocument,
                StagedDocument = stagedDocument
            };
        }

        public static IReadOnlyList<StagedSemanticComparison> CompareScenes(TrackScene source, TrackScene staged)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (staged == null) throw new ArgumentNullException(nameof(staged));
            var changes = new List<StagedSemanticComparison>();
            CompareObjects("Object", source.Objects, staged.Objects, changes);
            CompareObjects("Start", source.StartPositions, staged.StartPositions, changes);
            CompareObjects("Checkpoint", source.Checkpoints, staged.Checkpoints, changes);
            ComparePaths("Route", source.NpcPaths.Concat(source.TimeTrialNpcPaths),
                staged.NpcPaths.Concat(staged.TimeTrialNpcPaths), changes);
            CompareMeshes("Collision", source.Meshes.Where(mesh => mesh.IsCollisionMesh),
                staged.Meshes.Where(mesh => mesh.IsCollisionMesh), changes);
            return changes;
        }

        private static StagedManifest ReadAndValidateManifest(string manifestPath, string stagingDirectory)
        {
            StagedManifest manifest;
            try
            {
                manifest = JsonSerializer.Deserialize<StagedManifest>(File.ReadAllText(manifestPath), new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("The staged-build manifest is not valid JSON.", ex);
            }
            if (manifest == null || !string.Equals(manifest.Schema, SupportedSchema, StringComparison.Ordinal))
                throw new InvalidDataException("Expected staged-build schema '" + SupportedSchema + "'.");
            if (manifest.Files == null || manifest.Files.Count == 0)
                throw new InvalidDataException("The staged-build manifest contains no file inventory.");

            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, StagedManifestFile> pair in manifest.Files)
            {
                string relativePath = NormalizeRelativePath(pair.Key, stagingDirectory);
                if (!paths.Add(relativePath)) throw new InvalidDataException("The manifest contains a duplicate file path: " + pair.Key);
                StagedManifestFile file = pair.Value ?? throw new InvalidDataException("Missing file metadata for: " + pair.Key);
                if (!file.Size.HasValue || file.Size.Value < 0 || !IsSha256(file.Sha256))
                    throw new InvalidDataException("Invalid or missing size or SHA-256 for: " + pair.Key);
                string stagedPath = Path.Combine(stagingDirectory, relativePath);
                if (!File.Exists(stagedPath)) throw new InvalidDataException("A manifest file is missing: " + pair.Key);
                var info = new FileInfo(stagedPath);
                if (info.Length != file.Size.Value) throw new InvalidDataException("Size mismatch for staged file: " + pair.Key);
                string actualHash = HashFile(stagedPath);
                if (!string.Equals(actualHash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 mismatch for staged file: " + pair.Key);
            }
            return manifest;
        }

        private static IReadOnlyList<StagedFileComparison> CompareFiles(string sourceDirectory, string stagingDirectory, StagedManifest manifest)
        {
            Dictionary<string, string> sourceFiles = Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories)
                .Where(IsNativeFile)
                .ToDictionary(path => Path.GetRelativePath(sourceDirectory, path).Replace('\\', '/'), path => path, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> stagedFiles = manifest.Files.Keys
                .Select(path => NormalizeRelativePath(path, stagingDirectory))
                .Where(IsNativeFile)
                .ToDictionary(path => path.Replace('\\', '/'), path => Path.Combine(stagingDirectory, path), StringComparer.OrdinalIgnoreCase);
            var comparisons = new List<StagedFileComparison>();
            foreach (string relativePath in sourceFiles.Keys.Union(stagedFiles.Keys, StringComparer.OrdinalIgnoreCase)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                sourceFiles.TryGetValue(relativePath, out string sourcePath);
                stagedFiles.TryGetValue(relativePath, out string stagedPath);
                string sourceHash = sourcePath == null ? string.Empty : HashFile(sourcePath);
                string stagedHash = stagedPath == null ? string.Empty : HashFile(stagedPath);
                StagedFileChangeKind kind = sourcePath == null ? StagedFileChangeKind.Added
                    : stagedPath == null ? StagedFileChangeKind.Removed
                    : string.Equals(sourceHash, stagedHash, StringComparison.OrdinalIgnoreCase)
                        ? StagedFileChangeKind.Unchanged : StagedFileChangeKind.Changed;
                comparisons.Add(new StagedFileComparison
                {
                    RelativePath = relativePath,
                    SourcePath = sourcePath ?? string.Empty,
                    StagedPath = stagedPath ?? string.Empty,
                    SourceSha256 = sourceHash,
                    StagedSha256 = stagedHash,
                    Kind = kind
                });
            }
            return comparisons;
        }

        private static void CompareObjects(string category, IEnumerable<TrackObject> sourceItems,
            IEnumerable<TrackObject> stagedItems, IList<StagedSemanticComparison> changes)
        {
            CompareStable(category, sourceItems, stagedItems, ObjectKey,
                (left, right) => TransformEqual(left.Transform, right.Transform) &&
                    string.Equals(left.MeshName, right.MeshName, StringComparison.OrdinalIgnoreCase),
                item => item.Transform.Position,
                (left, right) => "Transform or mesh reference changed.",
                item => item.Id,
                null,
                changes);
        }

        private static void ComparePaths(string category, IEnumerable<TrackPath> sourceItems,
            IEnumerable<TrackPath> stagedItems, IList<StagedSemanticComparison> changes)
        {
            CompareStable(category, sourceItems, stagedItems, PathKey,
                PathsEqual,
                item => item.Nodes.Count == 0 ? (Vector3?)null : item.Nodes[0].Position,
                (left, right) => "Route geometry changed from " + left.Nodes.Count + " to " + right.Nodes.Count + " nodes.",
                _ => string.Empty,
                null,
                changes);
        }

        private static void CompareMeshes(string category, IEnumerable<TrackMesh> sourceItems,
            IEnumerable<TrackMesh> stagedItems, IList<StagedSemanticComparison> changes)
        {
            CompareStable(category, sourceItems, stagedItems, MeshKey,
                MeshesEqual,
                MeshCenter,
                (left, right) => "Geometry summary changed: " + MeshSummary(left) + " -> " + MeshSummary(right) + ".",
                _ => string.Empty,
                MeshCollectionSummary,
                changes);
        }

        private static void CompareStable<T>(string category, IEnumerable<T> sourceItems, IEnumerable<T> stagedItems,
            Func<T, string> keySelector, Func<T, T, bool> equal, Func<T, Vector3?> position,
            Func<T, T, string> changedSummary, Func<T, string> sourceObjectId,
            Func<IEnumerable<T>, string> collectionSummary,
            IList<StagedSemanticComparison> changes)
        {
            T[] source = sourceItems?.Where(item => item != null).ToArray() ?? Array.Empty<T>();
            T[] staged = stagedItems?.Where(item => item != null).ToArray() ?? Array.Empty<T>();
            Dictionary<string, List<T>> sourceGroups = GroupByIdentity(source, keySelector);
            Dictionary<string, List<T>> stagedGroups = GroupByIdentity(staged, keySelector);

            int sourceUnknown = source.Count(item => string.IsNullOrWhiteSpace(keySelector(item)));
            int stagedUnknown = staged.Count(item => string.IsNullOrWhiteSpace(keySelector(item)));
            if (sourceUnknown > 0 || stagedUnknown > 0)
            {
                changes.Add(Uncertain(category, "missing identity", sourceUnknown, stagedUnknown,
                    CollectionDetail(source.Where(item => string.IsNullOrWhiteSpace(keySelector(item))),
                        staged.Where(item => string.IsNullOrWhiteSpace(keySelector(item))), collectionSummary)));
            }
            foreach (string key in sourceGroups.Keys.Union(stagedGroups.Keys, StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            {
                sourceGroups.TryGetValue(key, out List<T> sourceMatches);
                stagedGroups.TryGetValue(key, out List<T> stagedMatches);
                int sourceCount = sourceMatches?.Count ?? 0;
                int stagedCount = stagedMatches?.Count ?? 0;
                if (sourceCount > 1 || stagedCount > 1)
                {
                    changes.Add(Uncertain(category, key, sourceCount, stagedCount,
                        CollectionDetail(sourceMatches ?? Enumerable.Empty<T>(), stagedMatches ?? Enumerable.Empty<T>(), collectionSummary)));
                    continue;
                }
                T before = sourceCount == 1 ? sourceMatches[0] : default;
                T after = stagedCount == 1 ? stagedMatches[0] : default;
                if (sourceCount == 0)
                {
                    changes.Add(new StagedSemanticComparison
                    {
                        Category = category,
                        Identity = key,
                        Kind = StagedSemanticChangeKind.Added,
                        IdentityReliable = true,
                        Summary = category + " added in staged build.",
                        StagedPosition = position(after)
                    });
                }
                else if (stagedCount == 0)
                {
                    changes.Add(new StagedSemanticComparison
                    {
                        Category = category,
                        Identity = key,
                        Kind = StagedSemanticChangeKind.Removed,
                        IdentityReliable = true,
                        Summary = category + " removed from staged build.",
                        SourcePosition = position(before),
                        SourceObjectId = sourceObjectId(before) ?? string.Empty
                    });
                }
                else if (!equal(before, after))
                {
                    changes.Add(new StagedSemanticComparison
                    {
                        Category = category,
                        Identity = key,
                        Kind = StagedSemanticChangeKind.Changed,
                        IdentityReliable = true,
                        Summary = changedSummary(before, after),
                        SourcePosition = position(before),
                        StagedPosition = position(after),
                        SourceObjectId = sourceObjectId(before) ?? string.Empty
                    });
                }
            }
        }

        private static Dictionary<string, List<T>> GroupByIdentity<T>(IEnumerable<T> items, Func<T, string> selector)
        {
            var result = new Dictionary<string, List<T>>(StringComparer.OrdinalIgnoreCase);
            foreach (T item in items)
            {
                string key = selector(item);
                if (string.IsNullOrWhiteSpace(key)) continue;
                if (!result.TryGetValue(key, out List<T> group)) result[key] = group = new List<T>();
                group.Add(item);
            }
            return result;
        }

        private static string CollectionDetail<T>(IEnumerable<T> source, IEnumerable<T> staged,
            Func<IEnumerable<T>, string> summary) => summary == null ? string.Empty :
            " Source geometry: " + summary(source) + "; staged geometry: " + summary(staged) + ".";

        private static StagedSemanticComparison Uncertain(string category, string identity, int sourceCount, int stagedCount,
            string detail) =>
            new StagedSemanticComparison
            {
                Category = category,
                Identity = identity,
                Kind = StagedSemanticChangeKind.IdentityUncertain,
                IdentityReliable = false,
                Summary = "Identity cannot be matched reliably (source " + sourceCount + ", staged " + stagedCount + ")." + detail
            };

        private static string ObjectKey(TrackObject item) => StableKey(item.SourceFormat, item.SourceId, item.SourceName,
            item.SourceIndex, item.Id);

        private static string PathKey(TrackPath item) => StableKey(item.SourceFormat, item.SourceId, item.SourceName,
            item.SourceIndex, item.Id);

        private static string MeshKey(TrackMesh item) => StableKey(item.SourceFormat, item.SourceId, item.SourceName,
            item.SourceIndex, item.Id);

        private static string StableKey(string format, string sourceId, string sourceName, int? sourceIndex, string id)
        {
            if (!string.IsNullOrWhiteSpace(sourceId)) return format + "|source:" + sourceId;
            if (sourceIndex.HasValue && !string.IsNullOrWhiteSpace(format))
                return format + "|" + sourceName + "|index:" + sourceIndex.Value;
            return string.IsNullOrWhiteSpace(id) ? string.Empty : format + "|id:" + id;
        }

        private static bool TransformEqual(TrackTransform left, TrackTransform right) =>
            left != null && right != null && Near(left.Position, right.Position) && Near(left.Scale, right.Scale) &&
            MathF.Abs(Quaternion.Dot(left.Rotation, right.Rotation)) > 0.99999f;

        private static bool PathsEqual(TrackPath left, TrackPath right)
        {
            if (left.Closed != right.Closed || left.Nodes.Count != right.Nodes.Count) return false;
            for (int index = 0; index < left.Nodes.Count; index++)
            {
                TrackPathNode a = left.Nodes[index];
                TrackPathNode b = right.Nodes[index];
                if (!Near(a.Position, b.Position) || !Near(a.Forward, b.Forward) || !Near(a.Up, b.Up) ||
                    MathF.Abs(a.Width - b.Width) > 0.0001f) return false;
            }
            return true;
        }

        private static bool MeshesEqual(TrackMesh left, TrackMesh right)
        {
            if (left.Vertices.Count != right.Vertices.Count || left.Indices.Count != right.Indices.Count) return false;
            for (int index = 0; index < left.Vertices.Count; index++)
                if (!Near(left.Vertices[index].Position, right.Vertices[index].Position)) return false;
            return left.Indices.SequenceEqual(right.Indices);
        }

        private static Vector3? MeshCenter(TrackMesh mesh)
        {
            if (mesh?.Vertices == null || mesh.Vertices.Count == 0) return null;
            Vector3 min = mesh.Vertices[0].Position;
            Vector3 max = min;
            foreach (TrackVertex vertex in mesh.Vertices)
            {
                min = Vector3.Min(min, vertex.Position);
                max = Vector3.Max(max, vertex.Position);
            }
            return (min + max) * 0.5f;
        }

        private static string MeshSummary(TrackMesh mesh) => mesh.Vertices.Count + " vertices, " +
            (mesh.Indices.Count / 3) + " triangles";

        private static string MeshCollectionSummary(IEnumerable<TrackMesh> meshes)
        {
            TrackMesh[] values = meshes.ToArray();
            return values.Length + " mesh(es), " + values.Sum(mesh => mesh.Vertices.Count) + " vertices, " +
                values.Sum(mesh => mesh.Indices.Count / 3) + " triangles";
        }

        private static bool Near(Vector3 left, Vector3 right) => Vector3.DistanceSquared(left, right) <= 0.00000001f;

        private static string ResolveStagedRab(StagedManifest manifest, string stagingDirectory)
        {
            string[] candidates = manifest.Files.Keys
                .Select(path => NormalizeRelativePath(path, stagingDirectory))
                .Where(path => string.Equals(Path.GetExtension(path), ".RAB", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            string selected = SelectRab(candidates, manifest.Package, "staged-build manifest");
            return Path.Combine(stagingDirectory, selected);
        }

        private static string ResolveSourceRab(string sourceRabOrDirectory, StagedManifest manifest, string stagedRabPath)
        {
            string source = Path.GetFullPath(sourceRabOrDirectory);
            if (File.Exists(source))
            {
                if (!string.Equals(Path.GetExtension(source), ".RAB", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The selected source file is not a RAB.");
                return source;
            }
            if (!Directory.Exists(source)) throw new DirectoryNotFoundException("The selected source directory was not found: " + source);
            string stagedName = Path.GetFileName(stagedRabPath);
            string[] candidates = Directory.GetFiles(source, "*.RAB", SearchOption.AllDirectories);
            string exact = candidates.FirstOrDefault(path => string.Equals(Path.GetFileName(path), stagedName, StringComparison.OrdinalIgnoreCase));
            return exact ?? SelectRab(candidates, manifest.Package, "source directory");
        }

        private static string SelectRab(IEnumerable<string> candidates, string package, string owner)
        {
            string[] values = candidates.ToArray();
            if (values.Length == 1) return values[0];
            if (!string.IsNullOrWhiteSpace(package))
            {
                string match = values.FirstOrDefault(path => string.Equals(Path.GetFileNameWithoutExtension(path), package,
                    StringComparison.OrdinalIgnoreCase));
                if (match != null) return match;
            }
            if (values.Length == 0) throw new InvalidDataException("No RAB is listed by the " + owner + ".");
            throw new InvalidDataException("Multiple RAB files are available in the " + owner + "; select the source RAB explicitly.");
        }

        private static string NormalizeRelativePath(string value, string root)
        {
            if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value))
                throw new InvalidDataException("Manifest paths must be relative: " + value);
            if (value.Split('/', '\\').Any(part => part == "." || part == ".."))
                throw new InvalidDataException("Manifest paths cannot contain traversal segments: " + value);
            string normalized = value.Replace('/', Path.DirectorySeparatorChar);
            string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(Path.Combine(root, normalized));
            if (!fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Manifest path leaves the staging directory: " + value);
            return Path.GetRelativePath(root, fullPath);
        }

        private static bool IsNativeFile(string path) => s_nativeExtensions.Contains(Path.GetExtension(path));

        private static bool IsSha256(string value) => value != null && value.Length == 64 &&
            value.All(character => (character >= '0' && character <= '9') ||
                (character >= 'a' && character <= 'f') || (character >= 'A' && character <= 'F'));

        private static string HashFile(string path)
        {
            using FileStream stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        private sealed class StagedManifest
        {
            [JsonPropertyName("schema")]
            public string Schema { get; set; }

            [JsonPropertyName("package")]
            public string Package { get; set; }

            [JsonPropertyName("trackDoctor")]
            public List<JsonElement> TrackDoctor { get; set; }

            [JsonPropertyName("changes")]
            public List<JsonElement> Changes { get; set; }

            [JsonPropertyName("files")]
            public Dictionary<string, StagedManifestFile> Files { get; set; }
        }

        private sealed class StagedManifestFile
        {
            [JsonPropertyName("size")]
            public long? Size { get; set; }

            [JsonPropertyName("sha256")]
            public string Sha256 { get; set; }
        }
    }
}
