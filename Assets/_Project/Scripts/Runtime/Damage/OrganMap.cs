using System.Collections.Generic;
using Carl.Body;
using Carl.Core;
using UnityEngine;

namespace Carl.Damage
{
    /// <summary>
    /// Runtime organ geometry for one character, resolved from <see cref="Organs"/> against the character's fitted body shapes.
    /// Organs are analytic ellipsoids and vessel capsules in bone-local space, so hit tests follow the animated or ragdolled body.
    /// </summary>
    public sealed class OrganMap
    {
        public struct Geometry
        {
            public Organ Organ;
            public Transform Bone;
            public OrganGeometry Kind;
            public Vector3 Center;
            public Quaternion Rotation;
            public Vector3 Radii;
            public Vector3 P0, P1;
            public float Radius;
        }

        readonly Geometry[] organs;

        public OrganMap(CarlRig rig)
        {
            var list = new List<Geometry>(Organs.Count);
            float scale = rig.Scale;
            for (int i = 0; i < Organs.Count; i++)
            {
                var def = Organs.Get((Organ)i);
                var partInfo = BodyParts.Get(def.Part);
                var bone = rig[partInfo.Bone];
                if (bone == null) continue;
                if (!rig.TryGetShape(def.Part, out var shape)) shape = FallbackShape(rig, partInfo);
                var g = new Geometry { Organ = def.Organ, Bone = bone, Kind = def.Geometry, Rotation = shape.localRotation };

                switch (shape.kind)
                {
                    case ShapeKind.Box:
                    {
                        Vector3 half = shape.size * 0.5f;
                        if (def.Geometry == OrganGeometry.Ellipsoid)
                        {
                            g.Center = shape.localPosition + shape.localRotation * Vector3.Scale(def.Center, half);
                            g.Radii = def.Radii * scale;
                        }
                        else
                        {
                            g.P0 = shape.localPosition + shape.localRotation * Vector3.Scale(new Vector3(def.Center.x, def.Y0, def.Center.z), half);
                            g.P1 = shape.localPosition + shape.localRotation * Vector3.Scale(new Vector3(def.Center.x, def.Y1, def.Center.z), half);
                            g.Radius = def.Radii.x * scale;
                        }
                        break;
                    }
                    case ShapeKind.Sphere:
                    {
                        float r = shape.size.x;
                        g.Center = shape.localPosition + def.Center * r;
                        g.Radii = def.Radii * scale;
                        g.Rotation = Quaternion.identity;
                        if (def.Geometry == OrganGeometry.Vessel)
                        {
                            g.P0 = g.Center + Vector3.down * r * 0.3f;
                            g.P1 = g.Center + Vector3.up * r * 0.3f;
                            g.Radius = def.Radii.x * scale;
                        }
                        break;
                    }
                    default:
                    {
                        // Segment from this joint to the end joint, in bone-local space (bones have identity bind rotation).
                        Vector3 start = Vector3.zero;
                        Vector3 end = rig.BindPosition(partInfo.EndBone) - rig.BindPosition(partInfo.Bone);
                        Vector3 dir = end.sqrMagnitude > 1e-6f ? end.normalized : Vector3.up;
                        Vector3 lateral;
                        if (partInfo.Side == Side.Left) lateral = Vector3.right;       // medial for left limbs
                        else if (partInfo.Side == Side.Right) lateral = Vector3.left;  // medial for right limbs
                        else lateral = Vector3.right;                                  // neck: signed lateral
                        lateral = Vector3.ProjectOnPlane(lateral, dir).normalized;
                        Vector3 anterior = Vector3.ProjectOnPlane(Vector3.forward, dir).normalized;
                        Vector3 offset = lateral * def.Center.x * scale + anterior * def.Center.z * scale;
                        if (def.Geometry == OrganGeometry.Vessel)
                        {
                            g.P0 = Vector3.Lerp(start, end, def.Y0) + offset;
                            g.P1 = Vector3.Lerp(start, end, def.Y1) + offset;
                            g.Radius = def.Radii.x * scale;
                        }
                        else
                        {
                            g.Center = Vector3.Lerp(start, end, 0.5f) + offset;
                            g.Radii = def.Radii * scale;
                            g.Rotation = Quaternion.identity;
                        }
                        break;
                    }
                }
                list.Add(g);
            }
            organs = list.ToArray();
        }

