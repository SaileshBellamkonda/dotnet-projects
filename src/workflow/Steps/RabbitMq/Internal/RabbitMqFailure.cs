// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Authentication;

using RabbitMQ.Client.Exceptions;

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>Turns what a publish or a consumer threw into a failure that holds no secret of the connection.</summary>
/// <remarks>
/// A broker can repeat what it was sent, and the messages of the client quote its replies. So such text loses the secrets before it is cut, and
/// the exception is never kept as inner exception.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class RabbitMqFailure
{
	private const string REDACTED = "***";
	private const int MAX_LENGTH = 2_048;

	/// <summary>Creates the failure of a publish or of a consumer.</summary>
	/// <param name="exception">What was thrown.</param>
	/// <param name="redactor">Redacts the secrets of the connection.</param>
	/// <param name="connection">The connection, or <see langword="null"/> when none was found.</param>
	/// <param name="prefix">What failed, which starts the message.</param>
	/// <param name="secretForms">The secrets the broker was sent.</param>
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
			PublishReturnException returned => Failure(
				$"{prefix}: the broker could not route the message. {returned.ReplyCode} {await RedactedAsync(returned.ReplyText).ConfigureAwait(false)}"),
			PublishException => Failure($"{prefix}: the broker did not accept the message."),
			BrokerUnreachableException unreachable => Failure($"{prefix}: {await UnreachableAsync(unreachable, RedactedAsync).ConfigureAwait(false)}"),
			OperationCanceledException or TimeoutException => Failure($"{prefix}: the broker did not answer in time."),
			RabbitMQClientException or IOException or InvalidOperationException or NotSupportedException or ArgumentException =>
				Failure($"{prefix}: {await RedactedAsync(exception.Message).ConfigureAwait(false)}"),
			// Anything else comes from parsing what the broker sent, and its message can quote that
			_ => Failure($"{prefix} with {exception.GetType().Name}."),
		};
	}

	/// <summary>Says whether the broker refused the user name or the password.</summary>
	/// <param name="exception">What opening a connection threw.</param>
	/// <returns><see langword="true"/> when it did.</returns>
	public static bool IsSignInRefusal(Exception exception)
		=> Causes(exception).Any(static cause => cause is AuthenticationFailureException or PossibleAuthenticationFailureException);

	// The client names every endpoint it tried, so only the kind of the cause and what the broker replied go on
	// No cancellation token: what was thrown is redacted also when the step or the host was cancelled.
	private static async Task<string> UnreachableAsync(Exception exception, Func<string, Task<string>> redact)
	{
		if (IsSignInRefusal(exception))
		{
			return "the broker refused the sign-in.";
		}

		if (Causes(exception).Any(static cause => cause is AuthenticationException))
		{
			return "no TLS connection could be established: the certificate of the broker has to be trusted by the system and name the host.";
		}

		OperationInterruptedException? reply = Causes(exception).OfType<OperationInterruptedException>().FirstOrDefault();
		return reply?.ShutdownReason is { } reason
			? $"the broker could not be reached. {reason.ReplyCode} {await redact(reason.ReplyText).ConfigureAwait(false)}"
			: "the broker could not be reached.";
	}

	private static IEnumerable<Exception> Causes(Exception exception)
	{
		Queue<Exception> pending = new([exception]);
		while (pending.TryDequeue(out Exception? current))
		{
			yield return current;
			IEnumerable<Exception?> inner = current is AggregateException several ? several.InnerExceptions.AsEnumerable<Exception?>() : [current.InnerException];
			foreach (Exception cause in inner.OfType<Exception>())
			{
				pending.Enqueue(cause);
			}
		}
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
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Without the redaction the text of the broker is not used.")]
	private static async Task<string> RedactAsync(
		string text, IConnectionRedactor redactor, ConnectionDefinition? connection, IReadOnlyList<string> secretForms)
	{
		// The longest first, so that no form is left half taken out. Letter case is ignored, as a broker can write a host name in either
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
			return "The reply of the broker is left out, because the secrets of the connection cannot be read.";
		}
	}
}
