using System.Collections.Generic;
using Carl.Body;
using UnityEngine;
using UnityEngine.Rendering;

namespace Carl.Gore
{
    /// <summary>
    /// Persistent blood on a character's skin and clothes. Each material slot gets a mask texture in UV space; hits are painted
    /// by rasterising the skinned mesh in UV space and writing blood where the surface lies near the wound (with downward
    /// runs). The character shader blends wet blood in from the mask.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BloodSkin : MonoBehaviour
    {
        static readonly int BloodMaskId = Shader.PropertyToID("_BloodMask");
        static readonly int HitPosId = Shader.PropertyToID("_HitPos");
        static readonly int HitDirId = Shader.PropertyToID("_HitDir");
        static readonly int RadiusId = Shader.PropertyToID("_Radius");
        static readonly int StrengthId = Shader.PropertyToID("_Strength");
        static readonly int DripId = Shader.PropertyToID("_Drip");
        static readonly int SeedId = Shader.PropertyToID("_Seed");

        [SerializeField] int maskResolution = 512;

        sealed class Slot
        {
            public Renderer Renderer;
            public int SubMesh;
            public RenderTexture Mask;
        }

        readonly List<Slot> slots = new List<Slot>();
        CommandBuffer commands;
        MaterialPropertyBlock block;
        Material paint;
        float coverage;

        /// <summary>Rough fraction of the body painted (for HUD/statistics).</summary>
        public float Coverage => coverage;

        void Start()
        {
            var rig = GetComponent<CarlRig>();
            var renderers = new List<Renderer>();
            if (rig != null) foreach (var r in rig.Renderers) if (r != null) renderers.Add(r);
            foreach (var extra in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (!renderers.Contains(extra)) renderers.Add(extra);

            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8) ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
            block = new MaterialPropertyBlock();
            foreach (var r in renderers)
            {
                var mats = r.sharedMaterials;
                for (int s = 0; s < mats.Length; s++)
                {
                    var rt = new RenderTexture(maskResolution, maskResolution, 0, format, RenderTextureReadWrite.Linear)
                    {
                        name = $"{name} blood {s}",
                        wrapMode = TextureWrapMode.Clamp,
                        filterMode = FilterMode.Bilinear,
                        useMipMap = false,
                    };
                    rt.Create();
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    GL.Clear(false, true, Color.clear);
                    RenderTexture.active = prev;
                    slots.Add(new Slot { Renderer = r, SubMesh = s, Mask = rt });
                    r.GetPropertyBlock(block, s);
                    block.SetTexture(BloodMaskId, rt);
                    r.SetPropertyBlock(block, s);
                }
            }
            commands = new CommandBuffer { name = "Blood skin paint" };
        }

        Material PaintMaterial
        {
            get
            {
                if (paint != null) return paint;
                if (BloodSystem.Instance != null && BloodSystem.Instance.PaintMaterial != null) paint = BloodSystem.Instance.PaintMaterial;
                else
                {
                    var shader = Shader.Find("Hidden/Carl/BloodPaint");
                    if (shader != null) paint = new Material(shader);
                }
                return paint;
            }
        }

        /// <summary>Paints blood around a world point. <paramref name="drip"/> is the length (m) of the downward run.</summary>
        public void Paint(Vector3 worldPoint, Vector3 direction, float radius, float strength, float drip)
        {
            var mat = PaintMaterial;
            if (mat == null || slots.Count == 0 || commands == null) return;
            commands.Clear();
            commands.SetGlobalVector(HitPosId, worldPoint);
            commands.SetGlobalVector(HitDirId, direction);
            commands.SetGlobalFloat(RadiusId, radius);
            commands.SetGlobalFloat(StrengthId, strength);
            commands.SetGlobalFloat(DripId, drip);
            commands.SetGlobalFloat(SeedId, Random.value * 100f);
            foreach (var slot in slots)
            {
                if (slot.Renderer == null || !slot.Renderer.enabled && slot.Renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly) continue;
                commands.SetRenderTarget(slot.Mask);
                commands.DrawRenderer(slot.Renderer, mat, slot.SubMesh, 0);
            }
            Graphics.ExecuteCommandBuffer(commands);
            coverage = Mathf.Min(1f, coverage + radius * radius * 3f);
        }

        /// <summary>Soaks the whole body (explosions).</summary>
        public void PaintEverywhere(float strength)
        {
            var rig = GetComponent<CarlRig>();
            if (rig == null) return;
            foreach (CarlBone b in new[] { CarlBone.Head, CarlBone.Spine_03, CarlBone.Spine_02, CarlBone.Pelvis, CarlBone.Thigh_L, CarlBone.Thigh_R, CarlBone.LowerArm_L, CarlBone.LowerArm_R })
            {
                var t = rig[b];
                if (t != null) Paint(t.position + Random.insideUnitSphere * 0.08f, Vector3.down, 0.22f * rig.Scale, strength, 0.2f);
            }
        }

        /// <summary>Copies the masks onto another set of renderers (the first-person body shares the player's blood).</summary>
        public void ShareMasksWith(Renderer target, Renderer source)
        {
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var slot in slots)
            {
                if (slot.Renderer != source) continue;
                target.GetPropertyBlock(block, slot.SubMesh);
                block.SetTexture(BloodMaskId, slot.Mask);
                target.SetPropertyBlock(block, slot.SubMesh);
            }
        }

        void OnDestroy()
        {
            foreach (var slot in slots) if (slot.Mask != null) slot.Mask.Release();
            commands?.Release();
        }
    }
}
