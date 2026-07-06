namespace LR1TrackEditor
{
    using System.Globalization;

    public class TriggerEntry
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public string Source { get; set; }
        public int Index { get; set; }
        public string Class { get; set; }
        public float? X { get; set; }
        public float? Y { get; set; }
        public float? Z { get; set; }
        public float Radius { get; set; }
        public string Name { get; set; }
        public int Int2B { get; set; }

        public string IndexText => Index.ToString(Ci);
        public string XText => X.HasValue ? X.Value.ToString("0.0", Ci) : "";
        public string YText => Y.HasValue ? Y.Value.ToString("0.0", Ci) : "";
        public string ZText => Z.HasValue ? Z.Value.ToString("0.0", Ci) : "";
        public string RadiusText => Radius.ToString("0.0", Ci);
        public override string ToString() => Source + " #" + IndexText + " " + Class + " r=" + RadiusText + " " + Name;
    }
}
