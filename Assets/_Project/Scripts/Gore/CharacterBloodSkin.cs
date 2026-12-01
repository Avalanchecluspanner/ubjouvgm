using System.Collections.Generic;
using UnityEngine;

namespace Game.Gore
{
    /// <summary>
    /// Blood on a character's own model. Works on any skinned mesh without extra art: each mesh gets its rest-pose
    /// vertex positions copied into UV3, so the "Game/Character" shader can paint wounds that stay glued to the
    /// skin while it animates, spread over time and run downward as they bleed.
    /// Added automatically to anything that takes damage; identical for the player and NPCs.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterBloodSkin : MonoBehaviour
    {
        public const int MaxWounds = 16;
        const string ShaderName = "Game/Character";

        static readonly int WoundPosId = Shader.PropertyToID("_WoundPos");
        static readonly int WoundDataId = Shader.PropertyToID("_WoundData");
        static readonly int WoundDownId = Shader.PropertyToID("_WoundDown");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Dictionary<Mesh, Mesh> s_bakedMeshes = new Dictionary<Mesh, Mesh>();
        static readonly Dictionary<Material, Material> s_convertedMaterials = new Dictionary<Material, Material>();
        static readonly string[] SkinHints = { "skin", "body", "head", "face", "arm", "leg", "torso", "hand", "flesh" };

        sealed class RendererState
        {
            public SkinnedMeshRenderer Renderer;
            public Dictionary<Transform, int> BoneIndex;
            public Matrix4x4[] BoneToMesh;
            public readonly Vector4[] Positions = new Vector4[MaxWounds];
            public readonly Vector4[] Data = new Vector4[MaxWounds];
            public MaterialPropertyBlock Block;
        }

        struct Wound
        {
            public Transform Bone;
            public Vector3 LocalPoint;
            public float Radius;
            public float SpawnTime;
            public bool Used;
        }

        [Tooltip("Game/Character. Assigned by the prefab builder so the shader is included in player builds.")]
        [SerializeField] Shader characterShader;
        [Tooltip("How far a bleeding wound runs down the body, in metres.")]
        [SerializeField] float maxDripLength = 0.45f;
        [Tooltip("Metres per second.")]
        [SerializeField] float dripSpeed = 0.03f;

        readonly List<RendererState> _renderers = new List<RendererState>();
        readonly Wound[] _wounds = new Wound[MaxWounds];
        bool _initialized;

        public int WoundCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxWounds; i++) if (_wounds[i].Used) count++;
                return count;
            }
        }

        public void SetShader(Shader shader) => characterShader = shader;

        void Awake() => Initialize();

        void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            var shader = characterShader != null ? characterShader : Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"Shader '{ShaderName}' not found; blood will not appear on character models.", this);
                return;
            }

            foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                if (mesh == null) continue;
                if (!mesh.isReadable)
                {
                    Debug.LogWarning($"{mesh.name}: enable Read/Write on the model import settings so blood can be painted on it.", renderer);
                    continue;
                }

                renderer.sharedMesh = GetBakedMesh(mesh);

                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = Convert(materials[i], shader);
                renderer.sharedMaterials = materials;

                var bones = renderer.bones;
                var bindposes = mesh.bindposes;
                var state = new RendererState
                {
                    Renderer = renderer,
                    BoneIndex = new Dictionary<Transform, int>(bones.Length),
                    BoneToMesh = new Matrix4x4[bindposes.Length],
                    Block = new MaterialPropertyBlock(),
                };
                for (int i = 0; i < bones.Length && i < bindposes.Length; i++)
                {
                    if (bones[i] != null) state.BoneIndex[bones[i]] = i;
                    // bindpose maps mesh space to bone space at rest; the inverse brings a bone-local point back.
                    state.BoneToMesh[i] = bindposes[i].inverse;
                }

                renderer.GetPropertyBlock(state.Block);
                // Rest-pose "down", so drips run toward the feet whatever the mesh's import orientation is.
                // w carries the edge-noise frequency converted from metres to the mesh's own units.
                Vector3 down = renderer.transform.InverseTransformDirection(-transform.up).normalized;
                float metresPerUnit = Mathf.Max(1e-4f, Mathf.Abs(renderer.transform.lossyScale.x));
                state.Block.SetVector(WoundDownId, new Vector4(down.x, down.y, down.z, 55f * metresPerUnit));
                state.Block.SetVectorArray(WoundPosId, state.Positions);
                state.Block.SetVectorArray(WoundDataId, state.Data);
                renderer.SetPropertyBlock(state.Block);
                _renderers.Add(state);
            }
        }

        static Mesh GetBakedMesh(Mesh source)
        {
            if (s_bakedMeshes.TryGetValue(source, out var baked) && baked != null) return baked;
            baked = Instantiate(source);
            baked.name = source.name + " (blood)";
            var vertices = new List<Vector3>(source.vertexCount);
            source.GetVertices(vertices);
            baked.SetUVs(3, vertices);
            s_bakedMeshes[source] = baked;
            return baked;
        }

        static Material Convert(Material source, Shader shader)
        {
            if (source == null || source.shader == shader) return source;
            // Alpha-tested and transparent materials (hair cards, lashes) keep their own shader.
            if (source.renderQueue >= 2450) return source;
            if (s_convertedMaterials.TryGetValue(source, out var converted) && converted != null) return converted;

            converted = new Material(source) { name = source.name + " (blood)" };
            converted.shader = shader;
            // Materials from non-URP shaders keep their albedo under the older property name.
            if (converted.GetTexture(BaseMapId) == null && source.HasProperty(MainTexId))
            {
                converted.SetTexture(BaseMapId, source.GetTexture(MainTexId));
                if (source.HasProperty(ColorId)) converted.SetColor(BaseColorId, source.GetColor(ColorId));
            }
            bool hasMetallicMap = source.HasProperty("_MetallicGlossMap") && source.GetTexture("_MetallicGlossMap") != null;
            converted.SetFloat("_UseMetallicMap", hasMetallicMap ? 1f : 0f);
            converted.SetFloat("_SSSStrength", LooksLikeSkin(source.name) ? 1f : 0f);
            s_convertedMaterials[source] = converted;
            return converted;
        }

        static bool LooksLikeSkin(string materialName)
        {
            string lower = materialName.ToLowerInvariant();
            for (int i = 0; i < SkinHints.Length; i++)
                if (lower.Contains(SkinHints[i])) return true;
            return false;
        }

        /// <param name="bone">Bone the hit landed on (the HitZone transform).</param>
        /// <param name="radius">Initial stain radius in metres; it spreads to about 1.6x.</param>
        /// <param name="bleeds">Runs down the body over time when true; a static splash when false.</param>
        public void AddWound(Transform bone, Vector3 worldPoint, float radius, bool bleeds = true, float intensity = 1f)
        {
            Initialize();
            if (bone == null || _renderers.Count == 0) return;
            Vector3 local = bone.InverseTransformPoint(worldPoint);

            // A second hit next to an existing wound makes that wound bigger and fresh instead of using a slot.
            int slot = -1, oldest = 0;
            float oldestTime = float.MaxValue;
            for (int i = 0; i < MaxWounds; i++)
            {
                if (!_wounds[i].Used) { if (slot < 0) slot = i; continue; }
                if (_wounds[i].SpawnTime < oldestTime) { oldestTime = _wounds[i].SpawnTime; oldest = i; }
                if (_wounds[i].Bone != bone) continue;
                float reach = Mathf.Max(_wounds[i].Radius, radius) * 0.6f / Mathf.Max(1e-4f, Mathf.Abs(bone.lossyScale.x));
                if ((_wounds[i].LocalPoint - local).sqrMagnitude > reach * reach) continue;
                radius = Mathf.Min(Mathf.Max(_wounds[i].Radius, radius) * 1.3f, 0.3f);
                slot = i;
                break;
            }
            if (slot < 0) slot = oldest;

            _wounds[slot] = new Wound { Bone = bone, LocalPoint = local, Radius = radius, SpawnTime = Time.time, Used = true };

            for (int r = 0; r < _renderers.Count; r++)
            {
                var state = _renderers[r];
                if (state.Renderer == null) continue;
                if (!TryGetRestPosition(state, bone, worldPoint, out Vector3 rest)) continue;

                // Radius is authored in metres; the shader works in the mesh's rest space.
                float meshScale = Mathf.Max(1e-4f, Mathf.Abs(state.Renderer.transform.lossyScale.x));
                state.Positions[slot] = new Vector4(rest.x, rest.y, rest.z, radius / meshScale);
                state.Data[slot] = new Vector4(Time.time, bleeds ? dripSpeed / meshScale : 0f, intensity, maxDripLength / meshScale);
                state.Block.SetVectorArray(WoundPosId, state.Positions);
                state.Block.SetVectorArray(WoundDataId, state.Data);
                state.Renderer.SetPropertyBlock(state.Block);
            }
        }

        static bool TryGetRestPosition(RendererState state, Transform bone, Vector3 worldPoint, out Vector3 rest)
        {
            // Clothing meshes may not be skinned to every bone: walk up to the nearest one they do use.
            for (var b = bone; b != null; b = b.parent)
            {
                if (!state.BoneIndex.TryGetValue(b, out int index)) continue;
                rest = state.BoneToMesh[index].MultiplyPoint3x4(b.InverseTransformPoint(worldPoint));
                return true;
            }
            rest = default;
            return false;
        }

        /// <summary>Wash the character clean (respawn, pooling).</summary>
        public void Clear()
        {
            for (int i = 0; i < MaxWounds; i++) _wounds[i] = default;
            for (int r = 0; r < _renderers.Count; r++)
            {
                var state = _renderers[r];
                if (state.Renderer == null) continue;
                System.Array.Clear(state.Positions, 0, MaxWounds);
                System.Array.Clear(state.Data, 0, MaxWounds);
                state.Block.SetVectorArray(WoundPosId, state.Positions);
                state.Block.SetVectorArray(WoundDataId, state.Data);
                state.Renderer.SetPropertyBlock(state.Block);
            }
        }
    }
}
