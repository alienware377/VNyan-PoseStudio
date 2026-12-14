using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // The "Only one at a time" section of the window: makes, renames, fills and deletes the
    // sets (the same controls as Groups), and a Suggest button that proposes sets for outfits.
    // Built at runtime like the Groups section, from the window's own controls.
    public partial class PoseStudioPlugin
    {
        int swIndex;
        bool swUiReady;
        InputField swNameField;
        Text swInfo;
        Button swGoBackBtn;
        GameObject swPicker, swTools;
        Text swPickTitle;
        InputField swFilter;
        RectTransform swContent, swScroll;
        float swPickerH;
        bool swSuggestMode;
        List<List<PoseItem>> swSuggested = new List<List<PoseItem>>();
        readonly List<KeyValuePair<PoseItem, Button>> swRows = new List<KeyValuePair<PoseItem, Button>>();

        const float SW_SUGGEST_H = 92f;

        PoseSwitchSet ActiveSwitchSet()
        {
            List<PoseSwitchSet> l = SwitchSets();
            if (l.Count == 0) { swIndex = 0; return null; }
            swIndex = Mathf.Clamp(swIndex, 0, l.Count - 1);
            return l[swIndex];
        }

        bool TypingInSwitchBoxes()
        {
            return (swNameField != null && swNameField.isFocused) || (swFilter != null && swFilter.isFocused);
        }

        // ========================= the section =========================

        // Runs after SetupGroupsUI and before BuildSections: the rows go under the Groups block
        // and everything below moves down, so the header becomes a foldout like the others.
        void SetupSwitchUI()
        {
            RectTransform above = FindControl<RectTransform>("Button_ExportPoses");
            if (above == null) above = FindControl<RectTransform>("Button_RemoveItem");
            Text hdr = FindControl<Text>("Hdr_Keyframes");
            if (hdr == null) hdr = FindControl<Text>("Hdr_Bone");
            if (above == null || hdr == null || hdr.transform.parent != above.parent) return;
            RectTransform content = above.parent as RectTransform;
            if (content == null || !TopLeft(above) || !TopLeft(hdr.rectTransform)) return;

            if (tmplButton == null)
            {
                tmplButton = FindControl<Button>("Button_Save");
                if (tmplButton != null)
                {
                    Image bi = tmplButton.GetComponent<Image>();
                    if (bi != null && inputSprite == null) inputSprite = bi.sprite;
                }
            }

            const float GAP = 6f;
            float x0 = hdr.rectTransform.anchoredPosition.x;
            float cw = hdr.rectTransform.sizeDelta.x;
            RectTransform groupsEnd = FindControl<RectTransform>("Hdr_GroupsEnd");
            float top = (groupsEnd != null && groupsEnd.parent == content)
                ? -groupsEnd.anchoredPosition.y + 1f
                : -above.anchoredPosition.y + above.sizeDelta.y + 4f;
            const float BLOCK = 24f + 32f + 30f + 30f + 32f + 44f + 6f;

            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && -r.anchoredPosition.y >= top - 0.5f)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - BLOCK);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + BLOCK);

            Text sh = (Text)Instantiate(hdr, content);
            sh.name = "Hdr_Switch";
            sh.text = "Only one at a time";
            sh.rectTransform.anchoredPosition = new Vector2(x0, -top);
            float y = top + 24f;

            // Set  [<] [ name ] [>] [New] [Delete]
            MakeGrpLabel(content, "Sw_Lbl", "Set", x0, y, 46f, 26f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            float x = x0 + 48f;
            MakeGrpButton(content, "Sw_Prev", "<", x, y, 34f, 26f, OnSwPrev);
            x += 34f + GAP;      // wide enough for its own ? chip
            float nameW = cw - 48f - 34f - 34f - 60f - 68f - 4f * GAP;
            swNameField = MakeGrpInput(content, "Sw_Name", x, y, nameW, 26f, "no sets yet");
            swNameField.onEndEdit.AddListener(OnSwNameEdited);
            x += nameW + GAP;
            MakeGrpButton(content, "Sw_Next", ">", x, y, 34f, 26f, OnSwNext);
            x += 34f + GAP;
            MakeGrpButton(content, "Sw_New", "New", x, y, 60f, 26f, OnSwNew);
            x += 60f + GAP;
            MakeGrpButton(content, "Sw_Delete", "Delete", x, y, 68f, 26f, OnSwDelete);
            y += 32f;

            float b2 = (cw - GAP) / 2f;
            MakeGrpButton(content, "Sw_Pick", "Pick poses...", x0, y, b2, 26f, OnSwPickClicked);
            MakeGrpButton(content, "Sw_AddThis", "+/- this pose", x0 + b2 + GAP, y, b2, 26f, OnSwToggleThis);
            y += 30f;

            swGoBackBtn = MakeGrpButton(content, "Sw_GoBack", "", x0, y, cw, 26f, OnSwGoBack);
            y += 30f;

            MakeGrpButton(content, "Sw_Suggest", "Suggest sets (outfits)...", x0, y, cw, 26f, OnSwSuggestClicked);
            y += 32f;

            swInfo = MakeGrpLabel(content, "Sw_Info", "", x0, y, cw, 44f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            swInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            swInfo.verticalOverflow = VerticalWrapMode.Truncate;

            GameObject end = new GameObject("Hdr_SwitchEnd", typeof(RectTransform));
            PlaceAt(end, content, x0, top + BLOCK - 1f, cw, 0f);

            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt != null) BuildSwPicker(wrt.rect.width, wrt.rect.height);
            swUiReady = true;
        }

        void BuildSwPicker(float windowW, float height)
        {
            swPickerH = height;
            swPicker = new GameObject("Sw_Picker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            PlaceAt(swPicker, window.transform, windowW + 8f, 0f, GRP_PICKER_W, height);
            Image pimg = swPicker.GetComponent<Image>();
            Image wimg = window.GetComponent<Image>();
            if (wimg != null) { pimg.sprite = wimg.sprite; pimg.type = wimg.type; pimg.color = wimg.color; }
            else pimg.color = new Color(0.13f, 0.13f, 0.15f, 0.96f);

            const float P = 12f;
            float cw = GRP_PICKER_W - 2f * P;
            float titleW = GRP_PICKER_W - P - PluginChrome.XInset - PluginChrome.XSize - 4f;
            swPickTitle = MakeGrpLabel(swPicker.transform, "Sw_PickTitle", "", P, 10f, titleW, 20f, 13, TextAnchor.MiddleCenter, FontStyle.Bold);

            swTools = new GameObject("Sw_Tools", typeof(RectTransform));
            PlaceAt(swTools, swPicker.transform, 0f, 36f, GRP_PICKER_W, 64f);
            MakeGrpLabel(swTools.transform, "Sw_FindLbl", "Find", P, 0f, 40f, 26f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            swFilter = MakeGrpInput(swTools.transform, "Sw_Find", P + 42f, 0f, cw - 42f, 26f, "type part of a name");
            swFilter.onValueChanged.AddListener(delegate(string s) { RebuildSwRows(true); });
            float b3 = (cw - 2f * 6f) / 3f;
            MakeGrpButton(swTools.transform, "Sw_TickAll", "Tick shown", P, 32f, b3, 26f, delegate { SwTickShown(true); });
            MakeGrpButton(swTools.transform, "Sw_UntickAll", "Untick shown", P + b3 + 6f, 32f, b3, 26f, delegate { SwTickShown(false); });
            MakeGrpButton(swTools.transform, "Sw_PickDone", "Done", P + 2f * (b3 + 6f), 32f, b3, 26f, CloseSwitchPicker);

            GameObject sc = new GameObject("Sw_Scroll", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect));
            PlaceAt(sc, swPicker.transform, P, 100f, cw, height - 100f - P);
            PluginChrome.Stretch(sc.GetComponent<RectTransform>(), P, 100f, P, P);
            sc.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);
            swScroll = sc.GetComponent<RectTransform>();
            swContent = FillScroll(sc.GetComponent<ScrollRect>(), 2f, "Sw_Scrollbar");

            CapSidePanel(swPicker, 360f);
            PluginChrome.EnsureCloseX(swPicker.GetComponent<RectTransform>(), CloseSwitchPicker, uiFont);
            swPicker.SetActive(false);
        }

        // ========================= buttons =========================

        void OnSwNew()
        {
            if (config == null) return;
            PoseSwitchSet s = new PoseSwitchSet();
            s.name = UniqueSwitchName("only one");
            SwitchSets().Add(s);
            swIndex = SwitchSets().Count - 1;
            OpenSwPicker(false);
            RefreshSwitchUI();
            SetStatus("made '" + s.name + "': tick the poses of which only one may be on, rename it in the box. Save to keep.");
        }

        void OnSwDelete()
        {
            PoseSwitchSet s = ActiveSwitchSet();
            if (s == null) { SetStatus("no set to delete"); return; }
            SwitchSets().Remove(s);
            if (SwitchSets().Count == 0) CloseSwitchPicker();
            RefreshSwitchUI();
            SetStatus("deleted set '" + s.name + "' (its poses stay as they are). Save to keep this change");
        }

        void OnSwGoBack()
        {
            PoseSwitchSet s = ActiveSwitchSet();
            if (s == null) return;
            s.goBack = !s.goBack;
            RefreshSwitchUI();
            SetStatus(s.goBack
                ? "'" + s.name + "': switching a pose off brings back the one it replaced. Save to keep."
                : "'" + s.name + "': switching a pose off leaves none of the set on. Save to keep.");
        }

        void OnSwPrev() { StepSwitchSet(-1); }
        void OnSwNext() { StepSwitchSet(1); }

        void StepSwitchSet(int d)
        {
            int n = config == null ? 0 : SwitchSets().Count;
            if (n == 0) { SetStatus("no sets yet: press New to make one"); return; }
            swIndex = ((swIndex + d) % n + n) % n;
            RefreshSwitchUI();
        }

        void OnSwNameEdited(string text)
        {
            if (suppressCallbacks) return;
            PoseSwitchSet s = ActiveSwitchSet();
            string nm = text == null ? "" : text.Trim();
            if (s == null || nm.Length == 0 || nm == s.name) { RefreshSwitchUI(); return; }
            if (SwNameTaken(nm, s)) { SetStatus("there is already a set called '" + nm + "'"); RefreshSwitchUI(); return; }
            s.name = nm;
            RefreshSwitchUI();
            SetStatus("set renamed to '" + nm + "'. Save to keep.");
        }

        void OnSwToggleThis()
        {
            if (selectedItem == null) { SetStatus("pick a pose first"); return; }
            PoseSwitchSet s = ActiveSwitchSet();
            if (s == null) { SetStatus("no set yet: press New to make one"); return; }
            bool add = !InSwitchSet(s, selectedItem);
            SwSetMember(s, selectedItem, add);
            RefreshSwitchUI();
            SetStatus((add ? "added '" : "took '") + selectedItem.name + (add ? "' to '" : "' out of '") + s.name + "'. Save to keep."
                + (add && SwFollows(selectedItem) ? " It follows a blendshape, so this set will not switch it." : ""));
        }

        void OnSwPickClicked()
        {
            if (swPicker == null) return;
            if (swPicker.activeSelf && !swSuggestMode && swRuleItem == null) { CloseSwitchPicker(); return; }
            if (ActiveSwitchSet() == null) { SetStatus("no set yet: press New to make one"); return; }
            OpenSwPicker(false);
        }

        void OnSwSuggestClicked()
        {
            if (swPicker == null) return;
            if (swPicker.activeSelf && swSuggestMode) { CloseSwitchPicker(); return; }
            OpenSwPicker(true);
        }

        void OpenSwPicker(bool suggest) { OpenSwPicker(suggest, null); }

        void OpenSwPicker(bool suggest, PoseItem ruleFor)
        {
            if (swPicker == null) return;
            ClosePicker();
            if (browserWindow != null) browserWindow.SetActive(false);
            swRuleItem = ruleFor;
            swSuggestMode = suggest;
            PlaceSwPicker();
            swPicker.SetActive(true);
            if (swFilter != null) swFilter.text = "";
            if (suggest) swSuggested = SwitchSuggestions();
            RebuildSwRows(true);
            if (!suggest) SwScrollToFirstMember();
            RefreshSwitchUI();
        }

        // The list opens on the first pose that is in the set, so the set can be seen at once.
        void SwScrollToFirstMember()
        {
            PoseSwitchSet s = ActiveSwitchSet();
            if (swContent == null || (s == null && swRuleItem == null)) return;
            for (int i = 0; i < swRows.Count; i++)
            {
                if (!SwTicked(s, swRows[i].Key)) continue;
                float view = ((RectTransform)swContent.parent).rect.height;
                float y = Mathf.Max(0f, i * GRP_ROW_H - GRP_ROW_H);
                swContent.anchoredPosition = new Vector2(0f, Mathf.Clamp(y, 0f, Mathf.Max(0f, swContent.sizeDelta.y - view)));
                return;
            }
        }

        void CloseSwitchPicker()
        {
            swRuleItem = null;
            if (swPicker != null) swPicker.SetActive(false);
        }

        // Right of the window, or left of it when only that side has room on screen.
        void PlaceSwPicker()
        {
            RectTransform wrt = window.GetComponent<RectTransform>();
            RectTransform prt = swPicker.GetComponent<RectTransform>();
            float x = wrt.rect.width + 8f;
            Canvas cv = window.GetComponentInParent<Canvas>();
            RectTransform crt = cv != null ? cv.rootCanvas.transform as RectTransform : null;
            if (crt != null)
            {
                Vector3[] c = new Vector3[4];
                crt.GetWorldCorners(c);
                float right = wrt.InverseTransformPoint(c[2]).x - wrt.rect.xMax;
                float left = wrt.rect.xMin - wrt.InverseTransformPoint(c[0]).x;
                if (right < GRP_PICKER_W + 8f && left > right) x = -GRP_PICKER_W - 8f;
            }
            prt.anchoredPosition = new Vector2(x, 0f);

            // The suggestions have no search box, so the list starts higher.
            float top = swSuggestMode ? 36f : 100f;
            PluginChrome.Stretch(swScroll, 12f, top, 12f, 12f);
            swTools.SetActive(!swSuggestMode);
        }

        bool SwShows(PoseItem it)
        {
            string f = swFilter == null ? "" : (swFilter.text ?? "").Trim();
            return f.Length == 0 || (it.name ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ========================= the lists =========================

        void RebuildSwRows(bool toTop)
        {
            if (swContent == null || swPicker == null || !swPicker.activeSelf) return;
            float keepY = swContent.anchoredPosition.y;
            for (int i = swContent.childCount - 1; i >= 0; i--)
                Destroy(swContent.GetChild(i).gameObject);
            swRows.Clear();

            float w = GRP_PICKER_W - 24f - 4f - TREE_BAR_W;
            float y = 0f;
            y = BuildRuleMissingRows(y, w);
            if (swSuggestMode) y = BuildSwSuggestRows(w);
            else if (config != null && config.items != null)
                for (int i = 0; i < config.items.Count; i++)
                {
                    PoseItem it = config.items[i];
                    if (it == null || string.IsNullOrEmpty(it.name) || it == swRuleItem || !SwShows(it)) continue;
                    PoseItem cap = it;
                    GameObject row = new GameObject("Row_" + it.name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                    PlaceAt(row, swContent, 0f, y, w, GRP_ROW_H - 2f);
                    Button btn = row.GetComponent<Button>();
                    btn.targetGraphic = row.GetComponent<Image>();
                    btn.onClick.AddListener(delegate { OnSwRowClicked(cap); });
                    Text t = MakeFillText(row.transform, "Text", "", 6f);
                    t.color = new Color(0.9f, 0.92f, 1f, 1f);
                    swRows.Add(new KeyValuePair<PoseItem, Button>(it, btn));
                    y += GRP_ROW_H;
                }
            swContent.sizeDelta = new Vector2(0f, y);
            float view = ((RectTransform)swContent.parent).rect.height;
            swContent.anchoredPosition = new Vector2(0f, toTop ? 0f : Mathf.Clamp(keepY, 0f, Mathf.Max(0f, y - view)));
            RefreshSwLabels();
        }

        float BuildSwSuggestRows(float w)
        {
            float y = 0f;
            if (swSuggested.Count == 0)
            {
                Text none = MakeGrpLabel(swContent, "Sw_None",
                    "Nothing to suggest. Outfits are found when several poses each hide most of the same meshes. "
                    + "Hair styles, hats and the like are made by hand: New, then Pick poses.",
                    4f, 4f, w - 8f, 90f, 12, TextAnchor.UpperLeft, FontStyle.Italic);
                none.horizontalOverflow = HorizontalWrapMode.Wrap;
                return 100f;
            }
            for (int s = 0; s < swSuggested.Count; s++)
            {
                List<PoseItem> grp = swSuggested[s];
                int cap = s;
                GameObject row = new GameObject("Sug_" + s, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                PlaceAt(row, swContent, 0f, y, w, SW_SUGGEST_H - 2f);
                row.GetComponent<Image>().color = ROW_OUT;
                Button btn = row.GetComponent<Button>();
                btn.targetGraphic = row.GetComponent<Image>();
                btn.onClick.AddListener(delegate { OnSwSuggestionPicked(cap); });
                Text t = MakeFillText(row.transform, "Text", "", 6f);
                t.color = new Color(0.9f, 0.92f, 1f, 1f);
                t.alignment = TextAnchor.MiddleLeft;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.verticalOverflow = VerticalWrapMode.Truncate;
                t.text = grp.Count + " poses that hide mostly the same meshes. Click to make a set of:\n" + SwShortList(grp);
                y += SW_SUGGEST_H;
            }
            return y;
        }

        // Names without the words they all start with, e.g. "Cow Outfit, Vampire Outfit, ...".
        static string SwShortList(List<PoseItem> grp)
        {
            List<string> names = new List<string>();
            for (int i = 0; i < grp.Count; i++) names.Add(grp[i].name);
            string pre = names[0];
            for (int i = 1; i < names.Count; i++)
            {
                int k = 0;
                while (k < pre.Length && k < names[i].Length && pre[k] == names[i][k]) k++;
                pre = pre.Substring(0, k);
            }
            int sp = pre.LastIndexOf(' ');
            pre = sp > 0 ? pre.Substring(0, sp + 1) : "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < names.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(names[i].Substring(pre.Length));
            }
            return sb.ToString();
        }

        void OnSwSuggestionPicked(int i)
        {
            if (i < 0 || i >= swSuggested.Count) return;
            PoseSwitchSet s = new PoseSwitchSet();
            s.name = UniqueSwitchName("only one");
            List<PoseItem> grp = swSuggested[i];
            for (int k = 0; k < grp.Count; k++) SwSetMember(s, grp[k], true);
            SwitchSets().Add(s);
            swIndex = SwitchSets().Count - 1;
            OpenSwPicker(false);
            RefreshSwitchUI();
            SetStatus("made '" + s.name + "' with " + grp.Count + " poses: untick any that do not belong, rename it in the box. Save to keep.");
        }

        void RefreshSwLabels()
        {
            PoseSwitchSet s = ActiveSwitchSet();
            for (int i = 0; i < swRows.Count; i++)
            {
                Button b = swRows[i].Value;
                if (b == null) continue;
                PoseItem it = swRows[i].Key;
                bool on = SwTicked(s, it);
                b.GetComponent<Image>().color = on ? ROW_IN : ROW_OUT;
                Text t = b.GetComponentInChildren<Text>(true);
                if (t != null)
                    t.text = (on ? "[x]  " : "[  ]  ") + ItemLabel(it) + (swRuleItem == null && SwHasExtras(it) ? " *" : "") + (it.active ? "  (on)" : "");
            }
        }

        bool SwTicked(PoseSwitchSet s, PoseItem it)
        {
            if (swRuleItem == null) return InSwitchSet(s, it);
            return it != null && swRuleItem.onWith != null && swRuleItem.onWith.Contains(it.name);
        }

        void OnSwRowClicked(PoseItem it)
        {
            if (swRuleItem != null) { ToggleRuleName(swRuleItem, it.name); return; }
            PoseSwitchSet s = ActiveSwitchSet();
            if (s == null || it == null) return;
            SwSetMember(s, it, !InSwitchSet(s, it));
            RefreshSwitchUI();
        }

        void SwTickShown(bool on)
        {
            if (swRuleItem != null)
            {
                if (swRuleItem.onWith == null) swRuleItem.onWith = new List<string>();
                for (int i = 0; i < swRows.Count; i++)
                {
                    swRuleItem.onWith.Remove(swRows[i].Key.name);
                    if (on) swRuleItem.onWith.Add(swRows[i].Key.name);
                }
                RuleEdited(swRuleItem);
                return;
            }
            PoseSwitchSet s = ActiveSwitchSet();
            if (s == null) return;
            for (int i = 0; i < swRows.Count; i++) SwSetMember(s, swRows[i].Key, on);
            RefreshSwitchUI();
            SetStatus((on ? "ticked " : "unticked ") + swRows.Count + " pose(s) in '" + s.name + "'. Save to keep.");
        }

        // ========================= what the section shows =========================

        void RefreshSwitchUI()
        {
            if (!swUiReady || config == null) return;
            PoseSwitchSet s = ActiveSwitchSet();
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            if (swNameField != null)
            {
                swNameField.text = s == null ? "" : s.name;
                swNameField.interactable = s != null;
            }
            suppressCallbacks = was;

            if (swGoBackBtn != null)
            {
                swGoBackBtn.interactable = s != null;
                Text gt = swGoBackBtn.GetComponentInChildren<Text>(true);
                if (gt != null)
                    gt.text = (s != null && s.goBack ? "[x]  " : "[  ]  ") + "Switching one off brings back the one it replaced";
            }

            if (swInfo != null)
            {
                if (s == null)
                {
                    swInfo.text = "No sets yet. In a set only one pose stays on: turning one on turns the others off "
                        + "(outfits, hair). New makes a set, Suggest looks for outfits.";
                }
                else
                {
                    List<PoseItem> mem = SwMembersOf(s);
                    StringBuilder sb = new StringBuilder();
                    sb.Append("Set ").Append(swIndex + 1).Append(" of ").Append(SwitchSets().Count).Append(", ")
                      .Append(mem.Count).Append(" pose(s): turning one on turns the others off.");
                    if (selectedItem != null)
                        sb.Append(InSwitchSet(s, selectedItem) ? " The shown pose is in it." : " The shown pose is not in it.");
                    List<PoseItem> on = new List<PoseItem>();
                    bool extras = false;
                    for (int i = 0; i < mem.Count; i++)
                    {
                        if (mem[i].active && !SwFollows(mem[i])) on.Add(mem[i]);
                        if (SwHasExtras(mem[i])) extras = true;
                    }
                    if (on.Count > 1) sb.Append(" ").Append(on.Count).Append(" are on right now, turn one on again to sort it out.");
                    if (extras) sb.Append(" * also moves bones or shapes, which go off with it.");
                    swInfo.text = sb.ToString();
                }
            }
            if (swPicker != null && swPicker.activeSelf)
            {
                if (swSuggestMode) swPickTitle.text = "Suggested sets";
                else if (swRuleItem != null) swPickTitle.text = "'" + swRuleItem.name + "' turns on with";
                else swPickTitle.text = s == null ? "Poses in the set" : "Poses in '" + s.name + "'";
                FitTitleFont(swPickTitle, 13);
                if (!swSuggestMode) RefreshSwLabels();
            }
        }
    }
}
