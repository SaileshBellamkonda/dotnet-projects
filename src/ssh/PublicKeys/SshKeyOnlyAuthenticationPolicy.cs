// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// An authentication policy that lets a user with a stored key log in with a public key only, so that the first key
/// added turns password authentication off. A server registers it to offer that.
/// </summary>
/// <remarks>
/// <para>
/// A user with no key gets what the wrapped policy says. A store that cannot be read fails the request.
/// </para>
/// <para>
/// Specification: RFC 4819 section 1.
/// </para>
/// </remarks>
public sealed class SshKeyOnlyAuthenticationPolicy : ISshAuthenticationPolicy
{
	/// <summary>Initializes a new instance of the <see cref="SshKeyOnlyAuthenticationPolicy"/> class.</summary>
	/// <param name="keyStore">The store the subsystem writes to.</param>
	/// <param name="policy">The policy of users without a key, or <see langword="null"/> for one method of any kind.</param>
	public SshKeyOnlyAuthenticationPolicy(ISshAuthorizedKeyStore keyStore, ISshAuthenticationPolicy? policy = null) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<SshAuthenticationRequirement> GetRequirementAsync(string userName, EndPoint? remoteEndPoint, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
