using System.Windows;
using System.Windows.Media;
using WavyFi.Models;

namespace WavyFi.Controls;

/// <summary>
/// inSSIDer-style channel occupancy graph: each network is a bell curve
/// spanning its ~20 MHz width, peaking at its RSSI. Stale networks fade.
/// </summary>
public class ChannelGraph : ThemedGraph
{
    private IReadOnlyList<NetworkEntry> _entries = Array.Empty<NetworkEntry>();
    private HashSet<string> _selectedKeys = new();
    private string _band = "2.4 GHz";

    private double _minCh = -1, _maxCh = 16;
    private int[] _labels = Enumerable.Range(1, 14).ToArray();

    public string Band
    {
        get => _band;
        set
        {
            _band = value;
            (_minCh, _maxCh, _labels) = value switch
            {
                "5 GHz" => (30.0, 179.0, new[] { 36, 44, 52, 60, 100, 112, 124, 136, 149, 157, 165, 173 }),
                "6 GHz" => (-3.0, 237.0, new[] { 1, 33, 65, 97, 129, 161, 193, 225 }),
                _ => (-1.0, 18.0, Enumerable.Range(1, 14).ToArray()),
            };
            InvalidateVisual();
        }
    }

    /// <summary>Channel *number* → axis position. Only channel 14 is displaced:
    /// it sits at 2484 MHz, 12 MHz above channel 13 instead of the usual 5 MHz
    /// step, i.e. position 15.4 ((2484 - 2407) / 5). Continuous spans around it
    /// (curve edges) stay linear, so this applies to discrete numbers only.</summary>
    private double Pos(int ch) =>
        _band == "2.4 GHz" && ch == 14 ? 15.4 : ch;

    public void SetEntries(IEnumerable<NetworkEntry> entries)
    {
        // Weakest first so the strongest signals draw on top.
        _entries = entries.Where(e => e.Band == _band).OrderBy(e => e.Rssi).ToList();
        InvalidateVisual();
    }

    public void SetSelection(IEnumerable<string> keys)
    {
        _selectedKeys = new HashSet<string>(keys);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Surface, null, new Rect(0, 0, w, h));
        if (w < 80 || h < 60) return;

        var gridPen = GridPen();
        var axis = Axis;
        double fs = FontScale;
        double pad = Math.Max(1.0, fs); // grow axis margins with the font
        double left = 36 * pad, bottom = 22 * pad;
        const double right = 10, top = 12;
        double plotW = w - left - right, plotH = h - top - bottom;
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double Y(double dbm) => top + (-30 - dbm) / 70.0 * plotH;
        double XPos(double pos) => left + (pos - _minCh) / (_maxCh - _minCh) * plotW;

        for (int dbm = -30; dbm >= -100; dbm -= 10)
        {
            double y = Y(dbm);
            dc.DrawLine(gridPen, new Point(left, y), new Point(w - right, y));
            var t = Text(dbm.ToString(), 9.5 * fs, axis, ppd);
            dc.DrawText(t, new Point(left - t.Width - 4, y - t.Height / 2));
        }

        foreach (int ch in _labels)
        {
            var t = Text(ch.ToString(), 9.5 * fs, axis, ppd);
            dc.DrawText(t, new Point(XPos(Pos(ch)) - t.Width / 2, h - bottom + 4));
        }

        if (_entries.Count == 0)
        {
            var empty = Text(Localization.Loc.F("graph.noNetworks", _band), 12 * fs, axis, ppd);
            dc.DrawText(empty, new Point((w - empty.Width) / 2, (h - empty.Height) / 2));
            return;
        }

        bool hasSelection = _selectedKeys.Count > 0;

        // Selected networks draw last so they sit on top of everything else.
        foreach (var e in _entries.OrderBy(x => _selectedKeys.Contains(x.Key)))
        {
            if (e.Channel <= 0 || e.CenterChannel <= 0) continue;

            bool isSelected = _selectedKeys.Contains(e.Key);
            var color = GraphPalette.ColorFor(e.Bssid);
            byte fillAlpha = e.IsStale ? (byte)0x14
                : isSelected ? (byte)0x80
                : hasSelection ? (byte)0x20
                : (byte)0x48;
            byte lineAlpha = e.IsStale ? (byte)0x50
                : hasSelection && !isSelected ? (byte)0x58
                : (byte)0xFF;
            var lineBrush = new SolidColorBrush(Color.FromArgb(lineAlpha, color.R, color.G, color.B));
            var fill = new SolidColorBrush(Color.FromArgb(fillAlpha, color.R, color.G, color.B));
            var stroke = new Pen(lineBrush, isSelected ? 3.0 : e.IsConnected ? 2.5 : 1.5);

            // Channel numbers step 5 MHz, so a span of W MHz covers W/10
            // channel numbers to each side of the bonded center. Map the
            // center channel number to its axis position once, then span in
            // position space — keeps edges linear around the channel-14 quirk.
            double halfWidth = e.ChannelWidthMhz / 10.0;
            double centerPos = Pos(e.CenterChannel);
            double xL = XPos(centerPos - halfWidth), xC = XPos(centerPos), xR = XPos(centerPos + halfWidth);
            double yBase = Y(-100);
            double yTop = Y(Math.Clamp(e.Rssi, -100, -30));
            // Control-point height chosen so the bezier's apex lands on yTop.
            double yCtrl = (yTop - 0.25 * yBase) / 0.75;

            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(xL, yBase), isFilled: true, isClosed: true);
                g.BezierTo(
                    new Point(xC - (xC - xL) * 0.4, yCtrl),
                    new Point(xC + (xR - xC) * 0.4, yCtrl),
                    new Point(xR, yBase), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(fill, stroke, geo);

            var name = ShowAdapterIndex ? $"{e.DisplayName} [{e.AdapterIndex}]" : e.DisplayName;
            var label = Text(name, (isSelected ? 12 : 10.5) * fs, lineBrush, ppd);
            double lx = Math.Clamp(xC - label.Width / 2, left, Math.Max(left, w - right - label.Width));
            dc.DrawText(label, new Point(lx, Math.Max(2, yTop - label.Height - 1)));
        }
    }
}
