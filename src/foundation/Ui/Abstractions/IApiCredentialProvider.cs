// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Supplies the credential that a call to a downstream API carries for the current user.
/// </summary>
/// <remarks>
/// <para>
/// The host implements it, according to the way it signs users in, and registers it with a scoped lifetime. The user
/// interface asks it once for every request to a registered API, so an implementation caches whatever is expensive to
/// obtain, and it never keeps one user's credential where another user's scope can reach it.
/// </para>
/// <para>
/// In a Blazor Server circuit there is no HTTP request to read from, so an implementation cannot rely on the HTTP
/// context there.
/// </para>
/// </remarks>
public interface IApiCredentialProvider
{
	/// <summary>
	/// Gets what to do with a call to an API.
	/// </summary>
	/// <param name="api">The API that is about to be called, including the scopes and the resource a token needs.</param>
	/// <param name="cancellationToken">A token to observe while the credential is acquired.</param>
	/// <returns>A task completing with the credential, with <see cref="ApiCredentialResult.None"/>, or with <see cref="ApiCredentialResult.RequiresSignIn"/>.</returns>
	/// <exception cref="TimeoutException">
	/// The credential could not be obtained in time, for example because the identity provider did not answer. The forwarder answers
	/// such a call with <c>503 Service Unavailable</c>, and a client of an API in the application fails with an
	/// <see cref="HttpRequestException"/> that carries that status code.
	/// </exception>
	/// <remarks>
	/// A <see cref="ValueTask{TResult}"/> because the common case, a cached credential, completes synchronously.
	/// </remarks>
	ValueTask<ApiCredentialResult> GetCredentialAsync(UiDownstreamApi api, CancellationToken cancellationToken = default);
}
