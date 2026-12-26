using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace EQUILayoutStudio.Services;

// Tracks editor text separately from the last applied document. No parsing or writes
// happen while typing, so invalid/incomplete XML remains recoverable in the editor.
public sealed class XmlEditBuffer
{
    private string _appliedText = string.Empty;
    public bool HasPendingChanges { get; private set; }

    public void Reset(string appliedText)
    {
        _appliedText = NormalizeNewlines(appliedText);
        HasPendingChanges = false;
    }

    public void Update(string text) =>
        HasPendingChanges = !string.Equals(_appliedText, NormalizeNewlines(text), StringComparison.Ordinal);

    public static XDocument ParseCandidate(string text, XDocument currentDocument)
    {
        using var input = new StringReader(text);
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Parse,
            XmlResolver = null,
            MaxCharactersFromEntities = 1_000_000
        });
        var candidate = XDocument.Load(reader, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
        // The model-to-editor serializer omits the declaration. Keep the original
        // encoding/version unless the user explicitly supplies a new declaration.
        if (candidate.Declaration is null && currentDocument.Declaration is not null)
            candidate.Declaration = new XDeclaration(currentDocument.Declaration);
        return candidate;
    }

    private static string NormalizeNewlines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
}
