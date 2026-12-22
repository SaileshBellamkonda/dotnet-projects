// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// Manages the keys and certificates of the logged-in user through the public key subsystem.
/// </summary>
/// <remarks>
/// <para>
/// One request is outstanding at a time: a call made while another runs waits for its status. A status other than
/// success is a <see cref="SshPublicKeySubsystemException"/>, and the session stays usable.
/// </para>
/// <para>
/// Specification: RFC 4819 sections 3 and 4; RFC 7076 sections 4 and 5.
/// </para>
/// </remarks>
public sealed class SshPublicKeyClient : IAsyncDisposable
{
	private SshPublicKeyClient() => throw new NotImplementedException();

	/// <summary>Gets the version both sides use.</summary>
	/// <value>The lower of the two versions.</value>
	public int Version { get; }

	/// <summary>Opens a session, starts the subsystem and exchanges versions.</summary>
	/// <param name="connection">The authenticated connection, which the caller keeps.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the client.</returns>
	public static ValueTask<SshPublicKeyClient> OpenAsync(ISshConnection connection, SshPublicKeyClientOptions? options = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Adds a key.</summary>
	/// <param name="key">The key and its attributes. Its owner and expiry are not sent.</param>
	/// <param name="overwrite">Whether to replace a stored key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the server confirms.</returns>
	public Task AddAsync(SshAuthorizedKey key, bool overwrite = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Removes a key.</summary>
	/// <param name="key">The key.</param>
	/// <param name="attributes">Attributes of the request, which only version 3 carries.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the server confirms.</returns>
	public Task RemoveAsync(SshPublicKey key, IReadOnlyList<SshAuthorizedKeyOption>? attributes = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Lists the user's keys.</summary>
	/// <param name="attributes">Attributes of the request, which only version 3 carries.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the keys.</returns>
	public Task<IReadOnlyList<SshAuthorizedKey>> ListAsync(IReadOnlyList<SshAuthorizedKeyOption>? attributes = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Lists the attributes the server implements.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the attributes.</returns>
	public Task<IReadOnlyList<SshPublicKeyAttributeSupport>> ListAttributesAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Adds a certificate. Version 3 only.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <param name="overwrite">Whether to replace a stored certificate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the server confirms.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the version is 2.</exception>
	public Task AddCertificateAsync(SshPublicKeyCertificate certificate, bool overwrite = false, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Removes a certificate. Version 3 only.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the server confirms.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the version is 2.</exception>
	public Task RemoveCertificateAsync(SshPublicKeyCertificate certificate, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Lists the user's certificates. Version 3 only.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the certificates.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the version is 2.</exception>
	public Task<IReadOnlyList<SshPublicKeyCertificate>> ListCertificatesAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Lists the namespaces the server has. Version 3 only.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the names.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the version is 2.</exception>
	public Task<IReadOnlyList<string>> ListNamespacesAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Closes the subsystem's channel.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when it is closed.</returns>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
