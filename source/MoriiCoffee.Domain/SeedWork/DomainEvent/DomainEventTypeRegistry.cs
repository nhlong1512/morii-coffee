namespace MoriiCoffee.Domain.SeedWork.DomainEvent;

/// <summary>
/// Registry for mapping domain event type names to their concrete CLR types.
/// Used during outbox message deserialization to resolve short type names (e.g. "OrderPlacedDomainEvent")
/// back to the concrete event class for MediatR publishing.
/// </summary>
public static class DomainEventTypeRegistry
{
    private static readonly Lazy<IReadOnlyDictionary<string, Type>> _typesByName = new(() =>
        typeof(IDomainEvent).Assembly
            .GetTypes()
            .Where(t => !t.IsAbstract && typeof(IDomainEvent).IsAssignableFrom(t))
            .ToDictionary(t => t.Name, t => t, StringComparer.Ordinal));

    /// <summary>
    /// Resolves a short type name (e.g. "OrderPlacedDomainEvent") to its concrete CLR type.
    /// Returns null if the type is not registered.
    /// </summary>
    public static Type? Resolve(string typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
            return null;

        _typesByName.Value.TryGetValue(typeName, out var type);
        return type;
    }
}
