// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Decides which keyboard-interactive prompts may be answered with the configured SSH password.
/// </summary>
/// <remarks>
/// A server controls the text of every keyboard-interactive prompt, so answering all of them with the password would
/// hand it to a second-factor, banner or attacker-chosen question. Only a prompt that asks for a password or
/// passcode receives the password; every other prompt receives an empty answer.
/// </remarks>
internal static class KeyboardInteractivePrompts
{
	/// <summary>Determines whether a prompt asks for a password or passcode.</summary>
	/// <param name="promptText">The prompt text sent by the server.</param>
	/// <returns>
	/// <see langword="true"/> if <paramref name="promptText"/> contains "password" or "passcode", compared without
	/// regard to case; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool IsPasswordPrompt(string? promptText)
		=> promptText is not null
			&& (promptText.Contains("password", StringComparison.OrdinalIgnoreCase)
				|| promptText.Contains("passcode", StringComparison.OrdinalIgnoreCase));

	/// <summary>Answers every prompt of a keyboard-interactive round.</summary>
	/// <param name="e">The prompt round raised by SSH.NET.</param>
	/// <param name="password">The configured password.</param>
	/// <remarks>A prompt that does not look like a password prompt is answered with an empty string.</remarks>
	public static void Answer(AuthenticationPromptEventArgs e, string password)
	{
		ArgumentNullException.ThrowIfNull(e);

		foreach (AuthenticationPrompt prompt in e.Prompts)
		{
			prompt.Response = IsPasswordPrompt(prompt.Request) ? password : string.Empty;
		}
	}
}
