using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using DColor = System.Drawing.Color;

namespace KeyTonesWin;

/// <summary>
/// Draws the app icon: a small 3D keyboard keycap with a "K". The muted variant is a
/// grey, pressed-down key. Palette and geometry are constants so they are easy to tune.
/// </summary>
public static class TrayIconRenderer
{
    // Palette (active)
    private static readonly DColor ActiveSkirtTop = DColor.FromArgb(0x24, 0x56, 0xC4);
    private static readonly DColor ActiveSkirtBottom = DColor.FromArgb(0x17, 0x3B, 0x8C);
    private static readonly DColor ActiveFaceTop = DColor.FromArgb(0x74, 0xB4, 0xFF);
    private static readonly DColor ActiveFaceBottom = DColor.FromArgb(0x2F, 0x7B, 0xF6);
    private static readonly DColor ActiveLetter = DColor.FromArgb(0xFF, 0xFF, 0xFF);

    // Palette (muted)
    private static readonly DColor MutedSkirtTop = DColor.FromArgb(0x6C, 0x6C, 0x72);
    private static readonly DColor MutedSkirtBottom = DColor.FromArgb(0x50, 0x50, 0x56);
    private static readonly DColor MutedFaceTop = DColor.FromArgb(0xBD, 0xBD, 0xC3);
    private static readonly DColor MutedFaceBottom = DColor.FromArgb(0x98, 0x98, 0x9F);
    private static readonly DColor MutedLetter = DColor.FromArgb(0xF4, 0xF4, 0xF4);

    // Geometry, as fractions of the icon size
    private const float SkirtLeft = 0.05f, SkirtRight = 0.95f, SkirtTopY = 0.12f, SkirtBottomY = 0.97f, SkirtRadius = 0.20f;
    private const float FaceLeft = 0.13f, FaceRight = 0.87f, FaceRadius = 0.16f;
    private const float FaceTopRaised = 0.04f, FaceBottomRaised = 0.78f;
    private const float FaceTopPressed = 0.15f, FaceBottomPressed = 0.89f;
    private const float LetterSize = 0.56f;
    private const float HighlightSpan = 0.60f;
    private const int HighlightMinSize = 24;
    private const int HighlightAlpha = 102; // 40%

    public static Bitmap RenderBitmap(int size, bool muted)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(DColor.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        float s = size;
        var skirtTop = muted ? MutedSkirtTop : ActiveSkirtTop;
        var skirtBottom = muted ? MutedSkirtBottom : ActiveSkirtBottom;
        var faceTop = muted ? MutedFaceTop : ActiveFaceTop;
        var faceBottom = muted ? MutedFaceBottom : ActiveFaceBottom;
        var letterColor = muted ? MutedLetter : ActiveLetter;

        var skirt = new RectangleF(SkirtLeft * s, SkirtTopY * s, (SkirtRight - SkirtLeft) * s, (SkirtBottomY - SkirtTopY) * s);
        using (var path = RoundedRect(skirt, SkirtRadius * s))
        using (var brush = new LinearGradientBrush(skirt, skirtTop, skirtBottom, LinearGradientMode.Vertical))
            g.FillPath(brush, path);

        float fy0 = (muted ? FaceTopPressed : FaceTopRaised) * s;
        float fy1 = (muted ? FaceBottomPressed : FaceBottomRaised) * s;
        var face = new RectangleF(FaceLeft * s, fy0, (FaceRight - FaceLeft) * s, fy1 - fy0);
        using (var path = RoundedRect(face, FaceRadius * s))
        using (var brush = new LinearGradientBrush(face, faceTop, faceBottom, LinearGradientMode.Vertical))
            g.FillPath(brush, path);

        if (size >= HighlightMinSize)
        {
            float thick = Math.Max(1f, s / 32f);
            float span = face.Width * HighlightSpan;
            float x0 = face.Left + (face.Width - span) / 2f;
            using var pen = new Pen(DColor.FromArgb(HighlightAlpha, 255, 255, 255), thick);
            float y = face.Top + thick * 1.5f;
            g.DrawLine(pen, x0, y, x0 + span, y);
        }

        using (var font = new Font("Segoe UI", LetterSize * s, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
        using (var text = new GraphicsPath())
        {
            text.AddString("K", font.FontFamily, (int)font.Style, font.Size, new PointF(0, 0), StringFormat.GenericTypographic);
            var b = text.GetBounds();
            // Center on the glyph's own bounds, not the font line box.
            using var move = new Matrix();
            move.Translate(face.Left + (face.Width - b.Width) / 2f - b.Left,
                           face.Top + (face.Height - b.Height) / 2f - b.Top);
            text.Transform(move);
            using var brush = new SolidBrush(letterColor);
            g.FillPath(brush, text);
        }

        return bmp;
    }

    public static Icon CreateIcon(int size, bool muted)
    {
        using var bmp = RenderBitmap(size, muted);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public static System.Windows.Media.ImageSource CreateImageSource(int size, bool muted)
    {
        using var bmp = RenderBitmap(size, muted);
        var data = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var source = BitmapSource.Create(size, size, 96, 96,
                System.Windows.Media.PixelFormats.Bgra32, null, data.Scan0, data.Stride * size, data.Stride);
            source.Freeze();
            return source;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2f;
        var p = new GraphicsPath();
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
