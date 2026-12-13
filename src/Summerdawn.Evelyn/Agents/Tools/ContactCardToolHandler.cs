using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Reads one resolved contact for display in an assistant conversation.
/// </summary>
internal static class ContactCardToolHandler
{
    internal static AIFunction Create(IServiceProvider services)
    {
        var dbContextFactory = services.GetRequiredService<IDbContextFactory<EvelynDerivedDbContext>>();

        async Task<ContactCardResult?> GetContactCard(string contactId, CancellationToken cancellationToken)
        {
            await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

            // This result reaches the client directly. Keep the projection limited to display fields.
            return await dbContext.Contacts.AsNoTracking()
                .Where(contact => contact.Id == contactId)
                .Select(contact => new ContactCardResult(contact.Id,
                    string.IsNullOrWhiteSpace(contact.DisplayName) ? (contact.GivenName + " " + contact.FamilyName).Trim() : contact.DisplayName,
                    contact.PrimaryCompany, contact.PrimaryTitle,
                    contact.Relationship == null || contact.Relationship == ContactRelationship.Unknown ? null : contact.Relationship.Value.ToString()))
                .SingleOrDefaultAsync(cancellationToken);
        }

        string description = AgentResourceLoader.Load("Tools/Descriptions/get-contact-card-description.md");
        return AIFunctionFactory.Create(GetContactCard, name: "get_contact_card", description: description);
    }
}
