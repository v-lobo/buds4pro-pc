using BudsBar.Protocol;

namespace BudsBar.Tests;

public class PacketTests
{
    [Fact]
    public void Crc_matches_the_standard_check_value() =>
        Assert.Equal(0x31C3, Packet.Crc16("123456789"u8));

    [Fact]
    public void Encodes_a_noise_mode_request()
    {
        var command = BudsCommand.SetNoiseMode(NoiseMode.Ambient);
        var raw = new Packet(command.Id, command.Payload).Encode();

        Assert.Equal(8, raw.Length);
        Assert.Equal([0xFD, 0x04, 0x00, 0x78, 0x02], raw[..5]);
        Assert.Equal(0xDD, raw[^1]);
    }

    [Fact]
    public void Reads_packets_however_the_stream_is_split()
    {
        // The payload contains both marker bytes, which must not be mistaken for packet borders.
        byte[] stream = [.. new Packet(0x42, [0xFD, 0xDD, 1]).Encode(), .. new Packet(0x77, [2]).Encode()];

        for (var chunk = 1; chunk <= stream.Length; chunk++)
        {
            var reader = new PacketReader();
            var packets = stream.Chunk(chunk).SelectMany(part => reader.Append(part)).ToList();

            Assert.Equal([0x42, 0x77], packets.Select(p => p.Id));
            Assert.Equal([0xFD, 0xDD, 1], packets[0].Payload);
        }
    }

    [Fact]
    public void Skips_damaged_data_and_keeps_the_next_packet()
    {
        var damaged = new Packet(0x42, [1, 2, 3]).Encode();
        damaged[5] ^= 0x01;
        byte[] stream = [0x00, 0x13, .. damaged, .. new Packet(0x77, [3]).Encode()];

        var packet = Assert.Single(new PacketReader().Append(stream));

        Assert.Equal(0x77, packet.Id);
        Assert.Equal([3], packet.Payload);
    }
}
