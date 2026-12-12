using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace JigglePhysics
{
    // A slider with two handles on one track: a low and a high marker, and the stretch between them
    // lit up. The handles never cross. Works with mouse and touch (a press anywhere on the row grabs
    // the nearer handle and drags it), and can show a live reading on the track as a thin line, so the
    // markers can be set by eye. Built from code only, in the look of a Unity slider (it copies the
    // sprites and colours of a slider you hand it, if any).
    //
    // Use: DualSlider.Create(parent, "Name", x, y, width, height, templateSlider, font, 0f, 3f);
    //      ds.Format = delegate(float v) { return v.ToString("0.00") + " m/s"; };
    //      ds.Changed = delegate(float lo, float hi) { ... };
    //      ds.Set(0.2f, 1.5f);  ds.SetLive(speed, firing);
    public sealed class DualSlider : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public float Min = 0f, Max = 1f;
        public float MinGap = 0.02f;                  // the closest the two markers can get
        public Func<float, string> Format;            // text above each marker
        public Action<float, float> Changed;          // called while a marker is dragged
        public bool Interactable = true;

        public float Low { get { return lo; } }
        public float High { get { return hi; } }

        // true: the lit part is outside the markers (left of the low one and right of the high one)
        public bool Outside
        {
            get { return outside; }
            set { if (outside != value) { outside = value; Layout(); } }
        }

        const float HANDLE_W = 14f, HANDLE_H = 22f, TRACK_H = 8f;

        float lo, hi = 1f, live = -1f;
        bool outside, liveOn;
        int grabbed = -1;   // 0 low, 1 high
        RectTransform rt, track, spanMid, spanL, spanR, hLo, hHi, liveLine;
        Text txtLo, txtHi;
        Image imgLo, imgHi, imgLive;
        Color fillColor = new Color(0.30f, 0.62f, 1f, 1f);
        Color liveIdle = new Color(1f, 1f, 1f, 0.75f), liveFire = new Color(0.55f, 1f, 0.65f, 1f);

        // ------------------------------------------------------------------ building

        public static DualSlider Create(Transform parent, string name, float x, float y, float w, float h,
            Slider style, Font font, float min, float max)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform r = go.GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0f, 1f);
            r.sizeDelta = new Vector2(w, h);
            r.anchoredPosition = new Vector2(x, -y);
            Image hit = go.GetComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);       // invisible, but takes the clicks
            DualSlider d = go.AddComponent<DualSlider>();
            d.Min = min;
            d.Max = max;
            d.lo = min;
            d.hi = max;
            d.Build(r, style, font);
            return d;
        }

        void Build(RectTransform root, Slider style, Font font)
        {
            rt = root;
            // The look comes from the slider handed in: its track, its fill and its handle.
            Image bg = null, fill = null, handle = null;
            if (style != null)
            {
                Transform t;
                t = style.transform.Find("Background"); if (t != null) bg = t.GetComponent<Image>();
                if (style.fillRect != null) fill = style.fillRect.GetComponent<Image>();
                if (style.handleRect != null) handle = style.handleRect.GetComponent<Image>();
            }
            // The lit stretch is always a clear blue: the fill of a stock slider is nearly white and
            // would not stand out from the track.

            float cy = -(rt.sizeDelta.y - 8f) * 0.5f - 6f;   // the track sits low in the row, labels above
            track = Part("Track", bg, new Color(0.85f, 0.87f, 0.92f, 0.45f));
            spanMid = Part("Span", fill, fillColor);
            spanL = Part("SpanLeft", fill, fillColor);
            spanR = Part("SpanRight", fill, fillColor);
            foreach (RectTransform sp in new RectTransform[] { spanMid, spanL, spanR }) sp.GetComponent<Image>().color = fillColor;
            liveLine = Part("Live", null, liveIdle);
            imgLive = liveLine.GetComponent<Image>();
            imgLive.sprite = null;
            hLo = Part("HandleLow", handle, new Color(0.95f, 0.95f, 0.98f, 1f));
            hHi = Part("HandleHigh", handle, new Color(0.95f, 0.95f, 0.98f, 1f));
            imgLo = hLo.GetComponent<Image>();
            imgHi = hHi.GetComponent<Image>();
            if (handle != null) { imgLo.color = handle.color; imgHi.color = handle.color; }
            foreach (RectTransform p in new RectTransform[] { track, spanMid, spanL, spanR, liveLine, hLo, hHi })
                p.GetComponent<Image>().raycastTarget = false;

            txtLo = MakeText("LowText", font, TextAnchor.LowerRight);
            txtHi = MakeText("HighText", font, TextAnchor.LowerLeft);
            Layout();
        }

        RectTransform Part(string name, Image like, Color fallback)
        {
            GameObject g = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform r = g.GetComponent<RectTransform>();
            r.SetParent(rt, false);
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0.5f, 0.5f);
            Image im = g.GetComponent<Image>();
            if (like != null)
            {
                im.sprite = like.sprite;
                im.type = like.type;
                im.color = like.color;
            }
            else im.color = fallback;
            return r;
        }

        Text MakeText(string name, Font font, TextAnchor anchor)
        {
            GameObject g = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform r = g.GetComponent<RectTransform>();
            r.SetParent(rt, false);
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0f, 1f);
            r.sizeDelta = new Vector2(80f, 16f);
            Text t = g.GetComponent<Text>();
            t.font = font;
            t.fontSize = 11;
            t.alignment = anchor;
            t.color = new Color(0.92f, 0.95f, 1f, 1f);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        // ------------------------------------------------------------------ values

        public void Set(float low, float high)
        {
            low = Mathf.Clamp(low, Min, Max);
            high = Mathf.Clamp(high, Min, Max);
            if (high < low + MinGap) high = Mathf.Min(Max, low + MinGap);
            if (high < low + MinGap) low = Mathf.Max(Min, high - MinGap);
            lo = low;
            hi = high;
            Layout();
        }

        // The current reading as a line on the track (negative = hide it). firing colours it green.
        public void SetLive(float value, bool firing)
        {
            bool on = value >= 0f;
            float v = Mathf.Clamp(value, Min, Max);
            if (on == liveOn && Mathf.Abs(v - live) < 1e-5f && imgLive != null && imgLive.color == (firing ? liveFire : liveIdle)) return;
            liveOn = on;
            live = v;
            if (imgLive != null) imgLive.color = firing ? liveFire : liveIdle;
            Layout();
        }

        public void SetAlpha(float a)
        {
            CanvasGroup cg = GetComponent<CanvasGroup>();
            if (cg == null) cg = gameObject.AddComponent<CanvasGroup>();
            cg.alpha = a;
        }

        float XOf(float v)
        {
            float w = rt.sizeDelta.x - HANDLE_W;
            float f = Max > Min ? Mathf.Clamp01((v - Min) / (Max - Min)) : 0f;
            return HANDLE_W * 0.5f + f * w;
        }

        float ValueAt(float x)
        {
            float w = rt.sizeDelta.x - HANDLE_W;
            float f = w > 1f ? Mathf.Clamp01((x - HANDLE_W * 0.5f) / w) : 0f;
            return Min + f * (Max - Min);
        }

        void Layout()
        {
            if (rt == null || track == null) return;
            float W = rt.sizeDelta.x;
            float H = rt.sizeDelta.y;
            float cy = -(H - 14f);           // track centre, measured down from the row's top
            Box(track, W - HANDLE_W + 6f, TRACK_H, W * 0.5f, cy);
            float xl = XOf(lo), xh = XOf(hi);
            float tl = HANDLE_W * 0.5f - 3f, tr = W - HANDLE_W * 0.5f + 3f;
            if (!outside)
            {
                spanMid.gameObject.SetActive(true);
                spanL.gameObject.SetActive(false);
                spanR.gameObject.SetActive(false);
                Box(spanMid, Mathf.Max(1f, xh - xl), TRACK_H, (xl + xh) * 0.5f, cy);
            }
            else
            {
                spanMid.gameObject.SetActive(false);
                spanL.gameObject.SetActive(true);
                spanR.gameObject.SetActive(true);
                Box(spanL, Mathf.Max(1f, xl - tl), TRACK_H, (tl + xl) * 0.5f, cy);
                Box(spanR, Mathf.Max(1f, tr - xh), TRACK_H, (xh + tr) * 0.5f, cy);
            }
            Box(hLo, HANDLE_W, HANDLE_H, xl, cy);
            Box(hHi, HANDLE_W, HANDLE_H, xh, cy);
            liveLine.gameObject.SetActive(liveOn);
            if (liveOn) Box(liveLine, 3f, HANDLE_H + 4f, XOf(live), cy);

            string a = Format != null ? Format(lo) : lo.ToString("0.00");
            string b = Format != null ? Format(hi) : hi.ToString("0.00");
            txtLo.text = a;
            txtHi.text = b;
            // The low value ends at its marker, the high value starts at its marker; when the markers are close
            // the high value moves right so the two never print over each other.
            float wLo = Mathf.Max(20f, txtLo.preferredWidth), wHi = Mathf.Max(20f, txtHi.preferredWidth);
            float loRight = Mathf.Max(wLo, xl + HANDLE_W * 0.5f);
            float hiLeft = Mathf.Max(xh - HANDLE_W * 0.5f, loRight + 8f);
            if (hiLeft + wHi > W) { hiLeft = Mathf.Max(loRight + 8f, W - wHi); loRight = Mathf.Min(loRight, hiLeft - 8f); loRight = Mathf.Max(loRight, wLo); }
            Label(txtLo, loRight, -2f, true);
            Label(txtHi, hiLeft, -2f, false);
            Color c = Interactable ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            imgLo.color = new Color(c.r, c.g, c.b, imgLo.color.a);
            imgHi.color = new Color(c.r, c.g, c.b, imgHi.color.a);
        }

        static void Box(RectTransform r, float w, float h, float cx, float cy)
        {
            r.sizeDelta = new Vector2(w, h);
            r.anchoredPosition = new Vector2(cx, cy);
        }

        // rightEdge: the label ends at x (it grows to the left); otherwise it starts at x.
        void Label(Text t, float x, float y, bool rightEdge)
        {
            RectTransform r = t.rectTransform;
            r.sizeDelta = new Vector2(80f, 16f);
            r.anchoredPosition = new Vector2(rightEdge ? x - 80f : x, y);
        }

        // ------------------------------------------------------------------ pointer

        public void OnPointerDown(PointerEventData e)
        {
            if (!Interactable) return;
            float v;
            if (!ToValue(e, out v)) return;
            // The nearer handle; when they sit together, the side the pointer is on.
            if (Mathf.Abs(hi - lo) < 1e-4f) grabbed = v < lo ? 0 : 1;
            else grabbed = Mathf.Abs(v - lo) <= Mathf.Abs(v - hi) ? 0 : 1;
            Move(v);
        }

        public void OnDrag(PointerEventData e)
        {
            if (!Interactable || grabbed < 0) return;
            float v;
            if (ToValue(e, out v)) Move(v);
        }

        public void OnPointerUp(PointerEventData e) { grabbed = -1; }

        bool ToValue(PointerEventData e, out float v)
        {
            Vector2 local;
            v = 0f;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out local)) return false;
            v = ValueAt(local.x - rt.rect.xMin);
            return true;
        }

        // Moves the grabbed marker; the two never cross and keep MinGap between them.
        void Move(float v)
        {
            float oldLo = lo, oldHi = hi;
            if (grabbed == 0) lo = Mathf.Clamp(v, Min, Mathf.Max(Min, hi - MinGap));
            else if (grabbed == 1) hi = Mathf.Clamp(v, Mathf.Min(Max, lo + MinGap), Max);
            if (lo == oldLo && hi == oldHi) return;
            Layout();
            if (Changed != null) Changed(lo, hi);
        }

        // For tests and for code that wants to press a marker without a pointer.
        public void MoveMarker(int which, float v)
        {
            grabbed = which;
            Move(v);
            grabbed = -1;
        }
    }
}
