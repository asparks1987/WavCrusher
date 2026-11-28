using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using WavCrusher.WavPack.Playback;

namespace WavCrusher.WinForms.Playback;

internal static class RetroPlayerTheme
{
    public static Color Deck { get; } = Color.FromArgb(39, 47, 48);
    public static Color Mist { get; } = Color.FromArgb(224, 230, 226);
    public static Color Screen { get; } = Color.FromArgb(12, 16, 19);
    public static Color Readout { get; } = Color.FromArgb(223, 232, 226);
    public static Color Phosphor { get; } = Color.FromArgb(146, 249, 128);
    public static Font ReadoutFont { get; } = new("Consolas", 9.5f);
    public static Font QueueFont { get; } = new("Segoe UI", 10f);
    public static Font TrackFont { get; } = new("Segoe UI Semibold", 21f);

    public static void StyleReadout(Label label, bool accent = false)
    {
        label.BackColor = Screen;
        label.ForeColor = accent ? Phosphor : Readout;
        label.Font = ReadoutFont;
    }

    public static void DrawTab(object? sender, DrawItemEventArgs e)
    {
        if (sender is not TabControl tabs || e.Index < 0)
            return;
        bool selected = e.Index == tabs.SelectedIndex;
        using var fill = new SolidBrush(selected ? Mist : Deck);
        e.Graphics.FillRectangle(fill, e.Bounds);
        if (selected)
        {
            using var accent = new SolidBrush(Color.FromArgb(70, 126, 91));
            e.Graphics.FillRectangle(accent, e.Bounds.Left + 8, e.Bounds.Bottom - 4, e.Bounds.Width - 16, 2);
        }
        TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, QueueFont, e.Bounds,
            selected ? Screen : Readout, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    public static void PaintCabinetBackground(Control control, Graphics graphics)
    {
        // Draw the original gradient at the control's offset instead of painting
        // a second, differently colored rectangle behind the control.
        using var backing = new SolidBrush(Deck);
        graphics.FillRectangle(backing, control.ClientRectangle);
        Control? ancestor = control.Parent;
        Point offset = control.Location;
        while (ancestor is not null && ancestor is not RetroCabinet)
        {
            offset.Offset(ancestor.Left, ancestor.Top);
            ancestor = ancestor.Parent;
        }
        if (ancestor is RetroCabinet cabinet)
        {
            var state = graphics.Save();
            graphics.TranslateTransform(-offset.X, -offset.Y);
            cabinet.PaintSurface(graphics);
            graphics.Restore(state);
        }
    }

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class RetroCabinet : Panel
{
    public RetroCabinet()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        PaintSurface(e.Graphics);
    }

    internal void PaintSurface(Graphics graphics)
    {
        if (ClientSize.Width < 7 || ClientSize.Height < 7)
            return;

        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var outline = new RectangleF(1, 1, ClientSize.Width - 3, ClientSize.Height - 3);
        using var shell = RetroPlayerTheme.Rounded(outline, 16);
        using var metal = new LinearGradientBrush(outline, Color.White, Color.Black, LinearGradientMode.Vertical)
        {
            InterpolationColors = new ColorBlend
            {
                Positions = [0f, 0.13f, 0.54f, 0.88f, 1f],
                Colors = [
                    Color.FromArgb(245, 249, 246), Color.FromArgb(192, 206, 205), Color.FromArgb(213, 223, 218),
                    Color.FromArgb(149, 164, 164), Color.FromArgb(108, 125, 128)
                ]
            }
        };
        graphics.FillPath(metal, shell);
        using var rim = new Pen(Color.FromArgb(91, 114, 115), 1.5f);
        graphics.DrawPath(rim, shell);
        using var highlight = new Pen(Color.FromArgb(181, 255, 255, 255));
        graphics.DrawLine(highlight, 17, 3, ClientSize.Width - 18, 3);
    }
}

internal sealed class RetroTransportButton : Button
{
    private readonly bool primary;
    private bool hovering;
    private bool pressed;

    public RetroTransportButton(bool primary)
    {
        this.primary = primary;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Size = primary ? new Size(68, 52) : new Size(45, 37);
        Margin = primary ? new Padding(3, 0, 6, 0) : new Padding(3, 7, 3, 0);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovering = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovering = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width < 8 || ClientSize.Height < 8)
            return;
        RetroPlayerTheme.PaintCabinetBackground(this, e.Graphics);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var face = new RectangleF(2, 1, ClientSize.Width - 5, ClientSize.Height - 4);
        using var shape = RetroPlayerTheme.Rounded(face, primary ? 26 : 13);
        using var surface = new LinearGradientBrush(face,
            hovering ? Color.FromArgb(250, 255, 246) : Color.FromArgb(234, 243, 238),
            pressed ? Color.FromArgb(123, 146, 146) : Color.FromArgb(155, 173, 169), LinearGradientMode.Vertical);
        using var edge = new Pen(Color.FromArgb(94, 116, 114), 1.5f);
        e.Graphics.FillPath(surface, shape);
        e.Graphics.DrawPath(edge, shape);

