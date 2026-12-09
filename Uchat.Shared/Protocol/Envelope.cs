using System.Text.Json;
namespace Uchat.Shared.Protocol;

public sealed record Envelope(string Type, string RequestId, JsonElement? Payload);