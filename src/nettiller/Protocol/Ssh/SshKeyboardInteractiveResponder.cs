// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet;
using Renci.SshNet.Common;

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
/// ends the exchange before the library builds the response message.
/// </para>
/// <para>
/// This relies on how the library runs <see cref="KeyboardInteractiveAuthenticationMethod"/>: the <c>AuthenticationPrompt</c> handlers run on a worker thread, an exception any of them throws is
/// stored, the method's wait ends, and <c>Authenticate</c> rethrows it unchanged. A prompt left without a response would end the same way, but with the library's own message, which names the
/// prompt; the explicit exception also states the rule. An empty response must never be used to "skip" a prompt: the library would send it to the server as a real answer.
/// </para>
/// <para>
/// A round without prompts (the information-only round OpenSSH and PAM send, for example after the password) is acknowledged and does not use up the one answer. An instance holds the state of
/// one connection attempt, so the password is typed at most once per attempt, even if the server answers the first attempt with a partial success and the library runs the method again.
/// </para>
/// </remarks>
internal sealed class SshKeyboardInteractiveResponder
{
	private const string REFUSED_MESSAGE = "Keyboard-interactive authentication was refused: the server asked for more than the account password (for example a password change or a verification code). Only the first prompt of the exchange is answered with the account password; a further prompt is never answered.";

	private readonly string _password;

	// 1 once the password answered a prompt. Handlers run on the library's worker threads, one round at a time; the flag is atomic anyway.
	private int _passwordGiven;

	/// <summary>Initializes a new instance of the <see cref="SshKeyboardInteractiveResponder"/> class.</summary>
	/// <param name="password">The account password that answers the first prompt.</param>
	/// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
	internal SshKeyboardInteractiveResponder(string password)
	{
		ArgumentNullException.ThrowIfNull(password);

		_password = password;
	}

	/// <summary>Answers one round of the exchange: the first prompt ever seen gets the password, a round without prompts is acknowledged, anything else fails the attempt.</summary>
	/// <param name="prompts">The prompts of the round, as the library raises them in <see cref="AuthenticationPromptEventArgs.Prompts"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="prompts"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshAuthenticationException">The round holds a prompt after the password was given, or more than one prompt; no prompt of the round is answered.</exception>
	internal void Respond(IReadOnlyList<AuthenticationPrompt> prompts)
	{
		ArgumentNullException.ThrowIfNull(prompts);

		if (prompts.Count == 0)
		{
			return;
		}

		// Decide before anything is filled in: a round that is refused leaves every prompt unanswered. The message names neither the password nor the prompt text (device output).
		if (prompts.Count > 1 || Interlocked.Exchange(ref _passwordGiven, 1) != 0)
		{
			throw new SshAuthenticationException(REFUSED_MESSAGE);
		}

		prompts[0].Response = _password;
	}
}
