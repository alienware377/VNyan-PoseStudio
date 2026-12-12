using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // Favourites: a star on every item puts it in a short list (up to 12). The list shows as a row
    // of big one-click buttons at the top of the window, wrapping onto more rows, and optionally in
    // a small floating Favourites window of its own, so just the buttons can stay on screen. A
    // button turns its item on or off the way its hotkey does, and lights up while the item is on.
    // The list is a plain list of item names in the settings. Renames and removals keep it in step.
    // Everything is built at runtime under the prefab window, so the .vnobj did not change.
    public partial class PoseStudioPlugin
    {
        public const int FAV_MAX = 12;
        const int FAV_BAR_COLS = 3;
        const float FAV_BTN_H = 34f;
        const float FAV_GAP = 6f;
        const float FAV_PAD = 4f;
        const float FAV_MINI_BTN_W = 112f;
        const float FAV_MINI_HEAD = 34f;
        const float FAV_TREE_STAR = 20f;
        const float FAV_REFRESH = 0.25f;

        static readonly Color FAV_OFF = new Color(0.22f, 0.22f, 0.31f, 1f);
        static readonly Color FAV_ON = new Color(0.20f, 0.56f, 0.33f, 1f);
        static readonly Color FAV_RULE = new Color(0.20f, 0.38f, 0.32f, 1f);
        static readonly Color FAV_NA = new Color(0.20f, 0.20f, 0.24f, 0.6f);
        static readonly Color FAV_STAR_ON = new Color(1f, 0.82f, 0.25f, 1f);
        static readonly Color FAV_STAR_OFF = new Color(0.80f, 0.82f, 0.94f, 0.8f);

        class FavBtn
        {
            public PoseItem item;
            public Button btn;
            public Image img;
            public Text txt;
            public int state = -1;       // 0 off, 1 on by a rule, 2 on, 3 a blendshape decides
        }

        class FavView
        {
            public readonly List<FavBtn> btns = new List<FavBtn>();
        }

        // the bar inside the window
        RectTransform favBarRt;
        float favBarW, favBaseTop, favBarExtra;
        readonly FavView favBarView = new FavView();

        // the floating window
        GameObject favMini;
        RectTransform favMiniRt, favViewRt, favContentRt;
        PoseMiniScroll favMiniScroll;
        Text favMiniTitle, favMiniEmpty;
        readonly FavView favMiniView = new FavView();
        bool favMiniFailed;

        // the star row under the name, the settings button, the stars in the folder list
        Button favRowBtn;
        Image favRowStar;
        Text favRowText;
        Button favWinBtn;
        Text favWinText;
        Color favWinColor = Color.white;
        readonly List<KeyValuePair<PoseItem, Image>> favTreeStars = new List<KeyValuePair<PoseItem, Image>>();

        float favNext;
        readonly HashSet<string> favWarned = new HashSet<string>();
        static Sprite favStarFill, favStarLine;

        // ========================= the list =========================

        List<string> Favs()
        {
            if (config == null) return new List<string>();
            if (config.settings == null) config.settings = new PoseSettings();
            if (config.settings.favourites == null) config.settings.favourites = new List<string>();
            return config.settings.favourites;
        }

        bool IsFav(PoseItem it)
        {
            return it != null && !string.IsNullOrEmpty(it.name) && Favs().Contains(it.name);
        }

        // The favourite items that exist, in the order they were starred.
        List<PoseItem> FavItems()
        {
            List<PoseItem> res = new List<PoseItem>();
            if (config == null || config.items == null) return res;
            List<string> f = Favs();
            for (int i = 0; i < f.Count && res.Count < FAV_MAX; i++)
            {
                PoseItem hit = null;
                for (int k = 0; k < config.items.Count && hit == null; k++)
                    if (config.items[k] != null && config.items[k].name == f[i]) hit = config.items[k];
                if (hit != null && !res.Contains(hit)) res.Add(hit);
            }
            return res;
        }

        // Runs on every load: no empty or doubled names, none for an item that is not there, 12 at most.
        static void TidyFavourites(PoseConfig c)
        {
            if (c == null || c.settings == null) return;
            if (c.settings.favourites == null) { c.settings.favourites = new List<string>(); return; }
            List<string> keep = new List<string>();
            for (int i = 0; i < c.settings.favourites.Count && keep.Count < FAV_MAX; i++)
            {
                string n = c.settings.favourites[i];
                if (string.IsNullOrEmpty(n) || keep.Contains(n)) continue;
                bool there = false;
                if (c.items != null)
                    for (int k = 0; k < c.items.Count && !there; k++)
                        there = c.items[k] != null && c.items[k].name == n;
                if (there) keep.Add(n);
            }
            c.settings.favourites = keep;
        }

        // Called after a pose is renamed, so it stays a favourite.
        void RenameInFavs(string was, string now)
        {
            if (config == null || config.settings == null || config.settings.favourites == null
                || was == now || string.IsNullOrEmpty(now)) return;
            List<string> f = config.settings.favourites;
            int i = f.IndexOf(was);
            if (i < 0) return;
            bool have = f.IndexOf(now) >= 0;
            if (HasItemNamed(was)) { if (!have && f.Count < FAV_MAX) f.Add(now); }
            else if (have) f.RemoveAt(i);
            else f[i] = now;
            FavRefreshAll();
        }

        // Called after a pose is removed. A second pose with the same name keeps its star.
        void ForgetInFavs(string name)
        {
            if (config == null || config.settings == null || config.settings.favourites == null
                || string.IsNullOrEmpty(name) || HasItemNamed(name)) return;
            if (config.settings.favourites.RemoveAll(delegate(string m) { return m == name; }) > 0) FavRefreshAll();
        }

        void FavToggle(PoseItem it)
        {
            if (it == null || string.IsNullOrEmpty(it.name)) return;
            List<string> f = Favs();
            if (f.Contains(it.name))
            {
                f.RemoveAll(delegate(string m) { return m == it.name; });
                SetStatus("took '" + it.name + "' out of the favourites. Save to keep this change");
            }
            else if (FavItems().Count >= FAV_MAX)
                SetStatus("the favourites are full (" + FAV_MAX + " at most): take one out first");
            else
            {
                f.Add(it.name);
                SetStatus("added '" + it.name + "' to the favourites. Save to keep this change");
            }
            FavRefreshAll();
        }

        // A favourite button: the pose goes on or off, with its own fade, as the row menu does.
        void FavClick(PoseItem it)
        {
            if (it == null || config == null || config.items == null || !config.items.Contains(it)) return;
            if (applier != null && applier.FollowsBlendshape(it))
            {
                SetStatus("'" + it.name + "' follows a blendshape, so its button does nothing");
                return;
            }
            bool on = !it.active;
            if (!on) replays.Remove(it);
            it.active = on;
            if (it.idleAnim) { idleAutoOn = false; idleSuppressed = !on; }
            if (it == selectedItem && activeToggle != null)
            {
                bool was = suppressCallbacks;
                suppressCallbacks = true;
                activeToggle.isOn = on;
                suppressCallbacks = was;
            }
            bool off = config.settings != null && !config.settings.enabled;
            string tail = " (favourite)" + (off ? " (Pose Studio itself is off)" : "");
            SetStatus((on ? "turned on '" : "turned off '") + it.name + "'" + tail);
            if (on) SwitchAndSay(it, "turned on", tail);
            FavStatesNow();
        }

        int FavState(PoseItem it)
        {
            if (applier != null && applier.FollowsBlendshape(it)) return 3;
            if (it.active) return 2;
            return OnByRule(it) ? 1 : 0;
        }

        void FavWarn(string where, Exception e)
        {
            if (favWarned.Add(where)) Debug.LogWarning("[PoseStudio] favourites (" + where + ") failed: " + e);
        }

        // ========================= refresh =========================

        // The list, or what it shows, changed: bar, floating window, star row, folder-list stars.
        void FavRefreshAll()
        {
            try
            {
                FavSyncBar(true);
                FavSyncMini(true);
                FavPush();
                FavRefreshTreeStars();
            }
            catch (Exception e) { FavWarn("refresh", e); }
        }

        // A few times a second: new buttons when the list changed under us, lights otherwise.
        void FavTick()
        {
            if (Time.unscaledTime < favNext) return;
            favNext = Time.unscaledTime + FAV_REFRESH;
            try
            {
                if (window != null && window.activeInHierarchy) FavSyncBar(false);
                if (favMini != null && favMini.activeSelf) FavSyncMini(false);
            }
            catch (Exception e) { FavWarn("tick", e); }
        }

        void FavStatesNow()
        {
            try { FavStates(favBarView); FavStates(favMiniView); }
            catch (Exception e) { FavWarn("lights", e); }
        }

        static bool FavSame(FavView v, List<PoseItem> items)
        {
            if (v.btns.Count != items.Count) return false;
            for (int i = 0; i < items.Count; i++)
            {
                FavBtn b = v.btns[i];
                if (b.item != items[i] || b.txt == null || b.btn == null || b.txt.text != items[i].name) return false;
            }
            return true;
        }

        void FavStates(FavView v)
        {
            for (int i = 0; i < v.btns.Count; i++)
            {
                FavBtn b = v.btns[i];
                if (b.item == null || b.img == null || b.txt == null) continue;
                int st = FavState(b.item);
                if (st == b.state) continue;
                b.state = st;
                b.img.color = st == 2 ? FAV_ON : st == 1 ? FAV_RULE : st == 3 ? FAV_NA : FAV_OFF;
                b.txt.fontStyle = st == 2 ? FontStyle.Bold : FontStyle.Normal;
                b.txt.color = st == 3 ? new Color(1f, 1f, 1f, 0.6f) : Color.white;
            }
        }

        static void FavClear(FavView v)
        {
            for (int i = 0; i < v.btns.Count; i++)
                if (v.btns[i].btn != null)
                {
                    v.btns[i].btn.gameObject.SetActive(false);
                    Destroy(v.btns[i].btn.gameObject);
                }
            v.btns.Clear();
        }

        // ========================= buttons =========================

        FavBtn FavMakeBtn(Transform parent, PoseItem it, float x, float y, float w, float h, int size)
        {
            GameObject go = new GameObject("Fav_Btn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            PlaceAt(go, parent, x, y, w, h);
            Image img = go.GetComponent<Image>();
            if (inputSprite != null) { img.sprite = inputSprite; img.type = Image.Type.Sliced; }
            img.color = FAV_OFF;
            Button b = go.GetComponent<Button>();
            b.targetGraphic = img;
            ColorBlock cb = b.colors;
            cb.normalColor = new Color(0.94f, 0.94f, 0.94f, 1f);
            cb.highlightedColor = Color.white;
            cb.selectedColor = new Color(0.94f, 0.94f, 0.94f, 1f);
            cb.pressedColor = new Color(0.72f, 0.72f, 0.72f, 1f);
            cb.disabledColor = Color.white;
            cb.fadeDuration = 0f;
            b.colors = cb;
            Navigation nav = new Navigation();
            nav.mode = Navigation.Mode.None;
            b.navigation = nav;
            PoseItem cap = it;
            b.onClick.AddListener(delegate
            {
                try { FavClick(cap); }
                catch (Exception e) { SetStatus("favourite button failed: " + e.Message); }
            });

            Text t = MakeFillText(go.transform, "Text", it.name, 5f);
            t.rectTransform.offsetMax = new Vector2(-(CHIP + 6f), 0f);      // clear of the ? chip
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.fontSize = size;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 9;
            t.resizeTextMaxSize = size;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;

            FavBtn fb = new FavBtn();
            fb.item = it; fb.btn = b; fb.img = img; fb.txt = t;
            try { HelpAttach(go.transform, HelpSpot.TopRight); }
            catch (Exception e) { FavWarn("chip", e); }
            return fb;
        }

        // ========================= the bar in the window =========================

        // Runs once, after every row exists: the bar sits between the status line and the list.
        void FavSetupBar()
        {
            if (window == null) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            RectTransform sv = FindControl<RectTransform>("ScrollView");
            if (wrt == null || sv == null || sv.parent != wrt || !TopLeft(sv)
                || !Mathf.Approximately(wrt.anchorMin.x, wrt.anchorMax.x) || !Mathf.Approximately(wrt.anchorMin.y, wrt.anchorMax.y))
            {
                Debug.LogWarning("[PoseStudio] favourites bar: the window is laid out differently than expected, so the bar stays off (the floating window still works)");
                return;
            }
            favBaseTop = -sv.anchoredPosition.y;
            favBarW = sv.sizeDelta.x;
            GameObject go = new GameObject("Fav_Bar", typeof(RectTransform));
            favBarRt = PlaceAt(go, wrt, sv.anchoredPosition.x, favBaseTop, favBarW, 0f);
            go.SetActive(false);
        }

        void FavSyncBar(bool force)
        {
            if (favBarRt == null) return;
            List<PoseItem> items = FavItems();
            if (!force && FavSame(favBarView, items)) { FavStates(favBarView); return; }
            FavClear(favBarView);
            int rows = (items.Count + FAV_BAR_COLS - 1) / FAV_BAR_COLS;
            float bw = (favBarW - (FAV_BAR_COLS - 1) * FAV_GAP) / FAV_BAR_COLS;
            for (int i = 0; i < items.Count; i++)
            {
                float x = (i % FAV_BAR_COLS) * (bw + FAV_GAP);
                float y = FAV_PAD + (i / FAV_BAR_COLS) * (FAV_BTN_H + FAV_GAP);
                favBarView.btns.Add(FavMakeBtn(favBarRt, items[i], x, y, bw, FAV_BTN_H, 13));
            }
            FavSetBarExtra(rows == 0 ? 0f : rows * (FAV_BTN_H + FAV_GAP) - FAV_GAP + 2f * FAV_PAD);
            favBarRt.gameObject.SetActive(items.Count > 0);
            FavStates(favBarView);
        }

        // The bar takes `extra` height. The list and the footer move down by the change, the window
        // grows by it, and its top edge stays where it was.
        void FavSetBarExtra(float extra)
        {
            float d = extra - favBarExtra;
            favBarRt.sizeDelta = new Vector2(favBarW, extra);
            if (Mathf.Abs(d) < 0.01f) return;
            favBarExtra = extra;
            RectTransform wrt = window.GetComponent<RectTransform>();
            if (winCap != null)
            {
                // the list sits under the bar, the footer stays at the bottom, the window is as tall as the screen allows
                RectTransform sv = winCap.sv;
                sv.anchoredPosition = new Vector2(sv.anchoredPosition.x, -(favBaseTop + extra));
                winCap.Apply();
                Debug.Log("[PoseStudio] favourites bar: " + favBarView.btns.Count + " button(s), window " + Mathf.RoundToInt(wrt.sizeDelta.y) + " px tall");
                return;
            }
            for (int i = 0; i < wrt.childCount; i++)
            {
                RectTransform c = wrt.GetChild(i) as RectTransform;
                if (c == null || c == favBarRt || !TopLeft(c) || -c.anchoredPosition.y < favBaseTop - 0.5f) continue;
                c.anchoredPosition = new Vector2(c.anchoredPosition.x, c.anchoredPosition.y - d);
            }
            reloadPos = new Vector2(reloadPos.x, reloadPos.y - d);       // the footer buttons remember where they were
            savePos = new Vector2(savePos.x, savePos.y - d);
            wrt.sizeDelta = new Vector2(wrt.sizeDelta.x, wrt.sizeDelta.y + d);
            wrt.anchoredPosition = new Vector2(wrt.anchoredPosition.x, wrt.anchoredPosition.y - d * 0.5f);
            Debug.Log("[PoseStudio] favourites bar: " + favBarView.btns.Count + " button(s), window " + Mathf.RoundToInt(wrt.sizeDelta.y) + " px tall");
        }

        // ========================= the floating window =========================

        void FavBuildMini()
        {
            if (window == null || window.transform.parent == null) { favMiniFailed = true; return; }
            favMini = new GameObject("PoseStudioFavourites", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            favMini.SetActive(false);
            favMiniRt = favMini.GetComponent<RectTransform>();
            favMiniRt.SetParent(window.transform.parent, false);
            favMiniRt.anchorMin = new Vector2(0.5f, 0.5f);
            favMiniRt.anchorMax = new Vector2(0.5f, 0.5f);
            favMiniRt.pivot = new Vector2(0.5f, 0.5f);
            favMiniRt.sizeDelta = new Vector2(200f, 80f);
            Image bg = favMini.GetComponent<Image>();
            Image wimg = window.GetComponent<Image>();
            if (wimg != null) { bg.sprite = wimg.sprite; bg.type = wimg.type; }
            bg.color = new Color(WIN_BG.r, WIN_BG.g, WIN_BG.b, 1f);
            favMini.AddComponent<PoseWindowDrag>();
            favMiniTitle = MakeGrpLabel(favMini.transform, "Fav_Title", "Favourites", 10f, 7f, 120f, 22f, 13, TextAnchor.MiddleLeft, FontStyle.Bold);
            favMiniEmpty = MakeGrpLabel(favMini.transform, "Fav_Empty", "Star an item in Pose Studio to put it here.", 10f, FAV_MINI_HEAD, 200f, 36f, 11,
                TextAnchor.UpperLeft, FontStyle.Italic);
            favMiniEmpty.horizontalOverflow = HorizontalWrapMode.Wrap;
            favMiniEmpty.verticalOverflow = VerticalWrapMode.Truncate;

            // the buttons sit in a masked area under the title, so a screen too short for them scrolls
            GameObject vg = new GameObject("Fav_View", typeof(RectTransform), typeof(RectMask2D));
            favViewRt = PlaceAt(vg, favMini.transform, 0f, FAV_MINI_HEAD, 200f, 40f);
            GameObject cg = new GameObject("Fav_Content", typeof(RectTransform));
            favContentRt = PlaceAt(cg, favViewRt, 0f, 0f, 200f, 40f);
            GameObject bg2 = new GameObject("Fav_Scrollbar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform barRt = PlaceAt(bg2, favMini.transform, 0f, FAV_MINI_HEAD, 6f, 40f);
            bg2.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.10f);
            bg2.GetComponent<Image>().raycastTarget = false;
            GameObject hg = new GameObject("Fav_Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform handleRt = PlaceAt(hg, barRt, 0f, 0f, 6f, 20f);
            hg.GetComponent<Image>().color = new Color(0.78f, 0.82f, 0.9f, 0.55f);
            hg.GetComponent<Image>().raycastTarget = false;
            favMiniScroll = favMini.AddComponent<PoseMiniScroll>();
            favMiniScroll.view = favViewRt; favMiniScroll.content = favContentRt; favMiniScroll.bar = barRt; favMiniScroll.handle = handleRt;
            barRt.gameObject.SetActive(false);
            PluginChrome.EnsureCloseX(favMiniRt, delegate { SetFavMini(false); }, uiFont);
            try { HelpWindowChip(favMini); }
            catch (Exception e) { FavWarn("window chip", e); }
        }

        void FavSyncMini(bool force)
        {
            bool want = window != null && config != null && config.settings != null && config.settings.favMini && !favMiniFailed;
            if (!want)
            {
                if (favMini != null && favMini.activeSelf) favMini.SetActive(false);
                return;
            }
            if (favMini == null) FavBuildMini();
            if (favMini == null) return;
            List<PoseItem> items = FavItems();
            if (force || !FavSame(favMiniView, items) || !favMini.activeSelf) FavFillMini(items);
            else FavStates(favMiniView);
            if (!favMini.activeSelf) { favMini.SetActive(true); Debug.Log("[PoseStudio] favourites window on"); }
        }

        void FavFillMini(List<PoseItem> items)
        {
            FavClear(favMiniView);
            int n = items.Count;
            int cols = n <= 4 ? Mathf.Max(1, n) : (n <= 6 ? 3 : 4);
            int rows = n == 0 ? 0 : (n + cols - 1) / cols;
            float w = Mathf.Max(190f, 2f * 8f + cols * FAV_MINI_BTN_W + (cols - 1) * FAV_GAP);
            float body = n == 0 ? 44f : rows * (FAV_BTN_H + FAV_GAP) - FAV_GAP + 10f;      // the buttons' height
            float h = FAV_MINI_HEAD + body;
            // never taller than the screen: what does not fit scrolls
            RectTransform cvr = favMiniRt.parent as RectTransform;
            if (cvr != null && cvr.rect.height > 50f) h = Mathf.Min(h, Mathf.Max(FAV_MINI_HEAD + 60f, PluginChrome.HeightLimit(favMiniRt, capOpts)));
            favMiniRt.sizeDelta = new Vector2(w, h);          // the middle stays put, so the saved place still fits
            RectTransform tr = favMiniTitle.rectTransform;
            tr.sizeDelta = new Vector2(w - 20f - (PluginChrome.XInset + PluginChrome.XSize + 4f) - HELP_HEAD, tr.sizeDelta.y);
            favMiniEmpty.gameObject.SetActive(n == 0);
            favMiniEmpty.rectTransform.sizeDelta = new Vector2(w - 20f, 36f);
            favViewRt.sizeDelta = new Vector2(w, h - FAV_MINI_HEAD);
            favContentRt.sizeDelta = new Vector2(w, body);
            for (int i = 0; i < n; i++)
            {
                float x = 8f + (i % cols) * (FAV_MINI_BTN_W + FAV_GAP);
                float y = (i / cols) * (FAV_BTN_H + FAV_GAP);
                favMiniView.btns.Add(FavMakeBtn(favContentRt, items[i], x, y, FAV_MINI_BTN_W, FAV_BTN_H, 12));
            }
            if (favMiniScroll != null) favMiniScroll.SetSizes(h - FAV_MINI_HEAD, body, w);
            FavStates(favMiniView);
            PluginChrome.EnsureCloseX(favMiniRt, delegate { SetFavMini(false); }, uiFont);   // keeps the X on top of the buttons
        }

        void SetFavMini(bool on)
        {
            if (config == null) return;
            if (config.settings == null) config.settings = new PoseSettings();
            config.settings.favMini = on;
            FavSyncMini(true);
            FavPush();
            SetStatus(on ? "favourites window on. Save to keep this setting" : "favourites window off. Save to keep this setting");
        }

        // ========================= the star row and the settings button =========================

        // A row under Name: a star and "Add to favourites". Runs first, before the other rows are
        // made, so everything under it simply moves down.
        void FavSetupRow()
        {
            RectTransform name = FindControl<RectTransform>("Input_Name");
            RectTransform lbl = FindControl<RectTransform>("Lbl_Name");
            if (name == null || lbl == null) return;
            RectTransform content = name.parent as RectTransform;
            if (content == null || lbl.parent != content || !TopLeft(name) || !TopLeft(lbl)) return;

            const float ROW = 30f;
            float top = -name.anchoredPosition.y + name.sizeDelta.y + 6f;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && -r.anchoredPosition.y >= top - 0.5f)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - ROW);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + ROW);

            float x0 = lbl.anchoredPosition.x;
            float w = name.anchoredPosition.x + name.sizeDelta.x - x0;
            GameObject go = new GameObject("Button_FavStar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            PlaceAt(go, content, x0, top, w, 26f);
            Image hit = go.GetComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            favRowBtn = go.GetComponent<Button>();
            favRowBtn.targetGraphic = hit;
            favRowBtn.transition = Selectable.Transition.None;
            favRowBtn.onClick.AddListener(delegate
            {
                try { FavToggle(selectedItem); }
                catch (Exception e) { SetStatus("favourite star failed: " + e.Message); }
            });

            GameObject sg = new GameObject("Fav_Star", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            PlaceAt(sg, go.transform, 4f, 2f, 22f, 22f);
            favRowStar = sg.GetComponent<Image>();
            favRowStar.preserveAspect = true;
            favRowStar.raycastTarget = false;
            FavPaintStar(favRowStar, false);
            favRowText = MakeGrpLabel(go.transform, "Fav_Label", "Add to favourites", 34f, 0f, w - 36f, 26f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            FavPush();
        }

        // A full-width button under "Stop all animations" and "One animation at a time".
        void FavSetupWindowButton()
        {
            Button stop = FindControl<Button>("Button_StopAll");
            Button tmpl = FindControl<Button>("Button_ImportAnim");
            if (stop == null || tmpl == null) return;
            RectTransform sr = stop.transform as RectTransform, tr = tmpl.transform as RectTransform;
            RectTransform content = sr.parent as RectTransform;
            if (content == null || tr.parent != content || !TopLeft(sr) || !TopLeft(tr)) return;

            float row = sr.sizeDelta.y + 4f;
            float top = -sr.anchoredPosition.y + row;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && -r.anchoredPosition.y >= top - 0.5f)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - row);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + row);

            favWinBtn = Instantiate(tmpl, content);
            favWinBtn.name = "Button_FavWindow";
            favWinBtn.onClick = new Button.ButtonClickedEvent();
            favWinBtn.onClick.AddListener(delegate
            {
                try { SetFavMini(!(config != null && config.settings != null && config.settings.favMini)); }
                catch (Exception e) { SetStatus("favourites window button failed: " + e.Message); }
            });
            RectTransform fr = favWinBtn.transform as RectTransform;
            fr.anchoredPosition = new Vector2(tr.anchoredPosition.x, -top);
            fr.sizeDelta = tr.sizeDelta;
            favWinText = favWinBtn.GetComponentInChildren<Text>(true);
            Image img = favWinBtn.GetComponent<Image>();
            if (img != null) favWinColor = img.color;
            FavPush();
        }

        // The star row, the settings button and the stars follow the shown item and the list.
        void FavPush()
        {
            if (favRowBtn != null)
            {
                bool has = selectedItem != null;
                bool on = has && IsFav(selectedItem);
                favRowBtn.interactable = has;
                FavPaintStar(favRowStar, on);
                if (favRowText != null)
                {
                    favRowText.text = on ? "In your favourites (click to take it out)" : "Add to favourites";
                    favRowText.color = new Color(1f, 1f, 1f, has ? 1f : 0.4f);
                }
            }
            if (favWinBtn != null)
            {
                bool mini = config != null && config.settings != null && config.settings.favMini;
                if (favWinText != null) favWinText.text = "Favourites window: " + (mini ? "On" : "Off");
                Image img = favWinBtn.GetComponent<Image>();
                if (img != null) img.color = mini ? new Color(0.62f, 0.80f, 1f, 1f) : favWinColor;
            }
        }

        // ========================= stars =========================

        void FavTreeStar(Transform row, PoseItem it, float x)
        {
            GameObject go = new GameObject("Fav_Star", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            PlaceAt(go, row, x, 1f, FAV_TREE_STAR, TREE_ROW_H - 2f);
            Image img = go.GetComponent<Image>();
            img.preserveAspect = true;
            FavPaintStar(img, IsFav(it));
            Button b = go.GetComponent<Button>();
            b.targetGraphic = img;
            b.transition = Selectable.Transition.None;
            PoseItem cap = it;
            b.onClick.AddListener(delegate
            {
                try { FavToggle(cap); }
                catch (Exception e) { SetStatus("favourite star failed: " + e.Message); }
            });
            favTreeStars.Add(new KeyValuePair<PoseItem, Image>(it, img));
        }

        void FavRefreshTreeStars()
        {
            for (int i = 0; i < favTreeStars.Count; i++)
                if (favTreeStars[i].Value != null) FavPaintStar(favTreeStars[i].Value, IsFav(favTreeStars[i].Key));
        }

        static void FavPaintStar(Image img, bool on)
        {
            if (img == null) return;
            img.sprite = FavStarSprite(!on);
            img.color = on ? FAV_STAR_ON : FAV_STAR_OFF;
        }

        // A five point star drawn into a small texture (the window font may lack the star glyph):
        // filled for a favourite, an outline for one that is not. Tinted by the Image colour.
        static Sprite FavStarSprite(bool outline)
        {
            if (outline && favStarLine != null) return favStarLine;
            if (!outline && favStarFill != null) return favStarFill;
            const int N = 64;
            const int SS = 4;
            Vector2[] big = FavStarPoints(0.94f, 1f);
            Vector2[] hole = FavStarPoints(0.94f, 0.58f);
            Color32[] px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int hit = 0;
                    for (int sy = 0; sy < SS; sy++)
                        for (int sx = 0; sx < SS; sx++)
                        {
                            Vector2 p = new Vector2(((x + (sx + 0.5f) / SS) / N) * 2f - 1f, ((y + (sy + 0.5f) / SS) / N) * 2f - 1f);
                            if (!FavInside(big, p)) continue;
                            if (outline && FavInside(hole, p)) continue;
                            hit++;
                        }
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(255 * hit / (SS * SS)));
                }
            Texture2D tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32(px);
            tex.Apply(false, false);
            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, N, N), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            if (outline) favStarLine = sp; else favStarFill = sp;
            return sp;
        }

        // Ten corners, a point up, centred on the middle of its bounding box. scale shrinks it about that middle.
        static Vector2[] FavStarPoints(float radius, float scale)
        {
            Vector2[] pts = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = (90f + i * 36f) * Mathf.Deg2Rad;
                float r = (i % 2 == 0 ? radius : radius * 0.46f) * scale;
                pts[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r - 0.09f * radius);
            }
            return pts;
        }

        static bool FavInside(Vector2[] poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].y > p.y) != (poly[j].y > p.y)
                    && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            }
            return inside;
        }
    }
}
