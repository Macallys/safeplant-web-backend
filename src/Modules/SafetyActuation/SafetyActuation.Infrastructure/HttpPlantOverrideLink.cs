using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SafetyActuation.Domain.Services;
using SharedKernel.Application;

namespace SafetyActuation.Infrastructure;

public sealed class HttpPlantOverrideLink : IPlantOverrideLink
{
    public const string HttpClientName = "plant-override";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string? _url;
    private readonly string _plantKey;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<HttpPlantOverrideLink> _logger;

    public HttpPlantOverrideLink(
        string? url,
        string plantKey,
        IHttpClientFactory http,
        ILogger<HttpPlantOverrideLink> logger)
    {
        _url = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        _plantKey = plantKey;
        _http = http;
        _logger = logger;
    }

    public Task SendAsync(
        Guid areaId,
        string actuatorType,
        string runState,
        CancellationToken cancellationToken) =>
        PostAsync("/internal/v1/overrides", new { areaId, actuatorType, runState }, cancellationToken);

    public Task ReleaseAsync(Guid areaId, string actuatorType, CancellationToken cancellationToken) =>
        PostAsync("/internal/v1/overrides/release", new { areaId, actuatorType }, cancellationToken);

    private async Task PostAsync(string path, object body, CancellationToken cancellationToken)
    {
        if (_url is null || string.IsNullOrEmpty(_plantKey))
        {
            throw new AppException("edge_unreachable", 503);
        }

        try
        {
            var http = _http.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                new Uri(new Uri(_url), path));
            request.Headers.TryAddWithoutValidation("X-Plant-Key", _plantKey);
            request.Content = JsonContent.Create(body, options: JsonOptions);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                return;
            }

            _logger.LogWarning(
                "Plant override was not accepted. Status {StatusCode}.",
                (int)response.StatusCode);
            throw new AppException("edge_unreachable", 503);
        }
        catch (AppException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Plant override could not reach the edge.");
            throw new AppException("edge_unreachable", 503);
        }
    }
}
