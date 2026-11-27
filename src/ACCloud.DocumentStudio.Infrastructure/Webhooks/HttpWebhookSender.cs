using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using ACCloud.DocumentStudio.Application.Jobs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Infrastructure.Webhooks;

/// <summary>
/// POST JSON con reintentos. Cualquier 2xx cuenta como entregado. Si hay
/// Webhooks:SigningKey, se firma "{timestamp}.{cuerpo}" con HMAC-SHA256.
/// </summary>
public sealed class HttpWebhookSender : IWebhookSender
{
    public const string HttpClientName = "webhooks";
    public const string EventHeader = "X-DocumentStudio-Event";
    public const string DeliveryHeader = "X-DocumentStudio-Delivery";
    public const string TimestampHeader = "X-DocumentStudio-Timestamp";
    public const string SignatureHeader = "X-DocumentStudio-Signature";

    private readonly IHttpClientFactory _clients;
    private readonly TimeProvider _clock;
    private readonly WebhookOptions _options;
    private readonly ILogger<HttpWebhookSender> _logger;

    public HttpWebhookSender(
        IHttpClientFactory clients,
        TimeProvider clock,
        IOptions<WebhookOptions> options,
        ILogger<HttpWebhookSender> logger)
    {
        _clients = clients;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<WebhookDeliveryResult> SendAsync(
        string url,
        string eventName,
        string jsonBody,
        CancellationToken cancellationToken = default)
    {
        var maxAttempts = Math.Clamp(_options.MaxAttempts, 1, 10);
        var deliveryId = Guid.NewGuid().ToString("N");
        string? lastError = null;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (attempt > 1)
            {
                await Task.Delay(RetryDelay(attempt), _clock, cancellationToken);
            }

            try
            {
                using var request = BuildRequest(url, eventName, deliveryId, jsonBody);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 1, 60)));

                using var response = await _clients.CreateClient(HttpClientName)
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

                if (response.IsSuccessStatusCode)
                {
                    return new WebhookDeliveryResult(true, attempt, null);
                }

                lastError = $"El receptor respondió {(int)response.StatusCode} {response.ReasonPhrase}.";

                // Redirecciones (no se siguen) y 4xx (salvo 408 y 429) no se arreglan reintentando.
                if ((int)response.StatusCode is >= 300 and < 500 and not 408 and not 429)
                {
                    return new WebhookDeliveryResult(false, attempt, lastError);
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                lastError = $"Sin respuesta en {_options.TimeoutSeconds} s.";
            }
            catch (HttpRequestException ex)
            {
                lastError = ex.InnerException is { } inner ? $"{ex.Message} {inner.Message}" : ex.Message;
            }

            _logger.LogInformation("Webhook {DeliveryId}, intento {Attempt}/{Max} falló: {Error}", deliveryId, attempt, maxAttempts, lastError);
        }

        return new WebhookDeliveryResult(false, maxAttempts, lastError);
    }

    /// <summary>Calcula la firma que el receptor debe comparar.</summary>
    public static string Sign(string key, string timestamp, string body)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes($"{timestamp}.{body}"));

        return "sha256=" + Convert.ToHexStringLower(hash);
    }

    private HttpRequestMessage BuildRequest(string url, string eventName, string deliveryId, string body)
    {
        var timestamp = _clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("ACCloud-DocumentStudio", "1.0"));
        request.Headers.Add(EventHeader, eventName);
        request.Headers.Add(DeliveryHeader, deliveryId);
        request.Headers.Add(TimestampHeader, timestamp);

        if (!string.IsNullOrEmpty(_options.SigningKey))
        {
            request.Headers.Add(SignatureHeader, Sign(_options.SigningKey, timestamp, body));
        }

        return request;
    }

    private TimeSpan RetryDelay(int attempt)
    {
        var delays = _options.RetryDelaysSeconds is { Length: > 0 } configured ? configured : [5];
        var seconds = delays[Math.Min(attempt - 2, delays.Length - 1)];

        return TimeSpan.FromSeconds(Math.Clamp(seconds, 0, 600));
    }
}
