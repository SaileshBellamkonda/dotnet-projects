// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The rule for text that is written to a device as a command or a configuration line: one line of printable text.
/// </summary>
/// <remarks>
/// <para>
/// A command or a configuration line may hold tabs and may end in a line break (the Enter key), and nothing else that is a control character. NUL, escape
/// sequences, Ctrl-C, DEL and the C1 controls are refused, because they would change what the device does in ways the caller did not name and that a policy
/// could not judge: raw keystrokes go through <see cref="DeviceSession.WriteAsync"/>. A line break inside the text is refused for the same reason: it would
/// send two commands where the caller named one. The failure messages never quote the text, which can hold a secret.
/// </para>
/// </remarks>
internal static class CommandText
{
	// The characters a command must not contain: every control character except the tab (the C0 controls with NUL, CR and LF, DEL, and the C1
	// controls). A trailing line break is the Enter key and is allowed; see IsSingleLine.
	private static readonly SearchValues<char> _forbiddenCharacters = CreateForbiddenCharacters();

	/// <summary>Determines whether a text is one line of printable text.</summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when the text, ignoring a trailing line break, holds no control character other than a tab.</returns>
	internal static bool IsSingleLine(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return !text.AsSpan().TrimEnd("\r\n").ContainsAny(_forbiddenCharacters);
	}

	/// <summary>Rejects a command that is not one line of printable text.</summary>
	/// <param name="command">The command as the caller passed it.</param>
	/// <param name="paramName">The name of the parameter that carried the command.</param>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="command"/> is not one line of printable text; the message does not quote it.</exception>
	internal static void ThrowIfNotSingleLine(string command, string paramName)
	{
		ArgumentNullException.ThrowIfNull(command, paramName);

		if (!IsSingleLine(command))
		{
			throw new ArgumentException(
				"A command must be a single line without control characters other than a tab (a trailing line break is allowed). Send raw keystrokes with WriteAsync, and one command per call or per multi-line element.",
				paramName);
		}
	}

	/// <summary>Rejects configuration input that is not one line of printable text per element, before anything is written.</summary>
	/// <param name="commands">The configuration lines.</param>
	/// <param name="options">The options of the send.</param>
	/// <exception cref="ArgumentException">A line, or <see cref="ConfigOptions.ConfigModeCommand"/>, is <see langword="null"/> or not one line of printable text; the message names the number of the line and never quotes it.</exception>
	internal static void ThrowIfInvalidConfigInput(IReadOnlyList<string> commands, ConfigOptions options)
	{
		ArgumentNullException.ThrowIfNull(commands);
		ArgumentNullException.ThrowIfNull(options);

		for (int index = 0; index < commands.Count; index++)
		{
			string? line = commands[index];
			if (line is null)
			{
				throw new ArgumentException($"Configuration line number {index + 1} is null.", nameof(commands));
			}

			if (!IsSingleLine(line))
			{
				throw new ArgumentException(
					$"Configuration line number {index + 1} is not a single line of printable text: it contains a line break inside the line or another control character (only a tab is allowed). Nothing was sent. Send one element per line (a multi-line banner as one element per line), and raw keystrokes with WriteAsync.",
					nameof(commands));
			}
		}

		if (options.ConfigModeCommand is { } configModeCommand && !IsSingleLine(configModeCommand))
		{
			throw new ArgumentException(
				"ConfigOptions.ConfigModeCommand must be a single line without control characters other than a tab. Nothing was sent.",
				nameof(options));
		}
	}

	private static SearchValues<char> CreateForbiddenCharacters()
	{
		// C0 controls except the tab, then DEL and the C1 controls (0x7F to 0x9F).
		IEnumerable<char> c0 = Enumerable.Range(0, 0x20).Where(static code => code != '\t').Select(static code => (char)code);
		IEnumerable<char> delAndC1 = Enumerable.Range(0x7f, 0x21).Select(static code => (char)code);
		return SearchValues.Create([.. c0, .. delAndC1]);
	}
}
