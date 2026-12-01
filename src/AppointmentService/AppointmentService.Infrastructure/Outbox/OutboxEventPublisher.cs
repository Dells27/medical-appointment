using System.Text.Json;
using AppointmentService.Application.Interfaces;
using AppointmentService.Infrastructure.Data;

namespace AppointmentService.Infrastructure.Outbox;

// IEventPublisher for the handlers: it does not talk to RabbitMQ. It only adds the
// event to the DbContext, so the handler's next SaveChangesAsync stores it together
// with the appointment change. OutboxProcessor delivers it afterwards.
public class OutboxEventPublisher : IEventPublisher
{
    private readonly AppointmentDbContext _context;

    public OutboxEventPublisher(AppointmentDbContext context)
    {
        _context = context;
    }

    public Task PublishAsync<T>(string eventName, T message)
    {
        _context.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventName = eventName,
            Payload = JsonSerializer.Serialize(message),
            OccurredAt = DateTime.UtcNow
        });

        return Task.CompletedTask;
    }
}
