using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public sealed class SmartApiHostedCollectorRegistrationTests
{
    [Fact]
    public void MissingSettingPreservesExistingEnabledRegistration()
    {
        var services = new ServiceCollection();

        services.AddConfiguredSmartApiHostedCollector(null);

        AssertCollectorRegistered(services);
    }

    [Fact]
    public void ExplicitTrueRegistersHostedCollector()
    {
        var services = new ServiceCollection();

        services.AddConfiguredSmartApiHostedCollector("true");

        AssertCollectorRegistered(services);
    }

    [Fact]
    public void ExplicitFalseDoesNotRegisterHostedCollector()
    {
        var services = new ServiceCollection();

        services.AddConfiguredSmartApiHostedCollector("false");

        Assert.DoesNotContain(services, descriptor =>
            descriptor.ServiceType == typeof(IHostedService) &&
            descriptor.ImplementationType == typeof(SmartApiLiveCollectorService));
    }

    private static void AssertCollectorRegistered(IServiceCollection services) =>
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IHostedService) &&
            descriptor.ImplementationType == typeof(SmartApiLiveCollectorService));
}
