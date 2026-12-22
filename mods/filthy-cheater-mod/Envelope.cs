using System.Buffers.Binary;
using System.Text;

namespace FilthyCheater;

/// <summary>
/// LECE's message frame (<c>NMOD</c>, carried by ruleset packets) on this mod's channel.
/// shortcut: written by hand (LECE 1.8.1, protocol 1) because LocalExile mods have no LECE server SDK; check it on every
/// LECE update, and switch to LECE's server bridge API once LocalExile ships it (0.9.1-beta only answers the handshake
/// itself, LeceHandshake).
/// </summary>
static class Envelope
{
    public const string Channel = "filthy-cheater-mod";
    private const uint Magic = 0x4E4D4F44u; // "NMOD"
    private const ushort Version = 1;
    private static long _sequence;

    public static byte[] Encode(string messageType, string payloadJson)
    {
        byte[] channelBytes = Encoding.UTF8.GetBytes(Channel);
        byte[] typeBytes = Encoding.UTF8.GetBytes(messageType);
        byte[] payloadBytes = Encoding.UTF8.GetBytes(payloadJson);

        int total = 4 + 2 + 2 + channelBytes.Length + 2 + typeBytes.Length + 4 + payloadBytes.Length + 8;
        byte[] buffer = new byte[total];
        Span<byte> span = buffer;
        int offset = 0;

        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(offset, 4), Magic);
        offset += 4;
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(offset, 2), Version);
        offset += 2;
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(offset, 2), checked((ushort)channelBytes.Length));
        offset += 2;
        channelBytes.CopyTo(span.Slice(offset, channelBytes.Length));
        offset += channelBytes.Length;
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(offset, 2), checked((ushort)typeBytes.Length));
        offset += 2;
        typeBytes.CopyTo(span.Slice(offset, typeBytes.Length));
        offset += typeBytes.Length;
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(offset, 4), (uint)payloadBytes.Length);
        offset += 4;
        payloadBytes.CopyTo(span.Slice(offset, payloadBytes.Length));
        offset += payloadBytes.Length;
        BinaryPrimitives.WriteInt64BigEndian(span.Slice(offset, 8), Interlocked.Increment(ref _sequence));
        return buffer;
    }

    public static bool TryDecode(
        ReadOnlySpan<byte> frame,
        out string channel,
        out string messageType,
        out string payloadJson)
    {
        channel = string.Empty;
        messageType = string.Empty;
        payloadJson = string.Empty;
        if (frame.Length < 22) return false;

        int offset = 0;
        if (BinaryPrimitives.ReadUInt32BigEndian(frame.Slice(offset, 4)) != Magic) return false;
        offset += 4;
        // Skip protocol version (2 bytes).
        offset += 2;

        ushort channelLen = BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(offset, 2));
        offset += 2;
        if (offset + channelLen + 2 > frame.Length) return false;
        channel = Encoding.UTF8.GetString(frame.Slice(offset, channelLen));
        offset += channelLen;

        ushort typeLen = BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(offset, 2));
        offset += 2;
        if (offset + typeLen + 4 > frame.Length) return false;
        messageType = Encoding.UTF8.GetString(frame.Slice(offset, typeLen));
        offset += typeLen;

        uint payloadLen = BinaryPrimitives.ReadUInt32BigEndian(frame.Slice(offset, 4));
        offset += 4;
        if (payloadLen > int.MaxValue || offset + (long)payloadLen + 8 > frame.Length) return false;
        payloadJson = Encoding.UTF8.GetString(frame.Slice(offset, (int)payloadLen));
        return true;
    }
}