        float x = ClientSize.Width / 2f;
        float y = ClientSize.Height / 2f - 1;
        using var glyph = new SolidBrush(Enabled ? Color.FromArgb(22, 40, 37) : Color.FromArgb(97, 110, 107));
        switch (Text)
        {
            case "Pause":
                e.Graphics.FillRectangle(glyph, x - 8, y - 9, 5, 18);
                e.Graphics.FillRectangle(glyph, x + 3, y - 9, 5, 18);
                break;
            case "Stop":
                e.Graphics.FillRectangle(glyph, x - 5, y - 5, 10, 10);
                break;
            case "Previous":
                e.Graphics.FillRectangle(glyph, x - 7, y - 6, 2, 12);
                e.Graphics.FillPolygon(glyph, [new PointF(x - 4, y), new PointF(x + 6, y - 6), new PointF(x + 6, y + 6)]);
                break;
            case "Next":
                e.Graphics.FillRectangle(glyph, x + 5, y - 6, 2, 12);
                e.Graphics.FillPolygon(glyph, [new PointF(x + 4, y), new PointF(x - 6, y - 6), new PointF(x - 6, y + 6)]);
                break;
            default:
                e.Graphics.FillPolygon(glyph, [new PointF(x - 6, y - 10), new PointF(x - 6, y + 10), new PointF(x + 10, y)]);
                break;
        }
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -7, -7));
    }

}

internal sealed class RetroSlider : TrackBar
{
    private const int ReflectedNotify = 0x204E;
    private const int CustomDrawCode = -12;
    private const uint PrePaint = 0x00000001;
    private const uint ItemPrePaint = 0x00010001;
    private const int NotifyItemDraw = 0x00000020;
    private const int SkipDefault = 0x00000004;
    private const int GetThumbRectangle = 0x0419;
    private const int GetChannelRectangle = 0x041A;

    public RetroSlider()
    {
        AutoSize = false;
    }

    protected override void OnValueChanged(EventArgs e)
    {
        base.OnValueChanged(e);
        Invalidate();
    }

    protected override void WndProc(ref Message m)
    {
        // Handle only the native paint notifications. Hit testing, dragging,
        // keyboard input, and accessibility stay with the Windows trackbar.
        if (m.Msg == ReflectedNotify && m.LParam != IntPtr.Zero && !SystemInformation.HighContrast)
        {
            var header = Marshal.PtrToStructure<NotificationHeader>(m.LParam);
            if (header.Code == CustomDrawCode)
            {
                var drawing = Marshal.PtrToStructure<CustomDrawPrefix>(m.LParam);
                if (drawing.Stage == PrePaint && drawing.DeviceContext != IntPtr.Zero)
                {
                    using var graphics = Graphics.FromHdc(drawing.DeviceContext);
                    PaintSlider(graphics);
                    m.Result = (IntPtr)NotifyItemDraw;
                    return;
                }
                if (drawing.Stage == ItemPrePaint)
                {
                    m.Result = (IntPtr)SkipDefault;
                    return;
                }
            }
        }

        base.WndProc(ref m);
    }

