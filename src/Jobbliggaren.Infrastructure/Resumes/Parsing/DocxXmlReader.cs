using System.Collections.Frozen;
using System.Xml;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Reads a part of a Word file so that one saved as "Strict Open XML Document" reads as an ordinary one (#2465). The two
/// forms hold nearly the same elements under other names, so an element or an attribute of the Strict form is given with
/// the ordinary name. Every part is opened here, those the personnummer scan reads too: a name known in one reading and
/// not in another would be text that is imported and never scanned.
/// </summary>
internal sealed class DocxXmlReader : XmlReader
{
    private const string OrdinaryRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictRelationships = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    private const string OrdinaryWord = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string StrictWordDrawing = "http://purl.oclc.org/ooxml/drawingml/wordprocessingDrawing";
    private const string WordExtensions = "http://schemas.microsoft.com/office/word/2006/wordml";

    private static readonly FrozenDictionary<string, string> OrdinaryByStrict = new Dictionary<string, string>
    {
        ["http://purl.oclc.org/ooxml/wordprocessingml/main"] = OrdinaryWord,
        ["http://purl.oclc.org/ooxml/drawingml/main"] = "http://schemas.openxmlformats.org/drawingml/2006/main",
        [StrictWordDrawing] = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing",
        ["http://purl.oclc.org/ooxml/drawingml/picture"] = "http://schemas.openxmlformats.org/drawingml/2006/picture",
        ["http://purl.oclc.org/ooxml/drawingml/lockedCanvas"] = "http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas",
        ["http://purl.oclc.org/ooxml/drawingml/chart"] = "http://schemas.openxmlformats.org/drawingml/2006/chart",
        ["http://purl.oclc.org/ooxml/officeDocument/math"] = "http://schemas.openxmlformats.org/officeDocument/2006/math",
        ["http://purl.oclc.org/ooxml/officeDocument/extendedProperties"] =
            "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties",
        [StrictRelationships] = OrdinaryRelationships,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> StrictByOrdinary =
        OrdinaryByStrict.ToFrozenDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    private readonly XmlReader _inner;

    private DocxXmlReader(XmlReader inner) => _inner = inner;

    public static new XmlReader Create(Stream part, XmlReaderSettings settings) => new DocxXmlReader(XmlReader.Create(part, settings));

    /// <summary>The type of a relationship, as an ordinary file names it.</summary>
    internal static string RelationshipType(XmlReader relationship)
    {
        var type = relationship.GetAttribute("Type") ?? string.Empty;
        return type.StartsWith(StrictRelationships + "/", StringComparison.Ordinal)
            ? OrdinaryRelationships + type[StrictRelationships.Length..]
            : type;
    }

    // Word 16 gives a shape, a group, a drawing canvas and the text of a text box other namespaces in the two forms, that
    // no table of namespaces can pair.
    public override string NamespaceURI => (_inner.NamespaceURI, _inner.LocalName) switch
    {
        (WordExtensions or StrictWordDrawing, "txbxContent") => OrdinaryWord,
        (StrictWordDrawing, "wsp") => "http://schemas.microsoft.com/office/word/2010/wordprocessingShape",
        (StrictWordDrawing, "wgp" or "grpSp") => "http://schemas.microsoft.com/office/word/2010/wordprocessingGroup",
        (StrictWordDrawing, "wpc") => "http://schemas.microsoft.com/office/word/2010/wordprocessingCanvas",
        (var name, _) => OrdinaryByStrict.GetValueOrDefault(name, name),
    };

    public override string? GetAttribute(string name, string? namespaceURI) =>
        _inner.GetAttribute(name, namespaceURI)
        ?? (Strict(namespaceURI) is { } strict ? _inner.GetAttribute(name, strict) : null);

    public override bool MoveToAttribute(string name, string? ns) =>
        _inner.MoveToAttribute(name, ns) || (Strict(ns) is { } strict && _inner.MoveToAttribute(name, strict));

    private static string? Strict(string? ordinary) => ordinary is null ? null : StrictByOrdinary.GetValueOrDefault(ordinary);

    public override XmlReaderSettings? Settings => _inner.Settings;
    public override int AttributeCount => _inner.AttributeCount;
    public override string BaseURI => _inner.BaseURI;
    public override int Depth => _inner.Depth;
    public override bool EOF => _inner.EOF;
    public override bool IsEmptyElement => _inner.IsEmptyElement;
    public override string LocalName => _inner.LocalName;
    public override XmlNameTable NameTable => _inner.NameTable;
    public override XmlNodeType NodeType => _inner.NodeType;
    public override string Prefix => _inner.Prefix;
    public override ReadState ReadState => _inner.ReadState;
    public override string Value => _inner.Value;
    public override string GetAttribute(int i) => _inner.GetAttribute(i);
    public override string? GetAttribute(string name) => _inner.GetAttribute(name);
    public override string? LookupNamespace(string prefix) => _inner.LookupNamespace(prefix);
    public override bool MoveToAttribute(string name) => _inner.MoveToAttribute(name);
    public override bool MoveToElement() => _inner.MoveToElement();
    public override bool MoveToFirstAttribute() => _inner.MoveToFirstAttribute();
    public override bool MoveToNextAttribute() => _inner.MoveToNextAttribute();
    public override bool Read() => _inner.Read();
    public override bool ReadAttributeValue() => _inner.ReadAttributeValue();
    public override void ResolveEntity() => _inner.ResolveEntity();
    public override void Skip() => _inner.Skip();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _inner.Dispose();

        base.Dispose(disposing);
    }
}
