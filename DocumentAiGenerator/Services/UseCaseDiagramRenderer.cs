using DocumentAiGenerator.Models;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Draws the «مخطط حالات الاستخدام» picture of a BRS: the actors on the right (the document is right-to-left),
/// the system boundary with one ellipse per use case, and a line from each actor to the use cases it performs.
/// Actors come from each use case's role; Arabic text is shaped with HarfBuzz so letters join correctly.
/// </summary>
public static class UseCaseDiagramRenderer
{
    private const int Width = 1400;
    private const float BoundaryLeft = 60;
    private const float BoundaryRight = 1050;
    private const float EllipseWidth = 600;
    private const float EllipseHeight = 110;
    private const float RowSpacing = 150;
    private const float TopMargin = 130;
    private const float ActorX = 1230;

    private static readonly char[] RoleSeparators = { '،', ',', '/', '؛', ';' };

    public sealed record Diagram(byte[] Png, int Width, int Height);

    public static Diagram? Render(string systemName, IReadOnlyList<UseCaseDetailDto> useCases)
    {
        if (useCases.Count == 0) return null;

        var actorsByUseCase = useCases.Select(ActorsOf).ToList();
        var actors = actorsByUseCase.SelectMany(a => a).Distinct().ToList();
        // Each actor needs about 200 px for the figure and a two-line name, or neighbouring actors overlap.
        var height = (int)Math.Max(TopMargin + useCases.Count * RowSpacing + 40, 60 + actors.Count * 200);

        // The typeface must contain Arabic glyphs; the system default often does not.
        using var typeface = SKFontManager.Default.MatchCharacter('ع') ?? SKTypeface.Default;
        using var shaper = new SKShaper(typeface);
        using var titleFont = new SKFont(typeface, 34) { Embolden = true };
        using var textFont = new SKFont(typeface, 26);
        using var linePaint = new SKPaint { Color = new SKColor(0x1F, 0x4E, 0x79), IsAntialias = true, StrokeWidth = 3, Style = SKPaintStyle.Stroke };
        using var fillPaint = new SKPaint { Color = new SKColor(0xEA, 0xF2, 0xFA), IsAntialias = true, Style = SKPaintStyle.Fill };
        using var textPaint = new SKPaint { Color = new SKColor(0x22, 0x2A, 0x35), IsAntialias = true };

        using var surface = SKSurface.Create(new SKImageInfo(Width, height));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);

        // System boundary with the system name as its title.
        canvas.DrawRect(new SKRect(BoundaryLeft, 30, BoundaryRight, height - 20), linePaint);
        canvas.DrawShapedText(shaper, systemName, (BoundaryLeft + BoundaryRight) / 2, 85, SKTextAlign.Center, titleFont, textPaint);

        var ellipseCenterX = (BoundaryLeft + BoundaryRight) / 2;
        var ellipseCenters = new List<SKPoint>();
        for (var i = 0; i < useCases.Count; i++)
        {
            var center = new SKPoint(ellipseCenterX, TopMargin + RowSpacing / 2 + i * RowSpacing);
            ellipseCenters.Add(center);
            var rect = SKRect.Create(center.X - EllipseWidth / 2, center.Y - EllipseHeight / 2, EllipseWidth, EllipseHeight);
            canvas.DrawOval(rect, fillPaint);
            canvas.DrawOval(rect, linePaint);

            var lines = Wrap(useCases[i].Title, textFont, EllipseWidth - 70).Take(2).ToList();
            var firstBaseline = center.Y + 9 - (lines.Count - 1) * 17;
            for (var l = 0; l < lines.Count; l++)
                canvas.DrawShapedText(shaper, lines[l], center.X, firstBaseline + l * 34, SKTextAlign.Center, textFont, textPaint);
        }

        // Actors spread over the height of the boundary, each linked to its use cases.
        var actorSpacing = (height - 60f) / Math.Max(1, actors.Count);
        for (var a = 0; a < actors.Count; a++)
        {
            var head = new SKPoint(ActorX, 60 + actorSpacing * a + actorSpacing / 2 - 60);
            DrawActor(canvas, head, linePaint);
            foreach (var (line, index) in Wrap(actors[a], textFont, 300).Take(2).Select((t, k) => (t, k)))
                canvas.DrawShapedText(shaper, line, head.X, head.Y + 140 + index * 32, SKTextAlign.Center, textFont, textPaint);

            var hand = new SKPoint(head.X - 40, head.Y + 55);
            for (var u = 0; u < useCases.Count; u++)
            {
                if (!actorsByUseCase[u].Contains(actors[a])) continue;
                canvas.DrawLine(hand, new SKPoint(ellipseCenters[u].X + EllipseWidth / 2, ellipseCenters[u].Y), linePaint);
            }
        }

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return new Diagram(data.ToArray(), Width, height);
    }

    private static List<string> ActorsOf(UseCaseDetailDto useCase)
    {
        var roles = (useCase.Role ?? string.Empty)
            .Split(RoleSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(r => r.Length > 0)
            .Distinct()
            .ToList();
        return roles.Count > 0 ? roles : new List<string> { "المستخدم" };
    }

    private static void DrawActor(SKCanvas canvas, SKPoint head, SKPaint paint)
    {
        canvas.DrawCircle(head.X, head.Y + 20, 20, paint);
        canvas.DrawLine(head.X, head.Y + 40, head.X, head.Y + 85, paint);
        canvas.DrawLine(head.X - 40, head.Y + 55, head.X + 40, head.Y + 55, paint);
        canvas.DrawLine(head.X, head.Y + 85, head.X - 28, head.Y + 115, paint);
        canvas.DrawLine(head.X, head.Y + 85, head.X + 28, head.Y + 115, paint);
    }

    private static IEnumerable<string> Wrap(string text, SKFont font, float maxWidth)
    {
        var line = string.Empty;
        foreach (var word in (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && font.MeasureText(candidate) > maxWidth)
            {
                yield return line;
                line = word;
            }
            else
            {
                line = candidate;
            }
        }
        if (line.Length > 0) yield return line;
    }
}
