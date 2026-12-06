using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoseStudio
{
    // VNyan node graphs switch items through triggers. A Call Trigger node named
    //   PoseStudio:Play:<item name>     on, or back to the start if it is already playing
    //   PoseStudio:On:<item name>       on (left alone if it already is)
    //   PoseStudio:Off:<item name>      off (Stop works too)
    //   PoseStudio:Toggle:<item name>   on if off, off if on, like the item's hotkey
    // works the same as the hotkey: "only one at a time" sets and important meshes apply. The
    // item name can also go in the node's first text field, with the trigger named just
    // "PoseStudio:Play" and so on. "PoseStudio:<item name>" alone means Play.
    // PoseStudio:StopAll fades out every animation, and PoseStudio:OneAnimation:On / Off / Toggle
    // sets the One animation at a time switch.
    public partial class PoseStudioPlugin : VNyanInterface.ITriggerHandler
    {
        public const string TRIGGER_PREFIX = "PoseStudio:";
        readonly object graphLock = new object();
        readonly List<string[]> graphQueue = new List<string[]>();
        // Play while a Play once animation is still running: it runs again afterwards, once per
        // extra Play (a burst of redeems), each after the last has faded out.
        readonly Dictionary<PoseItem, int> replays = new Dictionary<PoseItem, int>();
        const int MAX_REPLAYS = 10;

        void SetupGraphTriggers()
        {
            try
            {
                VNyanInterface.VNyanInterface.VNyanTrigger.registerTriggerListener(this);
                Debug.Log("[PoseStudio] node graph triggers on: " + TRIGGER_PREFIX + "Play:<item name> (also On, Off, Toggle)");
            }
            catch (Exception e) { Debug.LogWarning("[PoseStudio] node graph triggers unavailable: " + e.Message); }
        }

        // VNyan may call this from inside its own graph run: only queue it here, the work happens
        // in Update with the rest of the item switching.
        public void triggerCalled(string triggerName, int value1, int value2, int value3, string text1, string text2, string text3)
        {
            if (string.IsNullOrEmpty(triggerName) || !triggerName.StartsWith(TRIGGER_PREFIX, StringComparison.OrdinalIgnoreCase)) return;
            lock (graphLock)
                if (graphQueue.Count < 64) graphQueue.Add(new[] { triggerName, text1 ?? "" });
        }

        void GraphTriggerTick()
        {
            if (replays.Count > 0) ReplayTick();
            List<string[]> run;
            lock (graphLock)
            {
                if (graphQueue.Count == 0) return;
                run = new List<string[]>(graphQueue);
                graphQueue.Clear();
            }
            foreach (string[] q in run)
            {
                try { RunGraphTrigger(q[0], q[1]); }
                catch (Exception e) { Debug.LogWarning("[PoseStudio] graph trigger '" + q[0] + "' failed: " + e.Message); }
            }
        }

        // Exposed for tests: what a trigger would do, without VNyan.
        public static bool ParseGraphTrigger(string name, string text, out string verb, out string item)
        {
            verb = "play"; item = "";
            if (string.IsNullOrEmpty(name) || !name.StartsWith(TRIGGER_PREFIX, StringComparison.OrdinalIgnoreCase)) return false;
            string rest = name.Substring(TRIGGER_PREFIX.Length).Trim();
            int c = rest.IndexOf(':');
            string head = (c >= 0 ? rest.Substring(0, c) : rest).Trim().ToLowerInvariant();
            if (head == "play" || head == "on" || head == "off" || head == "stop" || head == "toggle")
            {
                verb = head == "stop" ? "off" : head;
                item = c >= 0 ? rest.Substring(c + 1).Trim() : "";
            }
            else item = rest;
            if (item.Length == 0) item = (text ?? "").Trim();
            return item.Length > 0;
        }

        void RunGraphTrigger(string name, string text)
        {
            string rest = name.Substring(TRIGGER_PREFIX.Length).Trim();
            string low = rest.Replace(" ", "").ToLowerInvariant();
            if (low == "stopall" || low == "stopallanimations") { StopAllAnimations(" (node graph)"); return; }
            if (low.StartsWith("oneanimation"))
            {
                string arg = low.Length > "oneanimation".Length ? low.Substring("oneanimation".Length).TrimStart(':') : (text ?? "").Trim().ToLowerInvariant();
                bool now = arg == "on" ? true : arg == "off" ? false : !OneAnimationOn();
                SetOneAnimation(now, " (node graph)");
                return;
            }
            string verb, want;
            if (!ParseGraphTrigger(name, text, out verb, out want))
            {
                Debug.LogWarning("[PoseStudio] graph trigger '" + name + "' names no item (put it after the second colon or in the first text field)");
                return;
            }
            PoseItem it = ItemNamed(want);
            if (it == null)
            {
                Debug.LogWarning("[PoseStudio] graph trigger '" + name + "': no item named '" + want + "'");
                SetStatus("node graph asked for '" + want + "', but no item has that name");
                return;
            }
            bool on = verb == "off" ? false : verb == "toggle" ? !it.active : true;
            if (!on) replays.Remove(it);
            if (verb == "play" && it.active)
            {
                if (!it.playOnce || it.type != "animation") return;   // a loop or a toggle is already on
                int n;
                replays.TryGetValue(it, out n);
                if (n < MAX_REPLAYS) replays[it] = n + 1;
                SetStatus("'" + it.name + "' plays again after this run (" + replays[it] + " waiting)");
                return;
            }
            if (it.active == on) return;
            GraphSwitch(it, on);
        }

        void GraphSwitch(PoseItem it, bool on)
        {
            it.active = on;
            if (it == selectedItem && activeToggle != null)
            {
                suppressCallbacks = true;
                activeToggle.isOn = on;
                suppressCallbacks = false;
            }
            SetStatus((on ? "activated '" : "deactivated '") + it.name + "' (node graph)");
            if (on) SwitchAndSay(it, "activated", " (node graph)");
        }

        void ReplayTick()
        {
            List<PoseItem> keys = new List<PoseItem>(replays.Keys);
            foreach (PoseItem it in keys)
            {
                if (config == null || config.items == null || !config.items.Contains(it)) { replays.Remove(it); continue; }
                if (it.active || applier.GetStrength(it) > 0.02f) continue;   // still running or fading out
                int n = replays[it] - 1;
                if (n <= 0) replays.Remove(it); else replays[it] = n;
                GraphSwitch(it, true);
            }
        }

        PoseItem ItemNamed(string name)
        {
            if (config == null || config.items == null) return null;
            foreach (PoseItem it in config.items) if (it != null && it.name == name) return it;
            foreach (PoseItem it in config.items)
                if (it != null && it.name != null && string.Equals(it.name.Trim(), name, StringComparison.OrdinalIgnoreCase)) return it;
            return null;
        }
    }
}
