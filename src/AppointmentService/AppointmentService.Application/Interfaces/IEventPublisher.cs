using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AppointmentService.Application.Interfaces
{
    // Contrato para publicar eventos de integración.
    // Application no sabe que existe RabbitMQ — solo sabe que puede publicar eventos.
    //
    // IMPORTANT: the event is queued in the outbox and only stored by the handler's next
    // SaveChangesAsync, in the same transaction as the state change. Call PublishAsync
    // BEFORE SaveChangesAsync; it is delivered to RabbitMQ in the background afterwards.
    public interface IEventPublisher
    {
        Task PublishAsync<T>(string eventName, T message);
    }

}
