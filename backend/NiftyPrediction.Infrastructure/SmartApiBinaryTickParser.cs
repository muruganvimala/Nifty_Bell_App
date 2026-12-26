using System.Buffers.Binary;
using System.Text;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public static class SmartApiBinaryTickParser
{
    public const int LtpPacketLength = 51;
    private const byte LtpMode = 1;
    private const byte NseCashExchangeType = 1;

    public static MarketTick? Parse(ReadOnlySpan<byte> packet, string expectedToken)
    {
        if (packet.Length < LtpPacketLength) throw new InvalidDataException("SmartAPI LTP packet is shorter than its documented payload.");
        var mode = packet[0];
        var exchange = packet[1];
        var token = Encoding.UTF8.GetString(packet.Slice(2, 25)).TrimEnd('\0', ' ');
        if (mode != LtpMode || exchange != NseCashExchangeType || !string.Equals(token, expectedToken, StringComparison.Ordinal))
            return null;
        var sequence = BinaryPrimitives.ReadInt64LittleEndian(packet.Slice(27, 8));
        var timestampMs = BinaryPrimitives.ReadInt64LittleEndian(packet.Slice(35, 8));
        var pricePaise = BinaryPrimitives.ReadInt64LittleEndian(packet.Slice(43, 8));
        if (timestampMs <= 0 || pricePaise <= 0) throw new InvalidDataException("SmartAPI LTP packet has an invalid timestamp or price.");
        var timestampUtc = DateTimeOffset.FromUnixTimeMilliseconds(timestampMs);
        var price = pricePaise / 100m;
        return new MarketTick("NIFTY", timestampUtc, price, null,
            $"{token}:{sequence}:{timestampMs}", sequence).Validate();
    }
}
