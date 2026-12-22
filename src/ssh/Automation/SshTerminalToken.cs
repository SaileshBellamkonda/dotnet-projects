// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Automation;

/// <summary>
/// One part of terminal output.
/// </summary>
/// <remarks>
/// <para>
/// Specification: Ecma-48 (5th edition) sections 5.4, 5.4.1, 5.4.2 and 5.6, at
/// <see href="https://ecma-international.org/publications-and-standards/standards/ecma-48/"/>.
/// </para>
/// </remarks>
public sealed class SshTerminalToken
{
	/// <summary>Gets what the part is.</summary>
	/// <value>The kind.</value>
	public SshTerminalTokenKind Kind { get; init; }

	/// <summary>Gets the text, or the content of a control string.</summary>
	/// <value>Empty for the other kinds.</value>
	public string Text { get; init; } = string.Empty;

	/// <summary>Gets the first parameter byte of a private control sequence.</summary>
	/// <value>One of 0x3C to 0x3F, or <see langword="null"/> for a sequence that is not private.</value>
	public char? PrivateMarker { get; init; }

	/// <summary>Gets the parameters of a control sequence.</summary>
	/// <value><see langword="null"/> at the place of a parameter that was left out, which takes the default.</value>
	public IReadOnlyList<int?> Parameters { get; init; } = [];

	/// <summary>Gets the intermediate bytes of a control sequence.</summary>
	/// <value>Characters 0x20 to 0x2F; empty when there are none.</value>
	public string Intermediates { get; init; } = string.Empty;

	/// <summary>Gets the byte that ends a control sequence, or names a control function or string.</summary>
	/// <value>The character; zero for text.</value>
	public char Final { get; init; }
}
