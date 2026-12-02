using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoseStudio
{
    public static class PoseUtil
    {
        // Share of a skinned mesh's weight each of its bones carries, cached per mesh.
        static readonly Dictionary<int, float[]> boneShare = new Dictionary<int, float[]>();

        static float[] BoneShare(SkinnedMeshRenderer r)
        {
            Mesh m = r.sharedMesh;
            if (m == null) return null;
            float[] s;
            if (boneShare.TryGetValue(m.GetInstanceID(), out s) && s.Length == r.bones.Length) return s;
            s = new float[r.bones.Length];
            if (s.Length == 1) s[0] = 1f;
            else if (m.isReadable)
            {
                Unity.Collections.NativeArray<BoneWeight1> w = m.GetAllBoneWeights();
                float sum = 0f;
                for (int i = 0; i < w.Length; i++)
                    if (w[i].boneIndex < s.Length) { s[w[i].boneIndex] += w[i].weight; sum += w[i].weight; }
                if (sum > 0f) for (int i = 0; i < s.Length; i++) s[i] /= sum;
            }
            else s = null;
            boneShare[m.GetInstanceID()] = s;
            return s;
        }

        // The bone that alone carries a skinned mesh (95% of its weight or more), as long as no
        // other mesh moves with that bone or anything under it. Null keeps the mesh's own
        // object. `why` says what was done or why not, for the log.
        public static Transform DriverBone(GameObject avatar, SkinnedMeshRenderer r, out string why)
        {
            why = null;
            Transform[] bones = r.bones;
            if (bones == null || bones.Length == 0) return null;      // unskinned: its object works
            float[] s = BoneShare(r);
            if (s == null) { why = "follows bones that could not be read, so it cannot be moved or sized"; return null; }
            int best = -1;
            for (int i = 0; i < s.Length; i++) if (bones[i] != null && (best < 0 || s[i] > s[best])) best = i;
            if (best < 0 || s[best] < 0.95f)
            { why = "is carried by several bones, so it cannot be moved or sized here; target its bones instead"; return null; }
            Transform b = bones[best];

            SkinnedMeshRenderer[] all = avatar != null ? avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true) : new SkinnedMeshRenderer[0];
            for (int k = 0; k < all.Length; k++)
            {
                SkinnedMeshRenderer o = all[k];
                if (o == null || o == r || o.sharedMesh == null) continue;
                Transform[] ob = o.bones;
                float[] os = null;
                for (int i = 0; i < ob.Length; i++)
                {
                    if (ob[i] == null || !(ob[i] == b || ob[i].IsChildOf(b))) continue;
                    if (os == null) os = BoneShare(o);
                    if (os == null || os[i] > 0.001f)
                    {
                        why = "shares its bone '" + b.name + "' with '" + o.name + "', so it cannot be moved or sized on its own; target the bone instead";
                        return null;
                    }
                }
            }
            why = "moves and sizes through its bone '" + b.name + "'";
            return b;
        }

        // Resolve a bone by Unity humanoid enum name first (e.g. "Head", "Hips"), then
        // fall back to a case-insensitive transform-name search over the avatar.
        public static Transform Find(Transform root, Animator anim, string name)
        {
            if (string.IsNullOrEmpty(name) || root == null) return null;

            if (anim != null && anim.isHuman)
            {
                HumanBodyBones hb;
                if (Enum.TryParse(name, true, out hb) && hb != HumanBodyBones.LastBone)
                {
                    Transform t = anim.GetBoneTransform(hb);
                    if (t != null) return t;
                }
            }

            return FindRecursive(root, name.ToLowerInvariant());
        }

        static Transform FindRecursive(Transform t, string lowerName)
        {
            if (t.name.ToLowerInvariant() == lowerName) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform r = FindRecursive(t.GetChild(i), lowerName);
                if (r != null) return r;
            }
            return null;
        }

        public static Vector3 ToVector3(float[] a, Vector3 fallback)
        {
            if (a == null || a.Length < 3) return fallback;
            return new Vector3(a[0], a[1], a[2]);
        }

        // Find a SkinnedMeshRenderer by name. If meshName is empty, returns the first
        // renderer that owns the given blendshape (or null).
        public static SkinnedMeshRenderer FindRenderer(GameObject avatar, string meshName, string shape)
        {
            if (avatar == null) return null;
            SkinnedMeshRenderer[] rends = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true);

            if (!string.IsNullOrEmpty(meshName))
            {
                string lower = meshName.ToLowerInvariant();
                for (int i = 0; i < rends.Length; i++)
                    if (rends[i] != null && rends[i].name.ToLowerInvariant() == lower)
                        return rends[i];
                if (string.IsNullOrEmpty(shape)) return null;

                // The named mesh is not on THIS avatar (an animation made on a model whose face
                // mesh was "Face" playing on one where it is "Head Face"). Use a mesh that has the
                // shape, preferring one whose name contains the wanted name, so face shapes land
                // on the face rather than on a tongue or hair mesh that shares the shape names.
                SkinnedMeshRenderer any = null;
                for (int i = 0; i < rends.Length; i++)
                {
                    SkinnedMeshRenderer r = rends[i];
                    if (r == null || r.sharedMesh == null || r.sharedMesh.GetBlendShapeIndex(shape) < 0) continue;
                    if (r.name.ToLowerInvariant().Contains(lower)) return r;
                    if (any == null) any = r;
                }
                return any;
            }

            if (!string.IsNullOrEmpty(shape))
                for (int i = 0; i < rends.Length; i++)
                {
                    SkinnedMeshRenderer r = rends[i];
                    if (r != null && r.sharedMesh != null &&
                        r.sharedMesh.GetBlendShapeIndex(shape) >= 0)
                        return r;
                }

            return null;
        }

        // The shipped bundle still has long dashes in some headings; show them as ": ".
        public static void CleanDashes(GameObject root)
        {
            if (root == null) return;
            UnityEngine.UI.Text[] texts = root.GetComponentsInChildren<UnityEngine.UI.Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                string s = texts[i].text;
                if (string.IsNullOrEmpty(s) || s.IndexOf('\u2014') < 0) continue;
                texts[i].text = s.Replace(" \u2014 ", ": ").Replace("\u2014", "").Trim();
            }
        }

        // Unity's dropdown list scrolls ONE pixel per mouse-wheel notch by default, which crawls
        // through a long item list. Give every dropdown under `root` a sensible speed.
        public static void FastDropdownScroll(GameObject root, float pixelsPerNotch)
        {
            if (root == null) return;
            UnityEngine.UI.Dropdown[] dds = root.GetComponentsInChildren<UnityEngine.UI.Dropdown>(true);
            for (int i = 0; i < dds.Length; i++)
            {
                if (dds[i] == null || dds[i].template == null) continue;
                UnityEngine.UI.ScrollRect sr = dds[i].template.GetComponent<UnityEngine.UI.ScrollRect>();
                if (sr != null) sr.scrollSensitivity = pixelsPerNotch;
            }
        }

        public static List<SkinnedMeshRenderer> Renderers(GameObject avatar)
        {
            List<SkinnedMeshRenderer> list = new List<SkinnedMeshRenderer>();
            if (avatar == null) return list;
            SkinnedMeshRenderer[] rends = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < rends.Length; i++)
                if (rends[i] != null && rends[i].sharedMesh != null &&
                    rends[i].sharedMesh.blendShapeCount > 0)
                    list.Add(rends[i]);
            return list;
        }

        // Every renderer GameObject transform on the avatar (skinned + static meshes).
        // Used to pick a mesh object to transform. Returned in hierarchy order, de-duped.
        public static List<Transform> MeshTransforms(GameObject avatar)
        {
            List<Transform> list = new List<Transform>();
            if (avatar == null) return list;
            Renderer[] rends = avatar.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                if (!(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
                if (!list.Contains(r.transform)) list.Add(r.transform);
            }
            return list;
        }

        // Find a mesh object's transform by GameObject name (case-insensitive).
        public static Transform FindMeshTransform(GameObject avatar, string name)
        {
            if (avatar == null || string.IsNullOrEmpty(name)) return null;
            string lower = name.ToLowerInvariant();
            Renderer[] rends = avatar.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                if (!(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
                if (r.name.ToLowerInvariant() == lower) return r.transform;
            }
            return null;
        }
    }
}
