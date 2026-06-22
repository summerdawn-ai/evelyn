using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Loads raw Outlook contacts, converts them into derived contacts, and persists the converted batch.
/// </summary>
public sealed class ContactConversionWorker(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext, ContactConversionProcessor contactConversionProcessor,
    ILogger<ContactConversionWorker> logger)
{
    public async Task<(int SourceContactCount, int ConvertedContactCount, int SourceNoteCount)> RunAsync(CancellationToken cancellationToken = default)
    {
        var contacts = await rawRepository.LoadContactsAsync(cancellationToken);
        logger.LogInformation("Starting Outlook contact conversion for {ContactCount} raw contacts.", contacts.Count);

        var convertedContacts = contactConversionProcessor.ConvertContacts(contacts);
        await dbContext.Contacts.AddRangeAsync(convertedContacts, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        int sourceNoteCount = convertedContacts.Sum(contact => contact.Notes.Count);
        logger.LogInformation(
            "Finished Outlook contact conversion with {ContactCount} contacts and {SourceNoteCount} source notes.",
            convertedContacts.Count,
            sourceNoteCount);

        return (contacts.Count, convertedContacts.Count, sourceNoteCount);
    }
}
