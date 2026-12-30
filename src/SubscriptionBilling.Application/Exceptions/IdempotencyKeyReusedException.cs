namespace SubscriptionBilling.Application.Exceptions;

/// <summary>
/// The idempotency key was already used for a different command or a different payload.
/// </summary>
public sealed class IdempotencyKeyReusedException(string key)
    : Exception($"Idempotency key '{key}' was already used for a different request.");
