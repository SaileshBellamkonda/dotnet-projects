// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The OCSP client used unless another is set. It posts the request over HTTP and reads a response of limited size.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6960 appendix A.1.
/// </para>
/// </remarks>
public sealed class SshX509HttpOcspClient : ISshX509OcspClient
{
	/// <summary>Initializes a new instance of the <see cref="SshX509HttpOcspClient"/> class.</summary>
	/// <param name="client">The HTTP client, which the caller keeps and disposes.</param>
	public SshX509HttpOcspClient(HttpClient client) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<ReadOnlyMemory<byte>> QueryAsync(Uri responder, ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
