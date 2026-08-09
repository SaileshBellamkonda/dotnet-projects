// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Security.Cryptography;

using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server.Tokens;

/// <summary>
/// Keeps the tokens of every sign-in in the memory of the server, so that neither the browser nor its cookie holds them,
/// and ends the sign-ins.
/// </summary>
/// <param name="options">The lifetimes of a sign-in.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="scopes">Where the client of the revocation endpoint comes from.</param>
/// <param name="logger">The logger.</param>
/// <remarks>
/// <para>
/// The sign-in cookie carries only a random identifier of its entry. The store lives in one process: after a restart, or
/// on another node, the cookie is refused and the user signs in again.
/// </para>
/// <para>
/// A sign-in ends once, however it ends: signing out, the identity provider ending the grant or its session, a new
/// sign-in of the same browser, a long pause or its maximum lifetime. From then on it yields no token, its
/// <see cref="UiUserSession.Ended"/> is cancelled and its refresh token is revoked. A timer ends an expired sign-in
/// even when nothing asks about it, so that what it left open closes too.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed partial class UiUserSessionStore(
	IOptions<UiShellServerOptions> options,
	TimeProvider timeProvider,
	IServiceScopeFactory scopes,
	ILogger<UiUserSessionStore> logger) : IUserTokenStore, IDisposable
{
	/// <summary>The claim of the sign-in cookie that names its entry.</summary>
	public const string SESSION_CLAIM = "ui_session";

	private const string SESSION_ENDED = "The sign-in session has ended.";

	private static readonly TimeSpan _revocationTimeout = TimeSpan.FromSeconds(30);

	private readonly ConcurrentDictionary<string, UiUserSession> _sessions = new(StringComparer.Ordinal);

	/// <summary>Gets the key under which a token for one kind of request is kept.</summary>
	/// <param name="parameters">The parameters of the request, or <see langword="null"/> for none.</param>
	/// <returns>The resource and scope.</returns>
	public static (string? Resource, string? Scope) KeyOf(UserTokenRequestParameters? parameters)
		=> (parameters?.Resource?.ToString(), parameters?.Scope?.ToString());

	/// <summary>Adds the tokens of a new sign-in.</summary>
	/// <param name="subject">The <c>sub</c> claim of the user.</param>
	/// <param name="token">The tokens of the sign-in.</param>
	/// <param name="identityToken">The identity token, or <see langword="null"/> when there is none.</param>
	/// <param name="providerSession">The issuer and its <c>sid</c> claim, or <see langword="null"/> when it names no session.</param>
	/// <returns>The identifier to put into the cookie.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sign-in owns the timer and disposes it when it ends.")]
	public string Create(string subject, UserToken token, string? identityToken, (string Issuer, string SessionId)? providerSession = null)
	{
		DateTimeOffset now = timeProvider.GetUtcNow();
		string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
		UiUserSession session = new(id, subject, now) { ProviderSession = providerSession };
		session.Write(KeyOf(parameters: null), token);

		if (identityToken is not null)
		{
			session.SetIdentityToken(identityToken);
		}

		session.WatchExpiry(timeProvider.CreateTimer(CheckExpiry, session, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan));
		_sessions[id] = session;
		session.ScheduleExpiry(TimerDelay(Remaining(session, now)));
		return id;
	}

	/// <summary>Finds the entry of a user, without counting that as a use.</summary>
	/// <param name="user">The user, as the cookie describes it.</param>
	/// <param name="session">The entry.</param>
	/// <returns><see langword="true"/> when the user's sign-in still exists.</returns>
	public bool TryGet(ClaimsPrincipal user, [NotNullWhen(true)] out UiUserSession? session)
	{
		session = null;

		if (!TryFind(user, out UiUserSession? candidate) || candidate.IsEnded)
		{
			return false;
		}

		if (Remaining(candidate, timeProvider.GetUtcNow()) <= TimeSpan.Zero)
		{
			Remove(candidate);
			return false;
		}

		session = candidate;
		return true;
	}

	/// <summary>Finds the entry of a user and counts that as a use.</summary>
	/// <param name="user">The user, as the cookie describes it.</param>
	/// <param name="session">The entry.</param>
	/// <returns><see langword="true"/> when the user's sign-in still exists.</returns>
	public bool TryTouch(ClaimsPrincipal user, [NotNullWhen(true)] out UiUserSession? session)
	{
		if (!TryGet(user, out session))
		{
			return false;
		}

		session.Touch(timeProvider.GetUtcNow());
		return true;
	}

	/// <summary>Ends a sign-in without waiting for the revocation of its refresh token.</summary>
	/// <param name="session">The entry.</param>
	public void Remove(UiUserSession session) => _ = EndAsync(session);

	/// <summary>Ends a sign-in.</summary>
	/// <param name="session">The entry.</param>
	/// <returns>
	/// A task that completes once the refresh token has been revoked, or could not be, and the entry is forgotten. The
	/// sign-in has ended when the method returns. Not to be awaited while holding <see cref="UiUserSession.RefreshGate"/>.
	/// </returns>
	[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The completion source belongs to the sign-in, and only this store completes it.")]
	public Task EndAsync(UiUserSession session)
	{
		ArgumentNullException.ThrowIfNull(session);

		if (session.TryEnd())
		{
			_ = ReleaseAsync(session);
		}

		return session.Released;
	}

	/// <summary>Ends the sign-in of an identifier, when there is one.</summary>
	/// <param name="id">The identifier that the sign-in cookie carried.</param>
	/// <returns>The task of <see cref="EndAsync"/>.</returns>
	public Task EndByIdAsync(string id)
		=> _sessions.TryGetValue(id, out UiUserSession? session) ? EndAsync(session) : Task.CompletedTask;

	/// <summary>Ends every sign-in that came from one session of the identity provider.</summary>
	/// <param name="issuer">The <c>iss</c> claim of the identity tokens.</param>
	/// <param name="providerSessionId">The <c>sid</c> claim of the identity tokens.</param>
	/// <returns>A task that completes once each of them is forgotten.</returns>
	public Task EndByProviderSessionAsync(string issuer, string providerSessionId)
		=> Task.WhenAll(_sessions.Values
			.Where(session => session.ProviderSession is { } provider
				&& string.Equals(provider.Issuer, issuer, StringComparison.Ordinal)
				&& string.Equals(provider.SessionId, providerSessionId, StringComparison.Ordinal))
			.Select(EndAsync));

	/// <inheritdoc/>
	public Task StoreTokenAsync(ClaimsPrincipal user, UserToken token, UserTokenRequestParameters? parameters = null, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(user);
		ArgumentNullException.ThrowIfNull(token);

		// Also for a sign-in that ended while its token was being refreshed: it stays ended, as nothing reads it any
		// more, but the newest refresh token is the one to revoke.
		if (TryFind(user, out UiUserSession? session))
		{
			session.Write(KeyOf(parameters), token);
		}

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<TokenResult<TokenForParameters>> GetTokenAsync(ClaimsPrincipal user, UserTokenRequestParameters? parameters = null, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(user);

		if (!TryGet(user, out UiUserSession? session))
		{
			return Task.FromResult<TokenResult<TokenForParameters>>(TokenResult.Failure(SESSION_ENDED));
		}

		(UserToken? accessToken, RefreshToken? refreshToken) = session.Read(KeyOf(parameters));
		UserRefreshToken? refresh = refreshToken is { } value ? new UserRefreshToken(value, DPoPProofKey: null) : null;
		TokenResult<TokenForParameters> result;

		if (accessToken is not null)
		{
			result = new TokenForParameters(accessToken, refresh);
		}
		else if (refresh is not null)
		{
			result = new TokenForParameters(refresh);
		}
		else
		{
			result = TokenResult.Failure("No token of this kind can be had without signing in again.");
		}

		return Task.FromResult(result);
	}

	/// <inheritdoc/>
	public Task ClearTokenAsync(ClaimsPrincipal user, UserTokenRequestParameters? parameters = null, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(user);

		if (TryGet(user, out UiUserSession? session))
		{
			Remove(session);
		}

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (UiUserSession session in _sessions.Values)
		{
			session.StopExpiry();
		}
	}

	// A timer cannot wait longer than some weeks, so a longer wait is taken in steps; nor is waiting no time useful.
	private static TimeSpan TimerDelay(TimeSpan remaining)
		=> TimeSpan.FromTicks(Math.Clamp(remaining.Ticks, TimeSpan.TicksPerMillisecond, TimeSpan.TicksPerDay));

	// A clock that was set back counts as no time used.
	private static TimeSpan Left(TimeSpan allowed, TimeSpan used) => used > TimeSpan.Zero ? allowed - used : allowed;

	private TimeSpan Remaining(UiUserSession session, DateTimeOffset now)
	{
		TimeSpan idle = Left(options.Value.SessionIdleTimeout, now - session.LastUsed);
		TimeSpan lifetime = Left(options.Value.SessionMaximumLifetime, now - session.SignedInAt);

		return idle < lifetime ? idle : lifetime;
	}

	private bool TryFind(ClaimsPrincipal user, [NotNullWhen(true)] out UiUserSession? session)
	{
		session = null;

		if (user.FindFirst(SESSION_CLAIM)?.Value is not { Length: > 0 } id
			|| !_sessions.TryGetValue(id, out UiUserSession? candidate)
			|| !string.Equals(candidate.Subject, user.FindFirst("sub")?.Value, StringComparison.Ordinal))
		{
			return false;
		}

		session = candidate;
		return true;
	}

	private void CheckExpiry(object? state)
	{
		UiUserSession session = (UiUserSession)state!;
		TimeSpan remaining = Remaining(session, timeProvider.GetUtcNow());

		// Used since the timer was set: look again when it would run out now.
		if (remaining > TimeSpan.Zero)
		{
			session.ScheduleExpiry(TimerDelay(remaining));
			return;
		}

		Remove(session);
	}

	private async Task ReleaseAsync(UiUserSession session)
	{
		// Waits for a refresh in flight, so that the newest refresh token is the one revoked.
		await session.RefreshGate.WaitAsync().ConfigureAwait(false);

		try
		{
			await RevokeAsync(session.CurrentRefreshToken).ConfigureAwait(false);
		}
		finally
		{
			_sessions.TryRemove(session.Id, out _);
			session.RefreshGate.Release();
			session.CompleteRelease();
		}
	}

	private async Task RevokeAsync(RefreshToken? refreshToken)
	{
		if (refreshToken is not { } token)
		{
			return;
		}

		try
		{
			using CancellationTokenSource timeout = new(_revocationTimeout, timeProvider);
			AsyncServiceScope scope = scopes.CreateAsyncScope();

			await using (scope.ConfigureAwait(false))
			{
				// The endpoint itself, not IUserTokenManager: that one finds the token through a user whose sign-in is
				// still there.
				await scope.ServiceProvider
					.GetRequiredService<IOpenIdConnectUserTokenEndpoint>()
					.RevokeRefreshTokenAsync(new UserRefreshToken(token, DPoPProofKey: null), new UserTokenRequestParameters(), timeout.Token)
					.ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or IOException or OperationCanceledException)
		{
			// The identity provider cannot be asked, or offers no revocation. The sign-in ends here all the same.
			LogRevocationFailed(logger, exception);
		}
	}

	[LoggerMessage(LogLevel.Warning, "The refresh token of a sign-in could not be revoked.")]
	private static partial void LogRevocationFailed(ILogger logger, Exception exception);
}
