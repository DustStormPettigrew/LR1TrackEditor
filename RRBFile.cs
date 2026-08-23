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
        public int ActiveNodeStart => Math.Max(0, Math.Min(this.rrbfile.FirstActiveNodeIndex, this.rrbfile.PathPoints.Length));
        public int DisplayPointCount => this.rrbfile?.PathPoints == null ? 0 : this.rrbfile.PathPoints.Length - this.ActiveNodeStart + 1;
        public Vector3 StartPosition => ToVector3(this.rrbfile.StartPosition);
        public Vector3 LoopPosition => ToVector3(this.rrbfile.LoopPosition);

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
            Vector3 position = new Vector3(this.rrbfile.StartPosition.X, this.rrbfile.StartPosition.Y, this.rrbfile.StartPosition.Z);
            this.points.Add(new VertexPTC(position, this.color));
            int firstActiveNodeIndex = this.ActiveNodeStart;
            for (int i = firstActiveNodeIndex; i < this.rrbfile.PathPoints.Length; i++)
            {
                RRB_Node node = this.rrbfile.PathPoints[i];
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
                return this.LoopPosition;
            }

            return this.GetDisplayPointPosition(pointIndex);
        }

        public void MoveEditablePoint(int pointIndex, Vector3 delta)
        {
            if (pointIndex == SecondaryPosePointIndex)
            {
                this.MoveLoopPosition(delta);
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
                this.rrbfile.StartPosition.X += delta.X;
                this.rrbfile.StartPosition.Y += delta.Y;
                this.rrbfile.StartPosition.Z += delta.Z;
                if (this.ActiveNodeStart < this.rrbfile.PathPoints.Length)
                {
                    AddNodeDelta(this.rrbfile.PathPoints[this.ActiveNodeStart], -delta);
                }
            }
            else
            {
                int nodeIndex = this.ActiveNodeStart + displayPointIndex - 1;
                if (nodeIndex < 0 || nodeIndex >= this.rrbfile.PathPoints.Length)
                {
                    return;
                }

                AddNodeDelta(this.rrbfile.PathPoints[nodeIndex], delta);
                int nextNodeIndex = nodeIndex + 1;
                if (nextNodeIndex < this.rrbfile.PathPoints.Length)
                {
                    AddNodeDelta(this.rrbfile.PathPoints[nextNodeIndex], -delta);
                }
            }

            this.generatePoints();
        }

        private void MoveLoopPosition(Vector3 delta)
        {
            this.rrbfile.LoopPosition.X += delta.X;
            this.rrbfile.LoopPosition.Y += delta.Y;
            this.rrbfile.LoopPosition.Z += delta.Z;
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

