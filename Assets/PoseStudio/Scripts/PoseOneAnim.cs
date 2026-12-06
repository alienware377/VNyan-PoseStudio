using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // "One animation at a time" (off by default, several animations may play together) and
    // "Stop all animations". With the switch on, an animation turned on by any route (its box,
    // hotkey, the list menu, a node graph, a follow-up) takes over from the animations that were
    // on: they stand still and give way exactly as it comes in. Toggles are never touched.
    public partial class PoseStudioPlugin
    {
        Button oneAnimBtn;
        Text oneAnimText;
        Color oneAnimColor = Color.white;

        // Runs before BuildSections: a row under Export Poses / Import Poses.
        void SetupOneAnimUI()
        {
            Button exp = FindControl<Button>("Button_ExportPoses");
            Button imp = FindControl<Button>("Button_ImportPoses");
            Button anim = FindControl<Button>("Button_ImportAnim");
            if (exp == null || imp == null || anim == null) return;
            RectTransform er = exp.transform as RectTransform, ir = imp.transform as RectTransform, ar = anim.transform as RectTransform;
            RectTransform content = er.parent as RectTransform;
            if (content == null || ir.parent != content || ar.parent != content || !TopLeft(er) || !TopLeft(ir) || !TopLeft(ar)) return;

            float row = ar.anchoredPosition.y - er.anchoredPosition.y;     // the spacing those rows already have
            if (row < 20f || row > 80f) row = 40f;
            float top = -er.anchoredPosition.y + row;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && -r.anchoredPosition.y >= top - 0.5f)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - row);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + row);

            Button stop = Instantiate(exp, content);
            stop.name = "Button_StopAll";
            stop.onClick = new Button.ButtonClickedEvent();
            stop.onClick.AddListener(delegate { StopAllAnimations(""); });
            RectTransform sr = stop.transform as RectTransform;
            sr.anchoredPosition = new Vector2(er.anchoredPosition.x, -top);
            sr.sizeDelta = er.sizeDelta;
            Text st = stop.GetComponentInChildren<Text>(true);
            if (st != null) st.text = "Stop all animations";

            oneAnimBtn = Instantiate(imp, content);
            oneAnimBtn.name = "Button_OneAnim";
            oneAnimBtn.onClick = new Button.ButtonClickedEvent();
            oneAnimBtn.onClick.AddListener(delegate { SetOneAnimation(!OneAnimationOn(), ""); });
            RectTransform orr = oneAnimBtn.transform as RectTransform;
            orr.anchoredPosition = new Vector2(ir.anchoredPosition.x, -top);
            orr.sizeDelta = ir.sizeDelta;
            oneAnimText = oneAnimBtn.GetComponentInChildren<Text>(true);
            Image img = oneAnimBtn.GetComponent<Image>();
            if (img != null) oneAnimColor = img.color;
            OneAnimRefresh();
        }

        bool OneAnimationOn()
        {
            return config != null && config.settings != null && config.settings.oneAnimation;
        }

        void OneAnimRefresh()
        {
            if (oneAnimBtn == null) return;
            bool on = OneAnimationOn();
            if (oneAnimText != null) oneAnimText.text = "One animation at a time: " + (on ? "On" : "Off");
            Image img = oneAnimBtn.GetComponent<Image>();
            if (img != null) img.color = on ? new Color(0.62f, 0.80f, 1f, 1f) : oneAnimColor;
        }

        void SetOneAnimation(bool on, string why)
        {
            if (config == null || config.settings == null) return;
            config.settings.oneAnimation = on;
            OneAnimRefresh();
            SetStatus(on ? "one animation at a time" + why + ": turning one on takes over from the others. Save to keep this setting"
                         : "several animations may play together again" + why + ". Save to keep this setting");
        }

        // The other animations that are on, which `it` takes over from when the switch is on.
        List<PoseItem> OneAnimPartners(PoseItem it, List<PoseItem> already)
        {
            List<PoseItem> res = new List<PoseItem>();
            if (!OneAnimationOn() || it == null || it.type != "animation" || SwFollows(it) || config.items == null) return res;
            for (int i = 0; i < config.items.Count; i++)
            {
                PoseItem p = config.items[i];
                if (p == null || ReferenceEquals(p, it) || !p.active || p.type != "animation" || SwFollows(p)) continue;
                if (already != null && already.Contains(p)) continue;
                res.Add(p);
            }
            return res;
        }

        // Fades out every animation that is on, each over its own Fade Time. Toggles stay. Their
        // When off, play items do not start.
        int StopAllAnimations(string why)
        {
            if (config == null || config.items == null) return 0;
            replays.Clear();
            int n = 0;
            for (int i = 0; i < config.items.Count; i++)
            {
                PoseItem p = config.items[i];
                if (p == null || !p.active || p.type != "animation") continue;
                p.active = false;
                p.seenActive = 1;          // not a hand switch-off: no follow-up
                SwSync(p);
                n++;
            }
            if (n > 0) RefreshSwitchUI();
            SetStatus(n == 0 ? "no animation was on" + why : "stopped " + n + " animation" + (n == 1 ? "" : "s") + why);
            return n;
        }
    }
}
