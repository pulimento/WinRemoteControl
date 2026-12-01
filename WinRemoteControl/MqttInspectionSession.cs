using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Client.Options;
using MQTTnet.Client.Connecting;
using MQTTnet.Client.Subscribing;
using WinRemoteControl.Settings;

namespace WinRemoteControl;

internal sealed record CapturedMqttMessage(DateTimeOffset Time, string Topic, byte[] Payload, int PayloadLength, bool Retained)
{
    internal bool Truncated => PayloadLength > Payload.Length;
    internal string PayloadDisplay { get; } = MqttPayload.Describe(Payload);
    internal string Preview
    {
        get
        {
            var text = PayloadDisplay.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
            return Truncated || text.Length > 240 ? text[..Math.Min(text.Length, 240)] + $"… ({PayloadLength:N0} bytes)" : text;
        }
    }
}

internal sealed class MqttInspectionSession
{
    private readonly IMqttClient client = new MqttFactory().CreateMqttClient();
    private readonly CancellationTokenSource cancellation = new();
    private readonly object gate = new();
    private readonly Queue<CapturedMqttMessage> messages = new();
    private const int Capacity = 500;
    private readonly Task listening;
    private long revision;
    private long dropped;
    private volatile string status = "Connecting to the saved MQTT broker…";

    internal MqttInspectionSession(Config.SettingsFromFile settings)
    {
        client.UseApplicationMessageReceivedHandler(message =>
        {
            var received = message.ApplicationMessage;
            var bytes = received.Payload ?? [];
            var sample = bytes.AsSpan(0, Math.Min(bytes.Length, MqttPayload.MaxTriggerBytes)).ToArray();
            lock (gate)
            {
                if (messages.Count == Capacity)
                {
                    messages.Dequeue();
                    dropped++;
                }
                messages.Enqueue(new(DateTimeOffset.Now, received.Topic, sample, bytes.Length, received.Retain));
                revision++;
            }
        });
        client.UseDisconnectedHandler(_ => { status = "Disconnected from the broker. Restart capture to reconnect."; });
        listening = ListenAsync(settings, cancellation.Token);
    }

    internal string Status => status;

    internal CapturedMqttMessage[]? ReadChanges(ref long lastRevision, out long droppedCount)
    {
        lock (gate)
        {
            droppedCount = dropped;
            if (lastRevision == revision) return null;
            lastRevision = revision;
            return messages.ToArray();
        }
    }

    internal void Clear()
    {
        lock (gate)
        {
            messages.Clear();
            dropped = 0;
            revision++;
        }
    }

    private async Task ListenAsync(Config.SettingsFromFile settings, CancellationToken token)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(settings.TCPServerIP) || settings.TCPServerPort is < 1 or > 65535)
            {
                status = "Save an MQTT server and port in General before inspecting traffic.";
                return;
            }

            var options = new MqttClientOptionsBuilder().WithClientId("WRC-" + Guid.NewGuid().ToString("N")[..18])
                .WithTcpServer(settings.TCPServerIP, settings.TCPServerPort)
                .WithCredentials(settings.TCPServerUsername, settings.TCPServerPassword)
                .WithCommunicationTimeout(TimeSpan.FromSeconds(10)).WithCleanSession().Build();
            var connected = await client.ConnectAsync(options, token).ConfigureAwait(false);
            if (connected.ResultCode != MqttClientConnectResultCode.Success)
            {
                status = $"Broker rejected the inspection connection ({connected.ResultCode}).";
                return;
            }

            var results = new List<string>();
            foreach (string filter in new[] { "#", "$SYS/#" })
            {
                try
                {
                    var request = new MqttClientSubscribeOptionsBuilder().WithTopicFilter(filter).Build();
                    var response = await client.SubscribeAsync(request, token).ConfigureAwait(false);
                    var item = response.Items.FirstOrDefault();
                    results.Add(item != null && item.ResultCode is MqttClientSubscribeResultCode.GrantedQoS0
                        or MqttClientSubscribeResultCode.GrantedQoS1 or MqttClientSubscribeResultCode.GrantedQoS2
                        ? $"Listening to {filter}" : $"Subscription failed for {filter} ({item?.ResultCode.ToString() ?? "missing acknowledgement"})");
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    results.Add($"Subscription failed for {filter} (broker or network error)");
                }
            }
            status = string.Join("  •  ", results);
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (Exception e) { status = $"Inspection connection failed ({e.GetType().Name}). Check the saved broker settings and network."; }
    }

    internal async Task StopAsync()
    {
        await cancellation.CancelAsync().ConfigureAwait(false);
        try { await listening.ConfigureAwait(false); }
        finally
        {
            client.Dispose();
            cancellation.Dispose();
        }
    }
}
