using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PoseStudio
{
    // Folders for the pose list. The item picker at the top opens as a folder tree: every group
    // is a folder that opens and shuts, with its poses inside, and poses in no group are listed
    // underneath. The Groups section makes, renames, fills and deletes the folders. A pose can
    // sit in several groups; groups never change how a pose plays.
    // Everything is built at runtime under the prefab window (cloned from its own controls so it
    // looks the same), so the .vnobj bundle did not need a rebuild.
    public partial class PoseStudioPlugin
    {
        const float GRP_PICKER_W = 340f;
        const float GRP_ROW_H = 26f;
        const float TREE_ROW_H = 22f;
        const float TREE_INDENT = 18f;
        const float TREE_BAR_W = 14f;
        const float TREE_HEAD = 18f;        // a strip above the list rows for its "?" chip

        int groupIndex;
        bool groupUiReady;
        InputField groupNameField;
        Text groupInfo;
        Button tmplButton;
        Sprite inputSprite;

        GameObject picker;
        Text pickerTitle;
        InputField pickerFilter;
        RectTransform pickerContent;
        readonly List<KeyValuePair<PoseItem, Button>> pickerRows = new List<KeyValuePair<PoseItem, Button>>();

        GameObject treePanel;
        GameObject treeBlocker;
        RectTransform treeContent;
        ScrollRect treeScroll;
        float treeW, treeMaxH;
        // Which folders are open (kept while VNyan runs; a rename keeps it).
        readonly Dictionary<PoseGroup, bool> treeOpen = new Dictionary<PoseGroup, bool>();

        static readonly Color ROW_IN = new Color(0.22f, 0.42f, 0.28f, 0.95f);
        static readonly Color ROW_OUT = new Color(0.20f, 0.20f, 0.24f, 0.95f);
        static readonly Color TREE_SEL = new Color(0.24f, 0.50f, 0.32f, 1f);
        static readonly Color TREE_FOLDER = new Color(1f, 0.86f, 0.55f, 1f);
        static readonly Color TREE_ITEM = new Color(0.88f, 0.91f, 1f, 1f);

        // ========================= lookups =========================

        List<PoseGroup> Groups()
        {
            if (config.groups == null) config.groups = new List<PoseGroup>();
            return config.groups;
        }

        PoseGroup ActiveGroup()
        {
            if (config == null) return null;
            List<PoseGroup> gs = Groups();
            if (gs.Count == 0) { groupIndex = 0; return null; }
            groupIndex = Mathf.Clamp(groupIndex, 0, gs.Count - 1);
            return gs[groupIndex];
        }

        static int IndexIn(PoseGroup g, string name)
        {
            if (g == null || g.members == null || name == null) return -1;
            return g.members.IndexOf(name);
        }

        static bool InGroup(PoseGroup g, PoseItem it)
        {
            return it != null && IndexIn(g, it.name) >= 0;
        }

        static void SetMember(PoseGroup g, PoseItem it, bool on)
        {
            if (g == null || it == null || string.IsNullOrEmpty(it.name)) return;
            if (g.members == null) g.members = new List<string>();
            int i = IndexIn(g, it.name);
            if (on && i < 0) g.members.Add(it.name);
            else if (!on && i >= 0) g.members.RemoveAt(i);
        }

        // Members of a group that exist in the config (in list order).
        List<PoseItem> MembersOf(PoseGroup g)
        {
            List<PoseItem> res = new List<PoseItem>();
            if (g == null || config == null || config.items == null) return res;
            for (int i = 0; i < config.items.Count; i++)
                if (InGroup(g, config.items[i])) res.Add(config.items[i]);
            return res;
        }

        bool HasItemNamed(string name)
        {
            if (config == null || config.items == null) return false;
            for (int i = 0; i < config.items.Count; i++)
                if (config.items[i] != null && config.items[i].name == name) return true;
            return false;
        }

        // Called after a pose is removed. A second pose with the same name keeps its place.
        void ForgetInGroups(string name)
        {
            ForgetInFavs(name);
            ForgetInSets(name);
            ForgetInFollow(name);
            if (config == null || config.groups == null || HasItemNamed(name)) return;
            for (int g = 0; g < config.groups.Count; g++)
            {
                PoseGroup grp = config.groups[g];
                if (grp != null && grp.members != null) grp.members.RemoveAll(delegate(string m) { return m == name; });
            }
        }

        // Called after a pose is renamed, so it stays in its groups.
        void RenameInGroups(string was, string now)
        {
            RenameInFavs(was, now);
            RenameInSets(was, now);
            RenameInFollow(was, now);
            RenameInRules(was, now);
            if (config == null || config.groups == null || was == now || string.IsNullOrEmpty(now)) return;
            bool keepOld = HasItemNamed(was);
            for (int g = 0; g < config.groups.Count; g++)
            {
                PoseGroup grp = config.groups[g];
                int i = IndexIn(grp, was);
                if (i < 0) continue;
                bool have = IndexIn(grp, now) >= 0;
                if (keepOld) { if (!have) grp.members.Add(now); }
                else if (have) grp.members.RemoveAt(i);
                else grp.members[i] = now;
            }
        }

        bool GroupNameTaken(string name, PoseGroup except)
        {
            List<PoseGroup> gs = Groups();
            for (int i = 0; i < gs.Count; i++)
                if (gs[i] != null && gs[i] != except && string.Equals(gs[i].name, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        string UniqueGroupName()
        {
            int k = Groups().Count + 1;
            string n = "group " + k;
            while (GroupNameTaken(n, null) && k < 1000) n = "group " + (++k);
            return n;
        }

        // Typing into one of the group boxes must not fire pose hotkeys.
        bool TypingInGroupBoxes()
        {
            return (groupNameField != null && groupNameField.isFocused)
                || (pickerFilter != null && pickerFilter.isFocused)
                || TypingInSwitchBoxes();
        }

        // ----- export / import -----

        // The groups that hold an exported pose, with just those members.
        List<PoseGroup> GroupsForExport(List<PoseItem> items)
        {
            List<PoseGroup> res = new List<PoseGroup>();
            List<PoseGroup> gs = Groups();
            for (int g = 0; g < gs.Count; g++)
            {
                if (gs[g] == null) continue;
                PoseGroup copy = new PoseGroup();
                copy.name = gs[g].name;
                for (int i = 0; i < items.Count; i++)
                    if (InGroup(gs[g], items[i])) SetMember(copy, items[i], true);
                if (copy.members.Count > 0) res.Add(copy);
            }
            return res;
        }

        // Puts imported poses into the groups they came with, making a group that is missing.
        // nameOf: name in the file -> name it got here (only the poses that were brought in).
        int MergeImportedGroups(List<PoseGroup> incoming, Dictionary<string, string> nameOf)
        {
            int made = 0;
            if (incoming == null) return 0;
            for (int g = 0; g < incoming.Count; g++)
            {
                PoseGroup src = incoming[g];
                if (src == null || src.members == null || string.IsNullOrEmpty(src.name)) continue;
                PoseGroup dst = null;
                for (int m = 0; m < src.members.Count; m++)
                {
                    string now;
                    if (src.members[m] == null || !nameOf.TryGetValue(src.members[m], out now)) continue;
                    if (dst == null)
                    {
                        List<PoseGroup> gs = Groups();
                        for (int i = 0; i < gs.Count && dst == null; i++)
                            if (gs[i] != null && string.Equals(gs[i].name, src.name, StringComparison.OrdinalIgnoreCase)) dst = gs[i];
                        if (dst == null) { dst = new PoseGroup(); dst.name = src.name; gs.Add(dst); made++; }
                        if (dst.members == null) dst.members = new List<string>();
                    }
                    if (IndexIn(dst, now) < 0) dst.members.Add(now);
                }
            }
            return made;
        }

        // ========================= the Groups section =========================

        // Runs before BuildSections, which turns the header into a foldout: the rows go between
        // Export / Import and the rows under them, and everything below moves down.
        void SetupGroupsUI()
        {
            RectTransform above = FindControl<RectTransform>("Button_ExportPoses");
            if (above == null) above = FindControl<RectTransform>("Button_RemoveItem");
            Text hdr = FindControl<Text>("Hdr_Keyframes");
            if (hdr == null) hdr = FindControl<Text>("Hdr_Bone");
            if (above == null || hdr == null || hdr.transform.parent != above.parent) return;
            RectTransform content = above.parent as RectTransform;
            if (content == null || !TopLeft(above) || !TopLeft(hdr.rectTransform)) return;

            tmplButton = FindControl<Button>("Button_Save");
            if (tmplButton != null)
            {
                Image bi = tmplButton.GetComponent<Image>();
                if (bi != null) inputSprite = bi.sprite;
            }

            const float GAP = 6f;
            float x0 = hdr.rectTransform.anchoredPosition.x;
            float cw = hdr.rectTransform.sizeDelta.x;
            float top = -above.anchoredPosition.y + above.sizeDelta.y + 4f;
            const float BLOCK = 24f + 32f + 30f + 30f + 6f;

            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && -r.anchoredPosition.y >= top - 3f)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - BLOCK);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + BLOCK);

            Text gh = (Text)Instantiate(hdr, content);
            gh.name = "Hdr_Groups";
            gh.text = "Groups";
            gh.rectTransform.anchoredPosition = new Vector2(x0, -top);
            float y = top + 24f;

            // Group  [<] [ name ] [>] [New] [Delete]
            MakeGrpLabel(content, "Grp_Lbl", "Group", x0, y, 46f, 26f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            float x = x0 + 48f;
            MakeGrpButton(content, "Grp_Prev", "<", x, y, 26f, 26f, OnGroupPrev);
            x += 26f + GAP;
            float nameW = cw - 48f - 26f - 26f - 60f - 68f - 4f * GAP;
            groupNameField = MakeGrpInput(content, "Grp_Name", x, y, nameW, 26f, "no groups yet");
            groupNameField.onEndEdit.AddListener(OnGroupNameEdited);
            x += nameW + GAP;
            MakeGrpButton(content, "Grp_Next", ">", x, y, 26f, 26f, OnGroupNext);
            x += 26f + GAP;
            MakeGrpButton(content, "Grp_New", "New", x, y, 60f, 26f, OnGroupNew);
            x += 60f + GAP;
            MakeGrpButton(content, "Grp_Delete", "Delete", x, y, 68f, 26f, OnGroupDelete);
            y += 32f;

            // Pick poses... | +/- this pose
            float b2 = (cw - GAP) / 2f;
            MakeGrpButton(content, "Grp_Pick", "Pick poses...", x0, y, b2, 26f, OnPickClicked);
            MakeGrpButton(content, "Grp_AddThis", "+/- this pose", x0 + b2 + GAP, y, b2, 26f, OnToggleThisClicked);
            y += 30f;

            groupInfo = MakeGrpLabel(content, "Grp_Info", "", x0, y, cw, 30f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            groupInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            groupInfo.verticalOverflow = VerticalWrapMode.Truncate;

            // The rows under the section belong to no foldout: this marker ends it.
            GameObject end = new GameObject("Hdr_GroupsEnd", typeof(RectTransform));
            PlaceAt(end, content, x0, top + BLOCK - 1f, cw, 0f);

            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt != null) BuildPicker(wrt.rect.width, wrt.rect.height);
            groupUiReady = true;
        }

        static bool TopLeft(RectTransform r)
        {
            Vector2 tl = new Vector2(0f, 1f);
            return r.anchorMin == tl && r.anchorMax == tl && r.pivot == tl;
        }

        void BuildPicker(float windowW, float height)
        {
            picker = new GameObject("Grp_Picker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            PlaceAt(picker, window.transform, windowW + 8f, 0f, GRP_PICKER_W, height);
            Image pimg = picker.GetComponent<Image>();
            Image wimg = window.GetComponent<Image>();
            if (wimg != null) { pimg.sprite = wimg.sprite; pimg.type = wimg.type; pimg.color = wimg.color; }
            else pimg.color = new Color(0.13f, 0.13f, 0.15f, 0.96f);

            const float P = 12f;
            float cw = GRP_PICKER_W - 2f * P;
            float y = 10f;
            // The title ends 4 px left of the shared X (PluginChrome) in the top-right corner.
            float titleW = GRP_PICKER_W - P - PluginChrome.XInset - PluginChrome.XSize - 4f;
            pickerTitle = MakeGrpLabel(picker.transform, "Grp_PickTitle", "", P, y, titleW, 20f, 13, TextAnchor.MiddleCenter, FontStyle.Bold);
            y += 26f;
            MakeGrpLabel(picker.transform, "Grp_FindLbl", "Find", P, y, 40f, 26f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            pickerFilter = MakeGrpInput(picker.transform, "Grp_Find", P + 42f, y, cw - 42f, 26f, "type part of a name");
            pickerFilter.onValueChanged.AddListener(delegate(string s) { RebuildPickerRows(true); });
            y += 32f;
            float b3 = (cw - 2f * 6f) / 3f;
            MakeGrpButton(picker.transform, "Grp_TickAll", "Tick shown", P, y, b3, 26f, delegate { TickShown(true); });
            MakeGrpButton(picker.transform, "Grp_UntickAll", "Untick shown", P + b3 + 6f, y, b3, 26f, delegate { TickShown(false); });
            MakeGrpButton(picker.transform, "Grp_PickDone", "Done", P + 2f * (b3 + 6f), y, b3, 26f, ClosePicker);
            y += 32f;

            GameObject sc = new GameObject("Grp_Scroll", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect));
            PlaceAt(sc, picker.transform, P, y, cw, height - y - P);
            PluginChrome.Stretch(sc.GetComponent<RectTransform>(), P, y, P, P);      // follows the panel's height
            sc.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);
            ScrollRect sr = sc.GetComponent<ScrollRect>();
            pickerContent = FillScroll(sr, 2f, "Grp_Scrollbar");

            // The shared X closes the picker too ("Done" stays as the confirm).
            PluginChrome.EnsureCloseX(picker.GetComponent<RectTransform>(), ClosePicker, uiFont);
            CapSidePanel(picker, 360f);       // as tall as the window, never past the screen
            picker.SetActive(false);
        }

        // Viewport, content and a scrollbar (a clone of the window's own) for a scroll list.
        RectTransform FillScroll(ScrollRect sr, float pad, string barName)
        {
            RectTransform srt = sr.GetComponent<RectTransform>();
            GameObject vp = new GameObject("Viewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D));
            RectTransform vrt = vp.GetComponent<RectTransform>();
            vrt.SetParent(srt, false);
            vrt.anchorMin = new Vector2(0f, 0f);
            vrt.anchorMax = new Vector2(1f, 1f);
            vrt.pivot = new Vector2(0f, 1f);
            vrt.offsetMin = new Vector2(pad, pad);
            vrt.offsetMax = new Vector2(-pad - TREE_BAR_W, -pad);
            vp.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);

            GameObject ct = new GameObject("Content", typeof(RectTransform));
            RectTransform crt = ct.GetComponent<RectTransform>();
            crt.SetParent(vrt, false);
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(0f, 1f);
            crt.offsetMin = new Vector2(0f, 0f);
            crt.offsetMax = new Vector2(0f, 0f);
            crt.sizeDelta = new Vector2(0f, 0f);

            sr.content = crt;
            sr.viewport = vrt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 24f;

            Scrollbar src = FindControl<Scrollbar>("Scrollbar_Vertical");
            if (src != null)
            {
                GameObject sb = (GameObject)Instantiate(src.gameObject, srt, false);
                sb.name = barName;
                RectTransform brt = sb.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(1f, 0f);
                brt.anchorMax = new Vector2(1f, 1f);
                brt.pivot = new Vector2(1f, 1f);
                brt.sizeDelta = new Vector2(TREE_BAR_W, 0f);
                brt.anchoredPosition = Vector2.zero;
                Scrollbar s = sb.GetComponent<Scrollbar>();
                s.onValueChanged = new Scrollbar.ScrollEvent();
                sr.verticalScrollbar = s;
                sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            }
            return crt;
        }

        // ----- small UI helpers -----

        static RectTransform PlaceAt(GameObject go, Transform parent, float x, float y, float w, float h)
        {
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -y);
            return rt;
        }

        Text MakeGrpLabel(Transform parent, string name, string text, float x, float y, float w, float h,
            int size, TextAnchor anchor, FontStyle style)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            PlaceAt(go, parent, x, y, w, h);
            Text t = go.GetComponent<Text>();
            t.text = text;
            t.font = uiFont;
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = anchor;
            t.color = Color.white;
            t.raycastTarget = false;
            t.supportRichText = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        // A button that looks like the window's own (a clone of Save); flat fallback without it.
        Button MakeGrpButton(Transform parent, string name, string label, float x, float y, float w, float h,
            UnityEngine.Events.UnityAction onClick)
        {
            GameObject go;
            Text t;
            if (tmplButton != null)
            {
                go = (GameObject)Instantiate(tmplButton.gameObject);
                go.name = name;
                PlaceAt(go, parent, x, y, w, h);
                t = go.GetComponentInChildren<Text>(true);
            }
            else
            {
                go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                PlaceAt(go, parent, x, y, w, h);
                go.GetComponent<Image>().color = new Color(0.85f, 0.85f, 0.88f, 1f);
                go.GetComponent<Button>().targetGraphic = go.GetComponent<Image>();
                t = MakeFillText(go.transform, "Text", "", 0f);
                t.alignment = TextAnchor.MiddleCenter;
            }
            if (t != null)
            {
                t.text = label;
                t.fontSize = 12;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            Button b = go.GetComponent<Button>();
            b.onClick = new Button.ButtonClickedEvent();
            if (onClick != null) b.onClick.AddListener(onClick);
            go.SetActive(true);
            return b;
        }

        InputField MakeGrpInput(Transform parent, string name, float x, float y, float w, float h, string hint)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            // Built inactive so the InputField's OnEnable sees its text and makes the caret.
            go.SetActive(false);
            PlaceAt(go, parent, x, y, w, h);
            Image img = go.GetComponent<Image>();
            if (inputSprite != null) { img.sprite = inputSprite; img.type = Image.Type.Sliced; }
            img.color = Color.white;

            Text ph = MakeFillText(go.transform, "Placeholder", hint, 6f);
            ph.fontStyle = FontStyle.Italic;
            ph.color = new Color(0.4f, 0.4f, 0.4f, 0.8f);
            Text tx = MakeFillText(go.transform, "Text", "", 6f);

            InputField f = go.AddComponent<InputField>();
            f.targetGraphic = img;
            f.textComponent = tx;
            f.placeholder = ph;
            f.lineType = InputField.LineType.SingleLine;
            f.customCaretColor = true;
            f.caretColor = new Color(0.05f, 0.05f, 0.07f, 1f);
            go.SetActive(true);
            return f;
        }

        Text MakeFillText(Transform parent, string name, string text, float pad)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = new Vector2(pad, 0f);
            rt.offsetMax = new Vector2(-pad, 0f);
            Text t = go.GetComponent<Text>();
            t.text = text;
            t.font = uiFont;
            t.fontSize = 12;
            t.color = new Color(0.05f, 0.05f, 0.07f, 1f);
            t.alignment = TextAnchor.MiddleLeft;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        // ----- groups -----

        void OnGroupNew()
        {
            if (config == null) return;
            PoseGroup g = new PoseGroup();
            g.name = UniqueGroupName();
            Groups().Add(g);
            groupIndex = Groups().Count - 1;
            RefreshGroupUI();
            OpenPicker();
            SetStatus("made '" + g.name + "': tick its poses in the list, rename it in the box. Save to keep.");
        }

        void OnGroupDelete()
        {
            PoseGroup g = ActiveGroup();
            if (g == null) { SetStatus("no group to delete"); return; }
            Groups().Remove(g);
            treeOpen.Remove(g);
            if (Groups().Count == 0) ClosePicker();
            RefreshGroupUI();
            SetStatus("deleted group '" + g.name + "' (its poses stay). Save to keep this change");
        }

        void OnGroupPrev() { StepGroup(-1); }
        void OnGroupNext() { StepGroup(1); }

        void StepGroup(int d)
        {
            int n = config == null ? 0 : Groups().Count;
            if (n == 0) { SetStatus("no groups yet: press New to make one"); return; }
            groupIndex = ((groupIndex + d) % n + n) % n;
            RefreshGroupUI();
        }

        void OnGroupNameEdited(string text)
        {
            if (suppressCallbacks) return;
            PoseGroup g = ActiveGroup();
            string nm = text == null ? "" : text.Trim();
            if (g == null || nm.Length == 0 || nm == g.name) { RefreshGroupUI(); return; }
            if (GroupNameTaken(nm, g)) { SetStatus("there is already a group called '" + nm + "'"); RefreshGroupUI(); return; }
            g.name = nm;
            RefreshGroupUI();
            SetStatus("group renamed to '" + nm + "'. Save to keep.");
        }

        void OnToggleThisClicked()
        {
            if (selectedItem == null) { SetStatus("pick a pose first"); return; }
            PoseGroup g = ActiveGroup();
            if (g == null) { SetStatus("no group yet: press New to make one"); return; }
            bool add = !InGroup(g, selectedItem);
            SetMember(g, selectedItem, add);
            RefreshGroupUI();
            SetStatus((add ? "added '" : "took '") + selectedItem.name + (add ? "' to '" : "' out of '") + g.name + "'. Save to keep.");
        }

        void RefreshGroupUI()
        {
            RefreshSwitchUI();
            if (treePanel != null && treePanel.activeSelf) RebuildTreeRows(false);
            if (!groupUiReady || config == null) return;

            PoseGroup g = ActiveGroup();
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            if (groupNameField != null)
            {
                groupNameField.text = g == null ? "" : g.name;
                groupNameField.interactable = g != null;
            }
            suppressCallbacks = was;

            if (g == null)
            {
                ClosePicker();
                if (groupInfo != null)
                    groupInfo.text = "No groups yet. New makes one: tick its poses, and it shows as a folder in the Item list.";
                return;
            }
            if (groupInfo != null)
            {
                string sel = selectedItem == null ? ""
                    : (InGroup(g, selectedItem) ? " The shown pose is in it." : " The shown pose is not in it.");
                groupInfo.text = "Group " + (groupIndex + 1) + " of " + Groups().Count + ", "
                    + MembersOf(g).Count + " pose(s)." + sel;
            }
            if (picker != null && picker.activeSelf)
            {
                RefreshPickerLabels();
                if (pickerTitle != null) { pickerTitle.text = "Poses in '" + g.name + "'"; FitTitleFont(pickerTitle, 13); }
            }
        }

        // The list itself changed (new, removed, renamed, reloaded).
        void RefreshGroupLists()
        {
            if (picker != null && picker.activeSelf) RebuildPickerRows(false);
            RefreshGroupUI();
        }

        // ----- side picker -----

        void OnPickClicked()
        {
            if (picker == null) return;
            if (picker.activeSelf) { ClosePicker(); return; }
            if (ActiveGroup() == null) { SetStatus("no group yet: press New to make one"); return; }
            OpenPicker();
        }

        void OpenPicker()
        {
            if (picker == null) return;
            CloseSwitchPicker();
            PlacePicker();
            picker.SetActive(true);
            if (pickerFilter != null) pickerFilter.text = "";
            RebuildPickerRows(true);
            RefreshGroupUI();
        }

        void ClosePicker()
        {
            if (picker != null) picker.SetActive(false);
        }

        // Right of the window, or left of it when only that side has room on screen.
        void PlacePicker()
        {
            RectTransform wrt = window.GetComponent<RectTransform>();
            RectTransform prt = picker.GetComponent<RectTransform>();
            float w = wrt.rect.width;
            float x = w + 8f;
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
        }

        bool PickerShows(PoseItem it)
        {
            string f = pickerFilter == null ? "" : (pickerFilter.text ?? "").Trim();
            return f.Length == 0 || (it.name ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string ItemLabel(PoseItem it)
        {
            return (string.IsNullOrEmpty(it.name) ? "(no name)" : it.name) + (it.type == "animation" ? "  (anim)" : "  (toggle)");
        }

        void RebuildPickerRows(bool toTop)
        {
            if (pickerContent == null || picker == null || !picker.activeSelf) return;
            float keepY = pickerContent.anchoredPosition.y;
            for (int i = pickerContent.childCount - 1; i >= 0; i--)
                Destroy(pickerContent.GetChild(i).gameObject);
            pickerRows.Clear();

            float w = GRP_PICKER_W - 24f - 4f - TREE_BAR_W;
            float y = 0f;
            if (config != null && config.items != null)
                for (int i = 0; i < config.items.Count; i++)
                {
                    PoseItem it = config.items[i];
                    if (it == null || string.IsNullOrEmpty(it.name) || !PickerShows(it)) continue;
                    PoseItem cap = it;
                    GameObject row = new GameObject("Row_" + it.name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                    PlaceAt(row, pickerContent, 0f, y, w, GRP_ROW_H - 2f);
                    Button btn = row.GetComponent<Button>();
                    btn.targetGraphic = row.GetComponent<Image>();
                    btn.onClick.AddListener(delegate { OnPickerRowClicked(cap); });
                    Text t = MakeFillText(row.transform, "Text", "", 6f);
                    t.color = new Color(0.9f, 0.92f, 1f, 1f);
                    pickerRows.Add(new KeyValuePair<PoseItem, Button>(it, btn));
                    y += GRP_ROW_H;
                }
            pickerContent.sizeDelta = new Vector2(0f, y);
            float view = ((RectTransform)pickerContent.parent).rect.height;
            pickerContent.anchoredPosition = new Vector2(0f, toTop ? 0f : Mathf.Clamp(keepY, 0f, Mathf.Max(0f, y - view)));
            RefreshPickerLabels();
        }

        void RefreshPickerLabels()
        {
            PoseGroup g = ActiveGroup();
            for (int i = 0; i < pickerRows.Count; i++)
            {
                Button b = pickerRows[i].Value;
                if (b == null) continue;
                bool on = InGroup(g, pickerRows[i].Key);
                b.GetComponent<Image>().color = on ? ROW_IN : ROW_OUT;
                Text t = b.GetComponentInChildren<Text>(true);
                if (t != null) t.text = (on ? "[x]  " : "[  ]  ") + ItemLabel(pickerRows[i].Key);
            }
        }

        void OnPickerRowClicked(PoseItem it)
        {
            PoseGroup g = ActiveGroup();
            if (g == null || it == null) return;
            SetMember(g, it, !InGroup(g, it));
            RefreshGroupUI();
        }

        void TickShown(bool on)
        {
            PoseGroup g = ActiveGroup();
            if (g == null) return;
            for (int i = 0; i < pickerRows.Count; i++) SetMember(g, pickerRows[i].Key, on);
            RefreshGroupUI();
            SetStatus((on ? "ticked " : "unticked ") + pickerRows.Count + " pose(s) in '" + g.name + "'. Save to keep.");
        }

        // ========================= the folder tree =========================

        // The prefab's Dropdown stays as the visible box and still holds the item index, but a
        // clear button on top of it opens the tree instead of Unity's flat list.
        void SetupTree()
        {
            if (window == null || itemDropdown == null) return;
            RectTransform drt = itemDropdown.GetComponent<RectTransform>();
            if (drt == null) return;

            // Pressing anywhere else in the window closes the tree.
            treeBlocker = new GameObject("Tree_Blocker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform brt = treeBlocker.GetComponent<RectTransform>();
            brt.SetParent(window.transform, false);
            brt.anchorMin = new Vector2(0f, 0f);
            brt.anchorMax = new Vector2(1f, 1f);
            brt.offsetMin = new Vector2(0f, 0f);
            brt.offsetMax = new Vector2(0f, 0f);
            treeBlocker.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);
            treeBlocker.AddComponent<PoseTreeOutside>().onPress = CloseTree;
            treeBlocker.SetActive(false);

            treePanel = new GameObject("Tree_Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Outline));
            PlaceAt(treePanel, window.transform, 0f, 0f, 200f, 200f);
            treePanel.GetComponent<Image>().color = new Color(0.10f, 0.10f, 0.12f, 1f);
            Outline ol = treePanel.GetComponent<Outline>();
            ol.effectColor = new Color(1f, 1f, 1f, 0.35f);
            ol.effectDistance = new Vector2(1f, -1f);

            GameObject sc = new GameObject("Tree_Scroll", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect));
            RectTransform srt = sc.GetComponent<RectTransform>();
            srt.SetParent(treePanel.transform, false);
            srt.anchorMin = new Vector2(0f, 0f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.offsetMin = new Vector2(4f, 4f);
            srt.offsetMax = new Vector2(-4f, -4f);
            sc.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            treeScroll = sc.GetComponent<ScrollRect>();
            treeContent = FillScroll(treeScroll, 0f, "Tree_Scrollbar");

            GameObject ov = new GameObject("Tree_Opener", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            RectTransform ort = ov.GetComponent<RectTransform>();
            ort.SetParent(drt, false);
            ort.anchorMin = new Vector2(0f, 0f);
            ort.anchorMax = new Vector2(1f, 1f);
            ort.offsetMin = new Vector2(0f, 0f);
            ort.offsetMax = new Vector2(0f, 0f);
            ov.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);
            Button ob = ov.GetComponent<Button>();
            ob.transition = Selectable.Transition.None;
            ob.onClick.AddListener(ToggleTree);

            // Submit on the keyboard would still open the old flat list.
            Navigation nav = new Navigation();
            nav.mode = Navigation.Mode.None;
            itemDropdown.navigation = nav;
            ob.navigation = nav;

            treePanel.SetActive(false);
        }

        void ToggleTree()
        {
            if (treePanel == null) return;
            if (treePanel.activeSelf) { CloseTree(); return; }
            PlaceTree();
            treeBlocker.SetActive(true);
            treeBlocker.transform.SetAsLastSibling();
            treePanel.SetActive(true);
            treePanel.transform.SetAsLastSibling();

            // The folder holding the shown pose is open, so its row can be shown.
            PoseGroup first = null;
            bool seen = false;
            if (selectedItem != null && config != null && config.groups != null)
                for (int i = 0; i < config.groups.Count && !seen; i++)
                {
                    if (!InGroup(config.groups[i], selectedItem)) continue;
                    if (first == null) first = config.groups[i];
                    seen = TreeIsOpen(config.groups[i]);
                }
            if (!seen && first != null) treeOpen[first] = true;
            RebuildTreeRows(true);
        }

        void CloseTree()
        {
            CloseRowMenu();
            if (treePanel != null) treePanel.SetActive(false);
            if (treeBlocker != null) treeBlocker.SetActive(false);
        }

        // Right under the box, wherever the window's own list is scrolled to.
        void PlaceTree()
        {
            RectTransform wrt = window.GetComponent<RectTransform>();
            Vector3[] c = new Vector3[4];
            itemDropdown.GetComponent<RectTransform>().GetWorldCorners(c);
            Vector3 br = wrt.InverseTransformPoint(c[3]);
            Rect wr = wrt.rect;
            float x = 14f;
            float y = Mathf.Max(0f, wr.yMax - br.y + 2f);
            treeW = Mathf.Max(200f, br.x - wr.xMin - x);
            treeMaxH = Mathf.Max(160f, wr.height - y - 52f);   // ends above Reload / Save
            PlaceAt(treePanel, window.transform, x, y, treeW, treeMaxH);
        }

        bool TreeIsOpen(PoseGroup g)
        {
            bool open;
            return g != null && treeOpen.TryGetValue(g, out open) && open;
        }

        void RebuildTreeRows(bool scrollToSelection)
        {
            if (treeContent == null || treePanel == null || !treePanel.activeSelf || config == null) return;
            float keepY = treeContent.anchoredPosition.y;
            for (int i = treeContent.childCount - 1; i >= 0; i--)
                Destroy(treeContent.GetChild(i).gameObject);
            favTreeStars.Clear();

            float w = treeW - 8f - TREE_BAR_W;
            float y = 0f, selY = -1f;
            List<PoseGroup> groups = Groups();
            HashSet<PoseItem> grouped = new HashSet<PoseItem>();

            for (int gi = 0; gi < groups.Count; gi++)
            {
                PoseGroup g = groups[gi];
                if (g == null) continue;
                List<PoseItem> mem = MembersOf(g);
                for (int m = 0; m < mem.Count; m++) grouped.Add(mem[m]);
                bool open = TreeIsOpen(g);

                PoseGroup cg = g;
                GameObject row = TreeRow(y, w, false);
                TreeButton(row.transform, (open ? "[-]  " : "[+]  ") + (string.IsNullOrEmpty(g.name) ? "group" : g.name)
                    + "   (" + mem.Count + ")", 0f, w, TREE_FOLDER, FontStyle.Bold, delegate { ToggleFolder(cg); });
                y += TREE_ROW_H;
                if (!open) continue;
                for (int m = 0; m < mem.Count; m++)
                {
                    if (mem[m] == selectedItem && selY < 0f) selY = y;
                    TreeItemRow(mem[m], ref y, w, TREE_INDENT + 12f);
                }
            }

            bool headed = false;
            if (config.items != null)
                for (int i = 0; i < config.items.Count; i++)
                {
                    PoseItem it = config.items[i];
                    if (it == null || grouped.Contains(it)) continue;
                    if (groups.Count > 0 && !headed)
                    {
                        MakeGrpLabel(treeContent, "Tree_Loose", "not in a group", 6f, y + 2f, w - 6f, TREE_ROW_H - 4f, 11,
                            TextAnchor.MiddleLeft, FontStyle.Italic).color = new Color(0.7f, 0.72f, 0.78f, 1f);
                        y += TREE_ROW_H;
                        headed = true;
                    }
                    if (it == selectedItem && selY < 0f) selY = y;
                    TreeItemRow(it, ref y, w, groups.Count > 0 ? 12f : 2f);
                }
            if (y == 0f)
            {
                MakeGrpLabel(treeContent, "Tree_Empty", "nothing here yet: press + Toggle or + Animation", 6f, 2f, w - 6f, TREE_ROW_H - 4f,
                    12, TextAnchor.MiddleLeft, FontStyle.Italic);
                y = TREE_ROW_H;
            }

            treeContent.sizeDelta = new Vector2(0f, y);
            float h = Mathf.Min(treeMaxH, y + 8f + TREE_HEAD);
            RectTransform prt = treePanel.GetComponent<RectTransform>();
            prt.sizeDelta = new Vector2(treeW, h);

            // Keep the scroll where it was (opening or shutting a folder), or show the selection.
            float view = h - 8f - TREE_HEAD;
            float want = keepY;
            if (scrollToSelection) want = selY >= 0f ? selY - view * 0.4f : 0f;
            treeScroll.velocity = Vector2.zero;
            treeContent.anchoredPosition = new Vector2(0f, Mathf.Clamp(want, 0f, Mathf.Max(0f, y - view)));
        }

        void TreeItemRow(PoseItem it, ref float y, float w, float indent)
        {
            PoseItem cap = it;
            bool sel = it == selectedItem;
            GameObject row = TreeRow(y, w, sel);
            GameObject btn = TreeButton(row.transform, ItemLabel(it), indent, w - indent - FAV_TREE_STAR - 4f, sel ? Color.white : TREE_ITEM,
                sel ? FontStyle.Bold : FontStyle.Normal, delegate { PickItem(cap); });
            btn.AddComponent<PoseRowClick>().onRight = delegate(PointerEventData e) { OpenRowMenu(cap, e); };
            FavTreeStar(row.transform, it, w - FAV_TREE_STAR - 2f);
            y += TREE_ROW_H;
        }

        GameObject TreeRow(float y, float w, bool highlighted)
        {
            GameObject row = new GameObject(highlighted ? "Tree_RowSelected" : "Tree_Row", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            PlaceAt(row, treeContent, 0f, y, w, TREE_ROW_H - 1f);
            Image img = row.GetComponent<Image>();
            img.color = highlighted ? TREE_SEL : new Color(0f, 0f, 0f, 0f);
            img.raycastTarget = false;
            return row;
        }

        GameObject TreeButton(Transform row, string label, float x, float w, Color color, FontStyle style,
            UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = new GameObject("Tree_Btn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            PlaceAt(go, row, x, 0f, w, TREE_ROW_H - 1f);
            Image img = go.GetComponent<Image>();
            img.color = Color.white;
            Button b = go.GetComponent<Button>();
            b.targetGraphic = img;
            ColorBlock cb = b.colors;
            cb.normalColor = new Color(1f, 1f, 1f, 0f);
            cb.selectedColor = new Color(1f, 1f, 1f, 0f);
            cb.disabledColor = new Color(1f, 1f, 1f, 0f);
            cb.highlightedColor = new Color(1f, 1f, 1f, 0.12f);
            cb.pressedColor = new Color(1f, 1f, 1f, 0.2f);
            cb.fadeDuration = 0f;          // a fade would start from white, a flash on every open
            b.colors = cb;
            b.onClick.AddListener(onClick);
            MakeGrpLabel(go.transform, "Text", label, 4f, 0f, w - 6f, TREE_ROW_H - 1f, 13, TextAnchor.MiddleLeft, style).color = color;
            return go;
        }

        // Opens or shuts a folder, and makes it the group the Groups section shows.
        void ToggleFolder(PoseGroup g)
        {
            if (g == null) return;
            treeOpen[g] = !TreeIsOpen(g);
            int gi = Groups().IndexOf(g);
            if (gi >= 0) groupIndex = gi;
            RefreshGroupUI();
        }

        void PickItem(PoseItem it)
        {
            CloseTree();
            int i = config != null && config.items != null ? config.items.IndexOf(it) : -1;
            if (i < 0) return;
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            itemDropdown.value = i;
            itemDropdown.RefreshShownValue();
            suppressCallbacks = was;
            SelectItem(i);
        }
    }

    // Fills the window behind the open tree: a press there closes it, and is not a window drag.
    public class PoseTreeOutside : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public Action onPress;
        public void OnPointerDown(PointerEventData e) { if (onPress != null) onPress(); }
        public void OnDrag(PointerEventData e) { }
    }
}
