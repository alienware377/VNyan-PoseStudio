using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // Shows or hides one mesh. On an item it is the state while the item is on; on a keyframe it
    // is a switch that flips exactly when that key is reached and stays until the next one.
    public class MeshVis
    {
        public string mesh;            // renderer GameObject name
        public string state = "";      // "" leave alone | "show" | "hide"
    }

    // Keyed mesh visibility and "loop from a key", the window side.
    public partial class PoseStudioPlugin
    {
        static readonly string[] VIS_STATES = { "", "show", "hide" };

        Dropdown visMeshDropdown, visStateDropdown, loopFromDropdown;
        int visIndex;

        // ========================= rows =========================

        // Runs before the style pass and BuildSections, like the other added rows.
        void SetupVisUI()
        {
            RectTransform hide = FindControl<RectTransform>("Button_HideMesh");
            if (hide != null && waveDropdown != null && TopLeft(hide))
            {
                RectTransform content = hide.parent as RectTransform;
                RectTransform wave = waveDropdown.transform as RectTransform;
                const float BTN = 32f, DD = 36f;
                float top = -hide.anchoredPosition.y + hide.sizeDelta.y;
                VisMakeRoom(content, top - 2f, BTN + DD);
                float x = hide.anchoredPosition.x, w = hide.sizeDelta.x;

                GameObject b = (GameObject)Instantiate(hide.gameObject, content, false);
                b.name = "Button_VisMesh";
                b.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, -(top + 4f));
                Text bt = b.GetComponentInChildren<Text>(true);
                if (bt != null) bt.text = "Show / Hide Mesh by Key...";
                Button btn = b.GetComponent<Button>();
                btn.onClick = new Button.ButtonClickedEvent();
                btn.onClick.AddListener(OnVisMeshClicked);

                float gap = 6f, stateW = Mathf.Min(140f, w * 0.4f);
                float y = top + 4f + BTN;
                visMeshDropdown = VisDropdown(content, wave, "Dropdown_VisMesh", x, y, w - stateW - gap);
                visStateDropdown = VisDropdown(content, wave, "Dropdown_VisState", x + w - stateW, y, stateW);
                visMeshDropdown.onValueChanged.AddListener(OnVisMeshPicked);
                visStateDropdown.onValueChanged.AddListener(OnVisStatePicked);
            }

            RectTransform sec = FindControl<RectTransform>("Slider_kfsec");
            RectTransform secL = FindControl<RectTransform>("Lbl_kfsec");
            if (sec != null && keyframeDropdown != null && TopLeft(sec))
            {
                RectTransform content = sec.parent as RectTransform;
                RectTransform kd = keyframeDropdown.transform as RectTransform;
                float top = 0f;
                RectTransform tl = FindControl<RectTransform>("Button_Timeline");
                if (tl != null && tl.parent == content && TopLeft(tl) && kd.parent == content)
                {
                    const float ROW = 36f;
                    top = -tl.anchoredPosition.y;
                    VisMakeRoom(content, top - 0.5f, ROW);
                    loopFromDropdown = VisDropdown(content, kd, "Dropdown_LoopFrom", kd.anchoredPosition.x, top, kd.sizeDelta.x);
                    Text like = secL != null ? secL.GetComponent<Text>() : null;
                    float lx = secL != null ? secL.anchoredPosition.x : 8f;
                    Text l = MakeGrpLabel(content, "Lbl_LoopFrom", "Loop from", lx, top, kd.anchoredPosition.x - lx - 4f, kd.sizeDelta.y,
                        like != null ? like.fontSize : 12, TextAnchor.MiddleLeft, FontStyle.Normal);
                    if (like != null) { l.font = like.font; l.color = like.color; }
                    loopFromDropdown.onValueChanged.AddListener(OnLoopFromPicked);
                }
            }
        }

        static void VisMakeRoom(RectTransform content, float below, float h)
        {
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && -r.anchoredPosition.y >= below)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - h);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + h);
        }

        Dropdown VisDropdown(RectTransform content, RectTransform like, string name, float x, float y, float w)
        {
            GameObject g = (GameObject)Instantiate(like.gameObject, content, false);
            g.name = name;
            RectTransform r = g.GetComponent<RectTransform>();
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, like.sizeDelta.y);
            Dropdown d = g.GetComponent<Dropdown>();
            d.onValueChanged = new Dropdown.DropdownEvent();
            d.ClearOptions();
            return d;
        }

        // ========================= which meshes =========================

        void OnVisMeshClicked()
        {
            if (selectedItem == null) { SetStatus("select or create an item first"); return; }
            OpenBrowser("vismesh");
        }

        static MeshVis VisFind(List<MeshVis> l, string mesh)
        {
            if (l == null || mesh == null) return null;
            for (int i = 0; i < l.Count; i++)
                if (l[i] != null && string.Equals(l[i].mesh, mesh, StringComparison.OrdinalIgnoreCase)) return l[i];
            return null;
        }

        // A mesh was clicked in the list: in or out. Taking it out drops its switches too.
        void ToggleVisMesh(string mesh)
        {
            if (selectedItem.visMeshes == null) selectedItem.visMeshes = new List<MeshVis>();
            MeshVis v = VisFind(selectedItem.visMeshes, mesh);
            if (v != null)
            {
                selectedItem.visMeshes.Remove(v);
                if (selectedItem.keyframes != null)
                    for (int i = 0; i < selectedItem.keyframes.Count; i++)
                    {
                        PoseKeyframe k = selectedItem.keyframes[i];
                        MeshVis kv = k != null ? VisFind(k.vis, mesh) : null;
                        if (kv != null) k.vis.Remove(kv);
                    }
                SetBrowserStatus("took out '" + mesh + "'");
            }
            else
            {
                v = new MeshVis();
                v.mesh = mesh;
                v.state = VisKeyed() ? "" : "show";
                selectedItem.visMeshes.Add(v);
                visIndex = selectedItem.visMeshes.Count - 1;
                SetBrowserStatus("added '" + mesh + "'" + (VisKeyed() ? ": choose Show or Hide at a keyframe" : ""));
            }
            Rebind();
            RebuildTree();
            VisPush();
            SetStatus("show / hide list: " + selectedItem.visMeshes.Count + " mesh(es). Save to keep");
        }

        bool VisKeyed()
        {
            return selectedItem != null && selectedItem.type == "animation" && selectedItem.useKeyframes && selectedKey != null;
        }

        MeshVis VisShown()
        {
            if (selectedItem == null || selectedItem.visMeshes == null || selectedItem.visMeshes.Count == 0) return null;
            visIndex = Mathf.Clamp(visIndex, 0, selectedItem.visMeshes.Count - 1);
            return selectedItem.visMeshes[visIndex];
        }

        // ========================= filling the rows =========================

        // Fills the rows from the shown item and key. Never changes the item.
        void VisPush()
        {
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            if (visMeshDropdown != null)
            {
                List<string> o = new List<string>();
                if (selectedItem != null && selectedItem.visMeshes != null)
                    for (int i = 0; i < selectedItem.visMeshes.Count; i++)
                        o.Add(selectedItem.visMeshes[i] != null ? selectedItem.visMeshes[i].mesh ?? "" : "");
                if (o.Count == 0) o.Add("(no meshes)");
                MeshVis v = VisShown();
                visMeshDropdown.ClearOptions();
                visMeshDropdown.AddOptions(o);
                visMeshDropdown.value = v != null ? visIndex : 0;
                visMeshDropdown.RefreshShownValue();
            }
            if (visStateDropdown != null)
            {
                MeshVis v = VisShown();
                string st = "";
                if (v != null)
                {
                    if (VisKeyed()) { MeshVis k = VisFind(selectedKey.vis, v.mesh); st = k != null ? k.state : ""; }
                    else st = v.state;
                }
                List<string> o = new List<string>();
                o.Add(VisKeyed() ? "No change" : "Leave alone");
                o.Add("Show");
                o.Add("Hide");
                visStateDropdown.ClearOptions();
                visStateDropdown.AddOptions(o);
                visStateDropdown.value = Mathf.Max(0, Array.IndexOf(VIS_STATES, st ?? ""));
                visStateDropdown.RefreshShownValue();
                visStateDropdown.interactable = v != null;
            }
            if (loopFromDropdown != null)
            {
                List<string> o = new List<string>();
                o.Add("the start");
                int at = 0;
                if (selectedItem != null && selectedItem.keyframes != null)
                    for (int i = 1; i < selectedItem.keyframes.Count; i++)
                    {
                        o.Add("Key " + (i + 1));
                        if (at == 0 && selectedItem.keyframes[i] != null && selectedItem.keyframes[i].loopStart) at = i;
                    }
                loopFromDropdown.ClearOptions();
                loopFromDropdown.AddOptions(o);
                loopFromDropdown.value = at;
                loopFromDropdown.RefreshShownValue();
            }
            suppressCallbacks = was;
        }

        void OnVisMeshPicked(int row)
        {
            if (suppressCallbacks) return;
            visIndex = row;
            VisPush();
        }

        void OnVisStatePicked(int row)
        {
            MeshVis v = VisShown();
            if (suppressCallbacks || v == null || row < 0 || row >= VIS_STATES.Length) return;
            string st = VIS_STATES[row];
            if (!VisKeyed())
            {
                v.state = st;
                SetStatus("'" + v.mesh + "': " + (st == "" ? "left alone" : st == "show" ? "shown" : "hidden") + " while '" + selectedItem.name + "' is on. Save to keep");
                return;
            }
            MeshVis k = VisFind(selectedKey.vis, v.mesh);
            if (st == "") { if (k != null) selectedKey.vis.Remove(k); }
            else
            {
                if (k == null)
                {
                    k = new MeshVis();
                    k.mesh = v.mesh;
                    if (selectedKey.vis == null) selectedKey.vis = new List<MeshVis>();
                    selectedKey.vis.Add(k);
                }
                k.state = st;
            }
            int n = selectedItem.keyframes.IndexOf(selectedKey) + 1;
            SetStatus("'" + v.mesh + "' " + (st == "" ? "does not change" : st == "show" ? "shows" : "hides") + " at key " + n + ". Save to keep");
        }

        void OnLoopFromPicked(int row)
        {
            if (suppressCallbacks || selectedItem == null || selectedItem.keyframes == null) return;
            for (int i = 0; i < selectedItem.keyframes.Count; i++)
                if (selectedItem.keyframes[i] != null) selectedItem.keyframes[i].loopStart = i == row && row > 0;
            SetStatus(row > 0 ? "plays keys 1 to " + row + " once, then loops from key " + (row + 1) + ". Save to keep"
                              : "loops from the start. Save to keep");
        }
    }

    // The playing side.
    public partial class PoseApplier
    {
        // One item's say about one mesh.
        class VisBind
        {
            public ItemRT rt;
            public MeshVis target;
            public int serial;         // when it came on, the newest one wins
        }

        int visSerial;

        // Which key the loop goes back to (0 = the first).
        public static int LoopStart(List<PoseKeyframe> ks)
        {
            for (int i = 1; i < ks.Count; i++)
                if (ks[i] != null && ks[i].loopStart) return i;
            return 0;
        }

        public static bool HasIntro(PoseItem it)
        {
            return it != null && it.keyframes != null && it.keyframes.Count > 1 && LoopStart(it.keyframes) > 0;
        }

        static float KeyTime(List<PoseKeyframe> ks, int index)
        {
            float t = 0f;
            for (int i = 0; i < index && i < ks.Count; i++)
                if (ks[i] != null) t += Mathf.Max(0f, ks[i].seconds);
            return t;
        }

        // Keeps the time inside the cycle: past the end it goes back to the loop's first key.
        static float WrapPhase(float phase, float cycle, float intro)
        {
            if (cycle <= 0.0001f) return 0f;
            if (phase < cycle) return phase;
            float len = cycle - intro;
            if (len <= 0.0001f) return cycle;
            return intro + Mathf.Repeat(phase - intro, len);
        }

        // What an item wants for a mesh right now: the newest switch at or before the current
        // key, or the item's own state before any.
        static string VisState(VisBind b)
        {
            ItemRT rt = b.rt;
            if (rt.kfMode && rt.item.keyframes != null)
            {
                List<PoseKeyframe> ks = rt.item.keyframes;
                for (int i = Mathf.Min(rt.kfA, ks.Count - 1); i >= 0; i--)
                {
                    List<MeshVis> l = ks[i] != null ? ks[i].vis : null;
                    if (l == null) continue;
                    for (int k = 0; k < l.Count; k++)
                        if (l[k] != null && !string.IsNullOrEmpty(l[k].state)
                            && string.Equals(l[k].mesh, b.target.mesh, StringComparison.OrdinalIgnoreCase)) return l[k].state;
                }
            }
            return b.target.state;
        }

        void BindVis(Renderer[] rends, Dictionary<Renderer, HideGroup> map)
        {
            for (int i = 0; i < items.Count; i++)
            {
                List<MeshVis> l = items[i].item.visMeshes;
                if (l == null) continue;
                for (int v = 0; v < l.Count; v++)
                {
                    if (l[v] == null || string.IsNullOrEmpty(l[v].mesh)) continue;
                    for (int r = 0; r < rends.Length; r++)
                    {
                        if (rends[r] == null || !string.Equals(rends[r].name, l[v].mesh, StringComparison.OrdinalIgnoreCase)) continue;
                        HideGroup g;
                        if (!map.TryGetValue(rends[r], out g))
                        {
                            g = new HideGroup();
                            g.r = rends[r];
                            map[rends[r]] = g;
                            hideGroups.Add(g);
                        }
                        VisBind b = new VisBind();
                        b.rt = items[i];
                        b.target = l[v];
                        g.vis.Add(b);
                    }
                }
            }
        }

        // 0 = nothing to say, 1 = hide, 2 = show.
        int VisWanted(HideGroup g)
        {
            int want = 0, best = 0;
            for (int i = 0; i < g.vis.Count; i++)
            {
                VisBind b = g.vis[i];
                if (!Hides(b.rt, g)) { b.serial = 0; continue; }
                if (b.serial == 0) b.serial = ++visSerial;
                string st = VisState(b);
                if (string.IsNullOrEmpty(st) || b.serial < best) continue;
                best = b.serial;
                want = st == "hide" ? 1 : 2;
            }
            return want;
        }

        // A toggle hiding the mesh, then the switches on top of it.
        void ApplyVisible(HideGroup g)
        {
            bool toggleHides = false;
            for (int k = 0; k < g.items.Count; k++)
                if (Hides(g.items[k], g)) { toggleHides = true; break; }
            int vis = g.vis.Count > 0 ? VisWanted(g) : 0;
            int want = vis != 0 ? vis : (toggleHides ? 1 : 0);
            bool byVis = vis != 0;
            if (want == g.state && byVis == g.byVis) return;

            if (g.state == 0) g.baseEnabled = g.r.enabled;
            if (want == 1) g.r.enabled = false;
            else if (want == 2) { g.r.enabled = true; unhideShared.Add(g.r.name); }
            else if (g.byVis) g.r.enabled = g.baseEnabled;
            else
            {
                // A Pose Studio toggle that is switched off has the final say: the mesh
                // comes back even if Weight Studio (or the shared hidden list) had hidden
                // it, and it leaves that shared list so it is not re-hidden a moment later.
                g.r.enabled = true;
                unhideShared.Add(g.r.name);
            }
            g.state = want;
            g.byVis = byVis;
        }
    }
}
