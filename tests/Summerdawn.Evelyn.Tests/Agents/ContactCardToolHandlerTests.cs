using System.Text.Json;

using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class ContactCardToolHandlerTests
{
    [Fact]
    public async Task GetContactCard_ResolvedId_ReturnsOnlySelectedDisplayFields()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            new ContactEntity
            {
                Id = "contact-a",
                DisplayName = "Nathan Example",
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
            },
            new ContactEntity
            {
                Id = "contact-b",
                DisplayName = "Nathan Example",
                PrimaryCompany = "Example Studio",
                PrimaryTitle = "Designer",
                Relationship = ContactRelationship.Professional,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceEvidence = "private evidence",
                History = "private history",
            });
        await using var dbContext = fixture.CreateDbContext();
        string connectionString = dbContext.Database.GetDbConnection().ConnectionString;
        await using var services = new ServiceCollection()
            .AddDbContextFactory<EvelynDerivedDbContext>(options => options.UseSqlite(connectionString))
            .BuildServiceProvider();
        var tool = AIAgentFactory.Tools["get_contact_card"](services);

        var result = Assert.IsType<JsonElement>(await tool.InvokeAsync(new AIFunctionArguments { ["contactId"] = "contact-b" }));

        Assert.Equal(new ContactCardResult("contact-b", "Nathan Example", "Example Studio", "Designer", "Professional"),
            result.Deserialize<ContactCardResult>(JsonSerializerOptions.Web));
        Assert.Equal(5, result.EnumerateObject().Count());
        Assert.DoesNotContain("private", result.GetRawText());
        var missing = Assert.IsType<JsonElement>(await tool.InvokeAsync(new AIFunctionArguments { ["contactId"] = "Nathan Example" }));
        Assert.Equal(JsonValueKind.Null, missing.ValueKind);
    }
}
