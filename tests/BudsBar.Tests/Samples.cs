using BudsBar.Protocol;

namespace BudsBar.Tests;

/// <summary>Payloads recorded from a Galaxy Buds4 Pro with firmware R640XXU0AZD2.</summary>
internal static class Samples
{
    public static byte[] FullStatus => Convert.FromHexString(
        "040D5054010011000000FF220100670167010800049900040410000000001102000000000000000000000000000000000101000000FF0101000000000001");

    /// <summary>The same earbuds with ambient sound at level 3, triple pinch off and the assistant on the left pinch-and-hold.</summary>
    public static byte[] ChangedStatus => Convert.FromHexString(
        "040D5054010011000000FD120200670167010800049900030410000000001102000000000000000000000000000000000100000000FF0101000000000001");

    /// <summary>Sent when the case started reporting its battery.</summary>
    public static byte[] ShortStatus => Convert.FromHexString("0150540100113700");

    public static Packet Full(byte[]? payload = null) => new(MsgId.ExtendedStatusUpdated, payload ?? FullStatus);
}
