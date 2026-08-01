using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MoriiCoffee.Application.Services.Shipping;
using MoriiCoffee.Application.SeedWork.Abstractions;
using MoriiCoffee.Infrastructure.Clock;
using MoriiCoffee.Infrastructure.Configurations;
using MoriiCoffee.Infrastructure.Persistence;
using MoriiCoffee.Infrastructure.Resilience;
using MoriiCoffee.Infrastructure.Services;
using MoriiCoffee.Infrastructure.Services.Cart;
using MoriiCoffee.Infrastructure.Services.Email;
using MoriiCoffee.Infrastructure.Services.Order;
using MoriiCoffee.Infrastructure.Services.Payment;
using MoriiCoffee.Infrastructure.Services.Shipping;
using MoriiCoffee.Application.Services;
using MoriiCoffee.Application.Services.Reports;
using MoriiCoffee.Domain.Shared.Settings;

namespace MoriiCoffee.Infrastructure;

/// <summary>
/// Central dependency injection entry point for the MoriiCoffee API.
/// Handles service registration only — HTTP pipeline configuration is in Presentation layer.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection ConfigureInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration,
        string appCors)
    {
        services.ConfigureSettings(configuration);
        services.ConfigureControllers();
        services.ConfigureCors(appCors);
        services.ConfigureApplicationDbContext(configuration);
        services.ConfigureIdentity();
        services.ConfigureAuthentication(configuration);
        services.ConfigureMediatR();
        services.ConfigureMapper(configuration);
        services.ConfigureValidation();
        services.ConfigureSwagger();
        services.ConfigureStorage();
        services.ConfigureRedis(configuration);
        services.ConfigurePersistenceServices();
        services.ConfigureHangfire(configuration);
        services.ConfigureStripe(configuration);
        services.ConfigureVnpay(configuration);
        services.ConfigureShippingGateway();
        services.ConfigureDependencyInjection();

        return services;
    }

    public static IServiceCollection ConfigureShippingGateway(this IServiceCollection services)
    {
        services.AddHttpClient<IShippingGateway, GhnShippingGateway>((sp, client) =>
        {
            var settings = sp.GetRequiredService<GhnSettings>();
            if (!string.IsNullOrWhiteSpace(settings.BaseUrl))
                client.BaseAddress = new Uri(settings.BaseUrl.TrimEnd('/'));

            client.DefaultRequestHeaders.Add("Token", settings.Token);
            client.DefaultRequestHeaders.Add("ShopId", settings.ShopId.ToString());
        })
        .ConfigurePrimaryHttpMessageHandler(sp =>
        {
            var settings = sp.GetRequiredService<GhnSettings>();
            return new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = settings.SkipTlsCertificateValidation
                    ? HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
                    : null
            };
        })
        .AddThirdPartyResilience("GHN");

        return services;
    }

    public static IServiceCollection ConfigureDependencyInjection(this IServiceCollection services)
    {
        services.AddTransient<IDateTimeProvider, DateTimeProvider>();
        services.AddSingleton<ISerializeService, JsonSerializeService>();
        services.AddSingleton<IRsaDecryptionService, RsaDecryptionService>();
        services.AddSingleton<ICacheService, CacheService>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IEmailService, BrevoEmailService>();
        services.AddScoped<IFileService, AwsS3FileService>();
        services.AddScoped<ICartService, RedisCartService>();
        services.AddScoped<IOrderIdGenerator, OrderIdGenerator>();
        services.AddScoped<IStripeCheckoutDraftService, StripeCheckoutDraftService>();
        services.AddScoped<StripePaymentGateway>();
        services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<StripePaymentGateway>());
        services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<VnpayPaymentGateway>());
        services.AddScoped<IPaymentGatewayResolver, PaymentGatewayResolver>();
        services.AddSingleton<VnpaySignatureService>();
        services.AddScoped<VnpayClock>();
        services.AddScoped<ShippingPackageMetricsService>();
        services.AddScoped<ShippingQuoteFingerprintService>();
        services.AddScoped<ShippingQuoteValidationService>();
        services.AddScoped<ShipmentClientOrderCodeGenerator>();
        services.AddScoped<ShipmentStatusMapper>();
        services.AddScoped<ShipmentLifecycleService>();
        services.AddScoped<ComparisonPeriodResolver>();
        services.AddScoped<ReportQueryNormalizer>();
        services.AddSingleton<IThirdPartyResilienceExecutor, ThirdPartyResilienceExecutor>();
        return services;
    }
}