    private void PaintSlider(Graphics graphics)
    {
        RetroPlayerTheme.PaintCabinetBackground(this, graphics);
        if (ClientSize.Width < 18 || ClientSize.Height < 10)
            return;

        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        GetPartRectangle(Handle, GetChannelRectangle, IntPtr.Zero, out var channel);
        GetPartRectangle(Handle, GetThumbRectangle, IntPtr.Zero, out var thumb);
        float scale = DeviceDpi / 96f;
        float thumbWidth = Math.Min(ClientSize.Width / 2f, 15f * scale);
        float thumbHeight = Math.Min(ClientSize.Height - 4f, 17f * scale);
        float inset = thumbWidth / 2 + scale;
        float left = Math.Clamp((float)channel.Left, inset, ClientSize.Width - inset);
        float right = Math.Clamp((float)channel.Right, inset, ClientSize.Width - inset);
        if (right - left < 1)
        {
            left = inset;
            right = ClientSize.Width - inset;
        }
        if (right - left < 1)
            return;

        float halfHeight = thumbHeight / 2 + 1;
        float centerY = thumb.Bottom > thumb.Top
            ? Math.Clamp((thumb.Top + thumb.Bottom) / 2f, halfHeight, ClientSize.Height - halfHeight)
            : ClientSize.Height / 2f;
        float valueX = thumb.Right > thumb.Left
            ? Math.Clamp((thumb.Left + thumb.Right) / 2f, left, right)
            : left + (right - left) * (Value - Minimum) / Math.Max(1, Maximum - Minimum);

        float grooveHeight = Math.Min(thumbHeight / 2, 7f * scale);
        var groove = new RectangleF(left, centerY - grooveHeight / 2, right - left, grooveHeight);
        using var rail = RetroPlayerTheme.Rounded(groove, grooveHeight / 2);
        using var recess = new LinearGradientBrush(groove, Color.FromArgb(27, 44, 44), Color.FromArgb(65, 84, 84),
            LinearGradientMode.Vertical);
        graphics.FillPath(recess, rail);
        if (valueX - left >= 1)
        {
            var state = graphics.Save();
            graphics.SetClip(rail, CombineMode.Intersect);
            using var fill = new SolidBrush(Enabled ? Color.FromArgb(122, 211, 128) : Color.FromArgb(122, 151, 142));
            graphics.FillRectangle(fill, left, groove.Top, valueX - left, groove.Height);
            graphics.Restore(state);
        }
        using var railEdge = new Pen(Color.FromArgb(83, 107, 105));
        graphics.DrawPath(railEdge, rail);

        var cap = new RectangleF(valueX - thumbWidth / 2, centerY - thumbHeight / 2, thumbWidth, thumbHeight);
        using var thumbShape = RetroPlayerTheme.Rounded(cap, 5 * scale);
        using var metal = new LinearGradientBrush(cap,
            Enabled ? Color.FromArgb(243, 251, 245) : Color.FromArgb(201, 214, 211),
            Color.FromArgb(143, 166, 163), LinearGradientMode.Vertical);
        using var bezel = new Pen(Color.FromArgb(74, 97, 96));
        graphics.FillPath(metal, thumbShape);
        graphics.DrawPath(bezel, thumbShape);
        using var detail = new Pen(Color.FromArgb(105, 130, 126));
        graphics.DrawLine(detail, valueX, cap.Top + cap.Height * 0.28f, valueX, cap.Bottom - cap.Height * 0.28f);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(ClientRectangle, -2, -2));
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetPartRectangle(IntPtr window, int message, IntPtr parameter, out NativeRectangle rectangle);

    [StructLayout(LayoutKind.Sequential)]
    private struct NotificationHeader
    {
        public IntPtr Window;
        public UIntPtr Identifier;
        public int Code;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CustomDrawPrefix
    {
        public NotificationHeader Header;
        public uint Stage;
        public IntPtr DeviceContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}

internal sealed class RetroSignalDisplay : Control
{
    private const int WindowSize = 256;
    private const int Columns = 192;
    private const int Rows = 80;
    private readonly Bitmap history = new(Columns, Rows);
    private readonly byte[] capture = new byte[WindowSize * 8];
    private readonly double[] real = new double[WindowSize];
    private readonly double[] imaginary = new double[WindowSize];
    private readonly double[] window = new double[WindowSize];
    private readonly int[] bands = new int[Rows];
    private PlaybackSession? lastSession;
    private long version;
    private int nextColumn;
    private bool hasSignal;

    public RetroSignalDisplay()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        BackColor = RetroPlayerTheme.Screen;
        for (int i = 0; i < WindowSize; i++)
            window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (WindowSize - 1));
        for (int y = 0; y < Rows; y++)
            bands[y] = Math.Clamp((int)Math.Pow(WindowSize / 2, 1 - (double)y / (Rows - 1)), 1, WindowSize / 2 - 1);
    }

