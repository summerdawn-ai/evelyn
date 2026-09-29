using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn;

/// <summary>
/// Represents the parsed predicates for one LinkedIn import filter.
/// </summary>
internal sealed record LinkedInImportFilter(LinkedInImportResource Resource, LinkedInImportFilter.Predicate[] Predicates)
{
    internal enum ComparisonOperator
    {
        GreaterThan,
        LessThan,
        GreaterThanOrEqual,
        LessThanOrEqual,
        Equal,
    }

    internal readonly record struct Predicate(ComparisonOperator Operator, DateOnly? DateOnlyValue, DateTime? TimestampValue);
}
