using RabbitMQ.Client;
using System.Text;

namespace AppointmentService.Infrastructure.Services;

// Sends already-serialized events to the "medic_events" topic exchange. Only the
// OutboxProcessor uses it; handlers publish through the outbox (IEventPublisher).
//
// - Persistent messages: they survive a RabbitMQ restart (the queues are durable).
// - Publisher confirms: SendAsync only returns once RabbitMQ has accepted the message,
//   so the outbox row is never marked as processed for a message that was lost.
public sealed class RabbitMqMessageSender : IAsyncDisposable
{
    private const string Exchange = "medic_events";

    private readonly IConnection _connection;
    private IChannel? _channel;

    public RabbitMqMessageSender(IConnection connection)
    {
        _connection = connection;
    }

    public async Task SendAsync(Guid messageId, string eventName, string json, CancellationToken ct = default)
    {
        var channel = await GetChannelAsync(ct);

        var properties = new BasicProperties
        {
            Persistent = true,
            MessageId = messageId.ToString(),
            ContentType = "application/json",
            Type = eventName
        };

        // With confirmation tracking enabled this awaits the broker's ack and throws if it nacks
        await channel.BasicPublishAsync(
            exchange: Exchange,
            routingKey: eventName, // e.g. "appointment.created"
            mandatory: false,
            basicProperties: properties,
            body: Encoding.UTF8.GetBytes(json),
            cancellationToken: ct);
    }

    // One channel per batch (the sender is scoped), not one per message
    private async Task<IChannel> GetChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true }) return _channel;

        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            ct);

        await _channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        return _channel;
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
            await _channel.DisposeAsync();
    }
}
