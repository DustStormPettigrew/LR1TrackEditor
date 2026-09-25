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
        public sealed class PositionState
        {
            public Vector3 Start { get; init; }
            public Vector3 Loop { get; init; }
            public short[] DeltaX { get; init; }
            public short[] DeltaY { get; init; }
            public sbyte[] DeltaZ { get; init; }

            public bool SameAs(PositionState other) => other != null &&
                Start == other.Start && Loop == other.Loop &&
                DeltaX.AsSpan().SequenceEqual(other.DeltaX) &&
                DeltaY.AsSpan().SequenceEqual(other.DeltaY) &&
                DeltaZ.AsSpan().SequenceEqual(other.DeltaZ);
        }

        public PositionState CapturePositionState() => new PositionState
        {
            Start = StartPosition,
            Loop = LoopPosition,
            DeltaX = Array.ConvertAll(rrbfile.PathPoints, node => node.DeltaX.Value),
            DeltaY = Array.ConvertAll(rrbfile.PathPoints, node => node.DeltaY.Value),
            DeltaZ = Array.ConvertAll(rrbfile.PathPoints, node => node.DeltaZ.Value)
        };

        public void RestorePositionState(PositionState state)
        {
            if (state == null || state.DeltaX.Length != rrbfile.PathPoints.Length)
                throw new InvalidOperationException("RRB position snapshot does not match this route.");
            rrbfile.StartPosition.X = state.Start.X;
            rrbfile.StartPosition.Y = state.Start.Y;
            rrbfile.StartPosition.Z = state.Start.Z;
            rrbfile.LoopPosition.X = state.Loop.X;
            rrbfile.LoopPosition.Y = state.Loop.Y;
            rrbfile.LoopPosition.Z = state.Loop.Z;
            for (int index = 0; index < rrbfile.PathPoints.Length; index++)
            {
                rrbfile.PathPoints[index].DeltaX.Value = state.DeltaX[index];
                rrbfile.PathPoints[index].DeltaY.Value = state.DeltaY[index];
                rrbfile.PathPoints[index].DeltaZ.Value = state.DeltaZ[index];
            }
            generatePoints();
        }

        public const int SecondaryPosePointIndex = -2;

        public string filepath;
        public bool display;
        public RRB rrbfile;
        public List<VertexPTC> points;
        public Color color;
        public int DisplayPointCount => this.rrbfile?.PathPoints == null ? 0 : this.rrbfile.PathPoints.Length + 1;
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

        public void generatePoints()
        {
            this.points.Clear();
            this.points.Add(new VertexPTC(this.StartPosition, this.color));
            Microsoft.Xna.Framework.Vector3 position = this.StartPosition;
            foreach (RRB_Node node in this.rrbfile?.PathPoints ?? Array.Empty<RRB_Node>())
            {
                position += new Vector3(
                    node.DeltaX?.AsFloat ?? 0f,
                    node.DeltaY?.AsFloat ?? 0f,
                    node.DeltaZ?.AsFloat ?? 0f);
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

            int loopDisplayIndex = this.rrbfile.LoopPointIndex + 1;
            bool hasLoopPoint = loopDisplayIndex > 0 && loopDisplayIndex < this.points.Count;
            Vector3 previousLoopPoint = hasLoopPoint ? this.points[loopDisplayIndex].Position : Vector3.Zero;
            if (displayPointIndex == 0)
            {
                this.rrbfile.StartPosition.X += delta.X;
                this.rrbfile.StartPosition.Y += delta.Y;
                this.rrbfile.StartPosition.Z += delta.Z;
                if (this.rrbfile.PathPoints.Length > 0)
                {
                    AddNodeDelta(this.rrbfile.PathPoints[0], -delta);
                }
            }
            else
            {
                int nodeIndex = displayPointIndex - 1;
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
            // Use the representable (fixed-point) movement, preserving any existing loop-pose offset.
            if (hasLoopPoint)
                this.MoveLoopPosition(this.points[loopDisplayIndex].Position - previousLoopPoint);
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

