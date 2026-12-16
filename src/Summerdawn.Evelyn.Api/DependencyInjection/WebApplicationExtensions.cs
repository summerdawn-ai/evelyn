using A2A;
using A2A.AspNetCore;

using Microsoft.Agents.AI.Hosting.AGUI.AspNetCore;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Api.Configuration;
using Summerdawn.Evelyn.Api.Middleware;
using Summerdawn.Evelyn.Api.Protocols;
using Summerdawn.Evelyn.Api.Security;
using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Api.DependencyInjection;

/// <summary>
/// Configures the middleware and endpoints for Evelyn's web API surfaces.
/// </summary>
public static class WebApplicationExtensions
{
    /// <summary>
    /// Gets the protocol endpoint paths exposed by Evelyn.
    /// </summary>
    /// <param name="app">The Evelyn web application.</param>
    /// <returns>The endpoint names and relative paths.</returns>
    public static IReadOnlyDictionary<string, string> GetEvelynApiMappings(this WebApplication app) => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["REST"] = "/api",
        ["AG-UI"] = "/api/agent",
        ["A2A"] = "/api/a2a",
        ["MCP"] = "/api/mcp",
    };

    /// <summary>
    /// Maps REST, AG-UI, A2A, MCP, and federation endpoints on an Evelyn host.
    /// </summary>
    /// <param name="app">The application to configure.</param>
    /// <returns>The same application so additional endpoints can be chained.</returns>
    public static WebApplication MapEvelynApi(this WebApplication app)
    {
        bool userAuthenticationEnabled = app.Configuration.GetSection("Authentication").Get<AuthenticationSection>()?.Mode == AuthenticationMode.ApiKey;

        // Enable authentication, authorization, and rate limiting.
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        // Enable basic request logging without enabling verbose logs.
        app.UseMiddleware<RequestLoggingMiddleware>();

        // Add REST endpoints.
        var controllerEndpoints = app.MapControllers();

        // Add authenticated check endpoint so the dashboard can verify connectivity.
        var checkEndpoint = app.MapGet("/check", () => Results.Ok());

        // Add AG-UI endpoint.
        // The AG-UI stream currently includes rawEvent payloads; we are waiting for https://github.com/ag-ui-protocol/ag-ui/issues/2297 before disabling them here.
        var aguiEndpoints = app.MapGroup("");
        aguiEndpoints.AddEndpointFilter<FoundryConversationThreadIdEndpointFilter>();
        aguiEndpoints.AddEndpointFilter<FoundryConversationErrorEndpointFilter>();
        aguiEndpoints.MapAGUIServer(AgentKeys.Assistant, "/api/agent");

        // Add A2A endpoints. The decorator injects the provider-owned conversation ID before the native server resolves a session.
        // A2A currently reports an unknown conversation as a generic agent error; we are waiting for the release containing https://github.com/a2aproject/a2a-dotnet/pull/365 before mapping it to a proper A2A error here.
        var a2aRequestHandler = new FoundryConversationA2ARequestHandler(
            app.Services.GetRequiredKeyedService<A2AServer>(AgentKeys.Assistant),
            app.Services.GetRequiredService<ChatClientFactory>());
        var a2aAgentCard = A2AAgentCardFactory.Create(
            "Evelyn",
            "Evelyn's general-purpose assistant for questions over configured data and tools.",
            "/api/a2a",
            "/api/a2a/rpc",
            EvelynAuthenticationSchemes.ApiKey,
            userAuthenticationEnabled);
        var a2aHttpEndpoint = app.MapHttpA2A(a2aRequestHandler, "/api/a2a");
        var a2aCardEndpoint = app.MapGet("/api/a2a/card", () => Results.Json(a2aAgentCard, A2AJsonUtilities.DefaultOptions));
        var a2aRpcEndpoint = app.MapA2A(a2aRequestHandler, "/api/a2a/rpc");

        // Add the stateless MCP endpoint for consumer agent clients.
        var mcpEndpoint = app.MapMcp("/api/mcp");

        // Keep the default API auth-less when normal API authentication is disabled.
        if (userAuthenticationEnabled)
        {
            controllerEndpoints.RequireAuthorization(EvelynAuthorizationPolicies.Default);
            checkEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
            aguiEndpoints.RequireAuthorization(EvelynAuthorizationPolicies.Default);
            a2aCardEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
            a2aHttpEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
            a2aRpcEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
            mcpEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
        }

        // Add the separate external federation A2A endpoints, backed by the restricted federation agent.
        MapFederationApi(app);
        return app;
    }

    private static void MapFederationApi(WebApplication app)
    {
        const string federationA2APath = "/api/a2a/federation";
        var federationRequestHandler = new FoundryConversationA2ARequestHandler(
            app.Services.GetRequiredKeyedService<A2AServer>(AgentKeys.Federation),
            app.Services.GetRequiredService<ChatClientFactory>());
        var federationAgentCard = A2AAgentCardFactory.Create(
            "Evelyn Federation",
            "Evelyn's restricted federation assistant for approved external callers.",
            federationA2APath,
            $"{federationA2APath}/rpc",
            EvelynAuthenticationSchemes.FederationApiKey,
            requiresAuthentication: true);
        app.MapGet($"{federationA2APath}/card", () => Results.Json(federationAgentCard, A2AJsonUtilities.DefaultOptions))
            .RequireAuthorization(EvelynAuthorizationPolicies.Federation)
            .RequireRateLimiting(ServiceCollectionExtensions.FederationRateLimitPolicy);
        app.MapHttpA2A(federationRequestHandler, federationA2APath)
            .RequireAuthorization(EvelynAuthorizationPolicies.Federation)
            .RequireRateLimiting(ServiceCollectionExtensions.FederationRateLimitPolicy);
        app.MapA2A(federationRequestHandler, $"{federationA2APath}/rpc")
            .RequireAuthorization(EvelynAuthorizationPolicies.Federation)
            .RequireRateLimiting(ServiceCollectionExtensions.FederationRateLimitPolicy);

        app.MapGet($"{federationA2APath}/policy", async (IFederationGrantProvider federationGrantProvider, CancellationToken cancellationToken) =>
        {
            var grant = await federationGrantProvider.GetCurrentGrantAsync(cancellationToken);
            return grant is null ? Results.Unauthorized() : Results.Ok(new FederationPolicyResponse(grant.Name, grant.PolicyText));
        }).RequireAuthorization(EvelynAuthorizationPolicies.Federation);
    }
}