        static BodyShape FallbackShape(CarlRig rig, BodyPartInfo info)
        {
            float s = rig.Scale;
            Vector3 a = rig.BindPosition(info.Bone);
            Vector3 b = rig.BindPosition(info.EndBone);
            switch (info.Shape)
            {
                case ShapeKind.Sphere:
                    return new BodyShape { part = info.Part, kind = ShapeKind.Sphere, localPosition = new Vector3(0f, 0.07f * s, 0.02f * s), localRotation = Quaternion.identity, size = new Vector3(0.105f * s, 0f, 0f) };
                case ShapeKind.Box:
                    return new BodyShape { part = info.Part, kind = ShapeKind.Box, localPosition = (b - a) * 0.5f, localRotation = Quaternion.identity, size = new Vector3(0.32f * s, Mathf.Max(0.08f, Vector3.Distance(a, b)), 0.22f * s) };
                default:
                    return new BodyShape { part = info.Part, kind = ShapeKind.Capsule, localPosition = (b - a) * 0.5f, localRotation = Quaternion.identity, size = new Vector3(BodyParts.DefaultRadius(info.Part) * s, Vector3.Distance(a, b), 0f) };
            }
        }

        public int Count => organs.Length;
        public Geometry this[int index] => organs[index];

        /// <summary>World-space centre of an organ (for effects such as coughing blood or the debug overlay).</summary>
        public bool TryGetWorldCenter(Organ organ, out Vector3 position)
        {
            foreach (var g in organs)
            {
                if (g.Organ != organ) continue;
                position = g.Kind == OrganGeometry.Vessel ? g.Bone.TransformPoint((g.P0 + g.P1) * 0.5f) : g.Bone.TransformPoint(g.Center);
                return true;
            }
            position = default;
            return false;
        }

        /// <summary>Organs crossed by the world-space segment (bullet path inside the body). Results are ordered along the path.</summary>
        public void Intersect(Vector3 worldFrom, Vector3 worldTo, float bulletRadius, List<Organ> results)
        {
            results.Clear();
            for (int i = 0; i < organs.Length; i++)
            {
                var g = organs[i];
                if (g.Bone == null) continue;
                Vector3 a = g.Bone.InverseTransformPoint(worldFrom);
                Vector3 b = g.Bone.InverseTransformPoint(worldTo);
                bool hit;
                if (g.Kind == OrganGeometry.Ellipsoid)
                {
                    Quaternion inv = Quaternion.Inverse(g.Rotation);
                    Vector3 la = inv * (a - g.Center);
                    Vector3 lb = inv * (b - g.Center);
                    Vector3 r = g.Radii + Vector3.one * bulletRadius;
                    hit = MathUtil.SegmentEllipsoid(la, lb, r, out _, out _);
                }
                else
                {
                    float rr = g.Radius + bulletRadius;
                    hit = MathUtil.SegmentSegmentDistanceSq(a, b, g.P0, g.P1, out _, out _) <= rr * rr;
                }
                if (hit) results.Add(g.Organ);
            }
            if (results.Count > 1)
            {
                Vector3 from = worldFrom;
                var self = this;
                results.Sort((x, y) =>
                {
                    self.TryGetWorldCenter(x, out var px);
                    self.TryGetWorldCenter(y, out var py);
                    return (px - from).sqrMagnitude.CompareTo((py - from).sqrMagnitude);
                });
            }
        }

        /// <summary>True if the segment passes close to the bone axis of a limb (used for fractures).</summary>
        public static bool HitsBoneAxis(CarlRig rig, BodyPart part, Vector3 worldFrom, Vector3 worldTo, float threshold)
        {
            var info = BodyParts.Get(part);
            var bone = rig[info.Bone];
            var end = rig[info.EndBone];
            if (bone == null || end == null || bone == end) return false;
            return MathUtil.SegmentSegmentDistanceSq(worldFrom, worldTo, bone.position, end.position, out _, out _) <= threshold * threshold;
        }
    }
}
