using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace NiftyPrediction.Infrastructure;

public static class SmartApiHostedCollectorRegistration
{
    public static IServiceCollection AddConfiguredSmartApiHostedCollector(
        this IServiceCollection services,
        string? hostedCollectorEnabledSetting)
    {
        var enabled = true;
        if (hostedCollectorEnabledSetting is not null &&
            !bool.TryParse(hostedCollectorEnabledSetting, out enabled))
        {
            throw new InvalidOperationException(
                "SmartApi:HostedCollectorEnabled must be either true or false.");
        }

        if (enabled)
            services.AddHostedService<SmartApiLiveCollectorService>();

        return services;
    }
}
