using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PoseStudio
{
    // The "?" chips: a small blue square on every option, and a speech bubble with the
    // explanation when it is pressed. The words live in PoseHelpTexts. Chips are found by
    // control name after a window is built (HelpScan), so a control added later only needs a
    // line in that table. A chip is a child of its control, so it moves, hides and shows with it.
    public partial class PoseStudioPlugin
    {
        enum HelpSpot { TopRight, SliderLeft, Heading, BesideFold, TreeCorner, TitleBar }

        const string HELP_CHIP = "HelpChip";
        const float CHIP = 13f;
        const float HELP_HEAD = 18f;        // title bar room for a window chip left of the X
        const float BUBBLE_W = 280f;
        const float BUBBLE_IDLE = 5f;       // seconds after the cursor leaves the bubble
        static readonly Color CHIP_COL = new Color(0.22f, 0.30f, 0.55f, 0.95f);
        static readonly Color BUBBLE_COL = new Color(0.16f, 0.15f, 0.24f, 1f);

        // controls that never get a chip, and why: the old Close buttons are hidden, the folder
        // arrow and the group steppers are explained by the chip of the control they belong to,
        // and Tree_Opener is the see-through button over the item box.
        static readonly HashSet<string> HELP_NO = new HashSet<string>
        {
            "Button_CloseX", "Button_Close", "Button_BoneClose", "Button_TLClose",
            "Tree_Opener", "Btn_TrigFold", "Fav_Star"
        };

        // buttons a little too narrow for their words and a chip: made this much wider (to the right)
        static readonly Dictionary<string, float> HELP_WIDEN = new Dictionary<string, float> { { "Button_TLPasteNew", 12f } };

        static PoseStudioPlugin helpHost;
        readonly List<string> helpMissing = new List<string>();
        readonly HashSet<string> helpChipped = new HashSet<string>();
        GameObject helpPopup;
        PoseHelpChip helpOwner;
        float helpIdleT;

        // ---------- chips ----------

        // Adds a chip to every control under root that has an explanation and does not have one.
        void HelpScan(Transform t)
        {
            if (t == null) return;
            string n = t.name;
            if (n == HELP_CHIP || n == "Template" || n == "Dropdown List" || n == "TLContent") return;
            if (t == browserContent || t == pickerContent || t == treeContent || t == swContent) return;   // lists made at runtime
            HelpSpot spot;
            if (HelpWants(t, out spot)) HelpAttach(t, spot);
            for (int i = 0; i < t.childCount; i++) HelpScan(t.GetChild(i));
        }

        bool HelpWants(Transform t, out HelpSpot spot)
        {
            spot = HelpSpot.TopRight;
            string n = t.name;
            if (HELP_NO.Contains(n) || t.Find(HELP_CHIP) != null) return false;
            Selectable sel = t.GetComponent<Selectable>();
            if (sel is Scrollbar) return false;
            bool head = n.StartsWith("Hdr_") && t.GetComponent<Text>() != null;
            if (sel == null && !head && n != "Tree_Panel") return false;
            // the number box beside a slider belongs to the slider's chip
            if (sel is InputField && n.StartsWith("Input_") && t.parent != null
                && t.parent.Find("Slider_" + n.Substring(6)) != null) return false;
            if (PoseHelpTexts.Lookup(n) == null)
            {
                if (!helpMissing.Contains(n)) helpMissing.Add(n);
                return false;
            }
            if (n.StartsWith("Slider_")) spot = HelpSpot.SliderLeft;
            else if (head) spot = HelpSpot.Heading;
            else if (n == "Tree_Panel") spot = HelpSpot.TreeCorner;
            else if (sel is Toggle && t.Find("Btn_TrigFold") != null) spot = HelpSpot.BesideFold;
            return true;
        }

        RectTransform HelpAttach(Transform ctl, HelpSpot spot)
        {
            if (ctl == null) return null;
            Transform old = ctl.Find(HELP_CHIP);
            string cn = ctl.name.EndsWith("(Clone)") ? ctl.name.Substring(0, ctl.name.Length - 7) : ctl.name;
            helpChipped.Add(cn);
            if (old != null) return old as RectTransform;
            GameObject go = new GameObject(HELP_CHIP, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(PoseHelpChip));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(ctl, false);
            go.GetComponent<Image>().color = CHIP_COL;
            GameObject tg = new GameObject("T", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform trt = tg.GetComponent<RectTransform>();
            trt.SetParent(rt, false);
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            Text t = tg.GetComponent<Text>();
            t.text = "?";
            t.font = uiFont != null ? uiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = 10;
            t.fontStyle = FontStyle.Bold;
            t.color = Color.white;
            t.alignment = TextAnchor.MiddleCenter;
            t.raycastTarget = false;
            HelpPlace(rt, spot);
            HelpClearArrow(rt, ctl);
            rt.SetAsLastSibling();
            HelpMakeRoom(ctl);
            return rt;
        }

        // A dropdown keeps its arrow free: the chip sits just left of the arrow, and the shown text ends before the chip.
        // Where the chip sits is worked out from the arrow itself, so it holds for every dropdown whatever its width.
        static void HelpClearArrow(RectTransform chip, Transform ctl)
        {
            try
            {
                RectTransform crt = ctl as RectTransform;
                Dropdown dd = ctl.GetComponent<Dropdown>();
                if (crt == null || dd == null) return;
                RectTransform arrow = ctl.Find("Arrow") as RectTransform;
                if (arrow == null) return;
                Vector3[] c = new Vector3[4];
                arrow.GetWorldCorners(c);
                float left = crt.InverseTransformPoint(c[0]).x - crt.rect.xMax;   // arrow's left edge, from the control's right edge
                if (left > -6f || left < -80f) return;                              // not a sensible arrow: leave the chip where it is
                float x = left - 3f;
                chip.anchoredPosition = new Vector2(x, chip.anchoredPosition.y);
                if (dd.captionText != null)
                {
                    RectTransform r = dd.captionText.rectTransform;
                    float need = -x + CHIP + 3f;
                    if (-r.offsetMax.x < need) r.offsetMax = new Vector2(-need, r.offsetMax.y);
                }
            }
            catch (System.Exception e)
            {
                if (!helpArrowWarned) { helpArrowWarned = true; Debug.LogWarning("[PoseStudio] help chip beside a dropdown arrow: " + e.Message); }
            }
        }

        static bool helpArrowWarned, helpTopWarned;

        // Room for the chip beside the control's own words: a typed text ends before it, and a
        // button that is too narrow for both gets a little wider.
        static void HelpMakeRoom(Transform ctl)
        {
            float widen;
            RectTransform crt = ctl as RectTransform;
            if (ctl.name == "Tree_Panel")      // the list starts under a strip that holds the chip
            {
                RectTransform sc = ctl.Find("Tree_Scroll") as RectTransform;
                if (sc != null) sc.offsetMax = new Vector2(sc.offsetMax.x, sc.offsetMax.y - TREE_HEAD);
            }
            if (crt != null && HELP_WIDEN.TryGetValue(ctl.name, out widen)) crt.sizeDelta = new Vector2(crt.sizeDelta.x + widen, crt.sizeDelta.y);

            InputField f = ctl.GetComponent<InputField>();
            if (f == null) return;
            Text[] ts = { f.textComponent, f.placeholder as Text };
            for (int i = 0; i < ts.Length; i++)
            {
                if (ts[i] == null) continue;
                RectTransform r = ts[i].rectTransform;
                float pad = CHIP + 8f;
                if (-r.offsetMax.x < pad) r.offsetMax = new Vector2(-pad, r.offsetMax.y);
            }
        }

        static void HelpPlace(RectTransform rt, HelpSpot spot)
        {
            rt.sizeDelta = new Vector2(CHIP, CHIP);
            rt.pivot = new Vector2(1f, 1f);
            Vector2 a = new Vector2(1f, 1f);
            Vector2 p = Vector2.zero;
            if (spot == HelpSpot.SliderLeft) { a = new Vector2(0f, 1f); p = new Vector2(-5f, -1f); }   // the corner is under the handle
            else if (spot == HelpSpot.Heading) p = new Vector2(0f, -3f);
            else if (spot == HelpSpot.BesideFold) p = new Vector2(-(TRIG_ARROW_W + 4f), 0f);
            else if (spot == HelpSpot.TreeCorner) p = new Vector2(-4f, -3f);   // in the strip above the rows
            else if (spot == HelpSpot.TitleBar) p = new Vector2(-(PluginChrome.XInset + PluginChrome.XSize + 5f), -13f);
            rt.anchorMin = a; rt.anchorMax = a;
            rt.anchoredPosition = p;
        }

        // A chip for a whole window, in its title bar just left of the X.
        void HelpWindowChip(GameObject root)
        {
            if (root == null) return;
            HelpAttach(root.transform, HelpSpot.TitleBar);
        }

        // Called with the update badge once it is shown.
        void HelpOnBadge(RectTransform badge)
        {
            if (badge == null) return;
            if (PoseHelpTexts.Lookup(badge.name) != null) HelpAttach(badge, HelpSpot.TopRight);
        }

        // Rows the browser makes while it is open: a chip on the ones that have a text.
        void HelpBrowserRows()
        {
            if (browserContent == null) return;
            for (int i = 0; i < browserContent.childCount; i++)
            {
                Transform row = browserContent.GetChild(i);
                if (row.Find(HELP_CHIP) != null || PoseHelpTexts.Lookup(row.name) == null) continue;
                RectTransform rt = HelpAttach(row, HelpSpot.TopRight);
                if (rt == null) continue;
                rt.anchorMin = new Vector2(1f, 0.5f); rt.anchorMax = new Vector2(1f, 0.5f);
                rt.pivot = new Vector2(1f, 0.5f);
                rt.anchoredPosition = new Vector2(-2f, 0f);
            }
        }

        string HelpTextFor(Transform ctl)
        {
            string n = ctl.name;
            if (n.StartsWith("PoseStudioBrowser") && swapFor != null && (browserMode == "bone" || browserMode == "blend")) return PoseHelpTexts.Lookup("Browser_swap");
            if (n.StartsWith("PoseStudioBrowser")) return PoseHelpTexts.Lookup("Browser_" + browserMode);
            if (n == "Sw_Picker" && swRuleItem != null) return PoseHelpTexts.Lookup("Sw_Picker_rule");
            if (n == "Sw_Picker") return PoseHelpTexts.Lookup(swSuggestMode ? "Sw_Picker_suggest" : "Sw_Picker");
            return PoseHelpTexts.Lookup(n);
        }

        // ---------- the bubble ----------

        internal static void HelpChipClicked(PoseHelpChip chip)
        {
            if (helpHost != null && chip != null) helpHost.HelpShow(chip);
        }

        // The windows sit side by side in one canvas, so the bubble goes into that canvas, last:
        // above every window, and not clipped by the list the control sits in.
        static Transform HelpHolder(Transform from)
        {
            Transform t = from;
            while (t != null && t.GetComponent<PoseWindowDrag>() == null) t = t.parent;
            if (t != null && t.parent != null) return t.parent;
            Canvas cv = from.GetComponentInParent<Canvas>();
            return cv != null ? cv.transform : null;
        }

        void HelpShow(PoseHelpChip chip)
        {
            if (helpPopup != null)
            {
                bool same = helpOwner == chip && helpPopup.activeInHierarchy;   // one hidden by another plugin counts as closed
                HelpClose();
                if (same) return;                 // pressing the same chip again closes it
            }
            Transform ctl = chip.transform.parent;
            string txt = ctl != null ? HelpTextFor(ctl) : null;
            Transform holder = HelpHolder(chip.transform);
            if (string.IsNullOrEmpty(txt) || holder == null) return;
            Canvas cv = holder.GetComponentInParent<Canvas>();
            RectTransform cvr = cv != null ? cv.rootCanvas.transform as RectTransform : holder as RectTransform;
            if (cvr == null) return;

            float w = Mathf.Min(BUBBLE_W, Mathf.Max(120f, cvr.rect.width - 8f));
            GameObject go = new GameObject("Help_Bubble", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(PoseHelpBubble));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(holder, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f); rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, 100f);
            go.GetComponent<Image>().color = BUBBLE_COL;

            GameObject tg = new GameObject("Txt", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform trt = tg.GetComponent<RectTransform>();
            trt.SetParent(rt, false);
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 6f); trt.offsetMax = new Vector2(-24f, -6f);   // room for the x
            Text t = tg.GetComponent<Text>();
            t.font = uiFont != null ? uiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = 11;
            t.color = Color.white;
            t.alignment = TextAnchor.UpperLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.text = txt;
            float h = Mathf.Max(30f, t.preferredHeight + 14f);
            rt.sizeDelta = new Vector2(w, h);

            GameObject cb = new GameObject("X", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            RectTransform crt = cb.GetComponent<RectTransform>();
            crt.SetParent(rt, false);
            crt.anchorMin = new Vector2(1f, 1f); crt.anchorMax = new Vector2(1f, 1f); crt.pivot = new Vector2(1f, 1f);
            crt.sizeDelta = new Vector2(16f, 16f);
            crt.anchoredPosition = new Vector2(-3f, -3f);
            cb.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.10f);
            GameObject xg = new GameObject("T", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform xrt = xg.GetComponent<RectTransform>();
            xrt.SetParent(crt, false);
            xrt.anchorMin = Vector2.zero; xrt.anchorMax = Vector2.one; xrt.offsetMin = Vector2.zero; xrt.offsetMax = Vector2.zero;
            Text xt = xg.GetComponent<Text>();
            xt.text = "\u00d7";
            xt.font = t.font;
            xt.fontSize = 12;
            xt.color = Color.white;
            xt.alignment = TextAnchor.MiddleCenter;
            xt.raycastTarget = false;
            cb.GetComponent<Button>().onClick.AddListener(HelpClose);

            rt.SetAsLastSibling();
            helpPopup = go;
            helpOwner = chip;
            helpIdleT = 0f;
            bool big = ctl.GetComponent<PoseWindowDrag>() != null || ctl.name == "Grp_Picker" || ctl.name == "Sw_Picker" || ctl.name == "Tree_Panel";
            HelpPlaceBubble(rt, ctl as RectTransform, (RectTransform)chip.transform, cvr, big);
            // one "?" bubble at a time across the plugins: every other open one in the window layer closes
            try { PluginChrome.CloseOtherBubbles(rt); }
            catch (System.Exception e)
            {
                if (!helpTopWarned) { helpTopWarned = true; Debug.LogWarning("[PoseStudio] closing other help bubbles: " + e.Message); }
            }
        }

        // Above the control when there is room, else below it; then pulled inside the screen.
        // It never covers the control itself unless neither side has room. For a whole window or
        // list (chipOnly) it keeps next to the chip instead, and prefers the space below it.
        // The shared rule: beside the window (right, else left) level with the control when that side is free of other
        // plugin windows, else below the row, else above it. Returns false when it cannot decide (the old rule runs).
        static bool HelpSpotBeside(RectTransform b, RectTransform ctl, RectTransform chip)
        {
            try
            {
                if (ctl == null) return false;
                RectTransform root = null;
                for (Transform t = ctl; t != null && root == null; t = t.parent)
                    if (t.GetComponent<PoseWindowDrag>() != null || t.GetComponent<PluginChrome.SidePanelFollower>() != null) root = t as RectTransform;
                if (root == null || root == ctl) return false;
                Rect rr = root.rect;
                Vector3[] cc = new Vector3[4];
                ctl.GetWorldCorners(cc);
                Vector3 a = root.InverseTransformPoint(cc[0]), z = root.InverseTransformPoint(cc[2]);
                Vector3 cp = root.InverseTransformPoint(chip.position);
                float ctlTop = rr.yMax - z.y, ctlBottom = rr.yMax - a.y, chipX = cp.x - rr.xMin;
                if (ctl.GetComponent<Slider>() != null) { ctlTop -= 7f; ctlBottom += 7f; }
                Vector2 spot = PluginChrome.BubbleSpot(root, ctlTop, ctlBottom, chipX, b.rect.width, b.rect.height);
                b.pivot = new Vector2(0f, 1f);
                Vector3 p = root.TransformPoint(new Vector3(rr.xMin + spot.x, rr.yMax + spot.y, 0f));
                p.z = chip.position.z;
                b.position = p;
                return true;
            }
            catch (System.Exception) { return false; }
        }

        // A window's own title chip: the bubble opens beside its window (right, else left, else under or over it), where
        // it covers neither that window nor another Pose Studio window. The shared rule goes first; when it has no free
        // spot it falls back to placing the bubble inside the window, so its answer is only taken when it is clear of
        // every window. Then a search of our own around the window; with no free spot at all, the one that covers the
        // owner window least. False leaves the old placement to run.
        static bool HelpSpotWindow(RectTransform b, RectTransform window, RectTransform chip)
        {
            try
            {
                List<Rect> windows = HelpWindowRects(b, window);
                Rect owner = WorldRect(window);
                float s = Mathf.Max(0.0001f, b.lossyScale.x);
                float bw = b.rect.width * s, bh = b.rect.height * s;
                float z = chip.position.z;
                b.pivot = new Vector2(0f, 1f);

                Vector3 tl;
                if (PluginChrome.BubblePlace(chip, window, window, b.rect.width, b.rect.height, out tl))
                {
                    Rect r = Rect.MinMaxRect(tl.x, tl.y - bh, tl.x + bw, tl.y);
                    if (HelpClear(r, windows)) { tl.z = z; b.position = tl; return true; }
                }

                Transform pt = b.parent;
                RectTransform canvasRt = pt != null && pt.GetComponentInParent<Canvas>() != null ? pt.GetComponentInParent<Canvas>().rootCanvas.transform as RectTransform : null;
                Rect cv = canvasRt != null ? WorldRect(canvasRt) : new Rect(-100000f, -100000f, 200000f, 200000f);
                float gap = 6f * s, m = 4f * s;
                List<Vector2> spots = new List<Vector2>();
                // right, left (level with the top, then with the bottom), under, over (level with the left, then the right)
                spots.Add(new Vector2(owner.xMax + gap, owner.yMax));
                spots.Add(new Vector2(owner.xMin - gap - bw, owner.yMax));
                spots.Add(new Vector2(owner.xMax + gap, owner.yMin + bh));
                spots.Add(new Vector2(owner.xMin - gap - bw, owner.yMin + bh));
                spots.Add(new Vector2(owner.xMin, owner.yMin - gap));
                spots.Add(new Vector2(owner.xMax - bw, owner.yMin - gap));
                spots.Add(new Vector2(owner.xMin, owner.yMax + gap + bh));
                spots.Add(new Vector2(owner.xMax - bw, owner.yMax + gap + bh));
                Vector2 best = Vector2.zero; float bestCover = float.MaxValue; bool have = false;
                for (int i = 0; i < spots.Count; i++)
                {
                    Rect r = Rect.MinMaxRect(spots[i].x, spots[i].y - bh, spots[i].x + bw, spots[i].y);
                    bool inside = r.xMin >= cv.xMin + m && r.xMax <= cv.xMax - m && r.yMin >= cv.yMin + m && r.yMax <= cv.yMax - m;
                    if (inside && HelpClear(r, windows)) { best = spots[i]; have = true; bestCover = 0f; break; }
                    if (!inside) continue;
                    float cover = HelpOverlap(r, owner) * 4f;
                    for (int k = 0; k < windows.Count; k++) cover += HelpOverlap(r, windows[k]);
                    if (cover < bestCover) { bestCover = cover; best = spots[i]; have = true; }
                }
                if (!have) return false;
                b.position = new Vector3(best.x, best.y, z);
                return true;
            }
            catch (System.Exception) { return false; }
        }

        // The open Pose Studio windows next to the bubble (world rectangles), the owner window included.
        static List<Rect> HelpWindowRects(RectTransform b, RectTransform owner)
        {
            List<Rect> l = new List<Rect>();
            Transform layer = b.parent;
            if (layer == null) return l;
            for (int i = 0; i < layer.childCount; i++)
            {
                RectTransform c = layer.GetChild(i) as RectTransform;
                if (c == null || c == b || !c.gameObject.activeInHierarchy || c.GetComponent<PoseWindowDrag>() == null) continue;
                l.Add(WorldRect(c));
            }
            Rect o = WorldRect(owner);
            bool has = false;
            for (int i = 0; i < l.Count; i++) if (Mathf.Abs(l[i].xMin - o.xMin) < 0.01f && Mathf.Abs(l[i].yMax - o.yMax) < 0.01f) has = true;
            if (!has) l.Add(o);
            return l;
        }

        static bool HelpClear(Rect r, List<Rect> windows)
        {
            for (int i = 0; i < windows.Count; i++) if (r.Overlaps(windows[i])) return false;
            return true;
        }

        static float HelpOverlap(Rect a, Rect b)
        {
            float w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            float h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return w > 0f && h > 0f ? w * h : 0f;
        }

        static void HelpKeepInside(RectTransform b, RectTransform canvasRt)
        {
            Rect cv = WorldRect(canvasRt);
            float margin = 4f * b.lossyScale.x;
            Rect pr = WorldRect(b);
            float dx = 0f, dy = 0f;
            if (pr.xMin < cv.xMin + margin) dx = cv.xMin + margin - pr.xMin;
            else if (pr.xMax > cv.xMax - margin) dx = cv.xMax - margin - pr.xMax;
            if (pr.yMin < cv.yMin + margin) dy = cv.yMin + margin - pr.yMin;
            else if (pr.yMax > cv.yMax - margin) dy = cv.yMax - margin - pr.yMax;
            b.position = b.position + new Vector3(dx, dy, 0f);
        }

        static void HelpPlaceBubble(RectTransform b, RectTransform ctl, RectTransform chip, RectTransform canvasRt, bool chipOnly)
        {
            if (!chipOnly && HelpSpotBeside(b, ctl, chip)) { HelpKeepInside(b, canvasRt); return; }
            if (chipOnly && ctl != null && ctl.GetComponent<PoseWindowDrag>() != null && HelpSpotWindow(b, ctl, chip)) { HelpKeepInside(b, canvasRt); return; }
            Rect cv = WorldRect(canvasRt);
            Rect cr = WorldRect(ctl != null && !chipOnly ? ctl : chip);
            float s = b.lossyScale.x;
            float margin = 4f * s, gap = 4f * s;
            float cx = WorldRect(chip).center.x;
            float z = chip.position.z;
            bool preferBelow = chipOnly;

            b.pivot = new Vector2(0.5f, preferBelow ? 1f : 0f);
            b.position = new Vector3(cx, preferBelow ? cr.yMin - gap : cr.yMax + gap, z);
            Rect pr = WorldRect(b);
            bool fits = preferBelow ? pr.yMin >= cv.yMin + margin : pr.yMax <= cv.yMax - margin;
            if (!fits)
            {
                b.pivot = new Vector2(0.5f, preferBelow ? 0f : 1f);
                b.position = new Vector3(cx, preferBelow ? cr.yMax + gap : cr.yMin - gap, z);
                pr = WorldRect(b);
            }
            float dx = 0f, dy = 0f;
            if (pr.xMin < cv.xMin + margin) dx = cv.xMin + margin - pr.xMin;
            else if (pr.xMax > cv.xMax - margin) dx = cv.xMax - margin - pr.xMax;
            if (pr.yMin < cv.yMin + margin) dy = cv.yMin + margin - pr.yMin;
            else if (pr.yMax > cv.yMax - margin) dy = cv.yMax - margin - pr.yMax;
            b.position = b.position + new Vector3(dx, dy, 0f);
        }

        void HelpClose()
        {
            if (helpPopup != null) Destroy(helpPopup);
            helpPopup = null;
            helpOwner = null;
        }

        Camera HelpCamera()
        {
            Canvas c = helpPopup != null ? helpPopup.GetComponentInParent<Canvas>() : null;
            return c != null && c.renderMode != RenderMode.ScreenSpaceOverlay ? c.worldCamera : null;
        }

        // True when the screen point is on the open bubble (so the row menu does not count it as
        // a press outside).
        bool HelpBubbleContains(Vector2 screenPos)
        {
            if (helpPopup == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)helpPopup.transform, screenPos, HelpCamera());
        }

        // A press anywhere else shuts the bubble. A press on a chip is left to that chip, which
        // either closes the bubble or moves it. The press still goes on to what is under it.
        void HelpPress(Vector2 screenPos)
        {
            if (helpPopup == null) return;
            if (HelpBubbleContains(screenPos)) return;
            if (EventSystem.current != null)
            {
                PointerEventData ped = new PointerEventData(EventSystem.current);
                ped.position = screenPos;
                List<RaycastResult> hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(ped, hits);
                if (hits.Count > 0 && hits[0].gameObject.GetComponent<PoseHelpChip>() != null) return;
            }
            HelpClose();
        }

        // Once a frame. With no bubble open this is one comparison.
        void HelpTick()
        {
            if (helpPopup == null) { helpOwner = null; return; }   // closed, or hidden by another plugin's bubble
            if (!helpPopup.activeInHierarchy) { HelpClose(); return; }
            if (helpOwner == null || !helpOwner.gameObject.activeInHierarchy) { HelpClose(); return; }
            // a window pressed while the bubble is open comes to the front: the bubble stays above every window
            try
            {
                Transform bt = helpPopup.transform;
                if (bt.parent != null && bt.GetSiblingIndex() != bt.parent.childCount - 1) bt.SetAsLastSibling();
            }
            catch (System.Exception e)
            {
                if (!helpTopWarned) { helpTopWarned = true; Debug.LogWarning("[PoseStudio] help bubble to front: " + e.Message); }
            }
            bool over = HelpBubbleContains(Input.mousePosition);
            helpIdleT = over ? 0f : helpIdleT + Time.unscaledDeltaTime;
            if (helpIdleT > BUBBLE_IDLE) { HelpClose(); return; }
            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2))
                HelpPress(Input.mousePosition);
        }
    }

    // The "?" square. It takes the press itself (so the control under it is not pressed or
    // dragged) and asks the plugin to show or close the bubble.
    public class PoseHelpChip : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        public void OnPointerDown(PointerEventData e) { }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) PoseStudioPlugin.HelpChipClicked(this);
        }
    }

    // The bubble swallows presses so they do not start a window drag behind it.
    public class PoseHelpBubble : MonoBehaviour, IPointerDownHandler
    {
        public void OnPointerDown(PointerEventData e) { }
        void OnDisable() { Destroy(gameObject); }
    }
}
