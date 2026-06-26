namespace LR1TrackEditor
{
    using Avalonia.Media;
    using LibLR1.Utils;
    using System.Globalization;

    public class Brick
    {
        public LRVector3 Position;
        public int index;
        public bool colored;
        public string Color;

        public string ColorText => this.Color ?? "";

        public string XText => this.Position?.X.ToString("F2", CultureInfo.InvariantCulture) ?? "";

        public string YText => this.Position?.Y.ToString("F2", CultureInfo.InvariantCulture) ?? "";

        public string ZText => this.Position?.Z.ToString("F2", CultureInfo.InvariantCulture) ?? "";

        public IBrush ColorBrush => this.Color switch
        {
            "Red" => Brushes.Red,
            "Orange" => Brushes.Orange,
            "Yellow" => Brushes.Gold,
            "Green" => Brushes.LimeGreen,
            "Blue" => Brushes.DeepSkyBlue,
            "Purple" => Brushes.MediumPurple,
            "White" => Brushes.White,
            _ => Brushes.LightGray
        };

        public string Description =>
            this.Color + "@" + this.Position.ToString();

        public override string ToString() =>
            this.ColorText + " @ " + this.XText + ", " + this.YText + ", " + this.ZText;
    }
}

