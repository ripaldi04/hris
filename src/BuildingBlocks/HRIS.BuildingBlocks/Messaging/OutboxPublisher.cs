using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace HRIS.BuildingBlocks.Messaging;

/// <summary>
/// Mengirim isi tabel outbox ke RabbitMQ secara berkala.
/// Pengiriman memakai publisher confirm dan <c>mandatory</c>: pesan baru ditandai terkirim setelah
/// RabbitMQ menerimanya dan ada antrean yang mengikatnya. Kalau gagal, pesan dicoba lagi di putaran berikutnya.
/// Consumer harus tahan menerima pesan yang sama dua kali (MessageId = Id outbox).
/// </summary>
public class OutboxPublisher<TDb>(
    IServiceScopeFactory scopes,
    RabbitMqConnection rabbit,
    TimeProvider clock,
    ILogger<OutboxPublisher<TDb>> logger) : BackgroundService
    where TDb : DbContext, IHasOutbox
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning("Outbox belum bisa dikirim: {Error}", ex.Message);
            }

            try { await Task.Delay(Interval, clock, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    public async Task<int> PublishPendingAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TDb>();

        var pending = await db.Outbox
            .Where(m => m.PublishedAt == null)
            .OrderBy(m => m.OccurredAt)
            .Take(BatchSize)
            .ToListAsync(ct);
        if (pending.Count == 0) return 0;

        var connection = await rabbit.GetAsync(ct);
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        var exchange = rabbit.Options.Exchange;
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);

        var sent = 0;
        foreach (var message in pending)
        {
            var props = new BasicProperties
            {
                MessageId = message.Id.ToString(),
                Type = message.Type,
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                Timestamp = new AmqpTimestamp(new DateTimeOffset(message.OccurredAt, TimeSpan.Zero).ToUnixTimeSeconds()),
            };
            try
            {
                await channel.BasicPublishAsync(exchange, message.Type, mandatory: true, props,
                    Encoding.UTF8.GetBytes(message.Payload), ct);
                message.PublishedAt = clock.GetUtcNow().UtcDateTime;
                message.LastError = null;
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Biasanya karena belum ada antrean untuk event ini (consumer belum pernah jalan).
                message.Attempts++;
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                logger.LogWarning("Event {Type} {Id} gagal dikirim (percobaan {Attempts}): {Error}",
                    message.Type, message.Id, message.Attempts, ex.Message);
                break; // urutan event dijaga: sisanya dicoba di putaran berikutnya
            }
        }

        await db.SaveChangesAsync(ct);
        if (sent > 0) logger.LogInformation("{Count} event dikirim ke RabbitMQ", sent);
        return sent;
    }
}

public static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddRabbitMq(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RabbitMqOptions>().Bind(configuration.GetSection(RabbitMqOptions.Section));
        services.AddSingleton<RabbitMqConnection>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    /// <summary>Mendaftarkan pengirim outbox untuk DbContext ini.</summary>
    public static IServiceCollection AddOutboxPublisher<TDb>(this IServiceCollection services, IConfiguration configuration)
        where TDb : DbContext, IHasOutbox
    {
        services.AddRabbitMq(configuration);
        services.AddHostedService<OutboxPublisher<TDb>>();
        return services;
    }
}
