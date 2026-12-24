// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>What the trust says about a certificate.</summary>
/// <remarks>Specification: draft-ietf-sshm-cert-03 section 3.1.</remarks>
/// <param name="Refusal">Why it is refused, or <see langword="null"/> when it is accepted.</param>
/// <param name="IsSigned">Whether a trusted authority did sign it, so what it says can be believed.</param>
/// <param name="IsRevoked">Whether it is refused because it was withdrawn.</param>
/// <param name="Source">Where its authority comes from, when that is not the options.</param>
internal readonly record struct SshCertificateJudgement(string? Refusal, bool IsSigned = false, bool IsRevoked = false, string? Source = null);
