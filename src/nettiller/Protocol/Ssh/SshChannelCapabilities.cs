// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// What an <see cref="ISshChannelProvider"/> can open, stated honestly by the implementation.
/// </summary>
/// <remarks>
/// <para>
/// Not every SSH library can open every kind of channel as a stream, and the provider must say so instead of failing late. A consumer reads these flags before it relies on a channel kind: the
/// NETCONF package checks <see cref="SupportsSubsystem"/> and falls back or refuses with a clear message, and the SCP code checks <see cref="SupportsExec"/>.
/// </para>
/// <para>
/// <see cref="MaxConcurrentChannels"/> is the number of channels the connection allows to be open at once, <b>counting the CLI shell channel</b> that the engine owns. A provider that reports 10
/// therefore allows nine channels beside the shell. Opening beyond it fails at once instead of waiting, because a library may block forever when its channel limit is reached.
/// </para>
/// </remarks>
public sealed record SshChannelCapabilities
{
	/// <summary>Gets whether <see cref="ISshChannelProvider.OpenExecAsync"/> works.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool SupportsExec { get; init; } = true;

	/// <summary>Gets whether <see cref="ISshChannelProvider.OpenSubsystemAsync"/> works.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool SupportsSubsystem { get; init; }

	/// <summary>Gets whether <see cref="ISshChannelProvider.OpenDirectTcpIpAsync"/> works.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool SupportsDirectTcpIp { get; init; }

	/// <summary>Gets the number of channels the connection allows to be open at once, the CLI shell included.</summary>
	/// <value>A count of at least 1; 1 by default, which leaves no room beside the shell.</value>
	public int MaxConcurrentChannels { get; init; } = 1;

	/// <summary>Determines whether a kind of channel can be opened.</summary>
	/// <param name="kind">The kind.</param>
	/// <returns><see langword="true"/> when the matching flag is set.</returns>
	public bool Supports(SshChannelKind kind) => kind switch
	{
		SshChannelKind.Exec => SupportsExec,
		SshChannelKind.Subsystem => SupportsSubsystem,
		SshChannelKind.DirectTcpIp => SupportsDirectTcpIp,
		_ => false,
	};
}
