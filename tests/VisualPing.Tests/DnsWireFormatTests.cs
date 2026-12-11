using System.Buffers.Binary;
using System.Net;
using VisualPing.Services;

namespace VisualPing.Tests;

public sealed class DnsWireFormatTests
{
    [Fact]
    public void BuildQuery_HasHeaderAndQuestion()
    {
        var query = DnsWireFormat.BuildQuery("example.com", 0x1234);

        Assert.Equal(0x12, query[0]);
        Assert.Equal(0x34, query[1]);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16BigEndian(query.AsSpan(4, 2)));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16BigEndian(query.AsSpan(6, 2)));
        Assert.Equal((byte)7, query[12]);
        Assert.Equal((byte)'e', query[13]);
        Assert.Equal((byte)0, query[^5]);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16BigEndian(query.AsSpan(query.Length - 4, 2)));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16BigEndian(query.AsSpan(query.Length - 2, 2)));
    }

    [Fact]
    public void ParseAddresses_ReadsAnIpv4Answer()
    {
        var response = BuildResponse(1, new byte[] { 203, 0, 113, 7 });

        var addresses = DnsWireFormat.ParseAddresses(response);

        Assert.Single(addresses);
        Assert.Equal(IPAddress.Parse("203.0.113.7"), addresses[0]);
    }

    [Fact]
    public void ParseAddresses_ReadsAnIpv6Answer()
    {
        var response = BuildResponse(28, IPAddress.Parse("2001:db8::1").GetAddressBytes());

        var addresses = DnsWireFormat.ParseAddresses(response);

        Assert.Single(addresses);
        Assert.Equal(IPAddress.Parse("2001:db8::1"), addresses[0]);
    }

    [Fact]
    public void ParseAddresses_ReturnsEmptyForShortPacket()
    {
        Assert.Empty(DnsWireFormat.ParseAddresses(new byte[] { 1, 2, 3 }));
    }

    [Fact]
    public void ParseAddresses_ReturnsEmptyForTruncatedAnswer()
    {
        var response = BuildResponse(1, new byte[] { 203, 0, 113, 7 });
        var truncated = response.AsSpan(0, response.Length - 2).ToArray();

        Assert.Empty(DnsWireFormat.ParseAddresses(truncated));
    }

    private static byte[] BuildResponse(ushort type, byte[] data)
    {
        var buffer = new byte[12 + 17 + 16 + data.Length];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt16BigEndian(span[..2], 0x1234);
        BinaryPrimitives.WriteUInt16BigEndian(span[2..4], 0x8180);
        BinaryPrimitives.WriteUInt16BigEndian(span[4..6], 1);
        BinaryPrimitives.WriteUInt16BigEndian(span[6..8], 1);

        var offset = 12;
        span[offset++] = 7;
        "example"u8.CopyTo(span[offset..]);
        offset += 7;
        span[offset++] = 3;
        "com"u8.CopyTo(span[offset..]);
        offset += 3;
        span[offset++] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(offset, 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(offset + 2, 2), 1);
        offset += 4;

        span[offset++] = 0xC0;
        span[offset++] = 0x0C;
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(offset, 2), type);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(offset + 2, 2), 1);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(offset + 4, 4), 60);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(offset + 8, 2), (ushort)data.Length);
        offset += 10;
        data.CopyTo(span[offset..]);

        return buffer[..(offset + data.Length)];
    }
}
