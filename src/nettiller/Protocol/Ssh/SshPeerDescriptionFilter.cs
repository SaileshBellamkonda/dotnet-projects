// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Audit;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Keeps the description of a disconnect message out of the log of the SSH client: a device or a peer chooses that text. The reason code of the disconnect is logged as before.
/// </summary>
internal sealed class SshPeerDescriptionFilter : ISshPeerTextFilter
{
	/// <summary>The name the filter is added under.</summary>
	internal const string NAME = "drop-description";

	private SshPeerDescriptionFilter()
	{
	}

	/// <summary>Gets the one instance, so that adding the filter again to a client adds nothing.</summary>
	/// <value>The filter.</value>
	internal static SshPeerDescriptionFilter Instance { get; } = new();

	/// <inheritdoc/>
	public string? Filter(SshPeerTextKind kind, string text) => kind == SshPeerTextKind.DisconnectDescription ? null : text;
}
