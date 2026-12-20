using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// The frontend client is generated from the committed document, so the document must match the
/// service. After a deliberate change: run this test once with UPDATE_OPENAPI=1.
/// </summary>
public sealed class OpenApiDocumentTests
{
    [Fact]
    public async Task The_committed_document_matches_the_service()
    {
        await using var host = new WebApplicationFactory<ApiHost>();
        using var client = host.CreateClient();
        var actual = (await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken))
            .ReplaceLineEndings("\n") + "\n";
        var path = DatabaseFixture.RepositoryFile("src/frontend/openapi.json");
        if (Environment.GetEnvironmentVariable("UPDATE_OPENAPI") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, actual, TestContext.Current.CancellationToken);
        }

        actual.ShouldBe((await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))
            .ReplaceLineEndings("\n"));
    }
}
