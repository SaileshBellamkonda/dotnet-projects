// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>What a client offers to attach to a session.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public sealed class SshServerResumeAttach
{
	/// <summary>Gets the secrets the client offers, one of which is that of the session.</summary>
	/// <value>Between 1 and 16 of 32 bytes each.</value>
	public required IReadOnlyList<ReadOnlyMemory<byte>> Secrets { get; init; }

	/// <summary>Gets the secret that is that of the session after the attach.</summary>
	/// <value>32 bytes that are none of <see cref="Secrets"/>.</value>
	public required ReadOnlyMemory<byte> NextSecret { get; init; }

	/// <summary>Gets how many bytes the client says it has read.</summary>
	/// <value>A count from the start of the session.</value>
	public required ulong ClientRead { get; init; }
}
