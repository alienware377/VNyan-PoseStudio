using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PoseStudio
{
    // A list of poses of which only one stays on, like outfits or hair styles. Turning one on
    // turns the others in its sets off. A pose can be in several sets; sets only decide what
    // gets switched off, they never change how a pose plays. Saved with the config by pose name.
    public class PoseSwitchSet
    {
        public string name = "only one";
        public List<string> members = new List<string>();
        // Switching the pose that is on off brings back the one it replaced, so an outfit set
        // never ends up with nothing on. Only written to the file when turned off.
        public bool goBack = true;
        public bool ShouldSerializegoBack() { return !goBack; }
    }

    // The switching itself: finds what a pose that was just turned on has to turn off, and keeps
    // the sets right when poses are renamed, removed, exported or imported.
    public partial class PoseStudioPlugin
    {
        // ========================= lookups =========================

        List<PoseSwitchSet> SwitchSets()
        {
            if (config == null) return new List<PoseSwitchSet>();
            if (config.switchSets == null) config.switchSets = new List<PoseSwitchSet>();
            List<PoseSwitchSet> l = config.switchSets;
            for (int i = l.Count - 1; i >= 0; i--)
            {
                if (l[i] == null) l.RemoveAt(i);
                else if (l[i].members == null) l[i].members = new List<string>();
            }
            return l;
        }

        static int SwIndexIn(PoseSwitchSet s, string name)
        {
            if (s == null || s.members == null || name == null) return -1;
            return s.members.IndexOf(name);
        }

        static bool InSwitchSet(PoseSwitchSet s, PoseItem it)
        {
            return it != null && SwIndexIn(s, it.name) >= 0;
        }

        static void SwSetMember(PoseSwitchSet s, PoseItem it, bool on)
        {
            if (s == null || it == null || string.IsNullOrEmpty(it.name)) return;
            if (s.members == null) s.members = new List<string>();
            int i = SwIndexIn(s, it.name);
            if (on && i < 0) s.members.Add(it.name);
            else if (!on && i >= 0) s.members.RemoveAt(i);
        }

        List<PoseItem> SwMembersOf(PoseSwitchSet s)
        {
            List<PoseItem> res = new List<PoseItem>();
            if (s == null || config == null || config.items == null) return res;
            for (int i = 0; i < config.items.Count; i++)
                if (InSwitchSet(s, config.items[i])) res.Add(config.items[i]);
            return res;
        }

        // A pose that also moves bones, meshes or shapes. Switching it off fades those out too.
        static bool SwHasExtras(PoseItem it)
        {
            if (it == null) return false;
            return (it.bones != null && it.bones.Count > 0)
                || (it.meshes != null && it.meshes.Count > 0)
                || (it.blendshapes != null && it.blendshapes.Count > 0)
                || (it.ikGoals != null && it.ikGoals.Count > 0);
        }

        bool SwFollows(PoseItem it)
        {
            return applier != null && applier.FollowsBlendshape(it);
        }

        // ========================= switching =========================

        // The poses that are on and share a set with `it`. A pose that follows a blendshape is
        // never switched, its on/off box does nothing.
        List<PoseItem> SwitchPartners(PoseItem it)
        {
            List<PoseItem> res = new List<PoseItem>();
            if (it == null || config == null || config.items == null || config.switchSets == null
                || string.IsNullOrEmpty(it.name) || SwFollows(it)) return res;
            List<PoseSwitchSet> sets = SwitchSets();
            for (int s = 0; s < sets.Count; s++)
            {
                if (SwIndexIn(sets[s], it.name) < 0) continue;
                for (int i = 0; i < config.items.Count; i++)
                {
                    PoseItem p = config.items[i];
                    if (p == null || ReferenceEquals(p, it) || !p.active || p.name == it.name) continue;
                    if (SwIndexIn(sets[s], p.name) < 0 || res.Contains(p) || SwFollows(p)) continue;
                    res.Add(p);
                }
            }
            return res;
        }

        // `it` was just turned on, by any route. Turns off what shares a set with it, and tells
        // the applier so the meshes change hands in one frame. Returns what was switched off.
        // An animation with important meshes also turns off the toggles that hide them (see
        // PoseImportant.cs); that is kept apart, so what the sets switched off is all this returns.
        List<PoseItem> SwitchOthers(PoseItem it)
        {
            List<PoseItem> off = SwitchPartners(it);
            RememberReplaced(it, off);
            // One animation at a time: the other animations hand over to this one. They do not
            // start their own When off, play items, this one is taking over.
            List<PoseItem> anims = OneAnimPartners(it, off);
            for (int i = 0; i < anims.Count; i++) { off.Add(anims[i]); anims[i].seenActive = 1; }
            if (off.Count > 0)
            {
                for (int i = 0; i < off.Count; i++)
                {
                    off[i].active = false;
                    SwSync(off[i]);
                }
                applier.BeginSwap(it, off);
                if (anims.Count > 0) applier.BeginHandoff(it, anims);
                RefreshSwitchUI();
            }
            ImportantOthers(it, off);
            return off;
        }

        // ========================= going back =========================

        // Whether a and b share a set that brings back the replaced pose.
        bool SwGoBackTogether(PoseItem a, PoseItem b)
        {
            if (a == null || b == null || config == null || config.switchSets == null) return false;
            List<PoseSwitchSet> sets = SwitchSets();
            for (int s = 0; s < sets.Count; s++)
                if (sets[s].goBack && SwIndexIn(sets[s], a.name) >= 0 && SwIndexIn(sets[s], b.name) >= 0) return true;
            return false;
        }

        // `it` came on and switched `off` off: those are what it goes back to later.
        void RememberReplaced(PoseItem it, List<PoseItem> off)
        {
            List<string> back = null;
            for (int i = 0; i < off.Count; i++)
            {
                if (!SwGoBackTogether(it, off[i]) || string.IsNullOrEmpty(off[i].name)) continue;
                if (back == null) back = new List<string>();
                if (!back.Contains(off[i].name)) back.Add(off[i].name);
            }
            if (back != null) it.replaced = back;
        }

        // `it` was switched off, by any route, and nothing of its sets came on instead: the
        // poses it replaced come back. Returns what came back.
        List<PoseItem> GoBackFrom(PoseItem it)
        {
            List<string> was = it.replaced;
            List<PoseItem> back = new List<PoseItem>();
            if (was == null || config == null || config.items == null || SwFollows(it)) return back;
            // Something of its sets is on: it was switched off by that one, which has the say.
            // It keeps its own history, so going back later can reach past it.
            if (SwitchPartners(it).Count > 0) return back;
            it.replaced = null;
            for (int i = 0; i < was.Count; i++)
            {
                PoseItem p = SwItemNamed(was[i]);
                if (p == null || p == it || p.active || SwFollows(p) || !SwGoBackTogether(it, p)) continue;
                if (SwitchPartners(p).Count > 0) continue;
                p.active = true;
                p.seenActive = 2;
                // Going back must not bounce forward again when this one is switched off.
                if (p.replaced != null) p.replaced.Remove(it.name);
                SwSync(p);
                ImportantTurnedOn(p);
                back.Add(p);
            }
            if (back.Count > 0)
            {
                List<PoseItem> outs = new List<PoseItem>();
                outs.Add(it);
                for (int i = 0; i < back.Count; i++) applier.BeginSwap(back[i], outs);
                RefreshSwitchUI();
            }
            return back;
        }

        PoseItem SwItemNamed(string name)
        {
            if (string.IsNullOrEmpty(name) || config == null || config.items == null) return null;
            for (int i = 0; i < config.items.Count; i++)
                if (config.items[i] != null && config.items[i].name == name) return config.items[i];
            return null;
        }

        // Same as SwitchOthers, plus the status line.
        void SwitchAndSay(PoseItem it, string verb, string tail)
        {
            List<PoseItem> off = SwitchOthers(it);
            if (off.Count == 0 && !ImpAnything()) return;
            List<PoseItem> all = off;
            if (impOff.Count > 0)
            {
                all = new List<PoseItem>(off);
                all.AddRange(impOff);
            }
            bool extras = false;
            for (int i = 0; i < all.Count; i++) if (SwHasExtras(all[i])) extras = true;
            SetStatus(verb + " '" + it.name + "'" + tail + (all.Count > 0 ? ", turned off " + SwNames(all) : "")
                + (extras ? " (and what it moves)" : "") + ImpStuckSaid());
        }

        static string SwNames(List<PoseItem> l)
        {
            StringBuilder sb = new StringBuilder();
            int shown = Math.Min(l.Count, l.Count > 3 ? 2 : 3);
            for (int i = 0; i < shown; i++)
            {
                if (i > 0) sb.Append(i == l.Count - 1 ? " and " : ", ");
                sb.Append("'").Append(l[i].name).Append("'");
            }
            if (l.Count > shown) sb.Append(" and ").Append(l.Count - shown).Append(" more");
            return sb.ToString();
        }

        // A pose was flipped by code: its on/off box and the idle bookkeeping follow, as they do
        // when the box is clicked.
        void SwSync(PoseItem p)
        {
            if (p == null) return;
            if (p.idleAnim) { idleAutoOn = false; idleSuppressed = !p.active; }
            if (ReferenceEquals(p, selectedItem) && activeToggle != null)
            {
                bool was = suppressCallbacks;
                suppressCallbacks = true;
                activeToggle.isOn = p.active;
                suppressCallbacks = was;
            }
        }

        // ========================= renames, removals =========================

        // Called after a pose is removed. A second pose with the same name keeps its place.
        void ForgetInSets(string name)
        {
            if (config == null || config.switchSets == null || HasItemNamed(name)) return;
            for (int s = 0; s < config.switchSets.Count; s++)
            {
                PoseSwitchSet set = config.switchSets[s];
                if (set != null && set.members != null) set.members.RemoveAll(delegate(string m) { return m == name; });
            }
            RefreshSwitchUI();
        }

        // Called after a pose is renamed, so it stays in its sets.
        void RenameInSets(string was, string now)
        {
            if (config == null || config.switchSets == null || was == now || string.IsNullOrEmpty(now)) return;
            bool keepOld = HasItemNamed(was);
            if (!keepOld && config.items != null)
                for (int i = 0; i < config.items.Count; i++)
                {
                    List<string> r = config.items[i] != null ? config.items[i].replaced : null;
                    if (r == null) continue;
                    for (int k = 0; k < r.Count; k++) if (r[k] == was) r[k] = now;
                }
            for (int s = 0; s < config.switchSets.Count; s++)
            {
                PoseSwitchSet set = config.switchSets[s];
                int i = SwIndexIn(set, was);
                if (i < 0) continue;
                bool have = SwIndexIn(set, now) >= 0;
                if (keepOld) { if (!have) set.members.Add(now); }
                else if (have) set.members.RemoveAt(i);
                else set.members[i] = now;
            }
        }

        // ========================= export / import =========================

        List<PoseSwitchSet> pendingSwitchSets;

        // The sets that hold an exported pose, with just those members. Empty when there are none,
        // so the file has no new key.
        List<PoseSwitchSet> SwitchSetsForExport(List<PoseItem> items)
        {
            List<PoseSwitchSet> res = new List<PoseSwitchSet>();
            if (config == null || config.switchSets == null) return res;
            List<PoseSwitchSet> sets = SwitchSets();
            for (int s = 0; s < sets.Count; s++)
            {
                PoseSwitchSet copy = new PoseSwitchSet();
                copy.name = sets[s].name;
                for (int i = 0; i < items.Count; i++)
                    if (InSwitchSet(sets[s], items[i])) SwSetMember(copy, items[i], true);
                if (copy.members.Count > 0) res.Add(copy);
            }
            return res;
        }

        // Puts imported poses into the sets they came with, making a set that is missing.
        // nameOf: name in the file -> name it got here (only the poses that were brought in).
        int MergeImportedSwitchSets(Dictionary<string, string> nameOf)
        {
            int made = 0;
            List<PoseSwitchSet> incoming = pendingSwitchSets;
            pendingSwitchSets = null;
            if (incoming == null) return 0;
            for (int g = 0; g < incoming.Count; g++)
            {
                PoseSwitchSet src = incoming[g];
                if (src == null || src.members == null || string.IsNullOrEmpty(src.name)) continue;
                PoseSwitchSet dst = null;
                for (int m = 0; m < src.members.Count; m++)
                {
                    string now;
                    if (src.members[m] == null || !nameOf.TryGetValue(src.members[m], out now)) continue;
                    if (dst == null)
                    {
                        List<PoseSwitchSet> sets = SwitchSets();
                        for (int i = 0; i < sets.Count && dst == null; i++)
                            if (string.Equals(sets[i].name, src.name, StringComparison.OrdinalIgnoreCase)) dst = sets[i];
                        if (dst == null) { dst = new PoseSwitchSet(); dst.name = src.name; sets.Add(dst); made++; }
                    }
                    if (SwIndexIn(dst, now) < 0) dst.members.Add(now);
                }
            }
            RefreshSwitchUI();
            return made;
        }

        // ========================= suggestions =========================

        // Looks for poses that behave like outfits: each hides a big share of the meshes that
        // any pose hides, and two of them hide mostly the same ones. Small poses (a bow off, a
        // shirt off) never qualify, and nothing is changed here: the person picks what to keep.
        // Poses whose hide lists do not overlap (two hair styles that hide each other's hair)
        // cannot be told from a pair of small toggles, so those sets are made by hand.
        List<List<PoseItem>> SwitchSuggestions()
        {
            List<List<PoseItem>> res = new List<List<PoseItem>>();
            if (config == null || config.items == null) return res;

            HashSet<string> universe = new HashSet<string>();
            List<PoseItem> cand = new List<PoseItem>();
            List<HashSet<string>> hides = new List<HashSet<string>>();
            for (int i = 0; i < config.items.Count; i++)
            {
                PoseItem it = config.items[i];
                if (it == null || string.IsNullOrEmpty(it.name) || it.hideMeshes == null || it.hideMeshes.Count == 0) continue;
                if (SwFollows(it)) continue;
                HashSet<string> h = new HashSet<string>();
                for (int k = 0; k < it.hideMeshes.Count; k++)
                    if (!string.IsNullOrEmpty(it.hideMeshes[k])) h.Add(it.hideMeshes[k].ToLowerInvariant());
                if (h.Count == 0) continue;
                universe.UnionWith(h);
                cand.Add(it);
                hides.Add(h);
            }

            // Only the big ones: at least a quarter of everything any pose hides, and 3 or more.
            List<int> big = new List<int>();
            for (int i = 0; i < cand.Count; i++)
                if (hides[i].Count >= 3 && hides[i].Count * 4 >= universe.Count) big.Add(i);

            // Two big poses are linked when they hide mostly the same meshes (a third or more
            // of the smaller list is shared). Linked groups are the suggestions.
            int[] comp = new int[cand.Count];
            for (int i = 0; i < comp.Length; i++) comp[i] = i;
            for (int a = 0; a < big.Count; a++)
                for (int b = a + 1; b < big.Count; b++)
                {
                    HashSet<string> x = hides[big[a]], y = hides[big[b]];
                    int shared = 0;
                    foreach (string m in x) if (y.Contains(m)) shared++;
                    if (shared * 3 < Math.Min(x.Count, y.Count)) continue;
                    int ca = comp[big[a]], cb = comp[big[b]];
                    if (ca == cb) continue;
                    for (int i = 0; i < comp.Length; i++) if (comp[i] == cb) comp[i] = ca;
                }
            for (int c = 0; c < cand.Count; c++)
            {
                List<PoseItem> grp = new List<PoseItem>();
                for (int a = 0; a < big.Count; a++)
                    if (comp[big[a]] == c) grp.Add(cand[big[a]]);
                if (grp.Count < 2) continue;
                if (SwAlreadyASet(grp)) continue;
                res.Add(grp);
            }
            return res;
        }

        bool SwAlreadyASet(List<PoseItem> grp)
        {
            List<PoseSwitchSet> sets = SwitchSets();
            for (int s = 0; s < sets.Count; s++)
            {
                bool all = true;
                for (int i = 0; i < grp.Count && all; i++) if (!InSwitchSet(sets[s], grp[i])) all = false;
                if (all) return true;
            }
            return false;
        }

        bool SwNameTaken(string name, PoseSwitchSet except)
        {
            List<PoseSwitchSet> sets = SwitchSets();
            for (int i = 0; i < sets.Count; i++)
                if (sets[i] != except && string.Equals(sets[i].name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        string UniqueSwitchName(string baseName)
        {
            int k = SwitchSets().Count + 1;
            string n = baseName + " " + k;
            while (SwNameTaken(n, null) && k < 1000) n = baseName + " " + (++k);
            return n;
        }
    }

    // The part of the applier that makes a switch look right. A mesh hides while an item that
    // lists it is above half strength, so when one outfit fades out and another fades in, the
    // two cross that line at slightly different frames and the avatar can be bare or in both for
    // a moment. During a switch the items that went off keep their meshes hidden until the item
    // that came on starts hiding its own, and both change in the same frame.
    public partial class PoseApplier
    {
        class HideSwap
        {
            public ItemRT inRt;
            public readonly List<ItemRT> outs = new List<ItemRT>();
            public readonly List<bool> hadHide = new List<bool>();
            public bool crossed;
        }

        readonly List<HideSwap> swaps = new List<HideSwap>();

        ItemRT RtOf(PoseItem it)
        {
            for (int i = 0; i < items.Count; i++) if (items[i].item == it) return items[i];
            return null;
        }

        // `incoming` was just turned on and `outgoing` just turned off, in this frame.
        public void BeginSwap(PoseItem incoming, List<PoseItem> outgoing)
        {
            ItemRT inRt = RtOf(incoming);
            if (inRt == null || outgoing == null) return;
            HideSwap sw = new HideSwap();
            sw.inRt = inRt;
            for (int i = 0; i < outgoing.Count; i++)
            {
                ItemRT o = RtOf(outgoing[i]);
                if (o == null || o == inRt || sw.outs.Contains(o)) continue;
                sw.outs.Add(o);
                sw.hadHide.Add(HideOn(o));
            }
            // A switch still running: the item that just came on is no longer held off by it, and
            // when its own incoming item was just switched off, the new switch takes over its work.
            for (int s = swaps.Count - 1; s >= 0; s--)
            {
                HideSwap old = swaps[s];
                int self = old.outs.IndexOf(inRt);
                if (self >= 0) { old.outs.RemoveAt(self); old.hadHide.RemoveAt(self); }
                if (old.inRt != inRt && !sw.outs.Contains(old.inRt)) continue;
                for (int k = 0; k < old.outs.Count; k++)
                    if (!sw.outs.Contains(old.outs[k])) { sw.outs.Add(old.outs[k]); sw.hadHide.Add(old.hadHide[k]); }
                swaps.RemoveAt(s);
            }
            if (sw.outs.Count > 0) swaps.Add(sw);
        }

        // Whether this item's meshes are hidden this frame.
        bool HideOn(ItemRT rt)
        {
            for (int s = 0; s < swaps.Count; s++)
            {
                HideSwap sw = swaps[s];
                int k = sw.outs.IndexOf(rt);
                if (k < 0) continue;
                if (rt.rule > 0.5f) return true;        // still on through its rule
                if (sw.crossed) return false;
                return sw.hadHide[k] || rt.amount > 0.5f;
            }
            return rt.amount > 0.5f;
        }

        // Once per frame, after the strengths moved and before the meshes are decided.
        void UpdateSwaps()
        {
            for (int s = swaps.Count - 1; s >= 0; s--)
            {
                HideSwap sw = swaps[s];
                if (sw.inRt == null || !items.Contains(sw.inRt) || !sw.inRt.item.active) { swaps.RemoveAt(s); continue; }
                for (int k = sw.outs.Count - 1; k >= 0; k--)
                    if (!items.Contains(sw.outs[k]) || sw.outs[k].item.active || (sw.crossed && sw.outs[k].rule > 0.5f)) { sw.outs.RemoveAt(k); sw.hadHide.RemoveAt(k); }
                if (!sw.crossed && sw.inRt.amount > 0.5f) sw.crossed = true;
                bool done = sw.outs.Count == 0;
                if (sw.crossed && !done)
                {
                    done = true;
                    for (int k = 0; k < sw.outs.Count; k++) if (sw.outs[k].amount > 0.5f) { done = false; break; }
                }
                if (done) swaps.RemoveAt(s);
            }
        }
    }
}
