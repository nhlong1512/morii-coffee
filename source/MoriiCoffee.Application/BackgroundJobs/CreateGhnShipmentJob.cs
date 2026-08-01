using Hangfire;
using Microsoft.Extensions.Logging;
using MoriiCoffee.Application.Services.Shipping;
using MoriiCoffee.Domain.SeedWork.Persistence;
using MoriiCoffee.Domain.Shared.Enums.Shipping;

namespace MoriiCoffee.Application.BackgroundJobs;

/// <summary>
/// Hangfire background job that creates a shipment via GHN after payment succeeds.
/// Decouples GHN shipment creation from the checkout payment flow, providing durable
/// retry logic and visibility (Hangfire UI) into transient GHN outages.
/// </summary>
public class CreateGhnShipmentJob
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ShipmentLifecycleService _shipmentLifecycleService;
    private readonly ILogger<CreateGhnShipmentJob> _logger;

    public CreateGhnShipmentJob(
        IUnitOfWork unitOfWork,
        ShipmentLifecycleService shipmentLifecycleService,
        ILogger<CreateGhnShipmentJob> logger)
    {
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _shipmentLifecycleService = shipmentLifecycleService ?? throw new ArgumentNullException(nameof(shipmentLifecycleService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Creates a shipment for a GHN_DELIVERY order after payment succeeds.
    /// Re-fetches the order to ensure fresh state, calls TryCreateForOrderAsync,
    /// then checks if the shipment creation actually succeeded (not just silently failed).
    /// Throws on failure to trigger Hangfire's automatic retry.
    /// Retries 5 times with exponential backoff: 60s, 300s, 900s, 3600s, 7200s.
    /// </summary>
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = new[] { 60, 300, 900, 3600, 7200 })]
    public async Task ExecuteAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await _unitOfWork.Orders.GetByIdWithItemsAsync(orderId)
            ?? throw new InvalidOperationException($"Order {orderId} not found for GHN shipment creation job.");

        _logger.LogInformation("GHN shipment creation job started for order {OrderId}", orderId);

        var shipment = await _shipmentLifecycleService.TryCreateForOrderAsync(order, cancellationToken);

        if (shipment?.Status == EShipmentStatus.FAILED_TO_CREATE)
        {
            var reason = shipment.FailureReason ?? "unknown error";
            _logger.LogWarning("GHN shipment creation failed for order {OrderId}: {Reason}", orderId, reason);
            throw new InvalidOperationException($"GHN shipment creation failed for order {orderId}: {reason}");
        }

        _logger.LogInformation("GHN shipment created successfully for order {OrderId}, shipmentId: {ShipmentId}", orderId, shipment?.Id);
    }
}
