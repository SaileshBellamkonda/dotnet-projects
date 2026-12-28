// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Turns what a mail library threw into a failure that does not hold the password of <see cref="SmtpSettings.Credential"/>.</summary>
/// <remarks>
/// A server can repeat in a reply what it was sent to sign in. The password is taken out as it is and in the Base64 forms of the
/// <c>LOGIN</c> and <c>PLAIN</c> mechanisms; an exception that holds any of them is not kept as inner exception.
/// </remarks>
internal static class EmailSendFailure
{
	private const string REDACTED = "***";

	/// <summary>Creates the failure of a send.</summary>
	/// <param name="exception">What the send threw.</param>
	/// <param name="credential">The credential of the settings, or <see langword="null"/>.</param>
	/// <returns><paramref name="exception"/> itself when it is a step failure already, otherwise a new failure.</returns>
	public static StepFailureException Create(Exception exception, NetworkCredential? credential)
	{
		if (exception is StepFailureException failure)
		{
			return failure;
		}

		string message = exception.Message;
		string details = exception.ToString();
		bool repeated = false;
		foreach (string secret in Forms(credential))
		{
			repeated |= details.Contains(secret, StringComparison.Ordinal);
			message = message.Replace(secret, REDACTED, StringComparison.Ordinal);
		}

		return repeated ? new StepFailureException(message, (FailureDetails?)null) : new StepFailureException(message, exception);
	}

	private static string[] Forms(NetworkCredential? credential)
		=> credential?.Password is not { Length: > 0 } password
			? []
			:
			[
				password,
				Convert.ToBase64String(Encoding.UTF8.GetBytes(password)),
				Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0{credential.UserName}\0{password}")),
			];
}
