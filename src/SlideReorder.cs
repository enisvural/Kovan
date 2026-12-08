// Bir paneldeki ogeleri fareyle surukleyerek siralama; dock'taki simgelerin surukleme animasyonunun aynisi:
// tutulan oge fareyi izler, komsulari yumusakca kayarak yer acar, birakinca oge yerine oturur.
// Fare yakalamasi ogede degil paneldedir: oge agactan cikip girse de surukleme kopmaz.
// Menu cubugundaki ve dock'taki menu cubugu ogeleri (ayarlarin Notch sekmesi acikken) bununla siralanir.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kovan
{
    public class SlideReorder
    {
        readonly Panel panel;
        readonly Func<bool> vertical;
        readonly Func<UIElement, bool> isItem;
        // birakinca: (oge, surukleme oldu mu, fare paneldeyken mi birakildi)
        public Action<FrameworkElement, bool, bool> Ended;
        FrameworkElement el; bool moved; double x0, y0, grab; Point? lastP; List<FrameworkElement> pins;
        readonly double perpMax;   // siralama ekseninin dikinde fareyi en fazla bu kadar izler (pencere kenarinda kesilmesin)

        public SlideReorder(Panel p, Func<bool> vert, double perpLimit, Func<UIElement, bool> item)
        {
            panel = p; vertical = vert; isItem = item; perpMax = perpLimit;
            panel.MouseMove += (s, e) => OnMove(e);
            panel.MouseLeftButtonUp += (s, e) => { if (el != null) { e.Handled = true; End(true); } };
            panel.LostMouseCapture += delegate { if (el != null) End(false); };
        }

        public bool Active { get { return el != null; } }
        bool V { get { return vertical(); } }
        DependencyProperty Prop { get { return V ? TranslateTransform.YProperty : TranslateTransform.XProperty; } }
        DependencyProperty PerpProp { get { return V ? TranslateTransform.XProperty : TranslateTransform.YProperty; } }
        double Perp(Point p) { return V ? p.X : p.Y; }
        double Axis(Point p) { return V ? p.Y : p.X; }
        static TranslateTransform Tt(FrameworkElement e)
        {
            var t = e.RenderTransform as TranslateTransform;
            if (t == null || t.IsFrozen) { t = new TranslateTransform(); e.RenderTransform = t; }
            return t;
        }
        double Len(FrameworkElement e) { return V ? e.ActualHeight + e.Margin.Top + e.Margin.Bottom : e.ActualWidth + e.Margin.Left + e.Margin.Right; }
        // ogenin kaydirilmamis (yuvasindaki) ortasi
        double Center(FrameworkElement e)
        {
            var t = Tt(e);
            var p = e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), panel);
            return V ? p.Y - t.Y : p.X - t.X;
        }

        public void Start(FrameworkElement item, MouseButtonEventArgs e)
        {
            el = item; moved = false; pins = null; lastP = null;
            var p = e.GetPosition(panel);
            x0 = Axis(p); y0 = Perp(p);
            grab = x0 - Center(el);   // ogenin tutuldugu nokta: oge fareye gore kaymaz
            panel.CaptureMouse();
        }

        void OnMove(MouseEventArgs e)
        {
            if (el == null || !panel.IsMouseCaptured) return;
            var pt = e.GetPosition(panel);
            double x = Axis(pt), y = Perp(pt);
            if (!moved)
            {
                if (Math.Abs(x - x0) < 5 && Math.Abs(y - y0) < 5) return;
                moved = true; el.Opacity = 0.8;
            }
            if (lastP.HasValue && Math.Abs(pt.X - lastP.Value.X) < 0.5 && Math.Abs(pt.Y - lastP.Value.Y) < 0.5) return;
            lastP = pt;
            if (pins == null) pins = panel.Children.OfType<FrameworkElement>().Where(c => isItem(c) && c.Visibility == Visibility.Visible).ToList();
            int cur = pins.IndexOf(el);
            var others = pins.Where(p => p != el).ToList();
            // tutulan ogenin gorunen kenarlari: komsunun ortasini gecen kenar yer degistirir (genis oge -- saat --
            // komsularinin ustune binmeden once onlar kayar)
            double vc = x - grab, half = Len(el) / 2, lo = vc - half, hi = vc + half;
            int n = 0;
            for (int i = 0; i < others.Count; i++)
            {
                bool before = pins.IndexOf(others[i]) < cur;
                if (Center(others[i]) < (before ? lo : hi)) n++;
            }
            if (cur >= 0 && n != cur && others.Count > 0)
            {
                // aradaki komsular tutulan ogenin genisligi kadar kayarak yer acar
                double slot = Len(el);
                List<FrameworkElement> mv; double off;
                if (n > cur) { mv = others.GetRange(cur, n - cur); off = slot; } else { mv = others.GetRange(n, cur - n); off = -slot; }
                panel.Children.Remove(el);
                int idx = n < others.Count ? panel.Children.IndexOf(others[n]) : panel.Children.IndexOf(others[others.Count - 1]) + 1;
                panel.Children.Insert(idx, el);
                foreach (var m in mv) { var mt = Tt(m); Ui.Anim(mt, Prop, (V ? mt.Y : mt.X) + off, 0, 260, Ui.SoftOut, false, null); }
                panel.UpdateLayout();
                var l = new List<FrameworkElement>(others); l.Insert(n, el); pins = l;
            }
            // tutulan oge fareyi her yonde izler (dikinde sinirli); sira yalnizca dock / menu cubugu ekseninde
            var tr = Tt(el); tr.BeginAnimation(TranslateTransform.XProperty, null); tr.BeginAnimation(TranslateTransform.YProperty, null);
            double along = vc - Center(el), across = Math.Max(-perpMax, Math.Min(perpMax, y - y0));
            if (V) { tr.Y = along; tr.X = across; } else { tr.X = along; tr.Y = across; }
        }
        public void End(bool click)
        {
            var e = el; el = null; pins = null; lastP = null;
            if (e == null) return;
            if (panel.IsMouseCaptured) panel.ReleaseMouseCapture();
            var tr = Tt(e);
            Ui.Anim(tr, TranslateTransform.XProperty, tr.X, 0, 260, Ui.SoftOut, false, null);
            Ui.Anim(tr, TranslateTransform.YProperty, tr.Y, 0, 260, Ui.SoftOut, false, null);
            e.Opacity = 1;
            if (Ended != null) Ended(e, moved, click);
        }
    }
}
