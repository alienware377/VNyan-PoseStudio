using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // The blendshape trigger box sits right under "Idle animation". Its rows (source, curve,
    // strength) show only while the box is ticked, and a small arrow at the box folds them away
    // without unticking it. The fold is window state only: it is never saved or put in an item.
    public partial class PoseStudioPlugin
    {
        const float TRIG_GAP = 8f;          // extra space between Idle animation and the trigger box
        const float TRIG_ARROW_W = 28f;

        UiSection trigSection;              // the rows block, a headerless section
        float trigBlockH;                   // its height when shown
        UiSection idleSection;              // the Idle Wait row, a headerless section
        float idleBlockH;
        Button trigFoldButton;
        RectTransform trigArrow;
        readonly Dictionary<PoseItem, bool> trigFolded = new Dictionary<PoseItem, bool>();

        // Runs before BuildSections. Moves the trigger box up under the Idle animation box (with
        // the Idle Wait row between them), puts its rows under it, and drops the old heading.
        // Bare markers around the Idle Wait row and around the trigger rows make each a section
        // of its own, so a hidden block pulls everything below it up.
        void SetupTriggerUI()
        {
            RectTransform tog = triggerToggle != null ? triggerToggle.transform as RectTransform : null;
            RectTransform idle = idleToggle != null ? idleToggle.transform as RectTransform : null;
            Text oldHdr = FindControl<Text>("Hdr_Trigger");
            Text nextHdr = FindControl<Text>("Hdr_Bone");
            RectTransform waitL = FindControl<RectTransform>("Lbl_idlewait");
            RectTransform waitS = FindControl<RectTransform>("Slider_idlewait");
            RectTransform waitI = FindControl<RectTransform>("Input_idlewait");
            if (tog == null || idle == null || oldHdr == null || nextHdr == null) return;
            if (waitL == null || waitS == null || waitI == null) return;
            RectTransform content = idle.parent as RectTransform;
            RectTransform oh = oldHdr.rectTransform, nh = nextHdr.rectTransform;
            if (content == null || tog.parent != content || oh.parent != content || nh.parent != content) return;
            if (waitL.parent != content || waitS.parent != content || waitI.parent != content) return;
            if (!TopLeft(idle) || !TopLeft(tog) || !TopLeft(oh) || !TopLeft(nh)) return;

            // distances below the top of the content, growing downwards
            float dIdle = -idle.anchoredPosition.y, dTog = -tog.anchoredPosition.y;
            float dHdr = -oh.anchoredPosition.y, dNext = -nh.anchoredPosition.y;
            if (!(dIdle < dHdr && dHdr < dTog && dTog < dNext)) return;

            float step = 26f;               // the spacing between the check boxes above
            RectTransform above = animToggle != null ? animToggle.transform as RectTransform : null;
            if (above != null && above.parent == content)
            {
                float s = dIdle + above.anchoredPosition.y;
                if (s > 10f && s < 60f) step = s;
            }

            List<RectTransform> block = new List<RectTransform>();
            List<RectTransform> wait = new List<RectTransform>();
            List<RectTransform> rest = new List<RectTransform>();
            List<RectTransform> below = new List<RectTransform>();
            float rowsTop = float.MaxValue, waitTop = float.MaxValue, restTop = float.MaxValue;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r == null || r == tog || r == oh) continue;
                float d = -r.anchoredPosition.y;
                if (d > dTog + 1f && d < dNext - 0.5f) { block.Add(r); rowsTop = Mathf.Min(rowsTop, d); }
                else if (d > dIdle + 1f && d < dHdr - 0.5f)
                {
                    if (r == waitL || r == waitS || r == waitI) { wait.Add(r); waitTop = Mathf.Min(waitTop, d); }
                    else { rest.Add(r); restTop = Mathf.Min(restTop, d); }
                }
                else if (d >= dNext - 0.5f) below.Add(r);
            }
            if (block.Count == 0 || wait.Count == 0 || rest.Count == 0) return;

            float waitStep = restTop - waitTop;                   // one slider row
            float toWait = waitTop - dIdle;                       // box to the row under it
            float hidTog = step + TRIG_GAP;                       // trigger box with Idle Wait hidden
            float shownTog = toWait + waitStep + TRIG_GAP;        // and with it shown
            float togD = dIdle + shownTog;
            float rowsD = togD + (rowsTop - dTog);
            float blockH = dNext - rowsTop;
            float waveD = togD + toWait + TRIG_GAP + blockH;      // the next row, gap kept when the rows are hidden
            float restDown = waveD - restTop;
            float belowDown = restDown - (dNext - dHdr);

            tog.anchoredPosition = new Vector2(tog.anchoredPosition.x, -togD);
            Shift(block, rowsD - rowsTop);
            Shift(rest, restDown);
            Shift(below, belowDown);
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + belowDown);
            oh.SetParent(null, false);
            Destroy(oh.gameObject);

            float x0 = tog.anchoredPosition.x, cw = tog.sizeDelta.x;
            idleBlockH = shownTog - hidTog;
            PlaceAt(new GameObject("Hdr_IdleRows", typeof(RectTransform)), content, x0, waitTop - 0.5f, cw, 0f);
            PlaceAt(new GameObject("Hdr_IdleEnd", typeof(RectTransform)), content, x0, waitTop + idleBlockH - 0.5f, cw, 0f);
            PlaceAt(new GameObject("Hdr_TrigRows", typeof(RectTransform)), content, x0, rowsD - 0.5f, cw, 0f);
            PlaceAt(new GameObject("Hdr_TrigEnd", typeof(RectTransform)), content, x0, rowsD + blockH - 0.5f, cw, 0f);
            trigBlockH = blockH;
            MakeTrigFold(tog);
        }

        static void Shift(List<RectTransform> rows, float down)
        {
            for (int i = 0; i < rows.Count; i++)
                rows[i].anchoredPosition = new Vector2(rows[i].anchoredPosition.x, rows[i].anchoredPosition.y - down);
        }

        // The fold arrow: a small button at the right end of the box's row, with the dropdown's
        // own arrow on it (pointing down while the rows are shown, right while they are folded).
        void MakeTrigFold(RectTransform tog)
        {
            Button save = FindControl<Button>("Button_Save");
            GameObject go;
            if (save != null)
            {
                go = (GameObject)Instantiate(save.gameObject, tog, false);
                Text lt = go.GetComponentInChildren<Text>(true);
                if (lt != null) lt.gameObject.SetActive(false);
            }
            else
            {
                go = new GameObject("x", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                go.transform.SetParent(tog, false);
                Image bg = go.GetComponent<Image>();
                bg.color = new Color(0.85f, 0.85f, 0.88f, 1f);
                go.GetComponent<Button>().targetGraphic = bg;
            }
            go.name = "Btn_TrigFold";
            RectTransform fr = go.GetComponent<RectTransform>();
            fr.anchorMin = new Vector2(1f, 0.5f);
            fr.anchorMax = new Vector2(1f, 0.5f);
            fr.pivot = new Vector2(1f, 0.5f);
            fr.sizeDelta = new Vector2(TRIG_ARROW_W, tog.sizeDelta.y);
            fr.anchoredPosition = Vector2.zero;

            // keep the label clear of the arrow
            Transform lbl = tog.Find("Label");
            RectTransform lr = lbl != null ? lbl as RectTransform : null;
            if (lr != null) lr.offsetMax = new Vector2(lr.offsetMax.x - TRIG_ARROW_W - 4f, lr.offsetMax.y);

            Sprite arrow = null;
            Dropdown dd = FindControl<Dropdown>("Dropdown_Wave");
            if (dd != null)
            {
                Transform at = dd.transform.Find("Arrow");
                Image ai = at != null ? at.GetComponent<Image>() : null;
                if (ai != null) arrow = ai.sprite;
            }
            GameObject ag = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer));
            trigArrow = ag.GetComponent<RectTransform>();
            trigArrow.SetParent(fr, false);
            trigArrow.anchorMin = new Vector2(0.5f, 0.5f);
            trigArrow.anchorMax = new Vector2(0.5f, 0.5f);
            trigArrow.pivot = new Vector2(0.5f, 0.5f);
            trigArrow.sizeDelta = new Vector2(20f, 20f);
            trigArrow.anchoredPosition = Vector2.zero;
            if (arrow != null)
            {
                Image im = ag.AddComponent<Image>();
                im.sprite = arrow;
                im.preserveAspect = true;
                im.raycastTarget = false;
            }
            else
            {
                Text t = ag.AddComponent<Text>();
                t.font = uiFont;
                t.text = "v";
                t.fontSize = 14;
                t.fontStyle = FontStyle.Bold;
                t.alignment = TextAnchor.MiddleCenter;
                t.color = new Color(0.2f, 0.2f, 0.24f, 1f);
                t.raycastTarget = false;
            }

            trigFoldButton = go.GetComponent<Button>();
            trigFoldButton.onClick = new Button.ButtonClickedEvent();
            trigFoldButton.onClick.AddListener(OnTrigFoldClicked);
            go.SetActive(false);
        }

        // Called once BuildSections has made the sections.
        void TrigAfterBuild()
        {
            trigSection = null;
            idleSection = null;
            if (trigBlockH <= 0f || idleBlockH <= 0f) return;
            for (int i = 0; i < sections.Count; i++)
            {
                if (sections[i].label == "TrigRows") trigSection = sections[i];
                if (sections[i].label == "IdleRows") idleSection = sections[i];
            }
            if (trigSection == null || idleSection == null) { trigSection = null; idleSection = null; return; }
            trigSection.height = trigBlockH;
            idleSection.height = idleBlockH;
            TrigRefresh();
        }

        // Shows or hides the Idle Wait row, the trigger rows and the arrow to match the selected
        // item. Never touches item data or the idle delay.
        void TrigRefresh()
        {
            if (trigSection == null) return;
            PoseItem it = selectedItem;
            bool on = it != null && it.useTrigger;
            if (it != null && !on) trigFolded.Remove(it);        // a box ticked again starts unfolded
            PruneTrigFolds();
            bool folded = on && trigFolded.ContainsKey(it);
            if (trigFoldButton != null)
            {
                if (trigFoldButton.gameObject.activeSelf != on) trigFoldButton.gameObject.SetActive(on);
                trigArrow.localEulerAngles = new Vector3(0f, 0f, folded ? 90f : 0f);
            }
            trigSection.open = on && !folded;
            idleSection.open = it != null && it.idleAnim;
            RelayoutSections();
        }

        void PruneTrigFolds()
        {
            if (trigFolded.Count == 0) return;
            List<PoseItem> gone = new List<PoseItem>();
            foreach (KeyValuePair<PoseItem, bool> kv in trigFolded)
                if (config == null || config.items == null || !config.items.Contains(kv.Key)) gone.Add(kv.Key);
            for (int i = 0; i < gone.Count; i++) trigFolded.Remove(gone[i]);
        }

        void OnTrigFoldClicked()
        {
            if (selectedItem == null || !selectedItem.useTrigger) return;
            if (trigFolded.ContainsKey(selectedItem)) trigFolded.Remove(selectedItem);
            else trigFolded[selectedItem] = true;
            TrigRefresh();
        }

        // Runs before BuildSections. "Fit to this model" is made from a row label, so it came out
        // left aligned and tight under the last row: give it the other headings' look and spacing.
        void FixFitHeading()
        {
            Text fit = FindControl<Text>("Hdr_Fit");
            Text like = FindControl<Text>("Hdr_Bone");
            if (fit == null || like == null || fit.transform.parent != like.transform.parent) return;
            RectTransform fr = fit.rectTransform, lr = like.rectTransform;
            RectTransform content = fr.parent as RectTransform;
            if (content == null || !TopLeft(fr) || !TopLeft(lr)) return;

            float hd = -fr.anchoredPosition.y;
            float above = 0f;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r == null || r == fr) continue;
                float d = -r.anchoredPosition.y;
                if (d < hd - 0.5f) above = Mathf.Max(above, d + r.rect.height);
            }
            float delta = (above + 4f) - hd;           // the others sit 4 px under the row above
            if (Mathf.Abs(delta) > 0.01f)
            {
                for (int i = 0; i < content.childCount; i++)
                {
                    RectTransform r = content.GetChild(i) as RectTransform;
                    if (r != null && -r.anchoredPosition.y >= hd - 0.5f)
                        r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - delta);
                }
                content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + delta);
            }

            fr.anchoredPosition = new Vector2(lr.anchoredPosition.x, fr.anchoredPosition.y);
            fr.sizeDelta = lr.sizeDelta;
            fit.font = like.font;
            fit.fontSize = like.fontSize;
            fit.fontStyle = like.fontStyle;
            fit.alignment = like.alignment;
            fit.color = like.color;
            fit.horizontalOverflow = like.horizontalOverflow;
            fit.verticalOverflow = like.verticalOverflow;
            fit.lineSpacing = like.lineSpacing;
        }
    }
}
