using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace PoseStudio
{
    // ---------------------------------------------------------------------------
    // Rest-pose aware retargeting for files that carry a whole skeleton (VRMA, FBX).
    //
    // A file's rotations are local to ITS bones, whose axes can point anywhere (Blender,
    // Source and Maya rigs all differ). So each bone's motion is first turned into a change
    // of WORLD orientation away from the file's own rest pose, expressed in body terms
    // (x = the character's right, y = up, z = forward, worked out from where the shoulders,
    // head and toes are). On the avatar that change is put back on top of its rest pose
    // through the item's rigRef, so the bone axes of either rig never matter.
    //
    // Limbs go one step further: the two rest poses rarely agree (an A-pose file on a T-pose
    // avatar, fingers curled in one and straight in the other), so each limb bone is first
    // turned to point where the file's bone points at rest. The avatar then copies the
    // file's bone DIRECTIONS, whatever its own proportions and rest pose.
    // ---------------------------------------------------------------------------
    public static partial class AnimImport
    {
        public static bool TRACE;   // logs the rest alignment of each bone

        public class RotTrack
        {
            public float[] t; public Quaternion[] q;
            public Quaternion Sample(float time)
            {
                int n = t.Length;
                if (n == 0) return Quaternion.identity;
                if (time <= t[0]) return q[0];
                if (time >= t[n - 1]) return q[n - 1];
                int lo = 0, hi = n - 1;
                while (hi - lo > 1) { int m = (lo + hi) / 2; if (t[m] <= time) lo = m; else hi = m; }
                float s = t[hi] - t[lo];
                return Quaternion.Slerp(q[lo], q[hi], s > 1e-6f ? (time - t[lo]) / s : 0f);
            }
        }

        public class PosTrack
        {
            public float[] t; public Vector3[] v;
            public Vector3 Sample(float time)
            {
                int n = t.Length;
                if (n == 0) return Vector3.zero;
                if (time <= t[0]) return v[0];
                if (time >= t[n - 1]) return v[n - 1];
                int lo = 0, hi = n - 1;
                while (hi - lo > 1) { int m = (lo + hi) / 2; if (t[m] <= time) lo = m; else hi = m; }
                float s = t[hi] - t[lo];
                return Vector3.Lerp(v[lo], v[hi], s > 1e-6f ? (time - t[lo]) / s : 0f);
            }
        }

        // A source skeleton: every node with its rest local transform and any animation.
        // A node's local matrix is T * Rp' * R * Rp'' * S * Sp, the FBX form with its pivots
        // folded in (all zero for glTF), so any file evaluates the way Blender shows it.
        public class SrcSkel
        {
            public List<string> names = new List<string>();
            public List<int> parent = new List<int>();
            public List<Vector3> restPos = new List<Vector3>();
            public List<Quaternion> restRot = new List<Quaternion>();
            public List<Vector3> restScl = new List<Vector3>();
            public List<Vector3> pivA = new List<Vector3>(), pivB = new List<Vector3>(), pivC = new List<Vector3>();
            public List<bool> joint = new List<bool>();          // a skeleton joint (not a mesh, camera or light)
            public Dictionary<string, BlendTrack> morphs = new Dictionary<string, BlendTrack>(); // shape name -> weight 0..1
            public Dictionary<int, Quaternion> bindWorldRot = new Dictionary<int, Quaternion>(); // optional
            public Dictionary<int, Vector3> bindWorldPos = new Dictionary<int, Vector3>();
            public Dictionary<int, RotTrack> rot = new Dictionary<int, RotTrack>();
            public Dictionary<int, PosTrack> pos = new Dictionary<int, PosTrack>();
            public Dictionary<int, PosTrack> scl = new Dictionary<int, PosTrack>();
            public Dictionary<HumanBodyBones, int> human = new Dictionary<HumanBodyBones, int>();
            public float duration;
            public float frameRate;          // the file's own key rate, 0 when unknown
            public bool rightHanded = true;
            public bool restKnown;           // the rest pose is a real one (bind pose, glTF rest), not just frame 0
            public bool matchExtras;         // also move non-body bones the avatar has by the same name

            public int Add(string name, int par, Vector3 p, Quaternion r, Vector3 s)
            {
                names.Add(name); parent.Add(par); restPos.Add(p); restRot.Add(r); restScl.Add(s);
                pivA.Add(Vector3.zero); pivB.Add(Vector3.zero); pivC.Add(Vector3.zero);
                joint.Add(true);
                order = null;
                return names.Count - 1;
            }

            public int Depth(int i)
            {
                int d = 0;
                for (int p = parent[i]; p >= 0 && p < names.Count && d < 512; p = parent[p]) d++;
                return d;
            }

            int[] order;
            Matrix4x4[] mw;
            int[] Order()
            {
                if (order != null && order.Length == names.Count) return order;
                List<int> o = new List<int>();
                bool[] done = new bool[names.Count];
                for (int i = 0; i < names.Count; i++) Visit(i, done, o, 0);
                order = o.ToArray();
                return order;
            }
            void Visit(int i, bool[] done, List<int> o, int depth)
            {
                if (done[i] || depth > 512) return;
                int p = parent[i];
                if (p >= 0 && p < names.Count && !done[p]) Visit(p, done, o, depth + 1);
                done[i] = true; o.Add(i);
            }

            // The rest pose in world terms. A bind pose (FBX) wins: an FBX's own default values
            // can be any frame of the animation. Nodes the bind pose leaves out keep their default
            // offset from the nearest parent it covers.
            public void RestWorld(Quaternion[] S, Vector3[] Pb)
            {
                int n = names.Count;
                Quaternion[] Wr = new Quaternion[n]; Vector3[] Pr = new Vector3[n];
                Eval(-1f, Wr, Pr);
                int[] ord = Order();
                for (int k = 0; k < ord.Length; k++)
                {
                    int i = ord[k], p = parent[i];
                    Quaternion b;
                    if (bindWorldRot.TryGetValue(i, out b))
                    {
                        S[i] = b;
                        Vector3 bp; Pb[i] = bindWorldPos.TryGetValue(i, out bp) ? bp : Pr[i];
                    }
                    else if (p >= 0 && p < n)
                    {
                        Quaternion fix = S[p] * Quaternion.Inverse(Wr[p]);
                        S[i] = fix * Wr[i];
                        Pb[i] = Pb[p] + fix * (Pr[i] - Pr[p]);
                    }
                    else { S[i] = Wr[i]; Pb[i] = Pr[i]; }
                }
            }

            // World rotation and position of every node at `time` (rest when time < 0).
            public void Eval(float time, Quaternion[] W, Vector3[] P)
            {
                int[] ord = Order();
                int n = names.Count;
                if (mw == null || mw.Length != n) mw = new Matrix4x4[n];
                for (int k = 0; k < ord.Length; k++)
                {
                    int i = ord[k];
                    Quaternion lr = restRot[i];
                    Vector3 lp = restPos[i], ls = restScl[i];
                    if (time >= 0f)
                    {
                        RotTrack rt; if (rot.TryGetValue(i, out rt)) lr = rt.Sample(time);
                        PosTrack pt; if (pos.TryGetValue(i, out pt)) lp = pt.Sample(time);
                        PosTrack st; if (scl.TryGetValue(i, out st)) ls = st.Sample(time);
                    }
                    Matrix4x4 L = Matrix4x4.Translate(lp + pivA[i]) * Matrix4x4.Rotate(lr);
                    if (pivB[i] != Vector3.zero) L = L * Matrix4x4.Translate(pivB[i]);
                    L = L * Matrix4x4.Scale(ls);
                    if (pivC[i] != Vector3.zero) L = L * Matrix4x4.Translate(pivC[i]);
                    int p = parent[i];
                    mw[i] = (p < 0 || p >= n) ? L : mw[p] * L;
                    P[i] = mw[i].GetColumn(3);
                    W[i] = RotOf(mw[i]);
                }
            }
        }

        // The rotation part of a matrix that may carry scale.
        static Quaternion RotOf(Matrix4x4 m)
        {
            Vector3 x = m.GetColumn(0), y = m.GetColumn(1);
            if (x.sqrMagnitude < 1e-20f || y.sqrMagnitude < 1e-20f) return Quaternion.identity;
            x.Normalize();
            y = (y - x * Vector3.Dot(y, x)).normalized;
            return FromCols(x, y, Vector3.Cross(x, y));
        }

        // ---- 3x3 helpers on top of Matrix4x4 (rotation part only) ----
        static Matrix4x4 Basis(Vector3 r, Vector3 u, Vector3 f)
        {
            Matrix4x4 m = Matrix4x4.identity;          // rows: right, up, forward
            m.SetRow(0, new Vector4(r.x, r.y, r.z, 0f));
            m.SetRow(1, new Vector4(u.x, u.y, u.z, 0f));
            m.SetRow(2, new Vector4(f.x, f.y, f.z, 0f));
            return m;
        }

        static Quaternion FromCols(Vector3 x, Vector3 y, Vector3 z)
        {
            // orthonormal right-handed-in-maths columns -> quaternion (no Unity helpers that
            // assume anything about the space)
            float m00 = x.x, m01 = y.x, m02 = z.x, m10 = x.y, m11 = y.y, m12 = z.y, m20 = x.z, m21 = y.z, m22 = z.z;
            float tr = m00 + m11 + m22;
            Quaternion q;
            if (tr > 0f)
            {
                float s = Mathf.Sqrt(tr + 1f) * 2f;
                q = new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s);
            }
            else if (m00 > m11 && m00 > m22)
            {
                float s = Mathf.Sqrt(1f + m00 - m11 - m22) * 2f;
                q = new Quaternion(0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s);
            }
            else if (m11 > m22)
            {
                float s = Mathf.Sqrt(1f + m11 - m00 - m22) * 2f;
                q = new Quaternion((m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s);
            }
            else
            {
                float s = Mathf.Sqrt(1f + m22 - m00 - m11) * 2f;
                q = new Quaternion((m02 + m20) / s, (m12 + m21) / s, 0.25f * s, (m10 - m01) / s);
            }
            return Norm(q);
        }

        static Quaternion Norm(Quaternion q)
        {
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (m < 1e-8f) return Quaternion.identity;
            return new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
        }

        // M * R(q) * M^T, for an orthogonal M that may be a mirror.
        static Quaternion Conj(Matrix4x4 M, Quaternion q)
        {
            Vector3 x = M.MultiplyVector(q * (Vector3)M.GetRow(0));
            Vector3 y = M.MultiplyVector(q * (Vector3)M.GetRow(1));
            Vector3 z = M.MultiplyVector(q * (Vector3)M.GetRow(2));
            // columns of M R M^T are M R M^T e_k = M R (row k of M)
            return FromCols(x, y, z);
        }

        // Where a body point sits: the first of the listed bones the file has.
        static bool HumanPos(SrcSkel s, Vector3[] P, out Vector3 p, params HumanBodyBones[] bones)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                int n; if (s.human.TryGetValue(bones[i], out n)) { p = P[n]; return true; }
            }
            p = Vector3.zero; return false;
        }

        // The file's body axes (rows: right, up, forward) from its rest joints.
        static Matrix4x4 BodyAxes(SrcSkel s, Vector3[] Pr, out string note)
        {
            note = "";
            Vector3 pl, pr, ph, pt;
            Vector3 right = Vector3.zero;
            if (HumanPos(s, Pr, out pl, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftShoulder, HumanBodyBones.LeftHand)
                && HumanPos(s, Pr, out pr, HumanBodyBones.RightUpperArm, HumanBodyBones.RightShoulder, HumanBodyBones.RightHand))
                right = pr - pl;
            if (right.sqrMagnitude < 1e-10f
                && HumanPos(s, Pr, out pl, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg)
                && HumanPos(s, Pr, out pr, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg))
                right = pr - pl;
            Vector3 up = Vector3.zero;
            if (HumanPos(s, Pr, out ph, HumanBodyBones.Hips, HumanBodyBones.Spine)
                && HumanPos(s, Pr, out pt, HumanBodyBones.Head, HumanBodyBones.Neck, HumanBodyBones.UpperChest, HumanBodyBones.Chest))
                up = pt - ph;
            if (right.sqrMagnitude < 1e-10f || up.sqrMagnitude < 1e-10f)
            {
                note = " Could not find the shoulders, hips and head in the file, so its axes were taken as they are.";
                right = new Vector3(-1f, 0f, 0f); up = Vector3.up;
            }
            right.Normalize();
            up = (up - right * Vector3.Dot(up, right)).normalized;
            Vector3 fwd = s.rightHanded ? Vector3.Cross(up, right) : Vector3.Cross(right, up);
            // toes are in front of the feet whatever the file claims
            Vector3 pf, pToe;
            if (HumanPos(s, Pr, out pf, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot)
                && HumanPos(s, Pr, out pToe, HumanBodyBones.LeftToes, HumanBodyBones.RightToes))
            {
                Vector3 d = pToe - pf; d -= up * Vector3.Dot(d, up);
                if (d.sqrMagnitude > 1e-10f && Vector3.Dot(d, fwd) < 0f) fwd = -fwd;
            }
            return Basis(right, up, fwd);
        }

        // ================================ the avatar's real rest pose ================================
        // What the avatar looks like with nothing posing it, in world terms. Tracking has usually
        // moved it by the time a plugin first sees it (arms already lowered), so this is read
        // from where nothing can have moved it: every skinned bone's bind pose. UniVRM 1.0's
        // control rig is not skinned; its bones rest square to the avatar by design. Anything
        // else follows its parent with its own local offset.
        public static void AvatarRest(GameObject avatar, Dictionary<Transform, Quaternion> rot, Dictionary<Transform, Vector3> pos)
        {
            rot.Clear(); pos.Clear();
            if (avatar == null) return;
            Transform root = avatar.transform;
            SkinnedMeshRenderer[] rends = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            HashSet<Transform> skinBones = new HashSet<Transform>();
            for (int r = 0; r < rends.Length; r++)
            {
                Transform[] bs = rends[r] != null ? rends[r].bones : null;
                if (bs != null) for (int i = 0; i < bs.Length; i++) if (bs[i] != null) skinBones.Add(bs[i]);
            }
            // the mesh with the most bones first (the body), meshes hanging under a bone last
            List<SkinnedMeshRenderer> list = new List<SkinnedMeshRenderer>();
            for (int r = 0; r < rends.Length; r++) if (rends[r] != null && rends[r].sharedMesh != null && rends[r].bones != null) list.Add(rends[r]);
            Dictionary<SkinnedMeshRenderer, bool> underBone = new Dictionary<SkinnedMeshRenderer, bool>();
            for (int r = 0; r < list.Count; r++)
            {
                bool ub = false;
                for (Transform a = list[r].transform.parent; a != null && a != root; a = a.parent) if (skinBones.Contains(a)) { ub = true; break; }
                underBone[list[r]] = ub;
            }
            list.Sort(delegate(SkinnedMeshRenderer a, SkinnedMeshRenderer b)
            {
                if (underBone[a] != underBone[b]) return underBone[a] ? 1 : -1;
                return b.bones.Length.CompareTo(a.bones.Length);
            });
            Dictionary<Transform, Matrix4x4> bind = new Dictionary<Transform, Matrix4x4>();
            for (int r = 0; r < list.Count; r++)
            {
                Matrix4x4[] bp = list[r].sharedMesh.bindposes;
                Transform[] bs = list[r].bones;
                Matrix4x4 m2w = list[r].transform.localToWorldMatrix;
                for (int i = 0; i < bs.Length && i < bp.Length; i++)
                {
                    if (bs[i] == null || bind.ContainsKey(bs[i])) continue;
                    if (Mathf.Abs(bp[i].determinant) < 1e-12f) continue;
                    bind[bs[i]] = m2w * bp[i].inverse;
                }
            }
            rot[root] = root.rotation; pos[root] = root.position;
            RestWalk(root, root.rotation, bind, rot, pos);
        }

        static void RestWalk(Transform t, Quaternion rootRot, Dictionary<Transform, Matrix4x4> bind,
                             Dictionary<Transform, Quaternion> rot, Dictionary<Transform, Vector3> pos)
        {
            Quaternion pr = rot[t]; Vector3 pp = pos[t]; Vector3 ps = t.lossyScale;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform c = t.GetChild(i);
                Matrix4x4 m;
                if (IsControlBone(c))
                {
                    rot[c] = rootRot;
                    pos[c] = pp + pr * Vector3.Scale(ps, c.localPosition);
                }
                else if (bind.TryGetValue(c, out m))
                {
                    rot[c] = RotOf(m);
                    pos[c] = m.GetColumn(3);
                }
                else
                {
                    rot[c] = pr * c.localRotation;
                    pos[c] = pp + pr * Vector3.Scale(ps, c.localPosition);
                }
                RestWalk(c, rootRot, bind, rot, pos);
            }
        }

        public static bool IsControlBone(Transform t)
        {
            return t != null && t.name.StartsWith("Vrm10ControlBone", StringComparison.Ordinal);
        }

        // UniVRM 1.0 hands VNyan its control rig; the model's own bone sits right on top of each
        // control bone. Returns the model's bone for a humanoid bone (or the bone itself).
        public static Dictionary<Transform, Transform> ModelBonesOfControlRig(Animator anim)
        {
            Dictionary<Transform, Transform> map = new Dictionary<Transform, Transform>();
            if (anim == null) return map;
            Transform[] all = anim.GetComponentsInChildren<Transform>(true);
            float tol = 0.002f * Mathf.Max(0.01f, anim.transform.lossyScale.y);
            for (int b = 0; b < (int)HumanBodyBones.LastBone; b++)
            {
                Transform t = anim.GetBoneTransform((HumanBodyBones)b);
                if (t == null || !IsControlBone(t)) continue;
                Transform near = null; float bd = tol;
                for (int i = 0; i < all.Length; i++)
                {
                    Transform a = all[i];
                    if (IsControlBone(a) || a == anim.transform) continue;
                    float d = (a.position - t.position).magnitude;
                    if (d < bd) { bd = d; near = a; }   // parents come first: a helper under the bone loses a tie
                }
                if (near != null) map[t] = near;
            }
            return map;
        }

        // ------------------------------------------------------------------------------
        class RTgt
        {
            public string key; public Transform t; public int node;
            public HumanBodyBones hb = HumanBodyBones.LastBone;
            public Quaternion A = Quaternion.identity;
            public RTgt parentT;
            public Quaternion[] D, L;
            public Vector3[] pos; public bool usePos;
            public int depth;
        }

        static bool IsLimbBone(HumanBodyBones hb)
        {
            if (hb >= HumanBodyBones.LeftThumbProximal && hb <= HumanBodyBones.RightLittleDistal) return true;
            switch (hb)
            {
                case HumanBodyBones.LeftUpperArm: case HumanBodyBones.RightUpperArm:
                case HumanBodyBones.LeftLowerArm: case HumanBodyBones.RightLowerArm:
                case HumanBodyBones.LeftHand: case HumanBodyBones.RightHand:
                case HumanBodyBones.LeftUpperLeg: case HumanBodyBones.RightUpperLeg:
                case HumanBodyBones.LeftLowerLeg: case HumanBodyBones.RightLowerLeg:
                case HumanBodyBones.LeftFoot: case HumanBodyBones.RightFoot:
                case HumanBodyBones.LeftToes: case HumanBodyBones.RightToes:
                    return true;
            }
            return false;
        }

        static bool IsTorsoBone(HumanBodyBones hb)
        {
            return hb == HumanBodyBones.Spine || hb == HumanBodyBones.Chest || hb == HumanBodyBones.UpperChest
                || hb == HumanBodyBones.Neck || hb == HumanBodyBones.LeftShoulder || hb == HumanBodyBones.RightShoulder;
        }

        // The bone whose position marks where `hb` points.
        static HumanBodyBones[] AimBones(HumanBodyBones hb)
        {
            if (hb >= HumanBodyBones.LeftThumbProximal && hb <= HumanBodyBones.RightLittleDistal)
            {
                int k = (int)hb - (int)HumanBodyBones.LeftThumbProximal;
                return k % 3 == 2 ? new HumanBodyBones[0] : new HumanBodyBones[] { hb + 1 };
            }
            switch (hb)
            {
                case HumanBodyBones.LeftUpperArm: return new[] { HumanBodyBones.LeftLowerArm };
                case HumanBodyBones.RightUpperArm: return new[] { HumanBodyBones.RightLowerArm };
                case HumanBodyBones.LeftLowerArm: return new[] { HumanBodyBones.LeftHand };
                case HumanBodyBones.RightLowerArm: return new[] { HumanBodyBones.RightHand };
                case HumanBodyBones.LeftHand: return new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftLittleProximal };
                case HumanBodyBones.RightHand: return new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightLittleProximal };
                case HumanBodyBones.LeftUpperLeg: return new[] { HumanBodyBones.LeftLowerLeg };
                case HumanBodyBones.RightUpperLeg: return new[] { HumanBodyBones.RightLowerLeg };
                case HumanBodyBones.LeftLowerLeg: return new[] { HumanBodyBones.LeftFoot };
                case HumanBodyBones.RightLowerLeg: return new[] { HumanBodyBones.RightFoot };
                case HumanBodyBones.LeftFoot: return new[] { HumanBodyBones.LeftToes };
                case HumanBodyBones.RightFoot: return new[] { HumanBodyBones.RightToes };
                case HumanBodyBones.Hips: return new[] { HumanBodyBones.Neck, HumanBodyBones.UpperChest, HumanBodyBones.Chest, HumanBodyBones.Spine };
                case HumanBodyBones.Spine: return new[] { HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck };
                case HumanBodyBones.Chest: return new[] { HumanBodyBones.UpperChest, HumanBodyBones.Neck };
                case HumanBodyBones.UpperChest: return new[] { HumanBodyBones.Neck };
                case HumanBodyBones.Neck: return new[] { HumanBodyBones.Head };
                case HumanBodyBones.LeftShoulder: return new[] { HumanBodyBones.LeftUpperArm };
                case HumanBodyBones.RightShoulder: return new[] { HumanBodyBones.RightUpperArm };
            }
            return new HumanBodyBones[0];
        }

        static bool IsLeftSide(HumanBodyBones hb)
        {
            string n = hb.ToString();
            return n.StartsWith("Left", StringComparison.Ordinal);
        }

        static bool IsThumb(HumanBodyBones hb)
        {
            return (hb >= HumanBodyBones.LeftThumbProximal && hb <= HumanBodyBones.LeftThumbDistal)
                || (hb >= HumanBodyBones.RightThumbProximal && hb <= HumanBodyBones.RightThumbDistal);
        }

        static bool IsHandPart(HumanBodyBones hb)
        {
            return hb == HumanBodyBones.LeftHand || hb == HumanBodyBones.RightHand
                || (hb >= HumanBodyBones.LeftThumbProximal && hb <= HumanBodyBones.RightLittleDistal);
        }

        // Turn that takes the avatar's rest frame (g0 along the bone, g1 a side reference) onto the
        // file's (s0, s1). Without a usable side reference only the direction is matched.
        static Quaternion AlignQ(Vector3 s0, Vector3 s1, Vector3 g0, Vector3 g1)
        {
            if (s0.sqrMagnitude < 1e-12f || g0.sqrMagnitude < 1e-12f) return Quaternion.identity;
            s0.Normalize(); g0.Normalize();
            Vector3 sp = s1 - s0 * Vector3.Dot(s1, s0), gp = g1 - g0 * Vector3.Dot(g1, g0);
            if (sp.magnitude < 0.25f * s1.magnitude || gp.magnitude < 0.25f * g1.magnitude || s1.sqrMagnitude < 1e-12f || g1.sqrMagnitude < 1e-12f)
                return FromToQ(g0, s0);
            sp.Normalize(); gp.Normalize();
            Quaternion fs = FromCols(s0, sp, Vector3.Cross(s0, sp));
            Quaternion fg = FromCols(g0, gp, Vector3.Cross(g0, gp));
            return Norm(fs * Quaternion.Inverse(fg));
        }

        static Quaternion FromToQ(Vector3 a, Vector3 b)
        {
            Vector3 c = Vector3.Cross(a, b);
            float d = Vector3.Dot(a, b);
            if (d < -0.999999f)
            {
                Vector3 ax = Vector3.Cross(a, Vector3.right);
                if (ax.sqrMagnitude < 1e-6f) ax = Vector3.Cross(a, Vector3.up);
                ax.Normalize();
                return new Quaternion(ax.x, ax.y, ax.z, 0f);
            }
            return Norm(new Quaternion(c.x, c.y, c.z, 1f + d));
        }

        // ------------------------------------------------------------------------------
        public static PoseItem RetargetSkel(SrcSkel s, string name, GameObject avatar, Animator anim,
                                            List<BlendTrack> morphs, out string note)
        {
            note = "";
            int n = s.names.Count;
            Quaternion[] S = new Quaternion[n]; Vector3[] Pr = new Vector3[n];
            s.RestWorld(S, Pr);
            string axNote;
            Matrix4x4 M = BodyAxes(s, Pr, out axNote);
            Vector3 up = M.GetRow(1);

            // ---- the avatar's own rest pose, in avatar body terms ----
            Dictionary<Transform, Quaternion> tR = new Dictionary<Transform, Quaternion>();
            Dictionary<Transform, Vector3> tP = new Dictionary<Transform, Vector3>();
            AvatarRest(avatar, tR, tP);
            Transform root = avatar.transform;
            Quaternion rootRot = root.rotation, rootInv = Quaternion.Inverse(rootRot);

            // ---- which avatar bones take part ----
            List<RTgt> tg = new List<RTgt>();
            Dictionary<Transform, RTgt> byT = new Dictionary<Transform, RTgt>();
            Dictionary<HumanBodyBones, RTgt> byHb = new Dictionary<HumanBodyBones, RTgt>();
            Dictionary<Transform, Transform> modelOf = ModelBonesOfControlRig(anim);
            foreach (KeyValuePair<HumanBodyBones, int> kv in s.human)
            {
                Transform t = anim.GetBoneTransform(kv.Key);
                if (t == null || byT.ContainsKey(t) || !tP.ContainsKey(t)) continue;
                RTgt x = new RTgt(); x.key = kv.Key.ToString(); x.t = t; x.node = kv.Value; x.hb = kv.Key;
                tg.Add(x); byT[t] = x; byHb[kv.Key] = x;
            }
            int nBody = tg.Count;
            MatchSpineByHeight(s, tg, byHb, tP);
            if (s.matchExtras) ExtraTargets(s, avatar, anim, tg, byT, modelOf);
            int nExtra = tg.Count - nBody;
            // a model bone under the control rig counts as its control bone when looking for parents
            Dictionary<Transform, RTgt> parentLookup = new Dictionary<Transform, RTgt>(byT);
            foreach (KeyValuePair<Transform, Transform> kv in modelOf)
            {
                RTgt x; if (byT.TryGetValue(kv.Key, out x) && !parentLookup.ContainsKey(kv.Value)) parentLookup[kv.Value] = x;
            }
            for (int i = 0; i < tg.Count; i++)
            {
                int dd = 0;
                for (Transform t = tg[i].t; t != null; t = t.parent) dd++;
                tg[i].depth = dd;
            }
            // humanoid bones first in body order so parents settle before children
            tg.Sort(delegate(RTgt a, RTgt b)
            {
                bool ha = a.hb != HumanBodyBones.LastBone, hbb = b.hb != HumanBodyBones.LastBone;
                if (ha != hbb) return ha ? -1 : 1;
                return a.depth.CompareTo(b.depth);
            });
            for (int i = 0; i < tg.Count; i++)
            {
                RTgt x = tg[i];
                for (Transform u = x.t.parent; u != null && u != root.parent; u = u.parent)
                {
                    RTgt y; if (parentLookup.TryGetValue(u, out y) && y != x) { x.parentT = y; break; }
                }
            }

            // ---- the avatar's body axes, worked out from its rest joints exactly like the
            // file's, so "forward" and "up" mean the same thing on both ----
            Quaternion C = Quaternion.identity;
            {
                RTgt th, thd, tl, tr2;
                if (byHb.TryGetValue(HumanBodyBones.Hips, out th)
                    && (byHb.TryGetValue(HumanBodyBones.Head, out thd) || byHb.TryGetValue(HumanBodyBones.Neck, out thd))
                    && ((byHb.TryGetValue(HumanBodyBones.LeftUpperArm, out tl) && byHb.TryGetValue(HumanBodyBones.RightUpperArm, out tr2))
                        || (byHb.TryGetValue(HumanBodyBones.LeftUpperLeg, out tl) && byHb.TryGetValue(HumanBodyBones.RightUpperLeg, out tr2))))
                {
                    Vector3 ar = (tP[tr2.t] - tP[tl.t]).normalized;
                    Vector3 au = tP[thd.t] - tP[th.t];
                    au = (au - ar * Vector3.Dot(au, ar)).normalized;
                    Vector3 af = Vector3.Cross(ar, au);
                    if (ar.sqrMagnitude > 0.5f && au.sqrMagnitude > 0.5f && Vector3.Dot(af, rootRot * Vector3.forward) > 0.5f)
                        C = rootInv * FromCols(ar, au, af);
                }
            }
            Quaternion Cinv = Quaternion.Inverse(C), toBody = Cinv * rootInv;

            // ---- rest alignment: limbs copy the file's bone directions ----
            // A bone's own offsets come from the file's skeleton, turned into the rest pose's
            // frame: a bind pose taken on a slightly different skeleton cannot skew them.
            Quaternion[] W0 = new Quaternion[n]; Vector3[] P0 = new Vector3[n];
            s.Eval(-1f, W0, P0);
            Func<int, int, Vector3> SV = delegate(int a, int b)
            {
                return M.MultiplyVector(S[a] * (Quaternion.Inverse(W0[a]) * (P0[b] - P0[a])));
            };
            bool torso = !s.restKnown;
            int aligned = 0;
            for (int i = 0; i < tg.Count; i++)
            {
                RTgt x = tg[i];
                if (x.hb == HumanBodyBones.LastBone) continue;
                bool limb = IsLimbBone(x.hb), tor = torso && (IsTorsoBone(x.hb) || x.hb == HumanBodyBones.Hips);
                if (!limb && !tor) continue;
                HumanBodyBones aim = HumanBodyBones.LastBone;
                foreach (HumanBodyBones c in AimBones(x.hb))
                    if (byHb.ContainsKey(c)) { aim = c; break; }
                if (aim == HumanBodyBones.LastBone)
                {
                    // an end bone (fingertip, toes, a hand with no fingers) keeps its parent's turn
                    if (limb && x.parentT != null && x.parentT.hb != HumanBodyBones.LastBone && IsLimbBone(x.parentT.hb)) x.A = x.parentT.A;
                    continue;
                }
                Vector3 s0 = SV(x.node, byHb[aim].node);
                Vector3 g0 = toBody * (tP[byHb[aim].t] - tP[x.t]);
                Vector3 s1 = new Vector3(0f, 0f, 1f), g1 = s1;
                bool left = IsLeftSide(x.hb);
                if (x.hb == HumanBodyBones.LeftFoot || x.hb == HumanBodyBones.RightFoot) { s1 = new Vector3(1f, 0f, 0f); g1 = s1; }
                else if (IsHandPart(x.hb))
                {
                    if (IsThumb(x.hb)) HandAim(s, SV, byHb, tP, toBody, left, out s1, out g1);
                    else Palm(s, SV, byHb, tP, toBody, left, out s1, out g1);
                }
                x.A = AlignQ(s0, s1, g0, g1);
                if (TRACE) Debug.Log("[PoseStudio] align " + x.hb + " to " + aim + " file " + s0.normalized.ToString("F3") + " avatar " + g0.normalized.ToString("F3")
                    + " turn " + Quaternion.Angle(Quaternion.identity, x.A).ToString("0.0") + " node " + s.names[x.node] + ">" + s.names[byHb[aim].node]);
                aligned++;
            }

            // ---- frames ----
            float dur = Mathf.Max(0f, s.duration);
            float fps = s.frameRate >= 10f && s.frameRate <= 120f ? s.frameRate : OUT_FPS;
            if (fps > 60f) fps = 60f;
            if (dur * fps + 1 > MAX_KEYS) fps = (MAX_KEYS - 1) / Mathf.Max(dur, 1e-3f);
            int frames = Mathf.Clamp(Mathf.CeilToInt(dur * fps - 1e-3f) + 1, 1, MAX_KEYS);
            float dt = 1f / fps;

            Quaternion[] W = new Quaternion[n]; Vector3[] P = new Vector3[n];
            Quaternion[] Sinv = new Quaternion[n];
            for (int i = 0; i < n; i++) Sinv[i] = Quaternion.Inverse(S[i]);
            for (int i = 0; i < tg.Count; i++) tg[i].D = new Quaternion[frames];
            Vector3[] hipMove = new Vector3[frames];
            int hipNode; bool hasHips = s.human.TryGetValue(HumanBodyBones.Hips, out hipNode);

            // sizes: file vs avatar
            float lenScale = 1f;
            {
                Vector3 a, b; RTgt th, thd;
                if (HumanPos(s, Pr, out a, HumanBodyBones.Hips) && HumanPos(s, Pr, out b, HumanBodyBones.Head, HumanBodyBones.Neck)
                    && byHb.TryGetValue(HumanBodyBones.Hips, out th) && (byHb.TryGetValue(HumanBodyBones.Head, out thd) || byHb.TryGetValue(HumanBodyBones.Neck, out thd)))
                {
                    float sl = (b - a).magnitude, tl = (tP[thd.t] - tP[th.t]).magnitude;
                    if (sl > 1e-6f && tl > 1e-6f) lenScale = tl / sl;
                }
            }
            for (int i = 0; i < tg.Count; i++) if (tg[i].hb == HumanBodyBones.LastBone) tg[i].pos = new Vector3[frames];

            for (int f = 0; f < frames; f++)
            {
                s.Eval(Mathf.Min(f * dt, dur), W, P);
                for (int i = 0; i < tg.Count; i++)
                {
                    RTgt x = tg[i];
                    x.D[f] = C * (Conj(M, W[x.node] * Sinv[x.node]) * x.A) * Cinv;
                    if (x.pos != null)
                    {
                        int sp = s.parent[x.node];
                        if (sp >= 0 && sp < n && x.t.parent != null && tR.ContainsKey(x.t.parent))
                        {
                            Vector3 v = Quaternion.Inverse(W[sp]) * (P[x.node] - P[sp]);
                            Vector3 v0 = Sinv[sp] * (Pr[x.node] - Pr[sp]);
                            Vector3 body = M.MultiplyVector(S[sp] * (v - v0)) * lenScale;
                            Vector3 wv = rootRot * (C * body);
                            Vector3 lv = Quaternion.Inverse(tR[x.t.parent]) * wv;
                            Vector3 ps = x.t.parent.lossyScale;
                            if (Mathf.Abs(ps.x) > 1e-6f && Mathf.Abs(ps.y) > 1e-6f && Mathf.Abs(ps.z) > 1e-6f)
                                lv = new Vector3(lv.x / ps.x, lv.y / ps.y, lv.z / ps.z);
                            x.pos[f] = lv;
                        }
                    }
                }
                if (hasHips) hipMove[f] = C * M.MultiplyVector(P[hipNode] - Pr[hipNode]);
            }

            // hips height: file vs avatar, so a bounce scales to the body
            float hipScale = 1f;
            RTgt hipT; byHb.TryGetValue(HumanBodyBones.Hips, out hipT);
            if (hasHips && hipT != null)
            {
                Vector3 pfoot;
                float srcH = 0f, dstH = 0f;
                if (HumanPos(s, Pr, out pfoot, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot))
                    srcH = Vector3.Dot(Pr[hipNode] - pfoot, up);
                RTgt tf;
                if (byHb.TryGetValue(HumanBodyBones.LeftFoot, out tf) || byHb.TryGetValue(HumanBodyBones.RightFoot, out tf))
                    dstH = Vector3.Dot(tP[hipT.t] - tP[tf.t], rootRot * Vector3.up);
                else
                {
                    Transform tf2 = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                    if (tf2 != null && tP.ContainsKey(tf2)) dstH = Vector3.Dot(tP[hipT.t] - tP[tf2], rootRot * Vector3.up);
                }
                if (srcH > 1e-5f && dstH > 1e-5f) hipScale = dstH / srcH;
                else hipScale = lenScale;
            }
            float hipMax = 0f;
            for (int f = 0; f < frames; f++) hipMax = Mathf.Max(hipMax, (hipMove[f] * hipScale).magnitude);
            bool hipPos = hasHips && hipT != null && hipMax > 0.002f;

            // local change of each bone against its nearest animated ancestor ON THE AVATAR
            for (int i = 0; i < tg.Count; i++)
            {
                RTgt x = tg[i];
                x.L = new Quaternion[frames];
                for (int f = 0; f < frames; f++)
                {
                    Quaternion q = x.D[f];
                    if (x.parentT != null) q = Quaternion.Inverse(x.parentT.D[f]) * q;
                    q = Norm(q);
                    if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    x.L[f] = q;
                }
                if (x.pos != null)
                {
                    float worst = 0f;
                    for (int f = 0; f < frames; f++) worst = Mathf.Max(worst, x.pos[f].magnitude * (x.t.parent != null ? x.t.parent.lossyScale.y : 1f));
                    x.usePos = worst > 0.0005f;
                }
            }

            // ---- the item ----
            PoseItem it = new PoseItem();
            it.name = name; it.type = "animation"; it.active = false; it.useKeyframes = true; it.blendTime = 0.3f;
            it.bones = new List<BoneTarget>();
            it.blendshapes = new List<BlendTarget>();
            it.retarget = true;
            it.fromRest = true;
            it.rigRef = new RigRef();
            float[] raf = new float[] { rootRot.x, rootRot.y, rootRot.z, rootRot.w };
            for (int i = 0; i < tg.Count; i++)
            {
                RTgt x = tg[i];
                BoneTarget bt = new BoneTarget();
                bt.bone = x.key; bt.useRotation = true; bt.useScale = false;
                bt.usePosition = (x == hipT && hipPos) || x.usePos;
                it.bones.Add(bt);
                // the change is in avatar body terms: the avatar root's turn is its "rest"
                it.rigRef.restRot[bt.bone] = (float[])raf.Clone();
            }
            if (morphs == null) morphs = new List<BlendTrack>();
            foreach (BlendTrack m in morphs)
            {
                BlendTarget bl = new BlendTarget(); bl.mesh = m.mesh ?? ""; bl.shape = m.shape; bl.weight = 100f;
                it.blendshapes.Add(bl);
            }
            it.keyframes = new List<PoseKeyframe>();
            for (int f = 0; f < frames; f++)
            {
                PoseKeyframe kf = new PoseKeyframe();
                kf.seconds = (float)Math.Round(dt, 5);
                kf.channels = new List<KeyframeChannel>();
                for (int i = 0; i < tg.Count; i++)
                {
                    RTgt x = tg[i];
                    Quaternion q = x.L[f];
                    KeyframeChannel c = new KeyframeChannel();
                    c.id = KeyChannels.BoneId(x.key);
                    c.quat = new float[] { q.x, q.y, q.z, q.w };
                    if (x == hipT && hipPos)
                    {
                        Vector3 v = hipMove[f] * hipScale;
                        c.position = new float[] { v.x, v.y, v.z };
                    }
                    else if (x.usePos)
                    {
                        Vector3 v = x.pos[f];
                        c.position = new float[] { v.x, v.y, v.z };
                    }
                    kf.channels.Add(c);
                }
                float time = f * dt;
                for (int mi = 0; mi < morphs.Count; mi++)
                {
                    KeyframeChannel c = new KeyframeChannel();
                    c.id = KeyChannels.BlendId(it.blendshapes[mi].mesh, morphs[mi].shape);
                    c.weight = Mathf.Clamp(morphs[mi].Sample(time) * 100f, 0f, 100f);
                    kf.channels.Add(c);
                }
                it.keyframes.Add(kf);
            }
            note = " " + nBody + " body bones from " + s.human.Count + " found in the file"
                 + (nExtra > 0 ? ", " + nExtra + " more by name" : "")
                 + (hipPos ? ", hips move too" : "") + "." + axNote;
            return it;
        }

        // The avatar's spine pieces take the file's joints at the same height between the hips
        // and the neck, so a one-piece spine follows the file's upper back, not its lowest joint.
        static void MatchSpineByHeight(SrcSkel s, List<RTgt> tg, Dictionary<HumanBodyBones, RTgt> byHb,
                                       Dictionary<Transform, Vector3> tP)
        {
            RTgt th, tn;
            int sh, sn;
            if (!byHb.TryGetValue(HumanBodyBones.Hips, out th) || !byHb.TryGetValue(HumanBodyBones.Neck, out tn)) return;
            if (!s.human.TryGetValue(HumanBodyBones.Hips, out sh) || !s.human.TryGetValue(HumanBodyBones.Neck, out sn)) return;
            if (!IsAncestor(s, sh, sn)) return;
            List<int> src = Between(s, sh, sn);
            if (src.Count == 0) return;
            Quaternion[] W = new Quaternion[s.names.Count]; Vector3[] P = new Vector3[s.names.Count];
            s.Eval(-1f, W, P);
            Vector3 sAxis = P[sn] - P[sh];
            float sLen = sAxis.sqrMagnitude;
            Vector3 tAxis = tP[tn.t] - tP[th.t];
            float tLen = tAxis.sqrMagnitude;
            if (sLen < 1e-12f || tLen < 1e-12f) return;
            HumanBodyBones[] chain = { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest };
            int from = 0;
            foreach (HumanBodyBones hb in chain)
            {
                RTgt x; if (!byHb.TryGetValue(hb, out x)) continue;
                float h = Vector3.Dot(tP[x.t] - tP[th.t], tAxis) / tLen;
                int best = -1; float bd = float.MaxValue;
                for (int i = from; i < src.Count; i++)
                {
                    float d = Mathf.Abs(Vector3.Dot(P[src[i]] - P[sh], sAxis) / sLen - h);
                    if (d < bd) { bd = d; best = i; }
                }
                if (best < 0) break;
                x.node = src[best];
                from = best + 1;
            }
        }

        // Palm width (index to little finger) on both rigs, in body terms.
        static void Palm(SrcSkel s, Func<int, int, Vector3> SV, Dictionary<HumanBodyBones, RTgt> byHb,
                         Dictionary<Transform, Vector3> tP, Quaternion rootInv, bool left, out Vector3 s1, out Vector3 g1)
        {
            HumanBodyBones[] a = left
                ? new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal }
                : new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal };
            HumanBodyBones[] b = left
                ? new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftRingProximal }
                : new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightRingProximal };
            s1 = g1 = new Vector3(0f, 0f, 1f);
            for (int i = 0; i < a.Length; i++)
                for (int j = 0; j < b.Length; j++)
                {
                    if (!byHb.ContainsKey(a[i]) || !byHb.ContainsKey(b[j])) continue;
                    HumanBodyBones hnd = left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
                    if (!byHb.ContainsKey(hnd)) return;
                    s1 = SV(byHb[hnd].node, byHb[b[j]].node) - SV(byHb[hnd].node, byHb[a[i]].node);
                    g1 = rootInv * (tP[byHb[b[j]].t] - tP[byHb[a[i]].t]);
                    return;
                }
        }

        // The hand's own direction (wrist to middle finger), used to set a thumb's twist.
        static void HandAim(SrcSkel s, Func<int, int, Vector3> SV, Dictionary<HumanBodyBones, RTgt> byHb,
                            Dictionary<Transform, Vector3> tP, Quaternion rootInv, bool left, out Vector3 s1, out Vector3 g1)
        {
            HumanBodyBones h = left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
            s1 = g1 = new Vector3(0f, 0f, 1f);
            if (!byHb.ContainsKey(h)) return;
            foreach (HumanBodyBones c in AimBones(h))
                if (byHb.ContainsKey(c))
                {
                    s1 = SV(byHb[h].node, byHb[c].node);
                    g1 = rootInv * (tP[byHb[c].t] - tP[byHb[h].t]);
                    return;
                }
        }

        // Animated bones outside the humanoid set (jaw, brows, hair, tails, props) that the avatar
        // has under the same name, ignoring prefixes, case and separators.
        static void ExtraTargets(SrcSkel s, GameObject avatar, Animator anim, List<RTgt> tg, Dictionary<Transform, RTgt> byT,
                                 Dictionary<Transform, Transform> modelOf)
        {
            HashSet<Transform> human = new HashSet<Transform>();
            for (int b = 0; b < (int)HumanBodyBones.LastBone; b++)
            {
                Transform t = anim.GetBoneTransform((HumanBodyBones)b);
                if (t != null) human.Add(t);
            }
            foreach (Transform t in modelOf.Values) human.Add(t);
            Dictionary<string, Transform> av = new Dictionary<string, Transform>();
            HashSet<string> twice = new HashSet<string>();
            Transform[] all = avatar.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == avatar.transform || human.Contains(t) || IsControlBone(t)) continue;
                if (t.GetComponent<Renderer>() != null) continue;
                string k = NormBoneName(t.name);
                if (k.Length == 0) continue;
                if (av.ContainsKey(k)) twice.Add(k); else av[k] = t;
            }
            HashSet<int> used = new HashSet<int>(s.human.Values);
            for (int i = 0; i < s.names.Count; i++)
            {
                if (used.Contains(i) || !s.joint[i]) continue;
                if (!s.rot.ContainsKey(i) && !s.pos.ContainsKey(i)) continue;
                string k = NormBoneName(s.names[i]);
                Transform t;
                if (twice.Contains(k) || !av.TryGetValue(k, out t) || byT.ContainsKey(t)) continue;
                HumanBodyBones clash;
                if (Enum.TryParse(t.name, true, out clash)) continue;   // would be read as a body bone
                RTgt x = new RTgt(); x.key = t.name; x.t = t; x.node = i;
                tg.Add(x); byT[t] = x;
            }
        }

        public static string NormBoneName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string n = raw;
            int c = Math.Max(n.LastIndexOf(':'), n.LastIndexOf('|'));
            if (c >= 0 && c < n.Length - 1) n = n.Substring(c + 1);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < n.Length; i++) if (char.IsLetterOrDigit(n[i])) sb.Append(char.ToLowerInvariant(n[i]));
            return sb.ToString();
        }

        // ================================ VRMA as a skeleton ================================
        static SrcSkel VrmaSkel(JObject gltf, JArray accessors, JArray views, byte[] bin)
        {
            SrcSkel s = new SrcSkel();
            s.restKnown = true;                  // a VRMA's node defaults are its rest pose
            JArray nodes = (JArray)gltf["nodes"];
            if (nodes == null) return s;
            int[] par = new int[nodes.Count];
            for (int i = 0; i < par.Length; i++) par[i] = -1;
            for (int i = 0; i < nodes.Count; i++)
            {
                JArray ch = nodes[i]["children"] as JArray;
                if (ch != null) foreach (JToken c in ch) { int k = c.Value<int>(); if (k >= 0 && k < par.Length) par[k] = i; }
            }
            for (int i = 0; i < nodes.Count; i++)
            {
                JObject nd = (JObject)nodes[i];
                Vector3 t = Vec(nd["translation"] as JArray, Vector3.zero);
                JArray r = nd["rotation"] as JArray;
                Quaternion q = r != null && r.Count == 4
                    ? Norm(new Quaternion(r[0].Value<float>(), r[1].Value<float>(), r[2].Value<float>(), r[3].Value<float>()))
                    : Quaternion.identity;
                Vector3 sc = Vec(nd["scale"] as JArray, Vector3.one);
                s.Add(nd["name"] != null ? (string)nd["name"] : ("node" + i), par[i], t, q, sc);
            }
            JToken hb = gltf.SelectToken("extensions.VRMC_vrm_animation.humanoid.humanBones");
            if (hb != null)
                foreach (JProperty prop in ((JObject)hb).Properties())
                {
                    HumanBodyBones bone; if (!VrmHuman(prop.Name, out bone)) continue;
                    JObject v = prop.Value as JObject;
                    int node = v != null ? (v.Value<int?>("node") ?? -1) : -1;
                    if (node >= 0 && node < nodes.Count && !s.human.ContainsKey(bone)) s.human[bone] = node;
                }

            JArray anims = (JArray)gltf["animations"];
            if (anims == null || anims.Count == 0) return s;
            JObject a0 = (JObject)anims[0];
            JArray channels = (JArray)a0["channels"]; JArray samplers = (JArray)a0["samplers"];
            float step = 0f;
            foreach (JToken chT in channels)
            {
                JObject ch = (JObject)chT;
                string path = ch.SelectToken("target.path") != null ? (string)ch.SelectToken("target.path") : "";
                if (path != "rotation" && path != "translation" && path != "scale") continue;
                JToken nt = ch.SelectToken("target.node");
                if (nt == null) continue;
                int node = nt.Value<int>();
                if (node < 0 || node >= nodes.Count) continue;
                JObject sm = (JObject)samplers[ch["sampler"].Value<int>()];
                bool cubic = sm["interpolation"] != null && (string)sm["interpolation"] == "CUBICSPLINE";
                int comps = path == "rotation" ? 4 : 3;
                float[] times = ReadFloats(accessors, views, bin, sm["input"].Value<int>(), 1);
                float[] vals = ReadFloats(accessors, views, bin, sm["output"].Value<int>(), comps);
                int stride = comps * (cubic ? 3 : 1), off = cubic ? comps : 0;
                int cnt = Mathf.Min(times.Length, vals.Length / stride);
                if (cnt <= 0) continue;
                float[] tt = new float[cnt];
                Array.Copy(times, tt, cnt);
                for (int k = 0; k < cnt; k++) if (tt[k] > s.duration) s.duration = tt[k];
                if (cnt > 1) { float d = (tt[cnt - 1] - tt[0]) / (cnt - 1); if (d > 1e-4f && (step == 0f || d < step)) step = d; }
                if (path == "rotation")
                {
                    RotTrack rt = new RotTrack(); rt.t = tt; rt.q = new Quaternion[cnt];
                    for (int k = 0; k < cnt; k++)
                    {
                        int b = k * stride + off;
                        Quaternion q = Norm(new Quaternion(vals[b], vals[b + 1], vals[b + 2], vals[b + 3]));
                        if (k > 0 && Quaternion.Dot(q, rt.q[k - 1]) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        rt.q[k] = q;
                    }
                    s.rot[node] = rt;
                }
                else
                {
                    PosTrack pt = new PosTrack(); pt.t = tt; pt.v = new Vector3[cnt];
                    for (int k = 0; k < cnt; k++) { int b = k * stride + off; pt.v[k] = new Vector3(vals[b], vals[b + 1], vals[b + 2]); }
                    if (path == "translation") s.pos[node] = pt; else s.scl[node] = pt;
                }
            }
            if (step > 0f) s.frameRate = Mathf.Round(1f / step);
            return s;
        }

        static Vector3 Vec(JArray a, Vector3 dflt)
        {
            if (a == null || a.Count < 3) return dflt;
            return new Vector3(a[0].Value<float>(), a[1].Value<float>(), a[2].Value<float>());
        }
    }
}
