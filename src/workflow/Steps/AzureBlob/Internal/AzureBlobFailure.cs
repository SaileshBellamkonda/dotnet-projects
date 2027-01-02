// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure;

namespace GoldBull.Workflow.Steps.AzureBlob.Internal;

/// <summary>Turns what a call to an account threw into a failure that holds no secret of the connection.</summary>
/// <remarks>
/// An account can repeat what it was sent, and the messages of the client quote its answers. So such text loses the secrets before it is cut, and
/// the exception is never kept as inner exception.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class AzureBlobFailure
{
	private const string REDACTED = "***";
	private const int MAX_LENGTH = 2_048;

	/// <summary>Creates the failure of a step.</summary>
	/// <param name="exception">What was thrown.</param>
	/// <param name="redactor">Redacts the secrets of the connection.</param>
	/// <param name="connection">The connection, or <see langword="null"/> when none was found.</param>
	/// <param name="prefix">What failed, which starts the message.</param>
	/// <param name="secretForms">The connection string and the keys in it.</param>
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
			RequestFailedException { Status: > 0 } answer => Failure(
				$"{prefix}: the account answered {answer.Status}. {await RedactedAsync($"{answer.ErrorCode} {answer.Message}").ConfigureAwait(false)}"),
			OperationCanceledException or TimeoutException => Failure($"{prefix}: the account did not answer in time."),
			// The client gathers the failures of its attempts when the account cannot be reached
			RequestFailedException or AggregateException or HttpRequestException or IOException or UnauthorizedAccessException
				or InvalidOperationException or NotSupportedException or ArgumentException =>
				Failure($"{prefix}: {await RedactedAsync(exception.Message).ConfigureAwait(false)}"),
			// Anything else comes from parsing what the account sent, and its message can quote that
			_ => Failure($"{prefix} with {exception.GetType().Name}."),
		};
	}

	// The message is one line, so that an answer cannot add lines to a log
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
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Without the redaction the text of the account is not used.")]
	private static async Task<string> RedactAsync(
		string text, IConnectionRedactor redactor, ConnectionDefinition? connection, IReadOnlyList<string> secretForms)
	{
		// The longest first, so that no form is left half taken out
		foreach (string secret in secretForms.OrderByDescending(static form => form.Length))
		{
			text = text.Replace(secret, REDACTED, StringComparison.Ordinal);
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
			return "The answer of the account is left out, because the secrets of the connection cannot be read.";
		}
	}
}
