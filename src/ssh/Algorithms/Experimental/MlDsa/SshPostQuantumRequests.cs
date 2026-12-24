// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>What the verbs of this package were asked to add to one service collection, for the check at start.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshPostQuantumRequests
{
	private readonly List<SshPostQuantumRequest> _requests = [];

	public IReadOnlyList<SshPostQuantumRequest> All => _requests;

	public void Add(SshPostQuantumRequest request) => _requests.Add(request);
}

/// <summary>One verb of one client or server.</summary>
/// <param name="BuilderName">The name of the client or server, or <see langword="null"/>.</param>
/// <param name="Algorithm">What the platform has to offer, as it is called in the log.</param>
/// <param name="Supported">Asks a platform for it.</param>
/// <param name="Names">The names the verb adds.</param>
/// <param name="Added">Whether the verb added them.</param>
internal sealed record SshPostQuantumRequest(
	string? BuilderName,
	string Algorithm,
	Func<ISshPostQuantumPlatform, bool> Supported,
	IReadOnlyList<string> Names,
	bool Added);
