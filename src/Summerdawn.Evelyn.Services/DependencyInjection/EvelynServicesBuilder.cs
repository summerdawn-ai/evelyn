using Microsoft.Extensions.DependencyInjection;

namespace Summerdawn.Evelyn.Services.DependencyInjection;

/// <summary>
/// Service builder for Evelyn services.
/// </summary>
/// <remarks>
/// Provides a surface for extension methods to further configure Evelyn services.
/// </remarks>
public class EvelynServicesBuilder(IServiceCollection services)
{
    /// <summary>
    /// Gets the service collection being configured.
    /// </summary>
    public IServiceCollection Services { get; } = services;
}
