using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Wattson.Desktop;

internal static class Capture
{
    // 只导出两个窗口自身的可见内容，保留实际相对位置，无桌面或其他应用。
    public static void Save(Badge badge, Flyout panel)
    {
        var dpi = VisualTreeHelper.GetDpi(panel);
        Rect Area(Window view) => new(view.PointToScreen(new Point()),
            new Size(view.ActualWidth * dpi.DpiScaleX, view.ActualHeight * dpi.DpiScaleY));
        var card = Area(panel);
        var chip = Area(badge);
        var frame = Rect.Union(card, chip);
        var surface = new DrawingVisual();
        using (var dc = surface.RenderOpen())
        {
            void Draw(Window view, Rect bounds)
            {
                bounds.Offset(-frame.X, -frame.Y);
                dc.DrawRectangle(new VisualBrush((Visual)view.Content)
                    { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(view.RenderSize) }, null, bounds);
            }
            Draw(panel, card);
            Draw(badge, chip);
        }
        var image = new RenderTargetBitmap((int)Math.Ceiling(frame.Width), (int)Math.Ceiling(frame.Height),
            96, 96, PixelFormats.Pbgra32);
        image.Render(surface);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        var folder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "Wattson", "Screenshots"));
        using var file = File.Create(Path.Combine(folder.FullName, $"Wattson-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png"));
        png.Save(file);
    }
}
