// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Tells a client that the server takes the standard names of agent forwarding.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 section 7.1.
/// </para>
/// </remarks>
internal sealed class SshAgentAnnouncement : ISshExtension
{
	public string Name => SshAgentForwardingNames.EXTENSION;

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) =>
		context.IsServer ? SshAgentForwardingNames.Version.ToArray() : (ReadOnlyMemory<byte>?)null;

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshAgentAnnouncement;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshAgentAnnouncement).GetHashCode(StringComparison.Ordinal);
}
