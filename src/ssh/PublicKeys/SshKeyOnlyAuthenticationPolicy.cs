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
/// A user with no key gets what the wrapped policy says, or without one any of the methods of these libraries on its
/// own. A server with a method of its own wraps a policy that names it.
/// </para>
/// <para>
/// A user with a key gets <c>publickey</c> only when there is no wrapped policy. A wrapped policy keeps what it demands:
/// in a sequence that has <c>password</c> and no <c>publickey</c>, the public key takes the place of the password, so no
/// second factor is lost. What <c>keyboard-interactive</c> asks is not known here and is left as it is.
/// </para>
/// <para>
/// Every stored key counts, whether or not it has expired or admits the client's address, so a lapsed key does not
/// bring the password back. The methods offered then tell a client that the user has a key. A store that cannot be read
/// fails the request.
/// </para>
/// <para>
/// Specification: RFC 4819 section 1.
/// </para>
/// </remarks>
public sealed class SshKeyOnlyAuthenticationPolicy : ISshAuthenticationPolicy
{
	private const string PUBLIC_KEY = "publickey";
	private const string PASSWORD = "password";

	private readonly ISshAuthorizedKeyStore _keyStore;
	private readonly ISshAuthenticationPolicy? _policy;

	/// <summary>Initializes a new instance of the <see cref="SshKeyOnlyAuthenticationPolicy"/> class.</summary>
	/// <param name="keyStore">The store the subsystem writes to.</param>
	/// <param name="policy">The policy of users without a key, or <see langword="null"/> for one method of any kind.</param>
	public SshKeyOnlyAuthenticationPolicy(ISshAuthorizedKeyStore keyStore, ISshAuthenticationPolicy? policy = null)
	{
		ArgumentNullException.ThrowIfNull(keyStore);
		_keyStore = keyStore;
		_policy = policy;
	}

	/// <inheritdoc />
	public async ValueTask<SshAuthenticationRequirement> GetRequirementAsync(string userName, EndPoint? remoteEndPoint, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		IReadOnlyList<SshAuthorizedKey> keys = await _keyStore.FindAsync(userName, cancellationToken).ConfigureAwait(false);
		SshAuthenticationRequirement? wrapped = _policy is null
			? null
			: await _policy.GetRequirementAsync(userName, remoteEndPoint, cancellationToken).ConfigureAwait(false);

		if (keys.Count == 0)
		{
			return wrapped ?? new SshAuthenticationRequirement
			{
				Sequences = [[PUBLIC_KEY], [PASSWORD], ["keyboard-interactive"], ["hostbased"], ["gssapi-with-mic"], ["gssapi-keyex"]],
			};
		}

		// A policy that admits nobody stays that way.
		if (wrapped is { Sequences.Count: 0, AllowsNone: false })
		{
			return wrapped;
		}

		List<IReadOnlyList<string>> sequences = [];

		foreach (IReadOnlyList<string> sequence in wrapped?.Sequences ?? [])
		{
			IReadOnlyList<string> kept = sequence.Contains(PUBLIC_KEY)
				? sequence
				: [.. sequence.Select(static method => method == PASSWORD ? PUBLIC_KEY : method)];

			if (!sequences.Any(other => other.SequenceEqual(kept)))
			{
				sequences.Add(kept);
			}
		}

		return new SshAuthenticationRequirement { Sequences = sequences.Count > 0 ? sequences : [[PUBLIC_KEY]] };
	}
}
