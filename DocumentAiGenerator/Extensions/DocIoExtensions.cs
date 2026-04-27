using Syncfusion.DocIO.DLS;

namespace DocumentAiGenerator.Extensions;

/// <summary>
/// Extension methods for Syncfusion DocIO objects
/// </summary>
public static class DocIoExtensions
{
    /// <summary>
    /// Apply right-to-left formatting for Arabic text
    /// </summary>
    public static void ApplyRightToLeft(this IWParagraph para)
    {
        if (para == null) return;

        para.ParagraphFormat.Bidi = true;

        // Set Arabic font for proper rendering
        foreach (var run in para.ChildEntities.OfType<WTextRange>())
        {
            run.CharacterFormat.FontName = "Traditional Arabic";
        }
    }

    /// <summary>
    /// Apply right-to-left formatting for table
    /// </summary>
    public static void ApplyRightToLeft(this WTable table)
    {
        if (table == null) return;

        table.TableFormat.Bidi = true;
    }

    /// <summary>
    /// Add text with RTL support
    /// </summary>
    public static IWTextRange AddText(this IWParagraph para, string text)
    {
        if (para == null) return null!;

        return para.AppendText(text);
    }
}
