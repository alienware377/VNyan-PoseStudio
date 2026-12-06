using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // "Missing names": a button beside Import Animation opens a list, in the side window, of the
    // bones and blendshapes the selected item names but this model lacks. Each one offers its
    // best guess by name, or Pick... opens the usual bone or blendshape list to choose by hand.
    // Auto-match swaps every confident guess at once, and can run by itself after an import.
    public partial class PoseStudioPlugin
    {
        Button missBtn;
        Text missBtnText;
        Color missBtnColor = Color.black;
        PoseMissing.Entry swapFor;    // the missing name a Pick... is choosing for
        PoseItem swapForItem;

        // Runs before BuildSections: the Import Animation row is split in two.
        void SetupMissingUI()
        {
            Button imp = FindControl<Button>("Button_ImportAnim");
            if (imp == null) return;
            RectTransform r = imp.transform as RectTransform;
            if (r == null || !TopLeft(r)) return;
            float w = r.sizeDelta.x, gap = 6f;
            float w2 = Mathf.Round(w * 0.36f);
            r.sizeDelta = new Vector2(w - w2 - gap, r.sizeDelta.y);
            Text it = imp.GetComponentInChildren<Text>(true);
            if (it != null) it.text = "Import Animation...";

            Button b = Instantiate(imp, imp.transform.parent);
            b.name = "Button_FixMissing";
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(OnMissingClicked);
            RectTransform br = b.transform as RectTransform;
            br.anchoredPosition = new Vector2(r.anchoredPosition.x + w - w2, r.anchoredPosition.y);
            br.sizeDelta = new Vector2(w2, r.sizeDelta.y);
            missBtn = b;
            missBtnText = b.GetComponentInChildren<Text>(true);
            if (missBtnText != null) { missBtnColor = missBtnText.color; missBtnText.text = "Missing names"; }
        }

        float MatchMin()
        {
            return config != null && config.settings != null && config.settings.matchLoose ? PoseMissing.LOOSE : PoseMissing.CAREFUL;
        }

        // The button says how many names of the selected item this model lacks.
        void UpdateMissingButton()
        {
            OneAnimRefresh();
            if (missBtnText == null) return;
            int n = 0;
            try
            {
                if (selectedItem != null && boundAvatar != null)
                    n = PoseMissing.Find(selectedItem, boundAvatar, boundAnimator, VrmClipNames(), null).Count;
            }
            catch (Exception e) { Debug.LogWarning("[PoseStudio] missing names: " + e.Message); }
            missBtnText.text = n > 0 ? "Missing names (" + n + ")" : "Missing names";
            missBtnText.color = n > 0 ? new Color(0.75f, 0.3f, 0f, 1f) : missBtnColor;
        }

        void OnMissingClicked()
        {
            if (selectedItem == null) { SetStatus("pick an item first"); return; }
            EnsureAvatar();
            if (boundAvatar == null) { SetStatus("load an avatar first"); return; }
            swapFor = null; swapForItem = null;
            OpenBrowser("missing");
        }

        void BuildMissingTree(ref float y)
        {
            PoseItem it = selectedItem;
            if (it == null) { SetBrowserStatus("pick an item in the main window first"); return; }
            List<string> clips = VrmClipNames();
            HashSet<string> used = new HashSet<string>();
            List<PoseMissing.Entry> entries = PoseMissing.Find(it, boundAvatar, boundAnimator, clips, used);
            List<PoseMissing.Choice> bones = null, blends = null;
            foreach (PoseMissing.Entry e in entries)
            {
                if (e.bone != null && bones == null) bones = PoseMissing.BoneChoices(boundAvatar, boundAnimator);
                if (e.blend != null && blends == null) blends = PoseMissing.BlendChoices(boundAvatar, clips);
            }
            PoseMissing.Suggest(entries, bones, blends, used);
            float min = MatchMin();
            int sure = 0;
            foreach (PoseMissing.Entry e in entries) if (e.best != null && e.score >= min) sure++;

            float W = browserContent.rect.width;
            if (W < 120f) W = 340f;
            float full = W - INDENT - 26f;           // room for a "?" chip on the right
            float half = (full - 6f) / 2f;
            Color txt = new Color(0.95f, 0.95f, 0.95f, 1f);

            GameObject a = NewRow("Miss_Auto", y);
            MakeRuntimeButton(a.transform, "Auto-match (" + sure + ")", INDENT, 0f, half, ROW_H + 4f,
                sure > 0 ? new Color(0.2f, 0.45f, 0.25f, 1f) : new Color(0.3f, 0.3f, 0.3f, 1f), txt, 13, MissAuto);
            bool loose = config.settings.matchLoose;
            MakeRuntimeButton(a.transform, "Matching: " + (loose ? "Loose" : "Careful"), INDENT + half + 6f, 0f, half, ROW_H + 4f,
                new Color(0.25f, 0.35f, 0.5f, 1f), txt, 13, MissToggleLoose);
            y += ROW_H + 8f;
            GameObject oi = NewRow("Miss_OnImport", y);
            bool on = config.settings.autoMatchMissing;
            MakeRuntimeButton(oi.transform, "Auto-match after an import: " + (on ? "On" : "Off"), INDENT, 0f, full, ROW_H + 4f,
                on ? new Color(0.25f, 0.4f, 0.3f, 1f) : new Color(0.3f, 0.3f, 0.3f, 1f), txt, 13, MissToggleOnImport);
            y += ROW_H + 12f;

            if (entries.Count == 0)
            {
                MissLabel(ref y, "Everything '" + it.name + "' names is on this model.", new Color(0.8f, 1f, 0.8f, 1f));
            }
            else
            {
                MissLabel(ref y, "Not on this model (" + entries.Count + ")", new Color(1f, 0.85f, 0.6f, 1f));
                for (int i = 0; i < entries.Count; i++)
                {
                    PoseMissing.Entry e = entries[i];
                    MissLabel(ref y, (e.bone != null ? "Bone:  " : "Shape:  ") + e.label, new Color(1f, 0.78f, 0.45f, 1f));
                    GameObject row = NewRow("MissE_" + i, y);
                    float pickW = 64f;
                    float useW = full - pickW - 6f;
                    if (e.best != null && e.score > 0.2f)
                    {
                        PoseMissing.Entry ce = e;
                        int pct = Mathf.RoundToInt(e.score * 100f);
                        MakeRuntimeButton(row.transform, "Use " + e.best.label + "   " + pct + "%", INDENT, 0f, useW, ROW_H,
                            e.score >= min ? new Color(0.22f, 0.38f, 0.27f, 1f) : new Color(0.28f, 0.28f, 0.3f, 1f),
                            e.score >= min ? new Color(0.85f, 1f, 0.85f, 1f) : new Color(0.85f, 0.85f, 0.85f, 1f), 12,
                            delegate { MissUse(ce); });
                    }
                    else
                    {
                        MakeRuntimeButton(row.transform, "no close name, pick one", INDENT, 0f, useW, ROW_H,
                            new Color(0f, 0f, 0f, 0f), new Color(0.7f, 0.7f, 0.7f, 1f), 12, delegate { });
                    }
                    PoseMissing.Entry pe = e;
                    MakeRuntimeButton(row.transform, "Pick...", INDENT + useW + 6f, 0f, pickW, ROW_H,
                        new Color(0.25f, 0.3f, 0.42f, 1f), txt, 12, delegate { MissPick(pe); });
                    y += ROW_H + 8f;
                }
            }

            // what was swapped before, with Undo
            List<object> swapped = new List<object>();
            if (it.bones != null) foreach (BoneTarget bt in it.bones) if (!string.IsNullOrEmpty(bt.was)) swapped.Add(bt);
            if (it.blendshapes != null) foreach (BlendTarget bt in it.blendshapes) if (!string.IsNullOrEmpty(bt.was)) swapped.Add(bt);
            if (swapped.Count > 0)
            {
                y += 4f;
                MissLabel(ref y, "Swapped (" + swapped.Count + ")", new Color(0.75f, 0.9f, 1f, 1f));
                for (int i = 0; i < swapped.Count; i++)
                {
                    object o = swapped[i];
                    BoneTarget sb = o as BoneTarget;
                    BlendTarget ss = o as BlendTarget;
                    string text = sb != null ? sb.was + "  >  " + sb.bone : WasLabel(ss.was) + "  >  " + PoseMissing.BlendLabel(ss);
                    GameObject row = NewRow("MissS_" + i, y);
                    float undoW = 56f;
                    MakeRuntimeButton(row.transform, text, INDENT, 0f, full - undoW - 6f, ROW_H,
                        new Color(0f, 0f, 0f, 0f), new Color(0.85f, 0.9f, 1f, 1f), 12, delegate { });
                    MakeRuntimeButton(row.transform, "Undo", INDENT + full - undoW, 0f, undoW, ROW_H,
                        new Color(0.4f, 0.28f, 0.22f, 1f), txt, 12, delegate { MissUndo(o); });
                    y += ROW_H + 4f;
                }
            }

            SetBrowserStatus(entries.Count == 0 ? "nothing missing in '" + it.name + "'"
                : entries.Count + " missing in '" + it.name + "', " + sure + " with a close match");
        }

        static string WasLabel(string was)
        {
            int cut = was.IndexOf("::", StringComparison.Ordinal);
            if (cut < 0) return was;
            string mesh = was.Substring(0, cut), shape = was.Substring(cut + 2);
            if (mesh == BlendTarget.VRM_CLIP) return shape + "  (clip)";
            return shape;
        }

        void MissLabel(ref float y, string text, Color col)
        {
            GameObject row = NewRow("MissL", y);
            MakeRuntimeButton(row.transform, text, INDENT, 0f, 1000f, ROW_H, new Color(0f, 0f, 0f, 0f), col, 12, delegate { });
            y += ROW_H;
        }

        void MissUse(PoseMissing.Entry e)
        {
            if (selectedItem == null || e == null || e.best == null) return;
            string was = e.label, why;
            if (!PoseMissing.Swap(selectedItem, e, e.best, out why)) { SetStatus("could not swap: " + why); RebuildTree(); return; }
            AfterSwap("'" + was + "' now uses '" + e.best.label + "'");
        }

        void MissPick(PoseMissing.Entry e)
        {
            if (selectedItem == null || e == null) return;
            swapFor = e; swapForItem = selectedItem;
            OpenBrowser(e.bone != null ? "bone" : "blend");
        }

        // A bone, shape or clip was clicked while choosing for a missing name.
        void SwapPicked(string name, string mesh, bool bone)
        {
            PoseMissing.Entry e = swapFor;
            swapFor = null;
            if (e == null || swapForItem != selectedItem || selectedItem == null) { SetStatus("the item changed, pick again"); OpenBrowser("missing"); return; }
            string was = e.label, why;
            bool ok = e.bone != null ? PoseMissing.SwapBone(selectedItem, e.bone, name, out why)
                                     : PoseMissing.SwapBlend(selectedItem, e.blend, mesh, name, out why);
            OpenBrowser("missing");
            if (!ok) { SetStatus("could not swap: " + why); return; }
            AfterSwap("'" + was + "' now uses '" + name + "'");
        }

        void MissUndo(object o)
        {
            if (selectedItem == null) return;
            string why;
            BoneTarget b = o as BoneTarget;
            BlendTarget s = o as BlendTarget;
            string now = b != null ? b.bone : PoseMissing.BlendLabel(s);
            bool ok = b != null ? PoseMissing.Undo(selectedItem, b, out why) : PoseMissing.Undo(selectedItem, s, out why);
            if (!ok) { SetStatus("could not undo: " + why); return; }
            AfterSwap("'" + now + "' is back to its old name");
        }

        void MissAuto()
        {
            if (selectedItem == null) return;
            List<string> done = new List<string>();
            int n = PoseMissing.AutoMatch(selectedItem, boundAvatar, boundAnimator, VrmClipNames(), MatchMin(), done);
            if (n == 0) { SetStatus("no missing name has a close enough match" + (config.settings.matchLoose ? "" : ", try Matching: Loose")); return; }
            AfterSwap("matched " + n + ": " + string.Join(", ", done.ToArray()));
        }

        void MissToggleLoose()
        {
            config.settings.matchLoose = !config.settings.matchLoose;
            RebuildTree();
            SetStatus("matching is now " + (config.settings.matchLoose ? "loose: weaker guesses count too" : "careful: only close names count") + ". Save to keep this setting");
        }

        void MissToggleOnImport()
        {
            config.settings.autoMatchMissing = !config.settings.autoMatchMissing;
            RebuildTree();
            SetStatus("auto-match after an import is " + (config.settings.autoMatchMissing ? "on" : "off") + ". Save to keep this setting");
        }

        void AfterSwap(string msg)
        {
            Rebind();
            RefreshBoneList();
            RefreshBlendList();
            if (timeline != null) timeline.OnKeysChanged();
            UpdateMissingButton();
            if (browserWindow != null && browserWindow.activeSelf && browserMode == "missing") RebuildTree();
            SetStatus(msg + ". Save to keep.");
        }

        // After an import: swap what matches by itself (when that is on) and say what is left.
        string MissingAfterImport(List<PoseItem> items)
        {
            if (items == null || boundAvatar == null) return "";
            int matched = 0, left = 0;
            try
            {
                List<string> clips = VrmClipNames();
                bool auto = config.settings.autoMatchMissing;
                foreach (PoseItem it in items)
                {
                    if (it == null) continue;
                    if (auto) matched += PoseMissing.AutoMatch(it, boundAvatar, boundAnimator, clips, MatchMin(), null);
                    left += PoseMissing.Find(it, boundAvatar, boundAnimator, clips, null).Count;
                }
            }
            catch (Exception e) { Debug.LogWarning("[PoseStudio] auto-match: " + e); }
            string s = "";
            if (matched > 0) s += " Matched " + matched + " missing name" + (matched == 1 ? "" : "s") + " to this model's.";
            if (left > 0) s += " " + left + " name" + (left == 1 ? " is" : "s are") + " still not on this model: Missing names swaps them.";
            return s;
        }
    }
}
