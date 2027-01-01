// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Which seams a client and a server of one name keep apart, and how their items are told apart.
/// </summary>
/// <remarks>
/// <para>
/// What serves a peer is kept apart, handlers, subsystems and forwarding: what a server does for its clients must not
/// be done for the server that a client of the same name connects to, and the other way round. Extensions are kept
/// apart too: each takes part in a connection as one side of it, and one side's must not stand in for the other's.
/// Everything else under a name, the algorithms among it, is one for both.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshFeatureRoles
{
	/// <summary>Gets the side an item of <paramref name="seam"/> belongs to when a builder registers it.</summary>
	public static SshBuilderRole Of(ISshFeatureBuilder builder, string seam) =>
		seam is SshFeatureSeams.CHANNEL_HANDLER
			or SshFeatureSeams.CHANNEL_REQUEST_HANDLER
			or SshFeatureSeams.GLOBAL_REQUEST_HANDLER
			or SshFeatureSeams.SUBSYSTEM
			or SshFeatureSeams.FORWARDING_PROTOCOL
			or SshFeatureSeams.FORWARDING_CONNECTOR
			or SshFeatureSeams.FORWARDING_LISTENER
			or SshFeatureSeams.FORWARDING_POLICY
			or SshFeatureSeams.EXTENSION
			or SshFeatureSeams.PEER_TEXT_FILTER
			or SshFeatureSeams.SERVER_MIDDLEWARE
			or SshFeatureSeams.CLIENT_MIDDLEWARE
			? builder.Role
			: SshBuilderRole.Shared;

	/// <summary>Determines whether some side takes the items of both roles.</summary>
	public static bool Overlap(SshBuilderRole left, SshBuilderRole right) =>
		left == right || left == SshBuilderRole.Shared || right == SshBuilderRole.Shared;

	/// <summary>Gets the service key: the name for both sides, and a key of its own for one of them.</summary>
	public static object? ServiceKey(string? name, SshBuilderRole role) => role == SshBuilderRole.Shared ? name : new Key(name, role);

	private sealed record Key(string? Name, SshBuilderRole Role);
}
