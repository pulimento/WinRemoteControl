using System.Text.Json;

namespace WinRemoteControl;

internal static class MqttPayload
{
    internal const int MaxTriggerBytes = 4096;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static bool IsValidHex(string hex) =>
        hex.Length <= MaxTriggerBytes * 2 && hex.Length % 2 == 0 && hex.All(char.IsAsciiHexDigit);

    internal static string Describe(string? hex) => hex == null ? "(any payload)" : Describe(Convert.FromHexString(hex));

    internal static string Describe(byte[] bytes)
    {
        if (bytes.Length == 0) return "(empty payload)";
        try
        {
            string text = StrictUtf8.GetString(bytes);
            if (!text.Any(c => char.IsControl(c) && c is not ('\t' or '\r' or '\n'))) return text;
        }
        catch (DecoderFallbackException) { }
        return "hex: " + Convert.ToHexString(bytes);
    }

    internal static bool IsCommandEnvelope(byte[] bytes)
    {
        try
        {
            using var json = JsonDocument.Parse(bytes);
            return json.RootElement.ValueKind == JsonValueKind.Object &&
                (json.RootElement.TryGetProperty("winRemoteCommand", out _) ||
                 json.RootElement.TryGetProperty("macRemoteCommand", out _));
        }
        catch (JsonException) { return false; }
    }
}
