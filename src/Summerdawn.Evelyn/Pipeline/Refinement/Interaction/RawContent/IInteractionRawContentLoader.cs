namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Loads the raw source material needed to enrich one interaction.
/// </summary>
public interface IInteractionRawContentLoader
{
    /// <summary>
    /// Loads the raw source material for the interaction described by the parsed source reference.
    /// </summary>
    /// <param name="sourceReference">The parsed source reference for the interaction.</param>
    /// <param name="cancellationToken">Cancels raw-content loading.</param>
    /// <returns>The raw source material for the interaction.</returns>
    public Task<InteractionRawContent> LoadAsync(ParsedSourceReference sourceReference, CancellationToken cancellationToken = default);
}