    public void UpdateSignal(PlaybackSession session, PcmFormat format)
    {
        if (!ReferenceEquals(lastSession, session))
        {
            lastSession = session;
            version = 0;
            nextColumn = 0;
            hasSignal = false;
            using var initial = Graphics.FromImage(history);
            initial.Clear(Color.FromArgb(9, 10, 22));
        }
        if (!session.TryReadSignal(capture, ref version, out int frames))
            return;

        Array.Clear(real);
        Array.Clear(imaginary);
        int sampleBytes = format.Bits / 8;
        for (int i = 0; i < frames; i++)
        {
            int index = i * format.FrameBytes;
            double sample = ReadSample(capture.AsSpan(index, sampleBytes), format.IsFloat);
            if (format.Channels == 2)
            {
                double right = ReadSample(capture.AsSpan(index + sampleBytes, sampleBytes), format.IsFloat);
                if (Math.Abs(right) > Math.Abs(sample))
                    sample = right;
            }
            real[i] = sample * window[i];
        }
        Transform();
        for (int y = 0; y < Rows; y++)
        {
            int bin = bands[y];
            double amplitude = 4 * Math.Sqrt(real[bin] * real[bin] + imaginary[bin] * imaginary[bin]) / WindowSize;
            double intensity = Math.Clamp((20 * Math.Log10(Math.Max(amplitude, 1e-8)) + 79) / 68, 0, 1);
            history.SetPixel(nextColumn, y, HeatColor((double)y / (Rows - 1), intensity));
        }
        nextColumn = (nextColumn + 1) % Columns;
        hasSignal = true;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width < 20 || ClientSize.Height < 24)
            return;
        var panel = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        using var field = new LinearGradientBrush(panel, Color.FromArgb(12, 24, 58), Color.FromArgb(61, 10, 33),
            LinearGradientMode.Vertical);
        e.Graphics.FillRectangle(field, panel);
        if (hasSignal)
        {
            int tail = Columns - nextColumn;
            int leftWidth = panel.Width * tail / Columns;
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            if (leftWidth > 0)
                e.Graphics.DrawImage(history, new Rectangle(0, 0, leftWidth, panel.Height), nextColumn, 0, tail, Rows, GraphicsUnit.Pixel);
            if (nextColumn > 0)
                e.Graphics.DrawImage(history, new Rectangle(leftWidth, 0, panel.Width - leftWidth, panel.Height), 0, 0, nextColumn, Rows, GraphicsUnit.Pixel);
        }
        using var score = new Pen(Color.FromArgb(31, 166, 187, 222));
        for (int i = 1; i < 8; i++)
        {
            int y = panel.Height * i / 8;
            e.Graphics.DrawLine(score, 0, y, panel.Width, y);
        }
        for (int i = 1; i < 12; i++)
        {
            int x = panel.Width * i / 12;
            e.Graphics.DrawLine(score, x, 0, x, panel.Height);
        }
        using var frame = new Pen(Color.FromArgb(105, 112, 140));
        e.Graphics.DrawRectangle(frame, panel);
        if (!hasSignal)
            TextRenderer.DrawText(e.Graphics, "SIGNAL VIEW  /  STANDBY", RetroPlayerTheme.ReadoutFont, panel, RetroPlayerTheme.Readout,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            history.Dispose();
        base.Dispose(disposing);
    }

    private static double ReadSample(ReadOnlySpan<byte> bytes, bool floating)
    {
        if (floating)
        {
            float value = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes));
            return float.IsFinite(value) ? Math.Clamp(value, -1, 1) : 0;
        }
        return bytes.Length switch
        {
            1 => (bytes[0] - 128) / 128d,
            2 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768d,
            3 => ((bytes[0] | (bytes[1] << 8) | (bytes[2] << 16)) << 8) / 2147483648d,
            _ => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648d
        };
    }

    private void Transform()
    {
        for (int i = 1, j = 0; i < WindowSize; i++)
        {
            int bit = WindowSize >> 1;
            for (; (j & bit) != 0; bit >>= 1)
                j ^= bit;
            j ^= bit;
            if (i < j)
                (real[i], real[j]) = (real[j], real[i]);
        }
        for (int length = 2; length <= WindowSize; length <<= 1)
        {
            int half = length / 2;
            for (int index = 0; index < half; index++)
            {
                double angle = -2 * Math.PI * index / length;
                double cosine = Math.Cos(angle);
                double sine = Math.Sin(angle);
                for (int even = index; even < WindowSize; even += length)
                {
                    int odd = even + half;
                    double r = cosine * real[odd] - sine * imaginary[odd];
                    double im = sine * real[odd] + cosine * imaginary[odd];
                    real[odd] = real[even] - r;
                    imaginary[odd] = imaginary[even] - im;
                    real[even] += r;
                    imaginary[even] += im;
                }
            }
        }
    }

    private static Color HeatColor(double band, double intensity)
    {
        double middle = 1 - Math.Abs(band - 0.5) * 2;
        return Color.FromArgb(
            (int)(9 + (230 * Math.Min(1, band * 2)) * intensity),
            (int)(10 + (35 + 110 * intensity) * intensity),
            (int)(22 + (218 * Math.Max(middle, 1 - band * 2)) * intensity));
    }
}
