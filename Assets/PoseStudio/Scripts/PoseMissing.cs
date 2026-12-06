using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoseStudio
{
    // Bones and blendshapes an item names but the bound model does not have (an animation made
    // on another model, a shared pose set). Each one can be swapped to something the model does
    // have, picked by hand or guessed by name (NameMatch). A swap renames the target and its
    // keyframe channels, and remembers the old name so it can be undone.
    public static class PoseMissing
    {
        public const float CAREFUL = 0.63f;
        public const float LOOSE = 0.45f;

        // Something on the model that a missing name can be swapped to.
        public class Choice
        {
            public bool bone;
            public string name;     // bone: humanoid name or transform name; blend: shape or clip
            public string mesh;     // blend: renderer name, or BlendTarget.VRM_CLIP for a clip
            public string label;
            public string key;      // what it is on the model, so one thing is not used twice
            public NameMatch.Parsed p, p2;
        }

        public class Entry
        {
            public BoneTarget bone;
            public BlendTarget blend;
            public string label;
            public NameMatch.Parsed p;
            public Choice best;
            public float score;
        }

        // ---------------- what the model has ----------------

        public static List<Choice> BoneChoices(GameObject av, Animator anim)
        {
            List<Choice> list = new List<Choice>();
            if (av == null) return list;
            Dictionary<Transform, string> human = new Dictionary<Transform, string>();
            if (anim != null && anim.isHuman)
            {
                for (int b = 0; b < (int)HumanBodyBones.LastBone; b++)
                {
                    Transform t = anim.GetBoneTransform((HumanBodyBones)b);
                    if (t != null && !human.ContainsKey(t)) human[t] = ((HumanBodyBones)b).ToString();
                }
                foreach (KeyValuePair<Transform, Transform> kv in AnimImport.ModelBonesOfControlRig(anim))
                    if (human.ContainsKey(kv.Key) && !human.ContainsKey(kv.Value)) human[kv.Value] = human[kv.Key];
            }
            HashSet<string> seenHuman = new HashSet<string>();
            foreach (Transform t in av.GetComponentsInChildren<Transform>(true))
            {
                if (t == av.transform) continue;
                if (t.childCount == 0 && t.GetComponent<Renderer>() != null) continue;   // a mesh object
                string hk;
                bool isHuman = human.TryGetValue(t, out hk);
                if (!isHuman && AnimImport.IsControlBone(t)) continue;
                if (isHuman && !seenHuman.Add(hk)) continue;                            // control bone + model bone
                Choice c = new Choice();
                c.bone = true;
                c.name = isHuman ? hk : t.name;
                c.label = isHuman && hk != t.name && !AnimImport.IsControlBone(t) ? hk + "  (" + t.name + ")" : c.name;
                c.key = isHuman ? "h:" + hk : "t:" + t.name.ToLowerInvariant();
                c.p = NameMatch.Parse(c.name, true);
                if (isHuman && !AnimImport.IsControlBone(t)) c.p2 = NameMatch.Parse(t.name, true);
                list.Add(c);
            }
            return list;
        }

        // The name a picked bone is stored under: its humanoid name when it has one.
        public static string BoneNameFor(Transform t, Animator anim)
        {
            if (t == null) return null;
            if (anim != null && anim.isHuman)
            {
                for (int b = 0; b < (int)HumanBodyBones.LastBone; b++)
                    if (anim.GetBoneTransform((HumanBodyBones)b) == t) return ((HumanBodyBones)b).ToString();
                foreach (KeyValuePair<Transform, Transform> kv in AnimImport.ModelBonesOfControlRig(anim))
                    if (kv.Value == t)
                        for (int b = 0; b < (int)HumanBodyBones.LastBone; b++)
                            if (anim.GetBoneTransform((HumanBodyBones)b) == kv.Key) return ((HumanBodyBones)b).ToString();
            }
            return t.name;
        }

        public static List<Choice> BlendChoices(GameObject av, List<string> clips)
        {
            List<Choice> list = new List<Choice>();
            if (clips != null)
                foreach (string clip in clips)
                {
                    Choice c = new Choice();
                    c.mesh = BlendTarget.VRM_CLIP; c.name = clip;
                    c.label = clip + "  (clip)";
                    c.key = "c:" + clip;
                    c.p = NameMatch.Parse(clip, false);
                    list.Add(c);
                }
            foreach (SkinnedMeshRenderer r in PoseUtil.Renderers(av))
            {
                int n = r.sharedMesh.blendShapeCount;
                for (int i = 0; i < n; i++)
                {
                    string s = r.sharedMesh.GetBlendShapeName(i);
                    Choice c = new Choice();
                    c.mesh = r.name; c.name = s;
                    c.label = s + "  (" + r.name + ")";
                    c.key = "s:" + r.GetInstanceID() + "#" + s;
                    c.p = NameMatch.Parse(s, false);
                    list.Add(c);
                }
            }
            return list;
        }

        // ---------------- what is missing ----------------

        // What a target is on the model (the same keys as the choices), or null when it is missing.
        public static string BoneKey(BoneTarget bt, GameObject av, Animator anim)
        {
            if (bt == null || string.IsNullOrEmpty(bt.bone) || av == null) return "";
            Transform t = PoseUtil.Find(av.transform, anim, bt.bone);
            if (t == null) return null;
            HumanBodyBones hb;
            if (anim != null && anim.isHuman && Enum.TryParse(bt.bone, true, out hb) && hb != HumanBodyBones.LastBone
                && anim.GetBoneTransform(hb) == t)
                return "h:" + hb;
            if (anim != null && anim.isHuman)
                for (int b = 0; b < (int)HumanBodyBones.LastBone; b++)
                    if (anim.GetBoneTransform((HumanBodyBones)b) == t) return "h:" + (HumanBodyBones)b;
            return "t:" + t.name.ToLowerInvariant();
        }

        public static string BlendKey(BlendTarget bt, GameObject av, HashSet<string> clips)
        {
            if (bt == null || string.IsNullOrEmpty(bt.shape) || bt.IsLook || av == null) return "";
            if (bt.IsClip) return clips != null && clips.Contains(bt.shape) ? "c:" + bt.shape : null;
            SkinnedMeshRenderer r = PoseUtil.FindRenderer(av, bt.mesh, bt.shape);
            if (r == null || r.sharedMesh == null || r.sharedMesh.GetBlendShapeIndex(bt.shape) < 0) return null;
            return "s:" + r.GetInstanceID() + "#" + bt.shape;
        }

        public static string BlendLabel(BlendTarget bt)
        {
            if (bt.IsClip) return bt.shape + "  (clip)";
            return string.IsNullOrEmpty(bt.mesh) ? bt.shape : bt.shape + "  (" + bt.mesh + ")";
        }

        // Every missing target of the item, and the keys of what its other targets already use.
        public static List<Entry> Find(PoseItem it, GameObject av, Animator anim, List<string> clips, HashSet<string> used)
        {
            List<Entry> list = new List<Entry>();
            if (it == null || av == null) return list;
            HashSet<string> clipSet = new HashSet<string>(clips ?? new List<string>());
            if (it.bones != null)
                foreach (BoneTarget bt in it.bones)
                {
                    string k = BoneKey(bt, av, anim);
                    if (k == null)
                    {
                        Entry e = new Entry();
                        e.bone = bt; e.label = bt.bone; e.p = NameMatch.Parse(bt.bone, true);
                        list.Add(e);
                    }
                    else if (k.Length > 0 && used != null) used.Add(k);
                }
            if (it.blendshapes != null)
                foreach (BlendTarget bt in it.blendshapes)
                {
                    string k = BlendKey(bt, av, clipSet);
                    if (k == null)
                    {
                        Entry e = new Entry();
                        e.blend = bt; e.label = BlendLabel(bt); e.p = NameMatch.Parse(bt.shape, false);
                        list.Add(e);
                    }
                    else if (k.Length > 0 && used != null) used.Add(k);
                }
            return list;
        }

        public static float Score(Entry e, Choice c)
        {
            float s = NameMatch.Score(e.p, c.p);
            if (c.p2 != null) s = Math.Max(s, NameMatch.Score(e.p, c.p2));
            // on a tie, a mesh shape for a mesh shape and a clip for a clip
            if (e.blend != null && (e.blend.IsClip != (c.mesh == BlendTarget.VRM_CLIP))) s -= 0.005f;
            return s;
        }

        // Fill in each entry's best guess among the choices nothing else uses yet.
        public static void Suggest(List<Entry> entries, List<Choice> bones, List<Choice> blends, HashSet<string> used)
        {
            foreach (Entry e in entries)
            {
                e.best = null; e.score = 0f;
                foreach (Choice c in e.bone != null ? bones : blends)
                {
                    if (used != null && used.Contains(c.key)) continue;
                    float s = Score(e, c);
                    if (s > e.score) { e.score = s; e.best = c; }
                }
            }
        }

        // ---------------- swapping ----------------

        public static bool Swap(PoseItem it, Entry e, Choice c, out string why)
        {
            if (e.bone != null) return SwapBone(it, e.bone, c.name, out why);
            return SwapBlend(it, e.blend, c.mesh, c.name, out why);
        }

        public static bool SwapBone(PoseItem it, BoneTarget bt, string name, out string why)
        {
            why = null;
            if (it == null || bt == null || string.IsNullOrEmpty(name)) { why = "nothing to swap"; return false; }
            string old = bt.bone;
            if (old == name) return true;
            if (it.bones != null)
                foreach (BoneTarget o in it.bones)
                    if (o != bt && string.Equals(o.bone, name, StringComparison.OrdinalIgnoreCase))
                    { why = "'" + name + "' is already used by this item"; return false; }
            RenameChannels(it, KeyChannels.BoneId(old), KeyChannels.BoneId(name));
            if (it.rigRef != null && it.rigRef.restRot != null)
            {
                float[] r;
                if (it.rigRef.restRot.TryGetValue(old, out r)) { it.rigRef.restRot.Remove(old); it.rigRef.restRot[name] = r; }
            }
            if (it.ikGoals != null)
                foreach (IKGoal g in it.ikGoals)
                {
                    if (g == null) continue;
                    if (g.upper == old) g.upper = name;
                    if (g.lower == old) g.lower = name;
                    if (g.end == old) g.end = name;
                    if (g.space == old) g.space = name;
                }
            if (string.IsNullOrEmpty(bt.was)) bt.was = old;
            else if (bt.was == name) bt.was = null;
            bt.bone = name;
            return true;
        }

        public static bool SwapBlend(PoseItem it, BlendTarget bt, string mesh, string shape, out string why)
        {
            why = null;
            if (it == null || bt == null || string.IsNullOrEmpty(shape)) { why = "nothing to swap"; return false; }
            mesh = mesh ?? "";
            if ((bt.mesh ?? "") == mesh && bt.shape == shape) return true;
            if (it.blendshapes != null)
                foreach (BlendTarget o in it.blendshapes)
                    if (o != bt && (o.mesh ?? "") == mesh && o.shape == shape)
                    { why = "'" + shape + "' is already used by this item"; return false; }
            RenameChannels(it, KeyChannels.BlendId(bt.mesh, bt.shape), KeyChannels.BlendId(mesh, shape));
            string now = mesh + "::" + shape;
            if (string.IsNullOrEmpty(bt.was)) bt.was = (bt.mesh ?? "") + "::" + bt.shape;
            else if (bt.was == now) bt.was = null;
            bt.mesh = mesh;
            bt.shape = shape;
            return true;
        }

        public static bool Undo(PoseItem it, BoneTarget bt, out string why)
        {
            why = null;
            if (bt == null || string.IsNullOrEmpty(bt.was)) { why = "nothing to undo"; return false; }
            return SwapBone(it, bt, bt.was, out why);
        }

        public static bool Undo(PoseItem it, BlendTarget bt, out string why)
        {
            why = null;
            if (bt == null || string.IsNullOrEmpty(bt.was)) { why = "nothing to undo"; return false; }
            int cut = bt.was.IndexOf("::", StringComparison.Ordinal);
            if (cut < 0) { why = "old name unreadable"; return false; }
            return SwapBlend(it, bt, bt.was.Substring(0, cut), bt.was.Substring(cut + 2), out why);
        }

        static void RenameChannels(PoseItem it, string from, string to)
        {
            if (it.keyframes == null || from == to) return;
            foreach (PoseKeyframe k in it.keyframes)
            {
                if (k == null || k.channels == null) continue;
                k.channels.RemoveAll(c => c != null && c.id == to);   // leftovers of a target long gone
                foreach (KeyframeChannel c in k.channels)
                    if (c != null && c.id == from) c.id = to;
            }
        }

        // Swap every missing name whose best guess scores at least `min`, best guesses first, each
        // model bone or shape used once. Returns how many were swapped; `done` gets "old -> new".
        public static int AutoMatch(PoseItem it, GameObject av, Animator anim, List<string> clips, float min, List<string> done)
        {
            HashSet<string> used = new HashSet<string>();
            List<Entry> entries = Find(it, av, anim, clips, used);
            if (entries.Count == 0) return 0;
            List<Choice> bones = null, blends = null;
            foreach (Entry e in entries)
            {
                if (e.bone != null && bones == null) bones = BoneChoices(av, anim);
                if (e.blend != null && blends == null) blends = BlendChoices(av, clips);
            }
            List<KeyValuePair<float, KeyValuePair<Entry, Choice>>> pairs = new List<KeyValuePair<float, KeyValuePair<Entry, Choice>>>();
            foreach (Entry e in entries)
                foreach (Choice c in e.bone != null ? bones : blends)
                {
                    if (used.Contains(c.key)) continue;
                    float s = Score(e, c);
                    if (s >= min) pairs.Add(new KeyValuePair<float, KeyValuePair<Entry, Choice>>(s, new KeyValuePair<Entry, Choice>(e, c)));
                }
            pairs.Sort((a, b) => b.Key.CompareTo(a.Key));
            HashSet<Entry> swapped = new HashSet<Entry>();
            int n = 0;
            foreach (var p in pairs)
            {
                Entry e = p.Value.Key; Choice c = p.Value.Value;
                if (swapped.Contains(e) || used.Contains(c.key)) continue;
                string was = e.label, why;
                if (!Swap(it, e, c, out why)) continue;
                swapped.Add(e); used.Add(c.key); n++;
                if (done != null) done.Add(was + " -> " + c.label + " (" + Mathf.RoundToInt(p.Key * 100f) + "%)");
            }
            return n;
        }
    }
}
