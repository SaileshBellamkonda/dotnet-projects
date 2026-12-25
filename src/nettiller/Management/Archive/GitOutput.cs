// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// What a <c>git</c> process that did not fail gave back.
/// </summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Bytes">The standard output.</param>
/// <param name="WroteError">Whether anything was written to the standard error.</param>
internal sealed record GitOutput(int ExitCode, byte[] Bytes, bool WroteError)
{
	/// <summary>Gets the standard output as text without the last line end.</summary>
	/// <value>The text.</value>
	public string Text => Encoding.UTF8.GetString(Bytes).TrimEnd('\n', '\r');
}
