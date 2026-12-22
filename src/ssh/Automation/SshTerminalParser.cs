// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Automation;

/// <summary>
/// Splits terminal output into text and control functions, piece by piece as it arrives.
/// </summary>
/// <remarks>
/// <para>
/// A character or control function that is split between two pieces is kept until its end arrives. A control function
/// that passes its bound, or is malformed, is dropped and reading goes on; no input makes the parser throw. BEL ends an
/// operating system command as ST does. One instance reads one stream and is not for concurrent use.
/// </para>
/// <para>
/// Specification: Ecma-48 (5th edition) sections 5.3, 5.4 and 5.6, at
/// <see href="https://ecma-international.org/publications-and-standards/standards/ecma-48/"/>.
/// </para>
/// </remarks>
public sealed class SshTerminalParser
{
	/// <summary>Creates a parser.</summary>
	/// <param name="encoding">How the bytes encode characters.</param>
	/// <param name="maximumSequenceLength">The most bytes of one control sequence.</param>
	/// <param name="maximumStringLength">The most bytes of one control string.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a length is not positive.</exception>
	public SshTerminalParser(SshTerminalEncoding encoding = SshTerminalEncoding.Utf8, int maximumSequenceLength = 4096, int maximumStringLength = 65536) =>
		throw new NotImplementedException();

	/// <summary>Gets how many bytes are kept of something that has not ended yet.</summary>
	/// <value>Never more than the larger bound.</value>
	public int HeldBytes => throw new NotImplementedException();

	/// <summary>Reads the next piece of the output.</summary>
	/// <param name="data">The bytes, which are not kept beyond what is still open.</param>
	/// <returns>The parts that ended in this piece, in their order; adjacent text may come in one part or several.</returns>
	public IReadOnlyList<SshTerminalToken> Parse(ReadOnlySpan<byte> data) => throw new NotImplementedException();
}
