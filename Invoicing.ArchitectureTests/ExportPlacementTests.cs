using System.Reflection;
using NetArchTest.Rules;

namespace Invoicing.ArchitectureTests;

/// <summary>SPEC-002 criterion 23 and ADR-004 decision 2: export code stays in its layers.</summary>
public class ExportPlacementTests
{
    private static readonly Assembly ApplicationAssembly = typeof(Application.DependencyInjection).Assembly;
    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;
    private static readonly Assembly DomainAssembly = typeof(Domain.Abstractions.BaseEntity).Assembly;

    [Fact]
    public void Use_case_handlers_are_internal()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .That().HaveNameEndingWith("Handler")
            .Should().NotBePublic()
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"Handlers must be internal (APP rules). Violating types: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    // Formatting and streaming belong to Infrastructure adapters, never to the Domain.
    [Theory]
    [InlineData("System.IO.StreamWriter")]
    [InlineData("System.IO.Stream")]
    public void Domain_has_no_file_writing(string forbidden)
    {
        var result = Types.InAssembly(DomainAssembly).ShouldNot().HaveDependencyOn(forbidden).GetResult();

        Assert.True(result.IsSuccessful,
            $"Invoicing.Domain must not depend on {forbidden}. Violating types: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    // Application defines the formatter port but never writes text itself. TextWriter covers StreamWriter's
    // base type too, so moving formatting to another writer cannot pass the rule vacuously.
    [Theory]
    [InlineData("System.IO.StreamWriter")]
    [InlineData("System.IO.TextWriter")]
    public void Application_does_not_write_files(string forbidden)
    {
        var result = Types.InAssembly(ApplicationAssembly).ShouldNot().HaveDependencyOn(forbidden).GetResult();

        Assert.True(result.IsSuccessful,
            $"Invoicing.Application must not depend on {forbidden}. Violating types: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    // Api streams the bytes the formatter produces; it never formats them (SPEC-002 criterion 23, API-1).
    [Theory]
    [InlineData("System.IO.StreamWriter")]
    [InlineData("System.IO.TextWriter")]
    public void Api_does_not_write_files(string forbidden)
    {
        var result = Types.InAssembly(ApiAssembly).That().ResideInNamespaceStartingWith("Invoicing.Api")
            .ShouldNot().HaveDependencyOn(forbidden).GetResult();

        Assert.True(result.IsSuccessful,
            $"Invoicing.Api must not depend on {forbidden}. Violating types: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    // IQueryable stays inside Infrastructure (PER-4, SPEC-002 criterion 23); ports return materialised or
    // async-enumerable results.
    [Fact]
    public void Application_public_types_do_not_expose_IQueryable()
    {
        var result = Types.InAssembly(ApplicationAssembly).That().ArePublic()
            .ShouldNot().HaveDependencyOn("System.Linq.IQueryable").GetResult();

        Assert.True(result.IsSuccessful,
            $"Public Application types must not expose IQueryable. Violating types: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }
}
