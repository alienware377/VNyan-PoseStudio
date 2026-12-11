using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // Props: VNyan prop files (.vnprop) that an item shows on a bone while it is on. Pose Studio
    // loads them itself, so they come back after a restart and follow the item's switch, which
    // props added through VNyan's own Props panel do not.

    // The prop files. Each file is loaded once per run and kept: Unity refuses to load the same
    // bundle twice, and loading is the slow part.
    static class PropFiles
    {
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, string> problems = new Dictionary<string, string>();

        static string Key(string path)
        {
            try { return Path.GetFullPath(path).ToLowerInvariant(); }
            catch { return path.ToLowerInvariant(); }
        }

        // The prop's prefab, or null with the reason in `problem`.
        public static GameObject Get(string path, out string problem)
        {
            problem = "";
            if (string.IsNullOrEmpty(path)) { problem = "no file picked"; return null; }
            string key = Key(path);
            GameObject go;
            if (prefabs.TryGetValue(key, out go) && go != null) return go;
            if (problems.TryGetValue(key, out problem)) return null;

            go = Load(path, out problem);
            if (go != null) { prefabs[key] = go; problem = ""; }
            else problems[key] = problem;
            return go;
        }

        // Forget a failed try, so a file put in place later can load.
        public static void Retry(string path)
        {
            if (!string.IsNullOrEmpty(path)) problems.Remove(Key(path));
        }

        static GameObject Load(string path, out string problem)
        {
            problem = "";
            if (!File.Exists(path)) { problem = "file not found"; return null; }
            AssetBundle ab = null;
            // VNyan's own Props panel may hold this file already; a second load would fail.
            string fname = Path.GetFileName(path).ToLowerInvariant();
            foreach (AssetBundle b in AssetBundle.GetAllLoadedAssetBundles())
                if (b != null && b.name != null && b.name.ToLowerInvariant() == fname) { ab = b; break; }
            if (ab == null)
            {
                try { ab = AssetBundle.LoadFromFile(path); }
                catch (Exception e) { problem = "could not read it: " + e.Message; return null; }
            }
            if (ab == null) { problem = "not a prop file, or one with the same contents is already loaded"; return null; }

            GameObject go = null;
            try
            {
                go = ab.LoadAsset<GameObject>("vnyanprop");
                if (go == null)
                {
                    GameObject[] all = ab.LoadAllAssets<GameObject>();
                    if (all != null && all.Length > 0) go = all[0];
                }
            }
            catch (Exception e) { problem = "could not read it: " + e.Message; return null; }
            if (go == null) { problem = "the file holds no prop"; return null; }
            Debug.Log("[PoseStudio] prop file loaded: " + path);
            return go;
        }
    }

    public partial class PoseApplier
    {
        class PropBind
        {
            public ItemRT rt;
            public PropTarget prop;
            public Transform bone;
            public Quaternion baseRot = Quaternion.identity;   // avatar axes in the bone's local space
            public Vector3 baseScale = Vector3.one;             // avatar size in the bone's local space
            public string problem = "";
        }

        readonly List<PropBind> propBinds = new List<PropBind>();
        // One copy of each prop, kept across rebinds. A copy hangs under its bone, so it goes away
        // with the avatar and is made again on the next bind.
        readonly Dictionary<PropTarget, GameObject> propCopies = new Dictionary<PropTarget, GameObject>();

        void BindProps()
        {
            propBinds.Clear();
            HashSet<PropTarget> live = new HashSet<PropTarget>();
            for (int ii = 0; ii < items.Count; ii++)
            {
                ItemRT rt = items[ii];
                if (rt.item == null || rt.item.props == null) continue;
                for (int p = 0; p < rt.item.props.Count; p++)
                {
                    PropTarget pt = rt.item.props[p];
                    if (pt == null) continue;
                    live.Add(pt);
                    PropBind pb = new PropBind();
                    pb.rt = rt;
                    pb.prop = pt;
                    propBinds.Add(pb);

                    string bn = string.IsNullOrEmpty(pt.bone) ? "Head" : pt.bone;
                    pb.bone = PoseUtil.Find(avatar.transform, animator, bn);
                    if (pb.bone == null) { pb.problem = "this model has no bone '" + bn + "'"; continue; }

                    string why;
                    GameObject prefab = PropFiles.Get(pt.file, out why);
                    if (prefab == null) { pb.problem = why; continue; }

                    // Zero offsets: origin on the bone, axes and size of the avatar at rest.
                    Transform root = avatar.transform;
                    pb.baseRot = Quaternion.Inverse(TrueRotOf(pb.bone)) * TrueRotOf(root);
                    Vector3 rs = root.lossyScale, bs = pb.bone.lossyScale;
                    pb.baseScale = new Vector3(SafeDiv(rs.x, bs.x), SafeDiv(rs.y, bs.y), SafeDiv(rs.z, bs.z));

                    GameObject copy;
                    if (!propCopies.TryGetValue(pt, out copy) || copy == null)
                    {
                        copy = (GameObject)UnityEngine.Object.Instantiate(prefab);
                        copy.SetActive(false);
                        propCopies[pt] = copy;
                    }
                    copy.name = "PoseStudio Prop - " + pt.name;
                    if (copy.transform.parent != pb.bone) copy.transform.SetParent(pb.bone, false);
                    SetLayer(copy.transform, pb.bone.gameObject.layer);
                    PlaceProp(pb, copy.transform);
                }
            }

            // Copies of props that are no longer in any item.
            List<PropTarget> gone = new List<PropTarget>();
            foreach (KeyValuePair<PropTarget, GameObject> kv in propCopies)
                if (!live.Contains(kv.Key)) gone.Add(kv.Key);
            for (int i = 0; i < gone.Count; i++)
            {
                GameObject c = propCopies[gone[i]];
                if (c != null) UnityEngine.Object.Destroy(c);
                propCopies.Remove(gone[i]);
            }

            for (int i = 0; i < propBinds.Count; i++)
                if (propBinds[i].problem.Length > 0)
                    Debug.LogWarning("[PoseStudio] prop '" + propBinds[i].prop.name + "' of '" + propBinds[i].rt.item.name + "': " + propBinds[i].problem);
        }

        static float SafeDiv(float a, float b) { return Mathf.Abs(b) < 1e-6f ? 1f : a / b; }

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }

        static void PlaceProp(PropBind pb, Transform t)
        {
            PropTarget pt = pb.prop;
            Vector3 pos = PoseUtil.ToVector3(pt.position, Vector3.zero);
            Vector3 rot = PoseUtil.ToVector3(pt.rotation, Vector3.zero);
            Vector3 scl = PoseUtil.ToVector3(pt.scale, Vector3.one);
            t.localPosition = pb.baseRot * Vector3.Scale(pos, pb.baseScale);
            t.localRotation = pb.baseRot * Quaternion.Euler(rot);
            t.localScale = Vector3.Scale(pb.baseScale, scl);
        }

        // Shown while the item is at least half faded in. Offsets are read every frame, so edits
        // in the window show at once.
        void ApplyProps()
        {
            for (int i = 0; i < propBinds.Count; i++)
            {
                PropBind pb = propBinds[i];
                GameObject copy;
                if (pb.problem.Length > 0 || !propCopies.TryGetValue(pb.prop, out copy) || copy == null) continue;
                bool on = EnvShown(pb.rt) >= 0.5f || pb.rt.rule >= 0.5f;
                if (on) PlaceProp(pb, copy.transform);
                if (copy.activeSelf != on) copy.SetActive(on);
            }
        }

        void HideProps()
        {
            foreach (KeyValuePair<PropTarget, GameObject> kv in propCopies)
                if (kv.Value != null && kv.Value.activeSelf) kv.Value.SetActive(false);
        }

        // How a prop is doing, in words for the window.
        public string PropState(PropTarget pt)
        {
            for (int i = 0; i < propBinds.Count; i++)
            {
                PropBind pb = propBinds[i];
                if (pb.prop != pt) continue;
                if (pb.problem.Length > 0) return "Not shown: " + pb.problem + ".";
                GameObject c;
                bool shown = propCopies.TryGetValue(pt, out c) && c != null && c.activeSelf;
                return (shown ? "Showing on " : "Hidden until the item is on. Sits on ") + pb.bone.name + ".";
            }
            return "Not shown: no avatar loaded.";
        }
    }

    public partial class PoseStudioPlugin
    {
        Dropdown propDropdown, propBoneDropdown;
        InputField propName;
        readonly InputField[] propIn = new InputField[9];   // move xyz, turn xyz, size xyz
        Text propInfo;
        int propIndex;
        bool propUiReady;
        string lastPropDir;
        float propInfoNext;

        static string[] propBones;

        static string[] PropBoneNames()
        {
            if (propBones != null) return propBones;
            List<string> l = new List<string>();
            foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones)))
                if (b != HumanBodyBones.LastBone) l.Add(b.ToString());
            // the ones props go on most, first
            string[] top = { "Head", "Neck", "UpperChest", "Chest", "Spine", "Hips", "LeftHand", "RightHand" };
            for (int i = top.Length - 1; i >= 0; i--) { l.Remove(top[i]); l.Insert(0, top[i]); }
            propBones = l.ToArray();
            return propBones;
        }

        // A section of its own right under Blendshapes & Materials. Runs before the style pass
        // and BuildSections, like the other added rows.
        void SetupPropsUI()
        {
            Text blendHdr = FindControl<Text>("Hdr_Blend");
            if (blendHdr == null || waveDropdown == null || !TopLeft(blendHdr.rectTransform)) return;
            RectTransform content = blendHdr.transform.parent as RectTransform;
            if (content == null) return;
            if (tmplButton == null) tmplButton = FindControl<Button>("Button_Save");

            // where the next section starts (or the end of the window)
            float blendTop = -blendHdr.rectTransform.anchoredPosition.y;
            float top = float.MaxValue, bottom = 0f;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r == null) continue;
                float ry = -r.anchoredPosition.y;
                bottom = Mathf.Max(bottom, ry + r.rect.height);
                if (r.name.StartsWith("Hdr_") && ry > blendTop + 1f && ry < top) top = ry;
            }
            if (top == float.MaxValue) top = bottom + 8f;

            const float ROW = 32f, H = 26f, GAP = 6f;
            float x0 = blendHdr.rectTransform.anchoredPosition.x;
            float cw = blendHdr.rectTransform.sizeDelta.x;
            const float BLOCK = 24f + 36f + 7f * ROW + 34f + 8f;
            VisMakeRoom(content, top - 0.5f, BLOCK);

            Text h = (Text)Instantiate(blendHdr, content);
            h.name = "Hdr_Props";
            h.text = "Props";
            h.rectTransform.anchoredPosition = new Vector2(x0, -top);
            float y = top + 24f;

            RectTransform wave = waveDropdown.transform as RectTransform;
            propDropdown = VisDropdown(content, wave, "Dropdown_Prop", x0, y, cw);
            propDropdown.onValueChanged.AddListener(delegate(int v) { if (!suppressCallbacks) { propIndex = v; PropPush(); } });
            y += 36f;

            float b2 = (cw - GAP) / 2f;
            MakeGrpButton(content, "Button_AddProp", "+ Prop File...", x0, y, b2, H, OnAddPropClicked);
            MakeGrpButton(content, "Button_RemoveProp", "Remove Prop", x0 + b2 + GAP, y, b2, H, OnRemovePropClicked);
            y += ROW;

            float lw = 46f, fx = x0 + lw + 2f, fw = cw - lw - 2f;
            MakeGrpLabel(content, "Lbl_PropName", "Name", x0, y, lw, H, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            propName = MakeGrpInput(content, "Input_PropName", fx, y, fw, H, "prop name");
            propName.onEndEdit.AddListener(OnPropNameEdited);
            y += ROW;

            MakeGrpLabel(content, "Lbl_PropBone", "Bone", x0, y, lw, H, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            propBoneDropdown = VisDropdown(content, wave, "Dropdown_PropBone", fx, y, fw);
            propBoneDropdown.onValueChanged.AddListener(OnPropBonePicked);
            y += ROW + 4f;

            string[] rowNames = { "Move", "Turn", "Size" };
            string[] rowKeys = { "Pos", "Rot", "Scl" };
            string[] axis = { "X", "Y", "Z" };
            float iw = (fw - 2f * GAP) / 3f;
            for (int r = 0; r < 3; r++)
            {
                MakeGrpLabel(content, "Lbl_Prop" + rowKeys[r], rowNames[r], x0, y, lw, H, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
                for (int a = 0; a < 3; a++)
                {
                    int k = r * 3 + a;
                    InputField f = MakeGrpInput(content, "Input_Prop" + rowKeys[r] + axis[a], fx + a * (iw + GAP), y, iw, H, axis[a]);
                    f.contentType = InputField.ContentType.DecimalNumber;
                    f.onEndEdit.AddListener(delegate(string s) { OnPropValueEdited(k, s); });
                    propIn[k] = f;
                }
                y += ROW;
            }

            MakeGrpButton(content, "Button_PropReset", "Reset Offsets", x0, y, b2, H, OnPropResetClicked);
            MakeGrpButton(content, "Button_PropReload", "Retry File", x0 + b2 + GAP, y, b2, H, OnPropReloadClicked);
            y += ROW;

            propInfo = MakeGrpLabel(content, "Prop_Info", "", x0, y, cw, 30f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            propInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            propInfo.verticalOverflow = VerticalWrapMode.Truncate;

            propDropdown.gameObject.SetActive(true);
            propBoneDropdown.gameObject.SetActive(true);
            List<string> bones = new List<string>(PropBoneNames());
            propBoneDropdown.AddOptions(bones);
            propUiReady = true;
        }

        PropTarget CurProp()
        {
            if (selectedItem == null || selectedItem.props == null) return null;
            if (propIndex < 0 || propIndex >= selectedItem.props.Count) return null;
            return selectedItem.props[propIndex];
        }

        // Fills the section from the shown item. Never changes the item.
        void PropPush()
        {
            if (!propUiReady) return;
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            List<string> opts = new List<string>();
            int n = selectedItem != null && selectedItem.props != null ? selectedItem.props.Count : 0;
            for (int i = 0; i < n; i++)
            {
                PropTarget p = selectedItem.props[i];
                opts.Add(p == null ? "(empty)" : p.name + "  (" + (string.IsNullOrEmpty(p.bone) ? "Head" : p.bone) + ")");
            }
            if (n == 0) opts.Add("No props in this item");
            if (propIndex >= n) propIndex = n - 1;
            if (propIndex < 0) propIndex = 0;
            propDropdown.ClearOptions();
            propDropdown.AddOptions(opts);
            propDropdown.value = propIndex;
            propDropdown.RefreshShownValue();

            PropTarget pt = CurProp();
            propName.text = pt != null ? pt.name : "";
            if (pt != null)
            {
                string bn = string.IsNullOrEmpty(pt.bone) ? "Head" : pt.bone;
                int bi = Array.IndexOf(PropBoneNames(), bn);
                if (bi < 0)
                {
                    // a bone that is not a humanoid one: offered as the first choice
                    List<string> l = new List<string>(PropBoneNames());
                    l.Insert(0, bn);
                    propBoneDropdown.ClearOptions();
                    propBoneDropdown.AddOptions(l);
                    bi = 0;
                }
                else if (propBoneDropdown.options.Count != PropBoneNames().Length)
                {
                    propBoneDropdown.ClearOptions();
                    propBoneDropdown.AddOptions(new List<string>(PropBoneNames()));
                }
                propBoneDropdown.value = bi;
                propBoneDropdown.RefreshShownValue();
            }
            for (int k = 0; k < 9; k++)
            {
                float v = PropValue(pt, k);
                propIn[k].text = pt == null ? "" : v.ToString(k < 3 ? "0.###" : k < 6 ? "0.#" : "0.###", CultureInfo.InvariantCulture);
            }
            suppressCallbacks = was;
            PropInfoRefresh();
        }

        static float[] PropArr(PropTarget pt, int k)
        {
            if (pt == null) return null;
            if (k < 3) { if (pt.position == null || pt.position.Length < 3) pt.position = new float[] { 0f, 0f, 0f }; return pt.position; }
            if (k < 6) { if (pt.rotation == null || pt.rotation.Length < 3) pt.rotation = new float[] { 0f, 0f, 0f }; return pt.rotation; }
            if (pt.scale == null || pt.scale.Length < 3) pt.scale = new float[] { 1f, 1f, 1f };
            return pt.scale;
        }

        static float PropValue(PropTarget pt, int k)
        {
            float[] a = PropArr(pt, k);
            return a == null ? 0f : a[k % 3];
        }

        void PropInfoRefresh()
        {
            if (propInfo == null) return;
            PropTarget pt = CurProp();
            string s;
            if (selectedItem == null) s = "";
            else if (pt == null) s = "Add a .vnprop file to show it on a bone while this item is on.";
            else s = Path.GetFileName(pt.file ?? "") + ". " + applier.PropState(pt);
            if (propInfo.text != s) propInfo.text = s;
        }

        // Called from the window's Update: the state line follows the item switching on and off.
        void PropTick()
        {
            if (!propUiReady || Time.unscaledTime < propInfoNext) return;
            propInfoNext = Time.unscaledTime + 0.5f;
            PropInfoRefresh();
        }

        void OnAddPropClicked()
        {
            if (selectedItem == null) { SetStatus("select or create an item first"); return; }
            string path = NativeFileDialog.OpenFile("Pick a VNyan prop file", lastPropDir, "VNyan prop (*.vnprop)", "*.vnprop");
            if (string.IsNullOrEmpty(path)) return;
            lastPropDir = Path.GetDirectoryName(path);
            PropFiles.Retry(path);
            PropTarget pt = new PropTarget();
            pt.file = path;
            pt.name = Path.GetFileNameWithoutExtension(path);
            pt.bone = "Head";
            if (selectedItem.props == null) selectedItem.props = new List<PropTarget>();
            selectedItem.props.Add(pt);
            propIndex = selectedItem.props.Count - 1;
            Rebind();
            PropPush();
            SetStatus("added prop '" + pt.name + "' on Head: move it into place, then Save");
        }

        void OnRemovePropClicked()
        {
            PropTarget pt = CurProp();
            if (pt == null) { SetStatus("this item has no prop to remove"); return; }
            selectedItem.props.Remove(pt);
            if (selectedItem.props.Count == 0) selectedItem.props = null;
            Rebind();
            PropPush();
            SetStatus("removed prop '" + pt.name + "'. Save to keep this change");
        }

        void OnPropNameEdited(string s)
        {
            if (suppressCallbacks) return;
            PropTarget pt = CurProp();
            if (pt == null) return;
            s = (s ?? "").Trim();
            if (s.Length == 0 || s == pt.name) return;
            pt.name = s;
            Rebind();
            PropPush();
            SetStatus("prop renamed to '" + s + "'. Save to keep this change");
        }

        void OnPropBonePicked(int v)
        {
            if (suppressCallbacks) return;
            PropTarget pt = CurProp();
            if (pt == null || v < 0 || v >= propBoneDropdown.options.Count) return;
            pt.bone = propBoneDropdown.options[v].text;
            Rebind();
            PropPush();
            SetStatus("prop '" + pt.name + "' now sits on " + pt.bone + ". Save to keep this change");
        }

        void OnPropValueEdited(int k, string s)
        {
            if (suppressCallbacks) return;
            PropTarget pt = CurProp();
            if (pt == null) return;
            float v;
            if (!float.TryParse((s ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { PropPush(); return; }
            if (k >= 6 && Mathf.Abs(v) < 0.001f) v = 0.001f;   // a size of 0 would make it vanish
            PropArr(pt, k)[k % 3] = v;
            SetStatus("prop '" + pt.name + "' moved. Save to keep this change");
        }

        void OnPropResetClicked()
        {
            PropTarget pt = CurProp();
            if (pt == null) return;
            pt.position = new float[] { 0f, 0f, 0f };
            pt.rotation = new float[] { 0f, 0f, 0f };
            pt.scale = new float[] { 1f, 1f, 1f };
            PropPush();
            SetStatus("prop '" + pt.name + "' back on the bone as built. Save to keep this change");
        }

        void OnPropReloadClicked()
        {
            PropTarget pt = CurProp();
            if (pt == null) return;
            PropFiles.Retry(pt.file);
            Rebind();
            PropPush();
            SetStatus("tried the file of '" + pt.name + "' again");
        }
    }
}
