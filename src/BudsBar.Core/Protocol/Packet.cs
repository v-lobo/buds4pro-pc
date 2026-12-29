using System.Buffers.Binary;

namespace BudsBar.Protocol;

/// <summary>
/// One message on the wire:
/// <c>FD | size+flags (LE16) | id | payload | CRC16 (LE) | DD</c>, where size counts id, payload and CRC.
/// </summary>
public sealed record Packet(byte Id, byte[] Payload, bool IsFragment = false)
{
    internal const byte Start = 0xFD;
    internal const byte End = 0xDD;
    internal const int SizeMask = 0x3FF;
    internal const int FragmentFlag = 0x2000;

    /// <summary>Bytes around the size-counted part: start, header and end.</summary>
    internal const int Overhead = 4;

    /// <summary>Id plus CRC, the smallest size a header may declare.</summary>
    internal const int MinSize = 3;

    public byte[] Encode()
    {
        var size = Payload.Length + MinSize;
        var raw = new byte[size + Overhead];
        raw[0] = Start;
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(1), (ushort)(size | (IsFragment ? FragmentFlag : 0)));
        raw[3] = Id;
        Payload.CopyTo(raw, 4);
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(4 + Payload.Length), Crc16(raw.AsSpan(3, 1 + Payload.Length)));
        raw[^1] = End;
        return raw;
    }

    /// <summary>CRC-16/XMODEM: polynomial 0x1021, initial value 0.</summary>
    internal static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0;
        foreach (var b in data)
        {
            crc ^= (ushort)(b << 8);
            for (var bit = 0; bit < 8; bit++)
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
        }
        return crc;
    }

    public override string ToString() => $"0x{Id:X2} [{Convert.ToHexString(Payload)}]{(IsFragment ? " fragment" : "")}";
}
