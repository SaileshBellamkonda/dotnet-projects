// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// A critical option or an extension of a certificate.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Data">
/// The value as it is in the certificate: empty for a flag, and a string that holds the text for a text value.
/// </param>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 section 2.2.
/// </para>
/// </remarks>
public readonly record struct SshCertificateOption(string Name, ReadOnlyMemory<byte> Data);
