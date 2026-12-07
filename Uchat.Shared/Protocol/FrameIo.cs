using System.Buffers.Binary;
using System.Text.Json;
namespace Uchat.Shared.Protocol;

public static class FrameIo
{
    public const int MaxFrameSize = 64 * 1024;
    private const int HeaderSize = 4;
    private static readonly JsonSerializerOptions Options =
        new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static async Task WriteAsync(Stream stream, Envelope envelope, CancellationToken ct)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(envelope, Options);
        if (body.Length > MaxFrameSize)
            throw new ProtocolException($"Frame too large: {body.Length} bytes");

        byte[] header = new byte[HeaderSize];
        BinaryPrimitives.WriteInt32BigEndian(header, body.Length);

        await stream.WriteAsync(header, ct);
        await stream.WriteAsync(body, ct);
        await stream.FlushAsync(ct);
    }

    public static async Task<Envelope?> ReadAsync(Stream stream, CancellationToken ct)
    {
        byte[] header = new byte[HeaderSize];
        try { await stream.ReadExactlyAsync(header, ct); }
        catch (EndOfStreamException) { return null; } // client disconnected

        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length <= 0 || length > MaxFrameSize)
            throw new ProtocolException($"Bad frame length: {length}");

        byte[] body = new byte[length];
        try { await stream.ReadExactlyAsync(body, ct); }
        catch (EndOfStreamException) { return null; } // dropped mid-frame

        Envelope? env;
        try { env = JsonSerializer.Deserialize<Envelope>(body, Options); }
        catch (JsonException ex) { throw new ProtocolException("Invalid JSON", ex); }

        if (env is null || string.IsNullOrEmpty(env.Type))
            throw new ProtocolException("Missing type");
        return env;
    }
}