using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PoseStudio
{
    // Right-click menu on the rows of the folder tree: turns a pose on or off without selecting it.
    public partial class PoseStudioPlugin
    {
        const float ROWMENU_W = 190f;
        const float ROWMENU_BTN_H = 28f;

        GameObject rowMenu;
        Text rowMenuTitle, rowMenuLabel;
        Button rowMenuButton;
        PoseItem rowMenuItem;
        bool rowMenuOn;            // what the button will do: true = turn on
        Camera rowMenuCam;

        void BuildRowMenu()
        {
            rowMenu = new GameObject("Tree_Menu", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Outline));
            PlaceAt(rowMenu, window.transform, 0f, 0f, ROWMENU_W, 24f + ROWMENU_BTN_H + 8f);
            rowMenu.GetComponent<Image>().color = new Color(0.16f, 0.16f, 0.19f, 1f);
            Outline ol = rowMenu.GetComponent<Outline>();
            ol.effectColor = new Color(1f, 1f, 1f, 0.45f);
            ol.effectDistance = new Vector2(1f, -1f);

            rowMenuTitle = MakeGrpLabel(rowMenu.transform, "Tree_MenuTitle", "", 6f, 3f, ROWMENU_W - 12f, 18f, 11,
                TextAnchor.MiddleLeft, FontStyle.Italic);
            rowMenuTitle.color = new Color(0.8f, 0.82f, 0.88f, 1f);
            rowMenuButton = MakeGrpButton(rowMenu.transform, "Tree_MenuToggle", "", 6f, 24f, ROWMENU_W - 12f, ROWMENU_BTN_H, OnRowMenuToggle);
            rowMenuLabel = rowMenuButton.GetComponentInChildren<Text>(true);
            StyleExtra(rowMenu);
            rowMenu.SetActive(false);
        }

        void OpenRowMenu(PoseItem it, PointerEventData e)
        {
            if (it == null || window == null) return;
            if (rowMenu == null) BuildRowMenu();
            rowMenuItem = it;
            rowMenuCam = e.pressEventCamera;
            rowMenu.SetActive(true);
            rowMenu.transform.SetAsLastSibling();
            RefreshRowMenu();

            // At the pointer, kept inside the window.
            RectTransform wrt = window.GetComponent<RectTransform>();
            RectTransform mrt = rowMenu.GetComponent<RectTransform>();
            Vector2 lp;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(wrt, e.position, rowMenuCam, out lp)) lp = wrt.rect.center;
            float x = lp.x - wrt.rect.xMin + 2f;
            float y = wrt.rect.yMax - lp.y + 2f;
            x = Mathf.Clamp(x, 4f, Mathf.Max(4f, wrt.rect.width - mrt.sizeDelta.x - 4f));
            y = Mathf.Clamp(y, 4f, Mathf.Max(4f, wrt.rect.height - mrt.sizeDelta.y - 4f));
            mrt.anchoredPosition = new Vector2(x, -y);
        }

        void CloseRowMenu()
        {
            rowMenuItem = null;
            if (rowMenu != null) rowMenu.SetActive(false);
        }

        void RefreshRowMenu()
        {
            PoseItem it = rowMenuItem;
            bool follows = applier != null && applier.FollowsBlendshape(it);
            rowMenuOn = !it.active;
            rowMenuTitle.text = it.name;
            float w = Mathf.Clamp(rowMenuTitle.preferredWidth + 14f, ROWMENU_W, Mathf.Max(ROWMENU_W, window.GetComponent<RectTransform>().rect.width - 8f));
            RectTransform mrt = rowMenu.GetComponent<RectTransform>();
            mrt.sizeDelta = new Vector2(w, mrt.sizeDelta.y);
            RectTransform brt = rowMenuButton.GetComponent<RectTransform>();
            brt.sizeDelta = new Vector2(w - 12f, brt.sizeDelta.y);
            rowMenuButton.interactable = !follows;
            rowMenuLabel.text = follows ? "Follows a blendshape" : (rowMenuOn ? (OnByRule(it) ? "Keep on (now on by itself)" : "Turn on") : "Turn off");
        }

        // A press outside, the wheel, or the list going away closes the menu. The press still
        // reaches what is under it, so a right-click on another row moves the menu there.
        void RowMenuTick()
        {
            if (rowMenuItem == null) return;
            bool gone = treePanel == null || !treePanel.activeInHierarchy || config == null || config.items == null
                || !config.items.Contains(rowMenuItem);
            bool press = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
            if (gone || Input.mouseScrollDelta.y != 0f
                || (press && !RectTransformUtility.RectangleContainsScreenPoint(rowMenu.GetComponent<RectTransform>(), Input.mousePosition, rowMenuCam)
                    && !HelpBubbleContains(Input.mousePosition)))
            {
                CloseRowMenu();
                return;
            }
            if (rowMenuOn == rowMenuItem.active) RefreshRowMenu();   // a hotkey flipped it meanwhile
        }

        void OnRowMenuToggle()
        {
            PoseItem it = rowMenuItem;
            bool on = rowMenuOn;
            CloseRowMenu();
            if (it == null) return;
            it.active = on;
            if (it.idleAnim) { idleAutoOn = false; idleSuppressed = !on; }
            if (it == selectedItem && activeToggle != null)
            {
                bool was = suppressCallbacks;
                suppressCallbacks = true;
                activeToggle.isOn = on;
                suppressCallbacks = was;
            }
            bool off = config != null && config.settings != null && !config.settings.enabled;
            SetStatus((on ? "turned on '" : "turned off '") + it.name + "'" + (off ? " (Pose Studio itself is off)" : ""));
            if (on) SwitchAndSay(it, "turned on", off ? " (Pose Studio itself is off)" : "");
        }
    }

    public class PoseRowClick : MonoBehaviour, IPointerClickHandler
    {
        public Action<PointerEventData> onRight;
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right && onRight != null) onRight(e);
        }
    }
}
