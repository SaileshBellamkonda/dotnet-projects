// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// Keeps the certificates of each user, in namespaces.
/// </summary>
/// <remarks>
/// <para>
/// A call for a user never returns or changes the certificates of another. A certificate is identified by its
/// namespace, format and bytes. An implementation is safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 7076 sections 3.3 and 4.
/// </para>
/// </remarks>
public interface ISshPublicKeyCertificateStore
{
	/// <summary>Gets the certificates of a user in all namespaces.</summary>
	/// <param name="userName">The user name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the certificates.</returns>
	ValueTask<IReadOnlyList<SshPublicKeyCertificate>> FindAsync(string userName, CancellationToken cancellationToken = default);

	/// <summary>Adds a certificate, or replaces the attributes of one the user has.</summary>
	/// <param name="userName">The user name.</param>
	/// <param name="certificate">The certificate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is stored.</returns>
	ValueTask AddAsync(string userName, SshPublicKeyCertificate certificate, CancellationToken cancellationToken = default);

	/// <summary>Removes a certificate of a user.</summary>
	/// <param name="userName">The user name.</param>
	/// <param name="certificate">The certificate to remove.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the user had it.</returns>
	ValueTask<bool> RemoveAsync(string userName, SshPublicKeyCertificate certificate, CancellationToken cancellationToken = default);

	/// <summary>Gets the namespaces that exist, the default one aside.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the namespace names.</returns>
	ValueTask<IReadOnlyList<string>> GetNamespacesAsync(CancellationToken cancellationToken = default);
}
