// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Negotiation;

namespace GoldBull.Ssh.Extensions.Experimental.ServerAlgorithms;

// Each side adds its own indicator, and the server's order decides a round in which both are there. An indicator of the
// wrong direction counts for nothing.
// Specification: draft-bider-ssh-server-algs-00 sections 3 and 4.
internal sealed class SshServerAlgorithmPreference : ISshAlgorithmPreference
{
	// Gap EXP-G12.
	private const string CLIENT_INDICATOR = "server-algs-c";

	private const string SERVER_INDICATOR = "server-algs-s";

	// The extension sends nothing of its own in EXT_INFO.
	public string Name => "server-algs";

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => null;

	public string GetIndicator(bool isServer) => isServer ? SERVER_INDICATOR : CLIENT_INDICATOR;

	public bool ServerOrderApplies(IReadOnlyList<string> clientNames, IReadOnlyList<string> serverNames) =>
		clientNames.Contains(CLIENT_INDICATOR, StringComparer.Ordinal) && serverNames.Contains(SERVER_INDICATOR, StringComparer.Ordinal);

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshServerAlgorithmPreference;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshServerAlgorithmPreference).GetHashCode(StringComparison.Ordinal);
}
