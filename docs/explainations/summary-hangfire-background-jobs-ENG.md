# Summary: Hangfire Background Jobs for Fire-and-Forget Third-Party Calls

## Problem

The codebase currently contains **three** call sites that invoke third-party services (Brevo email, GHN shipping) in an unsafe, fire-and-forget manner:

1. **UserRegisteredDomainEventHandler** (`source/MoriiCoffee.Application/EventHandlers/User/UserRegisteredDomainEventHandler.cs`):
   - Calls `IEmailService.SendWelcomeEmailAsync()` synchronously within the MediatR event handler
   - If Polly retries are exhausted, the exception is only logged and swallowed (inside `BrevoEmailService.SendAsync()` catch block)
   - No durable retry queue, no visibility in Hangfire UI
   - Welcome email can be lost if Brevo is temporarily unavailable

2. **ForgotPasswordCommandHandler** (`source/MoriiCoffee.Application/Commands/Auth/ForgotPassword/ForgotPasswordCommandHandler.cs`):
   - `_ = _emailService.SendPasswordResetEmailAsync(...)` — task discarded, not awaited
   - **Worst pattern**: zero logging, zero retry, zero visibility
   - If Brevo fails, password reset email is completely lost

3. **StripeCheckoutDraftService** (`source/MoriiCoffee.Application/Services/StripeCheckoutDraftService.cs`, lines 178–183):
   - Calls `ShipmentLifecycleService.TryCreateForOrderAsync()` in the finalization step after payment succeeds
   - **Result is discarded** — no HTTP caller (webhook ack, reconcile response) depends on it
   - `TryCreateForOrderAsync` swallows GHN failures into `Shipment.MarkCreateFailed(...)` without rethrowing
   - No retry mechanism beyond the first attempt; if GHN fails, shipment creation fails permanently

## Solution

Create **3 Hangfire background job classes** with `[AutomaticRetry]` attributes:

### 1. SendWelcomeEmailJob
- Wraps `IEmailService.SendWelcomeEmailAsync(email, userName)`
- Retry schedule: 5 attempts, delays `30s, 60s, 300s, 900s, 3600s`
- Enqueued by `UserRegisteredDomainEventHandler` (instead of direct call)

### 2. SendPasswordResetEmailJob
- Wraps `IEmailService.SendPasswordResetEmailAsync(email, resetUrl)`
- Retry schedule: 5 attempts, delays `30s, 60s, 300s, 900s, 3600s`
- Enqueued by `ForgotPasswordCommandHandler` (instead of fire-and-forget)

### 3. CreateGhnShipmentJob
- Calls `ShipmentLifecycleService.TryCreateForOrderAsync(order, cancellationToken)`
- **Critical**: job re-checks if `shipment.Status == EShipmentStatus.FAILED_TO_CREATE` then throws
  - This triggers Hangfire's automatic retry (since `TryCreateForOrderAsync` does not rethrow GHN failures)
- Retry schedule: 5 attempts, delays `60s, 300s, 900s, 3600s, 7200s` (slightly longer than email, as GHN outages can be prolonged)
- Enqueued by `StripeCheckoutDraftService` after order/payment is created

## Files Changed

### Created
- `source/MoriiCoffee.Application/BackgroundJobs/SendWelcomeEmailJob.cs`
- `source/MoriiCoffee.Application/BackgroundJobs/SendPasswordResetEmailJob.cs`
- `source/MoriiCoffee.Application/BackgroundJobs/CreateGhnShipmentJob.cs`

### Modified
- `source/MoriiCoffee.Application/MoriiCoffee.Application.csproj`: Added `Hangfire.Core 1.8.23`
- `source/MoriiCoffee.Application/EventHandlers/User/UserRegisteredDomainEventHandler.cs`:
  - Inject `IBackgroundJobClient` instead of `IEmailService`
  - Enqueue job instead of calling service synchronously
- `source/MoriiCoffee.Application/Commands/Auth/ForgotPassword/ForgotPasswordCommandHandler.cs`:
  - Inject `IBackgroundJobClient` instead of `IEmailService`
  - Enqueue job instead of fire-and-forget pattern
- `source/MoriiCoffee.Application/Services/StripeCheckoutDraftService.cs`:
  - Inject `IBackgroundJobClient` (required)
  - Enqueue job instead of calling `TryCreateForOrderAsync` directly
  - Removed optional `ShipmentLifecycleService?` dependency (no longer used)

## Why Job Classes Are in the Application Layer

Hangfire job classes **must** reside in `MoriiCoffee.Application` (not `Infrastructure`):
- Jobs only depend on Application abstractions (`IEmailService`, `ShipmentLifecycleService`, `IUnitOfWork`)
- Infrastructure cannot reference Application (would create a circular dependency)
- Job classes are lightweight POCOs with only the `[AutomaticRetry]` attribute, no ASP.NET Core dependency
- Hangfire.Core is a lightweight package (interfaces only, no storage/ASP.NET baggage)

## Verification

1. **Build**: `dotnet build source/MoriiCoffee.Presentation/MoriiCoffee.Presentation.csproj --no-incremental` ✅
   - 0 errors, 0 warnings

2. **User registration** → Hangfire dashboard shows `SendWelcomeEmailJob` entry (Succeeded)

3. **Forgot password** → Hangfire dashboard shows `SendPasswordResetEmailJob` entry (previously: nothing visible)

4. **Stripe/VNPAY checkout with GHN_DELIVERY** → Hangfire dashboard shows `CreateGhnShipmentJob` entry

5. **Temporarily break Brevo API key** → Job retries on schedule, visible as "Failed" in Hangfire UI (not silent log disappearance)

## Architecture Pattern

```
User Action (e.g., register)
  ↓
Domain Event raised + OutboxMessage created (atomic)
  ↓
OutboxProcessorJob runs every 10s → MediatR publishes event
  ↓
UserRegisteredDomainEventHandler receives event
  ↓
Enqueue SendWelcomeEmailJob (returns immediately)
  ↓
Hangfire: job runs ASAP, calls BrevoEmailService with Polly resilience (1s→2s→4s retry)
  ↓
If job fails after all Polly retries: Hangfire's [AutomaticRetry] kicks in (30s→60s→300s→...)
  ↓
Result: Email is durable (not fire-and-forget), retryable, and visible in Hangfire UI for ops
```

Similarly for GHN shipment creation: webhook/reconcile request doesn't wait for GHN call, job is enqueued, retried independently.

## Unchanged

**Synchronous request-response calls (remain unchanged)**:
- GHN: address dropdown lookups, shipping fee quotes, admin shipment actions
- Stripe/VNPAY: checkout session creation, refund operations
- **Rationale**: HTTP caller is waiting on the result to render UI or redirect browser; converting to background job would require a complete UX redesign (not a code-quality improvement)
