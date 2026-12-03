using System;
using UnityEngine;
using UnityEngine.UI;

namespace PoseStudio
{
    // The "Fix axes" fold inside the Transform section: swaps and flips the axes every bone
    // turn and move of the selected item is read in, for animations that come in sideways,
    // mirrored or upside down.
    public partial class PoseStudioPlugin
    {
        Text axInfo;
        Button axFlipX, axFlipY, axFlipZ, axFromRest;
        bool axUiReady;

        // Runs before BuildSections: the rows go right under the Scale Z row, and everything
        // below moves down.
        void SetupAxisFixUI()
        {
            Slider last = FindControl<Slider>("Slider_sclZ");
            Text boneHdr = FindControl<Text>("Hdr_Bone");
            if (last == null || boneHdr == null || boneHdr.transform.parent != last.transform.parent) return;
            RectTransform content = last.transform.parent as RectTransform;
            if (content == null || !TopLeft(boneHdr.rectTransform)) return;
            if (tmplButton == null) tmplButton = FindControl<Button>("Button_Save");
            axTmplImage = tmplButton != null ? tmplButton.GetComponent<Image>() : null;

            // bottom of the Scale Z row (label, slider and number box)
            float top = 0f;
            foreach (string n in new string[] { "Lbl_sclZ", "Slider_sclZ", "Input_sclZ" })
            {
                RectTransform r = FindControl<RectTransform>(n);
                if (r != null && r.parent == content) top = Mathf.Max(top, -r.anchoredPosition.y + r.rect.height);
            }
            top += 4f;

            const float GAP = 6f;
            float x0 = boneHdr.rectTransform.anchoredPosition.x;
            float cw = boneHdr.rectTransform.sizeDelta.x;
            const float BLOCK = 24f + 32f + 32f + 32f + 30f + 6f;

            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform r = content.GetChild(i) as RectTransform;
                if (r != null && -r.anchoredPosition.y >= top - 0.5f)
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - BLOCK);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, content.sizeDelta.y + BLOCK);

            Text h = (Text)Instantiate(boneHdr, content);
            h.name = "Hdr_FixAxes";
            h.text = "Fix axes";
            h.rectTransform.anchoredPosition = new Vector2(x0, -top);
            float y = top + 24f;

