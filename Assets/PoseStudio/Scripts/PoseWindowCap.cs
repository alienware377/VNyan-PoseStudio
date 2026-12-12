using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PoseStudio
{
    // No window is ever taller than the screen. The main window keeps its title bar, status line,
    // favourites bar and footer buttons where they are and lets the list between them take up the
    // difference, so whatever does not fit scrolls (the list's own scroll bar, and the mouse wheel
    // over any part of the window). The side lists, the browser and the small favourites window
    // follow the same cap.
    public partial class PoseStudioPlugin
    {
        const float CAP_MARGIN = 24f;        // a window never comes closer than this to the top and bottom of the screen
        const float BAR_SLIM = 10f;
        const float GRIP_FREE = 12f;         // free room under the footer buttons for the resize grip

        PoseWinCap winCap;
        // the shared height rule: about three quarters of the screen by default, or what the user dragged the grip to
        readonly PluginChrome.CapOptions capOpts = new PluginChrome.CapOptions();

        // Runs once, after every row and the favourites bar exist, before the first height is set.
        void CapSetupWindow()
        {
            if (window == null) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            RectTransform sv = FindControl<RectTransform>("ScrollView");
            ScrollRect sr = sv != null ? sv.GetComponent<ScrollRect>() : null;
            if (wrt == null || sv == null || sr == null || sv.parent != wrt || !TopLeft(sv)
                || !Mathf.Approximately(wrt.anchorMin.x, wrt.anchorMax.x) || !Mathf.Approximately(wrt.anchorMin.y, wrt.anchorMax.y))
            {
                Debug.LogWarning("[PoseStudio] window height cap: the window is laid out differently than expected, so it keeps its own height");
                return;
            }
            float h = wrt.rect.height;
            float svBottom = -sv.anchoredPosition.y + sv.sizeDelta.y;

            // everything under the list (Reload, Save, the hidden Close, a Restore unsaved clone) sticks to the bottom edge
            int moved = 0;
            for (int i = 0; i < wrt.childCount; i++)
            {
                RectTransform c = wrt.GetChild(i) as RectTransform;
                if (c == null || c == sv || c == favBarRt || !TopLeft(c) || -c.anchoredPosition.y < svBottom - 0.5f) continue;
                c.anchorMin = new Vector2(0f, 0f);
                c.anchorMax = new Vector2(0f, 0f);
                c.anchoredPosition = new Vector2(c.anchoredPosition.x, c.anchoredPosition.y + h + GRIP_FREE);
                moved++;
            }
            // the Back up / Restore buttons are bottom anchored already: they move up as well
            for (int i = 0; i < wrt.childCount; i++)
            {
                RectTransform c = wrt.GetChild(i) as RectTransform;
                if (c == null || c.anchorMin != new Vector2(1f, 0f) || c.anchorMax != new Vector2(1f, 0f) || c.GetComponent<Button>() == null) continue;
                c.anchoredPosition = new Vector2(c.anchoredPosition.x, c.anchoredPosition.y + GRIP_FREE);
            }

            // a slimmer bar
            Scrollbar bar = sr.verticalScrollbar;
            if (bar != null && sr.viewport != null)
            {
                RectTransform brt = bar.GetComponent<RectTransform>();
                float old = brt.sizeDelta.x;
                if (old > BAR_SLIM + 0.5f)
                {
                    brt.sizeDelta = new Vector2(BAR_SLIM, brt.sizeDelta.y);
                    sr.viewport.offsetMax = new Vector2(sr.viewport.offsetMax.x + (old - BAR_SLIM), sr.viewport.offsetMax.y);
                }
            }

            winCap = window.GetComponent<PoseWinCap>();
            if (winCap == null) winCap = window.AddComponent<PoseWinCap>();
            winCap.win = wrt;
            winCap.sv = sv;
            winCap.scroll = sr;
            winCap.foot = h - svBottom + GRIP_FREE;
            winCap.listH = sv.sizeDelta.y;
            winCap.opts = capOpts;
            winCap.Apply();
            winCap.grip = PluginChrome.AddResizeGrip(wrt, capOpts, winCap.Apply);
            Debug.Log("[PoseStudio] window height cap on: " + moved + " footer row(s) stick to the bottom, list " + Mathf.RoundToInt(winCap.listH) + " px, shown " + Mathf.RoundToInt(wrt.rect.height));
        }

        // A side list beside the window: as tall as the window, never past the screen, on whichever side has room.
        void CapSidePanel(GameObject panel, float minHeight)
        {
            if (panel == null || window == null) return;
            PluginChrome.SidePanelFollower f = panel.GetComponent<PluginChrome.SidePanelFollower>();
            if (f == null) f = panel.AddComponent<PluginChrome.SidePanelFollower>();
            f.window = window.GetComponent<RectTransform>();
            f.minHeight = minHeight;
        }
    }

    // On the main window: sets its height to what fits and keeps the list between header and footer.
    internal sealed class PoseWinCap : MonoBehaviour, IScrollHandler
    {
        internal RectTransform win, sv;
        internal ScrollRect scroll;
        internal float foot;         // room under the list (footer buttons and the grip's strip)
        internal float listH;        // the list's shortest height
        internal PluginChrome.CapOptions opts;
        internal PluginChrome.ResizeGrip grip;
        Vector2 lastCanvas;
        bool warned;

        // as tall as the rows need (never shorter than the list's own minimum)
        internal float Natural()
        {
            float rows = scroll != null && scroll.content != null ? scroll.content.rect.height : 0f;
            return -sv.anchoredPosition.y + Mathf.Max(listH, rows) + foot;
        }

        internal void Apply()
        {
            try
            {
                if (win == null || sv == null) return;
                RectTransform p = win.parent as RectTransform;
                float cap = PluginChrome.HeightLimit(win, opts);
                // a height the user dragged the grip to is kept even when the rows are shorter
                bool chosen = grip != null && grip.Chosen > 0f;
                float vis = chosen ? cap : Mathf.Min(Natural(), cap);
                PluginChrome.ResizeKeepTop(win, vis, true);
                float svTop = -sv.anchoredPosition.y;
                sv.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(80f, vis - svTop - foot));
                lastCanvas = p != null ? p.rect.size : Vector2.zero;
            }
            catch (Exception e)
            {
                if (!warned) { warned = true; Debug.LogWarning("[PoseStudio] window height cap: " + e.Message); }
            }
        }

        void OnEnable() { if (sv != null) Apply(); }

        void LateUpdate()
        {
            RectTransform p = win != null ? win.parent as RectTransform : null;
            if (p == null || p.rect.size == lastCanvas) return;
            bool changed = lastCanvas.y > 0f;
            Apply();
            try { if (changed) PluginChrome.ClampVertical(win); }
            catch (Exception e) { if (!warned) { warned = true; Debug.LogWarning("[PoseStudio] window height cap: " + e.Message); } }
        }

        // The wheel over the title bar, the favourites bar or the footer scrolls the list too.
        public void OnScroll(PointerEventData e)
        {
            if (scroll != null) scroll.OnScroll(e);
        }
    }

    // The small favourites window: its buttons scroll when the screen is too short for them, with a
    // slim bar at the right edge, and the wheel works anywhere over the window.
    public sealed class PoseMiniScroll : MonoBehaviour, IScrollHandler
    {
        public RectTransform view, content, bar, handle;
        float viewH, contentH, scroll;

        public void SetSizes(float viewHeight, float contentHeight, float width)
        {
            viewH = viewHeight; contentH = contentHeight;
            if (bar != null) { bar.sizeDelta = new Vector2(6f, Mathf.Max(10f, viewH - 6f)); bar.anchoredPosition = new Vector2(width - 8f, bar.anchoredPosition.y); }
            Apply();
        }

        void Apply()
        {
            float max = Mathf.Max(0f, contentH - viewH);
            scroll = Mathf.Clamp(scroll, 0f, max);
            if (content != null) content.anchoredPosition = new Vector2(0f, scroll);
            bool show = max > 0.5f;
            if (bar != null && bar.gameObject.activeSelf != show) bar.gameObject.SetActive(show);
            if (!show || handle == null) return;
            float track = bar.rect.height;
            float hh = Mathf.Clamp(track * viewH / Mathf.Max(1f, contentH), 16f, track);
            handle.sizeDelta = new Vector2(6f, hh);
            handle.anchoredPosition = new Vector2(0f, -(scroll / max) * (track - hh));
        }

        public void OnScroll(PointerEventData e)
        {
            float max = Mathf.Max(0f, contentH - viewH);
            if (max <= 0.5f) return;
            scroll = Mathf.Clamp(scroll - e.scrollDelta.y * 24f, 0f, max);
            Apply();
            e.Use();
        }
    }
}
