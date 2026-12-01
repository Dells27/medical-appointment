using AppointmentService.Infrastructure.Data;
using AppointmentService.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AppointmentService.Infrastructure.Outbox;

// Delivers pending outbox messages to RabbitMQ every few seconds.
//
// Safe with several replicas: each batch is locked with FOR UPDATE SKIP LOCKED, so two
// instances never send the same rows at the same time. Delivery is at-least-once (a
// crash after RabbitMQ confirmed but before ProcessedAt was saved resends the message),
// which is why consumers deduplicate on the MessageId.
public class OutboxProcessor : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    private const int BatchSize = 50;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OutboxProcessor> _logger;
    private DateTime _lastCleanup = DateTime.MinValue;

    public OutboxProcessor(IServiceScopeFactory scopeFactory, ILogger<OutboxProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var sent = await ProcessBatchAsync(stoppingToken);
                await CleanupAsync(stoppingToken);

                // A full batch means there is probably more waiting — go again right away
                if (sent == BatchSize) continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Outbox processing failed; retrying in {Interval}", PollInterval);
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppointmentDbContext>();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var batch = await db.OutboxMessages
            .FromSqlRaw("""
                SELECT * FROM outbox_messages
                WHERE processed_at IS NULL
                ORDER BY occurred_at
                LIMIT 50
                FOR UPDATE SKIP LOCKED
                """) // LIMIT = BatchSize
            .ToListAsync(ct);

        if (batch.Count == 0) return 0;

        // Resolved only when there is work, so RabbitMQ being down never blocks the API
        var sender = scope.ServiceProvider.GetRequiredService<RabbitMqMessageSender>();

        foreach (var message in batch)
        {
            try
            {
                await sender.SendAsync(message.Id, message.EventName, message.Payload, ct);
                message.ProcessedAt = DateTime.UtcNow;
                message.LastError = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                _logger.LogWarning(ex, "Could not publish outbox message {Id} ({Event}), attempt {Attempts}",
                    message.Id, message.EventName, message.Attempts);

                // Keep the order: stop at the first failure and retry the rest next round
                break;
            }
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return batch.Count(m => m.ProcessedAt is not null);
    }

    // Delivered messages are only kept for a while, for troubleshooting
    private async Task CleanupAsync(CancellationToken ct)
    {
        if (DateTime.UtcNow - _lastCleanup < TimeSpan.FromHours(1)) return;
        _lastCleanup = DateTime.UtcNow;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppointmentDbContext>();
        var cutoff = DateTime.UtcNow - Retention;

        var deleted = await db.OutboxMessages
            .Where(m => m.ProcessedAt != null && m.ProcessedAt < cutoff)
            .ExecuteDeleteAsync(ct);

        if (deleted > 0)
            _logger.LogInformation("Deleted {Count} delivered outbox messages older than {Days} days", deleted, Retention.TotalDays);
    }
}
