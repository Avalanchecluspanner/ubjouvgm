using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Characters
{
    /// <summary>
    /// Hides the player's own head from the first-person camera without losing its shadow: head, hair, eye and
    /// lash materials are swapped for a shadow-only material. Models without separate head materials fall back to
    /// shrinking the head bone between animation and rendering (restored after every frame, so physics never sees it).
    /// </summary>
    public sealed class FirstPersonBodyView : MonoBehaviour
    {
        static readonly string[] HeadHints = { "head", "hair", "opacity", "eye", "lash", "brow", "teeth", "tongue", "face", "helmet", "hat", "cap", "glasses" };

        [SerializeField] Shader shadowOnlyShader;

        struct Swap
        {
            public Renderer Renderer;
            public int Index;
            public Material Original;
        }

        readonly List<Swap> _swaps = new List<Swap>();
        Material _shadowOnly;
        Transform _headBone;
        Vector3 _headScale;
        bool _shrinkBone;
        bool _hidden;
        bool _scanned;
        bool _restorePending;

        public bool HeadHidden => _hidden;

        public void Configure(Shader shadowOnly) => shadowOnlyShader = shadowOnly;

        void Start() => Scan();

        void OnDisable()
        {
            SetHeadVisible(true);
            RenderPipelineManager.endContextRendering -= OnEndRendering;
        }

        void Scan()
        {
            if (_scanned) return;
            _scanned = true;
            var shader = shadowOnlyShader != null ? shadowOnlyShader : Shader.Find("Game/Shadow Only");
            if (shader != null) _shadowOnly = new Material(shader) { name = "First Person Head (shadow only)" };

            foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null && IsHeadMaterial(materials[i].name))
                        _swaps.Add(new Swap { Renderer = renderer, Index = i });
            }

            var animator = GetComponentInChildren<Animator>();
            _headBone = animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            _shrinkBone = _swaps.Count == 0 || _shadowOnly == null;
            if (_headBone != null) _headScale = _headBone.localScale;
        }

        static bool IsHeadMaterial(string materialName)
        {
            string lower = materialName.ToLowerInvariant();
            foreach (var hint in HeadHints)
                if (lower.Contains(hint)) return true;
            return false;
        }

        public void SetHeadVisible(bool visible)
        {
            Scan();
            if (_hidden == !visible) return;
            _hidden = !visible;

            if (_shrinkBone)
            {
                if (_hidden) RenderPipelineManager.endContextRendering += OnEndRendering;
                else
                {
                    RenderPipelineManager.endContextRendering -= OnEndRendering;
                    RestoreBone();
                }
                return;
            }

            for (int i = 0; i < _swaps.Count; i++)
            {
                var swap = _swaps[i];
                if (swap.Renderer == null) continue;
                var materials = swap.Renderer.sharedMaterials;
                if (_hidden)
                {
                    // Re-read the current material: blood-skin conversion may have replaced it since the scan.
                    swap.Original = materials[swap.Index];
                    materials[swap.Index] = _shadowOnly;
                }
                else if (swap.Original != null)
                {
                    materials[swap.Index] = swap.Original;
                }
                swap.Renderer.sharedMaterials = materials;
                _swaps[i] = swap;
            }
        }

        void LateUpdate()
        {
            if (!_hidden || !_shrinkBone || _headBone == null) return;
            // After animation and IK, before skinning: the head mesh collapses for this frame only.
            _headBone.localScale = _headScale * 0.001f;
            _restorePending = true;
        }

        void OnEndRendering(ScriptableRenderContext context, List<Camera> cameras) => RestoreBone();

        void RestoreBone()
        {
            if (!_restorePending || _headBone == null) return;
            _headBone.localScale = _headScale;
            _restorePending = false;
        }
    }
}
