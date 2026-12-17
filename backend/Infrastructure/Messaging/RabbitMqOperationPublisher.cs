using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using InfrastructureControlCenter.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace InfrastructureControlCenter.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 5672;
    public string Username { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string QueueName { get; set; } = "icc.operations";
}

/// <summary>
/// Publicador de operaciones hacia RabbitMQ con canal interno de respaldo para entornos sin broker (ej. pruebas o Render free).
/// </summary>
public sealed class RabbitMqOperationPublisher(
    IConfiguration configuration,
    ILogger<RabbitMqOperationPublisher> logger) : IOperationQueuePublisher
{
    private readonly Channel<Guid> _fallbackChannel = Channel.CreateUnbounded<Guid>();

    public ChannelReader<Guid> FallbackReader => _fallbackChannel.Reader;

    public async Task PublishOperationAsync(Guid operationId, CancellationToken ct = default)
    {
        var host = configuration["RabbitMQ:Host"];
        if (!string.IsNullOrWhiteSpace(host))
        {
            try
            {
                var factory = new ConnectionFactory
                {
                    HostName = host,
                    Port = int.TryParse(configuration["RabbitMQ:Port"], out var p) ? p : 5672,
                    UserName = configuration["RabbitMQ:Username"] ?? "guest",
                    Password = configuration["RabbitMQ:Password"] ?? "guest"
                };

                using var connection = factory.CreateConnection();
                using var channel = connection.CreateModel();
                var queueName = configuration["RabbitMQ:QueueName"] ?? "icc.operations";
                channel.QueueDeclare(queue: queueName, durable: true, exclusive: false, autoDelete: false, arguments: null);

                var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { operationId }));
                var props = channel.CreateBasicProperties();
                props.Persistent = true;

                channel.BasicPublish(exchange: "", routingKey: queueName, basicProperties: props, body: body);
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "RabbitMQ no disponible en {Host}; usando cola interna de respaldo.", host);
            }
        }

        await _fallbackChannel.Writer.WriteAsync(operationId, ct);
    }
}
