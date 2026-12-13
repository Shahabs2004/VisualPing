using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Text;

namespace VisualPing.Services;

public static class DnsWireFormat
{
    public const int HeaderLength = 12;

    public static byte[] BuildQuery(string host, ushort id)
    {
        var labels = host.Trim().TrimEnd('.').Split('.', StringSplitOptions.RemoveEmptyEntries);

        if (labels.Length == 0)
            throw new ArgumentException("The host name is empty.", nameof(host));

        using var stream = new MemoryStream();
        Span<byte> buffer = stackalloc byte[HeaderLength];
        buffer.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(buffer[..2], id);
        BinaryPrimitives.WriteUInt16BigEndian(buffer[2..4], 0x0100);
        BinaryPrimitives.WriteUInt16BigEndian(buffer[4..6], 1);
        stream.Write(buffer);

        foreach (var label in labels)
        {
            var bytes = Encoding.ASCII.GetBytes(label);

            if (bytes.Length is 0 or > 63)
                throw new ArgumentException("Invalid host name.", nameof(host));

            stream.WriteByte((byte)bytes.Length);
            stream.Write(bytes);
        }

        stream.WriteByte(0);
        Span<byte> question = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(question[..2], 1);
        BinaryPrimitives.WriteUInt16BigEndian(question[2..4], 1);
        stream.Write(question);

        return stream.ToArray();
    }

    public static ushort ReadId(ReadOnlySpan<byte> response)
        => response.Length >= 2 ? BinaryPrimitives.ReadUInt16BigEndian(response) : (ushort)0;

    public static IReadOnlyList<IPAddress> ParseAddresses(ReadOnlySpan<byte> response)
    {
        var addresses = new List<IPAddress>();

        if (response.Length < HeaderLength)
            return addresses;

        var questionCount = BinaryPrimitives.ReadUInt16BigEndian(response[4..6]);
        var answerCount = BinaryPrimitives.ReadUInt16BigEndian(response[6..8]);
        var offset = HeaderLength;

        for (var i = 0; i < questionCount; i++)
        {
            if (!TrySkipName(response, ref offset) || offset + 4 > response.Length)
                return addresses;

            offset += 4;
        }

        for (var i = 0; i < answerCount; i++)
        {
            if (!TrySkipName(response, ref offset) || offset + 10 > response.Length)
                return addresses;

            var type = BinaryPrimitives.ReadUInt16BigEndian(response[offset..(offset + 2)]);
            var length = BinaryPrimitives.ReadUInt16BigEndian(response[(offset + 8)..(offset + 10)]);
            offset += 10;

            if (offset + length > response.Length)
                return addresses;

            var data = response.Slice(offset, length);

            if (type == 1 && length == 4)
                addresses.Add(new IPAddress(data));
            else if (type == 28 && length == 16)
                addresses.Add(new IPAddress(data));

            offset += length;
        }

        return addresses;
    }

    private static bool TrySkipName(ReadOnlySpan<byte> buffer, ref int offset)
    {
        while (true)
        {
            if (offset >= buffer.Length)
                return false;

            var length = buffer[offset];

            if (length == 0)
            {
                offset++;
                return true;
            }

            if ((length & 0xC0) == 0xC0)
            {
                offset += 2;
                return offset <= buffer.Length;
            }

            if (length > 63)
                return false;

            offset += 1 + length;
        }
    }
}
