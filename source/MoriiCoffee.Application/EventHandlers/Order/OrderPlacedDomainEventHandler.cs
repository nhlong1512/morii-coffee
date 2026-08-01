using MediatR;
using MoriiCoffee.Application.SeedWork.Abstractions;
using MoriiCoffee.Domain.Aggregates.OrderAggregate.Events;

namespace MoriiCoffee.Application.EventHandlers.Order;

/// <summary>
/// Domain event handler that processes order-placed side effects: clearing the customer's cart.
/// This is a placeholder for future expansion to handle shipment creation and other post-order processing.
/// </summary>
public class OrderPlacedDomainEventHandler : INotificationHandler<OrderPlacedDomainEvent>
{
    private readonly ICartService _cartService;

    public OrderPlacedDomainEventHandler(ICartService cartService)
    {
        _cartService = cartService ?? throw new ArgumentNullException(nameof(cartService));
    }

    public async Task Handle(OrderPlacedDomainEvent notification, CancellationToken cancellationToken)
    {
        // Clear the customer's cart now that the order has been persisted
        await _cartService.ClearCartAsync(notification.UserId);
    }
}
