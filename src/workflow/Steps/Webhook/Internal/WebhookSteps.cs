// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Webhook.Internal;

/// <summary>Runs the steps of <see cref="IWebhookSteps"/>.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what a service sent.</param>
/// <param name="secrets">Reads the signing secret of a connection.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed partial class WebhookSteps(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	IConnectionSecrets secrets,
	ILogger<WebhookSteps>? logger = null,
	IMeterFactory? meterFactory = null) : IWebhookSteps
{
	private const string SIGNING_SECRET_SETTING = "SigningSecret";

	private const string IDEMPOTENT_RECEIVER_SETTING = "IdempotentReceiver";

	// The redactor covers referenced values only
	private const string SECRET_REFERENCE_PREFIX = "secret:";

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc />
	public async Task<WebhookSendResultV1> SendV1Async(WebhookSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>("step.webhook_send.active");
		_meter.CreateCounter<long>("step.webhook_send.runs").Add(1);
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
			_meter.CreateCounter<long>("step.webhook_send.failures").Add(1);

			// These are written here or by the connection and quote nothing of the service; of any other only the type goes on.
			throw exception is ConnectionException or ArgumentException or InvalidOperationException
				? new StepFailureException(exception.Message, exception)
				: new StepFailureException($"Webhook/Send failed with {exception.GetType().Name}.", (FailureDetails?)null);
		}
		finally
		{
			active.Add(-1);
		}
	}

	private async Task<WebhookSendResultV1> RunAsync(WebhookSendRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		byte[] body = WebhookRequestFactory.Body(request);

		ConnectionDefinition connection = await source.GetForStepAsync(request.Connection, stepName, cancellationToken).ConfigureAwait(false);
		HttpClient client = await clients.GetClientAsync(connection.Name, stepName, cancellationToken).ConfigureAwait(false);
		Uri address = ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, request.Path);

		using HttpRequestMessage message = WebhookRequestFactory.Create(address, request, body);

		// With a key the connection may repeat the POST
		if (connection.GetBoolean(IDEMPOTENT_RECEIVER_SETTING))
		{
			message.Options.Set(ConnectionRequestOptions.IdempotencyKey, request.MessageId);
		}

		string? secret = request.Signing == WebhookSigning.None ? null : await ReadSigningSecretAsync(connection, cancellationToken).ConfigureAwait(false);
		WebhookRequestFactory.Sign(message, request, body, secret);

		try
		{
			// The body of the answer is not read: the result has the status only
			using HttpResponseMessage response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
			int status = (int)response.StatusCode;
			if (!response.IsSuccessStatusCode)
			{
				ConnectionFailureReason reason = status is 401 or 403 ? ConnectionFailureReason.Unauthorized : ConnectionFailureReason.Rejected;
				throw new ConnectionException(connection.Name, reason) { StatusCode = status };
			}

			return new WebhookSendResultV1(status, request.MessageId);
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

	private async Task<string> ReadSigningSecretAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		if (connection.GetOptional(SIGNING_SECRET_SETTING)?.StartsWith(SECRET_REFERENCE_PREFIX, StringComparison.Ordinal) != true)
		{
			throw new InvalidOperationException(
				$"The connection '{connection.Name}' needs a setting '{SIGNING_SECRET_SETTING}' that is a '{SECRET_REFERENCE_PREFIX}' reference.");
		}

		string? secret = await secrets.ReadAsync(connection, SIGNING_SECRET_SETTING, cancellationToken).ConfigureAwait(false);

		// Anyone can sign with an empty key
		return string.IsNullOrEmpty(secret) ? throw new ConnectionException(connection.Name, ConnectionFailureReason.SecretUnavailable) : secret;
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

	[LoggerMessage(EventId = 2001, Level = LogLevel.Warning, Message = "Webhook/Send through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedRequest(ILogger logger, string connection, string error);
}
