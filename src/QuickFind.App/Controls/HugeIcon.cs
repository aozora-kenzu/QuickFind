using System.Collections.Concurrent;
using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Platform;

namespace QuickFind.App.Controls;

/// <summary>
/// Kontrol vektor ringan yang memuat langsung file SVG Hugeicons (Stroke Rounded)
/// dari AvaloniaResource (Assets/Icons/{Name}.svg) dan me-rendernya secara tajam
/// mengikuti Foreground &amp; DPI tanpa dependensi Skia SVG eksternal.
/// </summary>
public sealed class HugeIcon : Control
{
    private static readonly ConcurrentDictionary<string, IReadOnlyList<Geometry>> GeometryCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static readonly StyledProperty<string> IconNameProperty =
        AvaloniaProperty.Register<HugeIcon, string>(nameof(IconName), defaultValue: "file");

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<HugeIcon>();

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<HugeIcon, double>(nameof(StrokeThickness), defaultValue: 1.5);

    public string IconName
    {
        get => GetValue(IconNameProperty);
        set => SetValue(IconNameProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    static HugeIcon()
    {
        AffectsRender<HugeIcon>(IconNameProperty, ForegroundProperty, StrokeThicknessProperty);
        WidthProperty.OverrideDefaultValue<HugeIcon>(15);
        HeightProperty.OverrideDefaultValue<HugeIcon>(15);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (string.IsNullOrWhiteSpace(IconName) || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        IReadOnlyList<Geometry> geometries = GeometryCache.GetOrAdd(IconName.Trim(), LoadIconGeometries);
        if (geometries.Count == 0)
        {
            return;
        }

        IBrush brush = Foreground ?? Brushes.White;
        double scaleX = Bounds.Width / 24.0;
        double scaleY = Bounds.Height / 24.0;
        double scale = Math.Min(scaleX, scaleY);
        double offsetX = (Bounds.Width - 24.0 * scale) / 2.0;
        double offsetY = (Bounds.Height - 24.0 * scale) / 2.0;

        Matrix matrix = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY);
        var pen = new Pen(brush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        using (context.PushTransform(matrix))
        {
            for (int i = 0; i < geometries.Count; i++)
            {
                context.DrawGeometry(null, pen, geometries[i]);
            }
        }
    }

    private static IReadOnlyList<Geometry> LoadIconGeometries(string iconName)
    {
        var list = new List<Geometry>();
        var uri = new Uri($"avares://QuickFind/Assets/Icons/{iconName}.svg");

        try
        {
            if (!AssetLoader.Exists(uri))
            {
                return list;
            }

            using Stream stream = AssetLoader.Open(uri);
            XDocument doc = XDocument.Load(stream);
            if (doc.Root is null)
            {
                return list;
            }

            foreach (XElement el in doc.Root.Descendants())
            {
                string local = el.Name.LocalName;
                if (local.Equals("path", StringComparison.OrdinalIgnoreCase))
                {
                    string? d = el.Attribute("d")?.Value;
                    if (!string.IsNullOrWhiteSpace(d))
                    {
                        if (d.Replace(" ", string.Empty).Equals("M00h24v24H0z", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        list.Add(Geometry.Parse(d));
                    }
                }
                else if (local.Equals("circle", StringComparison.OrdinalIgnoreCase))
                {
                    double cx = ParseDouble(el.Attribute("cx")?.Value);
                    double cy = ParseDouble(el.Attribute("cy")?.Value);
                    double r = ParseDouble(el.Attribute("r")?.Value);
                    if (r > 0)
                    {
                        list.Add(new EllipseGeometry(new Rect(cx - r, cy - r, r * 2, r * 2)));
                    }
                }
                else if (local.Equals("ellipse", StringComparison.OrdinalIgnoreCase))
                {
                    double ecx = ParseDouble(el.Attribute("cx")?.Value);
                    double ecy = ParseDouble(el.Attribute("cy")?.Value);
                    double rx2 = ParseDouble(el.Attribute("rx")?.Value);
                    double ry2 = ParseDouble(el.Attribute("ry")?.Value);
                    if (rx2 > 0 && ry2 > 0)
                    {
                        list.Add(new EllipseGeometry(new Rect(ecx - rx2, ecy - ry2, rx2 * 2, ry2 * 2)));
                    }
                }
                else if (local.Equals("line", StringComparison.OrdinalIgnoreCase))
                {
                    double x1 = ParseDouble(el.Attribute("x1")?.Value);
                    double y1 = ParseDouble(el.Attribute("y1")?.Value);
                    double x2 = ParseDouble(el.Attribute("x2")?.Value);
                    double y2 = ParseDouble(el.Attribute("y2")?.Value);
                    list.Add(new LineGeometry(new Point(x1, y1), new Point(x2, y2)));
                }
                else if (local.Equals("rect", StringComparison.OrdinalIgnoreCase))
                {
                    double x = ParseDouble(el.Attribute("x")?.Value);
                    double y = ParseDouble(el.Attribute("y")?.Value);
                    double w = ParseDouble(el.Attribute("width")?.Value);
                    double h = ParseDouble(el.Attribute("height")?.Value);
                    double rx = ParseDouble(el.Attribute("rx")?.Value);
                    if (w > 0 && h > 0)
                    {
                        list.Add(new RectangleGeometry(new Rect(x, y, w, h), rx, rx));
                    }
                }
            }
        }
        catch
        {
            // Hindari crash jika salah satu SVG gagal diparsing
        }

        return list;
    }

    private static double ParseDouble(string? val)
        => double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
}
