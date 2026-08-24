using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LibLR1;
using LibLR1.Inspection;
using LR1Tools.Contracts;

namespace LR1TrackEditor.Scene
{
    public sealed class TrackSceneDocument
    {
        private static readonly HashSet<string> s_editableFormats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RAB", "SKB", "PWB", "SPB", "CPB", "RRB", "WDB"
        };
        private readonly Dictionary<string, TrackNativeAsset> m_nativeAssets;

        public string SourcePath { get; }
        public string SourceSha256 { get; }
        public RAB Header { get; }
        public TrackScene Scene { get; }
        public IReadOnlyList<TrackAnimationPackage> AnimationPackages { get; }
        public IReadOnlyList<TrackAssetRecord> Assets { get; }
        public TrackEditHistory Edits { get; } = new TrackEditHistory();
        public bool IsDirty => Edits.IsDirty;
        public TrackRenderData RenderData => TrackRenderData.FromScene(Scene);

        internal TrackSceneDocument(
            string sourcePath,
            string sourceSha256,
            RAB header,
            TrackScene scene,
            IList<TrackAnimationPackage> animations,
            IList<TrackAssetRecord> assets,
            Dictionary<string, TrackNativeAsset> nativeAssets)
        {
            SourcePath = sourcePath;
            SourceSha256 = sourceSha256;
            Header = header;
            Scene = scene;
            AnimationPackages = animations.ToArray();
            Assets = assets.ToArray();
            m_nativeAssets = nativeAssets;
        }

        public static TrackSceneDocument Open(string rabPath, TrackDocumentOptions options = null)
        {
            return new TrackSceneAssembler(options ?? new TrackDocumentOptions()).Open(rabPath);
        }

        public bool TryGetNativeAsset<T>(string path, out T asset) where T : class
        {
            asset = null;
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (!m_nativeAssets.TryGetValue(Path.GetFullPath(path), out TrackNativeAsset value)) return false;
            asset = value.Inspection.Document as T;
            return asset != null;
        }

        public bool IsEditable(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return m_nativeAssets.TryGetValue(Path.GetFullPath(path), out TrackNativeAsset asset) &&
                s_editableFormats.Contains(asset.Format);
        }

        public TrackSaveResult SaveCandidate(string sourceAssetPath, string candidatePath)
        {
            return TrackSaveService.SaveCandidate(this, sourceAssetPath, candidatePath);
        }

        public TrackSaveResult SaveAtomic(string sourceAssetPath, bool createOneTimeBackup = true)
        {
            return TrackSaveService.SaveAtomic(this, sourceAssetPath, createOneTimeBackup);
        }

        internal TrackNativeAsset GetNativeAsset(string path)
        {
            string fullPath = Path.GetFullPath(path);
            if (!m_nativeAssets.TryGetValue(fullPath, out TrackNativeAsset asset))
                throw new InvalidOperationException("The requested file is not part of this document: " + fullPath);
            return asset;
        }

        internal static string HashFile(string path)
        {
            using FileStream stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
    }

    internal sealed class TrackNativeAsset
    {
        public string Format { get; }
        public FormatInspectionResult<object> Inspection { get; }

        public TrackNativeAsset(string format, FormatInspectionResult<object> inspection)
        {
            Format = format ?? throw new ArgumentNullException(nameof(format));
            Inspection = inspection ?? throw new ArgumentNullException(nameof(inspection));
        }
    }
}
