using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // "Turn on with": an item that comes on by itself while all the items it names are on. Its
    // strength follows theirs every frame, so it fades exactly as they fade. The item's own
    // on/off switch stays what it was set to by hand and is never changed by this.

    // The window side.
    public partial class PoseStudioPlugin
    {
        Button ruleButton;
        Text ruleButtonText, ruleInfo;
        Dropdown ruleModeDropdown;
        PoseItem swRuleItem;       // the side list picks this item's conditions (null = a set's poses)
        float ruleShownT;

        // ========================= the rows =========================

        // Two rows above Keyframes. Runs after SetupFollowUI, before the style pass and BuildSections.
        void SetupRuleUI()
        {
            RectTransform hide = FindControl<RectTransform>("Button_HideMesh");
            Text hdr = FindControl<Text>("Hdr_Keyframes");
            if (hide == null || hdr == null || waveDropdown == null || animToggle == null) return;
            RectTransform wave = waveDropdown.transform as RectTransform;
            RectTransform tog = animToggle.transform as RectTransform;
            RectTransform content = hdr.transform.parent as RectTransform;
            if (content == null || wave.parent != content || tog.parent != content) return;
            if (!TopLeft(wave) || !TopLeft(tog) || !TopLeft(hdr.rectTransform)) return;

            const float ROW1 = 34f, ROW2 = 40f, GAP = 6f;
            float top = -hdr.rectTransform.anchoredPosition.y;
            VisMakeRoom(content, top - 0.5f, ROW1 + ROW2);
            float left = tog.anchoredPosition.x;
            float w = wave.anchoredPosition.x + wave.sizeDelta.x - left;
            float modeW = Mathf.Min(150f, w * 0.4f);

            GameObject b = (GameObject)Instantiate(hide.gameObject, content, false);
            b.name = "Button_TurnOnWith";
            RectTransform br = b.GetComponent<RectTransform>();
            br.anchoredPosition = new Vector2(left, -(top + 2f));
            br.sizeDelta = new Vector2(w - modeW - GAP, wave.sizeDelta.y);
            ruleButton = b.GetComponent<Button>();
            ruleButton.onClick = new Button.ButtonClickedEvent();
            ruleButton.onClick.AddListener(OnRuleClicked);
            ruleButtonText = b.GetComponentInChildren<Text>(true);
            if (ruleButtonText != null) ruleButtonText.text = "Turn on with...";

            ruleModeDropdown = VisDropdown(content, wave, "Dropdown_RuleMode", left + w - modeW, top + 2f, modeW);
            List<string> o = new List<string>();
            o.Add("Weakest");
            o.Add("Multiplied");
            ruleModeDropdown.AddOptions(o);
            ruleModeDropdown.onValueChanged.AddListener(OnRuleModePicked);

            ruleInfo = MakeGrpLabel(content, "Rule_Info", "", left, top + ROW1 + 2f, w, ROW2 - 6f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            ruleInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            ruleInfo.verticalOverflow = VerticalWrapMode.Truncate;
        }

        // Fills the rows from the shown item. Never changes the item.
        void RulePush()
        {
            if (swRuleItem != null && swRuleItem != selectedItem)
            {
                swRuleItem = null;
                CloseSwitchPicker();
            }
            if (ruleModeDropdown == null) return;
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            bool has = selectedItem != null && selectedItem.HasRule();
            ruleModeDropdown.value = has && selectedItem.RuleMultiplies() ? 1 : 0;
            ruleModeDropdown.RefreshShownValue();
            ruleModeDropdown.interactable = has;
            suppressCallbacks = was;
            RuleInfoRefresh();
        }

        void RuleInfoRefresh()
        {
            if (ruleInfo == null) return;
            string s = RuleSentence(selectedItem);
            if (ruleInfo.text != s) ruleInfo.text = s;
            string t = selectedItem != null && selectedItem.HasRule()
                ? "Turns on with " + selectedItem.onWith.Count + (selectedItem.onWith.Count == 1 ? " item..." : " items...")
                : "Turn on with...";
            if (ruleButtonText != null && ruleButtonText.text != t) ruleButtonText.text = t;
        }

        string RuleSentence(PoseItem it)
        {
            if (it == null || !it.HasRule()) return "Not linked: it is only switched by hand, hotkey or trigger.";
            if (it.playOnce && it.type == "animation") return "Play once is ticked, so it does not turn on with other items.";
            string problem = applier != null ? applier.RuleProblem(it) : "";
            if (problem.Length > 0) return problem;
            StringBuilder sb = new StringBuilder("On by itself while ");
            for (int i = 0; i < it.onWith.Count; i++)
            {
                if (i > 0) sb.Append(i == it.onWith.Count - 1 ? " and " : ", ");
                sb.Append("'").Append(it.onWith[i]).Append("'");
            }
            sb.Append(it.onWith.Count == 1 ? " is on." : " are on.");
            float now = applier != null ? applier.RuleStrength(it) : 0f;
            if (it.active) sb.Append(" Now on by hand, so it stays on.");
            else if (now > 0.0005f) sb.Append(" Now on by itself, ").Append(Mathf.Max(1, Mathf.RoundToInt(now * 100f))).Append("%.");
            else sb.Append(" Now off.");
            return sb.ToString();
        }

        // Whether an item shows right now without being switched on.
        bool OnByRule(PoseItem it)
        {
            return it != null && !it.active && applier != null && applier.RuleStrength(it) > 0.0005f;
        }

        // The live part of the line, a few times a second while the window is open.
        void RuleTick()
        {
            if (window == null || !window.activeInHierarchy || selectedItem == null || !selectedItem.HasRule()) return;
            if (Time.unscaledTime - ruleShownT < 0.2f) return;
            ruleShownT = Time.unscaledTime;
            RuleInfoRefresh();
        }

        // ========================= editing =========================

        void OnRuleClicked()
        {
            if (selectedItem == null) { SetStatus("select or create an item first"); return; }
            if (swPicker == null) return;
            if (swPicker.activeSelf && swRuleItem == selectedItem) { CloseSwitchPicker(); return; }
            PoseItem it = selectedItem;
            OpenSwPicker(false, it);
        }

        void OnRuleModePicked(int row)
        {
            if (suppressCallbacks || selectedItem == null || !selectedItem.HasRule()) return;
            selectedItem.onWithMode = row == 1 ? "product" : "min";
            RuleInfoRefresh();
            SetStatus(row == 1 ? "'" + selectedItem.name + "' is as strong as its items multiplied together. Save to keep"
                               : "'" + selectedItem.name + "' is as strong as the weakest of its items. Save to keep");
        }

        void ToggleRuleName(PoseItem it, string name)
        {
            if (it == null || string.IsNullOrEmpty(name)) return;
            if (it.onWith == null) it.onWith = new List<string>();
            if (!it.onWith.Remove(name)) it.onWith.Add(name);
            RuleEdited(it);
        }

        void RuleEdited(PoseItem it)
        {
            if (it.onWith != null) it.onWith.RemoveAll(string.IsNullOrEmpty);
            applier.ResolveRules();
            RulePush();
            RefreshSwitchUI();
            SetStatus((it.HasRule() ? "'" + it.name + "' turns on with " + it.onWith.Count + " item(s)" : "'" + it.name + "' is not linked any more") + ". Save to keep");
        }

        // Rows for conditions that are not in the list, so they can be taken out.
        float BuildRuleMissingRows(float y, float w)
        {
            if (swRuleItem == null || swRuleItem.onWith == null) return y;
            for (int i = 0; i < swRuleItem.onWith.Count; i++)
            {
                string nm = swRuleItem.onWith[i];
                if (string.IsNullOrEmpty(nm) || (HasItemNamed(nm) && nm != swRuleItem.name)) continue;
                string cap = nm;
                GameObject row = new GameObject("RowGone_" + nm, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                PlaceAt(row, swContent, 0f, y, w, GRP_ROW_H - 2f);
                row.GetComponent<Image>().color = ROW_IN;
                Button btn = row.GetComponent<Button>();
                btn.targetGraphic = row.GetComponent<Image>();
                btn.onClick.AddListener(delegate { ToggleRuleName(swRuleItem, cap); RebuildSwRows(false); });
                Text t = MakeFillText(row.transform, "Text", "", 6f);
                t.color = new Color(1f, 0.75f, 0.7f, 1f);
                t.text = "[x]  " + nm + (nm == swRuleItem.name ? "  (itself)" : "  (not in the list)");
                y += GRP_ROW_H;
            }
            return y;
        }

        // ========================= renames, import =========================

        // A removed condition keeps its name in the rule: without it the rule would come on too
        // easily. The window shows it as missing until it is taken out or the item is back.
        void RenameInRules(string was, string now)
        {
            if (config == null || config.items == null || string.IsNullOrEmpty(was) || was == now || string.IsNullOrEmpty(now)) return;
            if (!HasItemNamed(was))
                for (int i = 0; i < config.items.Count; i++)
                {
                    PoseItem it = config.items[i];
                    if (it == null || it.onWith == null) continue;
                    int k = it.onWith.IndexOf(was);
                    if (k < 0) continue;
                    if (it.onWith.Contains(now)) it.onWith.RemoveAt(k); else it.onWith[k] = now;
                }
            applier.ResolveRules();
        }

        // Imported items that were renamed on the way in keep pointing at each other.
        void RuleImported(List<PoseItem> imported, Dictionary<string, string> nameOf)
        {
            if (imported == null) return;
            for (int i = 0; i < imported.Count; i++)
            {
                PoseItem it = imported[i];
                if (it == null || it.onWith == null) continue;
                for (int k = 0; k < it.onWith.Count; k++)
                {
                    string now;
                    if (it.onWith[k] != null && nameOf.TryGetValue(it.onWith[k], out now)) it.onWith[k] = now;
                }
            }
        }
    }

    // The playing side.
    public partial class PoseApplier
    {
        readonly List<ItemRT> ruleOrder = new List<ItemRT>();   // items with a working rule, conditions first
        readonly Dictionary<PoseItem, string> ruleProblems = new Dictionary<PoseItem, string>();

        // Finds each rule's items by name. After a bind, and whenever rules or names change. A rule
        // that names itself, a missing item or a circle stays off.
        public void ResolveRules()
        {
            ruleOrder.Clear();
            ruleProblems.Clear();
            List<ItemRT> todo = null;
            for (int i = 0; i < items.Count; i++)
            {
                ItemRT rt = items[i];
                rt.conds = null;
                PoseItem it = rt.item;
                if (!it.HasRule() || (it.playOnce && it.type == "animation")) continue;
                List<ItemRT> found = new List<ItemRT>();
                string bad = null;
                for (int k = 0; k < it.onWith.Count && bad == null; k++)
                {
                    string nm = it.onWith[k];
                    if (string.IsNullOrEmpty(nm)) continue;
                    if (nm == it.name) { bad = "Stays off by itself: it is one of its own items."; break; }
                    ItemRT c = null;
                    for (int j = 0; j < items.Count && c == null; j++)
                        if (items[j] != rt && items[j].item.name == nm) c = items[j];
                    if (c == null) bad = "Stays off by itself: '" + nm + "' is not in the list.";
                    else if (!found.Contains(c)) found.Add(c);
                }
                if (bad == null && found.Count == 0) continue;
                if (bad != null) { ruleProblems[it] = bad; continue; }
                rt.conds = found;
                if (todo == null) todo = new List<ItemRT>();
                todo.Add(rt);
            }
            if (todo != null)
            {
                for (int i = todo.Count - 1; i >= 0; i--)
                {
                    if (!RuleReaches(todo[i], todo[i], new HashSet<ItemRT>())) continue;
                    ruleProblems[todo[i].item] = "Stays off by itself: its items wait for each other in a circle.";
                }
                for (int i = todo.Count - 1; i >= 0; i--)
                    if (ruleProblems.ContainsKey(todo[i].item)) { todo[i].conds = null; todo.RemoveAt(i); }
                while (todo.Count > 0)
                {
                    int at = todo.FindIndex(delegate(ItemRT r) { return !r.conds.Exists(delegate(ItemRT c) { return todo.Contains(c); }); });
                    if (at < 0) break;      // not reachable, circles are out
                    ruleOrder.Add(todo[at]);
                    todo.RemoveAt(at);
                }
            }
            for (int i = 0; i < items.Count; i++)
                if (items[i].conds == null) items[i].rule = 0f;
            foreach (KeyValuePair<PoseItem, string> p in ruleProblems)
                if (ruleWarned.Add(p.Key.name + "|" + p.Value)) Debug.LogWarning("[PoseStudio] '" + p.Key.name + "' turn on with: " + p.Value);
        }

        readonly HashSet<string> ruleWarned = new HashSet<string>();

        static bool RuleReaches(ItemRT from, ItemRT goal, HashSet<ItemRT> seen)
        {
            if (from.conds == null) return false;
            for (int i = 0; i < from.conds.Count; i++)
            {
                if (from.conds[i] == goal) return true;
                if (seen.Add(from.conds[i]) && RuleReaches(from.conds[i], goal, seen)) return true;
            }
            return false;
        }

        // What the rule gives this frame, from the strengths its items have this frame.
        static float RuleValue(ItemRT rt)
        {
            bool mul = rt.item.RuleMultiplies();
            float v = 1f;
            for (int i = 0; i < rt.conds.Count; i++)
            {
                float a = Mathf.Clamp01(rt.conds[i].amount);
                v = mul ? v * a : Mathf.Min(v, a);
            }
            return v;
        }

        // Items with a rule come after everything they look at.
        void ApplyRules(float dt)
        {
            for (int i = 0; i < ruleOrder.Count; i++)
            {
                ItemRT rt = ruleOrder[i];
                float was = Mathf.Max(rt.env, rt.rule);
                rt.rule = RuleValue(rt);
                if (was <= EPS && rt.rule > EPS && HasIntro(rt.item)) rt.phase = 0f;   // a lead-in starts over
                Advance(rt, dt);
            }
        }

        // 0..1 from the rule alone, whatever the item's own switch says.
        public float RuleStrength(PoseItem it)
        {
            ItemRT rt = RtOf(it);
            return rt != null && rt.conds != null ? rt.rule : 0f;
        }

        public string RuleProblem(PoseItem it)
        {
            string s;
            return it != null && ruleProblems.TryGetValue(it, out s) ? s : "";
        }
    }
}
