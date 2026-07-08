using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace EQUILayoutStudio.Services;

public sealed class UiProjectResourceLoadResult
{
    public XDocument Document { get; init; } = new(new XElement("MergedUIResources"));
    public IReadOnlyList<string> LoadedFiles { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> MissingIncludes { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SearchFolders { get; init; } = Array.Empty<string>();
}

public static class UiProjectResourceService
{
    public static UiProjectResourceLoadResult LoadForXmlFile(string xmlFilePath)
    {
        var loadedFiles = new List<string>();
        var missingIncludes = new List<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new List<XElement>();

        var file = Path.GetFullPath(xmlFilePath);
        var folder = Path.GetDirectoryName(file) ?? Directory.GetCurrentDirectory();
        var siblingEqui = Path.Combine(folder, "EQUI.xml");

        // Load default UI resources first so custom UI resources loaded later can override them.
        // This covers common custom UI structures such as /uifiles/lastui/EQUI.xml including
        // ../default/EQUI.xml, and also helps when a window file is opened directly.
        var defaultFolder = FindDefaultUiFolder(folder);
        if (!string.IsNullOrWhiteSpace(defaultFolder))
        {
            var defaultEqui = Path.Combine(defaultFolder, "EQUI.xml");
            if (File.Exists(defaultEqui))
                LoadRecursive(Path.GetFullPath(defaultEqui), roots, loadedFiles, missingIncludes, visited);

            LoadFolderXmls(defaultFolder, roots, loadedFiles, missingIncludes, visited);
        }

        if (File.Exists(siblingEqui) && !string.Equals(Path.GetFullPath(siblingEqui), file, StringComparison.OrdinalIgnoreCase))
            LoadRecursive(Path.GetFullPath(siblingEqui), roots, loadedFiles, missingIncludes, visited);

        LoadFolderXmls(folder, roots, loadedFiles, missingIncludes, visited);
        LoadRecursive(file, roots, loadedFiles, missingIncludes, visited);

        var searchFolders = loadedFiles
            .Select(Path.GetDirectoryName)
            .Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
            .Select(p => Path.GetFullPath(p!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new UiProjectResourceLoadResult
        {
            Document = new XDocument(new XElement("MergedUIResources", roots)),
            LoadedFiles = loadedFiles,
            MissingIncludes = missingIncludes,
            SearchFolders = searchFolders
        };
    }

    private static string? FindDefaultUiFolder(string folder)
    {
        try
        {
            var fullFolder = Path.GetFullPath(folder);
            if (string.Equals(Path.GetFileName(fullFolder), "default", StringComparison.OrdinalIgnoreCase))
                return fullFolder;

            var parent = Directory.GetParent(fullFolder);
            if (parent is null)
                return null;

            var siblingDefault = Path.Combine(parent.FullName, "default");
            if (Directory.Exists(siblingDefault))
                return Path.GetFullPath(siblingDefault);

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static void LoadFolderXmls(string folder, List<XElement> roots, List<string> loadedFiles, List<string> missingIncludes, HashSet<string> visited)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return;

        foreach (var xml in Directory.EnumerateFiles(folder, "EQUI*.xml", SearchOption.TopDirectoryOnly).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            LoadRecursive(xml, roots, loadedFiles, missingIncludes, visited);
    }

    private static void LoadRecursive(string filePath, List<XElement> roots, List<string> loadedFiles, List<string> missingIncludes, HashSet<string> visited)
    {
        var fullPath = Path.GetFullPath(filePath);
        if (!visited.Add(fullPath))
            return;

        if (!File.Exists(fullPath))
        {
            missingIncludes.Add(fullPath);
            return;
        }

        XDocument doc;
        try
        {
            doc = LoadDocument(fullPath);
        }
        catch
        {
            missingIncludes.Add(fullPath + " (could not parse)");
            return;
        }

        var baseDir = Path.GetDirectoryName(fullPath) ?? Directory.GetCurrentDirectory();
        foreach (var include in doc.Descendants().Where(e => string.Equals(e.Name.LocalName, "Include", StringComparison.OrdinalIgnoreCase)))
        {
            var includeText = (include.Value ?? string.Empty).Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(includeText))
                continue;

            var includePath = ResolveIncludePath(baseDir, includeText);
            LoadRecursive(includePath, roots, loadedFiles, missingIncludes, visited);
        }

        if (doc.Root is not null)
        {
            roots.Add(new XElement("ResourceFile",
                new XAttribute("path", fullPath),
                new XAttribute("name", Path.GetFileName(fullPath)),
                doc.Root.Elements().Select(e => new XElement(e))));
        }
        loadedFiles.Add(fullPath);
    }

    private static string ResolveIncludePath(string baseDir, string includeText)
    {
        var includePath = includeText.Trim().Trim('"');
        if (!Path.IsPathRooted(includePath))
            includePath = Path.GetFullPath(Path.Combine(baseDir, includePath));

        if (File.Exists(includePath))
            return includePath;

        if (Directory.Exists(includePath))
        {
            var equi = Path.Combine(includePath, "EQUI.xml");
            if (File.Exists(equi))
                return equi;
        }

        // Some include entries are written without an extension. Try the XML variant before
        // reporting the include as missing.
        if (string.IsNullOrWhiteSpace(Path.GetExtension(includePath)))
        {
            var xml = includePath + ".xml";
            if (File.Exists(xml))
                return xml;
        }

        return includePath;
    }

    private static XDocument LoadDocument(string filePath)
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
}
