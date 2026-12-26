// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Http.Internal;

/// <summary>Runs the steps of <see cref="IHttpSteps"/>.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what a service sent.</param>
/// <param name="options">The limits of the steps.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed partial class HttpSteps(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	HttpStepOptions options,
	ILogger<HttpSteps>? logger,
	IMeterFactory? meterFactory = null) : IHttpSteps
{
	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc />
	public async Task<HttpResultV1> SendV1Async(HttpSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>("step.http_send.active");
		_meter.CreateCounter<long>("step.http_send.runs").Add(1);
		active.Add(1);
		try
		{
			return await RunAsync(request, context?.StepName, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>("step.http_send.failures").Add(1);

			// These are written here or by the connection and quote nothing of the service; of any other only the type goes on.
			throw exception is ConnectionException or ArgumentException or ConfinedPathException or InvalidOperationException
				? new StepFailureException(exception.Message, exception)
				: new StepFailureException($"Http/Send failed with {exception.GetType().Name}.", (FailureDetails?)null);
		}
		finally
		{
			active.Add(-1);
		}
	}

	private async Task<HttpResultV1> RunAsync(HttpSendRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		HttpRequestFactory.CheckLimits(request);
		HttpMethod method = HttpRequestFactory.ReadMethod(request.Method);

		ConnectionDefinition connection = await source.GetForStepAsync(request.Connection, stepName, cancellationToken).ConfigureAwait(false);
		HttpClient client = await clients.GetClientAsync(connection.Name, stepName, cancellationToken).ConfigureAwait(false);
		Uri address = ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, HttpRequestFactory.PathAndQuery(request));

		using HttpRequestMessage message = HttpRequestFactory.Create(method, address, request, options);
		try
		{
			using HttpResponseMessage response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
			int status = (int)response.StatusCode;
			if (request.FailOnError && !response.IsSuccessStatusCode)
			{
				// The status only: what the service says may quote what it was sent.
				ConnectionFailureReason reason = status is 401 or 403 ? ConnectionFailureReason.Unauthorized : ConnectionFailureReason.Rejected;
				throw new ConnectionException(connection.Name, reason) { StatusCode = status };
			}

			byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			if (body.Length > options.MaxInlineBytes)
			{
				// Failed whole, not cut: a cut could keep half of a secret that the redaction would no longer find.
				throw new ConnectionException(connection.Name, ConnectionFailureReason.ResponseTooLarge) { StatusCode = status };
			}

			IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
			return HttpResultReader.Read(response, body, connection, redaction);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException)
		{
			if (logger is not null)
			{
				IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
				LogFailedRequest(logger, connection.Name, redaction.Redact(Messages(exception)));
			}

			// The exception of the client is not kept: its message can quote the service.
			throw new ConnectionException(connection.Name, ConnectionFailureReason.Unreachable);
		}
	}

	private static string Messages(Exception exception)
	{
		StringBuilder text = new(exception.Message);
		for (Exception? inner = exception.InnerException; inner is not null; inner = inner.InnerException)
		{
			_ = text.Append(' ').Append(inner.Message);
		}

		return text.ToString();
	}

	[LoggerMessage(EventId = 1701, Level = LogLevel.Warning, Message = "Http/Send through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedRequest(ILogger logger, string connection, string error);
}
