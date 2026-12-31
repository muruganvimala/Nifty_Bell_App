namespace NiftyPrediction.Infrastructure;

public static class SmartApiOptionsConfiguration
{
    public static bool PublicIpv4MatchesObserved(string? configured,string? observed)=>
        System.Net.IPAddress.TryParse(configured,out var expected)&&System.Net.IPAddress.TryParse(observed,out var actual)&&
        expected.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork&&actual.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork&&expected.Equals(actual);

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
