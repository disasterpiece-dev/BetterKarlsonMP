using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace KarlsonMP
{
    public class HUDMessages
    {
        public static string topCenter;
        public static string aboveCrosshair;
        public static string subtitle;
        public static string bottomLeft;

        public static void ClearMessages() => topCenter = aboveCrosshair = subtitle = bottomLeft = "";

        public static void GuiCtor() { }

        public static void OnGUI()
        {
            float U(float v) => KmpUI.U(v);
            var center = new GUIStyle(KmpUI.Body) { alignment = TextAnchor.UpperCenter, wordWrap = false, fontSize = KmpUI.F(16) };

            // top center: server status text (timers, scores...). Tag draws its own HUD instead.
            if (!string.IsNullOrEmpty(topCenter) && !TagMode.HudActive)
            {
                Vector2 sz = center.CalcSize(new GUIContent(topCenter));
                float w = sz.x + U(40), h = sz.y + U(16);
                Rect r = new Rect((Screen.width - w) / 2f, U(20), w, h);
                KmpUI.Rect(r, KmpUI.PanelSoft);
                KmpUI.Rect(new Rect(r.x, r.yMax - U(3), w, U(3)), KmpUI.Accent);
                GUI.Label(new Rect(0f, r.y + U(8), Screen.width, sz.y), topCenter, center);
            }
            // big announcements around the crosshair: no box, just a hard shadow so they read on any background
            if (!string.IsNullOrEmpty(aboveCrosshair))
            {
                var big = new GUIStyle(center) { fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerCenter };
                KmpUI.Shadowed(new Rect(0f, Screen.height / 2f - U(260), Screen.width, U(220)), aboveCrosshair, big, 3f);
            }
            if (!string.IsNullOrEmpty(subtitle))
                KmpUI.Shadowed(new Rect(0f, Screen.height / 2f + U(50), Screen.width, U(100)), subtitle, center);
            if (!string.IsNullOrEmpty(bottomLeft))
            {
                var ll = new GUIStyle(center) { alignment = TextAnchor.LowerLeft };
                KmpUI.Shadowed(new Rect(U(32), 0f, Screen.width, Screen.height - U(32)), bottomLeft, ll);
            }
        }
    }
}
