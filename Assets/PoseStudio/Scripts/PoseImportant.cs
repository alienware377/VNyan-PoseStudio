using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // "Important meshes": an animation can name meshes it needs to see, a sword for instance. When
    // it is turned on, every toggle that is on and hides one of them is turned off, and the mesh
    // shows from the first frame instead of after the toggle has faded. What the person does
    // later wins: a toggle turned back on by hand hides the mesh again, and nothing is put back
    // when the animation ends.

    // The window and the switching.
    public partial class PoseStudioPlugin
    {
        Text impInfo;
        readonly List<RectTransform> impRows = new List<RectTransform>();
        float impTop, impH;        // where the two rows start (distance from the top) and their height
        bool impHidden;            // a toggle has no use for them
        readonly List<PoseItem> impOff = new List<PoseItem>();       // turned off by the last pass
        readonly List<PoseItem> impRule = new List<PoseItem>();      // still on through their rule
        readonly List<PoseItem> impFollow = new List<PoseItem>();    // still on, they follow a blendshape

        // ========================= the rows =========================

        // Two rows above Keyframes, under Turn on with. Runs after SetupRuleUI, before the style
        // pass and BuildSections.
        void SetupImportantUI()
        {
            RectTransform hide = FindControl<RectTransform>("Button_HideMesh");
            Text hdr = FindControl<Text>("Hdr_Keyframes");
            if (hide == null || hdr == null || waveDropdown == null || animToggle == null) return;
            RectTransform wave = waveDropdown.transform as RectTransform;
            RectTransform tog = animToggle.transform as RectTransform;
            RectTransform content = hdr.transform.parent as RectTransform;
            if (content == null || wave.parent != content || tog.parent != content) return;
            if (!TopLeft(wave) || !TopLeft(tog) || !TopLeft(hdr.rectTransform)) return;

            const float ROW1 = 34f, ROW2 = 32f;
            float top = -hdr.rectTransform.anchoredPosition.y;
            VisMakeRoom(content, top - 0.5f, ROW1 + ROW2);
            float left = tog.anchoredPosition.x;
            float w = wave.anchoredPosition.x + wave.sizeDelta.x - left;

            GameObject b = (GameObject)Instantiate(hide.gameObject, content, false);
            b.name = "Button_ImportantMeshes";
            RectTransform br = b.GetComponent<RectTransform>();
            br.anchoredPosition = new Vector2(left, -(top + 2f));
            br.sizeDelta = new Vector2(w, wave.sizeDelta.y);
            Button btn = b.GetComponent<Button>();
            btn.onClick = new Button.ButtonClickedEvent();
            btn.onClick.AddListener(OnImportantClicked);
            Text bt = b.GetComponentInChildren<Text>(true);
            if (bt != null) bt.text = "Important meshes...";

            impInfo = MakeGrpLabel(content, "Imp_Info", "", left, top + ROW1 + 2f, w, ROW2 - 6f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            impInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            impInfo.verticalOverflow = VerticalWrapMode.Truncate;

            impRows.Clear();
            impRows.Add(br);
            impRows.Add(impInfo.rectTransform);
            impTop = top;
            impH = ROW1 + ROW2;
        }

        // Fills the rows from the shown item and shows or hides them. Never changes the item.
        void ImpPush()
        {
            if (impInfo == null) return;
            string s = ImpSentence(selectedItem);
            if (impInfo.text != s) impInfo.text = s;
            bool hide = selectedItem == null || selectedItem.type != "animation";
            if (hide == impHidden) return;
            impHidden = hide;
            if (sections.Count > 0) RelayoutSections();
            else for (int i = 0; i < impRows.Count; i++) impRows[i].gameObject.SetActive(!hide);
        }

        static string ImpSentence(PoseItem it)
        {
            if (it == null || it.importantMeshes == null || it.importantMeshes.Count == 0)
                return "None marked. Turning it on leaves other toggles alone.";
            StringBuilder sb = new StringBuilder("Needs ");
            int shown = Math.Min(it.importantMeshes.Count, 2);
            for (int i = 0; i < shown; i++)
            {
                if (i > 0) sb.Append(i == it.importantMeshes.Count - 1 ? " and " : ", ");
                sb.Append("'").Append(it.importantMeshes[i]).Append("'");
            }
            if (it.importantMeshes.Count > shown) sb.Append(" and ").Append(it.importantMeshes.Count - shown).Append(" more");
            sb.Append(". Toggles that hide them are turned off when it starts.");
            return sb.ToString();
        }

        void OnImportantClicked()
        {
            if (selectedItem == null) { SetStatus("select or create an item first"); return; }
            if (selectedItem.type != "animation") { SetStatus("only an animation has important meshes"); return; }
            OpenBrowser("importantmesh");
        }

        static int ImpIndex(PoseItem it, string mesh)
        {
            if (it == null || it.importantMeshes == null || mesh == null) return -1;
            for (int i = 0; i < it.importantMeshes.Count; i++)
                if (string.Equals(it.importantMeshes[i], mesh, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        // A mesh was clicked in the list: needed or not.
        void ToggleImportantMesh(string mesh)
        {
            if (selectedItem == null || string.IsNullOrEmpty(mesh)) return;
            if (selectedItem.importantMeshes == null) selectedItem.importantMeshes = new List<string>();
            int k = ImpIndex(selectedItem, mesh);
            if (k >= 0)
            {
                selectedItem.importantMeshes.RemoveAt(k);
                SetBrowserStatus("'" + mesh + "' is not needed any more");
            }
            else
            {
                selectedItem.importantMeshes.Add(mesh);
                SetBrowserStatus("'" + mesh + "' will show when '" + selectedItem.name + "' is turned on");
            }
            applier.ResolveImportant();
            RebuildTree();
            ImpPush();
            SetStatus("important meshes: " + selectedItem.importantMeshes.Count + ". Save to keep");
        }

        // Names that are in the list but not on this model, so they can be taken out.
        float BuildImportantMissingRows(float y, List<Transform> meshes)
        {
            if (selectedItem == null || selectedItem.importantMeshes == null) return y;
            for (int i = 0; i < selectedItem.importantMeshes.Count; i++)
            {
                string nm = selectedItem.importantMeshes[i];
                bool found = false;
                for (int m = 0; m < meshes.Count && !found; m++)
                    if (string.Equals(meshes[m].name, nm, StringComparison.OrdinalIgnoreCase)) found = true;
                if (found || string.IsNullOrEmpty(nm)) continue;
                string cap = nm;
                GameObject row = NewRow("MeshGone_" + nm, y);
                MakeRuntimeButton(row.transform, "☒ " + nm + "  (not on this model)", INDENT, 0f, 1000f, ROW_H,
                    new Color(0f, 0f, 0f, 0f), new Color(1f, 0.75f, 0.7f, 1f), 13,
                    delegate { ToggleImportantMesh(cap); });
                y += ROW_H;
            }
            return y;
        }

        // ========================= switching =========================

        // Whether a toggle hides a mesh that `owner` needs: by its hide list, or by a switch that
        // hides while it is on.
        static bool ImpHides(PoseItem p, PoseItem owner)
        {
            if (p.hideMeshes != null)
                for (int i = 0; i < p.hideMeshes.Count; i++)
                    if (ImpIndex(owner, p.hideMeshes[i]) >= 0) return true;
            if (p.visMeshes != null)
                for (int i = 0; i < p.visMeshes.Count; i++)
                    if (p.visMeshes[i] != null && p.visMeshes[i].state == "hide" && ImpIndex(owner, p.visMeshes[i].mesh) >= 0) return true;
            return false;
        }

        // `it` was just turned on, by any route. Turns off the toggles that are on and hide one of
        // its important meshes, and lets those meshes show at once. `bySet` is what the sets just
        // switched off: those only need their meshes freed. Nothing here is put back later.
        void ImportantOthers(PoseItem it, List<PoseItem> bySet)
        {
            impOff.Clear();
            impRule.Clear();
            impFollow.Clear();
            if (it == null || it.type != "animation" || it.importantMeshes == null || it.importantMeshes.Count == 0
                || config == null || config.items == null) return;
            it.impFrame = Time.frameCount;
            for (int i = 0; i < config.items.Count; i++)
            {
                PoseItem p = config.items[i];
                if (p == null || ReferenceEquals(p, it) || p.type != "toggle" || !ImpHides(p, it)) continue;
                bool set = bySet != null && bySet.Contains(p);
                if (SwFollows(p))
                {
                    if (applier.HidingNow(p)) impFollow.Add(p);
                    continue;
                }
                if (!p.active && !set && !applier.HidingNow(p)) continue;     // nothing of it shows
                if (applier.RuleOn(p)) { impRule.Add(p); continue; }
                if (p.active)
                {
                    FollowQuietOff(p);
                    impOff.Add(p);
                }
                applier.Unhide(p, it.importantMeshes);
            }
            if (impOff.Count > 0) RefreshSwitchUI();
        }

        bool ImpAnything() { return impOff.Count > 0 || impRule.Count > 0 || impFollow.Count > 0; }

        // What could not be turned off, as the end of a status line.
        string ImpStuckSaid()
        {
            StringBuilder sb = new StringBuilder();
            if (impRule.Count > 0) sb.Append("; could not turn off ").Append(SwNames(impRule)).Append(" (on through its Turn on with rule)");
            if (impFollow.Count > 0) sb.Append("; could not turn off ").Append(SwNames(impFollow)).Append(" (it follows a blendshape)");
            return sb.ToString();
        }

        // For a status line that already says what happened: what the pass turned off.
        string ImpSaid()
        {
            string s = impOff.Count > 0 ? ", turned off " + SwNames(impOff) : "";
            return s + ImpStuckSaid();
        }

        // `it` came on without going through SwitchOthers (the idle animation, a put-back, a
        // flag set from outside). Called once a frame from the follow check.
        void ImportantTurnedOn(PoseItem it)
        {
            if (it == null || it.importantMeshes == null || it.importantMeshes.Count == 0) return;
            if (it.impFrame != 0 && Time.frameCount - it.impFrame <= 1) return;     // already done by the click
            ImportantOthers(it, null);
            if (ImpAnything()) SetStatus("'" + it.name + "' is on" + ImpSaid());
        }

        // The applier saw an animation come on by itself (a blendshape or a rule), without its box.
        void ImportantFromApplier(PoseItem it)
        {
            ImportantOthers(it, null);
            if (ImpAnything()) SetStatus("'" + it.name + "' is on by itself" + ImpSaid());
        }
    }

    // The playing side.
    public partial class PoseApplier
    {
        public Action<PoseItem> OnImportantOn;
        readonly List<ItemRT> impWatch = new List<ItemRT>();      // animations with important meshes
        readonly List<ItemRT> unhidden = new List<ItemRT>();      // toggles that let go of some meshes

        // After a bind and whenever a list changes.
        public void ResolveImportant()
        {
            impWatch.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                ItemRT rt = items[i];
                PoseItem it = rt.item;
                if (it != null && it.type == "animation" && it.importantMeshes != null && it.importantMeshes.Count > 0) impWatch.Add(rt);
                else rt.impState = 0;
            }
        }

        // Animations that come on by a rule or a blendshape have no switch to notice, so their
        // strength passing half is the moment they come on. Not at the first look after a bind.
        void WatchImportant()
        {
            for (int i = 0; i < impWatch.Count; i++)
            {
                ItemRT rt = impWatch[i];
                PoseItem it = rt.item;
                bool follows = it.useTrigger && rt.trigR != null && rt.trigIndex >= 0 && rt.trigR.sharedMesh != null;
                bool driven = (rt.conds != null && rt.rule > 0.5f) || (follows && rt.env > 0.5f);
                int was = rt.impState;
                rt.impState = driven ? 2 : 1;
                if (was == 0 || was == rt.impState || !driven || it.active) continue;
                if (OnImportantOn != null) OnImportantOn(it);
            }
        }

        public bool HidingNow(PoseItem p)
        {
            ItemRT rt = RtOf(p);
            return rt != null && HideOn(rt);
        }

        public bool RuleOn(PoseItem p)
        {
            ItemRT rt = RtOf(p);
            return rt != null && rt.conds != null && rt.rule > 0.5f;
        }

        // `p` stops hiding these meshes, now, until it is turned on again or has faded out. Its
        // other meshes carry on as they were.
        public void Unhide(PoseItem p, List<string> meshes)
        {
            ItemRT rt = RtOf(p);
            if (rt == null || meshes == null) return;
            for (int gi = 0; gi < hideGroups.Count; gi++)
            {
                HideGroup g = hideGroups[gi];
                if (g.r == null) continue;
                bool named = false;
                for (int k = 0; k < meshes.Count && !named; k++)
                    if (string.Equals(g.r.name, meshes[k], StringComparison.OrdinalIgnoreCase)) named = true;
                if (!named) continue;
                bool hides = g.items.Contains(rt);
                for (int v = 0; v < g.vis.Count && !hides; v++) if (g.vis[v].rt == rt) hides = true;
                if (!hides) continue;
                if (rt.unhide == null) rt.unhide = new List<Renderer>();
                if (!rt.unhide.Contains(g.r)) rt.unhide.Add(g.r);
            }
            if (rt.unhide != null && !unhidden.Contains(rt)) unhidden.Add(rt);
        }

        // Whether this item hides this mesh this frame.
        bool Hides(ItemRT rt, HideGroup g)
        {
            if (rt.unhide != null && rt.unhide.Contains(g.r)) return false;
            return HideOn(rt);
        }

        // Once per frame, before the meshes are decided. An item that is on again, or that no
        // longer hides anything, goes back to its normal way.
        void UpdateUnhide()
        {
            for (int i = unhidden.Count - 1; i >= 0; i--)
            {
                ItemRT rt = unhidden[i];
                if (items.Contains(rt) && !rt.item.active && HideOn(rt)) continue;
                rt.unhide = null;
                unhidden.RemoveAt(i);
            }
        }
    }
}
