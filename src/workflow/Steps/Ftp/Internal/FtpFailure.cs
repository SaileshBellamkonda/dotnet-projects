// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Authentication;

using FluentFTP.Exceptions;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>Turns what a step threw into a failure that holds no secret of the sign-in.</summary>
/// <remarks>
/// A server can repeat in a reply what it was sent to sign in, and the message of what FluentFTP throws quotes replies. So that message loses
/// the secrets before it is cut, and the exception is never kept as inner exception.
/// </remarks>
internal static class FtpFailure
{
	private const string REDACTED = "***";
	private const int MAX_LENGTH = 2_048;

	/// <summary>Creates the failure of a step.</summary>
	/// <param name="exception">What the step threw.</param>
	/// <param name="redactor">Redacts the secrets of the connection.</param>
	/// <param name="connection">The connection, or <see langword="null"/> when none was found.</param>
	/// <param name="secretForms">The forms in which the server was sent the secrets.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the failure.</returns>
	public static async Task<StepFailureException> CreateAsync(
		Exception exception, IConnectionRedactor redactor, ConnectionDefinition? connection, IReadOnlyList<string> secretForms)
		=> exception switch
		{
			// Written by this library, which quotes what the request named and no reply
			StepFailureException failure => failure,
			ConnectionException or FtpReplyLimitException => Failure(exception.Message),
			OperationCanceledException or TimeoutException => Failure("The server did not answer in time."),
			AuthenticationException => Failure(
				"No TLS connection could be established: the certificate of the server has to have the CertificateThumbprint of the connection, "
				+ "or, where the connection sets none, be trusted by the system and name the host."),
			FtpSecurityNotAvailableException => Failure("The server does not offer TLS, so nothing was sent to sign in."),
			// The system names the server and the address it resolved to, which can come from a secret, so only the code goes on
			SocketException socket => Failure($"The server could not be reached: {socket.SocketErrorCode}."),
			// The message holds the code and the text of the reply
			FtpCommandException command => Failure(await RedactAsync(
				$"The server refused. {command.Message}", redactor, connection, secretForms).ConfigureAwait(false)),
			FtpException or IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or ArgumentException =>
				Failure(await RedactAsync(exception.Message, redactor, connection, secretForms).ConfigureAwait(false)),
			// Anything else comes from parsing what the server sent, and its message can quote that
			_ => Failure($"The Ftp step failed with {exception.GetType().Name}."),
		};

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

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Without the redaction the text of the server is not used.")]
	private static async Task<string> RedactAsync(
		string text, IConnectionRedactor redactor, ConnectionDefinition? connection, IReadOnlyList<string> secretForms)
	{
		// The longest first, so that no form is left half taken out. Letter case is ignored, as a server can write a host name in either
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
			return "The Ftp step failed. The reply of the server is left out, because the secrets of the connection cannot be read.";
		}
	}
}
