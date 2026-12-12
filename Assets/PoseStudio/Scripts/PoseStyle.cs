using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // The window's look: the same dark colours, left-aligned headings, green tick lights and
    // header "On" light as the Soft Body Suite, plus the "?" chips (PoseHelp). All of it is done
    // at runtime over the controls that exist once a window is built, so the asset bundle did
    // not change. StylePre runs before the foldout sections are made (it moves rows), StyleAfter
    // once everything is built, and StyleExtra on any other window or on a panel made later.
    public partial class PoseStudioPlugin
    {
        static readonly Color WIN_BG = new Color(0.13f, 0.11f, 0.16f, 0.97f);
        static readonly Color WIN_LIST = new Color(0.09f, 0.08f, 0.12f, 1f);
        static readonly Color LIGHT_BG = new Color(1f, 1f, 1f, 0.22f);
        static readonly Color LIGHT_ON = new Color(0.55f, 1f, 0.65f, 1f);
        const float LIGHT_SIZE = 16f;
        const float ON_W = 56f, ON_H = 22f, ON_TOP = 10f;
        const float HEAD_GAP = 4f;          // extra space above every section heading

        bool enabledOnLight;                // the global On light sits in the title bar

        // The update badge sits left of the On light.
        float HeaderInset() { return enabledOnLight ? ON_W + 6f : 0f; }

        void StylePre()
        {
            Text fade = FindControl<Text>("Lbl_blend");
            if (fade != null) fade.text = "Fade Time";
            MoveOnToHeader();
            SpaceHeadings();
            WrapHints();
        }

        void StyleAfter()
        {
            if (window == null) return;
            helpHost = this;
            FitHeaderTitle();
            StyleExtra(window);
            if (picker != null)
            {
                HelpWindowChip(picker);
                if (pickerTitle != null)   // the title ends before the chip as well
                    pickerTitle.rectTransform.sizeDelta = new Vector2(pickerTitle.rectTransform.sizeDelta.x - HELP_HEAD, pickerTitle.rectTransform.sizeDelta.y);
            }
            if (swPicker != null)
            {
                HelpWindowChip(swPicker);
                if (swPickTitle != null)
                    swPickTitle.rectTransform.sizeDelta = new Vector2(swPickTitle.rectTransform.sizeDelta.x - HELP_HEAD, swPickTitle.rectTransform.sizeDelta.y);
            }
            LogHelpMissing();
        }

        // Texts in the table that no control used. Some are looked up by mode (the browser, the pickers) or belong to rows
        // that only exist while a list is open, so those are left out.
        // Keys of rows that only exist while a list or window is open (or are made on first use), and words that
        // are looked up by mode rather than by a control's name.
        static bool HelpMadeLater(string k)
        {
            string[] pre = { "Browser_", "Sw_Picker_", "Miss_", "Export_", "Act_", "Mmd_", "PoseStudioTimeline", "OpenMaterialStudio", "Tree_MenuToggle",
                "Button_UpdateAvailable", "Button_RestoreUnsaved", "Prop_Info" };
            for (int i = 0; i < pre.Length; i++) if (k.StartsWith(pre[i])) return true;
            return false;
        }

        void LogHelpUnused()
        {
            List<string> unused = new List<string>();
            for (int i = 0; i < PoseHelpTexts.TABLE.Length; i++)
            {
                string k = PoseHelpTexts.TABLE[i][0];
                if (HelpMadeLater(k)) continue;
                if (k.EndsWith("*")) { string pre = k.Substring(0, k.Length - 1); bool any = false; foreach (string n in helpChipped) if (n.StartsWith(pre)) { any = true; break; } if (any) continue; }
                else if (helpChipped.Contains(k)) continue;
                unused.Add(k);
            }
            Debug.Log("[PoseStudio] tip keys with no control: " + (unused.Count == 0 ? "(none)" : string.Join(", ", unused.ToArray())));
        }

        // The startup line the window rules ask for: every control has its "?" text.
        void LogHelpMissing()
        {
            string list = helpMissing.Count == 0 ? "(none)" : string.Join(", ", helpMissing.ToArray());
            if (helpMissing.Count == 0) Debug.Log("[PoseStudio] no explanation: " + list);
            else Debug.LogWarning("[PoseStudio] no explanation: " + list);
        }

        // Colours, lights and chips for a window or panel (any root).
        internal void StyleExtra(GameObject root)
        {
            if (root == null) return;
            if (helpHost == null) helpHost = this;
            StyleColors(root);
            StyleLights(root.transform);
            HelpScan(root.transform);
            if (root != window && root.GetComponent<PoseWindowDrag>() != null) HelpWindowChip(root);
        }

        // ---------- colours ----------

        void StyleColors(GameObject root)
        {
            Image[] imgs = root.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < imgs.Length; i++)
            {
                Image im = imgs[i];
                string n = im.name;
                if ((im.gameObject == root && root.GetComponent<PoseWindowDrag>() != null) || n == "Grp_Picker" || n == "Sw_Picker") im.color = WIN_BG;
                else if (n == "ScrollView" || n == "BoneScrollView") im.color = WIN_LIST;
                else if (n == "Tree_Panel") im.color = new Color(0.10f, 0.09f, 0.13f, 1f);
            }
        }

        // ---------- lights ----------

        // Every tick box becomes the Suite's green light: a small grey square with a green square
        // inside it while on. The label stays part of the toggle, so pressing the label or the
        // light still switches it.
        void StyleLights(Transform root)
        {
            Toggle[] ts = root.GetComponentsInChildren<Toggle>(true);
            for (int i = 0; i < ts.Length; i++)
            {
                Toggle t = ts[i];
                bool inList = false;
                for (Transform p = t.transform.parent; p != null && p != root; p = p.parent)
                    if (p.name == "Template" || p.name == "Dropdown List") { inList = true; break; }
                if (!inList) StyleLight(t);
            }
        }

        void StyleLight(Toggle t)
        {
            Image bg = t.targetGraphic as Image;
            Image chk = t.graphic as Image;
            if (bg == null || chk == null || bg.GetComponent<PoseLight>() != null) return;
            bg.gameObject.AddComponent<PoseLight>();
            bg.sprite = null;
            bg.type = Image.Type.Simple;
            bg.color = LIGHT_BG;
            RectTransform b = bg.rectTransform;
            // top left, as the tick box was made: the label's first line sits level with its middle
            b.anchorMin = new Vector2(0f, 1f); b.anchorMax = new Vector2(0f, 1f);
            b.pivot = new Vector2(0.5f, 0.5f);
            b.sizeDelta = new Vector2(LIGHT_SIZE, LIGHT_SIZE);
            b.anchoredPosition = new Vector2(10f, -10f);
            chk.sprite = null;
            chk.type = Image.Type.Simple;
            chk.color = LIGHT_ON;
            RectTransform c = chk.rectTransform;
            c.anchorMin = new Vector2(0.18f, 0.18f); c.anchorMax = new Vector2(0.82f, 0.82f);
            c.offsetMin = Vector2.zero; c.offsetMax = Vector2.zero;
        }

        // ---------- the global On light in the title bar ----------

        // "Pose Studio enabled (global)" leaves its row (the rows under it close up) and sits at the
        // top right, left of the X, as "On".
        void MoveOnToHeader()
        {
            if (enabledToggle == null || window == null) return;
            RectTransform on = enabledToggle.transform as RectTransform;
            RectTransform wrt = window.GetComponent<RectTransform>();
            RectTransform content = on != null ? on.parent as RectTransform : null;
            if (on == null || wrt == null || content == null || content == wrt || !TopLeft(on)) return;

            float step = 26f;
            if (activeToggle != null && activeToggle.transform.parent == content)
            {
                float s = on.anchoredPosition.y - ((RectTransform)activeToggle.transform).anchoredPosition.y;
                if (s > 10f && s < 60f) step = s;
            }
            float d0 = -on.anchoredPosition.y;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && r != on && -r.anchoredPosition.y > d0 + 0.5f)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y + step);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y - step);

            on.SetParent(wrt, false);
            on.anchorMin = new Vector2(1f, 1f); on.anchorMax = new Vector2(1f, 1f); on.pivot = new Vector2(1f, 1f);
            on.sizeDelta = new Vector2(ON_W, ON_H);
            on.anchoredPosition = new Vector2(-(PluginChrome.XInset + PluginChrome.XSize + 6f), -ON_TOP);
            Transform lbl = on.Find("Label");
            Text lt = lbl != null ? lbl.GetComponent<Text>() : null;
            if (lt != null) lt.text = "On";
            enabledOnLight = true;
        }

        // The centred title keeps clear of the On light and the X (it is centred in what is left).
        void FitHeaderTitle()
        {
            if (windowTitle == null || window == null || !enabledOnLight) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            float right = wrt.rect.width - (ON_W + 6f + PluginChrome.XInset + PluginChrome.XSize + 6f + 6f);
            FitTitle(windowTitle, windowTitleLeft, right, windowTitle.alignment, windowTitleSize);
        }

        // Hint lines under a section wrap inside the window instead of running off its edge.
        void WrapHints()
        {
            Text[] ts = window.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < ts.Length; i++)
            {
                if (!ts[i].name.StartsWith("Hint_")) continue;
                ts[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                ts[i].verticalOverflow = VerticalWrapMode.Overflow;
            }
        }

        // ---------- headings ----------

        // Every section heading gets a little more room above it and is left aligned at one x, the
        // way the Suite's are. Rows under a heading move down with it.
        void SpaceHeadings()
        {
            Text first = FindControl<Text>("Hdr_Keyframes");
            if (first == null) first = FindControl<Text>("Hdr_Bone");
            RectTransform content = first != null ? first.transform.parent as RectTransform : null;
            if (content == null) return;

            List<RectTransform> heads = new List<RectTransform>();
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && r.name.StartsWith("Hdr_") && r.GetComponent<Text>() != null) heads.Add(r);
            }
            if (heads.Count == 0) return;
            heads.Sort(delegate(RectTransform a, RectTransform b) { return b.anchoredPosition.y.CompareTo(a.anchoredPosition.y); });

            float x0 = heads[0].anchoredPosition.x;
            Vector2 size = heads[0].sizeDelta;
            for (int h = 0; h < heads.Count; h++)
            {
                float d = -heads[h].anchoredPosition.y;
                for (int i = 0; i < content.childCount; i++)
                {
                    RectTransform r = content.GetChild(i) as RectTransform;
                    if (r != null && -r.anchoredPosition.y >= d - 0.5f)
                        r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - HEAD_GAP);
                }
                content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + HEAD_GAP);
            }
            for (int h = 0; h < heads.Count; h++)
            {
                Text t = heads[h].GetComponent<Text>();
                t.alignment = TextAnchor.MiddleLeft;
                heads[h].anchoredPosition = new Vector2(x0, heads[h].anchoredPosition.y);
                heads[h].sizeDelta = size;
            }
        }
    }

    // Marks the square of a green light (the tick box's background).
    public class PoseLight : MonoBehaviour { }
}
