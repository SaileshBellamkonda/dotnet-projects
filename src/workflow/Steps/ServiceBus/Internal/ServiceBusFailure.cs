// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using Azure.Messaging.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>Turns what a send or a consumer threw into a failure that holds no secret of the connection.</summary>
/// <remarks>
/// A service can repeat what it was sent, and the messages of the client quote its replies. So such text loses the secrets before it is cut, and
/// the exception is never kept as inner exception.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class ServiceBusFailure
{
	private const string REDACTED = "***";
	private const int MAX_LENGTH = 2_048;

	/// <summary>Creates the failure of a send or of a consumer.</summary>
	/// <param name="exception">What was thrown.</param>
	/// <param name="redactor">Redacts the secrets of the connection.</param>
	/// <param name="connection">The connection, or <see langword="null"/> when none was found.</param>
	/// <param name="prefix">What failed, which starts the message.</param>
	/// <param name="secretForms">The secrets the service was sent.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the failure.</returns>
	// No cancellation token: what was thrown is redacted also when the step or the host was cancelled.
	public static async Task<StepFailureException> CreateAsync(
		Exception exception, IConnectionRedactor redactor, ConnectionDefinition? connection, string prefix, IReadOnlyList<string> secretForms)
	{
		if (exception is StepFailureException own)
		{
			return own;
		}

		if (exception is ConnectionException refused)
		{
			return Failure(refused.Message);
		}

		Task<string> RedactedAsync(string text) => RedactAsync(text, redactor, connection, secretForms);

		return exception switch
		{
			ServiceBusException { Reason: ServiceBusFailureReason.ServiceTimeout } or OperationCanceledException or TimeoutException =>
				Failure($"{prefix}: the service did not answer in time."),
			ServiceBusException { Reason: ServiceBusFailureReason.ServiceCommunicationProblem } or SocketException =>
				Failure($"{prefix}: the service could not be reached. {await RedactedAsync(exception.Message).ConfigureAwait(false)}"),
			ServiceBusException service => Failure($"{prefix}: {service.Reason}. {await RedactedAsync(service.Message).ConfigureAwait(false)}"),
			UnauthorizedAccessException => Failure($"{prefix}: the service refused the sign-in. {await RedactedAsync(exception.Message).ConfigureAwait(false)}"),
			IOException or InvalidOperationException or NotSupportedException or ArgumentException =>
				Failure($"{prefix}: {await RedactedAsync(exception.Message).ConfigureAwait(false)}"),
			// The message of anything else can quote what was sent
			_ => Failure($"{prefix} with {exception.GetType().Name}."),
		};
	}

	// The message is one line, so that a reply cannot add lines to a log
	private static StepFailureException Failure(string message)
	{
		string line = string.Create(message.Length, message, static (characters, text) =>
		{
			for (int index = 0; index < text.Length; index++)
			{
				characters[index] = char.IsControl(text[index]) ? ' ' : text[index];
			}
		});
		return new StepFailureException(line.Length <= MAX_LENGTH ? line : line[..MAX_LENGTH], failureDetails: null);
	}

	// No cancellation token: what was thrown is redacted also when the step or the host was cancelled.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Without the redaction the text of the service is not used.")]
	private static async Task<string> RedactAsync(
		string text, IConnectionRedactor redactor, ConnectionDefinition? connection, IReadOnlyList<string> secretForms)
	{
		// The longest first, so that no form is left half taken out. Letter case is ignored, as a service can write a host name in either
		foreach (string secret in secretForms.OrderByDescending(static form => form.Length))
		{
			text = text.Replace(secret, REDACTED, StringComparison.OrdinalIgnoreCase);
		}

		if (connection is null)
		{
			return text;
		}

		try
		{
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, sentRequest: null, CancellationToken.None).ConfigureAwait(false);
			return redaction.Redact(text);
		}
		catch (Exception)
		{
			return "The reply of the service is left out, because the secrets of the connection cannot be read.";
		}
	}
}
