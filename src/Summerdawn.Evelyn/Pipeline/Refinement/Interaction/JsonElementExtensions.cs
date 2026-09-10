using System.Text.Json;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

internal static class JsonElementExtensions
{
    internal static string? Str(this JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) ? v.GetString() : null;
}
