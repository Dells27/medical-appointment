namespace AppointmentService.Infrastructure.Outbox;

// An integration event waiting to be delivered to RabbitMQ (transactional outbox).
// It is saved in the same transaction as the appointment change, so a state change
// and its event are either both stored or both discarded — an event can no longer be
// lost because RabbitMQ was down between "save" and "publish".
public class OutboxMessage
{
    public Guid Id { get; set; }                 // also sent as the RabbitMQ MessageId (consumers deduplicate on it)
    public string EventName { get; set; } = "";  // routing key, e.g. "appointment.confirmed"
    public string Payload { get; set; } = "";    // the event serialized as JSON
    public DateTime OccurredAt { get; set; }
    public DateTime? ProcessedAt { get; set; }   // null until RabbitMQ confirmed it
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}
