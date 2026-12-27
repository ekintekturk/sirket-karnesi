using System.Reflection;
using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using Shouldly;
using SirketKarnesi.Api;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Cli;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Infrastructure.Persistence;
using SirketKarnesi.PublicApi;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;
using Type = System.Type;

namespace SirketKarnesi.Architecture.Tests;

/// <summary>docs/architecture.md, "Forbidden dependencies". The compiler cannot see a new reference as wrong.</summary>
public sealed class DependencyRuleTests
{
    private static readonly Dictionary<string, Assembly> Projects = new()
    {
        ["Domain"] = typeof(Error).Assembly,
        ["Application"] = typeof(IDispatcher).Assembly,
        ["Infrastructure"] = typeof(Migrator).Assembly,
        ["Api"] = typeof(ApiHost).Assembly,
        ["PublicApi"] = typeof(PublicApiHost).Assembly,
        ["Cli"] = typeof(CliApp).Assembly,
    };

    private static readonly ArchUnitNET.Domain.Architecture Loaded =
        new ArchLoader().LoadAssemblies([.. Projects.Values]).Build();

    private static readonly HashSet<string> PublicContract = FindPublicContract();

    public static TheoryData<string, string> Forbidden => new()
    {
        { "Domain", "Application" },
        { "Domain", "Infrastructure" },
        { "Domain", "Api" },
        { "Domain", "PublicApi" },
        { "Domain", "Cli" },
        { "Application", "Infrastructure" },
        { "Application", "Api" },
        { "Application", "PublicApi" },
        { "Application", "Cli" },
        { "Infrastructure", "Api" },
        { "Infrastructure", "PublicApi" },
        { "Infrastructure", "Cli" },
        { "Api", "PublicApi" },
        { "PublicApi", "Api" },
        { "Cli", "Api" },
        { "Cli", "PublicApi" },
    };

