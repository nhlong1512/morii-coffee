# Tóm tắt: Hangfire Background Jobs cho Fire-and-Forget Third-Party Calls

## Vấn đề

Codebase hiện tại có **ba** call sites mà gọi tới third-party services (Brevo email, GHN shipping) một cách không an toàn:

1. **UserRegisteredDomainEventHandler** (`source/MoriiCoffee.Application/EventHandlers/User/UserRegisteredDomainEventHandler.cs`):
   - Gọi `IEmailService.SendWelcomeEmailAsync()` đồng bộ trong MediatR event handler
   - Nếu Polly retry exhausts, exception chỉ bị logged và swallowed (bên trong `BrevoEmailService.SendAsync()` catch block)
   - Không có durable retry queue, không có visibility trong Hangfire UI
   - Email có thể bị mất nếu Brevo tạm thời down

2. **ForgotPasswordCommandHandler** (`source/MoriiCoffee.Application/Commands/Auth/ForgotPassword/ForgotPasswordCommandHandler.cs`):
   - `_ = _emailService.SendPasswordResetEmailAsync(...)` — task bị discard, không await
   - **Worst pattern**: zero logging, zero retry, zero visibility
   - Nếu Brevo fail, password reset email bị mất hoàn toàn

3. **StripeCheckoutDraftService** (`source/MoriiCoffee.Application/Services/StripeCheckoutDraftService.cs`, dòng 178-183):
   - Gọi `ShipmentLifecycleService.TryCreateForOrderAsync()` trong finalization step sau khi thanh toán thành công
   - **Kết quả bị discard** — không ai chờ response (webhook ack, reconcile response không phụ thuộc vào nó)
   - `TryCreateForOrderAsync` swallows GHN failures vào `Shipment.MarkCreateFailed(...)` mà không rethrow
   - Không có retry ngoài lần gọi đầu tiên; nếu GHN fail, shipment tạo fail và không có mechanism nào để retry

## Giải pháp

Tạo **3 Hangfire background job classes** với `[AutomaticRetry]` attribute:

### 1. SendWelcomeEmailJob
- Wraps `IEmailService.SendWelcomeEmailAsync(email, userName)`
- Retry schedule: 5 attempts, delays `30s, 60s, 300s, 900s, 3600s`
- Được enqueued bởi `UserRegisteredDomainEventHandler` (thay vì gọi trực tiếp)

### 2. SendPasswordResetEmailJob
- Wraps `IEmailService.SendPasswordResetEmailAsync(email, resetUrl)`
- Retry schedule: 5 attempts, delays `30s, 60s, 300s, 900s, 3600s`
- Được enqueued bởi `ForgotPasswordCommandHandler` (thay vì fire-and-forget)

### 3. CreateGhnShipmentJob
- Gọi `ShipmentLifecycleService.TryCreateForOrderAsync(order, cancellationToken)`
- **Quan trọng**: job re-checks nếu `shipment.Status == EShipmentStatus.FAILED_TO_CREATE` rồi throws exception
  - Điều này triggers Hangfire's automatic retry (vì `TryCreateForOrderAsync` không rethrow GHN failures)
- Retry schedule: 5 attempts, delays `60s, 300s, 900s, 3600s, 7200s` (hơi dài hơn email vì GHN outages có thể lâu hơn)
- Được enqueued bởi `StripeCheckoutDraftService` sau khi order/payment created

## Files thay đổi

### Tạo mới
- `source/MoriiCoffee.Application/BackgroundJobs/SendWelcomeEmailJob.cs`
- `source/MoriiCoffee.Application/BackgroundJobs/SendPasswordResetEmailJob.cs`
- `source/MoriiCoffee.Application/BackgroundJobs/CreateGhnShipmentJob.cs`

### Sửa đổi
- `source/MoriiCoffee.Application/MoriiCoffee.Application.csproj`: Thêm `Hangfire.Core 1.8.23`
- `source/MoriiCoffee.Application/EventHandlers/User/UserRegisteredDomainEventHandler.cs`: 
  - Inject `IBackgroundJobClient` thay vì `IEmailService`
  - Enqueue job thay vì gọi service đồng bộ
- `source/MoriiCoffee.Application/Commands/Auth/ForgotPassword/ForgotPasswordCommandHandler.cs`:
  - Inject `IBackgroundJobClient` thay vì `IEmailService`
  - Enqueue job thay vì fire-and-forget
- `source/MoriiCoffee.Application/Services/StripeCheckoutDraftService.cs`:
  - Inject `IBackgroundJobClient` (bắt buộc)
  - Enqueue job thay vì gọi `TryCreateForOrderAsync` trực tiếp
  - Loại bỏ optional `ShipmentLifecycleService?` dependency (không còn dùng)

## Tại sao job classes ở Application layer?

Hangfire job classes **phải** ở trong `MoriiCoffee.Application` (không phải `Infrastructure`):
- Các job chỉ phụ thuộc vào Application abstractions (`IEmailService`, `ShipmentLifecycleService`, `IUnitOfWork`)
- Infrastructure không thể reference Application (sẽ gây circular dependency)
- Job classes là lightweight POCOs chỉ với `[AutomaticRetry]` attribute, không có ASP.NET Core dependency
- Hangfire.Core là lightweight package (chỉ interfaces, không storage/ASP.NET baggage)

## Kiểm chứng

1. **Build**: `dotnet build source/MoriiCoffee.Presentation/MoriiCoffee.Presentation.csproj --no-incremental` ✅
   - 0 errors, 0 warnings

2. **User registration** → Hangfire dashboard shows `SendWelcomeEmailJob` entry (Succeeded)

3. **Forgot password** → Hangfire dashboard shows `SendPasswordResetEmailJob` entry (previously: nothing visible)

4. **Stripe/VNPAY checkout with GHN_DELIVERY** → Hangfire dashboard shows `CreateGhnShipmentJob` entry

5. **Break Brevo API key temporarily** → Job retries on schedule, visible as "Failed" in Hangfire UI (not silent log disappearance)

## Mô hình kiến trúc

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

Tương tự cho GHN shipment creation: webhook/reconcile request không phải chờ GHN call, job enqueued, retried independently.

## Không thay đổi

**Synchronous request-response calls (vẫn giữ nguyên)**:
- GHN: address dropdown lookups, shipping fee quotes, admin shipment actions
- Stripe/VNPAY: checkout session creation, refund operations
- **Lý do**: HTTP caller đang chờ kết quả để render UI hoặc redirect browser; chuyển sang background job sẽ đòi hỏi UX redesign hoàn toàn (không phải code-quality fix)
