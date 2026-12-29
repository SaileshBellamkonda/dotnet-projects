// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Sends an OCSP request to a responder.
/// </summary>
/// <remarks>
/// <para>
/// The responder address comes from a certificate of a validated path. An implementation can send through a proxy,
/// restrict the addresses or cache answers. It is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 6960 sections 2 and 4.
/// </para>
/// </remarks>
public interface ISshX509OcspClient
{
	/// <summary>Asks a responder.</summary>
	/// <param name="responder">The address the certificate names.</param>
	/// <param name="request">The DER encoded request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the DER encoded response, not yet verified.</returns>
	ValueTask<ReadOnlyMemory<byte>> QueryAsync(Uri responder, ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default);
}