    [Theory]
    [MemberData(nameof(Forbidden))]
    public void A_project_does_not_use_a_forbidden_project(string from, string to)
    {
        var targets = Types().That().ResideInAssembly(Projects[to]);
        var rule = Types().That().ResideInAssembly(Projects[from]).Should().NotDependOnAny(targets);
        rule.Evaluate(Loaded).Where(r => !r.Passed).Select(r => r.Description).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Forbidden))]
    public void A_project_does_not_reference_a_forbidden_project(string from, string to) =>
        Repository.Read($"src/backend/{from}/{from}.csproj").Replace('\\', '/').ShouldNotContain($"/{to}.csproj");

    [Fact]
    public void Domain_uses_no_framework_package()
    {
        Projects["Domain"].GetReferencedAssemblies().Select(a => a.Name!)
            .Where(name => !name.StartsWith("System.", StringComparison.Ordinal))
            .ShouldBeEmpty();
        Repository.Read("src/backend/Domain/Domain.csproj").ShouldNotContain("PackageReference");
    }

    [Fact]
    public void A_feature_uses_another_feature_only_through_its_public_contract()
    {
        const string root = "SirketKarnesi.Application.";
        string[] shared = ["Abstractions", "Pipeline"];
        string? Feature(IType type) =>
            type.Namespace.FullName.StartsWith(root, StringComparison.Ordinal)
            && type.Namespace.FullName[root.Length..].Split('.')[0] is var name
            && !shared.Contains(name)
                ? name
                : null;

        Loaded.Types
            .Where(type => Feature(type) is not null)
            .SelectMany(type => type.Dependencies)
            .Where(d => Feature(d.Target) is { } target && target != Feature(d.Origin))
            .Where(d => !PublicContract.Contains(d.Target.FullName))
            .Select(d => $"{d.Origin.FullName} -> {d.Target.FullName}")
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_public_contract_is_the_requests_and_what_they_carry_not_every_public_type()
    {
        PublicContract.ShouldContain("SirketKarnesi.Application.Tenancy.CreateOrganizationCommand");
        PublicContract.ShouldContain("SirketKarnesi.Application.Tenancy.NewUser");
        PublicContract.ShouldContain("SirketKarnesi.Application.Tenancy.CreateOrganizationResult");
        PublicContract.ShouldNotContain("SirketKarnesi.Application.Tenancy.IOrganizationStore");
        PublicContract.ShouldNotContain("SirketKarnesi.Application.Tenancy.AddOutcome");
        PublicContract.ShouldNotContain("SirketKarnesi.Application.SystemStatus.IDatabaseProbe");
    }

    /// <summary>Public commands and queries, their results, and the types of the properties of both.</summary>
    private static HashSet<string> FindPublicContract()
    {
        var application = Projects["Application"];
        var found = new HashSet<string>();
        var open = new Stack<Type>();
        foreach (var type in application.GetTypes().Where(t => t.IsPublic))
        {
            foreach (var request in type.GetInterfaces().Where(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)))
            {
                open.Push(type);
                open.Push(request.GetGenericArguments()[0]);
            }
        }

        while (open.TryPop(out var type))
        {
            foreach (var argument in type.GetGenericArguments())
            {
                open.Push(argument);
            }

            if (type.GetElementType() is { } element)
            {
                open.Push(element);
            }

            if (type.Assembly == application && found.Add(type.FullName!))
            {
                foreach (var property in type.GetProperties())
                {
                    open.Push(property.PropertyType);
                }
            }
        }

        return found;
    }

    /// <summary>Default deny (docs/security.md): a tenant request names its roles, or nobody may run it.</summary>
    [Fact]
    public void Every_tenant_request_names_the_roles_that_may_run_it() =>
        Projects["Application"].GetTypes()
            .Where(type => !type.IsAbstract && type.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)))
            .Where(type => !typeof(ITenantlessRequest).IsAssignableFrom(type)
                && !typeof(IOperatorRequest).IsAssignableFrom(type)
                && type.GetCustomAttributes(typeof(AllowedRolesAttribute), false).Length == 0)
            .Select(type => type.FullName)
            .ShouldBeEmpty();

    [Fact]
    public void Tenant_filters_are_never_switched_off_in_production_code() =>
        Directory.EnumerateFiles(Repository.Path("src/backend"), "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains("IgnoreQueryFilters", StringComparison.Ordinal))
            .ShouldBeEmpty();

    /// <summary>The tenant guard sees EF Core commands only, so direct database access stays in named files.</summary>
    [Fact]
    public void The_database_is_reached_directly_in_named_files_only() =>
        Directory.EnumerateFiles(Repository.Path("src/backend"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(file => File.ReadAllText(file) is var code
                && (code.Contains("Npgsql.", StringComparison.Ordinal)
                    || code.Contains("using Npgsql;", StringComparison.Ordinal)
                    || code.Contains("GetDbConnection", StringComparison.Ordinal)
                    || code.Contains("GetDbTransaction", StringComparison.Ordinal)))
            .Select(file => Path.GetFileName(file)!)
            .Where(name => !name.EndsWith(".Designer.cs", StringComparison.Ordinal)
                && name != "AppDbContextModelSnapshot.cs")
            .Order(StringComparer.Ordinal)
            .ShouldBe([
                "CliApp.cs", // names database errors
                "DatabaseProbe.cs", // SELECT 1, no tenant data
                "DependencyInjection.cs", // builds the data source for EF Core
                "JobStore.cs", // recognizes unique and foreign-key violations (spec 0007)
                "OrganizationStore.cs", // recognizes unique violations
                "PipelineStore.cs", // recognizes unique and foreign-key violations (spec 0005)
                "SignInLookup.cs", // the sign-in exception: a database function, no tenant (ADR 0002)
                "Telemetry.cs", // spans
            ]);

    /// <summary>Spec 0002, R7 and AC-13: the exception to isolation is used by sign-in and nothing else.</summary>
    [Fact]
    public void Only_sign_in_uses_the_lookup_before_the_tenant_is_known()
    {
        Loaded.Types
            .Where(type => type.Dependencies.Any(d => d.Target.FullName == "SirketKarnesi.Application.Identity.ISignInLookup"))
            .Select(type => type.FullName)
            .Where(name => !name.StartsWith("SirketKarnesi.Infrastructure.DependencyInjection", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ShouldBeSubsetOf([
                "SirketKarnesi.Application.Identity.SignInHandler",
                "SirketKarnesi.Infrastructure.Identity.SignInLookup",
            ]);

        Directory.EnumerateFiles(Repository.Path("src/backend"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(file => File.ReadAllText(file).Contains("find_sign_in_identity", StringComparison.Ordinal))
            .Select(file => Path.GetFileName(file)!)
            .Where(name => !name.EndsWith(".Designer.cs", StringComparison.Ordinal))
            .Select(name => name.EndsWith("_SignIn.cs", StringComparison.Ordinal) ? "<migration SignIn>" : name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["<migration SignIn>", "SignInLookup.cs"]);
    }

    /// <summary>
    /// Only the tenant behavior opens a tenant scope, plus the Identity handlers that learn their tenant
    /// from a verified credential (ADR 0002) and the Cli's operator commands.
    /// </summary>
    [Fact]
    public void A_tenant_scope_is_opened_only_where_the_tenant_is_verified()
    {
        Loaded.Types
            .Where(type => type.Namespace.FullName.StartsWith("SirketKarnesi.Application", StringComparison.Ordinal))
            .Where(type => type.Dependencies.Any(d => d.Target.FullName == "SirketKarnesi.Application.Abstractions.ITenantScope"))
            .Select(type => type.FullName.Split('`')[0])
            .Distinct()
            .ShouldBeSubsetOf([
                "SirketKarnesi.Application.Pipeline.TenantBehavior",
                "SirketKarnesi.Application.DependencyInjection",
                "SirketKarnesi.Application.Identity.SignInHandler",
                "SirketKarnesi.Application.Identity.RenewSessionHandler",
                "SirketKarnesi.Application.Identity.SignOutHandler",
            ]);
    }

    [Fact]
    public void Operator_commands_are_registered_by_the_cli_only() =>
        Directory.EnumerateFiles(Repository.Path("src/backend"), "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains(".AddOperatorCommands(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ShouldBe(["CliApp.cs"]);
}
