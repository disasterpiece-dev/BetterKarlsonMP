using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace KarlsonMP
{
    public static class KillFeedGUI
    {
        public static void AddText(string text)
        {
            feed.Add(text);
        }

        public static void DamageReport(string text)
        {
            damageReport.Add(text);
        }

        public static _feedItem pin = null;
        private static readonly List<_feedItem> feed = new List<_feedItem>();
        private static readonly List<_feedItem> damageReport = new List<_feedItem>();

        public static void _draw()
        {
            float U(float v) => KmpUI.U(v);
            var style = new GUIStyle(KmpUI.Body) { alignment = TextAnchor.MiddleRight, fontSize = KmpUI.F(14) };
            float w = U(340), h = U(34), gap = U(4), right = Screen.width - U(20), top = U(20);
            float offY = 0;
            foreach (var item in pin != null ? feed.Prepend(pin) : feed)
            {
                if (item.state < 25) SetGUIOpacity(item.state / 25f);
                else if (item.state > 125) SetGUIOpacity((150 - item.state) / 25f);
                else SetGUIOpacity(1f);
                // fit the box to the text, at least w wide
                float tw = Mathf.Max(w, style.CalcSize(new GUIContent(item.text)).x + U(32));
                Rect r = new Rect(right - tw, top + offY, tw, h);
                KmpUI.Rect(r, KmpUI.PanelSoft);
                KmpUI.Rect(new Rect(r.xMax - U(3), r.y, U(3), h), item == pin ? KmpUI.Warn : KmpUI.Accent);
                GUI.Label(new Rect(r.x + U(12), r.y, tw - U(24), h), item.text, style);
                offY += h + gap;
            }
            offY = 0;
            var dmg = new GUIStyle(KmpUI.BodyBold) { fontSize = KmpUI.F(24) };
            foreach (var item in damageReport)
            {
                if (item.state > 50) SetGUIOpacity((70 - item.state) / 20f);
                else SetGUIOpacity(1f);
                // drifts up a little as it fades
                float rise = item.state * KmpUI.U(0.4f);
                KmpUI.Shadowed(new Rect(Screen.width / 2 + U(14), Screen.height / 2 + offY - rise, U(120), U(36)), item.text, dmg);
                offY += U(28);
            }
            SetGUIOpacity(1f);
        }

        private static void SetGUIOpacity(float a) => GUI.color = new Color(GUI.color.r, GUI.color.g, GUI.color.b, a);
        public static void _advance()
        {
            if (pin != null && pin.state++ >= 150)
                pin = null;
            for (int i = 0; i < feed.Count; i++)
            {
                feed[i].state++;
                if (feed[i].state == 150)
                {
                    feed.RemoveAt(i);
                    i--;
                }
            }
            for (int i = 0; i < damageReport.Count; i++)
            {
                damageReport[i].state++;
                if (damageReport[i].state == 70)
                {
                    damageReport.RemoveAt(i);
                    i--;
                }
            }
        }

        public class _feedItem
        {
            public _feedItem(string _text)
            {
                text = _text;
                state = 0;
            }

            public string text;
            public int state;

            public static implicit operator _feedItem(string _text) { return new _feedItem(_text); }
        }
    }
}
