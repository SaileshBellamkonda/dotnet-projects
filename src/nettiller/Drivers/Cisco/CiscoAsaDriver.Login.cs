// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <content>The <c>login</c> dialogue: how a session without an enable secret reaches privileged mode.</content>
internal sealed partial class CiscoAsaDriver
{
	/// <summary>Runs the <c>login</c> dialogue, which ends at the privileged prompt.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceAuthenticationException">The firewall asked for a user name and the session has none, it asked a question again after the answer, the dialogue ended at a prompt that is not the privileged one, or the privileged prompt did not appear within the reads the dialogue is given.</exception>
	/// <exception cref="DeviceReadTimeoutException">The firewall stayed silent for the whole time of a read.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The firewall sent more than the output limit of the session.</exception>
	/// <remarks>
	/// <para>The user name and the password are each typed once, and only to their question. A question that comes back after its answer is a refusal, because another try could lock the account; one that is drawn again at once is the same question and gets no second answer.</para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	private static async ValueTask RunLoginDialogueAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ReadPattern userName = Question(CiscoAsaPlatform.USER_NAME_QUESTION_PATTERN);
		ReadPattern password = Question(CiscoAsaPlatform.PASSWORD_QUESTION_PATTERN);

		// The quiet window makes a question that is drawn twice one question, which gets one answer.
		DriverRead exchange = new()
		{
			Patterns = [userName, password],
			EndsAtPrompt = true,
			Timeout = CiscoAsaPlatform.LoginReadTimeout,
			Settle = context.Descriptor.Timing.ModeCheckSettle,
		};

		await context.WriteLineAsync(CiscoAsaPlatform.LOGIN_COMMAND, cancellationToken).ConfigureAwait(false);
		if (context.VerifiesEcho)
		{
			// A prompt that was drawn late stands in front of the echo, and must not be taken for the end of the dialogue.
			DriverRead echo = EchoOf(CiscoAsaPlatform.LOGIN_COMMAND, CiscoAsaPlatform.LoginReadTimeout);
			RequireComplete(context, await context.ReadUntilAsync(echo, cancellationToken).ConfigureAwait(false));
		}

		bool userNameTyped = false;
		bool passwordTyped = false;
		for (int reads = 0; reads < CiscoAsaPlatform.LOGIN_MAX_READS; reads++)
		{
			DriverReadResult reply = await context.ReadUntilAsync(exchange, cancellationToken).ConfigureAwait(false);
			RequireComplete(context, reply);

			if (ReferenceEquals(reply.Matched, userName))
			{
				if (userNameTyped || passwordTyped)
				{
					break;
				}

				await TypeUserNameAsync(context, cancellationToken).ConfigureAwait(false);
				userNameTyped = true;
			}
			else if (ReferenceEquals(reply.Matched, password))
			{
				if (passwordTyped)
				{
					break;
				}

				await context.WriteSecretAsync(DriverSecret.Password, cancellationToken).ConfigureAwait(false);
				passwordTyped = true;
			}
			else if (reply.Text.AsSpan(reply.Text.LastIndexOf('\n') + 1).Contains(context.BasePrompt, StringComparison.Ordinal))
			{
				// A line of a notice can end like a prompt, so only a line that names the firewall is its prompt.
				if (IsPrivileged(context.Mode))
				{
					return;
				}

				break;
			}
		}

		throw new DeviceAuthenticationException(LOGIN_NOT_ACCEPTED_MESSAGE) { IsDeviceRefusal = true };

		static ReadPattern Question(string pattern) => new() { Pattern = pattern, Options = RegexOptions.Multiline, Role = ReadPatternRole.Expect };
	}

	private static async ValueTask TypeUserNameAsync(DriverContext context, CancellationToken cancellationToken)
	{
		// A line end at the end of the configured name would be a key of its own; without a name an empty line would be an attempt.
		string userName = context.Username?.TrimEnd('\r', '\n') ?? string.Empty;
		if (userName.Length == 0)
		{
			throw new DeviceAuthenticationException(MISSING_USER_NAME_MESSAGE);
		}

		await context.WriteLineAsync(userName, cancellationToken).ConfigureAwait(false);
	}
}
