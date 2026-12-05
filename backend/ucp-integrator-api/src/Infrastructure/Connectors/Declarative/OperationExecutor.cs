using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Auth;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Mapping;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Requests;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative;

internal sealed partial class OperationExecutor(
    IHttpClientFactory http,
    RequestBuilder requests,
    RequestAuthenticator authenticator,
    ResponseMapper mapper,
    ErrorRuleMatcher errors,
    IOptions<OutboundOptions> options,
    ILogger<OperationExecutor> logger) : IOperationExecutor
{
    private static readonly string[] TracedResponseHeaders = ["content-type", "location", "retry-after", "x-request-id"];

    public async Task<OperationExecution> ExecuteAsync(
        ConnectorDefinition definition, string operationKey, JsonObject input, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        OperationExecution Finish(OperationFailure? failure, JsonNode? output = null, HttpExchange? exchange = null) =>
            new(failure is null ? output : null, failure, exchange, stopwatch.Elapsed);

        if (!definition.Operations.TryGetValue(operationKey, out var operation))
        {
            return Finish(new(FailureStage.Configuration, "Operation.NotDefined", $"The connector does not define {operationKey}."));
        }

        var scope = TemplateScope.Empty
            .With("input", ScriptValues.From(input))
            .With("vars", ScriptValues.ObjectFrom(definition.Variables));

        var prepared = requests.Build(definition, operationKey, operation, scope, cancellationToken);
        if (prepared.IsFailure)
        {
            return Finish(new(FailureStage.Request, prepared.Error.Code, prepared.Error.Message));
        }

        var redactor = new SecretRedactor();
        using var request = ToMessage(prepared.Value);
        var authenticated = await authenticator.ApplyAsync(request, prepared.Value, definition, redactor, cancellationToken);
        if (authenticated.IsFailure)
        {
            var stage = authenticated.Error.Code == RequestAuthenticator.MissingSecretCode ? FailureStage.Configuration : FailureStage.Transport;
            return Finish(new(stage, authenticated.Error.Code, authenticated.Error.Message), exchange: new(Trace(request, prepared.Value, redactor), null));
        }

        var requestTrace = Trace(request, prepared.Value, redactor);
        var timeout = TimeSpan.FromSeconds(operation.TimeoutSeconds ?? definition.TimeoutSeconds);
        var received = await SendAsync(request, timeout, cancellationToken);
        if (received.IsFailure)
        {
            LogTransportFailure(logger, operationKey, request.RequestUri!.Host, received.Error.Message);
            return Finish(new(FailureStage.Transport, received.Error.Code, received.Error.Message), exchange: new(requestTrace, null));
        }

        var (status, headers, bodyText) = received.Value;
        var exchange = new HttpExchange(requestTrace, TraceResponse(status, headers, bodyText, redactor));

        JsonNode? body = null;
        var bodyIsJson = true;
        if (!string.IsNullOrWhiteSpace(bodyText))
        {
            try
            {
                body = JsonNode.Parse(bodyText);
            }
            catch (JsonException)
            {
                bodyIsJson = false;
            }
        }

        scope = scope.With("root", ScriptValues.From(body)).With("headers", ScriptValues.ObjectFrom(headers));
        var failure = errors.Match(operation.Errors, status, body, scope, cancellationToken);
        if (failure.IsFailure)
        {
            return Finish(new(FailureStage.Mapping, failure.Error.Code, $"At /operations/{operationKey}/errors: {failure.Error.Message}"), exchange: exchange);
        }

        if (failure.Value is { } platformFailure)
        {
            return Finish(platformFailure, exchange: exchange);
        }

        if (!bodyIsJson)
        {
            return Finish(new(FailureStage.Mapping, ResponseMapper.ErrorCode, "The platform's response is not JSON."), exchange: exchange);
        }

        var mapped = mapper.Map(operation.Response, body, scope, $"/operations/{operationKey}/response", cancellationToken);
        return mapped.IsSuccess
            ? Finish(null, mapped.Value, exchange)
            : Finish(new(FailureStage.Mapping, mapped.Error.Code, mapped.Error.Message), exchange: exchange);
    }

    private async Task<Result<(int Status, IReadOnlyDictionary<string, string> Headers, string Body)>> SendAsync(
        HttpRequestMessage request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            using var response = await http.CreateClient(ConnectorHttp.ClientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            var body = await ReadCappedAsync(response.Content, deadline.Token);
            return body is null
                ? Error.Failure("Transport.ResponseTooLarge", $"The response is larger than {options.Value.MaxResponseBytes} bytes.")
                : ((int)response.StatusCode, HeadersOf(response), body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error.Failure("Transport.Timeout", $"The platform did not answer within {timeout.TotalSeconds:0} seconds.");
        }
        catch (HttpRequestException exception)
        {
            return Error.Failure("Transport.Failed", exception.Message);
        }
    }

    /// <summary>The response's headers by lower-case name, as templates see them under <c>headers</c> (a Cart-Token, a Location).</summary>
    private static Dictionary<string, string> HeadersOf(HttpResponseMessage response) =>
        response.Headers.Concat(response.Content.Headers)
            .GroupBy(h => h.Key.ToLowerInvariant(), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.SelectMany(h => h.Value)), StringComparer.Ordinal);

    private async Task<string?> ReadCappedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        var limit = options.Value.MaxResponseBytes;
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static HttpRequestMessage ToMessage(PreparedRequest prepared)
    {
        var message = new HttpRequestMessage(prepared.Method, prepared.Url);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        foreach (var (name, value) in prepared.Headers)
        {
            message.Headers.Remove(name);
            message.Headers.TryAddWithoutValidation(name, value);
        }

        if (prepared.Body is not null)
        {
            message.Content = new StringContent(prepared.Body, Encoding.UTF8, "application/json");
        }

        return message;
    }

    private static HttpRequestRecord Trace(HttpRequestMessage request, PreparedRequest prepared, SecretRedactor redactor)
    {
        var headers = request.Headers
            .ToDictionary(
                h => h.Key,
                h => h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase) ? SecretRedactor.Mask : redactor.Redact(string.Join(", ", h.Value)),
                StringComparer.OrdinalIgnoreCase);
        return new(request.Method.Method, redactor.Redact(request.RequestUri!.ToString()), headers, prepared.Body is null ? null : redactor.Redact(prepared.Body));
    }

    private HttpResponseRecord TraceResponse(int status, IReadOnlyDictionary<string, string> headers, string body, SecretRedactor redactor)
    {
        var kept = headers
            .Where(h => TracedResponseHeaders.Contains(h.Key, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(h => h.Key, h => h.Value, StringComparer.OrdinalIgnoreCase);
        var limit = options.Value.TraceBodyBytes;
        var truncated = body.Length > limit;
        return new(status, kept, redactor.Redact(truncated ? body[..limit] : body), truncated);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Connector operation {Operation} could not reach {Host}: {Reason}")]
    private static partial void LogTransportFailure(ILogger logger, string operation, string host, string reason);
}