            float lw = 46f, bx = x0 + lw + 2f, bw3 = (cw - lw - 2f - 2f * GAP) / 3f;
            MakeGrpLabel(content, "Ax_SwapLbl", "Swap", x0, y, lw, 26f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            MakeGrpButton(content, "Ax_SwapXY", "X <-> Y", bx, y, bw3, 26f, delegate { AxSwap(0, 1); });
            MakeGrpButton(content, "Ax_SwapYZ", "Y <-> Z", bx + bw3 + GAP, y, bw3, 26f, delegate { AxSwap(1, 2); });
            MakeGrpButton(content, "Ax_SwapXZ", "X <-> Z", bx + 2f * (bw3 + GAP), y, bw3, 26f, delegate { AxSwap(0, 2); });
            y += 32f;

            float bw4 = (cw - lw - 2f - 3f * GAP) / 4f;
            MakeGrpLabel(content, "Ax_FlipLbl", "Invert", x0, y, lw, 26f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            axFlipX = MakeGrpButton(content, "Ax_FlipX", "X", bx, y, bw4, 26f, delegate { AxFlip(0); });
            axFlipY = MakeGrpButton(content, "Ax_FlipY", "Y", bx + bw4 + GAP, y, bw4, 26f, delegate { AxFlip(1); });
            axFlipZ = MakeGrpButton(content, "Ax_FlipZ", "Z", bx + 2f * (bw4 + GAP), y, bw4, 26f, delegate { AxFlip(2); });
            MakeGrpButton(content, "Ax_Reset", "Reset", bx + 3f * (bw4 + GAP), y, bw4, 26f, AxReset);
            y += 32f;

            MakeGrpLabel(content, "Ax_FromLbl", "Start", x0, y, lw, 26f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            axFromRest = MakeGrpButton(content, "Ax_FromRest", "", bx, y, cw - lw - 2f, 26f, AxToggleRest);
            y += 32f;

            axInfo = MakeGrpLabel(content, "Ax_Info", "", x0, y, cw, 30f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            axInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            axInfo.verticalOverflow = VerticalWrapMode.Truncate;

            axUiReady = true;
            AxRefresh();
        }

        static string AxOrder(PoseItem it)
        {
            string o = it != null && it.axisOrder != null ? it.axisOrder.ToUpperInvariant() : "XYZ";
            return PoseItem.ValidAxisOrder(o) ? o : "XYZ";
        }

        void AxSwap(int a, int b)
        {
            if (selectedItem == null) { SetStatus("pick an item first"); return; }
            char[] o = AxOrder(selectedItem).ToCharArray();
            char t = o[a]; o[a] = o[b]; o[b] = t;
            // a flip travels with its axis
            bool[] f = { selectedItem.flipX, selectedItem.flipY, selectedItem.flipZ };
            bool ft = f[a]; f[a] = f[b]; f[b] = ft;
            selectedItem.axisOrder = new string(o);
            selectedItem.flipX = f[0]; selectedItem.flipY = f[1]; selectedItem.flipZ = f[2];
            AxApplied();
        }

        void AxFlip(int a)
        {
            if (selectedItem == null) { SetStatus("pick an item first"); return; }
            if (a == 0) selectedItem.flipX = !selectedItem.flipX;
            else if (a == 1) selectedItem.flipY = !selectedItem.flipY;
            else selectedItem.flipZ = !selectedItem.flipZ;
            AxApplied();
        }

        void AxReset()
        {
            if (selectedItem == null) { SetStatus("pick an item first"); return; }
            selectedItem.axisOrder = "XYZ";
            selectedItem.flipX = selectedItem.flipY = selectedItem.flipZ = false;
            AxApplied();
        }

        void AxToggleRest()
        {
            if (selectedItem == null) { SetStatus("pick an item first"); return; }
            selectedItem.fromRest = !selectedItem.fromRest;
            Rebind();
            AxRefresh();
            SetStatus("'" + selectedItem.name + "' now plays " + (selectedItem.fromRest ? "from the rest pose" : "on top of tracking") + ". Save to keep this change");
        }

        void AxApplied()
        {
            Rebind();
            AxRefresh();
            SetStatus("axes for '" + selectedItem.name + "': " + AxDescribe(selectedItem) + ". Save to keep this change");
        }

        static string AxDescribe(PoseItem it)
        {
            string o = AxOrder(it);
            if (!it.HasAxisFix()) return "as in the file";
            bool[] f = { it.flipX, it.flipY, it.flipZ };
            string[] parts = new string[3];
            for (int i = 0; i < 3; i++)
                parts[i] = "XYZ"[i] + " uses " + (f[i] ? "minus " : "") + o[i];
            return string.Join(", ", parts);
        }

        void AxRefresh()
        {
            if (!axUiReady) return;
            PoseItem it = selectedItem;
            AxMark(axFlipX, "X", it != null && it.flipX);
            AxMark(axFlipY, "Y", it != null && it.flipY);
            AxMark(axFlipZ, "Z", it != null && it.flipZ);
            bool fr = it != null && it.fromRest;
            AxMark(axFromRest, fr ? "From rest pose" : "On top of tracking", fr);
            if (axFromRest != null)
            {
                Text ft = axFromRest.GetComponentInChildren<Text>(true);
                if (ft != null) ft.text = fr ? "From rest pose" : "On top of tracking";
            }
            if (axInfo != null)
                axInfo.text = it == null ? "" : "Every bone of this item: " + AxDescribe(it) + ".";
        }

        static Image axTmplImage;   // the window's own button, for its colour

        static void AxMark(Button b, string axis, bool on)
        {
            if (b == null) return;
            Text t = b.GetComponentInChildren<Text>(true);
            if (t != null) t.text = on ? "-" + axis : axis;
            Image img = b.GetComponent<Image>();
            if (img != null)
            {
                Image tmpl = axTmplImage;
                img.color = on ? new Color(0.62f, 0.80f, 1f, 1f) : (tmpl != null ? tmpl.color : Color.white);
            }
        }
    }
}
