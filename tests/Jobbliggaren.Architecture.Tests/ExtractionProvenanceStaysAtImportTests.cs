using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2353: the extractor's per-line geometry (<c>CvTextProvenance</c>, <c>CvLineProvenance</c>) is
/// CV-derived and exists at import only. The extractor builds it, the import hands it on and the
/// segmenter reads it. Code anywhere else naming the types could persist, log or return it.
/// </summary>
public class ExtractionProvenanceStaysAtImportTests
{
    private static readonly Regex Mention = new(@"\bCv(Text|Line)Provenance\b", RegexOptions.Compiled);

    private static readonly string[] AllowedFolders =
    [
        "Jobbliggaren.Application/Resumes/Abstractions/",
        "Jobbliggaren.Application/Resumes/Commands/ImportResume/",
        "Jobbliggaren.Infrastructure/Resumes/Parsing/",
    ];

    [Fact]
    public void Only_the_extraction_port_the_import_and_the_parser_name_the_provenance_types()
    {
        var outside = new List<string>();
        var inside = 0;
        foreach (var (relative, text) in SourceFiles())
        {
            if (AllowedFolders.Any(folder => relative.StartsWith(folder, StringComparison.Ordinal)))
            {
                inside += Mention.Count(StripComments(text));
                continue;
            }

            foreach (Match match in Mention.Matches(StripComments(text)))
                outside.Add(relative + ": " + match.Value);
        }

        inside.ShouldBeGreaterThan(0);
        outside.ShouldBeEmpty();
    }

    private static readonly string[] ProvenanceTypes =
    [
        "Jobbliggaren.Application.Resumes.Abstractions.CvTextProvenance",
        "Jobbliggaren.Application.Resumes.Abstractions.CvLineProvenance",
    ];

    private static readonly string[] Owners =
        ["ImportResumeCommandHandler", "PdfPigOpenXmlCvTextExtractor", "HeadingDrivenResumeSegmenter"];

    private static readonly string[] AllowedNamespaces =
    [
        "Jobbliggaren.Application.Resumes.Abstractions",
        "Jobbliggaren.Application.Resumes.Commands.ImportResume",
        "Jobbliggaren.Infrastructure.Resumes.Parsing",
    ];

    [Fact]
    public void Only_the_extraction_port_the_import_and_the_parser_reference_the_provenance_types_in_IL()
    {
        var referencing = new List<TypeDefinition>();
        foreach (var assembly in ProductionAssemblies.All)
        {
            using var definition = assembly.ReadDefinition();
            referencing.AddRange(definition.MainModule.GetTypes().Where(References).Select(Outermost));
        }

        var names = referencing.Select(type => type.Name).Distinct(StringComparer.Ordinal).ToList();
        Owners.ShouldBeSubsetOf(names);
        referencing.Where(type => !AllowedNamespaces.Contains(type.Namespace))
            .Select(type => type.FullName).Distinct(StringComparer.Ordinal).ShouldBeEmpty();
    }

    private static bool References(TypeDefinition type) =>
        Signatures(type).Any(signature => ProvenanceTypes.Any(name => signature.Contains(name, StringComparison.Ordinal)));

    private static IEnumerable<string> Signatures(TypeDefinition type)
    {
        if (type.BaseType is { } baseType)
            yield return baseType.FullName;
        foreach (var contract in type.Interfaces)
            yield return contract.InterfaceType.FullName;
        foreach (var field in type.Fields)
            yield return field.FieldType.FullName;
        foreach (var property in type.Properties)
            yield return property.PropertyType.FullName;
        foreach (var method in type.Methods)
        {
            yield return method.FullName;
            if (!method.HasBody)
                continue;
            foreach (var variable in method.Body.Variables)
                yield return variable.VariableType.FullName;
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.Operand is MemberReference member)
                    yield return member.FullName;
            }
        }
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is { } outer)
            type = outer;

        return type;
    }

    private static IEnumerable<(string Relative, string Text)> SourceFiles()
    {
        var root = SourceRoot();
        foreach (var path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            yield return (Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'), File.ReadAllText(path));
        }
    }

    private static string StripComments(string text) => Regex.Replace(text, @"//[^\r\n]*", string.Empty);

    private static string SourceRoot()
    {
        var root = Path.Combine(RepoRoot(), "src");
        Directory.Exists(root).ShouldBeTrue($"Hittade inte src-roten: {root}");
        return root;
    }

    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));
}
