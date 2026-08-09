using System.Net;

namespace Summerdawn.Evelyn.App.Models;

/// <summary>
/// Represents the outcome of probing the configured API endpoint.
/// </summary>
/// <param name="IsReachable">Indicates whether the endpoint responded in a way that proves it exists.</param>
/// <param name="StatusCode">The HTTP status code returned by the endpoint, when available.</param>
/// <param name="Message">The human-readable status message for the probe result.</param>
public sealed record ConnectionProbeResult(bool IsReachable, HttpStatusCode? StatusCode, string Message);
