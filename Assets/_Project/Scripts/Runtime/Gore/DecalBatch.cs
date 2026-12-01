using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Carl.Gore
{
    /// <summary>
    /// Persistent decal storage: textured quads written into large pre-allocated meshes, grouped by world cell so each cell is
    /// one draw call (plus culling and per-cell light selection). Quads are never removed except when the surface under them
    /// breaks. Only the changed vertex range is uploaded each frame.
    /// </summary>
    public sealed class DecalBatch : MonoBehaviour
    {
        [StructLayout(LayoutKind.Sequential)]
        struct DecalVertex
        {
            public Vector3 Position;
            public Vector3 Normal;
            public Vector4 Tangent;
            public Color32 Color;
            /// <summary>x,y = atlas UV; z = atlas slice; w = wetness.</summary>
            public Vector4 Uv;
        }

        public struct Handle
        {
            public int Chunk;
            public int Quad;
            public bool Valid => Chunk >= 0;
            public static Handle None => new Handle { Chunk = -1, Quad = -1 };
        }

        sealed class Chunk
        {
            public Mesh Mesh;
            public GameObject GameObject;
            public NativeArray<DecalVertex> Vertices;
            public Vector3[] Centers;
            public float[] Radii;
            public int Count;
            public int DirtyMin = int.MaxValue;
            public int DirtyMax = -1;
            public bool CountChanged;
            public Bounds Bounds;
            public Vector3Int Cell;
        }

        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        };

        const MeshUpdateFlags UploadFlags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices |
                                            MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        [SerializeField] int quadsPerChunk = 4096;
        [SerializeField] float cellSize = 24f;
        [SerializeField] Material material;
        [SerializeField] bool receiveShadows = true;

        readonly List<Chunk> chunks = new List<Chunk>();
        readonly Dictionary<Vector3Int, int> openChunkByCell = new Dictionary<Vector3Int, int>();
        ushort[] sharedIndices;

        public int Count { get; private set; }
        public int ChunkCount => chunks.Count;
        public Material Material { get => material; set { material = value; foreach (var c in chunks) c.GameObject.GetComponent<MeshRenderer>().sharedMaterial = value; } }

        public void Configure(Material decalMaterial, int quadsPerMesh, float worldCellSize)
        {
            material = decalMaterial;
            quadsPerChunk = Mathf.Clamp(quadsPerMesh, 64, 16000);
            cellSize = Mathf.Max(4f, worldCellSize);
        }

        /// <summary>Adds a quad centred at <paramref name="position"/>. <paramref name="right"/> is projected onto the surface.</summary>
        public Handle Add(Vector3 position, Vector3 normal, Vector3 right, float width, float height, int slice, Color32 tint, float wetness, float lift)
        {
            normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            right = Vector3.ProjectOnPlane(right, normal);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.ProjectOnPlane(Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right, normal);
            right.Normalize();
            Vector3 up = Vector3.Cross(normal, right);

            Vector3 local = transform.InverseTransformPoint(position);
            Vector3 cellKeySource = position / cellSize;
            var cell = new Vector3Int(Mathf.FloorToInt(cellKeySource.x), Mathf.FloorToInt(cellKeySource.y), Mathf.FloorToInt(cellKeySource.z));
            var chunk = GetOpenChunk(cell, out int chunkIndex);
            int quad = chunk.Count++;
            Count++;
            chunk.CountChanged = true;

            Vector3 ln = transform.InverseTransformDirection(normal);
            Vector3 lr = transform.InverseTransformDirection(right);
            Vector3 lu = transform.InverseTransformDirection(up);
            WriteQuad(chunk, quad, local + ln * lift, ln, lr, lu, width, height, slice, tint, wetness);
            return new Handle { Chunk = chunkIndex, Quad = quad };
        }

        /// <summary>Resizes/recolours an existing quad (used by growing pools).</summary>
        public void Update(Handle handle, Vector3 position, Vector3 normal, Vector3 right, float width, float height, int slice, Color32 tint, float wetness, float lift)
        {
            if (!handle.Valid || handle.Chunk >= chunks.Count) return;
            var chunk = chunks[handle.Chunk];
            normal = normal.normalized;
            right = Vector3.ProjectOnPlane(right, normal).normalized;
            Vector3 up = Vector3.Cross(normal, right);
            Vector3 ln = transform.InverseTransformDirection(normal);
            WriteQuad(chunk, handle.Quad, transform.InverseTransformPoint(position) + ln * lift, ln,
                transform.InverseTransformDirection(right), transform.InverseTransformDirection(up), width, height, slice, tint, wetness);
        }

        void WriteQuad(Chunk chunk, int quad, Vector3 center, Vector3 n, Vector3 r, Vector3 u, float width, float height, int slice, Color32 tint, float wetness)
        {
            float hw = width * 0.5f, hh = height * 0.5f;
            var tangent = new Vector4(r.x, r.y, r.z, 1f);
            int v = quad * 4;
            chunk.Vertices[v + 0] = new DecalVertex { Position = center - r * hw - u * hh, Normal = n, Tangent = tangent, Color = tint, Uv = new Vector4(0f, 0f, slice, wetness) };
            chunk.Vertices[v + 1] = new DecalVertex { Position = center - r * hw + u * hh, Normal = n, Tangent = tangent, Color = tint, Uv = new Vector4(0f, 1f, slice, wetness) };
            chunk.Vertices[v + 2] = new DecalVertex { Position = center + r * hw + u * hh, Normal = n, Tangent = tangent, Color = tint, Uv = new Vector4(1f, 1f, slice, wetness) };
            chunk.Vertices[v + 3] = new DecalVertex { Position = center + r * hw - u * hh, Normal = n, Tangent = tangent, Color = tint, Uv = new Vector4(1f, 0f, slice, wetness) };
            chunk.Centers[quad] = center;
            chunk.Radii[quad] = Mathf.Max(hw, hh);
            chunk.DirtyMin = Mathf.Min(chunk.DirtyMin, quad);
            chunk.DirtyMax = Mathf.Max(chunk.DirtyMax, quad);
        }

        /// <summary>Collapses every quad whose centre lies inside the world-space bounds (the surface under it was destroyed).</summary>
        public int RemoveInside(Bounds worldBounds)
        {
            int removed = 0;
            var local = new Bounds(transform.InverseTransformPoint(worldBounds.center), worldBounds.size);
            for (int c = 0; c < chunks.Count; c++)
            {
                var chunk = chunks[c];
                if (!chunk.Bounds.Intersects(local)) continue;
                for (int q = 0; q < chunk.Count; q++)
                {
                    if (chunk.Radii[q] <= 0f || !local.Contains(chunk.Centers[q])) continue;
                    int v = q * 4;
                    for (int k = 0; k < 4; k++)
                    {
                        var vert = chunk.Vertices[v + k];
                        vert.Position = chunk.Centers[q];
                        vert.Color = new Color32(0, 0, 0, 0);
                        chunk.Vertices[v + k] = vert;
                    }
                    chunk.Radii[q] = 0f;
                    chunk.DirtyMin = Mathf.Min(chunk.DirtyMin, q);
                    chunk.DirtyMax = Mathf.Max(chunk.DirtyMax, q);
                    removed++;
                }
            }
            return removed;
        }

        Chunk GetOpenChunk(Vector3Int cell, out int index)
        {
            if (openChunkByCell.TryGetValue(cell, out index) && chunks[index].Count < quadsPerChunk) return chunks[index];
            var chunk = CreateChunk(cell);
            index = chunks.Count;
            chunks.Add(chunk);
            openChunkByCell[cell] = index;
            return chunk;
        }

        Chunk CreateChunk(Vector3Int cell)
        {
            if (sharedIndices == null || sharedIndices.Length != quadsPerChunk * 6)
            {
                sharedIndices = new ushort[quadsPerChunk * 6];
                for (int q = 0; q < quadsPerChunk; q++)
                {
                    int v = q * 4, i = q * 6;
                    sharedIndices[i + 0] = (ushort)(v + 0);
                    sharedIndices[i + 1] = (ushort)(v + 1);
                    sharedIndices[i + 2] = (ushort)(v + 2);
                    sharedIndices[i + 3] = (ushort)(v + 0);
                    sharedIndices[i + 4] = (ushort)(v + 2);
                    sharedIndices[i + 5] = (ushort)(v + 3);
                }
            }

            var mesh = new Mesh { name = $"Decals {cell}" };
            mesh.MarkDynamic();
            int vertexCount = quadsPerChunk * 4;
            mesh.SetVertexBufferParams(vertexCount, Layout);
            mesh.SetIndexBufferParams(quadsPerChunk * 6, IndexFormat.UInt16);
            mesh.SetIndexBufferData(sharedIndices, 0, 0, sharedIndices.Length, UploadFlags);
            var bounds = new Bounds((Vector3)cell * cellSize + Vector3.one * cellSize * 0.5f, Vector3.one * (cellSize + 4f));
            bounds.center = transform.InverseTransformPoint(bounds.center);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, 0, MeshTopology.Triangles) { bounds = bounds, vertexCount = vertexCount }, UploadFlags);
            mesh.bounds = bounds;

            var go = new GameObject(mesh.name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = receiveShadows;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            renderer.allowOcclusionWhenDynamic = false;

            return new Chunk
            {
                Mesh = mesh,
                GameObject = go,
                Vertices = new NativeArray<DecalVertex>(vertexCount, Allocator.Persistent, NativeArrayOptions.ClearMemory),
                Centers = new Vector3[quadsPerChunk],
                Radii = new float[quadsPerChunk],
                Bounds = bounds,
                Cell = cell,
            };
        }

        void LateUpdate()
        {
            foreach (var chunk in chunks)
            {
                if (chunk.DirtyMax >= 0)
                {
                    int start = chunk.DirtyMin * 4;
                    int count = (chunk.DirtyMax - chunk.DirtyMin + 1) * 4;
                    chunk.Mesh.SetVertexBufferData(chunk.Vertices, start, start, count, 0, UploadFlags);
                    chunk.DirtyMin = int.MaxValue;
                    chunk.DirtyMax = -1;
                }
                if (chunk.CountChanged)
                {
                    chunk.CountChanged = false;
                    chunk.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, chunk.Count * 6, MeshTopology.Triangles)
                    {
                        bounds = chunk.Bounds,
                        firstVertex = 0,
                        vertexCount = chunk.Count * 4,
                    }, UploadFlags);
                }
            }
        }

        void OnDestroy()
        {
            foreach (var chunk in chunks)
            {
                if (chunk.Vertices.IsCreated) chunk.Vertices.Dispose();
                if (chunk.Mesh != null) Destroy(chunk.Mesh);
            }
            chunks.Clear();
        }
    }
}
