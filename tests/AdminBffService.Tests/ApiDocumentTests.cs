using Platform.Shared.Testing;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The BFF's API document names every answer of its own routes — each success a named type, each error the platform's
/// problem — so the admin app's types come from it as they are. The proxied routes are the services', in their own
/// documents.
/// </summary>
[TestFixture]
public sealed class ApiDocumentTests
{
    [Test]
    public async Task TheApiDocument_ShouldNameEveryAnswer()
    {
        using var client = AdminBff.Client(TestEnvironment.Bff);

        var document = await ApiDocumentChecks.ReadAsync(client);

        ApiDocumentChecks.ProblemsOf(document).ShouldBeNone();
    }
}
