// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// Says what a user may change through the public key subsystem, beyond adding and removing keys of their own.
/// </summary>
/// <remarks>
/// <para>
/// An implementation is safe to use from several threads at once. An exception denies.
/// </para>
/// <para>
/// Specification: RFC 4819 section 5; RFC 7076 section 6.
/// </para>
/// </remarks>
public interface ISshPublicKeyAccessPolicy
{
	/// <summary>Asks whether a user may replace or remove a key that is stored for them.</summary>
	/// <param name="userName">The authenticated user.</param>
	/// <param name="stored">The key as it is stored.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> to allow it.</returns>
	ValueTask<bool> CanChangeKeyAsync(string userName, SshAuthorizedKey stored, CancellationToken cancellationToken = default);

	/// <summary>Asks whether a user may add and remove certificates in a namespace.</summary>
	/// <param name="userName">The authenticated user.</param>
	/// <param name="certificateNamespace">The namespace, which the peer named.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> to allow it.</returns>
	ValueTask<bool> CanManageCertificatesAsync(string userName, string certificateNamespace, CancellationToken cancellationToken = default);

	/// <summary>Asks whether a user may create a namespace that does not exist.</summary>
	/// <param name="userName">The authenticated user.</param>
	/// <param name="certificateNamespace">The namespace, which the peer named.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> to allow it.</returns>
	ValueTask<bool> CanCreateNamespaceAsync(string userName, string certificateNamespace, CancellationToken cancellationToken = default);
}
