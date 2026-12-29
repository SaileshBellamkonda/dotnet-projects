// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types.Doubles;

/// <summary>A revocation source that revokes the serials it is told, or fails.</summary>
internal sealed class Revocations : ISshCertificateRevocationChecker
{
	public HashSet<ulong> Serials { get; } = [];

	public bool Fails { get; set; }

	public ValueTask<bool> IsRevokedAsync(SshCertificate certificate, CancellationToken cancellationToken = default) =>
		Fails
			? throw new InvalidOperationException("The revocation source cannot be reached.")
			: ValueTask.FromResult(Serials.Contains(certificate.Serial));
}
