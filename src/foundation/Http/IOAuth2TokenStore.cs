// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// Keeps the tokens of OAuth2 clients by key, so that they outlive the object that asked for them and can be shared.
/// </summary>
/// <remarks>
/// A key is built by the <see cref="IOAuth2AccessTokenProvider"/> and compared by ordinal. A store holds secrets: it
/// does not log a state, and a store that writes one outside the process encrypts it.
/// </remarks>
public interface IOAuth2TokenStore
{
	/// <summary>Reads the state kept for a key.</summary>
	/// <param name="key">The key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the state, or <see langword="null"/> when none is kept.</returns>
	ValueTask<OAuth2TokenState?> GetAsync(string key, CancellationToken cancellationToken = default);

	/// <summary>Replaces the state of a key, with no other update of that key running meanwhile.</summary>
	/// <param name="key">The key.</param>
	/// <param name="update">
	/// Gets the state kept at that moment, or <see langword="null"/>, and returns the state to keep. Returning the instance
	/// it was given writes nothing. When it throws, nothing is written and the exception reaches the caller.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the state that <paramref name="update"/> returned, once it is kept.</returns>
	/// <remarks>
	/// The update is exclusive for the key among every user of the store, so that a refresh token that the server
	/// replaces at each use is used only once. Updates of different keys do not wait for each other.
	/// </remarks>
	ValueTask<OAuth2TokenState> UpdateAsync(
		string key,
		Func<OAuth2TokenState?, CancellationToken, ValueTask<OAuth2TokenState>> update,
		CancellationToken cancellationToken = default);
}
