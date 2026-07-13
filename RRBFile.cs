namespace LR1TrackEditor
{
    using LibLR1;
    using LibLR1.Utils;
    using Microsoft.Xna.Framework;
    using System;
    using System.Collections.Generic;
    using System.IO;

    public class RRBFile
    {
        public const int SecondaryPosePointIndex = -2;

        public string filepath;
        public bool display;
        public RRB rrbfile;
        public List<VertexPTC> points;
        public Color color;
        public int ActiveNodeStart => Math.Max(0, Math.Min(this.rrbfile.FirstActiveNodeIndex, this.rrbfile.Nodes.Length));
        public int DisplayPointCount => this.rrbfile?.Nodes == null ? 0 : this.rrbfile.Nodes.Length - this.ActiveNodeStart + 1;
        public Vector3 InitialPosition => ToVector3(this.rrbfile.InitialPosition);
        public Vector3 SecondaryPosition => ToVector3(this.rrbfile.SecondaryPosition);

        public RRBFile(RRB rrbfile, string filepath)
        {
            this.rrbfile = rrbfile;
            this.filepath = filepath;
            this.display = true;
            this.points = new List<VertexPTC>();
            this.color = Color.White;
            this.generatePoints();
        }

        public unsafe void generatePoints()
        {
            this.points.Clear();
            Vector3 position = new Vector3(this.rrbfile.InitialPosition.X, this.rrbfile.InitialPosition.Y, this.rrbfile.InitialPosition.Z);
            this.points.Add(new VertexPTC(position, this.color));
            int firstActiveNodeIndex = this.ActiveNodeStart;
            for (int i = firstActiveNodeIndex; i < this.rrbfile.Nodes.Length; i++)
            {
                RRB_Node node = this.rrbfile.Nodes[i];
                Vector3* vectorPtr1 = &position;
                vectorPtr1->X += node.DeltaX.AsFloat;
                Vector3* vectorPtr2 = &position;
                vectorPtr2->Y += node.DeltaY.AsFloat;
                Vector3* vectorPtr3 = &position;
                vectorPtr3->Z += node.DeltaZ.AsFloat;
                this.points.Add(new VertexPTC(position, this.color));
            }
        }

        public Vector3 GetDisplayPointPosition(int displayPointIndex)
        {
            if (displayPointIndex < 0 || displayPointIndex >= this.points.Count)
            {
                return Vector3.Zero;
            }

            return this.points[displayPointIndex].Position;
        }

        public Vector3 GetEditablePointPosition(int pointIndex)
        {
            if (pointIndex == SecondaryPosePointIndex)
            {
                return this.SecondaryPosition;
            }

            return this.GetDisplayPointPosition(pointIndex);
        }

        public void MoveEditablePoint(int pointIndex, Vector3 delta)
        {
            if (pointIndex == SecondaryPosePointIndex)
            {
                this.MoveSecondaryPosition(delta);
                return;
            }

            this.MoveDisplayPoint(pointIndex, delta);
        }

        public void MoveDisplayPoint(int displayPointIndex, Vector3 delta)
        {
            if (displayPointIndex < 0 || displayPointIndex >= this.DisplayPointCount)
            {
                return;
            }

            if (displayPointIndex == 0)
            {
                this.rrbfile.InitialPosition.X += delta.X;
                this.rrbfile.InitialPosition.Y += delta.Y;
                this.rrbfile.InitialPosition.Z += delta.Z;
                if (this.ActiveNodeStart < this.rrbfile.Nodes.Length)
                {
                    AddNodeDelta(this.rrbfile.Nodes[this.ActiveNodeStart], -delta);
                }
            }
            else
            {
                int nodeIndex = this.ActiveNodeStart + displayPointIndex - 1;
                if (nodeIndex < 0 || nodeIndex >= this.rrbfile.Nodes.Length)
                {
                    return;
                }

                AddNodeDelta(this.rrbfile.Nodes[nodeIndex], delta);
                int nextNodeIndex = nodeIndex + 1;
                if (nextNodeIndex < this.rrbfile.Nodes.Length)
                {
                    AddNodeDelta(this.rrbfile.Nodes[nextNodeIndex], -delta);
                }
            }

            this.generatePoints();
        }

        private void MoveSecondaryPosition(Vector3 delta)
        {
            this.rrbfile.SecondaryPosition.X += delta.X;
            this.rrbfile.SecondaryPosition.Y += delta.Y;
            this.rrbfile.SecondaryPosition.Z += delta.Z;
        }

        private static Vector3 ToVector3(LRVector3 value)
        {
            if (value == null)
            {
                return Vector3.Zero;
            }

            return new Vector3(value.X, value.Y, value.Z);
        }

        private static void AddNodeDelta(RRB_Node node, Vector3 delta)
        {
            node.DeltaX.AsFloat += delta.X;
            node.DeltaY.AsFloat += delta.Y;
            node.DeltaZ.AsFloat += delta.Z;
        }

        public string getname() =>
            Path.GetFileName(this.filepath);
    }
}

