using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // "When turned off, play": an item can name another item that starts when it is switched off,
    // and an animation can play once and then switch itself off. The switching off is noticed
    // once a frame from the items themselves, so every way of switching counts.
    public partial class PoseStudioPlugin
    {
        Dropdown offPlayDropdown;
        Toggle playOnceToggle;
        Toggle followByKeyToggle;
        readonly List<string> offPlayNames = new List<string>();   // row -> name ("" = nothing)

        // ========================= the switching =========================

        // Remembers how things are without starting anything: after a load, or while Pose Studio
        // is off.
        void FollowSync()
        {
            if (config == null || config.items == null) return;
            for (int i = 0; i < config.items.Count; i++)
            {
                PoseItem it = config.items[i];
                if (it != null) it.seenActive = it.active ? 2 : 1;
            }
        }

        // Once a frame, before the poses are applied.
        void FollowTick()
        {
            if (config == null || config.items == null) return;
            List<PoseItem> turnedOn = null, turnedOff = null;
            for (int i = 0; i < config.items.Count; i++)
            {
                PoseItem it = config.items[i];
                if (it == null) continue;
                int now = it.active ? 2 : 1;
                int was = it.seenActive;
                if (was == now) continue;
                it.seenActive = now;
                if (was == 0) continue;                 // just loaded or made
                if (now == 2) { if (turnedOn == null) turnedOn = new List<PoseItem>(); turnedOn.Add(it); }
                else { if (turnedOff == null) turnedOff = new List<PoseItem>(); turnedOff.Add(it); }
            }
            if (turnedOn != null)
                for (int i = 0; i < turnedOn.Count; i++) FollowTurnedOn(turnedOn[i]);
            if (turnedOff != null)
                for (int i = 0; i < turnedOff.Count; i++) FollowTurnedOff(turnedOff[i], turnedOn);
        }

        void FollowTurnedOn(PoseItem it)
        {
            it.followChain = null;                      // switched on from outside: a fresh start
            it.followSwitched = null;
            if (it.playOnce || !string.IsNullOrEmpty(it.offPlay) || PoseApplier.HasIntro(it)) applier.Rewind(it);

            // Back on while its follow-up still plays: the follow-up hands back to it.
            List<PoseItem> outs = null;
            for (int i = 0; i < config.items.Count; i++)
            {
                PoseItem p = config.items[i];
                if (p == null || p == it || !p.active || p.followOf != it) continue;
                FollowQuietOff(p);
                if (outs == null) outs = new List<PoseItem>();
                outs.Add(p);
            }
            it.followOf = null;
            if (outs != null) applier.BeginHandoff(it, outs);
            ImportantTurnedOn(it);
        }

        void FollowTurnedOff(PoseItem it, List<PoseItem> turnedOn)
        {
            List<string> chain = it.followChain;
            List<PoseItem> switched = it.followSwitched;
            PoseItem cameFrom = it.followOf;
            bool ended = it.endedByItself;
            it.endedByItself = false;
            it.followChain = null;
            it.followSwitched = null;
            it.followOf = null;

            if (!SwFollows(it) && StartFollowUp(it, chain, turnedOn)) { it.swReplaced = null; return; }
            List<PoseItem> back = GoBackFrom(it);
            if (back.Count > 0) { SetStatus("'" + it.name + "' is off, back to " + SwNames(back)); return; }

            // A follow-up that played to its end puts back what its start had switched off,
            // unless something else was picked meanwhile.
            if (!ended || cameFrom == null || switched == null) return;
            for (int i = 0; i < switched.Count; i++)
            {
                PoseItem p = switched[i];
                if (p == null || p.active || !config.items.Contains(p) || SwitchPartners(p).Count > 0) continue;
                p.active = true;
                p.seenActive = 2;
                SwSync(p);
                ImportantTurnedOn(p);
            }
        }

        bool StartFollowUp(PoseItem it, List<string> chain, List<PoseItem> turnedOn)
        {
            PoseItem next = FollowTarget(it);
            if (next == null || SwFollows(next) || next.active) return false;
            // Never back to something that led here, so two items cannot keep starting each other.
            if (chain != null && chain.Contains(next.name)) return false;
            List<PoseItem> partners = SwitchPartners(next);
            // Switched off because another pose of a set came on: that pose has the say.
            if (turnedOn != null)
                for (int i = 0; i < turnedOn.Count; i++)
                    if (turnedOn[i].active && partners.Contains(turnedOn[i])) return false;

            next.active = true;
            next.seenActive = 2;
            next.followOf = it;
            next.followChain = chain != null ? new List<string>(chain) : new List<string>();
            next.followChain.Add(it.name);
            SwSync(next);
            applier.Rewind(next);
            List<PoseItem> off = SwitchOthers(next);
            for (int i = 0; i < off.Count; i++) off[i].seenActive = 1;
            next.followSwitched = off.Count > 0 ? off : null;
            List<PoseItem> outs = new List<PoseItem>();
            outs.Add(it);
            applier.BeginHandoff(next, outs);
            applier.BeginSwap(next, outs);
            if (it.followByKey && it.useKeyframes && it.keyframes != null && it.keyframes.Count > 0)
            {
                PoseKeyframe last = it.keyframes[it.keyframes.Count - 1];
                float secs = last != null ? last.seconds / Mathf.Max(0.01f, it.speed) : 0f;
                if (secs > 0.001f) applier.KeyHandoff(next, secs, last.ease);
            }
            SetStatus("'" + it.name + "' is off, playing '" + next.name + "'" + ImpSaid());
            return true;
        }

        // Off without starting its own follow-up.
        void FollowQuietOff(PoseItem p)
        {
            p.active = false;
            p.seenActive = 1;
            p.followOf = null;
            p.followChain = null;
            p.followSwitched = null;
            SwSync(p);
        }

        PoseItem FollowTarget(PoseItem it)
        {
            if (it == null || string.IsNullOrEmpty(it.offPlay) || config == null || config.items == null) return null;
            for (int i = 0; i < config.items.Count; i++)
            {
                PoseItem p = config.items[i];
                if (p != null && p != it && p.name == it.offPlay) return p;
            }
            return null;
        }

        // Animations that reached their end this frame.
        void FollowEnded()
        {
            List<PoseItem> l = applier.Ended;
            for (int i = 0; i < l.Count; i++)
            {
                l[i].active = false;
                l[i].endedByItself = true;
                SwSync(l[i]);
            }
            l.Clear();
        }

        // ========================= renames, removals, import =========================

        void RenameInFollow(string was, string now)
        {
            if (config == null || config.items == null || string.IsNullOrEmpty(was) || was == now
                || string.IsNullOrEmpty(now) || HasItemNamed(was)) return;
            for (int i = 0; i < config.items.Count; i++)
                if (config.items[i] != null && config.items[i].offPlay == was) config.items[i].offPlay = now;
        }

        void ForgetInFollow(string name)
        {
            if (config == null || config.items == null || string.IsNullOrEmpty(name) || HasItemNamed(name)) return;
            for (int i = 0; i < config.items.Count; i++)
                if (config.items[i] != null && config.items[i].offPlay == name) config.items[i].offPlay = "";
        }

        // Imported items that were renamed on the way in keep pointing at each other.
        void FollowImported(List<PoseItem> imported, Dictionary<string, string> nameOf)
        {
            if (imported == null) return;
            for (int i = 0; i < imported.Count; i++)
            {
                string now;
                PoseItem it = imported[i];
                if (it != null && !string.IsNullOrEmpty(it.offPlay) && nameOf.TryGetValue(it.offPlay, out now)) it.offPlay = now;
            }
        }

        // ========================= the window rows =========================

        // Two rows under Fade Time. Runs before the style pass and BuildSections.
        void SetupFollowUI()
        {
            RectTransform fade = FindControl<RectTransform>("Slider_blend");
            RectTransform fadeLbl = FindControl<RectTransform>("Lbl_blend");
            RectTransform waveLbl = FindControl<RectTransform>("Lbl_Wave");
            Text hdr = FindControl<Text>("Hdr_Keyframes");
            if (fade == null || hdr == null || waveDropdown == null || animToggle == null) return;
            RectTransform wave = waveDropdown.transform as RectTransform;
            RectTransform tog = animToggle.transform as RectTransform;
            RectTransform content = fade.parent as RectTransform;
            if (content == null || wave.parent != content || tog.parent != content || hdr.transform.parent != content) return;
            if (!TopLeft(fade) || !TopLeft(wave) || !TopLeft(tog) || !TopLeft(hdr.rectTransform)) return;

            float hd = -hdr.rectTransform.anchoredPosition.y;
            const float ROW1 = 36f, ROW2 = 30f, ROW3 = 30f;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && -r.anchoredPosition.y >= hd - 0.5f)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - ROW1 - ROW2 - ROW3);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + ROW1 + ROW2 + ROW3);

            GameObject dg = (GameObject)Instantiate(wave.gameObject, content, false);
            dg.name = "Dropdown_OffPlay";
            RectTransform dr = dg.GetComponent<RectTransform>();
            float top = hd + 2f;
            float left = tog.anchoredPosition.x;
            float right = wave.anchoredPosition.x + wave.sizeDelta.x;
            float lblW = 96f;
            dr.anchoredPosition = new Vector2(left + lblW, -top);
            dr.sizeDelta = new Vector2(right - left - lblW, wave.sizeDelta.y);
            offPlayDropdown = dg.GetComponent<Dropdown>();
            offPlayDropdown.onValueChanged = new Dropdown.DropdownEvent();
            offPlayDropdown.ClearOptions();

            float size = 12f;
            Text like = fadeLbl != null ? fadeLbl.GetComponent<Text>() : (waveLbl != null ? waveLbl.GetComponent<Text>() : null);
            if (like != null) size = like.fontSize;
            Text l = MakeGrpLabel(content, "Lbl_OffPlay", "When off, play", left, top, lblW - 4f, wave.sizeDelta.y, Mathf.RoundToInt(size),
                TextAnchor.MiddleLeft, FontStyle.Normal);
            if (like != null) { l.font = like.font; l.color = like.color; }

            GameObject tg = (GameObject)Instantiate(tog.gameObject, content, false);
            tg.name = "Toggle_PlayOnce";
            tg.GetComponent<RectTransform>().anchoredPosition = new Vector2(left, -(top + ROW1));
            playOnceToggle = tg.GetComponent<Toggle>();
            playOnceToggle.onValueChanged = new Toggle.ToggleEvent();
            playOnceToggle.isOn = false;
            Text tl = tg.GetComponentInChildren<Text>(true);
            if (tl != null) tl.text = "Play once, then switch off";

            GameObject kg = (GameObject)Instantiate(tog.gameObject, content, false);
            kg.name = "Toggle_FollowByKey";
            kg.GetComponent<RectTransform>().anchoredPosition = new Vector2(left, -(top + ROW1 + ROW2));
            followByKeyToggle = kg.GetComponent<Toggle>();
            followByKeyToggle.onValueChanged = new Toggle.ToggleEvent();
            followByKeyToggle.isOn = false;
            Text kl = kg.GetComponentInChildren<Text>(true);
            if (kl != null) kl.text = "Blend into it over the last key's time";

            offPlayDropdown.onValueChanged.AddListener(OnOffPlayPicked);
            playOnceToggle.onValueChanged.AddListener(OnPlayOnceToggled);
            followByKeyToggle.onValueChanged.AddListener(OnFollowByKeyToggled);
        }

        // Fills the rows from the shown item. Never changes the item.
        void FollowPush()
        {
            if (offPlayDropdown == null || selectedItem == null || config == null || config.items == null) return;
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            offPlayNames.Clear();
            List<string> labels = new List<string>();
            offPlayNames.Add("");
            labels.Add("(nothing)");
            string want = selectedItem.offPlay ?? "";
            int at = 0;
            // animations first, the usual choice
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < config.items.Count; i++)
                {
                    PoseItem p = config.items[i];
                    if (p == null || p == selectedItem || string.IsNullOrEmpty(p.name) || (p.type == "animation") != (pass == 0)
                        || offPlayNames.Contains(p.name)) continue;
                    if (p.name == want) at = offPlayNames.Count;
                    offPlayNames.Add(p.name);
                    labels.Add(ItemLabel(p));
                }
            if (want.Length > 0 && at == 0)
            {
                at = offPlayNames.Count;
                offPlayNames.Add(want);
                labels.Add(want + "  (not in the list)");
            }
            offPlayDropdown.ClearOptions();
            offPlayDropdown.AddOptions(labels);
            offPlayDropdown.value = at;
            offPlayDropdown.RefreshShownValue();
            if (playOnceToggle != null) playOnceToggle.isOn = selectedItem.playOnce;
            if (followByKeyToggle != null) followByKeyToggle.isOn = selectedItem.followByKey;
            suppressCallbacks = was;
        }

        void OnOffPlayPicked(int row)
        {
            if (suppressCallbacks || selectedItem == null || row < 0 || row >= offPlayNames.Count) return;
            selectedItem.offPlay = offPlayNames[row];
            PoseItem t = FollowTarget(selectedItem);
            if (t == null) SetStatus("nothing plays when '" + selectedItem.name + "' is turned off. Save to keep");
            else SetStatus("turning off '" + selectedItem.name + "' plays '" + t.name + "'"
                + (t.type == "animation" && !t.playOnce ? " (it keeps going: tick Play once on it to make it stop)" : "") + ". Save to keep");
        }

        void OnFollowByKeyToggled(bool on)
        {
            if (suppressCallbacks || selectedItem == null) return;
            selectedItem.followByKey = on;
            PoseItem t = FollowTarget(selectedItem);
            string into = t != null ? "'" + t.name + "'" : "its When off, play item";
            float secs = selectedItem.useKeyframes && selectedItem.keyframes != null && selectedItem.keyframes.Count > 0 && selectedItem.keyframes[selectedItem.keyframes.Count - 1] != null
                ? selectedItem.keyframes[selectedItem.keyframes.Count - 1].seconds : 0f;
            if (on && secs <= 0.001f)
                SetStatus("'" + selectedItem.name + "' has no last key time, so " + into + " still uses its own Fade Time. Save to keep");
            else
                SetStatus(on ? "'" + selectedItem.name + "' blends into " + into + " over its last key's time (" + secs.ToString("0.##") + " s). Save to keep"
                             : into + " fades in over its own Fade Time again. Save to keep");
        }

        void OnPlayOnceToggled(bool on)
        {
            if (suppressCallbacks || selectedItem == null) return;
            if (on && selectedItem.type != "animation")
            {
                suppressCallbacks = true;
                playOnceToggle.isOn = false;
                suppressCallbacks = false;
                SetStatus("only an animation can play once");
                return;
            }
            selectedItem.playOnce = on;
            applier.ResolveRules();
            RulePush();
            if (on && selectedItem.active) applier.Rewind(selectedItem);
            SetStatus(on ? "'" + selectedItem.name + "' plays once and then switches off. Save to keep"
                         : "'" + selectedItem.name + "' loops again. Save to keep");
        }
    }

    // The playing side: one-shot animations, and the handoff between an item that was switched
    // off and the one that takes over. The outgoing item stands still in its last pose and gives
    // way exactly as much as the incoming one comes in, so the resting pose never shows between.
    public partial class PoseApplier
    {
        class Handoff
        {
            public ItemRT inRt;
            public float inStart;
            public readonly List<ItemRT> outs = new List<ItemRT>();
            public readonly List<float> outStart = new List<float>();
            public string ease;      // a handover timed by a last key: that key's ease
        }

        readonly List<Handoff> handoffs = new List<Handoff>();
        public readonly List<PoseItem> Ended = new List<PoseItem>();

        // Back to the first key, unless it is still showing partway through: then it carries on
        // from there, so nothing jumps.
        public void Rewind(PoseItem it)
        {
            ItemRT rt = RtOf(it);
            if (rt == null) return;
            if (rt.env <= EPS || rt.ended) rt.phase = 0f;
            rt.held = false;
            rt.ended = false;
        }

        public void BeginHandoff(PoseItem incoming, List<PoseItem> outgoing)
        {
            ItemRT inRt = RtOf(incoming);
            if (inRt == null || outgoing == null) return;
            Handoff h = new Handoff();
            h.inRt = inRt;
            h.inStart = inRt.env;
            for (int i = 0; i < outgoing.Count; i++)
            {
                ItemRT o = RtOf(outgoing[i]);
                if (o == null || o == inRt || o.env <= EPS || h.outs.Contains(o)) continue;
                h.outs.Add(o);
                h.outStart.Add(o.env);
            }
            // The incoming item is nobody's outgoing one any more. A handoff whose own incoming
            // item is now going out passes on what it was still holding.
            for (int s = handoffs.Count - 1; s >= 0; s--)
            {
                Handoff old = handoffs[s];
                int self = old.outs.IndexOf(inRt);
                if (self >= 0) { old.outs.RemoveAt(self); old.outStart.RemoveAt(self); }
                if (old.inRt == inRt || h.outs.Contains(old.inRt))
                {
                    for (int k = 0; k < old.outs.Count; k++)
                        if (!h.outs.Contains(old.outs[k])) { h.outs.Add(old.outs[k]); h.outStart.Add(old.outs[k].env); }
                    handoffs.RemoveAt(s);
                }
            }
            inRt.held = false;
            if (h.outs.Count == 0) return;
            for (int i = 0; i < h.outs.Count; i++) h.outs[i].held = true;
            handoffs.Add(h);
        }

        // After the strengths moved this frame. An item that is switched on again, or whose
        // taker was switched off, goes back to fading by itself.
        void UpdateHandoffs()
        {
            for (int s = handoffs.Count - 1; s >= 0; s--)
            {
                Handoff h = handoffs[s];
                bool dead = !items.Contains(h.inRt) || !h.inRt.item.active;
                float span = 1f - h.inStart;
                float u = span < 0.001f ? 1f : Mathf.Clamp01((h.inRt.env - h.inStart) / span);
                for (int k = h.outs.Count - 1; k >= 0; k--)
                {
                    ItemRT o = h.outs[k];
                    if (!dead && items.Contains(o) && !o.item.active)
                    {
                        o.env = h.outStart[k] * (1f - (h.ease != null ? EaseRemap(h.ease, u) : u));
                        o.held = u < 1f;
                        if (u < 1f) continue;
                    }
                    else o.held = false;
                    h.outs.RemoveAt(k);
                    h.outStart.RemoveAt(k);
                }
                if (h.outs.Count == 0) handoffs.RemoveAt(s);
            }
        }

        // Where a one-shot stops: on its last key. The time after it only leads back to the first.
        static float OnceLength(List<PoseKeyframe> ks, float cycle)
        {
            PoseKeyframe last = ks[ks.Count - 1];
            if (ks.Count < 2) return cycle;
            return Mathf.Max(0f, cycle - (last != null ? Mathf.Max(0f, last.seconds) : 0f));
        }

        // The incoming item of a handover comes in over `seconds` with `ease`, standing on its
        // first key until it is fully in.
        public void KeyHandoff(PoseItem incoming, float seconds, string ease)
        {
            ItemRT rt = RtOf(incoming);
            if (rt == null || seconds <= 0f) return;
            rt.keyFade = seconds;
            rt.keyEase = string.IsNullOrEmpty(ease) ? "linear" : ease;
            rt.waitFirst = true;
            for (int s = 0; s < handoffs.Count; s++)
                if (handoffs[s].inRt == rt) handoffs[s].ease = rt.keyEase;
        }

        void EndOnce(ItemRT rt)
        {
            if (rt.ended) return;
            rt.ended = true;
            if (rt.item.active) Ended.Add(rt.item);
        }

        // A look both items wear stays fully on while they hand over.
        float LookAmount(BlendBind bind)
        {
            if (!bind.rt.held) return bind.rt.amount;
            for (int s = 0; s < handoffs.Count; s++)
            {
                int k = handoffs[s].outs.IndexOf(bind.rt);
                if (k < 0) continue;
                for (int i = 0; i < lookBinds.Count; i++)
                    if (lookBinds[i].rt == handoffs[s].inRt && lookBinds[i].target.shape == bind.target.shape)
                        return handoffs[s].outStart[k];
            }
            return bind.rt.amount;
        }

        // Strength of an IK pin. While items hand over a limb, the outgoing pin keeps full hold
        // under the incoming one, or both would let go halfway.
        float PinAmount(IKBind ib)
        {
            float a = ib.rt.amount * Mathf.Clamp01(ib.goal.weight);
            if (!ib.rt.held) return a;
            for (int s = 0; s < handoffs.Count; s++)
            {
                Handoff h = handoffs[s];
                int k = h.outs.IndexOf(ib.rt);
                if (k < 0) continue;
                for (int i = 0; i < ikBinds.Count; i++)
                {
                    IKBind o = ikBinds[i];
                    if (o.rt == h.inRt && o.end == ib.end && o.goal.weight > 0.999f)
                        return h.outStart[k] * Mathf.Clamp01(ib.goal.weight);
                }
            }
            return a;
        }
    }
}
