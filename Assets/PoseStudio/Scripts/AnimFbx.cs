using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace PoseStudio
{
    // ---------------------------------------------------------------------------
    // FBX animation, binary or ASCII (FBX 2011 / 7.x layout and newer). Every take in the
    // file becomes its own item. Nodes are evaluated the way the FBX SDK and Blender do
    // it (rotation order, pre/post rotation, pivots and offsets, scale), the rest pose comes
    // from the bind pose or the skin clusters, and the face's blendshape curves come along.
    // ---------------------------------------------------------------------------
    public static partial class AnimImport
    {
        class FbxNode
        {
            public string name;
            public List<object> props = new List<object>();
            public List<FbxNode> kids = new List<FbxNode>();
            public FbxNode Kid(string n) { for (int i = 0; i < kids.Count; i++) if (kids[i].name == n) return kids[i]; return null; }
        }

        static FbxNode ParseFbx(byte[] d)
        {
            string magic = Encoding.ASCII.GetString(d, 0, Math.Min(20, d.Length));
            if (magic.StartsWith("Kaydara FBX Binary")) return ParseFbxBinary(d);
            return ParseFbxAscii(Encoding.UTF8.GetString(d));
        }

        // ---------------------------------- binary ----------------------------------
        static FbxNode ParseFbxBinary(byte[] d)
        {
            uint ver = BitConverter.ToUInt32(d, 23);
            FbxNode root = new FbxNode(); root.name = "";
            int p = 27;
            while (p < d.Length - 13)
            {
                FbxNode k = ReadFbxNode(d, ref p, ver);
                if (k == null) break;
                root.kids.Add(k);
            }
            return root;
        }

        static FbxNode ReadFbxNode(byte[] d, ref int p, uint ver)
        {
            bool big = ver >= 7500;
            long end, nprops;
            if (big) { end = (long)BitConverter.ToUInt64(d, p); nprops = (long)BitConverter.ToUInt64(d, p + 8); p += 24; }
            else { end = BitConverter.ToUInt32(d, p); nprops = BitConverter.ToUInt32(d, p + 4); p += 12; }
            int nl = d[p]; p++;
            if (end == 0) return null;
            FbxNode n = new FbxNode();
            n.name = Encoding.ASCII.GetString(d, p, nl); p += nl;
            for (long i = 0; i < nprops; i++) n.props.Add(ReadFbxProp(d, ref p));
            while (p < end)
            {
                FbxNode k = ReadFbxNode(d, ref p, ver);
                if (k == null) break;
                n.kids.Add(k);
            }
            p = (int)end;
            return n;
        }

        static object ReadFbxProp(byte[] d, ref int p)
        {
            char t = (char)d[p]; p++;
            switch (t)
            {
                case 'Y': { short v = BitConverter.ToInt16(d, p); p += 2; return (long)v; }
                case 'C': { bool v = d[p] != 0; p += 1; return v ? 1L : 0L; }
                case 'I': { int v = BitConverter.ToInt32(d, p); p += 4; return (long)v; }
                case 'F': { float v = BitConverter.ToSingle(d, p); p += 4; return (double)v; }
                case 'D': { double v = BitConverter.ToDouble(d, p); p += 8; return v; }
                case 'L': { long v = BitConverter.ToInt64(d, p); p += 8; return v; }
                case 'S':
                case 'R':
                {
                    int len = BitConverter.ToInt32(d, p); p += 4;
                    object o = t == 'S' ? (object)Encoding.UTF8.GetString(d, p, len) : (object)len;
                    p += len; return o;
                }
                case 'f': case 'd': case 'l': case 'i': case 'b':
                {
                    int count = BitConverter.ToInt32(d, p), enc = BitConverter.ToInt32(d, p + 4), clen = BitConverter.ToInt32(d, p + 8);
                    p += 12;
                    int es = (t == 'd' || t == 'l') ? 8 : (t == 'b' ? 1 : 4);
                    byte[] raw;
                    if (enc == 1) raw = Inflate(d, p, clen, count * es);
                    else { raw = new byte[count * es]; Array.Copy(d, p, raw, 0, raw.Length); }
                    p += clen;
                    if (t == 'd') { double[] a = new double[count]; for (int i = 0; i < count; i++) a[i] = BitConverter.ToDouble(raw, i * 8); return a; }
                    if (t == 'f') { double[] a = new double[count]; for (int i = 0; i < count; i++) a[i] = BitConverter.ToSingle(raw, i * 4); return a; }
                    if (t == 'l') { long[] a = new long[count]; for (int i = 0; i < count; i++) a[i] = BitConverter.ToInt64(raw, i * 8); return a; }
                    if (t == 'i') { long[] a = new long[count]; for (int i = 0; i < count; i++) a[i] = BitConverter.ToInt32(raw, i * 4); return a; }
                    return raw;
                }
            }
            throw new Exception("unknown FBX property type '" + t + "'");
        }

        static byte[] Inflate(byte[] d, int off, int len, int outLen)
        {
            // zlib: 2 header bytes, then plain deflate
            byte[] o = new byte[outLen];
            using (MemoryStream ms = new MemoryStream(d, off + 2, len - 2))
            using (DeflateStream ds = new DeflateStream(ms, CompressionMode.Decompress))
            {
                int got = 0;
                while (got < outLen) { int r = ds.Read(o, got, outLen - got); if (r <= 0) break; got += r; }
            }
            return o;
        }

        // ---------------------------------- ASCII ----------------------------------
        // Same tree as the binary reader: integers come back as long, reals as double, arrays
        // ("*N { a: ... }") as long[] or double[].
        static FbxNode ParseFbxAscii(string s)
        {
            if (s.IndexOf("Objects:", StringComparison.Ordinal) < 0 && s.IndexOf("FBXHeaderExtension", StringComparison.Ordinal) < 0)
                throw new Exception("this is not an FBX file");
            FbxNode root = new FbxNode(); root.name = "";
            int p = 0;
            AsciiBlock(s, ref p, root, 0);
            return root;
        }

        static void AsciiBlock(string s, ref int p, FbxNode parent, int depth)
        {
            while (p < s.Length)
            {
                AsciiSkip(s, ref p, true);
                if (p >= s.Length) return;
                char c = s[p];
                if (c == '}') { p++; if (depth > 0) return; continue; }
                if (!(char.IsLetter(c) || c == '_')) { p++; continue; }
                int st = p;
                while (p < s.Length && (char.IsLetterOrDigit(s[p]) || s[p] == '_' || s[p] == '|' || s[p] == '-')) p++;
                string name = s.Substring(st, p - st);
                AsciiSkip(s, ref p, false);
                if (p >= s.Length || s[p] != ':') continue;
                p++;
                FbxNode n = new FbxNode(); n.name = name;
                parent.kids.Add(n);
                AsciiProps(s, ref p, n, depth);
            }
        }

        static void AsciiSkip(string s, ref int p, bool lines)
        {
            while (p < s.Length)
            {
                char c = s[p];
                if (c == ' ' || c == '\t') { p++; continue; }
                if (lines && (c == '\r' || c == '\n')) { p++; continue; }
                if (lines && c == ';') { while (p < s.Length && s[p] != '\n') p++; continue; }
                break;
            }
        }

        static void AsciiProps(string s, ref int p, FbxNode n, int depth)
        {
            while (p < s.Length)
            {
                AsciiSkip(s, ref p, false);
                if (p >= s.Length) return;
                char c = s[p];
                if (c == '\r' || c == '\n' || c == ';' || c == '}') return;
                if (c == '{') { p++; AsciiBlock(s, ref p, n, depth + 1); return; }
                if (c == '"')
                {
                    int e = s.IndexOf('"', p + 1); if (e < 0) e = s.Length;
                    n.props.Add(s.Substring(p + 1, e - p - 1).Replace("&quot;", "\""));
                    p = Math.Min(s.Length, e + 1);
                }
                else if (c == '*')
                {
                    p++;
                    while (p < s.Length && char.IsDigit(s[p])) p++;
                    AsciiSkip(s, ref p, true);
                    if (p < s.Length && s[p] == '{')
                    {
                        p++;
                        int e = s.IndexOf('}', p); if (e < 0) e = s.Length;
                        string body = s.Substring(p, e - p);
                        p = Math.Min(s.Length, e + 1);
                        int colon = body.IndexOf(':');
                        if (colon >= 0) body = body.Substring(colon + 1);
                        n.props.Add(AsciiArray(body));
                    }
                    return;
                }
                else
                {
                    int st = p;
                    while (p < s.Length && s[p] != ',' && s[p] != '\r' && s[p] != '\n' && s[p] != '{' && s[p] != '}' && s[p] != ';') p++;
                    string tok = s.Substring(st, p - st).Trim();
                    if (tok.Length > 0) n.props.Add(AsciiValue(tok));
                }
                AsciiSkip(s, ref p, false);
                if (p < s.Length && s[p] == ',') { p++; AsciiSkip(s, ref p, true); continue; }
            }
        }

        static object AsciiValue(string tok)
        {
            long l;
            if (long.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) return l;
            double d;
            if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return tok;
        }

        static object AsciiArray(string body)
        {
            string[] parts = body.Split(new char[] { ',', '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            bool real = false;
            for (int i = 0; i < parts.Length && !real; i++)
                if (parts[i].IndexOf('.') >= 0 || parts[i].IndexOf('e') >= 0 || parts[i].IndexOf('E') >= 0) real = true;
            if (real)
            {
                double[] a = new double[parts.Length];
                for (int i = 0; i < parts.Length; i++) double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out a[i]);
                return a;
            }
            long[] b = new long[parts.Length];
            for (int i = 0; i < parts.Length; i++) long.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out b[i]);
            return b;
        }

        // ---------------------------------- values ----------------------------------
        static long[] ToLongs(object o)
        {
            long[] l = o as long[]; if (l != null) return l;
            double[] d = o as double[];
            if (d != null) { l = new long[d.Length]; for (int i = 0; i < d.Length; i++) l[i] = (long)Math.Round(d[i]); return l; }
            return null;
        }

        static double[] ToDoubles(object o)
        {
            double[] d = o as double[]; if (d != null) return d;
            long[] l = o as long[];
            if (l != null) { d = new double[l.Length]; for (int i = 0; i < l.Length; i++) d[i] = l[i]; return d; }
            return null;
        }

        static object FirstProp(FbxNode n) { return n != null && n.props.Count > 0 ? n.props[0] : null; }

        static string FbxName(object o)
        {
            string s = o as string;
            if (s == null) return "";
            int z = s.IndexOf('\0');
            if (z >= 0) s = s.Substring(0, z);
            int c = s.IndexOf("::");
            if (c >= 0) s = s.Substring(c + 2);   // ASCII-style "Model::Name"
            return s;
        }

        static double Num(object o) { if (o is double) return (double)o; if (o is long) return (long)o; return 0.0; }

        class FbxModel
        {
            public long id; public string name, kind = "";
            public Vector3 t = Vector3.zero, r = Vector3.zero, s = Vector3.one, pre = Vector3.zero, post = Vector3.zero;
            public Vector3 rOff = Vector3.zero, rPiv = Vector3.zero, sOff = Vector3.zero, sPiv = Vector3.zero;
            public int order; public bool rotActive;
        }

        static Dictionary<string, FbxNode> Props70(FbxNode n)
        {
            Dictionary<string, FbxNode> m = new Dictionary<string, FbxNode>();
            FbxNode p70 = n.Kid("Properties70");
            if (p70 == null) return m;
            for (int i = 0; i < p70.kids.Count; i++)
            {
                FbxNode p = p70.kids[i];
                if (p.name == "P" && p.props.Count > 0) m[p.props[0] as string ?? ""] = p;
            }
            return m;
        }

        static Vector3 P3(Dictionary<string, FbxNode> m, string key, Vector3 dflt)
        {
            FbxNode p; if (!m.TryGetValue(key, out p) || p.props.Count < 7) return dflt;
            return new Vector3((float)Num(p.props[4]), (float)Num(p.props[5]), (float)Num(p.props[6]));
        }

        static double P1(Dictionary<string, FbxNode> m, string key, double dflt)
        {
            FbxNode p; if (!m.TryGetValue(key, out p) || p.props.Count < 5) return dflt;
            return Num(p.props[4]);
        }

        // Euler (degrees) in an FBX rotation order; the first letter turns first.
        static Quaternion FbxEuler(Vector3 e, int order)
        {
            string[] orders = { "XYZ", "XZY", "YZX", "YXZ", "ZXY", "ZYX" };
            string o = orders[order >= 0 && order < 6 ? order : 0];
            Quaternion q = Quaternion.identity;
            for (int i = 0; i < 3; i++)
            {
                char c = o[i];
                Quaternion a = c == 'X' ? AxisQ(e.x, 1, 0, 0) : (c == 'Y' ? AxisQ(e.y, 0, 1, 0) : AxisQ(e.z, 0, 0, 1));
                q = a * q;
            }
            return q;
        }

        static Quaternion AxisQ(float deg, float x, float y, float z)
        {
            float h = deg * Mathf.Deg2Rad * 0.5f, s = Mathf.Sin(h);
            return new Quaternion(x * s, y * s, z * s, Mathf.Cos(h));
        }

        // Rpre * R * Rpost^-1. Rotation order, pre- and post-rotation only count when
        // RotationActive is set, exactly as the FBX SDK and Blender read them.
        static Quaternion FbxLocalRot(FbxModel m, Vector3 euler)
        {
            if (!m.rotActive) return FbxEuler(euler, 0);
            return FbxEuler(m.pre, 0) * FbxEuler(euler, m.order) * Quaternion.Inverse(FbxEuler(m.post, 0));
        }

        // ---------------------------------- scene ----------------------------------
        class FbxScene
        {
            public Dictionary<long, FbxModel> models = new Dictionary<long, FbxModel>();
            public List<long> modelIds = new List<long>();
            public Dictionary<long, long> modelParent = new Dictionary<long, long>();
            public Dictionary<long, FbxNode> curveNodes = new Dictionary<long, FbxNode>();
            public Dictionary<long, FbxNode> curves = new Dictionary<long, FbxNode>();
            public Dictionary<long, string> stacks = new Dictionary<long, string>();
            public List<long> stackOrder = new List<long>();
            public HashSet<long> layers = new HashSet<long>();
            public Dictionary<long, double[]> bind = new Dictionary<long, double[]>();     // BindPose world matrices
            public Dictionary<long, double[]> link = new Dictionary<long, double[]>();     // skin cluster TransformLink
            public Dictionary<long, KeyValuePair<long, string>> nodeTarget = new Dictionary<long, KeyValuePair<long, string>>();
            public Dictionary<long, Dictionary<string, long>> nodeCurves = new Dictionary<long, Dictionary<string, long>>();
            public Dictionary<long, long> nodeLayer = new Dictionary<long, long>();
            public Dictionary<long, long> layerStack = new Dictionary<long, long>();
            public Dictionary<long, string> shapeChans = new Dictionary<long, string>();
            public Dictionary<long, long> shapeTarget = new Dictionary<long, long>();
        }

        class FbxTake { public long id; public string name = ""; public double start = double.MaxValue, end = double.MinValue; public int curves; }

        const double FBX_TICKS = 46186158000.0;

        static FbxScene ReadFbxScene(FbxNode root)
        {
            FbxScene sc = new FbxScene();
            FbxNode objs = root.Kid("Objects");
            FbxNode conns = root.Kid("Connections");
            if (objs == null) throw new Exception("the file has no objects");
            Dictionary<long, double[]> clusters = new Dictionary<long, double[]>();
            int oldModels = 0;
            for (int i = 0; i < objs.kids.Count; i++)
            {
                FbxNode o = objs.kids[i];
                if (o.props.Count < 1 || !(o.props[0] is long))
                {
                    if (o.name == "Model") oldModels++;
                    continue;
                }
                long id = (long)o.props[0];
                if (o.name == "Model")
                {
                    FbxModel m = new FbxModel(); m.id = id; m.name = FbxName(o.props.Count > 1 ? o.props[1] : null);
                    m.kind = o.props.Count > 2 ? (o.props[2] as string ?? "") : "";
                    Dictionary<string, FbxNode> pm = Props70(o);
                    m.t = P3(pm, "Lcl Translation", Vector3.zero);
                    m.r = P3(pm, "Lcl Rotation", Vector3.zero);
                    m.s = P3(pm, "Lcl Scaling", Vector3.one);
                    m.pre = P3(pm, "PreRotation", Vector3.zero);
                    m.post = P3(pm, "PostRotation", Vector3.zero);
                    m.rOff = P3(pm, "RotationOffset", Vector3.zero);
                    m.rPiv = P3(pm, "RotationPivot", Vector3.zero);
                    m.sOff = P3(pm, "ScalingOffset", Vector3.zero);
                    m.sPiv = P3(pm, "ScalingPivot", Vector3.zero);
                    m.order = (int)P1(pm, "RotationOrder", 0);
                    m.rotActive = P1(pm, "RotationActive", 0) != 0.0;
                    sc.models[id] = m; sc.modelIds.Add(id);
                }
                else if (o.name == "Deformer" && o.props.Count > 2 && (o.props[2] as string) == "BlendShapeChannel")
                    sc.shapeChans[id] = FbxName(o.props[1]);
                else if (o.name == "Deformer" && o.props.Count > 2 && (o.props[2] as string) == "Cluster")
                {
                    double[] tl = ToDoubles(FirstProp(o.Kid("TransformLink")));
                    if (tl != null && tl.Length == 16) clusters[id] = tl;
                }
                else if (o.name == "AnimationCurveNode") sc.curveNodes[id] = o;
                else if (o.name == "AnimationCurve") sc.curves[id] = o;
                else if (o.name == "AnimationStack") { sc.stacks[id] = FbxName(o.props.Count > 1 ? o.props[1] : null); sc.stackOrder.Add(id); }
                else if (o.name == "AnimationLayer") sc.layers.Add(id);
                else if (o.name == "Pose" && o.props.Count > 2 && (o.props[2] as string) == "BindPose")
                {
                    for (int k = 0; k < o.kids.Count; k++)
                    {
                        FbxNode pn = o.kids[k];
                        if (pn.name != "PoseNode") continue;
                        FbxNode nn = pn.Kid("Node"), mm = pn.Kid("Matrix");
                        object nid = FirstProp(nn);
                        double[] a = ToDoubles(FirstProp(mm));
                        if (a != null && a.Length == 16 && nid is long && !sc.bind.ContainsKey((long)nid)) sc.bind[(long)nid] = a;
                    }
                }
            }
            if (sc.models.Count == 0 && oldModels > 0)
                throw new Exception("this FBX uses the old 6.x layout; save it again as FBX 2011 or newer");

            if (conns != null)
                for (int i = 0; i < conns.kids.Count; i++)
                {
                    FbxNode c = conns.kids[i];
                    if (c.name != "C" || c.props.Count < 3) continue;
                    string kind = c.props[0] as string;
                    if (!(c.props[1] is long) || !(c.props[2] is long)) continue;
                    long child = (long)c.props[1], par = (long)c.props[2];
                    string prop = c.props.Count > 3 ? c.props[3] as string : null;
                    if (sc.models.ContainsKey(child) && (sc.models.ContainsKey(par) || par == 0) && kind == "OO") sc.modelParent[child] = par;
                    else if (sc.models.ContainsKey(child) && clusters.ContainsKey(par) && kind == "OO") { if (!sc.link.ContainsKey(child)) sc.link[child] = clusters[par]; }
                    else if (sc.curveNodes.ContainsKey(child) && sc.models.ContainsKey(par) && kind == "OP") sc.nodeTarget[child] = new KeyValuePair<long, string>(par, prop);
                    else if (sc.curveNodes.ContainsKey(child) && sc.shapeChans.ContainsKey(par) && kind == "OP" && prop == "DeformPercent") sc.shapeTarget[child] = par;
                    else if (sc.curves.ContainsKey(child) && sc.curveNodes.ContainsKey(par) && kind == "OP")
                    {
                        Dictionary<string, long> ax;
                        if (!sc.nodeCurves.TryGetValue(par, out ax)) { ax = new Dictionary<string, long>(); sc.nodeCurves[par] = ax; }
                        ax[prop ?? ""] = child;
                    }
                    else if (sc.curveNodes.ContainsKey(child) && sc.layers.Contains(par)) sc.nodeLayer[child] = par;
                    else if (sc.layers.Contains(child) && sc.stacks.ContainsKey(par)) sc.layerStack[child] = par;
                }
            return sc;
        }

        static long StackOf(FbxScene sc, long curveNode)
        {
            long st = 0, ly;
            if (sc.nodeLayer.TryGetValue(curveNode, out ly)) sc.layerStack.TryGetValue(ly, out st);
            return st;
        }

        static long[] KeyTimes(FbxScene sc, long curve)
        {
            FbxNode c; if (!sc.curves.TryGetValue(curve, out c)) return null;
            return ToLongs(FirstProp(c.Kid("KeyTime")));
        }

        static double[] KeyValues(FbxScene sc, long curve)
        {
            FbxNode c; if (!sc.curves.TryGetValue(curve, out c)) return null;
            return ToDoubles(FirstProp(c.Kid("KeyValueFloat")));
        }

        // Every take (animation stack) that moves something, in file order.
        static List<FbxTake> FbxTakes(FbxScene sc)
        {
            Dictionary<long, FbxTake> byId = new Dictionary<long, FbxTake>();
            List<long> cn = new List<long>(sc.nodeTarget.Keys);
            cn.AddRange(sc.shapeTarget.Keys);
            foreach (long node in cn)
            {
                Dictionary<string, long> ax;
                if (!sc.nodeCurves.TryGetValue(node, out ax)) continue;
                long st = StackOf(sc, node);
                FbxTake tk;
                if (!byId.TryGetValue(st, out tk))
                {
                    tk = new FbxTake(); tk.id = st;
                    string nm; tk.name = sc.stacks.TryGetValue(st, out nm) ? nm : "";
                    byId[st] = tk;
                }
                foreach (long cid in ax.Values)
                {
                    long[] times = KeyTimes(sc, cid);
                    if (times == null || times.Length == 0) continue;
                    tk.curves++;
                    tk.start = Math.Min(tk.start, times[0] / FBX_TICKS);
                    tk.end = Math.Max(tk.end, times[times.Length - 1] / FBX_TICKS);
                }
            }
            List<FbxTake> outl = new List<FbxTake>();
            foreach (long id in sc.stackOrder) { FbxTake tk; if (byId.TryGetValue(id, out tk) && tk.curves > 0) outl.Add(tk); }
            foreach (KeyValuePair<long, FbxTake> kv in byId) if (!outl.Contains(kv.Value) && kv.Value.curves > 0) outl.Add(kv.Value);
            return outl;
        }

        static void MatrixToRest(double[] a, out Quaternion r, out Vector3 p)
        {
            Vector3 cx = new Vector3((float)a[0], (float)a[1], (float)a[2]).normalized;
            Vector3 cy = new Vector3((float)a[4], (float)a[5], (float)a[6]);
            cy = (cy - cx * Vector3.Dot(cy, cx)).normalized;
            r = FromCols(cx, cy, Vector3.Cross(cx, cy));
            p = new Vector3((float)a[12], (float)a[13], (float)a[14]);
        }

        // The skeleton and one take's tracks.
        static SrcSkel FbxSkel(FbxScene sc, FbxTake take)
        {
            SrcSkel s = new SrcSkel();
            s.matchExtras = true;
            Dictionary<long, int> idx = new Dictionary<long, int>();
            bool anyLimb = false;
            foreach (long id in sc.modelIds) if (sc.models[id].kind == "LimbNode") { anyLimb = true; break; }
            foreach (long id in sc.modelIds)
            {
                FbxModel m = sc.models[id];
                int i = s.Add(m.name, -1, m.t, FbxLocalRot(m, m.r), m.s);
                s.pivA[i] = m.rOff + m.rPiv;
                s.pivB[i] = -m.rPiv + m.sOff + m.sPiv;
                s.pivC[i] = -m.sPiv;
                string k = m.kind;
                s.joint[i] = anyLimb
                    ? (k == "LimbNode" || k == "Root" || sc.link.ContainsKey(id))
                    : (k != "Mesh" && k != "Camera" && k != "Light" && k != "Camera Switcher");
                idx[id] = i;
            }
            foreach (long id in sc.modelIds)
            {
                long par;
                if (sc.modelParent.TryGetValue(id, out par) && idx.ContainsKey(par)) s.parent[idx[id]] = idx[par];
            }

            // rest: the bind pose, else the skin clusters
            foreach (long id in sc.modelIds)
            {
                double[] a;
                if (!sc.bind.TryGetValue(id, out a) && !sc.link.TryGetValue(id, out a)) continue;
                Quaternion r; Vector3 p;
                MatrixToRest(a, out r, out p);
                s.bindWorldRot[idx[id]] = r;
                s.bindWorldPos[idx[id]] = p;
            }
            s.restKnown = s.bindWorldRot.Count > 0;

            double t0 = take.start < double.MaxValue ? take.start : 0.0;
            List<double> steps = new List<double>();
            foreach (KeyValuePair<long, KeyValuePair<long, string>> nt in sc.nodeTarget)
            {
                if (StackOf(sc, nt.Key) != take.id) continue;
                string prop = nt.Value.Value ?? "";
                int kindT = prop == "Lcl Rotation" ? 0 : (prop == "Lcl Translation" ? 1 : (prop == "Lcl Scaling" ? 2 : -1));
                if (kindT < 0) continue;
                FbxModel m; if (!sc.models.TryGetValue(nt.Value.Key, out m)) continue;
                int node = idx[m.id];
                Dictionary<string, long> ax;
                if (!sc.nodeCurves.TryGetValue(nt.Key, out ax)) continue;
                Dictionary<string, FbxNode> dpm = Props70(sc.curveNodes[nt.Key]);
                Vector3 baseV = kindT == 0 ? m.r : (kindT == 1 ? m.t : m.s);
                Vector3 dflt = new Vector3(
                    (float)P1(dpm, "d|X", baseV.x), (float)P1(dpm, "d|Y", baseV.y), (float)P1(dpm, "d|Z", baseV.z));
                long[][] kt = new long[3][]; double[][] kv2 = new double[3][];
                string[] axn = { "d|X", "d|Y", "d|Z" };
                SortedDictionary<long, bool> all = new SortedDictionary<long, bool>();
                for (int a = 0; a < 3; a++)
                {
                    long cid; if (!ax.TryGetValue(axn[a], out cid)) continue;
                    kt[a] = KeyTimes(sc, cid); kv2[a] = KeyValues(sc, cid);
                    if (kt[a] == null || kv2[a] == null || kt[a].Length == 0) { kt[a] = null; continue; }
                    for (int k = 0; k < kt[a].Length; k++) all[kt[a][k]] = true;
                    for (int k = 1; k < kt[a].Length; k++) if (kt[a][k] > kt[a][k - 1]) steps.Add((kt[a][k] - kt[a][k - 1]) / FBX_TICKS);
                }
                if (all.Count == 0) continue;
                long[] keys = new long[all.Count]; all.Keys.CopyTo(keys, 0);
                float[] tt = new float[keys.Length];
                Vector3[] vv = new Vector3[keys.Length];
                for (int k = 0; k < keys.Length; k++)
                {
                    tt[k] = (float)(keys[k] / FBX_TICKS - t0);
                    Vector3 v = dflt;
                    for (int a = 0; a < 3; a++) if (kt[a] != null) v[a] = (float)CurveAt(kt[a], kv2[a], keys[k]);
                    vv[k] = v;
                    if (tt[k] > s.duration) s.duration = tt[k];
                }
                if (kindT == 0)
                {
                    RotTrack rt = new RotTrack(); rt.t = tt; rt.q = new Quaternion[tt.Length];
                    for (int k = 0; k < tt.Length; k++)
                    {
                        Quaternion q = Norm(FbxLocalRot(m, vv[k]));
                        if (k > 0 && Quaternion.Dot(q, rt.q[k - 1]) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        rt.q[k] = q;
                    }
                    s.rot[node] = rt;
                }
                else
                {
                    PosTrack pt = new PosTrack(); pt.t = tt; pt.v = vv;
                    if (kindT == 1) s.pos[node] = pt; else s.scl[node] = pt;
                }
            }
            if (steps.Count > 0)
            {
                steps.Sort();
                double st = steps[steps.Count / 2];
                if (st > 1e-4) s.frameRate = (float)Math.Round(1.0 / st, 3);
            }

            // blendshape weights (DeformPercent, 0..100) of the same take; a shape shared by
            // several meshes (face, teeth) is read once
            foreach (KeyValuePair<long, long> st2 in sc.shapeTarget)
            {
                if (StackOf(sc, st2.Key) != take.id) continue;
                string shape = sc.shapeChans[st2.Value];
                if (string.IsNullOrEmpty(shape) || s.morphs.ContainsKey(shape)) continue;
                Dictionary<string, long> ax;
                if (!sc.nodeCurves.TryGetValue(st2.Key, out ax) || ax.Count == 0) continue;
                long cid = 0;
                foreach (long c in ax.Values) { cid = c; break; }
                long[] kt = KeyTimes(sc, cid);
                double[] kv = KeyValues(sc, cid);
                if (kt == null || kv == null) continue;
                BlendTrack bt = new BlendTrack(); bt.shape = shape;
                for (int k = 0; k < Math.Min(kt.Length, kv.Length); k++)
                {
                    float tt = (float)(kt[k] / FBX_TICKS - t0);
                    bt.Add(tt, Mathf.Clamp01((float)kv[k] / 100f));
                    if (tt > s.duration) s.duration = tt;
                }
                s.morphs[shape] = bt;
            }
            return s;
        }

        static double CurveAt(long[] kt, double[] kv, long time)
        {
            int n = Math.Min(kt.Length, kv.Length);
            if (n == 0) return 0.0;
            if (time <= kt[0]) return kv[0];
            if (time >= kt[n - 1]) return kv[n - 1];
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int m = (lo + hi) / 2; if (kt[m] <= time) lo = m; else hi = m; }
            double s = kt[hi] - kt[lo];
            return s > 0 ? kv[lo] + (kv[hi] - kv[lo]) * ((time - kt[lo]) / s) : kv[lo];
        }

        // Every take of the file, each as its own item.
        public static List<PoseItem> ImportFbxAll(string path, GameObject avatar, Animator anim, out string report)
        {
            FbxNode root = ParseFbx(File.ReadAllBytes(path));
            FbxScene sc = ReadFbxScene(root);
            List<FbxTake> takes = FbxTakes(sc);
            if (takes.Count == 0) { report = "FBX: the file has no animation"; return null; }
            string baseName = Path.GetFileNameWithoutExtension(path);
            List<PoseItem> items = new List<PoseItem>();
            StringBuilder rep = new StringBuilder("FBX:");
            if (takes.Count > 1) rep.Append(" " + takes.Count + " takes, each its own item.");
            for (int i = 0; i < takes.Count; i++)
            {
                SrcSkel s = FbxSkel(sc, takes[i]);
                string mapNote;
                MapHumanoid(s, anim, out mapNote);
                if (s.human.Count == 0) { report = "FBX: no body bones recognised in the file"; return null; }
                string note, faceNote;
                List<BlendTrack> morphs = FbxMorphs(s, avatar, out faceNote);
                string nm = takes.Count > 1 ? baseName + " - " + TakeLabel(takes[i].name) : baseName;
                PoseItem it = RetargetSkel(s, nm, avatar, anim, morphs, out note);
                items.Add(it);
                if (i == 0 || takes.Count <= 3)
                    rep.Append(" take '" + TakeLabel(takes[i].name) + "': " + it.keyframes.Count + " keyframes (" + s.duration.ToString("0.0") + "s)." + note + mapNote + faceNote);
            }
            report = rep.ToString();
            return items;
        }

        // One take's skeleton as the file has it, before any matching to an avatar.
        public static SrcSkel LoadFbxSkeleton(string path, int take, out string takeName)
        {
            takeName = "";
            FbxScene sc = ReadFbxScene(ParseFbx(File.ReadAllBytes(path)));
            List<FbxTake> takes = FbxTakes(sc);
            if (take < 0 || take >= takes.Count) return null;
            takeName = takes[take].name;
            return FbxSkel(sc, takes[take]);
        }

        static string TakeLabel(string take)
        {
            if (string.IsNullOrEmpty(take)) return "take";
            int c = take.LastIndexOf('|');
            return c >= 0 && c < take.Length - 1 ? take.Substring(c + 1) : take;
        }

        static PoseItem ImportFBX(string path, GameObject avatar, Animator anim, out string report)
        {
            List<PoseItem> all = ImportFbxAll(path, avatar, anim, out report);
            return all != null && all.Count > 0 ? all[0] : null;
        }

        // The file's animated blendshapes, matched to the avatar: a mesh shape of the same name
        // first (ignoring case, separators and a "blendShape1." style prefix), then a VRM clip of
        // that name. Shapes that never move are left out, so they don't hold the face still.
        static List<BlendTrack> FbxMorphs(SrcSkel s, GameObject avatar, out string note)
        {
            List<BlendTrack> outl = new List<BlendTrack>();
            note = "";
            if (s.morphs.Count == 0) return outl;
            SkinnedMeshRenderer[] rends = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            List<string> clips = AvatarClipNames(avatar);
            List<string> missing = new List<string>();
            int asShape = 0, asClip = 0, flat = 0;
            foreach (BlendTrack bt in s.morphs.Values)
            {
                float hi = 0f;
                for (int k = 0; k < bt.w.Count; k++) hi = Mathf.Max(hi, bt.w[k]);
                if (hi < 0.001f) { flat++; continue; }
                string hit = ShapeOnAvatar(rends, bt.shape);
                if (hit == null) hit = ShapeLoose(rends, bt.shape);
                if (hit != null) { bt.mesh = ""; bt.shape = hit; asShape++; outl.Add(bt); continue; }
                hit = MatchName(clips, bt.shape);
                if (hit != null) { bt.mesh = BlendTarget.VRM_CLIP; bt.shape = hit; asClip++; outl.Add(bt); continue; }
                // kept, so Missing names can swap it to one this model has
                bt.mesh = "";
                outl.Add(bt);
                missing.Add(bt.shape);
            }
            note = " Face: " + asShape + " blendshapes" + (asClip > 0 ? ", " + asClip + " as VRM clips" : "");
            if (flat > 0) note += ", " + flat + " unused (always 0) skipped";
            if (missing.Count > 0) note += ", not on this avatar: " + string.Join(", ", missing.ToArray());
            note += ".";
            return outl;
        }

        static string ShapeKey(string n)
        {
            int d = n.LastIndexOf('.');
            if (d >= 0 && d < n.Length - 1) n = n.Substring(d + 1);
            return NormBoneName(n);
        }

        static string ShapeLoose(SkinnedMeshRenderer[] rends, string want)
        {
            string k = ShapeKey(want);
            if (k.Length == 0) return null;
            for (int i = 0; i < rends.Length; i++)
            {
                Mesh m = rends[i] != null ? rends[i].sharedMesh : null;
                if (m == null) continue;
                for (int s = 0; s < m.blendShapeCount; s++)
                    if (ShapeKey(m.GetBlendShapeName(s)) == k) return m.GetBlendShapeName(s);
            }
            return null;
        }
    }
}
