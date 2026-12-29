// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>Replaces one line end by another in text that arrives in pieces.</summary>
/// <remarks>
/// <para>
/// A line end can be cut between two pieces, so what could be the start of one is held back until the next.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-04 section 4.3; draft-ietf-secsh-filexfer-13 section 5.3.
/// </para>
/// </remarks>
internal sealed class SshSftpNewlineConverter
{
	private readonly ReadOnlyMemory<byte> _from;
	private readonly ReadOnlyMemory<byte> _to;
	private byte[] _held = [];

	/// <summary>Initializes a new instance of the <see cref="SshSftpNewlineConverter"/> class.</summary>
	/// <param name="from">The line end of the input, not empty.</param>
	/// <param name="to">The line end of the output.</param>
	public SshSftpNewlineConverter(ReadOnlyMemory<byte> from, ReadOnlyMemory<byte> to)
	{
		_from = from;
		_to = to;
	}

	/// <summary>Gets a value that says whether bytes are held back.</summary>
	public bool HasHeld => _held.Length > 0;

	public void Convert(ReadOnlySpan<byte> input, IBufferWriter<byte> output)
	{
		ReadOnlySpan<byte> from = _from.Span;

		// The same line end on both sides leaves nothing to do.
		if (from.SequenceEqual(_to.Span))
		{
			output.Write(input);

			return;
		}

		ReadOnlySpan<byte> rest = _held.Length == 0 ? input : [.. _held, .. input];

		for (int at = rest.IndexOf(from); at >= 0; at = rest.IndexOf(from))
		{
			output.Write(rest[..at]);
			output.Write(_to.Span);
			rest = rest[(at + from.Length)..];
		}

		int keep = Math.Min(from.Length - 1, rest.Length);

		while (keep > 0 && !from.StartsWith(rest[^keep..]))
		{
			keep--;
		}

		output.Write(rest[..^keep]);
		_held = rest[^keep..].ToArray();
	}

	/// <summary>Writes what was held back, since no more follows that would complete it.</summary>
	public void Flush(IBufferWriter<byte> output)
	{
		output.Write(_held);
		_held = [];
	}
}
