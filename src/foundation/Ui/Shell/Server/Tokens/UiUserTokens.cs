// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server.Tokens;

/// <summary>
/// Gets the access token of a signed-in user for one API, refreshing it when it is about to expire, and ends sign-ins.
/// </summary>
/// <param name="sessions">The tokens of the sign-ins.</param>
/// <param name="tokenManager">Refreshes tokens.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="options">The timings of the server half, which include how long to wait for the identity provider.</param>
/// <param name="logger">The logger.</param>
/// <remarks>
/// Reads nothing from the current HTTP request, so it works in a Blazor Server circuit as well as in a request.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed partial class UiUserTokens(
	UiUserSessionStore sessions,
	IUserTokenManager tokenManager,
	TimeProvider timeProvider,
	IOptions<UiShellServerOptions> options,
	ILogger<UiUserTokens> logger)
{
	private const string INVALID_GRANT = "invalid_grant";

	/// <summary>Gets the credential of a user for an API.</summary>
	/// <param name="user">The user, as the sign-in cookie describes it.</param>
	/// <param name="api">The API, with the scopes and resource its token needs.</param>
	/// <param name="cancellationToken">A token to stop waiting; a refresh that already started still completes.</param>
	/// <returns>The bearer credential, or <see cref="ApiCredentialResult.RequiresSignIn"/>.</returns>
	/// <exception cref="TimeoutException">
	/// The refresh of another call, or the identity provider, did not answer within <see cref="UiShellServerOptions.TokenRequestTimeout"/>.
	/// </exception>
	public async Task<ApiCredentialResult> GetCredentialAsync(ClaimsPrincipal user, UiDownstreamApi api, CancellationToken cancellationToken)
	{
		if (user.Identity is not { IsAuthenticated: true } || await sessions.TryTouchAsync(user, cancellationToken).ConfigureAwait(false) is not { } session)
		{
			return ApiCredentialResult.RequiresSignIn;
		}

		// Not cancelled with the caller: a refresh that rotated the refresh token must get to store the new one.
		Task<ApiCredentialResult> acquisition = AcquireAsync(session, user, api);

		// A caller that stops waiting first leaves the acquisition running; a failure of it that nobody awaits is observed here.
		_ = acquisition.ContinueWith(
			static task => _ = task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

		return await acquisition.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Ends a user's sign-in: revokes its refresh token and forgets its tokens.</summary>
	/// <param name="user">The user, as the sign-in cookie describes it.</param>
	/// <param name="cancellationToken">A token to stop waiting for the revocation; the sign-in has ended either way.</param>
	/// <returns>The identity token of the sign-in, or <see langword="null"/> when there is none.</returns>
	public async Task<string?> EndSessionAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
	{
		if (await sessions.TryGetAsync(user, cancellationToken).ConfigureAwait(false) is not { } session)
		{
			return null;
		}

		string? identityToken = session.IdentityToken;

		await sessions.EndAsync(session).WaitAsync(cancellationToken).ConfigureAwait(false);

		return identityToken;
	}

	private static UserTokenRequestParameters ParametersFor(UiDownstreamApi api) => new()
	{
		Scope = api.Scopes.Count > 0 ? Scope.Parse(string.Join(' ', api.Scopes)) : null,
		Resource = string.IsNullOrEmpty(api.Resource) ? null : Resource.Parse(api.Resource),
	};

	private async Task<ApiCredentialResult> AcquireAsync(UiUserSession session, ClaimsPrincipal user, UiDownstreamApi api)
	{
		using CancellationTokenSource timeout = new(options.Value.TokenRequestTimeout, timeProvider);

		try
		{
			return await AcquireWithinAsync(session, user, api, timeout.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (timeout.IsCancellationRequested)
		{
			// Nothing else cancels the acquisition, so the time limit ended it. Said as a timeout, which the callers answer with 503,
			// not as a cancellation, which would surface as a failed request.
			LogTokenRequestTimedOut(logger, api.Name);
			throw new TimeoutException($"No access token for the API '{api.Name}' was obtained within {options.Value.TokenRequestTimeout}.", exception);
		}
	}

	private async Task<ApiCredentialResult> AcquireWithinAsync(UiUserSession session, ClaimsPrincipal user, UiDownstreamApi api, CancellationToken timeoutToken)
	{
		// One at a time: two refreshes with the same refresh token would look like a stolen token to a provider that
		// rotates them, whatever API each one is for.
		await session.RefreshGate.WaitAsync(timeoutToken).ConfigureAwait(false);

		try
		{
			// The sign-in may have ended while this call waited its turn. The entry in hand still holds its access tokens,
			// which are not to be used any more.
			if (await sessions.TryGetAsync(user, timeoutToken).ConfigureAwait(false) is null)
			{
				return ApiCredentialResult.RequiresSignIn;
			}

			UserTokenRequestParameters parameters = ParametersFor(api);
			TokenResult<UserToken> result = await tokenManager.GetAccessTokenAsync(user, parameters, timeoutToken).ConfigureAwait(false);

			// Or while the identity provider answered.
			if (session.IsEnded)
			{
				return ApiCredentialResult.RequiresSignIn;
			}

			if (result.WasSuccessful(out UserToken? token, out FailedResult? failure))
			{
				return ToCredential(token);
			}

			LogTokenRequestFailed(logger, api.Name, failure.Error);

			if (string.Equals(failure.Error, INVALID_GRANT, StringComparison.Ordinal))
			{
				// The identity provider ended the grant: the user has to sign in again.
				sessions.Remove(session);
				return ApiCredentialResult.RequiresSignIn;
			}

			// A passing failure costs nothing while the token from before is still valid.
			return ToCredential(session.Read(UiUserSessionStore.KeyOf(parameters)).AccessToken);
		}
		finally
		{
			session.RefreshGate.Release();
		}
	}

	private ApiCredentialResult ToCredential(UserToken? token)
		=> token is not null && token.Expiration > timeProvider.GetUtcNow()
			? ApiCredentialResult.FromCredential(new ApiCredential("Authorization", $"Bearer {token.AccessToken}"))
			: ApiCredentialResult.RequiresSignIn;

	[LoggerMessage(LogLevel.Warning, "No access token for the API '{api}' was obtained in time.")]
	private static partial void LogTokenRequestTimedOut(ILogger logger, string api);

	[LoggerMessage(LogLevel.Warning, "No access token for the API '{api}' could be obtained: {error}. Tokens for an API with scopes or a resource of its own need a refresh token (the offline_access scope).")]
	private static partial void LogTokenRequestFailed(ILogger logger, string api, string error);
}
