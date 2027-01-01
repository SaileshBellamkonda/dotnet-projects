// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Answers the prompts of one SSH keyboard-interactive exchange: the first prompt gets the account password, any further prompt ends the attempt as an authentication failure.
/// </summary>
/// <remarks>
/// <para>
/// Keyboard-interactive is how most PAM-backed servers ask for the password, so the first prompt of the exchange is answered with it. The text of that prompt is deliberately not
/// matched: devices send an empty prompt, a localized one, or an unusual one. What the account password must never answer is everything that follows: <c>Current password:</c>,
/// <c>New password:</c> and <c>Retype new password:</c> of an expired account (a PAM stack that accepts an unchanged password would let the probe change the account password to itself), or a
/// one-time code (wrong codes count toward a multi-factor lockout). Any later prompt, in a later round or beside the first prompt of the first round, therefore throws
/// <see cref="SshAuthenticationException"/>, which the failure mapper reports as a <see cref="DeviceAuthenticationException"/>; nothing is answered in that round, because the exception
/// ends the method before the library builds the response message.
/// </para>
/// <para>
/// A round without prompts (the information-only round OpenSSH and PAM send, for example after the password) is acknowledged and does not use up the one answer. An instance holds the state of
/// one connection attempt, so the password is typed at most once per attempt, even if the server answers the first attempt with a partial success and the library runs the method again.
/// </para>
/// </remarks>
internal sealed class SshKeyboardInteractiveResponder : ISshPromptHandler
{
	private const string REFUSED_MESSAGE = "Keyboard-interactive authentication was refused: the server asked for more than the account password (for example a password change or a verification code). Only the first prompt of the exchange is answered with the account password; a further prompt is never answered.";

	private readonly string _password;

	// 1 once the password answered a prompt. Rounds arrive one at a time; the flag is atomic anyway.
	private int _passwordGiven;

	/// <summary>Initializes a new instance of the <see cref="SshKeyboardInteractiveResponder"/> class.</summary>
	/// <param name="password">The account password that answers the first prompt.</param>
	/// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
	internal SshKeyboardInteractiveResponder(string password)
	{
		ArgumentNullException.ThrowIfNull(password);

		_password = password;
	}

	/// <inheritdoc/>
	public ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		return ValueTask.FromResult<IReadOnlyList<char[]>?>(Respond(request.Round.Prompts.Count));
	}

	/// <summary>Answers one round of the exchange: the first prompt ever seen gets the password, a round without prompts is acknowledged, anything else fails the attempt.</summary>
	/// <param name="prompts">The number of prompts of the round.</param>
	/// <returns>The answers, one per prompt, in arrays of their own that the caller clears.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="prompts"/> is negative.</exception>
	/// <exception cref="SshAuthenticationException">The round holds a prompt after the password was given, or more than one prompt; no prompt of the round is answered.</exception>
	internal IReadOnlyList<char[]> Respond(int prompts)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(prompts);

		if (prompts == 0)
		{
			return [];
		}

		// Decide before anything is answered: a round that is refused leaves every prompt unanswered. The message names neither the password nor the prompt text (device output).
		if (prompts > 1 || Interlocked.Exchange(ref _passwordGiven, 1) != 0)
		{
			throw new SshAuthenticationException(REFUSED_MESSAGE);
		}

		return [_password.ToCharArray()];
	}
}
