using Mono.Cecil;
using Mono.Cecil.Cil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2538: the framework keeps an uploaded file above <c>FormOptions.MemoryBufferThreshold</c> in clear text in the temp
/// directory. Every endpoint that reads a form sets that threshold to its own upload limit, so no upload reaches the disk.
/// </summary>
public sealed class UploadsStayInMemoryTests : IDisposable
{
    private readonly AssemblyDefinition _api = ProductionAssemblies.Api.ReadDefinition();

    public void Dispose() => _api.Dispose();

    private const string FormOptions = "Microsoft.AspNetCore.Http.Features.FormOptions";

    [Fact]
    public void Every_form_is_read_with_a_memory_threshold_as_large_as_its_limit()
    {
        var readers = Methods().Where(m => Calls(m).Any(c => c.Name == "ReadFormAsync")).ToList();

        readers.Count.ShouldBeGreaterThanOrEqualTo(2, "the CV import and the feedback form");
        foreach (var reader in readers)
        {
            var limit = Value(reader, "set_MultipartBodyLengthLimit");
            limit.ShouldNotBeNull(reader.FullName);
            Value(reader, "set_MemoryBufferThreshold").ShouldBe(limit, reader.FullName);
        }
    }

    [Fact]
    public void No_body_is_buffered_with_the_default_threshold()
    {
        // A handler that takes one of these types, or any form value, has the framework read the form with its own options.
        Methods().Where(m => m.Parameters.Any(p => IsFormType(p.ParameterType)
                || p.CustomAttributes.Any(a => a.AttributeType.Name == "FromFormAttribute")))
            .Select(m => m.FullName).ShouldBeEmpty();
        _api.MainModule.GetTypes().SelectMany(t => t.Properties).Where(p => IsFormType(p.PropertyType))
            .Select(p => p.FullName).ShouldBeEmpty();

        Methods().Where(m => Calls(m).Any(c => c.Name is "EnableBuffering"
                || (c.Name == "get_Form" && c.DeclaringType.FullName == "Microsoft.AspNetCore.Http.HttpRequest")))
            .Select(m => m.FullName).ShouldBeEmpty();
    }

    private static bool IsFormType(TypeReference type) => type.FullName is
        "Microsoft.AspNetCore.Http.IFormFile" or "Microsoft.AspNetCore.Http.IFormFileCollection"
        or "Microsoft.AspNetCore.Http.IFormCollection";

    // The constant the method gives this property, or null when it gives none.
    private static long? Value(MethodDefinition method, string setter)
    {
        var call = method.Body.Instructions.SingleOrDefault(i =>
            i.Operand is MethodReference called && called.Name == setter && called.DeclaringType.FullName == FormOptions);
        var value = call?.Previous;
        if (value?.OpCode.Code == Code.Conv_I8)
            value = value.Previous;

        return value?.Operand is int or long ? Convert.ToInt64(value.Operand, null) : null;
    }

    private static IEnumerable<MethodReference> Calls(MethodDefinition method) =>
        method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>();

    private IEnumerable<MethodDefinition> Methods() =>
        _api.MainModule.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody);
}
