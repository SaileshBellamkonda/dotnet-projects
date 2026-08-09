// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// What to do with one call to a downstream API: attach a credential, send it without one, or ask the user to sign in
/// again.
/// </summary>
/// <remarks>
/// <para>
/// "No credential needed" and "no credential can be had any more" are different answers: only the second one keeps the
/// call from being sent.
/// </para>
/// </remarks>
public sealed record ApiCredentialResult
{
	private ApiCredentialResult(ApiCredential? credential, bool signInRequired)
	{
		Credential = credential;
		SignInRequired = signInRequired;
	}

	/// <summary>
	/// Gets the answer for a call that is sent without a credential.
	/// </summary>
	/// <value>A result with neither a credential nor <see cref="SignInRequired"/>.</value>
	public static ApiCredentialResult None { get; } = new(credential: null, signInRequired: false);

	/// <summary>
	/// Gets the answer for a call that cannot be made until the user signs in again.
	/// </summary>
	/// <value>A result with <see cref="SignInRequired"/> set.</value>
	public static ApiCredentialResult RequiresSignIn { get; } = new(credential: null, signInRequired: true);

	/// <summary>
	/// Gets the credential to attach.
	/// </summary>
	/// <value>The credential, or <see langword="null"/> when there is none to attach.</value>
	public ApiCredential? Credential { get; }

	/// <summary>
	/// Gets whether the user has to sign in again before the call can be made.
	/// </summary>
	/// <value><see langword="true"/> when no credential can be had without the user.</value>
	public bool SignInRequired { get; }

	/// <summary>
	/// Creates the answer for a call that carries a credential.
	/// </summary>
	/// <param name="credential">The credential to attach.</param>
	/// <returns>A result that holds <paramref name="credential"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="credential"/> is <see langword="null"/>.</exception>
	public static ApiCredentialResult FromCredential(ApiCredential credential)
	{
		ArgumentNullException.ThrowIfNull(credential);

		return new(credential, signInRequired: false);
	}
}
