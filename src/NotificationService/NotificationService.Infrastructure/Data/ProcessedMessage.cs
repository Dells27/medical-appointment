namespace NotificationService.Infrastructure.Data;

// RabbitMQ delivers at-least-once: after a crash or a retry from AppointmentService's
// outbox the same event can arrive twice. Remembering the MessageId of every event we
// handled lets the worker skip duplicates, so nobody gets the same email twice.
public class ProcessedMessage
{
    public Guid MessageId { get; set; }
    public DateTime ProcessedAt { get; set; }
}
