// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Represents the result of an SSH connectivity probe.
/// </summary>
/// <param name="Connected"><see langword="true"/> if the SSH session connected and authenticated successfully.</param>
/// <param name="Host">The host that was probed, after applying any connection override.</param>
/// <param name="Port">The port that was probed, after applying any connection override.</param>
/// <param name="ServerVersion">The SSH server's identification string, or <see langword="null"/> if the connection did not succeed.</param>
/// <param name="HostKeyName">The name of the host key algorithm presented by the server, or <see langword="null"/> if unavailable.</param>
/// <param name="HostKeyFingerprintSha256">The SHA-256 fingerprint of the host key presented by the server, or <see langword="null"/> if unavailable.</param>
/// <param name="Error">A diagnostic message describing why the connection failed, or <see langword="null"/> if <see cref="Connected"/> is <see langword="true"/>.</param>
/// <param name="Duration">The wall-clock time the probe took.</param>
/// <remarks>
/// <see cref="HostKeyFingerprintSha256"/> is the documented bootstrap path for host key pinning: probe a host once
/// with host key verification relaxed in a non-production configuration, copy the reported fingerprint into the
/// worker's trusted fingerprint configuration for that host, then switch verification back to strict. A host key
/// fingerprint is public key material and is safe to persist in the DTFx orchestration history.
/// </remarks>
/// <seealso cref="SshConnectivityRequestV1"/>
public record SshConnectivityResultV1(
	bool Connected,
	string Host,
	int Port,
	string? ServerVersion = null,
	string? HostKeyName = null,
	string? HostKeyFingerprintSha256 = null,
	string? Error = null,
	TimeSpan Duration = default
	) : BaseResult;
