using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // The line to the Material Studio plugin. Material Studio owns the materials: it records
    // looks, and plays them on the avatar without letting them leak into its saved edits. Pose
    // Studio only says which looks are on and how strongly. Found by reflection, so Pose Studio
    // works the same without it.
    public static class MaterialLooks
    {
        const string OWNER = "Pose Studio";

        static Action<string, string[], float[], int[], int> setLooks;
        static Func<string[]> lookNames;
        static Func<int> version;
        static Action showLooks;
        static bool installed;       // Material Studio is there, maybe an older one
        static float nextTry;

        // What Material Studio was last told, so it only hears about changes.
        static readonly List<string> sentNames = new List<string>();
        static readonly List<float> sentWeights = new List<float>();
        static readonly List<int> sentLayers = new List<int>();
        static bool sentValid;

        static void Find()
        {
            if (setLooks != null || Time.unscaledTime < nextTry) return;
            nextTry = Time.unscaledTime + 3f;
            try
            {
                Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].GetName().Name != "MaterialStudio") continue;
                    Type t = all[i].GetType("MaterialStudio.MaterialStudioPlugin", false);
                    if (t == null) continue;
                    installed = true;
                    BindingFlags f = BindingFlags.Public | BindingFlags.Static;
                    MethodInfo ms = t.GetMethod("SetLooks", f, null,
                        new Type[] { typeof(string), typeof(string[]), typeof(float[]), typeof(int[]), typeof(int) }, null);
                    MethodInfo mn = t.GetMethod("LookNames", f, null, Type.EmptyTypes, null);
                    MethodInfo mv = t.GetMethod("LooksVersion", f, null, Type.EmptyTypes, null);
                    MethodInfo mo = t.GetMethod("ShowLooks", f, null, Type.EmptyTypes, null);
                    if (ms == null || mn == null || mv == null || mo == null) continue;
                    lookNames = (Func<string[]>)Delegate.CreateDelegate(typeof(Func<string[]>), mn);
                    version = (Func<int>)Delegate.CreateDelegate(typeof(Func<int>), mv);
                    showLooks = (Action)Delegate.CreateDelegate(typeof(Action), mo);
                    setLooks = (Action<string, string[], float[], int[], int>)Delegate.CreateDelegate(
                        typeof(Action<string, string[], float[], int[], int>), ms);
                    Debug.Log("[PoseStudio] Material Studio looks connected");
                    return;
                }
            }
            catch (Exception e) { Debug.LogWarning("[PoseStudio] Material Studio looks: " + e.Message); }
        }

        public static bool Ready
        {
            get { Find(); return setLooks != null && version() >= 0; }
        }

        // Why looks cannot be used right now, in words for the picker ("" when they can).
        public static string Problem()
        {
            if (Ready) return "";
            if (setLooks != null) return "Material Studio is still starting";
            return installed ? "this Material Studio is too old for looks, update it"
                             : "needs the Material Studio plugin";
        }

        public static string[] Names()
        {
            if (!Ready) return new string[0];
            try { return lookNames(); }
            catch (Exception e) { Debug.LogWarning("[PoseStudio] reading looks: " + e.Message); return new string[0]; }
        }

        public static void Show()
        {
            if (!Ready) return;
            try { showLooks(); }
            catch (Exception e) { Debug.LogWarning("[PoseStudio] opening Material Studio: " + e.Message); }
        }

        public static void Send(string[] names, float[] weights, int[] layers, int count)
        {
            if (sentValid && sentNames.Count == count)
            {
                bool same = true;
                for (int i = 0; i < count && same; i++)
                    same = sentNames[i] == names[i] && sentLayers[i] == layers[i]
                           && Mathf.Abs(sentWeights[i] - weights[i]) < 0.0002f
                           && (weights[i] < 1f || sentWeights[i] >= 1f);
                if (same) return;
            }
            if (count == 0 && sentNames.Count == 0) return;      // never sent any
            if (!Ready) return;                                  // try again next frame
            try { setLooks(OWNER, names, weights, layers, count); }
            catch (Exception e) { Debug.LogWarning("[PoseStudio] sending looks: " + e.Message); }
            sentNames.Clear(); sentWeights.Clear(); sentLayers.Clear();
            for (int i = 0; i < count; i++) { sentNames.Add(names[i]); sentWeights.Add(weights[i]); sentLayers.Add(layers[i]); }
            sentValid = true;
        }

        static readonly string[] none = new string[0];
        public static void Clear() { Send(none, null, null, 0); }
    }

    public partial class PoseStudioPlugin
    {
        bool looksExpanded = true;

        // A "+ Material Look" button of its own under Add / Remove blendshape. Runs before
        // BuildSections, like the Groups rows, so the new row belongs to the same foldout.
        void SetupLooksUI()
        {
            RectTransform add = FindControl<RectTransform>("Button_AddBlend");
            RectTransform rem = FindControl<RectTransform>("Button_RemoveBlend");
            if (add == null || rem == null || rem.parent != add.parent || !TopLeft(add) || !TopLeft(rem)) return;
            RectTransform content = add.parent as RectTransform;
            Text hdr = null;        // the header this row sits under
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r == null || !r.name.StartsWith("Hdr_") || r.anchoredPosition.y <= add.anchoredPosition.y) continue;
                Text t = r.GetComponent<Text>();
                if (t != null && (hdr == null || r.anchoredPosition.y < hdr.rectTransform.anchoredPosition.y)) hdr = t;
            }
            if (hdr != null) hdr.text = "Blendshapes & Materials";
            float below = Mathf.Max(-add.anchoredPosition.y + add.sizeDelta.y, -rem.anchoredPosition.y + rem.sizeDelta.y);
            const float BLOCK = 30f;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && -r.anchoredPosition.y >= below - 3f)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - BLOCK);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + BLOCK);
            float x0 = Mathf.Min(add.anchoredPosition.x, rem.anchoredPosition.x);
            float x1 = Mathf.Max(add.anchoredPosition.x + add.sizeDelta.x, rem.anchoredPosition.x + rem.sizeDelta.x);
            MakeGrpButton(content, "Button_AddLook", "+ Material Look...", x0, below + 4f, x1 - x0, 26f, OnAddLookClicked);
        }

        void OnAddLookClicked()
        {
            if (selectedItem == null) { SetStatus("select or create an item first"); return; }
            looksExpanded = true;
            OpenBrowser("look");
        }

        // The looks Material Studio has for this avatar: the whole list in the look picker, a
        // foldout at the top of the blendshape picker.
        void BuildLookRows(ref float y)
        {
            bool own = browserMode == "look";
            string problem = MaterialLooks.Problem();
            string[] names = problem.Length == 0 ? MaterialLooks.Names() : new string[0];
            if (!own && names.Length == 0) return;

            if (!own)
            {
                GameObject row = NewRow("Looks", y);
                MakeRuntimeButton(row.transform, looksExpanded ? "-" : "+", 0f, 0f, INDENT + 2f, ROW_H,
                    new Color(0.35f, 0.28f, 0.20f, 1f), Color.white, 13,
                    delegate { looksExpanded = !looksExpanded; RebuildTree(); });
                MakeRuntimeButton(row.transform, "Material Studio Looks  (" + names.Length + ")", INDENT + 4f, 0f, 1000f, ROW_H,
                    new Color(0f, 0f, 0f, 0f), new Color(1f, 0.85f, 0.6f, 1f), 13,
                    delegate { looksExpanded = !looksExpanded; RebuildTree(); });
                y += ROW_H;
                if (!looksExpanded) return;
            }
            float x = own ? 4f : INDENT + 18f;
            for (int i = 0; i < names.Length; i++)
            {
                string cap = names[i];
                GameObject row = NewRow("Look_" + cap, y);
                MakeRuntimeButton(row.transform, cap, x, 0f, 1000f, ROW_H,
                    new Color(0f, 0f, 0f, 0f), new Color(1f, 0.9f, 0.75f, 1f), 12,
                    delegate { OnLookPicked(cap); });
                y += ROW_H;
            }
            if (!own) return;
            if (problem.Length == 0)
            {
                GameObject row = NewRow("OpenMaterialStudio", y);
                MakeRuntimeButton(row.transform, names.Length == 0 ? "Open Material Studio to record a look" : "Open Material Studio to record another...",
                    4f, 2f, 320f, ROW_H - 2f, new Color(0.25f, 0.30f, 0.40f, 1f), Color.white, 12,
                    delegate { MaterialLooks.Show(); CloseBrowser(); });
                y += ROW_H + 2f;
            }
            SetBrowserStatus(problem.Length > 0 ? "material looks: " + problem
                : names.Length == 0 ? "no looks for this avatar yet" : "click a look to add it");
        }

        void OnLookPicked(string look)
        {
            if (string.IsNullOrEmpty(look) || selectedItem == null) return;
            if (selectedItem.blendshapes == null) selectedItem.blendshapes = new List<BlendTarget>();
            for (int i = 0; i < selectedItem.blendshapes.Count; i++)
            {
                BlendTarget has = selectedItem.blendshapes[i];
                if (has != null && has.IsLook && has.shape == look) { SetBrowserStatus("'" + look + "' is already in this item"); return; }
            }
            BlendTarget bt = new BlendTarget();
            bt.mesh = BlendTarget.LOOK;
            bt.shape = look;
            bt.weight = 100f;
            selectedItem.blendshapes.Add(bt);

            Rebind();
            RefreshBlendList();
            int idx = selectedItem.blendshapes.Count - 1;
            if (blendDropdown != null && idx < blendDropdown.options.Count)
            {
                suppressCallbacks = true;
                blendDropdown.value = idx;
                blendDropdown.RefreshShownValue();
                suppressCallbacks = false;
                SelectBlendTarget(idx);
            }
            SetBrowserStatus("added look '" + look + "'");
            SetStatus("added look '" + look + "': set its weight, then Save");
        }

        static bool UsesLooks(List<PoseItem> items)
        {
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && items[i].blendshapes != null)
                    for (int b = 0; b < items[i].blendshapes.Count; b++)
                        if (items[i].blendshapes[b] != null && items[i].blendshapes[b].IsLook) return true;
            return false;
        }
    }
}
