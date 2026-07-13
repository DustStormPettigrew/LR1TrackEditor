namespace LR1TrackEditor
{
    using Microsoft.Xna.Framework;
    using System.Globalization;

    public class RrbEntry
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public int Index { get; set; }
        public string Name { get; set; }
        public bool Display { get; set; }
        public Color Color { get; set; }
        public int FirstActiveNodeIndex { get; set; }
        public int ActivePointCount { get; set; }
        public int NativeNodeCount { get; set; }
        public string ActiveStartText => "start " + FirstActiveNodeIndex.ToString(Ci);
        public string PointCountText => ActivePointCount.ToString(Ci) + " pts";
        public string NodeCountText => NativeNodeCount.ToString(Ci) + " nodes";

        public override string ToString() => Name + " - " + ActiveStartText + ", " + PointCountText + ", " + NodeCountText;
    }

    public class RrbNodeEntry
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public int DisplayPointIndex { get; set; }
        public string Kind { get; set; }
        public string NativeNodeIndex { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public string XText => X.ToString("F1", Ci);
        public string YText => Y.ToString("F1", Ci);
        public string ZText => Z.ToString("F1", Ci);

        public override string ToString() => "[" + DisplayPointIndex.ToString(Ci) + "] " + Kind + " " + NativeNodeIndex + " ("
            + XText + ", " + YText + ", " + ZText + ")";
    }
}
