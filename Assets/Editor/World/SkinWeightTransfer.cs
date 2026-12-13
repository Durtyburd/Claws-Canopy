using System;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Transfers skin weights between meshes using their sampled world-space vertex positions.
    /// Place this editor-only utility under Assets/Editor/World; callers supply corresponding
    /// bone-index spaces and remain responsible for rig compatibility and final mesh setup.
    /// It does not access Unity objects or alter meshes. Nearby-vertex interpolation can blur
    /// sharp weight boundaries, so inspect the resulting deformation before relying on it.
    /// </summary>
    public static class SkinWeightTransfer
    {
        private const int NeighborCount = 4;
        private const float ExactDistanceSquared = 1e-12f;

        /// <summary>
        /// Maps each destination world-space position to the four nearest reference vertices,
        /// inverse-distance blends their influences, and returns normalized weights for the
        /// supplied bone-index space. The reference spatial tree is built once per call.
        /// </summary>
        public static BoneWeight[] Transfer(
            Vector3[] referencePositionsWorld,
            BoneWeight[] referenceWeights,
            Vector3[] destinationPositionsWorld,
            int referenceBoneCount)
        {
            ValidateInputs(referencePositionsWorld, referenceWeights, destinationPositionsWorld, referenceBoneCount);

            var tree = new SpatialTree(referencePositionsWorld);
            var transferred = new BoneWeight[destinationPositionsWorld.Length];
            var neighborIndices = new int[NeighborCount];
            var neighborDistancesSquared = new float[NeighborCount];
            var boneWeights = new float[referenceBoneCount];
            var topBoneIndices = new int[NeighborCount];
            var topBoneWeights = new float[NeighborCount];

            for (int i = 0; i < destinationPositionsWorld.Length; i++)
            {
                tree.FindNearest(destinationPositionsWorld[i], neighborIndices, neighborDistancesSquared);
                Array.Clear(boneWeights, 0, boneWeights.Length);

                if (neighborDistancesSquared[0] <= ExactDistanceSquared)
                {
                    transferred[i] = Normalize(referenceWeights[neighborIndices[0]]);
                    continue;
                }

                float totalDistanceWeight = 0f;
                for (int neighbor = 0; neighbor < NeighborCount && neighborIndices[neighbor] >= 0; neighbor++)
                {
                    float distanceWeight = 1f / Mathf.Sqrt(neighborDistancesSquared[neighbor]);
                    totalDistanceWeight += distanceWeight;
                    AddInfluences(referenceWeights[neighborIndices[neighbor]], distanceWeight, boneWeights);
                }

                if (totalDistanceWeight > 0f)
                {
                    float inverseTotal = 1f / totalDistanceWeight;
                    for (int bone = 0; bone < boneWeights.Length; bone++)
                        boneWeights[bone] *= inverseTotal;
                }

                transferred[i] = SelectTopFour(boneWeights, topBoneIndices, topBoneWeights);
            }

            return transferred;
        }

        private static void ValidateInputs(
            Vector3[] referencePositions,
            BoneWeight[] weights,
            Vector3[] destinationPositions,
            int boneCount)
        {
            if (referencePositions == null || weights == null || destinationPositions == null)
                throw new ArgumentNullException("Position and weight arrays must not be null.");
            if (referencePositions.Length == 0 || destinationPositions.Length == 0)
                throw new ArgumentException("Reference and destination position arrays must be non-empty.");
            if (referencePositions.Length != weights.Length)
                throw new ArgumentException("Reference positions and weights must have the same length.");
            if (boneCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(boneCount), "Bone count must be positive.");

            for (int i = 0; i < referencePositions.Length; i++)
            {
                if (!IsFinite(referencePositions[i]))
                    throw new ArgumentException("Reference positions must contain only finite coordinates.", nameof(referencePositions));
                ValidateWeight(weights[i], boneCount, i);
            }

            for (int i = 0; i < destinationPositions.Length; i++)
                if (!IsFinite(destinationPositions[i]))
                    throw new ArgumentException("Destination positions must contain only finite coordinates.", nameof(destinationPositions));
        }

        private static void ValidateWeight(BoneWeight weight, int boneCount, int vertexIndex)
        {
            if (!IsFinite(weight.weight0) || !IsFinite(weight.weight1) || !IsFinite(weight.weight2) || !IsFinite(weight.weight3) ||
                weight.weight0 < 0f || weight.weight1 < 0f || weight.weight2 < 0f || weight.weight3 < 0f ||
                weight.boneIndex0 < 0 || weight.boneIndex0 >= boneCount ||
                weight.boneIndex1 < 0 || weight.boneIndex1 >= boneCount ||
                weight.boneIndex2 < 0 || weight.boneIndex2 >= boneCount ||
                weight.boneIndex3 < 0 || weight.boneIndex3 >= boneCount ||
                weight.weight0 + weight.weight1 + weight.weight2 + weight.weight3 <= 0f)
                throw new ArgumentException("Reference vertex " + vertexIndex + " has invalid bone indices or weights.", "referenceWeights");
        }

        private static void AddInfluences(BoneWeight weight, float factor, float[] accumulated)
        {
            accumulated[weight.boneIndex0] += weight.weight0 * factor;
            accumulated[weight.boneIndex1] += weight.weight1 * factor;
            accumulated[weight.boneIndex2] += weight.weight2 * factor;
            accumulated[weight.boneIndex3] += weight.weight3 * factor;
        }

        private static BoneWeight SelectTopFour(float[] accumulated, int[] indices, float[] values)
        {
            Array.Clear(indices, 0, indices.Length);
            Array.Clear(values, 0, values.Length);
            for (int bone = 0; bone < accumulated.Length; bone++)
            {
                float value = accumulated[bone];
                for (int slot = 0; slot < NeighborCount; slot++)
                {
                    if (value <= values[slot])
                        continue;
                    for (int move = NeighborCount - 1; move > slot; move--)
                    {
                        values[move] = values[move - 1];
                        indices[move] = indices[move - 1];
                    }
                    values[slot] = value;
                    indices[slot] = bone;
                    break;
                }
            }

            float sum = values[0] + values[1] + values[2] + values[3];
            if (sum <= 0f)
                throw new InvalidOperationException("The blended reference weights produced no usable influences.");

            float inverseSum = 1f / sum;
            return new BoneWeight
            {
                boneIndex0 = indices[0], boneIndex1 = indices[1], boneIndex2 = indices[2], boneIndex3 = indices[3],
                weight0 = values[0] * inverseSum, weight1 = values[1] * inverseSum,
                weight2 = values[2] * inverseSum, weight3 = values[3] * inverseSum
            };
        }

        private static BoneWeight Normalize(BoneWeight weight)
        {
            float sum = weight.weight0 + weight.weight1 + weight.weight2 + weight.weight3;
            float inverse = 1f / sum;
            weight.weight0 *= inverse;
            weight.weight1 *= inverse;
            weight.weight2 *= inverse;
            weight.weight3 *= inverse;
            return weight;
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private sealed class SpatialTree
        {
            private readonly Vector3[] _positions;
            private readonly int[] _order;
            private readonly Node[] _nodes;
            private readonly AxisComparer _comparer = new AxisComparer();
            private readonly int _root;

            public SpatialTree(Vector3[] positions)
            {
                _positions = positions;
                _order = new int[positions.Length];
                _nodes = new Node[positions.Length];
                for (int i = 0; i < _order.Length; i++)
                    _order[i] = i;
                int nextNode = 0;
                _root = Build(0, _order.Length, 0, ref nextNode);
            }

            private int Build(int start, int count, int depth, ref int nextNode)
            {
                if (count <= 0)
                    return -1;

                int axis = depth % 3;
                _comparer.Axis = axis;
                _comparer.SetPositions(_positions);
                Array.Sort(_order, start, count, _comparer);
                int middle = start + count / 2;
                int nodeIndex = nextNode++;
                _nodes[nodeIndex] = new Node
                {
                    PointIndex = _order[middle],
                    Axis = axis,
                    Left = Build(start, middle - start, depth + 1, ref nextNode),
                    Right = Build(middle + 1, start + count - middle - 1, depth + 1, ref nextNode)
                };
                return nodeIndex;
            }

            public void FindNearest(Vector3 point, int[] indices, float[] distancesSquared)
            {
                for (int i = 0; i < indices.Length; i++)
                {
                    indices[i] = -1;
                    distancesSquared[i] = float.PositiveInfinity;
                }
                Search(_root, point, indices, distancesSquared);
            }

            private void Search(int nodeIndex, Vector3 point, int[] bestIndices, float[] bestDistances)
            {
                if (nodeIndex < 0)
                    return;

                Node node = _nodes[nodeIndex];
                Vector3 candidate = _positions[node.PointIndex];
                float dx = candidate.x - point.x;
                float dy = candidate.y - point.y;
                float dz = candidate.z - point.z;
                float distanceSquared = dx * dx + dy * dy + dz * dz;
                InsertCandidate(node.PointIndex, distanceSquared, bestIndices, bestDistances);

                float splitDifference = Coordinate(point, node.Axis) - Coordinate(candidate, node.Axis);
                int near = splitDifference <= 0f ? node.Left : node.Right;
                int far = splitDifference <= 0f ? node.Right : node.Left;
                Search(near, point, bestIndices, bestDistances);
                if (splitDifference * splitDifference <= bestDistances[bestDistances.Length - 1])
                    Search(far, point, bestIndices, bestDistances);
            }

            private static void InsertCandidate(int index, float distance, int[] indices, float[] distances)
            {
                for (int slot = 0; slot < indices.Length; slot++)
                {
                    if (distance >= distances[slot])
                        continue;
                    for (int move = indices.Length - 1; move > slot; move--)
                    {
                        distances[move] = distances[move - 1];
                        indices[move] = indices[move - 1];
                    }
                    distances[slot] = distance;
                    indices[slot] = index;
                    return;
                }
            }

            private static float Coordinate(Vector3 point, int axis)
            {
                return axis == 0 ? point.x : axis == 1 ? point.y : point.z;
            }

            private struct Node
            {
                public int PointIndex;
                public int Axis;
                public int Left;
                public int Right;
            }

            private sealed class AxisComparer : System.Collections.Generic.IComparer<int>
            {
                public int Axis;

                public int Compare(int left, int right)
                {
                    float leftValue = CoordinateValue(_ownerPositions[left], Axis);
                    float rightValue = CoordinateValue(_ownerPositions[right], Axis);
                    int comparison = leftValue.CompareTo(rightValue);
                    return comparison != 0 ? comparison : left.CompareTo(right);
                }

                private Vector3[] _ownerPositions;

                private static float CoordinateValue(Vector3 point, int axis)
                {
                    return axis == 0 ? point.x : axis == 1 ? point.y : point.z;
                }

                public void SetPositions(Vector3[] positions)
                {
                    _ownerPositions = positions;
                }
            }
        }
    }
}
