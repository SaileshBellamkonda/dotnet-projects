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
/// <param name="persistence">
/// Where the sign-ins are kept besides the memory of this process, or <see langword="null"/> for none, which is the default.
/// </param>
/// <remarks>
/// <para>
/// The sign-in cookie carries only a random identifier of its entry. Without a persistence the store lives in one process:
/// after a restart, or on another node, the cookie is refused and the user signs in again. With one, this store stays the
/// cache of the live sign-ins of its node and writes what must survive to the persistence: a sign-in that it does not know is
/// loaded from there, a use is written at most once per <see cref="UiShellServerOptions.SessionRevalidationInterval"/>, and
/// a sign-in that another node ended is noticed at the next comparison, which is also at most that interval later.
/// </para>
/// <para>
/// Known limit: two nodes can refresh the same sign-in at the same moment, as each node has its own
/// <see cref="UiUserSession.RefreshGate"/>. An identity provider that rotates refresh tokens and treats a second use as theft
/// may then end the grant; session affinity at the load balancer avoids it. A persistence that fails never signs a user out
/// of a healthy node: a failed write is logged and the node serves from its memory, a failed read finds nothing.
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
	ILogger<UiUserSessionStore> logger,
	IUiSessionPersistence? persistence = null) : IUserTokenStore, IDisposable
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
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the identifier to put into the cookie.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sign-in owns the timer and disposes it when it ends.")]
	public async ValueTask<string> CreateAsync(string subject, UserToken token, string? identityToken, (string Issuer, string SessionId)? providerSession = null, CancellationToken cancellationToken = default)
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
		await SaveAsync(session, cancellationToken).ConfigureAwait(false);
		return id;
	}

	/// <summary>Finds the entry of a user, without counting that as a use.</summary>
	/// <param name="user">The user, as the cookie describes it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the entry, or <see langword="null"/> when the user's sign-in no longer exists.</returns>
	public async ValueTask<UiUserSession?> TryGetAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(user);

		if (user.FindFirst(SESSION_CLAIM)?.Value is not { Length: > 0 } id)
		{
			return null;
		}

		string? subject = user.FindFirst("sub")?.Value;
		UiUserSession? candidate = _sessions.GetValueOrDefault(id) ?? await RestoreAsync(id, cancellationToken).ConfigureAwait(false);

		if (candidate is null || !string.Equals(candidate.Subject, subject, StringComparison.Ordinal) || candidate.IsEnded)
		{
			return null;
		}

		DateTimeOffset now = timeProvider.GetUtcNow();

		if (persistence is not null && now - candidate.CheckedAt >= options.Value.SessionRevalidationInterval && !await CompareAsync(candidate, now, cancellationToken).ConfigureAwait(false))
		{
			return null;
		}

		if (Remaining(candidate, now) <= TimeSpan.Zero)
		{
			Remove(candidate);
			return null;
		}

		return candidate;
	}

	/// <summary>Finds the entry of a user and counts that as a use.</summary>
	/// <param name="user">The user, as the cookie describes it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the entry, or <see langword="null"/> when the user's sign-in no longer exists.</returns>
	public async ValueTask<UiUserSession?> TryTouchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
	{
		UiUserSession? session = await TryGetAsync(user, cancellationToken).ConfigureAwait(false);

		if (session is null)
		{
			return null;
		}

		DateTimeOffset now = timeProvider.GetUtcNow();
		session.Touch(now);

		if (persistence is not null && now - session.PersistedAt >= options.Value.SessionRevalidationInterval)
		{
			await SaveAsync(session, cancellationToken).ConfigureAwait(false);
		}

		return session;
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
	public async Task EndByIdAsync(string id)
	{
		UiUserSession? session = _sessions.GetValueOrDefault(id) ?? await RestoreAsync(id, CancellationToken.None).ConfigureAwait(false);

		if (session is not null)
		{
			await EndAsync(session).ConfigureAwait(false);
		}
	}

	/// <summary>Ends every sign-in that came from one session of the identity provider.</summary>
	/// <param name="issuer">The <c>iss</c> claim of the identity tokens.</param>
	/// <param name="providerSessionId">The <c>sid</c> claim of the identity tokens.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="false"/> when the persistence could not be searched or one of the sign-ins
	/// could not be removed from it, so that another node may still use one.
	/// </returns>
	public async Task<bool> EndByProviderSessionAsync(string issuer, string providerSessionId)
	{
		HashSet<string> ids = new(
			_sessions.Values
				.Where(session => session.ProviderSession is { } provider
					&& string.Equals(provider.Issuer, issuer, StringComparison.Ordinal)
					&& string.Equals(provider.SessionId, providerSessionId, StringComparison.Ordinal))
				.Select(static session => session.Id),
			StringComparer.Ordinal);

		bool complete = true;

		// The sign-ins of other nodes, which the memory of this one cannot list.
		if (persistence is not null)
		{
			try
			{
				ids.UnionWith(await persistence.FindByProviderSessionAsync(issuer, providerSessionId).ConfigureAwait(false));
			}
			catch (Exception exception) when (exception is not OperationCanceledException)
			{
				LogPersistenceFailed(logger, "find", exception);
				complete = false;
			}
		}

		await Task.WhenAll(ids.Select(EndByIdAsync)).ConfigureAwait(false);

		// Ending logs and goes on when the persistence fails, so each entry is removed once more to learn whether it is gone.
		foreach (string id in ids)
		{
			complete &= await RemovePersistedAsync(id).ConfigureAwait(false);
		}

		return complete;
	}

	/// <inheritdoc/>
	public async Task StoreTokenAsync(ClaimsPrincipal user, UserToken token, UserTokenRequestParameters? parameters = null, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(user);
		ArgumentNullException.ThrowIfNull(token);

		// Also for a sign-in that ended while its token was being refreshed: it stays ended, as nothing reads it any
		// more, but the newest refresh token is the one to revoke.
		if (TryFind(user, out UiUserSession? session))
		{
			session.Write(KeyOf(parameters), token);

			if (!session.IsEnded)
			{
				await SaveAsync(session, ct).ConfigureAwait(false);
			}
		}
	}

	/// <inheritdoc/>
	public async Task<TokenResult<TokenForParameters>> GetTokenAsync(ClaimsPrincipal user, UserTokenRequestParameters? parameters = null, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(user);

		UiUserSession? session = await TryGetAsync(user, ct).ConfigureAwait(false);

		if (session is null)
		{
			return TokenResult.Failure(SESSION_ENDED);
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

		return result;
	}

	/// <inheritdoc/>
	public async Task ClearTokenAsync(ClaimsPrincipal user, UserTokenRequestParameters? parameters = null, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(user);

		if (await TryGetAsync(user, ct).ConfigureAwait(false) is { } session)
		{
			Remove(session);
		}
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

	private void CheckExpiry(object? state) => _ = CheckExpiryAsync((UiUserSession)state!);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nobody awaits this method, so whatever fails has to end here.")]
	private async Task CheckExpiryAsync(UiUserSession session)
	{
		DateTimeOffset now = timeProvider.GetUtcNow();
		TimeSpan remaining = Remaining(session, now);

		// Another node may have used the sign-in since: its use is in the persistence.
		if (remaining <= TimeSpan.Zero && persistence is not null && !session.IsEnded)
		{
			try
			{
				if (!await CompareAsync(session, now, CancellationToken.None).ConfigureAwait(false))
				{
					return;
				}

				remaining = Remaining(session, now);
			}
			catch (Exception exception)
			{
				LogPersistenceFailed(logger, "load", exception);
			}
		}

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
			await RemovePersistedAsync(session.Id).ConfigureAwait(false);
		}
		finally
		{
			_sessions.TryRemove(session.Id, out _);
			session.RefreshGate.Release();
			session.CompleteRelease();
		}
	}

	// The sign-in ended on another node, which revoked the refresh token and forgot the entry: here it only stops.
	private void EndWithoutRevoking(UiUserSession session)
	{
		if (session.TryEnd())
		{
			_sessions.TryRemove(session.Id, out _);
			session.CompleteRelease();
		}
	}

	private DateTimeOffset ExpiresAt(UiUserSession session)
	{
		// A use is written at most once per interval, so the stored time may lag by one: the entry outlives the sign-in by that much,
		// and every node holds the exact timeouts itself.
		DateTimeOffset byIdle = session.LastUsed + options.Value.SessionIdleTimeout + options.Value.SessionRevalidationInterval;
		DateTimeOffset byLifetime = session.SignedInAt + options.Value.SessionMaximumLifetime;

		return byIdle < byLifetime ? byIdle : byLifetime;
	}

	private async Task SaveAsync(UiUserSession session, CancellationToken cancellationToken)
	{
		if (persistence is null)
		{
			return;
		}

		try
		{
			await persistence.SaveAsync(session.ToSnapshot(ExpiresAt(session)), cancellationToken).ConfigureAwait(false);
			session.MarkPersisted(timeProvider.GetUtcNow());
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// Counted as an attempt, so that a cache that is down costs one failed write per interval, not one per request.
			session.MarkPersisted(timeProvider.GetUtcNow(), succeeded: false);
			LogPersistenceFailed(logger, "save", exception);
		}
	}

	private async Task<bool> RemovePersistedAsync(string id)
	{
		if (persistence is null)
		{
			return true;
		}

		try
		{
			await persistence.RemoveAsync(id).ConfigureAwait(false);
			return true;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			LogPersistenceFailed(logger, "remove", exception);
			return false;
		}
	}

	private async Task<UiSessionSnapshot?> LoadAsync(string id, CancellationToken cancellationToken)
	{
		if (persistence is null)
		{
			return null;
		}

		try
		{
			return await persistence.LoadAsync(id, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			LogPersistenceFailed(logger, "load", exception);
			return null;
		}
	}

	// A sign-in that this node does not know, from the persistence; the one that another node made, or this one before a restart.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sign-in owns the timer and disposes it when it ends.")]
	private async Task<UiUserSession?> RestoreAsync(string id, CancellationToken cancellationToken)
	{
		UiSessionSnapshot? snapshot = await LoadAsync(id, cancellationToken).ConfigureAwait(false);
		DateTimeOffset now = timeProvider.GetUtcNow();

		if (snapshot is null || snapshot.ExpiresAt <= now)
		{
			return null;
		}

		UiUserSession session = UiUserSession.FromSnapshot(snapshot, now);

		if (Remaining(session, now) <= TimeSpan.Zero)
		{
			return null;
		}

		session.WatchExpiry(timeProvider.CreateTimer(CheckExpiry, session, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan));

		// Two requests may have loaded it at once: one entry wins, and the timer of the other goes.
		UiUserSession winner = _sessions.GetOrAdd(id, session);

		if (!ReferenceEquals(winner, session))
		{
			session.StopExpiry();
			return winner;
		}

		session.ScheduleExpiry(TimerDelay(Remaining(session, now)));
		return session;
	}

	// Compares a live sign-in with the persistence. False when another node ended it, which ends it here too.
	private async Task<bool> CompareAsync(UiUserSession session, DateTimeOffset now, CancellationToken cancellationToken)
	{
		session.MarkChecked(now);

		if (persistence is null)
		{
			return true;
		}

		UiSessionSnapshot? snapshot;

		try
		{
			snapshot = await persistence.LoadAsync(session.Id, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// Not knowing is no reason to sign a healthy node's user out.
			LogPersistenceFailed(logger, "load", exception);
			return true;
		}

		if (snapshot is null && !session.IsPersisted)
		{
			// Never written, because every write failed: nobody ended it, so it is written again.
			await SaveAsync(session, cancellationToken).ConfigureAwait(false);
			return true;
		}

		if (snapshot is null || snapshot.ExpiresAt <= now)
		{
			EndWithoutRevoking(session);
			return false;
		}

		session.Adopt(snapshot);
		return true;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever fails, the sign-in still has to be removed from the persistence.")]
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
		catch (Exception exception)
		{
			// The identity provider cannot be asked, or offers no revocation. The sign-in ends here all the same.
			LogRevocationFailed(logger, exception);
		}
	}

	[LoggerMessage(LogLevel.Warning, "The sign-in persistence failed to {Operation} a sign-in; this node goes on from its own memory.")]
	private static partial void LogPersistenceFailed(ILogger logger, string operation, Exception exception);

	[LoggerMessage(LogLevel.Warning, "The refresh token of a sign-in could not be revoked.")]
	private static partial void LogRevocationFailed(ILogger logger, Exception exception);
}
