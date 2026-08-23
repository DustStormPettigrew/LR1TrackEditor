using System;
using System.Collections.Generic;

namespace LR1TrackEditor.Scene
{
    public sealed class TrackDocumentOptions
    {
        public bool IncludeBackgroundScenes { get; set; } = true;
        public bool IncludeCollision { get; set; } = true;
        public bool IncludeGameplayObjects { get; set; } = true;
        public bool IncludeRouteRecords { get; set; } = true;
        public bool IncludeUnsupportedReferences { get; set; } = true;
        public IList<string> AdditionalSearchDirectories { get; } = new List<string>();
        public Action<TrackAssetRecord> AssetObserved { get; set; }
    }
}
