using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using EQUILayoutStudio.Models;

namespace EQUILayoutStudio.Services;

// A path is different from a set of previously rendered elements: revisiting a
// shared definition through a different branch is legitimate, not a cycle.
public sealed class ReferenceTraversal
{
    public const int DefaultMaximumDepth = 128;
    public const int DefaultMaximumVisits = 10_000;
    public const int MaximumIssues = 50;

    private readonly string _scope;
    private readonly ICollection<ValidationIssue>? _issues;
    private readonly int _maximumDepth;
    private readonly int _maximumVisits;
    private readonly List<XElement> _path = new();
    private readonly HashSet<XElement> _active = new();
    private int _visits;

    public bool IsExhausted { get; private set; }
    public bool HasWarnings { get; private set; }

    public ReferenceTraversal(string scope, ICollection<ValidationIssue>? issues = null,
        int maximumDepth = DefaultMaximumDepth, int maximumVisits = DefaultMaximumVisits)
    {
        if (maximumDepth < 1)
            throw new ArgumentOutOfRangeException(nameof(maximumDepth), "Traversal limits must be positive.");
        if (maximumVisits < 1)
            throw new ArgumentOutOfRangeException(nameof(maximumVisits), "Traversal limits must be positive.");
        _scope = scope;
        _issues = issues;
        _maximumDepth = maximumDepth;
        _maximumVisits = maximumVisits;
    }

    public IDisposable? Enter(XElement element)
    {
        if (IsExhausted)
            return null;
        if (_active.Contains(element))
        {
            Report("ReferenceCycle", element, "cycle detected");
            return null;
        }
        if (_path.Count >= _maximumDepth)
        {
            Report("ReferenceDepthLimit", element, $"depth limit of {_maximumDepth} reached");
            return null;
        }
        if (_visits >= _maximumVisits)
        {
            IsExhausted = true;
            Report("ReferenceWorkLimit", element, $"visit limit of {_maximumVisits} reached");
            return null;
        }

        _visits++;
        _active.Add(element);
        _path.Add(element);
        return new Visit(this, element);
    }

    private void Report(string code, XElement element, string reason)
    {
        HasWarnings = true;
        if (_issues is null || _issues.Count >= MaximumIssues)
            return;
        var prefix = $"[{code}] {_scope}:";
        if (_issues.Any(i => ReferenceEquals(i.Element, element) && i.Message.StartsWith(prefix, StringComparison.Ordinal)))
            return;

        var chain = string.Join(" -> ", _path.TakeLast(12).Append(element).Select(Describe));
        if (_path.Count > 12)
            chain = "... -> " + chain;
        var line = (IXmlLineInfo)element;
        _issues.Add(new ValidationIssue
        {
            Severity = "Warning",
            Message = $"{prefix} {reason}; branch skipped. {chain}",
            Element = element,
            ElementType = element.Name.LocalName,
            ElementName = Describe(element),
            LineNumber = line.HasLineInfo() ? line.LineNumber : null
        });
    }

    private static string Describe(XElement element)
    {
        var name = element.Attribute("item")?.Value ?? element.Element("ScreenID")?.Value ?? "(unnamed)";
        if (name.Length > 80)
            name = name[..80] + "...";
        return element.Name.LocalName + ":" + name;
    }

    private sealed class Visit : IDisposable
    {
        private ReferenceTraversal? _owner;
        private readonly XElement _element;

        public Visit(ReferenceTraversal owner, XElement element) { _owner = owner; _element = element; }
        public void Dispose()
        {
            if (_owner is null)
                return;
            _owner._path.RemoveAt(_owner._path.Count - 1);
            _owner._active.Remove(_element);
            _owner = null;
        }
    }
}
