using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using EQUILayoutStudio.Models;

namespace EQUILayoutStudio.Services;

public static class EqXmlInspector
{
    public static readonly HashSet<string> KnownVisualElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "Screen", "Label", "Button", "Gauge", "InvSlot", "StaticAnimation", "Decal", "Listbox", "Slider", "TileLayoutBox",
        "Editbox", "Combobox", "Page", "TabBox", "STMLbox", "LayoutBox", "VerticalLayoutBox", "HorizontalLayoutBox", "TextureInfo", "Ui2DAnimation"
    };

    public static XDocument LoadDocument(string filePath)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            IgnoreWhitespace = false,
            IgnoreComments = false
        };

        using var reader = XmlReader.Create(filePath, settings);
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
    }

    public static EqXmlNodeInfo CreateInfo(XElement element)
    {
        var itemName = GetAttributeValue(element, "item");
        var screenId = GetDirectChildValue(element, "ScreenID");
        var lineInfo = element as IXmlLineInfo;

        var suffix = itemName;
        if (string.IsNullOrWhiteSpace(suffix)) suffix = screenId;
        if (string.IsNullOrWhiteSpace(suffix)) suffix = GetDirectChildValue(element, "Text");

        var display = string.IsNullOrWhiteSpace(suffix)
            ? element.Name.LocalName
            : $"{element.Name.LocalName}: {suffix}";

        if (KnownVisualElements.Contains(element.Name.LocalName))
        {
            display = "★ " + display;
        }

        return new EqXmlNodeInfo
        {
            Element = element,
            DisplayName = display,
            ElementType = element.Name.LocalName,
            ItemName = itemName,
            LineNumber = lineInfo.HasLineInfo() ? lineInfo.LineNumber : null
        };
    }

    public static IReadOnlyList<PropertyRow> GetProperties(XElement element)
    {
        var rows = new List<PropertyRow>
        {
            Row("Element Type", element.Name.LocalName),
            Row("item", GetAttributeValue(element, "item")),
            Row("ScreenID", GetDirectChildValue(element, "ScreenID")),
            Row("EQType", GetDirectChildValue(element, "EQType")),
            Row("Text", GetDirectChildValue(element, "Text")),
            Row("TooltipReference", GetDirectChildValue(element, "TooltipReference")),
            Row("Font", GetDirectChildValue(element, "Font")),
            Row("TextColor", GetRgbOrDirectChildValue(element, "TextColor")),
            Row("NoWrap", GetDirectChildValue(element, "NoWrap")),
            Row("AlignCenter", GetDirectChildValue(element, "AlignCenter")),
            Row("AlignRight", GetDirectChildValue(element, "AlignRight")),
            Row("RelativePosition", GetDirectChildValue(element, "RelativePosition")),
            Row("AutoStretch", GetDirectChildValue(element, "AutoStretch")),
            Row("LeftAnchorOffset", GetDirectChildValue(element, "LeftAnchorOffset")),
            Row("TopAnchorOffset", GetDirectChildValue(element, "TopAnchorOffset")),
            Row("RightAnchorOffset", GetDirectChildValue(element, "RightAnchorOffset")),
            Row("BottomAnchorOffset", GetDirectChildValue(element, "BottomAnchorOffset")),
            Row("Style_Transparent", GetDirectChildValue(element, "Style_Transparent")),
            Row("Style_Titlebar", GetDirectChildValue(element, "Style_Titlebar")),
            Row("Style_Closebox", GetDirectChildValue(element, "Style_Closebox")),
            Row("Style_Minimizebox", GetDirectChildValue(element, "Style_Minimizebox")),
            Row("Style_VScroll", GetDirectChildValue(element, "Style_VScroll")),
            Row("Style_HScroll", GetDirectChildValue(element, "Style_HScroll")),
            Row("Location X", GetNestedDirectChildValue(element, "Location", "X")),
            Row("Location Y", GetNestedDirectChildValue(element, "Location", "Y")),
            Row("Size CX", GetNestedDirectChildValue(element, "Size", "CX")),
            Row("Size CY", GetNestedDirectChildValue(element, "Size", "CY")),
            Row("DrawTemplate", GetDirectChildValue(element, "DrawTemplate")),
            Row("Texture", GetDirectChildValue(element, "Texture")),
            Row("Animation", GetDirectChildValue(element, "Animation")),
            Row("Background", GetDirectChildValue(element, "Background")),
            Row("Normal", GetDirectChildValue(element, "Normal")),
            Row("Pressed", GetDirectChildValue(element, "Pressed")),
            Row("IconBackground", GetRgbOrDirectChildValue(element, "IconBackground")),
            Row("BackgroundColor", GetRgbOrDirectChildValue(element, "BackgroundColor")),
            Row("FillColor", GetRgbOrDirectChildValue(element, "FillColor")),
            Row("GaugeColor", GetRgbOrDirectChildValue(element, "GaugeColor")),
            Row("Pieces Count", element.Elements("Pieces").Count().ToString()),
            Row("Child Element Count", element.Elements().Count().ToString()),
            Row("Attribute Count", element.Attributes().Count().ToString())
        };

        foreach (var attribute in element.Attributes())
        {
            if (string.Equals(attribute.Name.LocalName, "item", StringComparison.OrdinalIgnoreCase))
                continue;

            rows.Add(Row($"Attribute: {attribute.Name.LocalName}", attribute.Value));
        }

        var lineInfo = element as IXmlLineInfo;
        if (lineInfo.HasLineInfo())
        {
            rows.Add(Row("Line Number", lineInfo.LineNumber.ToString()));
            rows.Add(Row("Line Position", lineInfo.LinePosition.ToString()));
        }

        return rows;
    }

    public static IReadOnlyList<PropertyRow> GetPieces(XElement element)
    {
        return element.Elements("Pieces")
            .Select((piece, index) => Row($"Piece {index + 1}", piece.Value.Trim()))
            .ToList();
    }

    public static string CreateSummary(XDocument document, string filePath)
    {
        var root = document.Root;
        var allElements = document.Descendants().ToList();
        var visualCount = allElements.Count(e => KnownVisualElements.Contains(e.Name.LocalName));
        var itemCount = allElements.Count(e => !string.IsNullOrWhiteSpace(GetAttributeValue(e, "item")));
        var piecesCount = allElements.Count(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase));

        return $"Loaded {Path.GetFileName(filePath)} | Root: {root?.Name.LocalName ?? "<none>"} | Elements: {allElements.Count} | Known visual elements: {visualCount} | item elements: {itemCount} | Pieces entries: {piecesCount}";
    }







    public static IReadOnlyList<TextureTemplateRow> GetTextureTemplateRows(XDocument document)
        => GetTextureTemplateRows(document.Descendants());

    public static IReadOnlyList<TextureTemplateRow> GetTextureTemplateRows(IEnumerable<XElement> elements)
    {
        var rows = new List<TextureTemplateRow>();
        var all = elements.ToList();
        var itemLookup = all
            .Where(e => !string.IsNullOrWhiteSpace(GetAttributeValue(e, "item")))
            .GroupBy(e => GetAttributeValue(e, "item")!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var templateLikeTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "WindowDrawTemplate", "ButtonDrawTemplate", "GaugeDrawTemplate", "SpellGemDrawTemplate",
            "Ui2DAnimation", "StaticAnimation", "TextureInfo", "Frame", "Frames"
        };

        void Add(string kind, string name, XElement? element, string status, string details)
        {
            rows.Add(new TextureTemplateRow
            {
                Index = rows.Count + 1,
                Kind = kind,
                Name = name,
                SourceElement = element is null ? string.Empty : CreateInfo(element).DisplayName.Replace("★ ", string.Empty),
                Status = status,
                Details = details,
                Element = element
            });
        }

        foreach (var element in all.Where(e => templateLikeTypes.Contains(e.Name.LocalName)))
        {
            var item = GetAttributeValue(element, "item") ?? GetDirectChildValue(element, "ScreenID") ?? element.Name.LocalName;
            Add("Definition", item, element, "Defined", DescribeTextureTemplateDefinition(element));
        }

        foreach (var element in all)
        {
            var drawTemplate = GetDirectChildValue(element, "DrawTemplate")?.Trim();
            if (!string.IsNullOrWhiteSpace(drawTemplate))
            {
                var found = itemLookup.ContainsKey(drawTemplate);
                Add("DrawTemplate ref", drawTemplate, element, found ? "Resolved" : "Missing", found ? "Reference resolves to an item definition in this XML." : "No matching item definition was found in this XML. It may be in another included UI file.");
            }

            foreach (var childName in new[] { "Texture", "Animation", "Background", "Normal", "Pressed", "Flyby", "Disabled" })
            {
                var value = GetDirectChildValue(element, childName)?.Trim();
                if (string.IsNullOrWhiteSpace(value))
                    continue;

                var found = itemLookup.ContainsKey(value);
                Add(childName + " ref", value, element, found ? "Resolved" : "External/Unknown", found ? "Reference resolves to an item definition in this XML." : "Could be a texture filename, external UI include, or unsupported template reference.");
            }
        }

        return rows;
    }

    private static string DescribeTextureTemplateDefinition(XElement element)
    {
        var pieces = new List<string>();
        var texture = GetDirectChildValue(element, "Texture") ?? element.Descendants().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Texture", StringComparison.OrdinalIgnoreCase))?.Value;
        var location = GetLocation(element);
        var size = GetSize(element);
        if (!string.IsNullOrWhiteSpace(texture)) pieces.Add("Texture=" + texture.Trim());
        if (location is not null) pieces.Add($"Location={location.Value.x},{location.Value.y}");
        if (size is not null) pieces.Add($"Size={size.Value.cx}x{size.Value.cy}");
        var frameCount = element.Descendants().Count(e => string.Equals(e.Name.LocalName, "Frames", StringComparison.OrdinalIgnoreCase) || string.Equals(e.Name.LocalName, "Frame", StringComparison.OrdinalIgnoreCase));
        if (frameCount > 0) pieces.Add($"Frames={frameCount}");
        return pieces.Count == 0 ? "Template/texture-related definition found." : string.Join(" | ", pieces);
    }
    public static (int x, int y)? GetElementLocation(XElement element)
    {
        return GetLocation(element);
    }

    public static (int cx, int cy)? GetElementSize(XElement element)
    {
        return GetSize(element);
    }

    public static void SetLocation(XElement element, int x, int y)
    {
        var location = EnsureLocationElement(element);
        var xElement = EnsureChildElement(location, "X", addFirst: true);
        var yElement = EnsureChildElement(location, "Y", afterElement: xElement);
        xElement.Value = x.ToString();
        yElement.Value = y.ToString();
    }

    public static void SetSize(XElement element, int cx, int cy)
    {
        cx = Math.Max(1, cx);
        cy = Math.Max(1, cy);

        var size = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Size", StringComparison.OrdinalIgnoreCase));
        if (size is null)
        {
            size = new XElement("Size", new XElement("CX", cx), new XElement("CY", cy));
            element.Add(size);
            return;
        }

        var cxElement = EnsureChildElement(size, "CX", addFirst: true);
        var cyElement = EnsureChildElement(size, "CY", afterElement: cxElement);
        cxElement.Value = cx.ToString();
        cyElement.Value = cy.ToString();
    }

    private static XElement EnsureLocationElement(XElement element)
    {
        var location = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Location", StringComparison.OrdinalIgnoreCase));
        if (location is not null)
            return location;

        location = new XElement("Location", new XElement("X", 0), new XElement("Y", 0));

        var size = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Size", StringComparison.OrdinalIgnoreCase));
        if (size is not null)
            size.AddBeforeSelf(location);
        else
            element.Add(location);

        return location;
    }

    private static XElement EnsureChildElement(XElement parent, string childName, bool addFirst = false, XElement? afterElement = null)
    {
        var child = parent.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, childName, StringComparison.OrdinalIgnoreCase));
        if (child is not null)
            return child;

        child = new XElement(childName, 0);
        if (afterElement is not null)
            afterElement.AddAfterSelf(child);
        else if (addFirst)
            parent.AddFirst(child);
        else
            parent.Add(child);

        return child;
    }

    public static void OffsetLocation(XElement element, int deltaX, int deltaY)
    {
        var location = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Location", StringComparison.OrdinalIgnoreCase));
        if (location is null)
        {
            location = new XElement("Location", new XElement("X", 0), new XElement("Y", 0));

            var size = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Size", StringComparison.OrdinalIgnoreCase));
            if (size is not null)
                size.AddBeforeSelf(location);
            else
                element.Add(location);
        }

        var xElement = location.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "X", StringComparison.OrdinalIgnoreCase));
        if (xElement is null)
        {
            xElement = new XElement("X", 0);
            location.AddFirst(xElement);
        }

        var yElement = location.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Y", StringComparison.OrdinalIgnoreCase));
        if (yElement is null)
        {
            yElement = new XElement("Y", 0);
            xElement.AddAfterSelf(yElement);
        }

        var currentX = TryParseInt(xElement.Value) ?? 0;
        var currentY = TryParseInt(yElement.Value) ?? 0;
        xElement.Value = (currentX + deltaX).ToString();
        yElement.Value = (currentY + deltaY).ToString();
    }

    public static IReadOnlyList<EqVisualElement> GetVisualElements(XElement previewRoot, bool includePreviewRootLocation = false, bool resolveLayouts = true, bool hideHiddenContainers = true, IReadOnlyDictionary<XElement, string>? activePageByContainer = null, int? previewRootTitlebarHeight = null, ICollection<ValidationIssue>? traversalIssues = null)
    {
        var elements = new List<EqVisualElement>();
        if (previewRoot.Document?.Root is null)
            return elements;

        var itemLookup = CreateItemLookup(previewRoot.Document);
        var rootLocation = includePreviewRootLocation ? (GetLocation(previewRoot) ?? (x: 0, y: 0)) : (x: 0, y: 0);
        var seenDepth = new Dictionary<XElement, int>();
        var layoutTraversal = new ReferenceTraversal("Layout", traversalIssues);
        var sizeTraversal = new PreviewSizeContext(traversalIssues);
        var drawCounter = 0;

        void AddOrReplaceVisual(EqVisualElement visual, int depth)
        {
            // EQ XML sometimes references the same item from both a helper/container screen and
            // the active page itself. Prefer the shallower/direct placement so helper containers
            // such as map toolbars do not steal the final preview position.
            if (seenDepth.TryGetValue(visual.Element, out var existingDepth) && existingDepth < depth)
                return;

            elements.RemoveAll(v => ReferenceEquals(v.Element, visual.Element));
            seenDepth[visual.Element] = depth;
            elements.Add(visual);
        }


        if (KnownVisualElements.Contains(previewRoot.Name.LocalName))
        {
            AddResolved(previewRoot, rootLocation.x, rootLocation.y, isRoot: true, isLayoutControlled: false, hiddenByContainer: false, parentName: null, note: null, parentClientSize: null, depth: 0);
        }
        else
        {
            // Show-all mode passes the XML root, which is not itself a visual element.
            // Walk its direct visual children instead of returning an empty preview.
            var referencedNames = previewRoot.Descendants()
                .Where(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(e.Name.LocalName, "Pages", StringComparison.OrdinalIgnoreCase))
                .Select(e => NormalizePieceName(e.Value))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            // Show-all mode should show real top-level windows, not every Page/TabBox definition as
            // an independent root. Pages and TabBoxes are normally positioned through their owning
            // Screen/TabBox; drawing them directly at XML-root coordinates breaks resolved layout.
            var topLevelContainers = previewRoot.Elements()
                .Where(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
                .Where(e =>
                {
                    var item = GetAttributeValue(e, "item");
                    return string.IsNullOrWhiteSpace(item) || !referencedNames.Contains(item.Trim());
                })
                .ToList();

            if (topLevelContainers.Count == 0)
                topLevelContainers = previewRoot.Elements()
                    .Where(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
                    .ToList();

            if (topLevelContainers.Count == 0)
                topLevelContainers = previewRoot.Elements().Where(e => KnownVisualElements.Contains(e.Name.LocalName)).ToList();

            foreach (var visualChild in topLevelContainers)
            {
                var loc = GetLocation(visualChild) ?? (x: 0, y: 0);
                AddResolved(visualChild, loc.x, loc.y, isRoot: true, isLayoutControlled: false, hiddenByContainer: false, parentName: null, note: "Show all screens/XML-root preview.", parentClientSize: null, depth: 0);
            }
        }

        return elements;

        void AddResolved(XElement element, int absoluteX, int absoluteY, bool isRoot, bool isLayoutControlled, bool hiddenByContainer, string? parentName, string? note, (int cx, int cy)? parentClientSize = null, int depth = 0)
        {
            using var visit = layoutTraversal.Enter(element);
            if (visit is null)
                return;
            // Retain the 3.0.39 shallower/direct placement rule while bounding repeated expansion.
            // A reference cycle is detected before considering a prior visual.
            if (seenDepth.TryGetValue(element, out var priorDepth) && priorDepth <= depth)
                return;
            AddResolvedCore(element, absoluteX, absoluteY, isRoot, isLayoutControlled, hiddenByContainer, parentName, note, parentClientSize, depth);
        }

        void AddResolvedCore(XElement element, int absoluteX, int absoluteY, bool isRoot, bool isLayoutControlled, bool hiddenByContainer, string? parentName, string? note, (int cx, int cy)? parentClientSize, int depth)
        {
            if (!KnownVisualElements.Contains(element.Name.LocalName))
                return;

            var size = GetAnchorAwareSize(element, parentClientSize, itemLookup, sizeTraversal);
            var ownLoc = isRoot ? (x: 0, y: 0) : (GetAnchorAwareLocation(element, parentClientSize) ?? GetAnchorLocation(element) ?? (x: 0, y: 0));
            var x = isRoot ? absoluteX : absoluteX + ownLoc.x;
            var y = isRoot ? absoluteY : absoluteY + ownLoc.y;
            var isHiddenContainer = IsHiddenContainer(element);
            var nowHidden = hiddenByContainer || (hideHiddenContainers && isHiddenContainer && !isRoot);

            if (size is not null && !(hideHiddenContainers && nowHidden && !isRoot))
            {
                var info = CreateInfo(element);
                AddOrReplaceVisual(new EqVisualElement
                {
                    Element = element,
                    ElementType = element.Name.LocalName,
                    DisplayName = info.DisplayName.Replace("★ ", ""),
                    ItemName = info.ItemName,
                    X = x,
                    Y = y,
                    Width = Math.Max(1, size.Value.cx),
                    Height = Math.Max(1, size.Value.cy),
                    Text = GetDirectChildValue(element, "Text"),
                    EqType = GetDirectChildValue(element, "EQType"),
                    IsPreviewRoot = ReferenceEquals(element, previewRoot),
                    IsLayoutControlled = isLayoutControlled,
                    IsHiddenByContainer = nowHidden,
                    Opacity = GetPreviewOpacity(element, nowHidden),
                    ParentContainerName = parentName,
                    LayerHint = GetLayerHint(element, isLayoutControlled, nowHidden),
                    Notes = note,
                    HierarchyDepth = Math.Max(0, depth),
                    DrawOrder = drawCounter++
                }, depth);
            }

            if (hideHiddenContainers && isHiddenContainer && !isRoot)
                return;

            var childContentLeft = GetContainerContentLeftOffset(element);
            var childContentTop = GetContainerContentTopOffset(element, rootTitlebarHeight: isRoot ? previewRootTitlebarHeight : null);
            var childBaseX = x + childContentLeft;
            var childBaseY = y + childContentTop;
            var childParentClientSize = size is null
                ? parentClientSize
                : (cx: Math.Max(1, size.Value.cx - childContentLeft), cy: Math.Max(1, size.Value.cy - childContentTop));

            if (resolveLayouts && IsTileLayoutBox(element))
            {
                AddTileLayoutChildren(element, childBaseX, childBaseY, nowHidden, depth + 1, size);
                return;
            }

            if (resolveLayouts && IsVerticalLayoutBox(element))
            {
                AddLinearLayoutChildren(element, childBaseX, childBaseY, vertical: true, hidden: nowHidden, depth: depth + 1);
                return;
            }

            if (resolveLayouts && IsHorizontalLayoutBox(element))
            {
                AddLinearLayoutChildren(element, childBaseX, childBaseY, vertical: false, hidden: nowHidden, depth: depth + 1);
                return;
            }

            foreach (var child in element.Elements().Where(e => KnownVisualElements.Contains(e.Name.LocalName)))
                AddResolved(child, childBaseX, childBaseY, isRoot: false, isLayoutControlled: false, hiddenByContainer: nowHidden, parentName: GetElementDisplayName(element), note: childContentTop > 0 ? "Position includes root/titlebar client-area offset." : null, parentClientSize: childParentClientSize, depth: depth + 1);

            foreach (var referenced in GetAssociatedPieceElements(element, itemLookup, activePageByContainer))
            {
                // When a Screen owns several Page pieces, EQ normally shows one active tab/page at a time.
                // The resolver defaults to the first Page to avoid stacking every tab page on top of each other.
                AddResolved(referenced.Element, childBaseX, childBaseY, isRoot: false, isLayoutControlled: false, hiddenByContainer: nowHidden, parentName: GetElementDisplayName(element), note: CombineNotes(referenced.Note, childContentTop > 0 ? "Position includes root/titlebar client-area offset." : null), parentClientSize: childParentClientSize, depth: depth + 1);
            }
        }

        void AddTileLayoutChildren(XElement layout, int baseX, int baseY, bool hidden, int depth, (int cx, int cy)? resolvedLayoutSize)
        {
            var pieces = GetAssociatedPieceElements(layout, itemLookup, activePageByContainer).Select(p => p.Element).ToList();
            if (pieces.Count == 0)
                pieces = layout.Elements().Where(e => KnownVisualElements.Contains(e.Name.LocalName)).ToList();
            if (pieces.Count == 0)
                return;

            // EQ TileLayoutBox frequently uses FirstPieceTemplate=true. In those cases only the
            // first referenced piece has the full Size/template data; later pieces may only be
            // names/EQTypes. The preview resolver must therefore use the first piece as the
            // layout cell template instead of dropping later pieces that have no direct Size.
            var firstTemplateSize = GetPreviewSize(pieces[0], itemLookup, sizeTraversal) ?? GetSize(pieces[0]) ?? (cx: 24, cy: 24);
            var useFirstPieceTemplate = string.Equals(GetDirectChildValue(layout, "FirstPieceTemplate"), "true", StringComparison.OrdinalIgnoreCase);
            var cellW = Math.Max(1, TryParseInt(GetDirectChildValue(layout, "CellWidth"))
                ?? TryParseInt(GetDirectChildValue(layout, "ColumnWidth"))
                ?? firstTemplateSize.cx);
            var cellH = Math.Max(1, TryParseInt(GetDirectChildValue(layout, "CellHeight"))
                ?? TryParseInt(GetDirectChildValue(layout, "RowHeight"))
                ?? firstTemplateSize.cy);
            var spacing = Math.Max(0, TryParseInt(GetDirectChildValue(layout, "Spacing")) ?? 0);
            var secondarySpacing = Math.Max(0, TryParseInt(GetDirectChildValue(layout, "SecondarySpacing")) ?? spacing);
            var horizontalFirst = !string.Equals(GetDirectChildValue(layout, "HorizontalFirst"), "false", StringComparison.OrdinalIgnoreCase);

            // Spacing applies along the primary fill direction. SecondarySpacing applies only
            // when the layout wraps into the secondary direction. For HorizontalFirst=false,
            // the primary direction is vertical, so vertical spacing should be Spacing, not
            // SecondarySpacing. This fixes IW_Stats where Spacing=0 and SecondarySpacing=10.
            var hSpacing = Math.Max(0, TryParseInt(GetDirectChildValue(layout, "HorizontalSpacing")) ?? (horizontalFirst ? spacing : secondarySpacing));
            var vSpacing = Math.Max(0, TryParseInt(GetDirectChildValue(layout, "VerticalSpacing")) ?? (horizontalFirst ? secondarySpacing : spacing));
            var start = GetLayoutStartOffset(layout);
            var layoutSize = resolvedLayoutSize ?? GetSize(layout) ?? (cx: Math.Max(cellW, firstTemplateSize.cx), cy: Math.Max(cellH, firstTemplateSize.cy));
            var explicitColumns = TryParseInt(GetDirectChildValue(layout, "Columns")) ?? TryParseInt(GetDirectChildValue(layout, "PiecesPerLine"));
            var explicitRows = TryParseInt(GetDirectChildValue(layout, "Rows"));
            var usableWidth = Math.Max(1, layoutSize.cx - start.x);
            var usableHeight = Math.Max(1, layoutSize.cy - start.y);

            // EQ's HorizontalFirst=false means the TileLayoutBox should fill downward first.
            // If there is no explicit Rows value, use the resolved layout height when available.
            // When the layout has no real size (common with AutoStretch rows inside a Page), default
            // to a single vertical column so row-template Screens do not get spread horizontally.
            var hasResolvedSize = resolvedLayoutSize is not null || GetSize(layout) is not null;
            var columns = Math.Max(1, explicitColumns ?? ((usableWidth + hSpacing) / Math.Max(1, cellW + hSpacing)));
            var rows = Math.Max(1, explicitRows ?? (!horizontalFirst && !hasResolvedSize
                ? pieces.Count
                : ((usableHeight + vSpacing) / Math.Max(1, cellH + vSpacing))));
            if (!horizontalFirst && explicitColumns is null)
                columns = Math.Max(1, (int)Math.Ceiling(pieces.Count / (double)Math.Max(1, rows)));

            for (var i = 0; i < pieces.Count; i++)
            {
                int offsetX;
                int offsetY;
                if (horizontalFirst)
                {
                    var col = i % columns;
                    var row = i / columns;
                    offsetX = start.x + col * (cellW + hSpacing);
                    offsetY = start.y + row * (cellH + vSpacing);
                }
                else
                {
                    var row = i % rows;
                    var col = i / rows;
                    offsetX = start.x + col * (cellW + hSpacing);
                    offsetY = start.y + row * (cellH + vSpacing);
                }

                var templateSize = useFirstPieceTemplate ? firstTemplateSize : ((int cx, int cy)?)null;
                AddResolvedAt(pieces[i], baseX + offsetX, baseY + offsetY, layout, hidden, $"Layout-controlled by TileLayoutBox '{GetElementDisplayName(layout)}'. Spacing={spacing}; SecondarySpacing={secondarySpacing}; HorizontalFirst={horizontalFirst}.", depth + 1, templateSize);
            }
        }

        void AddLinearLayoutChildren(XElement layout, int baseX, int baseY, bool vertical, bool hidden, int depth)
        {
            var pieces = GetAssociatedPieceElements(layout, itemLookup, activePageByContainer).Select(p => p.Element).ToList();
            if (pieces.Count == 0)
                pieces = layout.Elements().Where(e => KnownVisualElements.Contains(e.Name.LocalName)).ToList();
            var spacing = Math.Max(0, TryParseInt(GetDirectChildValue(layout, "Spacing")) ?? 0);
            var cursor = 0;
            foreach (var child in pieces)
            {
                var childSize = GetSize(child) ?? (cx: 24, cy: 24);
                AddResolvedAt(child, baseX + (vertical ? 0 : cursor), baseY + (vertical ? cursor : 0), layout, hidden, $"Layout-controlled by {(vertical ? "Vertical" : "Horizontal")}LayoutBox '{GetElementDisplayName(layout)}'.", depth + 1, null);
                cursor += (vertical ? childSize.cy : childSize.cx) + spacing;
            }
        }

        void AddResolvedAt(XElement child, int positionedX, int positionedY, XElement layout, bool hidden, string note, int depth, (int cx, int cy)? templateSize)
        {
            using var visit = layoutTraversal.Enter(child);
            if (visit is null)
                return;
            if (seenDepth.TryGetValue(child, out var priorDepth) && priorDepth <= depth)
                return;
            AddResolvedAtCore(child, positionedX, positionedY, layout, hidden, note, depth, templateSize);
        }

        void AddResolvedAtCore(XElement child, int positionedX, int positionedY, XElement layout, bool hidden, string note, int depth, (int cx, int cy)? templateSize)
        {
            // Add at a computed layout position. Direct Location is intentionally ignored here because EQ layout boxes own placement.
            // If FirstPieceTemplate=true, later pieces may omit Size and inherit the first piece's tile dimensions.
            if (!KnownVisualElements.Contains(child.Name.LocalName))
                return;

            var size = GetAnchorAwareSize(child, null, itemLookup, sizeTraversal) ?? templateSize;
            if (size is not null)
            {
                var info = CreateInfo(child);
                AddOrReplaceVisual(new EqVisualElement
                {
                    Element = child,
                    ElementType = child.Name.LocalName,
                    DisplayName = info.DisplayName.Replace("★ ", ""),
                    ItemName = info.ItemName,
                    X = positionedX,
                    Y = positionedY,
                    Width = Math.Max(1, size.Value.cx),
                    Height = Math.Max(1, size.Value.cy),
                    Text = GetDirectChildValue(child, "Text"),
                    EqType = GetDirectChildValue(child, "EQType"),
                    IsPreviewRoot = false,
                    IsLayoutControlled = true,
                    IsHiddenByContainer = hidden,
                    Opacity = GetPreviewOpacity(child, hidden),
                    ParentContainerName = GetElementDisplayName(layout),
                    LayerHint = GetLayerHint(child, isLayoutControlled: true, hidden: hidden),
                    Notes = note,
                    HierarchyDepth = Math.Max(0, depth),
                    DrawOrder = drawCounter++
                }, depth);
            }

            // A TileLayoutBox often positions Screen/Page pieces. Those positioned Screens/Pages
            // are not useful unless their own Pieces are also expanded. Earlier code only walked
            // direct child XML, so layout-controlled Screen pieces appeared as empty containers.
            var childContentLeft = GetContainerContentLeftOffset(child);
            var childContentTop = GetContainerContentTopOffset(child);
            var childBaseX = positionedX + childContentLeft;
            var childBaseY = positionedY + childContentTop;
            var childClientSize = size is null
                ? GetSize(child)
                : (cx: Math.Max(1, size.Value.cx - childContentLeft), cy: Math.Max(1, size.Value.cy - childContentTop));

            if (resolveLayouts && IsTileLayoutBox(child))
            {
                AddTileLayoutChildren(child, childBaseX, childBaseY, hidden, depth + 1, size);
                return;
            }

            if (resolveLayouts && IsVerticalLayoutBox(child))
            {
                AddLinearLayoutChildren(child, childBaseX, childBaseY, vertical: true, hidden: hidden, depth: depth + 1);
                return;
            }

            if (resolveLayouts && IsHorizontalLayoutBox(child))
            {
                AddLinearLayoutChildren(child, childBaseX, childBaseY, vertical: false, hidden: hidden, depth: depth + 1);
                return;
            }

            foreach (var grandChild in child.Elements().Where(e => KnownVisualElements.Contains(e.Name.LocalName)))
                AddResolved(grandChild, childBaseX, childBaseY, isRoot: false, isLayoutControlled: true, hiddenByContainer: hidden, parentName: GetElementDisplayName(child), note: note, parentClientSize: childClientSize, depth: depth + 1);

            foreach (var referenced in GetAssociatedPieceElements(child, itemLookup, activePageByContainer))
                AddResolved(referenced.Element, childBaseX, childBaseY, isRoot: false, isLayoutControlled: true, hiddenByContainer: hidden, parentName: GetElementDisplayName(child), note: CombineNotes(referenced.Note, note), parentClientSize: childClientSize, depth: depth + 1);
        }
    }

    public static IReadOnlyList<LayerRow> GetLayerRows(IEnumerable<EqVisualElement> visuals)
    {
        return visuals
            .Select((v, index) => new LayerRow
            {
                Index = index + 1,
                Element = v.DisplayName,
                Type = v.ElementType,
                X = v.X,
                Y = v.Y,
                CX = v.Width,
                CY = v.Height,
                Z = GetLogicalLayer(v),
                Opacity = Math.Round(v.Opacity, 2),
                Layer = v.LayerHint ?? string.Empty,
                Notes = v.Notes ?? string.Empty,
                XmlElement = v.Element
            })
            .OrderBy(r => r.Z)
            .ThenByDescending(r => r.CX * r.CY)
            .ToList();
    }


    private sealed class PreviewSizeContext
    {
        public ReferenceTraversal Traversal { get; }
        public Dictionary<XElement, (int cx, int cy)?> Cache { get; } = new();
        public PreviewSizeContext(ICollection<ValidationIssue>? issues) => Traversal = new ReferenceTraversal("Size inference", issues);
    }

    private static (int cx, int cy)? GetPreviewSize(XElement element, IReadOnlyDictionary<string, XElement> itemLookup, PreviewSizeContext context)
    {
        if (context.Cache.TryGetValue(element, out var cached))
            return cached;
        using var visit = context.Traversal.Enter(element);
        if (visit is null)
            return null;
        var size = GetPreviewSizeCore(element, itemLookup, context);
        // A fallback caused by a cycle/depth/work cut is path-dependent. Do not
        // publish it as an authoritative size for later shared-reference paths.
        if (!context.Traversal.HasWarnings)
            context.Cache[element] = size;
        return size;
    }

    private static (int cx, int cy)? GetPreviewSizeCore(XElement element, IReadOnlyDictionary<string, XElement> itemLookup, PreviewSizeContext context)
    {
        var directSize = GetSize(element);
        if (directSize is not null)
            return directSize;

        if (IsTabBox(element))
        {
            var pageRefs = GetAssociatedPageElements(element, itemLookup).ToList();
            if (pageRefs.Count > 0)
            {
                var maxRight = pageRefs.Select(page =>
                {
                    var loc = GetLocation(page) ?? (x: 0, y: 0);
                    var size = GetPreviewSize(page, itemLookup, context) ?? GetSize(page) ?? (cx: 120, cy: 80);
                    return GetContainerContentLeftOffset(element) + loc.x + size.cx;
                }).DefaultIfEmpty(120).Max();
                var maxBottom = pageRefs.Select(page =>
                {
                    var loc = GetLocation(page) ?? (x: 0, y: 0);
                    var size = GetPreviewSize(page, itemLookup, context) ?? GetSize(page) ?? (cx: 120, cy: 80);
                    return GetContainerContentTopOffset(element) + loc.y + size.cy;
                }).DefaultIfEmpty(100).Max();
                return (Math.Max(40, maxRight), Math.Max(GetTabStripHeight(element) + 20, maxBottom));
            }
        }

        if (string.Equals(element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(element.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase))
        {
            var pieces = GetAssociatedPieceElements(element, itemLookup, new Dictionary<XElement, string>()).Select(p => p.Element).ToList();
            if (pieces.Count > 0)
            {
                var maxRight = 0;
                var maxBottom = 0;
                foreach (var piece in pieces)
                {
                    var loc = GetLocation(piece) ?? (x: 0, y: 0);
                    var size = GetPreviewSize(piece, itemLookup, context) ?? GetSize(piece) ?? (cx: 24, cy: 24);
                    maxRight = Math.Max(maxRight, loc.x + size.cx);
                    maxBottom = Math.Max(maxBottom, loc.y + size.cy);
                }
                if (maxRight > 0 && maxBottom > 0)
                    return (Math.Max(1, maxRight), Math.Max(1, maxBottom));
            }
        }

        return null;
    }

    private static bool IsTabBox(XElement e) => string.Equals(e.Name.LocalName, "TabBox", StringComparison.OrdinalIgnoreCase);

    private static int GetTabStripHeight(XElement element)
    {
        if (!IsTabBox(element))
            return 0;

        return Math.Clamp(TryParseInt(GetDirectChildValue(element, "TabHeight"))
            ?? TryParseInt(GetDirectChildValue(element, "TabHeaderHeight"))
            ?? 22, 16, 40);
    }

    private static int GetTitleBarHeight(XElement element)
    {
        if (!string.Equals(GetDirectChildValue(element, "Style_Titlebar"), "true", StringComparison.OrdinalIgnoreCase))
            return 0;

        return Math.Clamp(TryParseInt(GetDirectChildValue(element, "TitleBarHeight"))
            ?? 22, 16, 32);
    }

    private static bool ShouldTabBoxReserveClientTabStrip(XElement tabBox)
    {
        var tabHeight = GetTabStripHeight(tabBox);
        if (tabHeight <= 0)
            return false;

        var pageElements = GetReferencedTabPages(tabBox).ToList();
        if (pageElements.Count == 0)
            return true;

        // If any referenced Page is explicitly located at or below the tab strip, the XML has
        // already reserved that space. Otherwise the TabBox should contribute the client offset.
        foreach (var page in pageElements)
        {
            var location = GetLocation(page) ?? GetAnchorLocation(page);
            if (location is not null && location.Value.y >= tabHeight)
                return false;
        }

        return true;
    }

    private static IEnumerable<XElement> GetReferencedTabPages(XElement tabBox)
    {
        foreach (var directPage in tabBox.Elements().Where(e => string.Equals(e.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase)))
            yield return directPage;

        var root = tabBox.Document?.Root;
        if (root is null)
            yield break;

        var itemLookup = CreateItemLookup(tabBox.Document!);
        foreach (var pageRef in tabBox.Elements().Where(e => string.Equals(e.Name.LocalName, "Pages", StringComparison.OrdinalIgnoreCase)))
        {
            var pageName = NormalizePieceName(pageRef.Value);
            if (string.IsNullOrWhiteSpace(pageName))
                continue;

            if (itemLookup.TryGetValue(pageName, out var page) && string.Equals(page.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase))
                yield return page;
        }
    }

    private static int GetContainerContentLeftOffset(XElement element)
    {
        if (IsTabBox(element))
            return Math.Max(0, TryParseInt(GetDirectChildValue(element, "ClientOffsetX")) ?? 0);

        if (string.Equals(element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(element.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase))
        {
            return Math.Max(0, TryParseInt(GetDirectChildValue(element, "ClientOffsetX"))
                ?? (string.Equals(GetDirectChildValue(element, "Style_Border"), "true", StringComparison.OrdinalIgnoreCase) ? 2 : 0));
        }

        return 0;
    }

    private static int GetContainerContentTopOffset(XElement element, int? rootTitlebarHeight = null)
    {
        if (IsTabBox(element))
        {
            var explicitOffset = TryParseInt(GetDirectChildValue(element, "ClientOffsetY"));
            if (explicitOffset is not null)
                return Math.Max(0, explicitOffset.Value);

            // TabBox behaviour varies across EQ UI files:
            // - Default inventory places the Page itself at Y=22, so adding another tab height
            //   double-counts the header and pushes the page down.
            // - Some custom/LastUI files put the Page at Y=0 and rely on the TabBox client area
            //   to start below the tabs. In that case not adding the tab height makes page
            //   contents overlap the tab strip.
            // Treat a Page location at/under the tab strip height as already-reserved, otherwise
            // reserve the tab strip for child content.
            return ShouldTabBoxReserveClientTabStrip(element) ? GetTabStripHeight(element) : 0;
        }

        if (string.Equals(element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(element.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase))
        {
            var explicitOffset = Math.Max(0, TryParseInt(GetDirectChildValue(element, "ClientOffsetY")) ?? 0);

            // The WPF renderer resolves template-specific titlebar height from the active
            // WindowDrawTemplate. Use that same value when offsetting root children so the
            // layout boxes render from the same client origin as the drawn reserved band.
            // Nested Screens/Pages/TabBoxes keep their authored coordinates.
            var titlebarOffset = rootTitlebarHeight.GetValueOrDefault(0);

            return explicitOffset + titlebarOffset;
        }

        return 0;
    }

    private static (int x, int y)? GetAnchorLocation(XElement element)
    {
        if (GetLocation(element) is not null)
            return null;

        var left = TryParseInt(GetDirectChildValue(element, "LeftAnchorOffset"));
        var top = TryParseInt(GetDirectChildValue(element, "TopAnchorOffset"));
        if (left is null && top is null)
            return null;

        return (Math.Max(0, left ?? 0), Math.Max(0, top ?? 0));
    }


    private static bool HasAnyAnchorOffset(XElement element) =>
        !string.IsNullOrWhiteSpace(GetDirectChildValue(element, "LeftAnchorOffset"))
        || !string.IsNullOrWhiteSpace(GetDirectChildValue(element, "TopAnchorOffset"))
        || !string.IsNullOrWhiteSpace(GetDirectChildValue(element, "RightAnchorOffset"))
        || !string.IsNullOrWhiteSpace(GetDirectChildValue(element, "BottomAnchorOffset"));

    private static (int x, int y)? GetAnchorAwareLocation(XElement element, (int cx, int cy)? parentClientSize)
    {
        // If anchor offsets or AutoStretch are present, prefer EQ-style anchored placement.
        // This is important for windows like MapViewWnd where TabBox/Page children have no
        // explicit Size and are expected to fill the parent client area.
        if (parentClientSize is not null && (HasAnyAnchorOffset(element) || IsAutoStretchElement(element) || IsParentFillingContainer(element)))
        {
            var anchored = GetAnchorEdges(element, parentClientSize.Value);
            if (anchored is not null)
                return (anchored.Value.left, anchored.Value.top);
        }

        return GetLocation(element) ?? GetAnchoredLocation(element, parentClientSize);
    }

    private static (int cx, int cy)? GetAnchorAwareSize(XElement element, (int cx, int cy)? parentClientSize, IReadOnlyDictionary<string, XElement> itemLookup, PreviewSizeContext context)
    {
        if (parentClientSize is not null && GetSize(element) is null && (HasAnyAnchorOffset(element) || IsAutoStretchElement(element) || IsParentFillingContainer(element)))
        {
            var anchored = GetAnchorEdges(element, parentClientSize.Value);
            if (anchored is not null)
                return (Math.Max(1, anchored.Value.right - anchored.Value.left), Math.Max(1, anchored.Value.bottom - anchored.Value.top));
        }

        if (HasAnyAnchorOffset(element))
        {
            var anchored = GetAnchoredSizeIgnoringSize(element, parentClientSize);
            if (anchored is not null)
                return anchored;
        }

        return GetPreviewSize(element, itemLookup, context) ?? GetAnchoredSize(element, parentClientSize);
    }

    private static bool IsAutoStretchElement(XElement element) =>
        string.Equals(GetDirectChildValue(element, "AutoStretch"), "true", StringComparison.OrdinalIgnoreCase);

    private static bool IsParentFillingContainer(XElement element) =>
        string.Equals(element.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase)
        || string.Equals(element.Name.LocalName, "TabBox", StringComparison.OrdinalIgnoreCase);

    private static (int left, int top, int right, int bottom)? GetAnchorEdges(XElement element, (int cx, int cy) parentClientSize)
    {
        var currentLocation = GetLocation(element) ?? (x: 0, y: 0);
        var currentSize = GetSize(element);

        var leftValue = TryParseInt(GetDirectChildValue(element, "LeftAnchorOffset"));
        var rightValue = TryParseInt(GetDirectChildValue(element, "RightAnchorOffset"));
        var topValue = TryParseInt(GetDirectChildValue(element, "TopAnchorOffset"));
        var bottomValue = TryParseInt(GetDirectChildValue(element, "BottomAnchorOffset"));

        var leftAnchorToLeft = !string.Equals(GetDirectChildValue(element, "LeftAnchorToLeft"), "false", StringComparison.OrdinalIgnoreCase);
        var rightAnchorToLeft = string.Equals(GetDirectChildValue(element, "RightAnchorToLeft"), "true", StringComparison.OrdinalIgnoreCase);
        var topAnchorToTop = !string.Equals(GetDirectChildValue(element, "TopAnchorToTop"), "false", StringComparison.OrdinalIgnoreCase);
        var bottomAnchorToTop = string.Equals(GetDirectChildValue(element, "BottomAnchorToTop"), "true", StringComparison.OrdinalIgnoreCase);

        var left = leftValue is null
            ? currentLocation.x
            : leftAnchorToLeft ? leftValue.Value : parentClientSize.cx - leftValue.Value;

        var top = topValue is null
            ? currentLocation.y
            : topAnchorToTop ? topValue.Value : parentClientSize.cy - topValue.Value;

        int right;
        if (rightValue is not null)
            right = rightAnchorToLeft ? rightValue.Value : parentClientSize.cx - rightValue.Value;
        else if (currentSize is not null)
            right = left + currentSize.Value.cx;
        else
            right = parentClientSize.cx;

        int bottom;
        if (bottomValue is not null)
            bottom = bottomAnchorToTop ? bottomValue.Value : parentClientSize.cy - bottomValue.Value;
        else if (currentSize is not null)
            bottom = top + currentSize.Value.cy;
        else
            bottom = parentClientSize.cy;

        // Keep preview-only anchor calculations inside the parent client bounds. EQ clips
        // children to their owning window/page; without this, helper controls with large
        // bottom offsets, such as MapViewWnd's toolbar, make the preview look exploded.
        left = Math.Clamp(left, 0, parentClientSize.cx);
        right = Math.Clamp(right, 0, parentClientSize.cx);
        top = Math.Clamp(top, 0, parentClientSize.cy);
        bottom = Math.Clamp(bottom, 0, parentClientSize.cy);

        if (right <= left && currentSize is not null)
            right = Math.Clamp(left + Math.Max(1, currentSize.Value.cx), left + 1, parentClientSize.cx);
        if (bottom <= top && currentSize is not null)
            bottom = Math.Clamp(top + Math.Max(1, currentSize.Value.cy), top + 1, parentClientSize.cy);
        if (right <= left)
            right = Math.Min(parentClientSize.cx, left + 1);
        if (bottom <= top)
            bottom = Math.Min(parentClientSize.cy, top + 1);

        return (left, top, right, bottom);
    }

    private static (int x, int y)? GetAnchoredLocationIgnoringLocation(XElement element, (int cx, int cy)? parentClientSize)
    {
        var left = TryParseInt(GetDirectChildValue(element, "LeftAnchorOffset"));
        var top = TryParseInt(GetDirectChildValue(element, "TopAnchorOffset"));
        if (left is null && top is null)
            return null;

        var currentLocation = GetLocation(element) ?? (x: 0, y: 0);
        var leftAnchorToLeft = !string.Equals(GetDirectChildValue(element, "LeftAnchorToLeft"), "false", StringComparison.OrdinalIgnoreCase);
        var topAnchorToTop = !string.Equals(GetDirectChildValue(element, "TopAnchorToTop"), "false", StringComparison.OrdinalIgnoreCase);

        var x = currentLocation.x;
        if (left is not null)
        {
            x = leftAnchorToLeft || parentClientSize is null
                ? left.Value
                : parentClientSize.Value.cx - Math.Max(0, left.Value);
        }

        var y = currentLocation.y;
        if (top is not null)
        {
            y = topAnchorToTop || parentClientSize is null
                ? top.Value
                : parentClientSize.Value.cy - Math.Max(0, top.Value);
        }

        return (Math.Max(0, x), Math.Max(0, y));
    }

    private static (int cx, int cy)? GetAnchoredSizeIgnoringSize(XElement element, (int cx, int cy)? parentClientSize)
    {
        var currentSize = GetSize(element);
        if (parentClientSize is null)
            return currentSize;

        var left = TryParseInt(GetDirectChildValue(element, "LeftAnchorOffset"));
        var right = TryParseInt(GetDirectChildValue(element, "RightAnchorOffset"));
        var top = TryParseInt(GetDirectChildValue(element, "TopAnchorOffset"));
        var bottom = TryParseInt(GetDirectChildValue(element, "BottomAnchorOffset"));

        var leftAnchorToLeft = !string.Equals(GetDirectChildValue(element, "LeftAnchorToLeft"), "false", StringComparison.OrdinalIgnoreCase);
        var rightAnchorToLeft = string.Equals(GetDirectChildValue(element, "RightAnchorToLeft"), "true", StringComparison.OrdinalIgnoreCase);
        var topAnchorToTop = !string.Equals(GetDirectChildValue(element, "TopAnchorToTop"), "false", StringComparison.OrdinalIgnoreCase);
        var bottomAnchorToTop = string.Equals(GetDirectChildValue(element, "BottomAnchorToTop"), "true", StringComparison.OrdinalIgnoreCase);

        int? leftEdge = left is null ? null : (leftAnchorToLeft ? left.Value : parentClientSize.Value.cx - Math.Max(0, left.Value));
        int? rightEdge = right is null ? null : (rightAnchorToLeft ? right.Value : parentClientSize.Value.cx - Math.Max(0, right.Value));
        int? topEdge = top is null ? null : (topAnchorToTop ? top.Value : parentClientSize.Value.cy - Math.Max(0, top.Value));
        int? bottomEdge = bottom is null ? null : (bottomAnchorToTop ? bottom.Value : parentClientSize.Value.cy - Math.Max(0, bottom.Value));

        var width = currentSize?.cx;
        var height = currentSize?.cy;

        if (leftEdge is not null && rightEdge is not null)
            width = Math.Abs(rightEdge.Value - leftEdge.Value);
        if (topEdge is not null && bottomEdge is not null)
            height = Math.Abs(bottomEdge.Value - topEdge.Value);

        if (width is null && height is null)
            return null;

        return (Math.Max(1, width ?? currentSize?.cx ?? 24), Math.Max(1, height ?? currentSize?.cy ?? 24));
    }


    private static (int x, int y)? GetAnchoredLocation(XElement element, (int cx, int cy)? parentClientSize)
    {
        if (parentClientSize is null || GetLocation(element) is not null)
            return null;

        var left = TryParseInt(GetDirectChildValue(element, "LeftAnchorOffset"));
        var top = TryParseInt(GetDirectChildValue(element, "TopAnchorOffset"));
        if (left is null && top is null)
            return null;

        var leftAnchorToLeft = !string.Equals(GetDirectChildValue(element, "LeftAnchorToLeft"), "false", StringComparison.OrdinalIgnoreCase);
        var topAnchorToTop = !string.Equals(GetDirectChildValue(element, "TopAnchorToTop"), "false", StringComparison.OrdinalIgnoreCase);

        var x = leftAnchorToLeft
            ? (left ?? 0)
            : parentClientSize.Value.cx - Math.Max(0, left ?? 0);
        var y = topAnchorToTop
            ? (top ?? 0)
            : parentClientSize.Value.cy - Math.Max(0, top ?? 0);

        return (Math.Max(0, x), Math.Max(0, y));
    }

    private static (int cx, int cy)? GetAnchoredSize(XElement element, (int cx, int cy)? parentClientSize)
    {
        if (parentClientSize is null || GetSize(element) is not null)
            return null;

        var left = TryParseInt(GetDirectChildValue(element, "LeftAnchorOffset")) ?? 0;
        var right = TryParseInt(GetDirectChildValue(element, "RightAnchorOffset"));
        var top = TryParseInt(GetDirectChildValue(element, "TopAnchorOffset")) ?? 0;
        var bottom = TryParseInt(GetDirectChildValue(element, "BottomAnchorOffset"));

        if (right is null && bottom is null)
            return null;

        var leftAnchorToLeft = !string.Equals(GetDirectChildValue(element, "LeftAnchorToLeft"), "false", StringComparison.OrdinalIgnoreCase);
        var rightAnchorToLeft = string.Equals(GetDirectChildValue(element, "RightAnchorToLeft"), "true", StringComparison.OrdinalIgnoreCase);
        var topAnchorToTop = !string.Equals(GetDirectChildValue(element, "TopAnchorToTop"), "false", StringComparison.OrdinalIgnoreCase);
        var bottomAnchorToTop = string.Equals(GetDirectChildValue(element, "BottomAnchorToTop"), "true", StringComparison.OrdinalIgnoreCase);

        int leftEdge = leftAnchorToLeft ? left : parentClientSize.Value.cx - Math.Max(0, left);
        int rightEdge;
        if (right is null)
            rightEdge = leftEdge + 24;
        else
            rightEdge = rightAnchorToLeft ? right.Value : parentClientSize.Value.cx - Math.Max(0, right.Value);

        int topEdge = topAnchorToTop ? top : parentClientSize.Value.cy - Math.Max(0, top);
        int bottomEdge;
        if (bottom is null)
            bottomEdge = topEdge + 24;
        else
            bottomEdge = bottomAnchorToTop ? bottom.Value : parentClientSize.Value.cy - Math.Max(0, bottom.Value);

        var width = Math.Abs(rightEdge - leftEdge);
        var height = Math.Abs(bottomEdge - topEdge);
        return (Math.Max(1, width), Math.Max(1, height));
    }

    private static (int x, int y) GetLayoutStartOffset(XElement layout)
    {
        var x = TryParseInt(GetDirectChildValue(layout, "LeftAnchorOffset"))
            ?? TryParseInt(GetDirectChildValue(layout, "ClientOffsetX"))
            ?? TryParseInt(GetDirectChildValue(layout, "InsetLeft"))
            ?? 0;
        var y = TryParseInt(GetDirectChildValue(layout, "TopAnchorOffset"))
            ?? TryParseInt(GetDirectChildValue(layout, "ClientOffsetY"))
            ?? TryParseInt(GetDirectChildValue(layout, "InsetTop"))
            ?? 0;

        var firstPieceLocation = layout.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "FirstPieceLocation", StringComparison.OrdinalIgnoreCase));
        if (firstPieceLocation is not null)
        {
            x = TryParseInt(firstPieceLocation.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "X", StringComparison.OrdinalIgnoreCase))?.Value) ?? x;
            y = TryParseInt(firstPieceLocation.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Y", StringComparison.OrdinalIgnoreCase))?.Value) ?? y;
        }

        return (Math.Max(0, x), Math.Max(0, y));
    }

    private static string? CombineNotes(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a)) return string.IsNullOrWhiteSpace(b) ? null : b;
        if (string.IsNullOrWhiteSpace(b)) return a;
        return a + " " + b;
    }

    private sealed class AssociatedPiece
    {
        public required XElement Element { get; init; }
        public string? Note { get; init; }
    }

    private static IReadOnlyList<AssociatedPiece> GetAssociatedPieceElements(XElement container, IReadOnlyDictionary<string, XElement> itemLookup, IReadOnlyDictionary<XElement, string>? activePageByContainer = null)
    {
        var results = new List<AssociatedPiece>();
        var pageAlreadyAdded = false;
        var activePageName = activePageByContainer is not null && activePageByContainer.TryGetValue(container, out var active)
            ? NormalizePieceName(active)
            : null;

        foreach (var piece in container.Elements("Pieces").Concat(container.Elements("Pages")))
        {
            var rawName = piece.Value.Trim();
            var pieceName = NormalizePieceName(rawName);
            if (string.IsNullOrWhiteSpace(pieceName))
                continue;
            if (!itemLookup.TryGetValue(pieceName, out var referenced))
                continue;
            var isPage = string.Equals(referenced.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase);
            if (isPage)
            {
                if (!string.IsNullOrWhiteSpace(activePageName))
                {
                    if (!string.Equals(pieceName, activePageName, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                else if (pageAlreadyAdded)
                {
                    continue;
                }
                pageAlreadyAdded = true;
            }
            results.Add(new AssociatedPiece { Element = referenced, Note = rawName.Contains(':') ? $"Pieces reference '{rawName}' resolved to '{pieceName}'." : null });
        }
        return results;
    }

    private static IEnumerable<XElement> GetAssociatedPageElements(XElement container, IReadOnlyDictionary<string, XElement> itemLookup)
    {
        foreach (var page in container.Elements("Pages"))
        {
            var pageName = NormalizePieceName(page.Value);
            if (!string.IsNullOrWhiteSpace(pageName) && itemLookup.TryGetValue(pageName, out var referenced))
                yield return referenced;
        }
    }

    private static string NormalizePieceName(string name)
    {
        var trimmed = name.Trim();
        var colon = trimmed.IndexOf(':');
        return colon >= 0 && colon < trimmed.Length - 1 ? trimmed[(colon + 1)..].Trim() : trimmed;
    }

    private static bool IsTileLayoutBox(XElement e) => string.Equals(e.Name.LocalName, "TileLayoutBox", StringComparison.OrdinalIgnoreCase);
    private static bool IsVerticalLayoutBox(XElement e) => string.Equals(e.Name.LocalName, "VerticalLayoutBox", StringComparison.OrdinalIgnoreCase);
    private static bool IsHorizontalLayoutBox(XElement e) => string.Equals(e.Name.LocalName, "HorizontalLayoutBox", StringComparison.OrdinalIgnoreCase);

    private static bool IsHiddenContainer(XElement element)
    {
        var name = (GetAttributeValue(element, "item") ?? GetDirectChildValue(element, "ScreenID") ?? string.Empty).Trim();
        var size = GetSize(element);
        return name.IndexOf("hidden", StringComparison.OrdinalIgnoreCase) >= 0 || (size is not null && size.Value.cx == 0 && size.Value.cy == 0);
    }

    private static double GetPreviewOpacity(XElement element, bool hiddenByContainer)
    {
        if (hiddenByContainer) return 0.18;
        if (string.Equals(GetDirectChildValue(element, "Style_Transparent"), "true", StringComparison.OrdinalIgnoreCase)) return 0.62;
        var alpha = TryParseInt(GetDirectChildValue(element, "Alpha")) ?? TryParseInt(GetDirectChildValue(element, "FadeAlpha"));
        if (alpha is not null) return Math.Clamp(alpha.Value / 255.0, 0.1, 1.0);
        return 1.0;
    }

    private static string GetLayerHint(XElement element, bool isLayoutControlled, bool hidden)
    {
        if (hidden) return "Hidden/low opacity";
        if (isLayoutControlled) return "Layout-controlled";
        if (string.Equals(element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase) || string.Equals(element.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase)) return "Container/background";
        if (string.Equals(element.Name.LocalName, "Label", StringComparison.OrdinalIgnoreCase)) return "Text/front";
        if (string.Equals(element.Name.LocalName, "Button", StringComparison.OrdinalIgnoreCase) || string.Equals(element.Name.LocalName, "InvSlot", StringComparison.OrdinalIgnoreCase)) return "Control/icon";
        return "Normal";
    }

    private static int GetLogicalLayer(EqVisualElement visual)
    {
        if (visual.IsHiddenByContainer) return 0;
        if (visual.ElementType.Equals("Screen", StringComparison.OrdinalIgnoreCase) || visual.ElementType.Equals("Page", StringComparison.OrdinalIgnoreCase)) return 10;
        if (visual.ElementType.Equals("TileLayoutBox", StringComparison.OrdinalIgnoreCase) || visual.ElementType.Equals("LayoutBox", StringComparison.OrdinalIgnoreCase)) return 20;
        if (visual.ElementType.Equals("Gauge", StringComparison.OrdinalIgnoreCase) || visual.ElementType.Equals("InvSlot", StringComparison.OrdinalIgnoreCase) || visual.ElementType.Equals("Button", StringComparison.OrdinalIgnoreCase)) return 50;
        if (visual.ElementType.Equals("Label", StringComparison.OrdinalIgnoreCase) || visual.ElementType.Equals("STMLbox", StringComparison.OrdinalIgnoreCase)) return 80;
        return 40;
    }

    private static string GetElementDisplayName(XElement element)
    {
        return GetAttributeValue(element, "item") ?? GetDirectChildValue(element, "ScreenID") ?? element.Name.LocalName;
    }

    public static XElement? FindDefaultPreviewRoot(XDocument document)
    {
        if (document.Root is null)
            return null;

        var screens = document.Root.Descendants()
            .Where(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (screens.Count == 0)
            return FindPreviewRoot(document.Root);

        if (screens.Count == 1)
            return screens[0];

        // Prefer the largest Screen with Pieces entries. This usually corresponds to the main window in an EQUI_*.xml file.
        return screens
            .Select(screen => new
            {
                Screen = screen,
                Size = GetSize(screen),
                Pieces = screen.Elements("Pieces").Count()
            })
            .OrderByDescending(x => x.Pieces > 0)
            .ThenByDescending(x => (x.Size?.cx ?? 0) * (x.Size?.cy ?? 0))
            .ThenBy(x => GetLineNumber(x.Screen) ?? int.MaxValue)
            .First().Screen;
    }

    public static XElement? FindPreviewRoot(XElement selectedElement)
    {
        return FindPreviewRoot(selectedElement, new HashSet<XElement>());
    }

    private static XElement? FindPreviewRoot(XElement selectedElement, HashSet<XElement> seen)
    {
        if (seen.Count >= ReferenceTraversal.DefaultMaximumDepth || !seen.Add(selectedElement))
            return null;

        if (string.Equals(selectedElement.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
        {
            // A Screen can itself be a reusable child screen. If another Screen owns it through
            // Pieces, preview the owning screen so editing keeps surrounding context visible.
            var owningScreen = FindOwningContainer(selectedElement, preferScreenOnly: true);
            if (owningScreen is not null && !ReferenceEquals(owningScreen, selectedElement))
                return FindPreviewRoot(owningScreen, seen) ?? owningScreen;
            return selectedElement;
        }

        var screenAncestor = selectedElement.Ancestors()
            .FirstOrDefault(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase));

        if (screenAncestor is not null)
            return screenAncestor;

        var owner = FindOwningContainer(selectedElement, preferScreenOnly: false);
        if (owner is not null && !ReferenceEquals(owner, selectedElement))
            return FindPreviewRoot(owner, seen) ?? owner;

        if (KnownVisualElements.Contains(selectedElement.Name.LocalName) && GetSize(selectedElement) is not null)
            return selectedElement;

        return selectedElement.Descendants()
            .FirstOrDefault(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            ?? selectedElement.Descendants().FirstOrDefault(e => KnownVisualElements.Contains(e.Name.LocalName) && GetSize(e) is not null);
    }

    private static XElement? FindOwningContainer(XElement selectedElement, bool preferScreenOnly)
    {
        var itemName = GetAttributeValue(selectedElement, "item");
        if (string.IsNullOrWhiteSpace(itemName) || selectedElement.Document?.Root is null)
            return null;

        var owners = selectedElement.Document.Root.Descendants()
            .Where(e => !ReferenceEquals(e, selectedElement))
            .Where(e => e.Elements("Pieces").Concat(e.Elements("Pages"))
                .Any(piece => string.Equals(NormalizePieceName(piece.Value), itemName.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (preferScreenOnly)
            return owners.FirstOrDefault(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase));

        return owners.FirstOrDefault(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            ?? owners.FirstOrDefault(e => string.Equals(e.Name.LocalName, "TabBox", StringComparison.OrdinalIgnoreCase))
            ?? owners.FirstOrDefault(e => string.Equals(e.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase))
            ?? owners.FirstOrDefault();
    }

    public static string DescribePreviewRoot(XElement? previewRoot)
    {
        if (previewRoot is null)
            return "No previewable Screen or supported visual element was found for the current selection.";

        var visualElements = GetVisualElements(previewRoot);
        var name = CreateInfo(previewRoot).DisplayName.Replace("★ ", "");
        return $"Previewing {name} | Rendered visual boxes: {visualElements.Count}";
    }

    private static PropertyRow Row(string property, string? value) => new()
    {
        Property = property,
        Value = string.IsNullOrWhiteSpace(value) ? "" : value.Trim(),
        IsEditable = IsEditableProperty(property),
        Options = GetOptionsForProperty(property)
    };

    private static bool IsEditableProperty(string property)
    {
        if (property.Equals("Element Type", StringComparison.OrdinalIgnoreCase)) return false;
        if (property.Equals("Pieces Count", StringComparison.OrdinalIgnoreCase)) return false;
        if (property.Equals("Child Element Count", StringComparison.OrdinalIgnoreCase)) return false;
        if (property.Equals("Attribute Count", StringComparison.OrdinalIgnoreCase)) return false;
        if (property.Equals("Line Number", StringComparison.OrdinalIgnoreCase)) return false;
        if (property.Equals("Line Position", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private static IReadOnlyList<string> GetOptionsForProperty(string property)
    {
        var boolOptions = new[] { "", "true", "false" };
        if (property.StartsWith("Style_", StringComparison.OrdinalIgnoreCase)) return boolOptions;
        if (property.Equals("RelativePosition", StringComparison.OrdinalIgnoreCase)) return boolOptions;
        if (property.Equals("AutoStretch", StringComparison.OrdinalIgnoreCase)) return boolOptions;
        if (property.Equals("NoWrap", StringComparison.OrdinalIgnoreCase)) return boolOptions;
        if (property.Equals("AlignCenter", StringComparison.OrdinalIgnoreCase)) return boolOptions;
        if (property.Equals("AlignRight", StringComparison.OrdinalIgnoreCase)) return boolOptions;
        if (property.Equals("Font", StringComparison.OrdinalIgnoreCase)) return new[] { "", "1", "2", "3", "4", "5", "6" };
        if (property.Equals("TextColor", StringComparison.OrdinalIgnoreCase) || property.Equals("IconBackground", StringComparison.OrdinalIgnoreCase) || property.Equals("BackgroundColor", StringComparison.OrdinalIgnoreCase) || property.Equals("FillColor", StringComparison.OrdinalIgnoreCase) || property.Equals("GaugeColor", StringComparison.OrdinalIgnoreCase)) return new[] { "", "255 255 255", "240 240 240", "255 0 0", "0 255 0", "0 0 255", "255 255 0", "80 80 110", "120 90 160" };
        if (property.Equals("Element Type", StringComparison.OrdinalIgnoreCase)) return new[] { "Screen", "Page", "Label", "Button", "Gauge", "InvSlot", "StaticAnimation", "Listbox", "Slider", "TileLayoutBox", "Editbox", "Combobox", "TabBox", "STMLbox", "LayoutBox" };
        return new[] { "" };
    }

    public static bool SetEditablePropertyValue(XElement element, string property, string? value)
    {
        if (!IsEditableProperty(property))
            return false;

        var cleaned = value?.Trim() ?? string.Empty;

        if (property.Equals("item", StringComparison.OrdinalIgnoreCase))
        {
            var current = GetAttributeValue(element, "item")?.Trim() ?? string.Empty;
            if (string.Equals(current, cleaned, StringComparison.Ordinal)) return false;
            if (string.IsNullOrWhiteSpace(cleaned)) element.SetAttributeValue("item", null);
            else SetItemName(element, cleaned);
            return true;
        }

        if (property.StartsWith("Attribute: ", StringComparison.OrdinalIgnoreCase))
        {
            var attributeName = property.Substring("Attribute: ".Length).Trim();
            var current = GetAttributeValue(element, attributeName)?.Trim() ?? string.Empty;
            if (string.Equals(current, cleaned, StringComparison.Ordinal)) return false;
            element.SetAttributeValue(attributeName, string.IsNullOrWhiteSpace(cleaned) ? null : cleaned);
            return true;
        }

        if (property.Equals("Location X", StringComparison.OrdinalIgnoreCase) || property.Equals("Location Y", StringComparison.OrdinalIgnoreCase))
        {
            var current = GetLocation(element) ?? (x: 0, y: 0);
            var parsed = TryParseInt(cleaned);
            if (parsed is null) return false;
            var x = property.Equals("Location X", StringComparison.OrdinalIgnoreCase) ? parsed.Value : current.x;
            var y = property.Equals("Location Y", StringComparison.OrdinalIgnoreCase) ? parsed.Value : current.y;
            if (current.x == x && current.y == y) return false;
            SetLocation(element, x, y);
            return true;
        }

        if (property.Equals("Size CX", StringComparison.OrdinalIgnoreCase) || property.Equals("Size CY", StringComparison.OrdinalIgnoreCase))
        {
            var current = GetSize(element) ?? (cx: 1, cy: 1);
            var parsed = TryParseInt(cleaned);
            if (parsed is null) return false;
            var cx = property.Equals("Size CX", StringComparison.OrdinalIgnoreCase) ? parsed.Value : current.cx;
            var cy = property.Equals("Size CY", StringComparison.OrdinalIgnoreCase) ? parsed.Value : current.cy;
            cx = Math.Max(1, cx);
            cy = Math.Max(1, cy);
            if (current.cx == cx && current.cy == cy) return false;
            SetSize(element, cx, cy);
            return true;
        }

        var directChildProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ScreenID", "EQType", "Text", "TooltipReference", "Font", "TextColor",
            "NoWrap", "AlignCenter", "AlignRight", "RelativePosition", "AutoStretch",
            "LeftAnchorOffset", "TopAnchorOffset", "RightAnchorOffset", "BottomAnchorOffset",
            "Style_Transparent", "Style_Titlebar", "Style_Closebox", "Style_Minimizebox",
            "Style_VScroll", "Style_HScroll", "DrawTemplate", "Texture", "Animation", "Background",
            "Normal", "Pressed", "IconBackground", "BackgroundColor", "FillColor", "GaugeColor"
        };

        if (directChildProperties.Contains(property))
        {
            var current = IsRgbProperty(property) ? GetRgbOrDirectChildValue(element, property) : (GetDirectChildValue(element, property)?.Trim() ?? string.Empty);
            if (string.Equals(current, cleaned, StringComparison.Ordinal)) return false;
            SetDirectChildValue(element, property, cleaned, removeIfBlank: true);
            return true;
        }

        return false;
    }

    private static string? GetAttributeValue(XElement element, string attributeName)
    {
        return element.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, attributeName, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    private static string? GetDirectChildValue(XElement element, string childName)
    {
        return element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, childName, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    private static string? GetNestedDirectChildValue(XElement element, string parentName, string childName)
    {
        var parent = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, parentName, StringComparison.OrdinalIgnoreCase));
        if (parent is null) return null;
        return GetDirectChildValue(parent, childName);
    }


    private static IReadOnlyList<XElement> GetRenderableElements(XElement previewRoot)
    {
        var results = new List<XElement>();
        var seen = new HashSet<XElement>();

        void AddUnique(XElement element)
        {
            if (seen.Add(element))
                results.Add(element);
        }

        foreach (var element in previewRoot.DescendantsAndSelf())
            AddUnique(element);

        // Screens and Pages can reference controls that are defined elsewhere in the file via Pieces.
        // Treat any preview root with direct Pieces entries as an associative container so that
        // selecting a Page can render the controls it owns just like selecting a Screen.
        if (!previewRoot.Elements("Pieces").Any())
            return results;

        var document = previewRoot.Document;
        if (document?.Root is null)
            return results;

        var itemLookup = document.Descendants()
            .Where(e => !string.IsNullOrWhiteSpace(GetAttributeValue(e, "item")))
            .GroupBy(e => GetAttributeValue(e, "item")!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var piece in previewRoot.Elements("Pieces"))
        {
            var pieceName = piece.Value.Trim();
            if (string.IsNullOrWhiteSpace(pieceName))
                continue;

            if (itemLookup.TryGetValue(pieceName, out var referencedElement))
                AddUnique(referencedElement);
        }

        return results;
    }

    private static (int x, int y) GetAbsoluteLocationRelativeToRoot(XElement element, XElement previewRoot, (int x, int y)? rootLocation, bool includePreviewRootLocation)
    {
        var rootOffset = includePreviewRootLocation ? (rootLocation ?? (x: 0, y: 0)) : (x: 0, y: 0);

        if (ReferenceEquals(element, previewRoot))
            return rootOffset;

        var x = 0;
        var y = 0;
        var chain = element.AncestorsAndSelf().Reverse().SkipWhile(e => !ReferenceEquals(e, previewRoot)).ToList();

        if (chain.Count == 0)
        {
            var ownLocation = GetLocation(element) ?? (x: 0, y: 0);
            return (rootOffset.x + ownLocation.x, rootOffset.y + ownLocation.y);
        }

        x += rootOffset.x;
        y += rootOffset.y;

        foreach (var node in chain)
        {
            var loc = GetLocation(node);
            if (loc is null)
                continue;

            if (ReferenceEquals(node, previewRoot))
                continue;

            x += loc.Value.x;
            y += loc.Value.y;
        }

        return (x, y);
    }

    private static (int x, int y)? GetLocation(XElement element)
    {
        var x = TryParseInt(GetNestedDirectChildValue(element, "Location", "X"));
        var y = TryParseInt(GetNestedDirectChildValue(element, "Location", "Y"));

        if (x is null && y is null)
            return null;

        return (x ?? 0, y ?? 0);
    }

    private static (int cx, int cy)? GetSize(XElement element)
    {
        var cx = TryParseInt(GetNestedDirectChildValue(element, "Size", "CX"));
        var cy = TryParseInt(GetNestedDirectChildValue(element, "Size", "CY"));

        if (cx is null && cy is null)
            return null;

        return (cx ?? 1, cy ?? 1);
    }

    private static int? TryParseInt(string? value)
    {
        if (int.TryParse(value?.Trim(), out var parsed))
            return parsed;

        return null;
    }


    public static IReadOnlyList<ValidationIssue> ValidateDocument(XDocument document)
    {
        var issues = new List<ValidationIssue>();
        if (document.Root is null)
        {
            issues.Add(new ValidationIssue { Severity = "Error", Message = "XML document has no root element." });
            return issues;
        }

        var allElements = document.Descendants().ToList();
        var itemElements = allElements
            .Where(e => !string.IsNullOrWhiteSpace(GetAttributeValue(e, "item")))
            .ToList();

        foreach (var duplicateGroup in itemElements
            .GroupBy(e => GetAttributeValue(e, "item")!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1))
        {
            foreach (var element in duplicateGroup)
                AddIssue(issues, "Error", $"Duplicate item name '{duplicateGroup.Key}'. EQ UI item names should be unique.", element);
        }

        var itemLookup = itemElements
            .GroupBy(e => GetAttributeValue(e, "item")!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var referencedPieceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var screen in allElements.Where(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase)))
        {
            var screenName = GetAttributeValue(screen, "item") ?? GetDirectChildValue(screen, "ScreenID") ?? "<unnamed Screen>";
            var pieces = screen.Elements("Pieces").ToList();
            if (GetSize(screen) is null)
                AddIssue(issues, "Warning", $"Screen '{screenName}' has no Size block.", screen);
            if (pieces.Count == 0)
                AddIssue(issues, "Warning", $"Screen '{screenName}' has no direct Pieces entries.", screen);

            foreach (var piece in pieces)
            {
                var pieceName = NormalizePieceName(piece.Value);
                if (string.IsNullOrWhiteSpace(pieceName))
                {
                    AddIssue(issues, "Warning", $"Screen '{screenName}' has a blank Pieces entry.", piece);
                    continue;
                }

                referencedPieceNames.Add(pieceName);
                if (!itemLookup.ContainsKey(pieceName))
                    AddIssue(issues, "Error", $"Pieces entry '{pieceName}' on Screen '{screenName}' references an element that does not exist.", piece);
            }
        }

        foreach (var element in itemElements.Where(e => KnownVisualElements.Contains(e.Name.LocalName)))
        {
            var itemName = GetAttributeValue(element, "item") ?? "<unnamed>";
            if (GetDirectChildValue(element, "ScreenID") is null)
                AddIssue(issues, "Info", $"Visual element '{itemName}' has no ScreenID. This may be intentional, but EQ UI elements commonly use one.", element);

            var locationX = GetNestedDirectChildValue(element, "Location", "X");
            var locationY = GetNestedDirectChildValue(element, "Location", "Y");
            var sizeCx = GetNestedDirectChildValue(element, "Size", "CX");
            var sizeCy = GetNestedDirectChildValue(element, "Size", "CY");

            if (locationX is null && locationY is null && !string.Equals(element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
                AddIssue(issues, "Warning", $"Visual element '{itemName}' has no Location. It may be layout-driven or may appear at 0,0.", element);
            else
            {
                if (locationX is not null && TryParseInt(locationX) is null)
                    AddIssue(issues, "Error", $"Visual element '{itemName}' has non-numeric Location/X value '{locationX.Trim()}'.", element);
                if (locationY is not null && TryParseInt(locationY) is null)
                    AddIssue(issues, "Error", $"Visual element '{itemName}' has non-numeric Location/Y value '{locationY.Trim()}'.", element);
            }

            if (sizeCx is null && sizeCy is null)
                AddIssue(issues, "Warning", $"Visual element '{itemName}' has no Size. It cannot be rendered or resized reliably.", element);
            else
            {
                if (sizeCx is not null && TryParseInt(sizeCx) is null)
                    AddIssue(issues, "Error", $"Visual element '{itemName}' has non-numeric Size/CX value '{sizeCx.Trim()}'.", element);
                if (sizeCy is not null && TryParseInt(sizeCy) is null)
                    AddIssue(issues, "Error", $"Visual element '{itemName}' has non-numeric Size/CY value '{sizeCy.Trim()}'.", element);
            }
        }

        foreach (var element in itemElements.Where(e => KnownVisualElements.Contains(e.Name.LocalName)))
        {
            var itemName = GetAttributeValue(element, "item");
            if (string.IsNullOrWhiteSpace(itemName))
                continue;

            if (!referencedPieceNames.Contains(itemName) && !string.Equals(element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
                AddIssue(issues, "Info", $"Visual element '{itemName}' is defined but is not included in any direct Screen Pieces list.", element);
        }

        foreach (var element in itemElements.Where(e => KnownVisualElements.Contains(e.Name.LocalName)))
        {
            var itemName = GetAttributeValue(element, "item") ?? GetDirectChildValue(element, "ScreenID") ?? element.Name.LocalName;
            var size = GetSize(element);
            var location = GetLocation(element);

            if (size is not null)
            {
                if (size.Value.cx < 0 || size.Value.cy < 0)
                    AddIssue(issues, "Error", $"Visual element '{itemName}' has a negative Size value. EQ controls should not have negative width or height.", element);
                else if (size.Value.cx == 0 || size.Value.cy == 0)
                    AddIssue(issues, "Warning", $"Visual element '{itemName}' has zero width or height and may not be visible.", element);
            }

            var owningScreen = FindOwningScreen(element);
            if (owningScreen is not null && !ReferenceEquals(owningScreen, element) && size is not null && location is not null)
            {
                var ownerSize = GetSize(owningScreen);
                if (ownerSize is not null && (location.Value.x < 0 || location.Value.y < 0 || location.Value.x + size.Value.cx > ownerSize.Value.cx || location.Value.y + size.Value.cy > ownerSize.Value.cy))
                {
                    var ownerName = GetAttributeValue(owningScreen, "item") ?? GetDirectChildValue(owningScreen, "ScreenID") ?? "owning Screen";
                    AddIssue(issues, "Info", $"Visual element '{itemName}' extends outside '{ownerName}' bounds. This may be intentional, but it can make the control hard to edit or see.", element);
                }
            }

            if (string.Equals(GetDirectChildValue(element, "AutoStretch"), "true", StringComparison.OrdinalIgnoreCase) ||
                HasAnyDirectChild(element, "LeftAnchorOffset", "TopAnchorOffset", "RightAnchorOffset", "BottomAnchorOffset"))
            {
                AddIssue(issues, "Info", $"Visual element '{itemName}' uses AutoStretch or anchor offsets. In-game placement may be partly controlled by anchors rather than only Location/Size.", element);
            }

            if (location is null && element.Ancestors().Any(a => string.Equals(a.Name.LocalName, "TileLayoutBox", StringComparison.OrdinalIgnoreCase) || string.Equals(a.Name.LocalName, "LayoutBox", StringComparison.OrdinalIgnoreCase) || string.Equals(a.Name.LocalName, "VerticalLayoutBox", StringComparison.OrdinalIgnoreCase) || string.Equals(a.Name.LocalName, "HorizontalLayoutBox", StringComparison.OrdinalIgnoreCase)))
            {
                AddIssue(issues, "Info", $"Visual element '{itemName}' is inside a layout container and may be positioned by that container rather than a direct Location block.", element);
            }
        }

        foreach (var container in allElements.Where(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase) || string.Equals(e.Name.LocalName, "Page", StringComparison.OrdinalIgnoreCase)))
        {
            var childrenWithScreenIds = container.Descendants()
                .Where(e => !ReferenceEquals(e, container))
                .Where(e => !string.IsNullOrWhiteSpace(GetDirectChildValue(e, "ScreenID")))
                .GroupBy(e => GetDirectChildValue(e, "ScreenID")!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1);

            foreach (var group in childrenWithScreenIds)
            {
                foreach (var element in group)
                    AddIssue(issues, "Warning", $"ScreenID '{group.Key}' is duplicated within the same Screen/Page container. This may confuse EQ UI references or scripts.", element);
            }
        }

        foreach (var layout in allElements.Where(e => string.Equals(e.Name.LocalName, "TileLayoutBox", StringComparison.OrdinalIgnoreCase) || string.Equals(e.Name.LocalName, "LayoutBox", StringComparison.OrdinalIgnoreCase) || string.Equals(e.Name.LocalName, "VerticalLayoutBox", StringComparison.OrdinalIgnoreCase) || string.Equals(e.Name.LocalName, "HorizontalLayoutBox", StringComparison.OrdinalIgnoreCase)))
        {
            var name = GetAttributeValue(layout, "item") ?? GetDirectChildValue(layout, "ScreenID") ?? layout.Name.LocalName;
            AddIssue(issues, "Info", $"'{name}' is a {layout.Name.LocalName}. Child positions may be controlled by layout rules, cell sizes, anchors, or pieces order. Visual drag edits may not exactly match the in-game result.", layout);
        }

        foreach (var element in allElements)
        {
            var drawTemplate = GetDirectChildValue(element, "DrawTemplate")?.Trim();
            if (!string.IsNullOrWhiteSpace(drawTemplate) && !itemLookup.ContainsKey(drawTemplate))
            {
                var sourceName = GetAttributeValue(element, "item") ?? GetDirectChildValue(element, "ScreenID") ?? element.Name.LocalName;
                AddIssue(issues, "Info", $"'{sourceName}' references DrawTemplate '{drawTemplate}', but that template was not found in this XML. It may be defined in another EQUI include, so the preview uses an approximation.", element);
            }
        }

        foreach (var anim in allElements.Where(e => IsTextureLikeElement(e)))
        {
            var name = GetAttributeValue(anim, "item") ?? GetDirectChildValue(anim, "ScreenID") ?? anim.Name.LocalName;
            AddIssue(issues, "Info", $"'{name}' is texture/template-related ({anim.Name.LocalName}). Phase 2 preview approximates these resources unless the texture/template can be resolved directly in this XML.", anim);
        }

        return issues;
    }

    public static XElement? FindOwningScreen(XElement element)
    {
        if (string.Equals(element.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            return element;

        var ancestor = element.Ancestors().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase));
        if (ancestor is not null)
            return ancestor;

        var itemName = GetAttributeValue(element, "item");
        if (string.IsNullOrWhiteSpace(itemName) || element.Document?.Root is null)
            return null;

        return element.Document.Root.Descendants()
            .Where(e => string.Equals(e.Name.LocalName, "Screen", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(screen => screen.Elements("Pieces")
                .Any(piece => string.Equals(NormalizePieceName(piece.Value), itemName.Trim(), StringComparison.OrdinalIgnoreCase)));
    }

    public static IReadOnlyList<PiecesReference> GetIncludedPiecesForScreen(XElement? screen)
    {
        if (screen is null)
            return Array.Empty<PiecesReference>();

        var lookup = CreateItemLookup(screen.Document);
        var list = new List<PiecesReference>();
        var index = 1;
        foreach (var piece in screen.Elements("Pieces"))
        {
            var name = NormalizePieceName(piece.Value);
            lookup.TryGetValue(name, out var referenced);
            list.Add(new PiecesReference
            {
                Index = index++,
                Name = name,
                Status = referenced is null ? "Missing reference" : "Included",
                ElementType = referenced?.Name.LocalName ?? "",
                LineNumber = GetLineNumber(piece),
                PieceElement = piece,
                ReferencedElement = referenced
            });
        }
        return list;
    }

    public static IReadOnlyList<PiecesReference> GetDefinedButNotIncludedForScreen(XElement? screen)
    {
        if (screen?.Document?.Root is null)
            return Array.Empty<PiecesReference>();

        var included = new HashSet<string>(screen.Elements("Pieces").Select(p => NormalizePieceName(p.Value)), StringComparer.OrdinalIgnoreCase);
        var list = new List<PiecesReference>();
        var index = 1;
        foreach (var element in screen.Document.Root.Descendants().Where(e => !string.IsNullOrWhiteSpace(GetAttributeValue(e, "item"))))
        {
            var name = GetAttributeValue(element, "item")!.Trim();
            if (included.Contains(name))
                continue;
            if (ReferenceEquals(element, screen))
                continue;
            if (!KnownVisualElements.Contains(element.Name.LocalName))
                continue;

            list.Add(new PiecesReference
            {
                Index = index++,
                Name = name,
                Status = "Defined but not included",
                ElementType = element.Name.LocalName,
                LineNumber = GetLineNumber(element),
                ReferencedElement = element
            });
        }
        return list;
    }

    public static IReadOnlyList<PiecesReference> GetMissingPiecesForScreen(XElement? screen)
    {
        return GetIncludedPiecesForScreen(screen)
            .Where(p => p.ReferencedElement is null)
            .ToList();
    }


    public static XElement DuplicateElement(XElement sourceElement, XElement? owningScreen, int offsetX = 10, int offsetY = 10)
    {
        var clone = new XElement(sourceElement);
        var baseItem = GetAttributeValue(sourceElement, "item") ?? sourceElement.Name.LocalName;
        clone.SetAttributeValue("item", GenerateUniqueItemName(sourceElement.Document, baseItem + "_Copy"));

        var screenIdElement = clone.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "ScreenID", StringComparison.OrdinalIgnoreCase));
        if (screenIdElement is not null)
            screenIdElement.Value = GenerateUniqueScreenId(sourceElement.Document, screenIdElement.Value.Trim() + "_Copy");

        OffsetLocation(clone, offsetX, offsetY);
        sourceElement.AddAfterSelf(clone);

        if (owningScreen is not null)
            AddPieceToScreen(owningScreen, clone);

        return clone;
    }

    public static XElement CreateNewVisualElement(
        XElement screen,
        string elementType,
        int x = 10,
        int y = 10,
        int? cx = null,
        int? cy = null,
        string? requestedItemName = null,
        string? requestedScreenId = null,
        string? requestedText = null)
    {
        var itemBase = string.IsNullOrWhiteSpace(requestedItemName) ? "New" + elementType : requestedItemName.Trim();
        var itemName = GenerateUniqueItemName(screen.Document, itemBase);
        var screenIdBase = string.IsNullOrWhiteSpace(requestedScreenId) ? itemName : requestedScreenId.Trim();
        var screenId = GenerateUniqueScreenId(screen.Document, screenIdBase);

        var width = Math.Max(1, cx ?? (elementType.Equals("InvSlot", StringComparison.OrdinalIgnoreCase) ? 40 : 120));
        var height = Math.Max(1, cy ?? (elementType.Equals("Label", StringComparison.OrdinalIgnoreCase) ? 20 : 30));

        var element = new XElement(elementType,
            new XAttribute("item", itemName),
            new XElement("ScreenID", screenId),
            new XElement("RelativePosition", "true"),
            new XElement("Location", new XElement("X", x), new XElement("Y", y)),
            new XElement("Size", new XElement("CX", width), new XElement("CY", height))
        );

        if (elementType.Equals("Label", StringComparison.OrdinalIgnoreCase) || elementType.Equals("Button", StringComparison.OrdinalIgnoreCase))
            element.Add(new XElement("Text", string.IsNullOrWhiteSpace(requestedText) ? itemName : requestedText.Trim()));
        else if (elementType.Equals("Gauge", StringComparison.OrdinalIgnoreCase))
            element.Add(new XElement("FillTint", new XElement("R", 255), new XElement("G", 255), new XElement("B", 255)));

        var firstPiece = screen.Elements("Pieces").FirstOrDefault();
        if (firstPiece is not null)
            firstPiece.AddBeforeSelf(element);
        else
            screen.Add(element);

        AddPieceToScreen(screen, element);
        return element;
    }

    private static bool IsRgbProperty(string? property)
    {
        if (string.IsNullOrWhiteSpace(property))
            return false;
        return property.Equals("TextColor", StringComparison.OrdinalIgnoreCase)
            || property.Equals("IconBackground", StringComparison.OrdinalIgnoreCase)
            || property.Equals("BackgroundColor", StringComparison.OrdinalIgnoreCase)
            || property.Equals("FillColor", StringComparison.OrdinalIgnoreCase)
            || property.Equals("GaugeColor", StringComparison.OrdinalIgnoreCase)
            || property.EndsWith("Color", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetRgbOrDirectChildValue(XElement element, string childName)
    {
        var child = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, childName, StringComparison.OrdinalIgnoreCase));
        if (child is null)
            return string.Empty;

        var rText = child.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "R", StringComparison.OrdinalIgnoreCase))?.Value;
        var gText = child.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "G", StringComparison.OrdinalIgnoreCase))?.Value;
        var bText = child.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "B", StringComparison.OrdinalIgnoreCase))?.Value;
        if (int.TryParse(rText, out var r) && int.TryParse(gText, out var g) && int.TryParse(bText, out var b))
            return $"{ClampByte(r)} {ClampByte(g)} {ClampByte(b)}";

        return child.Value.Trim();
    }

    private static bool TryParseRgb(string? value, out int r, out int g, out int b)
    {
        r = g = b = 0;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var parts = value.Replace(",", " ").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
            return false;
        if (int.TryParse(parts[0], out var rv) && int.TryParse(parts[1], out var gv) && int.TryParse(parts[2], out var bv))
        {
            r = ClampByte(rv);
            g = ClampByte(gv);
            b = ClampByte(bv);
            return true;
        }
        return false;
    }

    private static int ClampByte(int value) => Math.Max(0, Math.Min(255, value));

    public static void SetDirectChildValue(XElement element, string childName, string? value, bool removeIfBlank = false)
    {
        var existing = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, childName, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(value) && removeIfBlank)
        {
            existing?.Remove();
            return;
        }

        if (IsRgbProperty(childName) && TryParseRgb(value, out var r, out var g, out var b))
        {
            if (existing is null)
            {
                element.Add(new XElement(childName, new XElement("R", r), new XElement("G", g), new XElement("B", b)));
            }
            else
            {
                existing.RemoveNodes();
                existing.Add(new XElement("R", r), new XElement("G", g), new XElement("B", b));
            }
            return;
        }

        if (existing is null)
            element.Add(new XElement(childName, value?.Trim() ?? string.Empty));
        else
            existing.Value = value?.Trim() ?? string.Empty;
    }

    public static void SetItemName(XElement element, string newItemName)
    {
        var oldItemName = GetAttributeValue(element, "item")?.Trim();
        var cleaned = newItemName.Trim();
        element.SetAttributeValue("item", cleaned);

        if (!string.IsNullOrWhiteSpace(oldItemName) && element.Document?.Root is not null)
        {
            foreach (var piece in element.Document.Root.Descendants().Where(e => string.Equals(e.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase)))
            {
                if (string.Equals(NormalizePieceName(piece.Value), oldItemName, StringComparison.OrdinalIgnoreCase))
                    piece.Value = cleaned;
            }
        }
    }

    public static void SetScreenId(XElement element, string newScreenId)
    {
        var screenIdElement = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "ScreenID", StringComparison.OrdinalIgnoreCase));
        if (screenIdElement is null)
            element.AddFirst(new XElement("ScreenID", newScreenId.Trim()));
        else
            screenIdElement.Value = newScreenId.Trim();
    }

    private static string GenerateUniqueItemName(XDocument? document, string baseName)
    {
        var existing = new HashSet<string>(document?.Root?.Descendants()
            .Select(e => GetAttributeValue(e, "item"))
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!.Trim()) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);

        var cleanedBase = string.IsNullOrWhiteSpace(baseName) ? "NewElement" : baseName.Trim();
        var candidate = cleanedBase;
        var index = 1;
        while (existing.Contains(candidate))
            candidate = $"{cleanedBase}{index++}";
        return candidate;
    }

    private static string GenerateUniqueScreenId(XDocument? document, string baseName)
    {
        var existing = new HashSet<string>(document?.Root?.Descendants()
            .Select(e => GetDirectChildValue(e, "ScreenID"))
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!.Trim()) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);

        var cleanedBase = string.IsNullOrWhiteSpace(baseName) ? "NewScreenID" : baseName.Trim();
        var candidate = cleanedBase;
        var index = 1;
        while (existing.Contains(candidate))
            candidate = $"{cleanedBase}{index++}";
        return candidate;
    }

    public static bool AddPieceToScreen(XElement screen, XElement elementToAdd)
    {
        var itemName = GetAttributeValue(elementToAdd, "item")?.Trim();
        if (string.IsNullOrWhiteSpace(itemName))
            return false;

        if (screen.Elements("Pieces").Any(p => string.Equals(p.Value.Trim(), itemName, StringComparison.OrdinalIgnoreCase)))
            return false;

        screen.Add(new XElement("Pieces", itemName));
        return true;
    }

    public static bool RemovePieceReference(XElement? pieceElement)
    {
        if (pieceElement is null || !string.Equals(pieceElement.Name.LocalName, "Pieces", StringComparison.OrdinalIgnoreCase))
            return false;
        pieceElement.Remove();
        return true;
    }

    public static string GetDisplayName(XElement element)
    {
        return CreateInfo(element).DisplayName.Replace("★ ", "");
    }

    private static Dictionary<string, XElement> CreateItemLookup(XDocument? document)
    {
        if (document?.Root is null)
            return new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);

        return document.Root.Descendants()
            .Where(e => !string.IsNullOrWhiteSpace(GetAttributeValue(e, "item")))
            .GroupBy(e => GetAttributeValue(e, "item")!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    private static bool HasAnyDirectChild(XElement element, params string[] childNames)
    {
        return childNames.Any(name => element.Elements().Any(e => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase)));
    }

    private static void AddIssue(List<ValidationIssue> issues, string severity, string message, XElement element)
    {
        issues.Add(new ValidationIssue
        {
            Severity = severity,
            Message = message,
            ElementType = element.Name.LocalName,
            ElementName = GetAttributeValue(element, "item") ?? GetDirectChildValue(element, "ScreenID") ?? element.Name.LocalName,
            LineNumber = GetLineNumber(element),
            Element = element
        });
    }

    private static int? GetLineNumber(XElement element)
    {
        var info = element as IXmlLineInfo;
        return info.HasLineInfo() ? info.LineNumber : null;
    }

    private static bool IsTextureLikeElement(XElement e)
    {
        return string.Equals(e.Name.LocalName, "StaticAnimation", StringComparison.OrdinalIgnoreCase)
            || string.Equals(e.Name.LocalName, "Ui2DAnimation", StringComparison.OrdinalIgnoreCase)
            || string.Equals(e.Name.LocalName, "TextureInfo", StringComparison.OrdinalIgnoreCase)
            || string.Equals(e.Name.LocalName, "Decal", StringComparison.OrdinalIgnoreCase);
    }

}
