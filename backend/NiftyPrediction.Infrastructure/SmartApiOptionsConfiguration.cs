namespace NiftyPrediction.Infrastructure;

public static class SmartApiOptionsConfiguration
{
    public static void ApplyNetworkAddressCompatibility(
        SmartApiOptions options,
        Func<string, string?> getConfigurationValue)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(getConfigurationValue);

        options.ClientLocalIp = FirstConfigured(
            getConfigurationValue($"{SmartApiOptions.SectionName}:ClientLocalIp"),
            getConfigurationValue($"{SmartApiOptions.SectionName}:LocalIp"),
            options.ClientLocalIp);
        options.ClientPublicIp = FirstConfigured(
            getConfigurationValue($"{SmartApiOptions.SectionName}:ClientPublicIp"),
            getConfigurationValue($"{SmartApiOptions.SectionName}:PublicIp"),
            options.ClientPublicIp);
    }

    private static string FirstConfigured(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;
}
