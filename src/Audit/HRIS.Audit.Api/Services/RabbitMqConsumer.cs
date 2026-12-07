using System.Collections.Concurrent;
using System.Text;
using HRIS.BuildingBlocks.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace HRIS.Audit.Api.Services;

/// <summary>
/// Mendengarkan antrean <c>audit.log</c> yang diikat ke event <c>audit.recorded</c> dari semua service.
/// <list type="bullet">
/// <item>Ack setelah tersimpan, atau bila pesannya duplikat.</item>
/// <item>Isi tidak valid: langsung dipindah ke <c>audit.log.dead</c>.</item>
/// <item>Gagal menyimpan (misalnya database sedang mati): dikembalikan ke antrean setelah jeda,
/// sampai <see cref="MaxAttempts"/> kali, lalu dipindah ke <c>audit.log.dead</c> untuk diperiksa manual.</item>
/// </list>
/// </summary>
public class RabbitMqConsumer(
    RabbitMqConnection rabbit,
    IServiceScopeFactory scopes,
    ILogger<RabbitMqConsumer> logger) : BackgroundService
{
    public const string Queue = "audit.log";
    public const string DeadLetterQueue = "audit.log.dead";
    public const int MaxAttempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    // Jumlah percobaan per pesan. Cukup di memori: bila service restart, hitungan mulai lagi dari nol.
    private readonly ConcurrentDictionary<string, int> _attempts = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var connection = await rabbit.GetAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await SetupAsync(channel, stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += (_, ea) => OnMessageAsync(channel, ea, stoppingToken);
                await channel.BasicConsumeAsync(Queue, autoAck: false, consumer, stoppingToken);
                logger.LogInformation("Mendengarkan antrean {Queue}", Queue);

                // Koneksi dipulihkan otomatis oleh RabbitMQ.Client; loop ini hanya untuk kegagalan awal.
                while (channel.IsOpen && !stoppingToken.IsCancellationRequested)
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning("RabbitMQ belum siap, mencoba lagi: {Error}", ex.Message);
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    private async Task SetupAsync(IChannel channel, CancellationToken ct)
    {
        var exchange = rabbit.Options.Exchange;
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(DeadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = DeadLetterQueue,
            },
            cancellationToken: ct);
        await channel.QueueBindAsync(Queue, exchange, EventNames.AuditRecorded, cancellationToken: ct);
        await channel.BasicQosAsync(0, 20, false, ct);
    }

    private async Task OnMessageAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var messageId = ea.BasicProperties.MessageId ?? $"{ea.RoutingKey}:{ea.DeliveryTag}";
        var json = Encoding.UTF8.GetString(ea.Body.Span);

        try
        {
            using var scope = scopes.CreateScope();
            var recorder = scope.ServiceProvider.GetRequiredService<AuditRecorder>();
            var outcome = await recorder.RecordAsync(messageId, json, ct);
            _attempts.TryRemove(messageId, out _);

            if (outcome == RecordOutcome.Invalid)
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, ct);
            else
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var attempts = _attempts.AddOrUpdate(messageId, 1, (_, n) => n + 1);
            if (attempts < MaxAttempts)
            {
                logger.LogWarning(ex, "Gagal menyimpan catatan audit {MessageId} (percobaan {Attempts})", messageId, attempts);
                await Task.Delay(RetryDelay, ct);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, ct);
            }
            else
            {
                _attempts.TryRemove(messageId, out _);
                logger.LogError(ex, "Catatan audit {MessageId} dipindah ke {Queue} setelah {Attempts} percobaan", messageId, DeadLetterQueue, attempts);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, ct);
            }
        }
    }
}
