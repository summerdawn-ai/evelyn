using Riok.Mapperly.Abstractions;

using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Api.Models;

/// <summary>
/// Maps API models to and from core service contracts.
/// </summary>
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.None)]
internal static partial class ModelMapper
{
    public static partial CreateFederationGrantRequest Map(FederationGrantDtoForCreate request);

    public static partial UpdateFederationGrantRequest Map(FederationGrantDtoForUpdate request);

    public static partial FederationGrantDto Map(FederationGrantResponse grant);

    public static partial FederationGrantDtoForList MapForList(FederationGrantResponse grant);

    public static partial CreateFederationPeerRequest Map(FederationPeerDtoForCreate request);

    public static partial UpdateFederationPeerRequest Map(FederationPeerDtoForUpdate request);

    public static partial FederationPeerDto Map(FederationPeerResponse peer);

    public static partial FederationPeerDtoForList MapForList(FederationPeerResponse peer);
}
