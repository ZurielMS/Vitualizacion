using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.Infrastructure.Monitoring;

public sealed record SmtpChannelConfig(
    string Host,
    int Port,
    bool UseSsl,
    string? Username,
    string? Password,
    string FromEmail,
    string ToEmail);

public sealed record TelegramChannelConfig(
    string BotToken,
    string ChatId);

public sealed class NotificationDispatcher(
    AppDbContext db,
    ISecretProtector secretProtector,
    HttpClient httpClient) : INotificationDispatcher
{
    public async Task DispatchAlertAsync(Guid organizationId, Alert alert, CancellationToken ct = default)
    {
        var channels = await db.NotificationChannels
            .Where(c => c.OrganizationId == organizationId && c.IsEnabled)
            .ToListAsync(ct);

        foreach (var channel in channels)
        {
            var subject = $"[ICC {alert.Severity}] {alert.RuleName}";
            var body = $"Severidad: {alert.Severity}\nRegla: {alert.RuleName}\nOrigen: {alert.Source}\nMensaje: {alert.Message}\nFecha UTC: {alert.CreatedAtUtc:O}";

            var (ok, recipient, err) = await SendInternalAsync(channel, null, subject, body, ct);
            db.NotificationHistory.Add(new NotificationHistory
            {
                NotificationChannelId = channel.Id,
                AlertId = alert.Id,
                Recipient = recipient,
                Subject = subject,
                Succeeded = ok,
                ErrorMessage = err,
                SentAtUtc = DateTime.UtcNow
            });
        }

        if (channels.Count > 0)
            await db.SaveChangesAsync(ct);
    }

    public async Task<(bool Succeeded, string Message)> SendTestAsync(
        NotificationChannel channel,
        string testRecipient,
        CancellationToken ct = default)
    {
        var subject = "[ICC] Prueba de canal de notificación";
        var body = $"Prueba enviada desde Infrastructure Control Center el {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC.";

        var (ok, recipient, err) = await SendInternalAsync(channel, testRecipient, subject, body, ct);
        db.NotificationHistory.Add(new NotificationHistory
        {
            NotificationChannelId = channel.Id,
            Recipient = recipient,
            Subject = subject,
            Succeeded = ok,
            ErrorMessage = err,
            SentAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        return ok ? (true, $"Notificación enviada a {recipient}.") : (false, err ?? "Error al enviar notificación.");
    }

    private async Task<(bool Ok, string Recipient, string? Error)> SendInternalAsync(
        NotificationChannel channel,
        string? overrideRecipient,
        string subject,
        string body,
        CancellationToken ct)
    {
        try
        {
            var rawJson = secretProtector.Unprotect(channel.EncryptedConfigurationJson);
            if (string.Equals(channel.ChannelType, "Email", StringComparison.OrdinalIgnoreCase))
            {
                var cfg = JsonSerializer.Deserialize<SmtpChannelConfig>(rawJson)
                          ?? throw new InvalidOperationException("Configuración SMTP inválida.");
                var to = string.IsNullOrWhiteSpace(overrideRecipient) ? cfg.ToEmail : overrideRecipient;

                using var client = new SmtpClient(cfg.Host, cfg.Port)
                {
                    EnableSsl = cfg.UseSsl,
                    Timeout = 10000
                };
                if (!string.IsNullOrWhiteSpace(cfg.Username))
                    client.Credentials = new NetworkCredential(cfg.Username, cfg.Password);

                using var msg = new MailMessage(cfg.FromEmail, to, subject, body);
                await client.SendMailAsync(msg, ct);
                return (true, to, null);
            }

            if (string.Equals(channel.ChannelType, "Telegram", StringComparison.OrdinalIgnoreCase))
            {
                var cfg = JsonSerializer.Deserialize<TelegramChannelConfig>(rawJson)
                          ?? throw new InvalidOperationException("Configuración Telegram inválida.");
                var chatId = string.IsNullOrWhiteSpace(overrideRecipient) ? cfg.ChatId : overrideRecipient;
                var url = $"https://api.telegram.org/bot{cfg.BotToken}/sendMessage";
                var payload = JsonSerializer.Serialize(new
                {
                    chat_id = chatId,
                    text = $"{subject}\n\n{body}"
                });

                using var res = await httpClient.PostAsync(url, new StringContent(payload, Encoding.UTF8, "application/json"), ct);
                if (!res.IsSuccessStatusCode)
                {
                    var errBody = await res.Content.ReadAsStringAsync(ct);
                    return (false, chatId, $"Telegram API {(int)res.StatusCode}: {errBody}");
                }
                return (true, chatId, null);
            }

            return (false, "N/A", $"Tipo de canal no soportado: {channel.ChannelType}");
        }
        catch (Exception ex)
        {
            return (false, overrideRecipient ?? channel.Name, ex.Message);
        }
    }
}
