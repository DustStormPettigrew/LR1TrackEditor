using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LibLR1;
using LR1TrackEditor.Scene;
using LR1Tools.Scene.Assembly;

namespace LR1TrackEditor.Validation
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                ValidationOptions options = ValidationOptions.Parse(args);
                Directory.CreateDirectory(options.OutputDirectory);
                Directory.CreateDirectory(options.ScratchDirectory);

                ValidationReport report = new ValidationReport
                {
                    GeneratedUtc = DateTimeOffset.UtcNow,
                    ValidationContract = "Scene projections are downstream consumer evidence only. Native parser fidelity remains owned by LibLR1. All writes target disposable candidates below scratch; source hashes are checked before and after."
                };

                foreach (ValidationInput input in options.Inputs)
                    report.Corpora.Add(ValidateInput(input, options.ScratchDirectory));

                report.Recalculate();
                string jsonPath = Path.Combine(options.OutputDirectory, "track-scene-validation.json");
                string markdownPath = Path.Combine(options.OutputDirectory, "track-scene-validation.md");
                File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
                File.WriteAllText(markdownPath, CreateMarkdown(report));

                Console.WriteLine("JSON: " + jsonPath);
                Console.WriteLine("Markdown: " + markdownPath);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "RAB={0} assembled={1} failed={2} assets resolved/missing/skipped/failed={3}/{4}/{5}/{6} originalsUnchanged={7}",
                    report.RabsDiscovered, report.RabsAssembled, report.RabsFailed,
                    report.AssetsResolved, report.AssetsMissing, report.AssetsSkipped, report.AssetsFailed,
                    report.OriginalsUnchanged));
                return report.RabsFailed == 0 && report.AssetsFailed == 0 && report.OriginalsUnchanged ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 2;
            }
        }

        private static CorpusValidation ValidateInput(ValidationInput input, string scratchRoot)
        {
            string extractionDirectory = null;
            string root = input.Path;
            if (input.IsArchive)
            {
                extractionDirectory = Path.Combine(scratchRoot, "extract-" + Sanitize(input.Identity) + "-" + Guid.NewGuid().ToString("N"));
                new JAM(input.Path).Extract(extractionDirectory, false);
                root = extractionDirectory;
            }

            try
            {
                CorpusValidation corpus = new CorpusValidation
                {
                    Identity = input.Identity,
                    Root = input.IsArchive ? "extracted-from:" + input.Path : Path.GetFullPath(input.Path),
                    SourceSha256 = input.IsArchive ? HashFile(input.Path) : string.Empty
                };
                string[] rabs = Directory.GetFiles(root, "*.RAB", SearchOption.AllDirectories);
                Array.Sort(rabs, StringComparer.OrdinalIgnoreCase);
                corpus.RabsDiscovered = rabs.Length;

                Dictionary<string, string> beforeHashes = rabs.ToDictionary(path => path, HashFile, StringComparer.OrdinalIgnoreCase);
                string candidateDirectory = Path.Combine(scratchRoot, "candidates-" + Sanitize(input.Identity) + "-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(candidateDirectory);
                try
                {
                    for (int i = 0; i < rabs.Length; i++)
                    {
                        string rab = rabs[i];
                        TrackValidation track = ValidateTrack(rab, root, candidateDirectory, i);
                        corpus.Tracks.Add(track);
                        Console.WriteLine(input.Identity + " " + (i + 1).ToString(CultureInfo.InvariantCulture) + "/" + rabs.Length.ToString(CultureInfo.InvariantCulture) + " " + track.RelativePath + " " + (track.Assembled ? "ok" : "FAILED"));
                    }
                }
                finally
                {
                    if (Directory.Exists(candidateDirectory)) Directory.Delete(candidateDirectory, true);
                }

                corpus.OriginalsUnchanged = rabs.All(path => string.Equals(beforeHashes[path], HashFile(path), StringComparison.Ordinal));
                corpus.Recalculate();
                return corpus;
            }
            finally
            {
                if (extractionDirectory != null && Directory.Exists(extractionDirectory))
                    Directory.Delete(extractionDirectory, true);
            }
        }

        private static TrackValidation ValidateTrack(string rabPath, string root, string candidateDirectory, int index)
        {
            TrackValidation result = new TrackValidation
            {
                RelativePath = Path.GetRelativePath(root, rabPath),
                SourceSha256Before = HashFile(rabPath)
            };
            try
            {
                TrackSceneDocument document = TrackSceneDocument.Open(rabPath);
                string candidate = Path.Combine(candidateDirectory, index.ToString("D4", CultureInfo.InvariantCulture) + "-" + Path.GetFileName(rabPath));
                TrackSaveResult save = document.SaveCandidate(rabPath, candidate);
                result.CandidateReloadValidated = save.ReloadValidated;
                result.Assembled = true;
                result.AssetsResolved = document.Assets.Count(asset => asset.Status == TrackAssetStatus.Resolved);
                result.AssetsMissing = document.Assets.Count(asset => asset.Status == TrackAssetStatus.Missing);
                result.AssetsSkipped = document.Assets.Count(asset => asset.Status == TrackAssetStatus.Skipped);
                result.AssetsFailed = document.Assets.Count(asset => asset.Status == TrackAssetStatus.Failed);
                result.Meshes = document.Scene.Meshes.Count;
                result.CollisionMeshes = document.Scene.Meshes.Count(mesh => mesh.IsCollisionMesh);
                result.SceneObjects = document.Scene.Objects.Count;
                result.StartPositions = document.Scene.StartPositions.Count;
                result.Checkpoints = document.Scene.Checkpoints.Count;
                result.Powerups = document.Scene.Powerups.Count;
                result.Hazards = document.Scene.Hazards.Count;
                result.Emitters = document.Scene.Emitters.Count;
                result.NpcPaths = document.Scene.NpcPaths.Count;
                result.MaterialAnimations = document.Scene.MaterialAnimations.Count;
                result.AnimationPackages = document.AnimationPackages.Count;
                result.AssetFormats = document.Assets
                    .Where(asset => asset.Status == TrackAssetStatus.Resolved && !string.IsNullOrWhiteSpace(asset.Format))
                    .GroupBy(asset => asset.Format)
                    .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
                result.AssetIssues = document.Assets
                    .Where(asset => asset.Status == TrackAssetStatus.Missing || asset.Status == TrackAssetStatus.Failed)
                    .Select(asset => new AssetIssue
                    {
                        Role = asset.Role,
                        Reference = asset.Reference,
                        Status = asset.Status.ToString(),
                        Optional = asset.Optional,
                        Detail = asset.Detail
                    }).ToList();
            }
            catch (Exception ex)
            {
                result.Assembled = false;
                result.Error = ex.GetType().Name + ": " + ex.Message;
            }
            result.SourceSha256After = HashFile(rabPath);
            result.SourceUnchanged = string.Equals(result.SourceSha256Before, result.SourceSha256After, StringComparison.Ordinal);
            return result;
        }

        private static string CreateMarkdown(ValidationReport report)
        {
            StringBuilder output = new StringBuilder();
            output.AppendLine("# LR1 Track Editor scene validation");
            output.AppendLine();
            output.AppendLine("Generated: " + report.GeneratedUtc.ToString("O", CultureInfo.InvariantCulture));
            output.AppendLine();
            output.AppendLine("> " + report.ValidationContract);
            output.AppendLine();
            output.AppendLine("## Totals");
            output.AppendLine();
            output.AppendLine("| RABs | Assembled | Failed | Resolved assets | Missing assets | Skipped assets | Failed assets | Originals unchanged |");
            output.AppendLine("|---:|---:|---:|---:|---:|---:|---:|:---:|");
            output.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} |",
                report.RabsDiscovered, report.RabsAssembled, report.RabsFailed, report.AssetsResolved,
                report.AssetsMissing, report.AssetsSkipped, report.AssetsFailed, report.OriginalsUnchanged ? "yes" : "NO"));

            var issueGroups = report.Corpora
                .SelectMany(corpus => corpus.Tracks)
                .SelectMany(track => track.AssetIssues)
                .GroupBy(issue => new { issue.Role, issue.Reference, issue.Status, issue.Optional, issue.Detail })
                .OrderByDescending(group => group.Count())
                .ThenBy(group => group.Key.Role, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (issueGroups.Length > 0)
            {
                output.AppendLine();
                output.AppendLine("## Missing and failed reference summary");
                output.AppendLine();
                output.AppendLine("| Count | Status | Optional | Role | Reference | Detail |");
                output.AppendLine("|---:|---|:---:|---|---|---|");
                foreach (var group in issueGroups)
                {
                    output.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2} | `{3}` | `{4}` | {5} |",
                        group.Count(), group.Key.Status, group.Key.Optional ? "yes" : "no",
                        EscapeMarkdown(group.Key.Role), EscapeMarkdown(group.Key.Reference), EscapeMarkdown(group.Key.Detail)));
                }
            }

            foreach (CorpusValidation corpus in report.Corpora)
            {
                output.AppendLine();
                output.AppendLine("## " + corpus.Identity);
                output.AppendLine();
                output.AppendLine("Root: `" + corpus.Root + "`");
                if (!string.IsNullOrWhiteSpace(corpus.SourceSha256)) output.AppendLine("Archive SHA-256: `" + corpus.SourceSha256 + "`");
                output.AppendLine();
                output.AppendLine("| RABs | Assembled | Failed | Resolved | Missing | Skipped | Asset failures | Originals unchanged |");
                output.AppendLine("|---:|---:|---:|---:|---:|---:|---:|:---:|");
                output.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} |",
                    corpus.RabsDiscovered, corpus.RabsAssembled, corpus.RabsFailed, corpus.AssetsResolved,
                    corpus.AssetsMissing, corpus.AssetsSkipped, corpus.AssetsFailed, corpus.OriginalsUnchanged ? "yes" : "NO"));
                output.AppendLine();
                output.AppendLine("| Track | Result | Assets R/M/S/F | Meshes/collision | Objects | SPB | CPB | PWB | HZB | EMB | RRB | Candidate reload | Source unchanged |");
                output.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|:---:|:---:|");
                foreach (TrackValidation track in corpus.Tracks)
                {
                    output.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "| `{0}` | {1} | {2}/{3}/{4}/{5} | {6}/{7} | {8} | {9} | {10} | {11} | {12} | {13} | {14} | {15} | {16} |",
                        track.RelativePath.Replace("|", "\\|"), track.Assembled ? "ok" : "FAILED",
                        track.AssetsResolved, track.AssetsMissing, track.AssetsSkipped, track.AssetsFailed,
                        track.Meshes, track.CollisionMeshes, track.SceneObjects, track.StartPositions,
                        track.Checkpoints, track.Powerups, track.Hazards, track.Emitters, track.NpcPaths,
                        track.CandidateReloadValidated ? "yes" : "no", track.SourceUnchanged ? "yes" : "NO"));
                }
            }
            output.AppendLine();
            output.AppendLine("## Interpretation boundary");
            output.AppendLine();
            output.AppendLine("A successful row proves that LR1 Track Editor assembled LR1Tools scene projections from LibLR1 documents. It does not replace LibLR1's native parser, serializer, byte-identity, model-equivalence, or unknown-data evidence.");
            return output.ToString();
        }

        private static string EscapeMarkdown(string value)
        {
            return (value ?? string.Empty).Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }

        private static string HashFile(string path)
        {
            using FileStream stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        private static string Sanitize(string value)
        {
            return new string(value.Select(character => char.IsLetterOrDigit(character) ? character : '-').ToArray());
        }
    }

    internal sealed class ValidationOptions
    {
        public string OutputDirectory { get; private set; }
        public string ScratchDirectory { get; private set; }
        public List<ValidationInput> Inputs { get; } = new List<ValidationInput>();

        public static ValidationOptions Parse(string[] args)
        {
            ValidationOptions options = new ValidationOptions
            {
                OutputDirectory = Path.GetFullPath(Path.Combine("docs", "validation")),
                ScratchDirectory = Path.GetFullPath(Path.Combine("artifacts", "validation-scratch"))
            };
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--output": options.OutputDirectory = Path.GetFullPath(args[++i]); break;
                    case "--scratch": options.ScratchDirectory = Path.GetFullPath(args[++i]); break;
                    case "--root": options.Inputs.Add(ParseInput(args[++i], false)); break;
                    case "--archive": options.Inputs.Add(ParseInput(args[++i], true)); break;
                    default: throw new ArgumentException("Unknown validation argument: " + args[i]);
                }
            }
            if (options.Inputs.Count == 0) AddDefaults(options.Inputs);
            return options;
        }

        private static ValidationInput ParseInput(string value, bool archive)
        {
            int separator = value.IndexOf('=');
            if (separator <= 0) throw new ArgumentException("Inputs must use identity=path: " + value);
            return new ValidationInput(value.Substring(0, separator), Path.GetFullPath(value.Substring(separator + 1)), archive);
        }

        private static void AddDefaults(List<ValidationInput> inputs)
        {
            AddIfExists(inputs, "installed-unidentified", @"D:\Games\LEGO Racers", false);
            AddIfExists(inputs, "archive-1999-sha256-5eadf314", @"D:\Code\LR1\ORIGINALS\1999\Program_Files_Group\LEGO.JAM", true);
            AddIfExists(inputs, "archive-2001-sha256-eb38feb7", @"D:\Code\LR1\ORIGINALS\2001\Program_Files_Group\LEGO.JAM", true);
            AddIfExists(inputs, "archive-demo-sha256-d8b0c049", @"D:\Code\LR1\ORIGINALS\DEMO\Program_Files_Group\LEGO.JAM", true);
            AddIfExists(inputs, "archive-portable-sha256-5eadf314", @"D:\Code\LR1\ORIGINALS\PORTABLE\LEGO.JAM", true);
            if (inputs.Count == 0) throw new DirectoryNotFoundException("No default Track Editor validation corpora were found.");
        }

        private static void AddIfExists(List<ValidationInput> inputs, string identity, string path, bool archive)
        {
            if ((archive && File.Exists(path)) || (!archive && Directory.Exists(path))) inputs.Add(new ValidationInput(identity, path, archive));
        }
    }

    internal sealed class ValidationInput
    {
        public string Identity { get; }
        public string Path { get; }
        public bool IsArchive { get; }
        public ValidationInput(string identity, string path, bool isArchive) { Identity = identity; Path = path; IsArchive = isArchive; }
    }

    public sealed class ValidationReport
    {
        public DateTimeOffset GeneratedUtc { get; set; }
        public string ValidationContract { get; set; }
        public int RabsDiscovered { get; set; }
        public int RabsAssembled { get; set; }
        public int RabsFailed { get; set; }
        public int AssetsResolved { get; set; }
        public int AssetsMissing { get; set; }
        public int AssetsSkipped { get; set; }
        public int AssetsFailed { get; set; }
        public bool OriginalsUnchanged { get; set; }
        public List<CorpusValidation> Corpora { get; set; } = new List<CorpusValidation>();
        public void Recalculate()
        {
            RabsDiscovered = Corpora.Sum(value => value.RabsDiscovered);
            RabsAssembled = Corpora.Sum(value => value.RabsAssembled);
            RabsFailed = Corpora.Sum(value => value.RabsFailed);
            AssetsResolved = Corpora.Sum(value => value.AssetsResolved);
            AssetsMissing = Corpora.Sum(value => value.AssetsMissing);
            AssetsSkipped = Corpora.Sum(value => value.AssetsSkipped);
            AssetsFailed = Corpora.Sum(value => value.AssetsFailed);
            OriginalsUnchanged = Corpora.All(value => value.OriginalsUnchanged);
        }
    }

    public sealed class CorpusValidation
    {
        public string Identity { get; set; }
        public string Root { get; set; }
        public string SourceSha256 { get; set; }
        public int RabsDiscovered { get; set; }
        public int RabsAssembled { get; set; }
        public int RabsFailed { get; set; }
        public int AssetsResolved { get; set; }
        public int AssetsMissing { get; set; }
        public int AssetsSkipped { get; set; }
        public int AssetsFailed { get; set; }
        public bool OriginalsUnchanged { get; set; }
        public List<TrackValidation> Tracks { get; set; } = new List<TrackValidation>();
        public void Recalculate()
        {
            RabsAssembled = Tracks.Count(value => value.Assembled);
            RabsFailed = Tracks.Count(value => !value.Assembled);
            AssetsResolved = Tracks.Sum(value => value.AssetsResolved);
            AssetsMissing = Tracks.Sum(value => value.AssetsMissing);
            AssetsSkipped = Tracks.Sum(value => value.AssetsSkipped);
            AssetsFailed = Tracks.Sum(value => value.AssetsFailed);
            OriginalsUnchanged &= Tracks.All(value => value.SourceUnchanged);
        }
    }

    public sealed class TrackValidation
    {
        public string RelativePath { get; set; }
        public bool Assembled { get; set; }
        public string Error { get; set; }
        public int AssetsResolved { get; set; }
        public int AssetsMissing { get; set; }
        public int AssetsSkipped { get; set; }
        public int AssetsFailed { get; set; }
        public int Meshes { get; set; }
        public int CollisionMeshes { get; set; }
        public int SceneObjects { get; set; }
        public int StartPositions { get; set; }
        public int Checkpoints { get; set; }
        public int Powerups { get; set; }
        public int Hazards { get; set; }
        public int Emitters { get; set; }
        public int NpcPaths { get; set; }
        public int MaterialAnimations { get; set; }
        public int AnimationPackages { get; set; }
        public bool CandidateReloadValidated { get; set; }
        public string SourceSha256Before { get; set; }
        public string SourceSha256After { get; set; }
        public bool SourceUnchanged { get; set; }
        public Dictionary<string, int> AssetFormats { get; set; } = new Dictionary<string, int>();
        public List<AssetIssue> AssetIssues { get; set; } = new List<AssetIssue>();
    }

    public sealed class AssetIssue
    {
        public string Role { get; set; }
        public string Reference { get; set; }
        public string Status { get; set; }
        public bool Optional { get; set; }
        public string Detail { get; set; }
    }
}
