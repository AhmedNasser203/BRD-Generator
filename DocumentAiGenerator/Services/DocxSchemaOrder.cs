using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

namespace DocumentAiGenerator.Services;

/// <summary>
/// WordprocessingML property containers accept their children only in the order the schema defines. Word silently
/// drops every child that comes after an out-of-order one, which is how an Arabic document built with bidi/rtl on
/// every paragraph still opened left-to-right, with the cell shading gone. Building the properties in the natural
/// reading order stays readable, so the order is repaired here once, just before the part is saved.
/// </summary>
public static class DocxSchemaOrder
{
    private static readonly string[] RunPropertyOrder =
    {
        "rStyle", "rFonts", "b", "bCs", "i", "iCs", "caps", "smallCaps", "strike", "dstrike", "outline", "shadow",
        "emboss", "imprint", "noProof", "snapToGrid", "vanish", "webHidden", "color", "spacing", "w", "kern",
        "position", "sz", "szCs", "highlight", "u", "effect", "bdr", "shd", "fitText", "vertAlign", "rtl", "cs",
        "em", "lang", "eastAsianLayout", "specVanish", "oMath"
    };

    private static readonly string[] ParagraphPropertyOrder =
    {
        "pStyle", "keepNext", "keepLines", "pageBreakBefore", "framePr", "widowControl", "numPr",
        "suppressLineNumbers", "pBdr", "shd", "tabs", "suppressAutoHyphens", "kinsoku", "wordWrap",
        "overflowPunct", "topLinePunct", "autoSpaceDE", "autoSpaceDN", "bidi", "adjustRightInd", "snapToGrid",
        "spacing", "ind", "contextualSpacing", "mirrorIndents", "suppressOverlap", "jc", "textDirection",
        "textAlignment", "textboxTightWrap", "outlineLvl", "divId", "cnfStyle", "rPr", "sectPr", "pPrChange"
    };

    private static readonly string[] TablePropertyOrder =
    {
        "tblStyle", "tblpPr", "tblOverlap", "bidiVisual", "tblStyleRowBandSize", "tblStyleColBandSize", "tblW",
        "jc", "tblCellSpacing", "tblInd", "tblBorders", "shd", "tblLayout", "tblCellMar", "tblLook", "tblCaption",
        "tblDescription", "tblPrChange"
    };

    private static readonly string[] TableRowPropertyOrder =
    {
        "cnfStyle", "divId", "gridBefore", "gridAfter", "wBefore", "wAfter", "cantSplit", "trHeight", "tblHeader",
        "tblCellSpacing", "jc", "hidden", "ins", "del", "trPrChange"
    };

    private static readonly string[] TableCellPropertyOrder =
    {
        "cnfStyle", "tcW", "gridSpan", "hMerge", "vMerge", "tcBorders", "shd", "noWrap", "tcMar", "textDirection",
        "tcFitText", "vAlign", "hideMark", "headers", "cellIns", "cellDel", "cellMerge", "tcPrChange"
    };

    private static readonly string[] SideOrder = { "top", "start", "left", "bottom", "end", "right", "insideH", "insideV", "tl2br", "tr2bl" };

    private static readonly string[] SectionPropertyOrder =
    {
        "headerReference", "footerReference", "footnotePr", "endnotePr", "type", "pgSz", "pgMar", "paperSrc",
        "pgBorders", "lnNumType", "pgNumType", "cols", "formProt", "vAlign", "noEndnote", "titlePg",
        "textDirection", "bidi", "rtlGutter", "docGrid", "printerSettings", "sectPrChange"
    };

    private static readonly Dictionary<string, string[]> OrderByContainer = new()
    {
        ["rPr"] = RunPropertyOrder,
        ["pPr"] = ParagraphPropertyOrder,
        ["tblPr"] = TablePropertyOrder,
        ["trPr"] = TableRowPropertyOrder,
        ["tcPr"] = TableCellPropertyOrder,
        ["tblBorders"] = SideOrder,
        ["tcBorders"] = SideOrder,
        ["tblCellMar"] = SideOrder,
        ["tcMar"] = SideOrder,
        ["pBdr"] = SideOrder,
        ["sectPr"] = SectionPropertyOrder
    };

    /// <summary>Reorders every property container under <paramref name="root"/> into schema order.</summary>
    public static void Normalize(OpenXmlElement root)
    {
        foreach (var element in root.Descendants<OpenXmlElement>().ToList())
        {
            if (!OrderByContainer.TryGetValue(element.LocalName, out var order)) continue;

            var children = element.ChildElements.ToList();
            var sorted = children
                .OrderBy(child => Array.IndexOf(order, child.LocalName) is var index && index >= 0 ? index : int.MaxValue)
                .ToList();
            if (children.SequenceEqual(sorted)) continue;

            foreach (var child in children) child.Remove();
            foreach (var child in sorted) element.AppendChild(child);
        }
    }

    /// <summary>Normalizes the document body together with its headers and footers.</summary>
    public static void Normalize(MainDocumentPart mainPart)
    {
        if (mainPart.Document is not null) Normalize(mainPart.Document);
        foreach (var header in mainPart.HeaderParts)
            if (header.Header is not null) Normalize(header.Header);
        foreach (var footer in mainPart.FooterParts)
            if (footer.Footer is not null) Normalize(footer.Footer);
        if (mainPart.StyleDefinitionsPart?.Styles is not null) Normalize(mainPart.StyleDefinitionsPart.Styles);
    }
}
