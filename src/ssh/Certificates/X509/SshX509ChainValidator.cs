// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The chain validator used unless another is set. It builds the path to one of the configured roots only, never to
/// the roots of the machine, and fetches no certificate from the network.
/// </summary>
/// <remarks>
/// <para>
/// It checks the signatures and validity periods of the whole path, the basic constraints, that a present key usage of
/// the sender's certificate has <c>digitalSignature</c>, and that a present extended key usage names the purpose.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 2.2; RFC 5280 section 6.
/// </para>
/// </remarks>
public sealed class SshX509ChainValidator : ISshX509ChainValidator
{
	/// <summary>Initializes a new instance of the <see cref="SshX509ChainValidator"/> class.</summary>
	/// <param name="trustedRoots">The roots a chain may end in. With none, every chain is refused.</param>
	/// <param name="timeProvider">The clock of the validity periods, or <see langword="null"/> for the system clock.</param>
	public SshX509ChainValidator(X509Certificate2Collection trustedRoots, TimeProvider? timeProvider = null) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<SshX509ChainResult> ValidateAsync(IReadOnlyList<X509Certificate2> certificates, SshX509Purpose purpose, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
