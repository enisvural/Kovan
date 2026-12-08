// Dock duzenleme modu: Ayarlar -> Dock'ta ayirici ya da bosluk eklenince baslar.
// Ayiricilar kalin siyah cizgi, bosluklar kesikli cerceve olarak gorunur; suruklenerek tasinir, ustlerindeki X ile tek tek silinir.
// Diger simgeler kilitlidir (kararir, ortalarinda kilit isareti). Birkac saniye bir sey tasinmazsa, Ayarlar'da baska sekmeye
// gecilirse ya da pencere kapanirsa simgeler eski haline doner.
using System;
using System.Collections;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Kovan
{
    public partial class Dock
    {
        const int EditIdleSec = 6;
        bool editMode; DateTime? editIdleAt;

        public bool EditMode { get { return editMode; } }
        public void StartEditSession() { editIdleAt = DateTime.Now.AddSeconds(EditIdleSec); SetEditMode(true); }
        public void TouchEdit() { if (editMode) editIdleAt = DateTime.Now.AddSeconds(EditIdleSec); }

        public void SetEditMode(bool on)
        {
            if (!on) editIdleAt = null;
            if (editMode == on) return;
            editMode = on; dragCand = null;
            if (on) CloseStack();
            Update(true);
        }

        void UpdateEditIdle()
        {
            if (editMode && !dragging && editIdleAt.HasValue && DateTime.Now >= editIdleAt.Value) SetEditMode(false);
        }

        // kilitli simge: simge karartilir, kilit isareti tam ortasinda (renkler temaya cevrilmez; acik temada da koyu)
        void ApplyEditLock(Grid g, FrameworkElement visual, string tip)
        {
            g.Children.Remove(visual);
            var wrap = new Grid { Width = 42, Height = 42, HorizontalAlignment = visual.HorizontalAlignment, VerticalAlignment = visual.VerticalAlignment, Margin = visual.Margin };
            visual.HorizontalAlignment = HorizontalAlignment.Center; visual.VerticalAlignment = VerticalAlignment.Center; visual.Margin = new Thickness(0);
            wrap.Children.Add(visual);
            wrap.Children.Add(new Border { CornerRadius = new CornerRadius(11), Background = Ui.Brush("#80000000") });
            var lk = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Ui.Brush("#B3000000"), BorderBrush = Ui.Brush("#33FFFFFF"), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            lk.Child = Ui.Glyph(0xE72E, 12, "#FFFFFFFF");
            wrap.Children.Add(lk);
            g.Children.Add(wrap);
            g.ToolTip = tip + " (ayarlar açıkken kilitli)";
        }

        // kullanicinin ayiricisi: duzenleme modunda kalin siyah cizgi, suruklenir, ustunde X
        FrameworkElement UserSep(int tag)
        {
            if (!editMode) { var s = Sep(); s.Tag = tag; return s; }
            var c = new Grid { Background = Brushes.Transparent, Tag = tag, ClipToBounds = false };
            if (vert) c.Height = 17; else c.Width = 17;
            var b = new Border { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, CornerRadius = new CornerRadius(1.5), Background = Ui.Brush("#FF000000") };
            if (vert) { b.Width = 34; b.Height = 3; } else { b.Height = 34; b.Width = 3; }
            c.Children.Add(b);
            c.Cursor = vert ? Cursors.SizeNS : Cursors.SizeWE; c.ToolTip = "Sürükle: taşı · Üstteki X: sil";
            c.RenderTransform = NewTransforms();
            HookSlotDrag(c);
            AddDeleteButton(c, "Bu ayırıcıyı sil");
            return c;
        }

        // kullanicinin boslugu: duzenleme modunda kesikli cerceve, suruklenir, ustunde X
        FrameworkElement UserSpace(int tag)
        {
            var c = (Grid)Space(tag);
            if (!editMode) return c;
            var r = new Rectangle { RadiusX = 9, RadiusY = 9, Stroke = Ui.Brush("#FF000000"), StrokeThickness = 1.5, StrokeDashArray = DoubleCollection.Parse("3 2.5"), Fill = Ui.Brush("#14000000"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (vert) { r.Width = 40; r.Height = 30; } else { r.Width = 30; r.Height = 40; }
            switch (edge) { case "left": r.Margin = new Thickness(8, 0, 0, 0); break; case "right": r.Margin = new Thickness(0, 0, 8, 0); break; case "top": r.Margin = new Thickness(0, 8, 0, 0); break; default: r.Margin = new Thickness(0, 0, 0, 8); break; }
            c.Children.Add(r);
            c.Cursor = vert ? Cursors.SizeNS : Cursors.SizeWE; c.ToolTip = "Boşluk · Sürükle: taşı · Üstteki X: sil";
            c.ClipToBounds = false;
            HookSlotDrag(c);
            AddDeleteButton(c, "Bu boşluğu sil");
            return c;
        }

        // ayirici ve bosluklar yalnizca duzenleme modunda suruklenir (4 px'ten fazla kaydirinca)
        void HookSlotDrag(FrameworkElement c)
        {
            c.MouseLeftButtonDown += (s, e) =>
            {
                if (!editMode) return;
                dragCand = c; dragX0 = Axis(e.GetPosition(items)); c.CaptureMouse(); e.Handled = true;
            };
            c.MouseMove += (s, e) =>
            {
                if (dragCand != c || e.LeftButton != MouseButtonState.Pressed) return;
                double x = Axis(e.GetPosition(items));
                if (!dragging)
                {
                    if (Math.Abs(x - dragX0) < 4) return;
                    dragging = true; dragPins = null; dragLastX = null;
                    if (Ui.AnimOn) Ui.Anim(Tr(c), liftProp, 6 * liftSign, 200, Ui.SoftOut);
                }
                MoveDrag(c, x);
                TouchEdit();
            };
            c.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (dragging) { EndDrag(c); return; }
                dragCand = null; c.ReleaseMouseCapture();
            };
            c.MouseRightButtonUp += (s, e) => { e.Handled = true; };
        }

        // her ayiricinin / boslugun hemen ustunde (yan dock'ta ic tarafinda) kirmizi yuvarlak X
        void AddDeleteButton(Grid slot, string tip)
        {
            var x = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Cursor = Cursors.Hand, Background = Ui.Brush("#FFE5484D"), ToolTip = tip };
            x.Child = Ui.Glyph(0xE711, 9, "#FFFFFFFF");
            switch (edge)
            {
                case "left": x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Center; x.Margin = new Thickness(0, 0, -22, 0); break;
                case "right": x.HorizontalAlignment = HorizontalAlignment.Left; x.VerticalAlignment = VerticalAlignment.Center; x.Margin = new Thickness(-22, 0, 0, 0); break;
                case "top": x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Bottom; x.Margin = new Thickness(-10, 0, -10, -24); break;
                default: x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(-10, -24, -10, 0); break;
            }
            x.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            x.MouseLeftButtonUp += (s, e) => { e.Handled = true; RemoveUserSlot(slot); };
            slot.Children.Add(x);
        }

        // ayirici ya da bosluk: dock'taki ayni turden kacinci oge oldugu bulunur, ayarlardaki ayni siradaki kayit silinir
        void RemoveUserSlot(FrameworkElement el)
        {
            var it = ItemOf(el.Tag); if (it == null || (it.Kind != "sep" && it.Kind != "space")) return;
            TouchEdit();
            var same = PinEls().Where(c => { var q = ItemOf(c.Tag); return q != null && q.Kind == it.Kind; }).ToList();
            int k = same.IndexOf(el); if (k < 0) return;
            int n = -1; var outp = new ArrayList();
            foreach (var p in RawPins())
            {
                var d = p as System.Collections.Generic.Dictionary<string, object>; object t;
                if (d != null && d.TryGetValue("type", out t) && Convert.ToString(t) == it.Kind) { n++; if (n == k) continue; }
                outp.Add(p);
            }
            S.Set("pinned", outp); S.Save();
            Update(true);
            SettingsWindow.PinsChanged();
        }
    }
}
