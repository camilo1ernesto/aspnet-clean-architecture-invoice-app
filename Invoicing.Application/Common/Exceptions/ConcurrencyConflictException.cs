namespace Invoicing.Application.Common.Exceptions;

/// <summary>
/// Raised by the unit of work when a save loses an optimistic-concurrency check (ADR-005 decision 5,
/// amendment C1). Infrastructure translates its provider exception into this type so Application never
/// sees ORM types (PER-4). Unhandled, it becomes a 409 like any <see cref="ConflictException"/>.
/// </summary>
public class ConcurrencyConflictException(Exception? innerException = null)
    : ConflictException(DefaultCode, "The resource was changed by another request. Retry the operation.", innerException)
{
    public const string DefaultCode = "concurrency_conflict";
}
