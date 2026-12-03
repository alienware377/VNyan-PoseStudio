using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PoseStudio
{
    // ---------------------------------------------------------------------------
    // Which node of an imported skeleton is which body bone, without any per-rig setup.
    //
    // 1. The avatar's own bone names (an FBX of the same model), including the model bones
    //    that sit under UniVRM 1.0's control rig.
    // 2. Name reading: "mixamorig:LeftForeArm", "DEF-forearm.L", "upperarm_l",
    //    "Bip01 L Forearm", "J_Bip_L_LowerArm", "lForearmBend" all read as the left lower arm.
    //    Side, body part and finger are read separately, so spellings combine freely.
    // 3. Shape: the spine is whatever chain joins the hips to the neck, the hips are where the
    //    legs and spine meet, fingers are counted along their chain, and missing limbs are
    //    found by following the skeleton when the names say nothing at all.
    // 4. Left and right are checked against where the bones really are.
    // ---------------------------------------------------------------------------
    public static partial class AnimImport
    {
        enum BPart { None, Hips, Spine, Neck, Head, Shoulder, UpperArm, LowerArm, Hand, UpperLeg, LowerLeg, LegEither, Foot, Toes,
                     Thumb, Index, Middle, Ring, Little, Eye, Jaw }

        static readonly HashSet<string> NOISE = new HashSet<string>(new string[] {
            "def", "deform", "org", "jnt", "joint", "j", "jt", "bip", "bip01", "bip001", "bip002", "valvebiped", "biped",
            "mixamorig", "c", "cc", "bn", "b", "bone", "sk", "skel", "rig", "armature", "drv", "base0", "bind", "the" });
        static readonly HashSet<string> SKIP = new HashSet<string>(new string[] {
            "end", "tip", "nub", "top", "twist", "roll", "ik", "pole", "target", "ctrl", "ctl", "control", "helper", "mch",
            "corrective", "fix", "null", "dummy", "socket", "prop", "weapon", "pv", "aim", "lookat" });

        static List<string> NameTokens(string raw)
        {
            string n = raw ?? "";
            int c = Math.Max(n.LastIndexOf(':'), n.LastIndexOf('|'));
            if (c >= 0 && c < n.Length - 1) n = n.Substring(c + 1);
            List<string> toks = new List<string>();
            StringBuilder cur = new StringBuilder();
            for (int i = 0; i < n.Length; i++)
            {
                char ch = n[i];
                if (!char.IsLetterOrDigit(ch)) { Flush(cur, toks); continue; }
                // camelCase: a capital after a small letter starts a word ("LeftForeArm", "HandL")
                if (char.IsUpper(ch) && i > 0 && char.IsLower(n[i - 1])) Flush(cur, toks);
                cur.Append(char.ToLowerInvariant(ch));
            }
            Flush(cur, toks);
            return toks;
        }

        static void Flush(StringBuilder b, List<string> l) { if (b.Length > 0) { l.Add(b.ToString()); b.Length = 0; } }

        static string Letters(string s)
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < s.Length; i++) if (char.IsLetter(s[i])) b.Append(s[i]);
            return b.ToString();
        }

        // Body part, side (-1 left, +1 right, 0 none) and, for "Finger<n>" names, which finger.
        static BPart GuessPart(string raw, out int side)
        {
            side = 0;
            List<string> toks = NameTokens(raw);
            List<string> keep = new List<string>();
            for (int i = 0; i < toks.Count; i++)
            {
                string t = toks[i];
                string tl = Letters(t);
                if (SKIP.Contains(tl)) return BPart.None;
                if (t == "l" || t == "left" || t == "lf" || t == "lft") { side = -1; continue; }
                if (t == "r" || t == "right" || t == "rt" || t == "rgt") { side = 1; continue; }
                if (NOISE.Contains(t)) continue;
                if (t.StartsWith("left", StringComparison.Ordinal) && t.Length > 4) { side = -1; t = t.Substring(4); }
                else if (t.StartsWith("right", StringComparison.Ordinal) && t.Length > 5) { side = 1; t = t.Substring(5); }
                keep.Add(t);
            }
            string core = string.Join("", keep.ToArray());
            BPart p = PartOfCore(core);
            if (p == BPart.None && side == 0 && core.Length > 1 && (core[0] == 'l' || core[0] == 'r'))
            {
                // glued side letter: "lShldrBend", "rForearm", "lThigh" (DAZ), "LHand"
                BPart q = PartOfCore(core.Substring(1));
                if (q != BPart.None && q != BPart.Hips && q != BPart.Spine && q != BPart.Neck && q != BPart.Head && q != BPart.Jaw)
                { side = core[0] == 'l' ? -1 : 1; p = q; }
            }
            return p;
        }

        static BPart PartOfCore(string core)
        {
            string w = Letters(core);
            if (w.Length == 0) return BPart.None;
            if (w.Contains("brow") || w.Contains("lid") || w.Contains("lash") || w.Contains("forehead") || w.Contains("cheek")
                || w.Contains("lip") || w.Contains("tongue") || w.Contains("teeth") || w.Contains("hair") || w.Contains("breast")
                || w.Contains("butt") || w.Contains("skirt") || w.Contains("tail") || w.Contains("ear") && !w.Contains("forearm") || w.Contains("nose"))
                return BPart.None;
            if (w.Contains("thumb")) return BPart.Thumb;
            if (w.Contains("index")) return BPart.Index;
            if (w.Contains("middle") || w == "mid") return BPart.Middle;
            if (w.Contains("ring")) return BPart.Ring;
            if (w.Contains("pinky") || w.Contains("pinkie") || w.Contains("little") || w == "small") return BPart.Little;
            if (w.Contains("finger"))
            {
                // "Finger0".."Finger4" (3ds Max / Source): the first digit is the finger
                int i = core.IndexOf("finger", StringComparison.Ordinal) + 6;
                if (i < core.Length && char.IsDigit(core[i]))
                {
                    switch (core[i]) { case '0': return BPart.Thumb; case '1': return BPart.Index; case '2': return BPart.Middle; case '3': return BPart.Ring; case '4': return BPart.Little; }
                }
                return BPart.None;
            }
            if (w.Contains("toe") || w == "ball") return BPart.Toes;
            if (w.Contains("eye")) return BPart.Eye;
            if (w.Contains("jaw") || w == "chin") return BPart.Jaw;
            if (w.Contains("head")) return BPart.Head;
            if (w.Contains("neck")) return BPart.Neck;
            if (w.Contains("clavicle") || w.Contains("collar") || w.Contains("shoulder") || w == "clav") return BPart.Shoulder;
            if (w.Contains("forearm") || w.Contains("lowerarm") || w.Contains("elbow") || w.Contains("loarm") || w.Contains("armlower")) return BPart.LowerArm;
            if (w.Contains("upperarm") || w.Contains("uparm") || w.Contains("shldr") || w.Contains("armupper") || w.Contains("bicep") || w == "arm") return BPart.UpperArm;
            if (w.Contains("hand") || w.Contains("wrist") || w == "palm") return BPart.Hand;
            if (w.Contains("thigh") || w.Contains("upleg") || w.Contains("upperleg") || w.Contains("legupper") || w.Contains("femur")) return BPart.UpperLeg;
            if (w.Contains("calf") || w.Contains("shin") || w.Contains("lowerleg") || w.Contains("knee") || w.Contains("loleg") || w.Contains("leglower")) return BPart.LowerLeg;
            if (w == "leg") return BPart.LegEither;
            if (w.Contains("foot") || w.Contains("ankle")) return BPart.Foot;
            if (w.Contains("pelvis") || w.Contains("hips") || w == "hip") return BPart.Hips;
            if (w.Contains("spine") || w.Contains("chest") || w.Contains("torso") || w.Contains("abdomen") || w.Contains("waist") || w == "back") return BPart.Spine;
            return BPart.None;
        }

        // ---------------------------------------------------------------------------
        static bool IsAncestor(SrcSkel s, int a, int b)   // a is an ancestor of b (or b itself)
        {
            for (int i = b, d = 0; i >= 0 && d < 512; i = s.parent[i], d++) if (i == a) return true;
            return false;
        }

        static int Lca(SrcSkel s, int a, int b)
        {
            if (a < 0) return b; if (b < 0) return a;
            HashSet<int> up = new HashSet<int>();
            for (int i = a, d = 0; i >= 0 && d < 512; i = s.parent[i], d++) up.Add(i);
            for (int i = b, d = 0; i >= 0 && d < 512; i = s.parent[i], d++) if (up.Contains(i)) return i;
            return -1;
        }

        // Joints strictly between `top` (exclusive) and its ancestor `from` (exclusive), from the top down.
        static List<int> Between(SrcSkel s, int from, int top)
        {
            List<int> l = new List<int>();
            for (int i = s.parent[top], d = 0; i >= 0 && i != from && d < 512; i = s.parent[i], d++) if (s.joint[i]) l.Add(i);
            l.Reverse();
            return l;
        }

        static List<int> JointKids(SrcSkel s, int n)
        {
            List<int> l = new List<int>();
            for (int i = 0; i < s.names.Count; i++) if (s.parent[i] == n && s.joint[i]) l.Add(i);
            return l;
        }

        static HumanBodyBones Sided(HumanBodyBones left, int side)
        {
            if (side >= 0 && left.ToString().StartsWith("Left", StringComparison.Ordinal))
                return (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), "Right" + left.ToString().Substring(4));
            return left;
        }

        static readonly Dictionary<BPart, HumanBodyBones> SINGLE = new Dictionary<BPart, HumanBodyBones>()
        {
            {BPart.Shoulder, HumanBodyBones.LeftShoulder}, {BPart.UpperArm, HumanBodyBones.LeftUpperArm}, {BPart.LowerArm, HumanBodyBones.LeftLowerArm},
            {BPart.Hand, HumanBodyBones.LeftHand}, {BPart.UpperLeg, HumanBodyBones.LeftUpperLeg}, {BPart.LowerLeg, HumanBodyBones.LeftLowerLeg},
            {BPart.Foot, HumanBodyBones.LeftFoot}, {BPart.Toes, HumanBodyBones.LeftToes}, {BPart.Eye, HumanBodyBones.LeftEye},
        };

        static readonly HumanBodyBones[] CORE = {
            HumanBodyBones.Hips, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot };

        // Fills s.human. Uses the avatar's own names first, then reading, then shape.
        public static void MapHumanoid(SrcSkel s, Animator anim, out string note)
        {
            note = "";
            int n = s.names.Count;
            Quaternion[] S = new Quaternion[n]; Vector3[] P = new Vector3[n];
            s.RestWorld(S, P);
            bool anyJoint = false;
            for (int i = 0; i < n; i++) if (s.joint[i]) { anyJoint = true; break; }
            if (!anyJoint) for (int i = 0; i < n; i++) s.joint[i] = true;
            int[] depth = new int[n];
            for (int i = 0; i < n; i++) depth[i] = s.Depth(i);

            Dictionary<HumanBodyBones, int> h = new Dictionary<HumanBodyBones, int>();

            // ---- 2. reading the names ----
            Dictionary<string, List<int>> parts = new Dictionary<string, List<int>>();   // "part:side" -> nodes
            for (int i = 0; i < n; i++)
            {
                if (!s.joint[i]) continue;
                HumanBodyBones mmd;
                if (MMD.TryGetValue(s.names[i], out mmd)) { if (!h.ContainsKey(mmd)) h[mmd] = i; continue; }
                int side; BPart p = GuessPart(s.names[i], out side);
                if (p == BPart.None) continue;
                string k = p + ":" + side;
                List<int> l; if (!parts.TryGetValue(k, out l)) { l = new List<int>(); parts[k] = l; }
                l.Add(i);
            }
            Func<BPart, int, int> top = delegate(BPart p, int side)
            {
                List<int> l; if (!parts.TryGetValue(p + ":" + side, out l) || l.Count == 0) return -1;
                int best = l[0];
                for (int i = 1; i < l.Count; i++) if (depth[l[i]] < depth[best]) best = l[i];
                return best;
            };
            int hipsByName = top(BPart.Hips, 0);
            int headByName = top(BPart.Head, 0), neckByName = top(BPart.Neck, 0), jaw = top(BPart.Jaw, 0);
            if (hipsByName >= 0 && !h.ContainsKey(HumanBodyBones.Hips)) h[HumanBodyBones.Hips] = hipsByName;
            if (headByName >= 0 && !h.ContainsKey(HumanBodyBones.Head)) h[HumanBodyBones.Head] = headByName;
            if (neckByName >= 0 && !h.ContainsKey(HumanBodyBones.Neck)) h[HumanBodyBones.Neck] = neckByName;
            if (jaw >= 0 && !h.ContainsKey(HumanBodyBones.Jaw)) h[HumanBodyBones.Jaw] = jaw;
            foreach (int side in new int[] { -1, 1 })
            {
                foreach (KeyValuePair<BPart, HumanBodyBones> kv in SINGLE)
                {
                    HumanBodyBones hb = Sided(kv.Value, side);
                    int node = top(kv.Key, side);
                    if (node >= 0 && !h.ContainsKey(hb)) h[hb] = node;
                }
                // "Leg": the shin when a thigh is named too (Mixamo), else the thigh
                int either = top(BPart.LegEither, side);
                if (either >= 0)
                {
                    HumanBodyBones up = Sided(HumanBodyBones.LeftUpperLeg, side), lo = Sided(HumanBodyBones.LeftLowerLeg, side);
                    if (h.ContainsKey(up) && !h.ContainsKey(lo) && IsAncestor(s, h[up], either) && h[up] != either) h[lo] = either;
                    else if (!h.ContainsKey(up)) h[up] = either;
                }
            }

            // ---- 1. the avatar's own names win (same model), model bones under a control rig too ----
            int byAvatar = 0;
            if (anim != null)
            {
                Dictionary<string, HumanBodyBones> avatarNames = new Dictionary<string, HumanBodyBones>(StringComparer.OrdinalIgnoreCase);
                Dictionary<Transform, Transform> model = ModelBonesOfControlRig(anim);
                for (int b = 0; b < (int)HumanBodyBones.LastBone; b++)
                {
                    Transform t = anim.GetBoneTransform((HumanBodyBones)b);
                    if (t == null) continue;
                    Transform mt; if (model.TryGetValue(t, out mt)) t = mt;
                    if (!avatarNames.ContainsKey(t.name)) avatarNames[t.name] = (HumanBodyBones)b;
                }
                Dictionary<HumanBodyBones, int> exact = new Dictionary<HumanBodyBones, int>();
                for (int i = 0; i < n; i++)
                {
                    HumanBodyBones hb;
                    if (avatarNames.TryGetValue(s.names[i], out hb) && !exact.ContainsKey(hb)) exact[hb] = i;
                }
                if (exact.Count >= 8)          // only trust it when it really is the same rig
                {
                    foreach (KeyValuePair<HumanBodyBones, int> kv in exact) h[kv.Key] = kv.Value;
                    byAvatar = exact.Count;
                }
            }

            // fingers by name, counted along their chain under their own hand
            if (byAvatar == 0)
                foreach (int side in new int[] { -1, 1 })
                {
                    int hand; bool hasHand = h.TryGetValue(Sided(HumanBodyBones.LeftHand, side), out hand);
                    if (!hasHand) hand = -1;
                    foreach (BPart f in new BPart[] { BPart.Thumb, BPart.Index, BPart.Middle, BPart.Ring, BPart.Little })
                    {
                        List<int> l; if (!parts.TryGetValue(f + ":" + side, out l)) continue;
                        if (hand >= 0) l = l.FindAll(delegate(int x) { return x != hand && IsAncestor(s, hand, x); });
                        AssignFinger(s, P, h, l, f, side, hand);
                    }
                }

            // ---- 3. shape: fill what reading missed ----
            bool needShape = false;
            foreach (HumanBodyBones c in CORE) if (!h.ContainsKey(c)) { needShape = true; break; }
            if (needShape)
            {
                List<string> miss = new List<string>();
                foreach (HumanBodyBones c in CORE) if (!h.ContainsKey(c)) miss.Add(c.ToString());
                ShapeGuess(s, P, h);
                note += " Found by the skeleton's shape: " + string.Join(", ", miss.ToArray()) + ".";
            }

            // hips: where both legs and the spine meet
            int hips = -1;
            if (h.ContainsKey(HumanBodyBones.LeftUpperLeg) && h.ContainsKey(HumanBodyBones.RightUpperLeg))
            {
                hips = Lca(s, h[HumanBodyBones.LeftUpperLeg], h[HumanBodyBones.RightUpperLeg]);
                int up = h.ContainsKey(HumanBodyBones.Head) ? h[HumanBodyBones.Head] : (h.ContainsKey(HumanBodyBones.Neck) ? h[HumanBodyBones.Neck] : -1);
                if (up >= 0) hips = Lca(s, hips, up);
                // a named hips bone above that point is a root or centre helper, not the hips
                if (hips >= 0 && byAvatar > 0 && h.ContainsKey(HumanBodyBones.Hips) && IsAncestor(s, h[HumanBodyBones.Hips], hips)) hips = h[HumanBodyBones.Hips];
            }
            if (hips < 0) hips = h.ContainsKey(HumanBodyBones.Hips) ? h[HumanBodyBones.Hips] : hipsByName;
            if (hips >= 0) h[HumanBodyBones.Hips] = hips;

            // spine: the chain from the hips to the neck, split however many pieces it has
            if (hips >= 0 && (h.ContainsKey(HumanBodyBones.Neck) || h.ContainsKey(HumanBodyBones.Head)) && byAvatar == 0)
            {
                int topNode = h.ContainsKey(HumanBodyBones.Neck) ? h[HumanBodyBones.Neck] : h[HumanBodyBones.Head];
                if (IsAncestor(s, hips, topNode))
                {
                    List<int> chain = Between(s, hips, topNode);
                    int arms = -1;
                    if (h.ContainsKey(HumanBodyBones.LeftUpperArm) && h.ContainsKey(HumanBodyBones.RightUpperArm))
                        arms = Lca(s, h[HumanBodyBones.LeftUpperArm], h[HumanBodyBones.RightUpperArm]);
                    int cut = arms >= 0 ? chain.IndexOf(arms) : -1;
                    if (!h.ContainsKey(HumanBodyBones.Neck) && cut >= 0 && cut < chain.Count - 1)
                    {
                        h[HumanBodyBones.Neck] = chain[cut + 1];
                        chain.RemoveRange(cut + 1, chain.Count - cut - 1);
                    }
                    else if (!h.ContainsKey(HumanBodyBones.Neck) && cut < 0 && chain.Count >= 2)
                    {
                        h[HumanBodyBones.Neck] = chain[chain.Count - 1];
                        chain.RemoveAt(chain.Count - 1);
                    }
                    h.Remove(HumanBodyBones.Spine); h.Remove(HumanBodyBones.Chest); h.Remove(HumanBodyBones.UpperChest);
                    if (chain.Count >= 1) h[HumanBodyBones.Spine] = chain[0];
                    if (chain.Count >= 2) h[HumanBodyBones.Chest] = chain[1];
                    if (chain.Count >= 3) h[HumanBodyBones.UpperChest] = chain[chain.Count - 1];
                }
            }
            else if (hips >= 0 && byAvatar == 0)
            {
                int sp = top(BPart.Spine, 0);
                if (sp >= 0 && !h.ContainsKey(HumanBodyBones.Spine)) h[HumanBodyBones.Spine] = sp;
            }

            // limb gaps: a missing middle joint is the one between its neighbours
            foreach (int side in new int[] { -1, 1 })
            {
                FillMiddle(s, h, Sided(HumanBodyBones.LeftUpperArm, side), Sided(HumanBodyBones.LeftLowerArm, side), Sided(HumanBodyBones.LeftHand, side));
                FillMiddle(s, h, Sided(HumanBodyBones.LeftUpperLeg, side), Sided(HumanBodyBones.LeftLowerLeg, side), Sided(HumanBodyBones.LeftFoot, side));
                // a shoulder is the joint between the chest and the upper arm
                HumanBodyBones sh = Sided(HumanBodyBones.LeftShoulder, side), ua = Sided(HumanBodyBones.LeftUpperArm, side);
                if (!h.ContainsKey(sh) && h.ContainsKey(ua) && byAvatar == 0)
                {
                    int from = h.ContainsKey(HumanBodyBones.UpperChest) ? h[HumanBodyBones.UpperChest]
                             : (h.ContainsKey(HumanBodyBones.Chest) ? h[HumanBodyBones.Chest] : (h.ContainsKey(HumanBodyBones.Spine) ? h[HumanBodyBones.Spine] : -1));
                    if (from >= 0 && IsAncestor(s, from, h[ua]))
                    {
                        List<int> b = Between(s, from, h[ua]);
                        if (b.Count >= 1) h[sh] = b[b.Count - 1];
                    }
                }
                // toes: the foot's first child joint when nothing is named
                HumanBodyBones ft = Sided(HumanBodyBones.LeftFoot, side), to = Sided(HumanBodyBones.LeftToes, side);
                if (h.ContainsKey(ft) && !h.ContainsKey(to))
                {
                    List<int> k = JointKids(s, h[ft]);
                    int sd2;
                    if (k.Count == 1 && (JointKids(s, k[0]).Count > 0 || GuessPart(s.names[k[0]], out sd2) == BPart.Toes)) h[to] = k[0];
                }
            }

            // ---- 4. left and right where they really are ----
            SideCheck(s, P, h, ref note);

            // drop anything that breaks the body's order (a hand that is not under its arm)
            Prune(s, h);
            s.human.Clear();
            foreach (KeyValuePair<HumanBodyBones, int> kv in h) s.human[kv.Key] = kv.Value;
        }

        static void FillMiddle(SrcSkel s, Dictionary<HumanBodyBones, int> h, HumanBodyBones a, HumanBodyBones m, HumanBodyBones b)
        {
            if (h.ContainsKey(m) || !h.ContainsKey(a) || !h.ContainsKey(b)) return;
            if (!IsAncestor(s, h[a], h[b])) return;
            List<int> l = Between(s, h[a], h[b]);
            if (l.Count >= 1) h[m] = l[0];
        }

        // a joint with nothing real under it: no children, or only "_end" style markers
        static bool TipLike(SrcSkel s, int node)
        {
            foreach (int k in JointKids(s, node))
            {
                bool marker = false;
                foreach (string w in NameTokens(s.names[k])) if (w == "end" || w == "tip" || w == "nub" || w == "top") { marker = true; break; }
                if (!marker) return false;
            }
            return true;
        }

        static void AssignFinger(SrcSkel s, Vector3[] P, Dictionary<HumanBodyBones, int> h, List<int> nodes, BPart f, int side, int hand)
        {
            List<int> l = new List<int>(nodes);
            l.Sort(delegate(int a, int b) { return s.Depth(a).CompareTo(s.Depth(b)); });
            // keep one chain
            List<int> chain = new List<int>();
            for (int i = 0; i < l.Count; i++) if (chain.Count == 0 || IsAncestor(s, chain[chain.Count - 1], l[i])) chain.Add(l[i]);
            // four or more: a tip marker at the end, or a metacarpal that starts at the wrist
            if (chain.Count >= 4 && TipLike(s, chain[chain.Count - 1])) chain.RemoveAt(chain.Count - 1);
            if (chain.Count >= 4)
            {
                bool meta = hand >= 0 && f != BPart.Thumb
                    && (P[chain[0]] - P[hand]).magnitude < 0.5f * (P[chain[1]] - P[chain[0]]).magnitude;
                if (meta) chain.RemoveAt(0); else chain.RemoveAt(chain.Count - 1);
            }
            string nm = f == BPart.Little ? "Little" : f.ToString();
            string sd = side < 0 ? "Left" : "Right";
            string[] seg = { "Proximal", "Intermediate", "Distal" };
            for (int i = 0; i < chain.Count && i < 3; i++)
            {
                HumanBodyBones hb = (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), sd + nm + seg[i]);
                if (!h.ContainsKey(hb)) h[hb] = chain[i];
            }
        }

        static void Prune(SrcSkel s, Dictionary<HumanBodyBones, int> h)
        {
            HumanBodyBones[][] chains = {
                new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head },
                new[] { HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand },
                new[] { HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand },
                new[] { HumanBodyBones.Hips, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes },
                new[] { HumanBodyBones.Hips, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes },
            };
            foreach (HumanBodyBones[] ch in chains)
            {
                int last = -1;
                for (int i = 0; i < ch.Length; i++)
                {
                    int node; if (!h.TryGetValue(ch[i], out node)) continue;
                    if (last >= 0 && (node == last || !IsAncestor(s, last, node))) { h.Remove(ch[i]); continue; }
                    last = node;
                }
            }
            // each node is one bone only
            Dictionary<int, HumanBodyBones> seen = new Dictionary<int, HumanBodyBones>();
            List<HumanBodyBones> drop = new List<HumanBodyBones>();
            foreach (KeyValuePair<HumanBodyBones, int> kv in h)
            {
                HumanBodyBones o;
                if (seen.TryGetValue(kv.Value, out o)) drop.Add(kv.Key); else seen[kv.Value] = kv.Key;
            }
            foreach (HumanBodyBones d in drop) h.Remove(d);
        }

        // Left is on the character's left: forward is where the toes point, up is hips to head.
        static void SideCheck(SrcSkel s, Vector3[] P, Dictionary<HumanBodyBones, int> h, ref string note)
        {
            int hips, head;
            if (!h.TryGetValue(HumanBodyBones.Hips, out hips) || !(h.TryGetValue(HumanBodyBones.Head, out head) || h.TryGetValue(HumanBodyBones.Neck, out head))) return;
            Vector3 up = (P[head] - P[hips]).normalized;
            Vector3 fwd = Vector3.zero;
            foreach (int side in new int[] { -1, 1 })
            {
                int f, t;
                if (h.TryGetValue(Sided(HumanBodyBones.LeftFoot, side), out f) && h.TryGetValue(Sided(HumanBodyBones.LeftToes, side), out t))
                    fwd += P[t] - P[f];
            }
            fwd -= up * Vector3.Dot(fwd, up);
            if (fwd.sqrMagnitude < 1e-10f) return;
            Vector3 right = s.rightHanded ? Vector3.Cross(fwd, up) : Vector3.Cross(up, fwd);
            float score = 0f;
            HumanBodyBones[] pairs = { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftFoot };
            foreach (HumanBodyBones lb in pairs)
            {
                int l, r;
                if (h.TryGetValue(lb, out l) && h.TryGetValue(Sided(lb, 1), out r)) score += Vector3.Dot(P[r] - P[l], right);
            }
            if (score >= 0f) return;
            // named from the viewer's side: swap every left and right
            Dictionary<HumanBodyBones, int> sw = new Dictionary<HumanBodyBones, int>();
            foreach (KeyValuePair<HumanBodyBones, int> kv in h)
            {
                string nm = kv.Key.ToString();
                HumanBodyBones o = kv.Key;
                if (nm.StartsWith("Left", StringComparison.Ordinal)) o = (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), "Right" + nm.Substring(4));
                else if (nm.StartsWith("Right", StringComparison.Ordinal)) o = (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), "Left" + nm.Substring(5));
                sw[o] = kv.Value;
            }
            h.Clear();
            foreach (KeyValuePair<HumanBodyBones, int> kv in sw) h[kv.Key] = kv.Value;
            note += " Left and right were named from the viewer's side, so they were swapped.";
        }

        // ---------------------------------------------------------------------------
        // A skeleton whose names say nothing ("Bone.001"): found by its shape. Only fills
        // bones that are still missing.
        static void ShapeGuess(SrcSkel s, Vector3[] P, Dictionary<HumanBodyBones, int> h)
        {
            int n = s.names.Count;
            int[] sub = new int[n];
            List<int>[] kids = new List<int>[n];
            for (int i = 0; i < n; i++) kids[i] = new List<int>();
            for (int i = 0; i < n; i++) if (s.joint[i] && s.parent[i] >= 0 && s.parent[i] < n) kids[s.parent[i]].Add(i);
            // subtree sizes, deepest first
            List<int> ord = new List<int>();
            for (int i = 0; i < n; i++) if (s.joint[i]) ord.Add(i);
            ord.Sort(delegate(int a, int b) { return s.Depth(b).CompareTo(s.Depth(a)); });
            foreach (int i in ord) { sub[i] = 1; foreach (int k in kids[i]) sub[i] += sub[k]; }

            // hips: the first joint, from the top, that splits into three real branches
            int hips = h.ContainsKey(HumanBodyBones.Hips) ? h[HumanBodyBones.Hips] : -1;
            if (hips < 0)
            {
                ord.Reverse();
                foreach (int i in ord)
                {
                    int big = 0; foreach (int k in kids[i]) if (sub[k] >= 3) big++;
                    if (big >= 3) { hips = i; break; }
                }
            }
            if (hips < 0) return;
            List<int> br = new List<int>();
            foreach (int k in kids[hips]) if (sub[k] >= 3) br.Add(k);
            if (br.Count < 3) return;
            br.Sort(delegate(int a, int b) { return sub[b].CompareTo(sub[a]); });
            int spine = br[0];
            Vector3 up = Centroid(s, P, spine, kids) - P[hips];
            if (up.sqrMagnitude < 1e-12f) return;
            up.Normalize();
            // the legs are the two other branches that reach furthest down (not a tail or skirt)
            List<int> lower = br.GetRange(1, br.Count - 1);
            lower.Sort(delegate(int a, int b)
            {
                float da = Vector3.Dot(Deepest(s, P, a, kids) - P[hips], up), db = Vector3.Dot(Deepest(s, P, b, kids) - P[hips], up);
                return da.CompareTo(db);
            });
            int legA = lower[0], legB = lower[1];

            // spine chain up to where the arms and neck split off
            List<int> spineChain = new List<int>();
            int cur = spine, guard = 0;
            int branch = -1;
            while (cur >= 0 && guard++ < 64)
            {
                spineChain.Add(cur);
                if (kids[cur].Count >= 3) { branch = cur; break; }
                int next = -1; foreach (int k in kids[cur]) if (next < 0 || sub[k] > sub[next]) next = k;
                cur = next;
            }
            if (branch < 0) return;
            List<int> top3 = new List<int>(kids[branch]);
            top3.Sort(delegate(int a, int b) { return sub[b].CompareTo(sub[a]); });
            // the neck is the branch that goes most straight up
            int neck = -1; float bestUp = -2f;
            foreach (int k in top3)
            {
                float d = Vector3.Dot((Centroid(s, P, k, kids) - P[branch]).normalized, up);
                if (d > bestUp) { bestUp = d; neck = k; }
            }
            List<int> armRoots = new List<int>();
            foreach (int k in top3) if (k != neck && sub[k] >= 3) armRoots.Add(k);
            armRoots.Sort(delegate(int a, int b) { return sub[b].CompareTo(sub[a]); });
            if (armRoots.Count > 2) armRoots.RemoveRange(2, armRoots.Count - 2);

            // forward: where the toes point; right follows from it
            List<int> legL = Follow(kids, sub, legA), legR = Follow(kids, sub, legB);
            Vector3 fwd = Vector3.zero;
            foreach (List<int> lg in new List<int>[] { legL, legR })
            {
                List<int> l2 = DropTip(s, lg);
                if (l2.Count >= 4) fwd += P[l2[3]] - P[l2[2]];       // foot to toe
            }
            fwd -= up * Vector3.Dot(fwd, up);
            if (fwd.sqrMagnitude < 1e-10f) fwd = Vector3.forward - up * Vector3.Dot(Vector3.forward, up);
            fwd.Normalize();
            Vector3 right = s.rightHanded ? Vector3.Cross(fwd, up) : Vector3.Cross(up, fwd);
            Func<int, int> sideOf = delegate(int node) { return Vector3.Dot(P[node] - P[hips], right) >= 0f ? 1 : -1; };

            Set(h, HumanBodyBones.Hips, hips);
            foreach (List<int> leg in new List<int>[] { legL, legR })
            {
                List<int> l = DropTip(s, leg);
                if (l.Count >= 5) l.RemoveRange(4, l.Count - 4);
                if (l.Count < 3) continue;
                int side = sideOf(l[l.Count - 1]);
                int k = l.Count;
                if (k >= 4)
                {
                    Set(h, Sided(HumanBodyBones.LeftToes, side), l[k - 1]); Set(h, Sided(HumanBodyBones.LeftFoot, side), l[k - 2]);
                    Set(h, Sided(HumanBodyBones.LeftLowerLeg, side), l[k - 3]); Set(h, Sided(HumanBodyBones.LeftUpperLeg, side), l[k - 4]);
                }
                else
                {
                    Set(h, Sided(HumanBodyBones.LeftFoot, side), l[2]); Set(h, Sided(HumanBodyBones.LeftLowerLeg, side), l[1]);
                    Set(h, Sided(HumanBodyBones.LeftUpperLeg, side), l[0]);
                }
            }
            // neck and head
            // neck first, head where the chain ends or splits into the face
            List<int> nc = DropTip(s, Follow(kids, sub, neck));
            int headAt = nc.Count - 1;
            for (int i = 1; i < nc.Count; i++) if (kids[nc[i]].Count >= 2) { headAt = i; break; }
            if (nc.Count >= 2) { Set(h, HumanBodyBones.Neck, nc[0]); Set(h, HumanBodyBones.Head, nc[headAt]); }
            else if (nc.Count == 1) Set(h, HumanBodyBones.Head, nc[0]);
            // arms: follow to the joint where the fingers split
            foreach (int ar in armRoots)
            {
                List<int> path = new List<int>();
                int c2 = ar, hand = -1, g2 = 0;
                while (c2 >= 0 && g2++ < 32)
                {
                    path.Add(c2);
                    int fingers = 0; foreach (int k in kids[c2]) if (sub[k] >= 2) fingers++;
                    if (fingers >= 3) { hand = c2; break; }
                    int next = -1; foreach (int k in kids[c2]) if (next < 0 || sub[k] > sub[next]) next = k;
                    if (next < 0) { hand = c2; break; }
                    c2 = next;
                }
                if (hand < 0 || path.Count < 3) continue;
                int side = sideOf(hand);
                int m = path.Count;
                Set(h, Sided(HumanBodyBones.LeftHand, side), path[m - 1]);
                Set(h, Sided(HumanBodyBones.LeftLowerArm, side), path[m - 2]);
                Set(h, Sided(HumanBodyBones.LeftUpperArm, side), path[m - 3]);
                if (m >= 4) Set(h, Sided(HumanBodyBones.LeftShoulder, side), path[m - 4]);
                // fingers: the one along the hand is the middle, the one most off it the thumb
                List<int> fr = new List<int>();
                foreach (int k in kids[hand]) if (sub[k] >= 2) fr.Add(k);
                if (fr.Count < 3) continue;
                bool named = false;
                for (int fb = (int)HumanBodyBones.LeftThumbProximal; fb <= (int)HumanBodyBones.RightLittleDistal; fb++)
                    if (h.ContainsKey((HumanBodyBones)fb) && IsLeftSide((HumanBodyBones)fb) == (side < 0)) { named = true; break; }
                if (named) continue;
                Vector3 hd = (P[hand] - P[path[m - 2]]).normalized;
                int thumb = fr[0];
                foreach (int k in fr) if (Vector3.Dot((P[k] - P[hand]).normalized, hd) < Vector3.Dot((P[thumb] - P[hand]).normalized, hd)) thumb = k;
                List<int> rest = new List<int>(fr); rest.Remove(thumb);
                rest.Sort(delegate(int a, int b) { return (P[a] - P[thumb]).sqrMagnitude.CompareTo((P[b] - P[thumb]).sqrMagnitude); });
                BPart[] names = { BPart.Index, BPart.Middle, BPart.Ring, BPart.Little };
                AssignFinger(s, P, h, Follow(kids, sub, thumb), BPart.Thumb, side, hand);
                for (int i = 0; i < rest.Count && i < 4; i++)
                    AssignFinger(s, P, h, Follow(kids, sub, rest[i]), rest.Count == 3 && i == 2 ? BPart.Little : names[i], side, hand);
            }
            // spine pieces: between the hips and the arms' branch
            if (!h.ContainsKey(HumanBodyBones.Spine) && spineChain.Count >= 1)
            {
                Set(h, HumanBodyBones.Spine, spineChain[0]);
                if (spineChain.Count >= 2) Set(h, HumanBodyBones.Chest, spineChain[1]);
                if (spineChain.Count >= 3) Set(h, HumanBodyBones.UpperChest, spineChain[spineChain.Count - 1]);
            }
        }

        // a chain without its tip marker ("_end", "Nub", "HeadTop_End")
        static List<int> DropTip(SrcSkel s, List<int> chain)
        {
            List<int> l = new List<int>(chain);
            if (l.Count >= 2)
            {
                List<string> t = NameTokens(s.names[l[l.Count - 1]]);
                foreach (string w in t) if (w == "end" || w == "tip" || w == "nub" || w == "top") { l.RemoveAt(l.Count - 1); break; }
            }
            return l;
        }

        static void Set(Dictionary<HumanBodyBones, int> h, HumanBodyBones hb, int node) { if (!h.ContainsKey(hb) && node >= 0) h[hb] = node; }

        static List<int> Follow(List<int>[] kids, int[] sub, int start)
        {
            List<int> l = new List<int>();
            int c = start, g = 0;
            while (c >= 0 && g++ < 64)
            {
                l.Add(c);
                int next = -1; foreach (int k in kids[c]) if (next < 0 || sub[k] > sub[next]) next = k;
                c = next;
            }
            return l;
        }

        // the joint of a branch furthest from where it starts (a toe, for a leg)
        static Vector3 Deepest(SrcSkel s, Vector3[] P, int node, List<int>[] kids)
        {
            Vector3 lo = P[node]; float best = float.MaxValue;
            List<int> st = new List<int>(); st.Add(node);
            int guard = 0;
            while (st.Count > 0 && guard++ < 4096)
            {
                int i = st[st.Count - 1]; st.RemoveAt(st.Count - 1);
                float d = -(P[i] - P[node]).sqrMagnitude;
                if (d < best) { best = d; lo = P[i]; }
                st.AddRange(kids[i]);
            }
            return lo;
        }

        static Vector3 Centroid(SrcSkel s, Vector3[] P, int node, List<int>[] kids)
        {
            Vector3 sum = Vector3.zero; int cnt = 0;
            List<int> st = new List<int>(); st.Add(node);
            while (st.Count > 0 && cnt < 4096)
            {
                int i = st[st.Count - 1]; st.RemoveAt(st.Count - 1); sum += P[i]; cnt++;
                st.AddRange(kids[i]);
            }
            return cnt > 0 ? sum / cnt : P[node];
        }
    }
}
