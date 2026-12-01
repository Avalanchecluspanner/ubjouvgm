using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Gore
{
    /// <summary>
    /// Fixed-capacity world-space quad buffer on a single mesh: every quad in it renders in one draw call.
    /// Only the changed vertex range is uploaded each frame.
    /// </summary>
    public sealed class BloodQuadBatch : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Vertex
        {
            public Vector3 Position;
            public Vector3 Normal;
            public Vector4 Tangent;
            public Color32 Color;
            public Vector2 UV;
            /// <summary>x = spawn time (drives wet-to-dry), y = free per-quad value.</summary>
            public Vector2 Data;
        }

        readonly int _capacity;
        NativeArray<Vertex> _vertices;
        int _dirtyMin = int.MaxValue, _dirtyMax = -1;

        public Mesh Mesh { get; }
        public int Capacity => _capacity;

        public BloodQuadBatch(int capacity, string name)
        {
            _capacity = capacity;
            _vertices = new NativeArray<Vertex>(capacity * 4, Allocator.Persistent, NativeArrayOptions.ClearMemory);

            Mesh = new Mesh { name = name };
            Mesh.MarkDynamic();
            Mesh.SetVertexBufferParams(capacity * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2));

            var indices = new NativeArray<int>(capacity * 6, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int q = 0; q < capacity; q++)
            {
                int v = q * 4, i = q * 6;
                indices[i] = v; indices[i + 1] = v + 1; indices[i + 2] = v + 2;
                indices[i + 3] = v; indices[i + 4] = v + 2; indices[i + 5] = v + 3;
            }
            Mesh.SetIndexBufferParams(capacity * 6, IndexFormat.UInt32);
            Mesh.SetIndexBufferData(indices, 0, 0, capacity * 6, MeshUpdateFlags.DontValidateIndices);
            indices.Dispose();

            Mesh.subMeshCount = 1;
            Mesh.SetSubMesh(0, new SubMeshDescriptor(0, capacity * 6), MeshUpdateFlags.DontRecalculateBounds);
            Mesh.SetVertexBufferData(_vertices, 0, 0, capacity * 4, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            // Quads live anywhere in the level; never let the batch be frustum-culled.
            Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
        }

        /// <param name="tangent">Unit vector on the surface; the tile's U axis runs along it.</param>
        public void SetQuad(int index, Vector3 center, Vector3 normal, Vector3 tangent, float halfWidth, float halfHeight,
            Rect uv, Color32 color, float spawnTime, float extra = 0f)
        {
            if ((uint)index >= (uint)_capacity) return;
            Vector3 bitangent = Vector3.Cross(tangent, normal);
            Vector3 t = tangent * halfWidth, b = bitangent * halfHeight;
            // Unity derives the bitangent as cross(normal, tangent) * w; ours is the opposite, hence w = -1.
            var tan = new Vector4(tangent.x, tangent.y, tangent.z, -1f);
            var data = new Vector2(spawnTime, extra);

            int v = index * 4;
            _vertices[v] = new Vertex { Position = center - t - b, Normal = normal, Tangent = tan, Color = color, UV = new Vector2(uv.xMin, uv.yMin), Data = data };
            _vertices[v + 1] = new Vertex { Position = center - t + b, Normal = normal, Tangent = tan, Color = color, UV = new Vector2(uv.xMin, uv.yMax), Data = data };
            _vertices[v + 2] = new Vertex { Position = center + t + b, Normal = normal, Tangent = tan, Color = color, UV = new Vector2(uv.xMax, uv.yMax), Data = data };
            _vertices[v + 3] = new Vertex { Position = center + t - b, Normal = normal, Tangent = tan, Color = color, UV = new Vector2(uv.xMax, uv.yMin), Data = data };
            MarkDirty(index);
        }

        public void ClearQuad(int index)
        {
            if ((uint)index >= (uint)_capacity) return;
            int v = index * 4;
            for (int i = 0; i < 4; i++) _vertices[v + i] = default;
            MarkDirty(index);
        }

        void MarkDirty(int index)
        {
            if (index < _dirtyMin) _dirtyMin = index;
            if (index > _dirtyMax) _dirtyMax = index;
        }

        /// <summary>Call once per frame after all edits.</summary>
        public void Upload()
        {
            if (_dirtyMax < 0) return;
            int start = _dirtyMin * 4, count = (_dirtyMax - _dirtyMin + 1) * 4;
            Mesh.SetVertexBufferData(_vertices, start, start, count, 0,
                MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            _dirtyMin = int.MaxValue;
            _dirtyMax = -1;
        }

        public void Dispose()
        {
            if (_vertices.IsCreated) _vertices.Dispose();
            if (Mesh != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(Mesh);
                else UnityEngine.Object.DestroyImmediate(Mesh);
            }
        }
    }
}
