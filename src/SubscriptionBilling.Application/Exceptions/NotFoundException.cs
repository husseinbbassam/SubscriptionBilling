namespace SubscriptionBilling.Application.Exceptions;

/// <summary>
/// A command referred to a resource that does not exist.
/// </summary>
public sealed class NotFoundException(string resource, Guid id)
    : Exception($"{resource} {id} not found.");
