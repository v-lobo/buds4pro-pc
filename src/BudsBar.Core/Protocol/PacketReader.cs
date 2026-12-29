using System.Buffers.Binary;

namespace BudsBar.Protocol;

/// <summary>Turns the Bluetooth byte stream into packets, however the bytes were split, and skips damaged data.</summary>
public sealed class PacketReader
{
    private readonly List<byte> _buffer = [];

    public IReadOnlyList<Packet> Append(ReadOnlySpan<byte> bytes)
    {
        _buffer.AddRange(bytes);
        var packets = new List<Packet>();

        while (true)
        {
            var start = _buffer.IndexOf(Packet.Start);
            if (start < 0)
            {
                _buffer.Clear();
                return packets;
            }
            _buffer.RemoveRange(0, start);
            if (_buffer.Count < 3)
                return packets;

            var header = _buffer[1] | _buffer[2] << 8;
            var size = header & Packet.SizeMask;
            if (size < Packet.MinSize)
            {
                _buffer.RemoveAt(0);
                continue;
            }

            var total = size + Packet.Overhead;
            if (_buffer.Count < total)
                return packets;

            var raw = _buffer.GetRange(0, total).ToArray();
            var body = raw.AsSpan(3, size - 2);
            var crc = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(1 + size));
            if (raw[^1] != Packet.End || Packet.Crc16(body) != crc)
            {
                // Not a real packet start. Look for the next one inside what we already have.
                _buffer.RemoveAt(0);
                continue;
            }

            _buffer.RemoveRange(0, total);
            packets.Add(new Packet(body[0], body[1..].ToArray(), (header & Packet.FragmentFlag) != 0));
        }
    }
}
