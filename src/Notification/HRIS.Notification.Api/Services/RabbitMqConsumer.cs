using System.Text;
using HRIS.BuildingBlocks.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace HRIS.Notification.Api.Services;

/// <summary>
/// Mendengarkan antrean <c>notification.email</c> yang diikat ke exchange event HRIS.
/// <list type="bullet">
/// <item>Ack setelah email terkirim, diabaikan, atau duplikat.</item>
/// <item>Gagal: dikembalikan ke antrean setelah jeda, sampai <see cref="MaxAttempts"/> kali.</item>
/// <item>Setelah itu pesan dipindah ke antrean <c>notification.email.dead</c> untuk diperiksa manual.</item>
/// </list>
/// </summary>
public class RabbitMqConsumer(
    RabbitMqConnection rabbit,
    IServiceScopeFactory scopes,
    ILogger<RabbitMqConsumer> logger) : BackgroundService
{
    public const string Queue = "notification.email";
    public const string DeadLetterQueue = "notification.email.dead";
    public const int MaxAttempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private static readonly string[] Events =
    [
        EventNames.PayslipIssued,
        EventNames.LeaveReviewed,
        EventNames.UserInvited,
        EventNames.PasswordResetRequested,
    ];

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
        foreach (var name in Events)
            await channel.QueueBindAsync(Queue, exchange, name, cancellationToken: ct);
        await channel.BasicQosAsync(0, 5, false, ct);
    }

    private async Task OnMessageAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var messageId = ea.BasicProperties.MessageId ?? $"{ea.RoutingKey}:{ea.DeliveryTag}";
        var json = Encoding.UTF8.GetString(ea.Body.Span);

        HandleResult result;
        try
        {
            using var scope = scopes.CreateScope();
            var handler = scope.ServiceProvider.GetRequiredService<NotificationHandler>();
            result = await handler.HandleAsync(messageId, ea.RoutingKey, json, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Gagal memproses pesan {MessageId}", messageId);
            result = new HandleResult(HandleOutcome.Failed, MaxAttempts);
        }

        if (result.Outcome != HandleOutcome.Failed)
        {
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
        }
        else if (result.Attempts < MaxAttempts)
        {
            await Task.Delay(RetryDelay, ct);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, ct);
        }
        else
        {
            logger.LogError("Pesan {MessageId} dipindah ke {Queue} setelah {Attempts} percobaan", messageId, DeadLetterQueue, result.Attempts);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, ct);
        }
    }
}
