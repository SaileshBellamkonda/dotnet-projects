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
	private const int MAX_FAILURE_TEXT = 500;

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc />
	public Task<HttpResultV1> SendV1Async(HttpSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Http/Send", "http_send", () => SendAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	private async Task<HttpResultV1> SendAsync(HttpSendRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		HttpRequestFactory.CheckLimits(request.Timeout, request.MaxResponseBytes, request.IdempotencyKey);
		HttpMethod method = HttpRequestFactory.ReadMethod(request.Method);

		(ConnectionDefinition connection, HttpClient client, Uri address) =
			await ConnectAsync(request.Connection, HttpRequestFactory.PathAndQuery(request.Path, request.Query), stepName, cancellationToken).ConfigureAwait(false);

		using HttpRequestMessage message = HttpRequestFactory.Create(method, address, request, options);
		return await ExchangeAsync("Http/Send", client, connection, message, request.FailOnError, cancellationToken).ConfigureAwait(false);
	}

	// The step name is what a connection admits or refuses, so it goes to the definition and to the client
	private async Task<(ConnectionDefinition Connection, HttpClient Client, Uri Address)> ConnectAsync(
		string name, string pathAndQuery, string? stepName, CancellationToken cancellationToken)
	{
		ConnectionDefinition connection = await source.GetForStepAsync(name, stepName, cancellationToken).ConfigureAwait(false);
		HttpClient client = await clients.GetClientAsync(connection.Name, stepName, cancellationToken).ConfigureAwait(false);
		return (connection, client, ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, pathAndQuery));
	}

	private Task<HttpResultV1> ExchangeAsync(
		string step, HttpClient client, ConnectionDefinition connection, HttpRequestMessage message, bool failOnError, CancellationToken cancellationToken)
		=> AnswerAsync(
			step, client, connection, message, failOnError, readErrorBody: false,
			(response, body, redaction) => HttpResultReader.Read(response, body, connection, redaction), cancellationToken);

	// Sends a request whose answer is kept in the history, so it is taken into memory up to the inline limit.
	// With readErrorBody the body of an error answer is read too, except of a refused login
	private async Task<TResult> AnswerAsync<TResult>(
		string step,
		HttpClient client,
		ConnectionDefinition connection,
		HttpRequestMessage message,
		bool failOnError,
		bool readErrorBody,
		Func<HttpResponseMessage, byte[], IConnectionRedaction, TResult> read,
		CancellationToken cancellationToken)
	{
		try
		{
			using HttpResponseMessage response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
			bool failed = failOnError && !response.IsSuccessStatusCode;
			if (failed && (!readErrorBody || (int)response.StatusCode is 401 or 403))
			{
				throw ErrorAnswer(connection, response);
			}

			byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			if (body.Length > options.MaxInlineBytes)
			{
				// Failed whole, not cut: a cut could keep half of a secret that the redaction would no longer find.
				throw failed
					? ErrorAnswer(connection, response)
					: new ConnectionException(connection.Name, ConnectionFailureReason.ResponseTooLarge) { StatusCode = (int)response.StatusCode };
			}

			IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
			return read(response, body, redaction);
		}
		catch (Exception exception) when (IsTransportFailure(exception))
		{
			throw await UnreachableAsync(step, connection, message, exception, cancellationToken).ConfigureAwait(false);
		}
	}

	// The status only: what the service says may quote what it was sent.
	private static ConnectionException ErrorAnswer(ConnectionDefinition connection, HttpResponseMessage response)
	{
		int status = (int)response.StatusCode;
		ConnectionFailureReason reason = status is 401 or 403 ? ConnectionFailureReason.Unauthorized : ConnectionFailureReason.Rejected;
		return new ConnectionException(connection.Name, reason) { StatusCode = status };
	}

	private static bool IsTransportFailure(Exception exception) => exception is HttpRequestException or IOException or InvalidDataException;

	// The exception of the client is not kept: its message can quote the service.
	private async Task<ConnectionException> UnreachableAsync(
		string step, ConnectionDefinition connection, HttpRequestMessage message, Exception exception, CancellationToken cancellationToken)
	{
		if (logger is not null)
		{
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
			string error = redaction.Redact(Messages(exception));
			if (step == "Http/Send")
			{
				LogFailedRequest(logger, connection.Name, error);
			}
			else
			{
				LogFailedTransfer(logger, step, connection.Name, error);
			}
		}

		return new ConnectionException(connection.Name, ConnectionFailureReason.Unreachable);
	}

	private async Task<TResult> RunAsync<TResult>(string step, string instrument, Func<Task<TResult>> run, CancellationToken cancellationToken)
	{
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>($"step.{instrument}.active");
		_meter.CreateCounter<long>($"step.{instrument}.runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>($"step.{instrument}.failures").Add(1);

			// A refusal of the step says what it may. The others are written here or by the connection and quote nothing of the
			// service; of any other only the type goes on.
			throw exception switch
			{
				StepFailureException refused => refused,
				ConnectionException or ArgumentException or ConfinedPathException or InvalidOperationException => new StepFailureException(exception.Message, exception),
				_ => Refused($"{step} failed with {exception.GetType().Name}."),
			};
		}
		finally
		{
			active.Add(-1);
		}
	}

	private static StepFailureException Refused(string message) => new(message, (FailureDetails?)null);

	// Text of a service in a failure is kept short. It is redacted before it comes here
	private static string Cut(string text)
	{
		if (text.Length <= MAX_FAILURE_TEXT)
		{
			return text;
		}

		int length = char.IsHighSurrogate(text[MAX_FAILURE_TEXT - 1]) ? MAX_FAILURE_TEXT - 1 : MAX_FAILURE_TEXT;
		return text[..length] + "...";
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

	[LoggerMessage(EventId = 1702, Level = LogLevel.Warning, Message = "{Step} through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedTransfer(ILogger logger, string step, string connection, string error);
}
