// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;

namespace GoldBull.Ui.Shell.Server.Tokens;

/// <summary>
/// One sign-in: its refresh token, its identity token, one access token per kind of request, and the signal that it
/// ended.
/// </summary>
/// <param name="id">The identifier that the sign-in cookie carries.</param>
/// <param name="subject">The <c>sub</c> claim of the user.</param>
/// <param name="now">When the sign-in happened.</param>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
	Justification = "A SemaphoreSlim whose wait handle is never taken and a token source without a timer hold nothing to release; the expiry timer is disposed when the sign-in ends.")]
internal sealed class UiUserSession(string id, string subject, DateTimeOffset now)
{
	private readonly Lock _lock = new();
	private readonly Dictionary<(string? Resource, string? Scope), UserToken> _accessTokens = [];
	private readonly CancellationTokenSource _ended = new();
	private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private RefreshToken? _refreshToken;
	private string? _identityToken;
	private DateTimeOffset _lastUsed = now;
	private DateTimeOffset _persistedAt = now;
	private DateTimeOffset _checkedAt = now;
	private bool _isPersisted;
	private ITimer? _expiry;
	private int _isEnded;

	/// <summary>Gets the identifier that the sign-in cookie carries.</summary>
	public string Id { get; } = id;

	/// <summary>Gets the <c>sub</c> claim of the user.</summary>
	public string Subject { get; } = subject;

	/// <summary>Gets when the user signed in, from which the maximum lifetime counts; no use changes it.</summary>
	public DateTimeOffset SignedInAt { get; } = now;

	/// <summary>Gets what the identity provider calls its own session behind this sign-in, when it says so.</summary>
	public (string Issuer, string SessionId)? ProviderSession { get; init; }

	/// <summary>Gets the signal that the sign-in ended, on which everything that still serves it stops.</summary>
	public CancellationToken Ended => _ended.Token;

	/// <summary>Gets a value indicating whether the sign-in ended.</summary>
	public bool IsEnded => Volatile.Read(ref _isEnded) != 0;

	/// <summary>Gets what completes once the refresh token of the ended sign-in has been revoked and forgotten.</summary>
	[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The task of this sign-in's own completion source.")]
	public Task Released => _released.Task;

	/// <summary>
	/// Gets the gate that lets one token request of this sign-in run at a time, so that a rotated refresh token is never
	/// presented twice.
	/// </summary>
	public SemaphoreSlim RefreshGate { get; } = new(1, 1);

	/// <summary>Gets the newest refresh token, or <see langword="null"/> when there is none.</summary>
	public RefreshToken? CurrentRefreshToken
	{
		get
		{
			lock (_lock)
			{
				return _refreshToken;
			}
		}
	}

	/// <summary>Gets the identity token to name at sign-out.</summary>
	public string? IdentityToken
	{
		get
		{
			lock (_lock)
			{
				return _identityToken;
			}
		}
	}

	/// <summary>Gets when the sign-in was last used.</summary>
	public DateTimeOffset LastUsed
	{
		get
		{
			lock (_lock)
			{
				return _lastUsed;
			}
		}
	}

	/// <summary>Gets when the sign-in was last written to, or read from, the persistence, so that a use is not written on every request.</summary>
	public DateTimeOffset PersistedAt
	{
		get
		{
			lock (_lock)
			{
				return _persistedAt;
			}
		}
	}

	/// <summary>Gets when this node last compared the sign-in with the persistence, which is how it learns that another node ended it.</summary>
	public DateTimeOffset CheckedAt
	{
		get
		{
			lock (_lock)
			{
				return _checkedAt;
			}
		}
	}

	/// <summary>Gets a value indicating whether a write of this sign-in to the persistence ever succeeded, or it was read from there.</summary>
	public bool IsPersisted
	{
		get
		{
			lock (_lock)
			{
				return _isPersisted;
			}
		}
	}

	/// <summary>Records an attempt to write the sign-in to the persistence.</summary>
	/// <param name="when">When.</param>
	/// <param name="succeeded">Whether the persistence took it.</param>
	public void MarkPersisted(DateTimeOffset when, bool succeeded = true)
	{
		lock (_lock)
		{
			_persistedAt = when;
			_isPersisted |= succeeded;
		}
	}

	/// <summary>Records that the sign-in was compared with the persistence.</summary>
	/// <param name="when">When.</param>
	public void MarkChecked(DateTimeOffset when)
	{
		lock (_lock)
		{
			_checkedAt = when;
		}
	}

	/// <summary>Describes the sign-in for the persistence.</summary>
	/// <param name="expiresAt">The time after which no node may use the sign-in.</param>
	/// <returns>The snapshot.</returns>
	public UiSessionSnapshot ToSnapshot(DateTimeOffset expiresAt)
	{
		lock (_lock)
		{
			return new UiSessionSnapshot
			{
				Id = Id,
				Subject = Subject,
				SignedInAt = SignedInAt,
				LastUsed = _lastUsed,
				ExpiresAt = expiresAt,
				ProviderIssuer = ProviderSession?.Issuer,
				ProviderSessionId = ProviderSession?.SessionId,
				IdentityToken = _identityToken,
				ClientId = _accessTokens.Values.Select(static token => token.ClientId.ToString()).FirstOrDefault(),
				RefreshToken = _refreshToken?.ToString(),
				AccessTokens =
				[
					.. _accessTokens.Select(static entry => new UiAccessTokenSnapshot(
						entry.Key.Resource,
						entry.Key.Scope,
						entry.Value.AccessToken.ToString(),
						entry.Value.AccessTokenType?.ToString(),
						entry.Value.Expiration,
						entry.Value.Scope?.ToString())),
				],
			};
		}
	}

	/// <summary>Makes the sign-in that a snapshot describes, for this node.</summary>
	/// <param name="snapshot">The snapshot.</param>
	/// <param name="now">When it is read.</param>
	/// <returns>A sign-in with a gate, a signal and a timer of its own.</returns>
	public static UiUserSession FromSnapshot(UiSessionSnapshot snapshot, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		UiUserSession session = new(snapshot.Id, snapshot.Subject, snapshot.SignedInAt)
		{
			ProviderSession = snapshot.ProviderIssuer is { } issuer && snapshot.ProviderSessionId is { } providerSessionId ? (issuer, providerSessionId) : null,
		};

		session.Adopt(snapshot);
		// As old as the last use it holds, so that the first use on this node is written.
		session.MarkPersisted(snapshot.LastUsed);
		session.MarkChecked(now);

		return session;
	}

	/// <summary>
	/// Takes over what another node wrote: a later use, and the tokens when they are newer than the ones held, so that this
	/// node never presents a refresh token that the other one has already rotated.
	/// </summary>
	/// <param name="snapshot">The snapshot that the persistence holds.</param>
	public void Adopt(UiSessionSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		lock (_lock)
		{
			if (snapshot.LastUsed > _lastUsed)
			{
				_lastUsed = snapshot.LastUsed;
			}

			DateTimeOffset held = _accessTokens.Count == 0 ? DateTimeOffset.MinValue : _accessTokens.Values.Max(static token => token.Expiration);
			DateTimeOffset offered = snapshot.AccessTokens.Count == 0 ? DateTimeOffset.MinValue : snapshot.AccessTokens.Max(static token => token.Expiry);

			if (offered <= held && _accessTokens.Count > 0)
			{
				return;
			}

			ClientId clientId = ClientId.Parse(string.IsNullOrEmpty(snapshot.ClientId) ? "ui" : snapshot.ClientId);

			_accessTokens.Clear();

			foreach (UiAccessTokenSnapshot entry in snapshot.AccessTokens)
			{
				_accessTokens[(entry.Resource, entry.Scope)] = new UserToken
				{
					AccessToken = AccessToken.Parse(entry.AccessToken),
					AccessTokenType = AccessTokenType.ParseOrDefault(entry.TokenType),
					ClientId = clientId,
					Expiration = entry.Expiry,
					RefreshToken = string.IsNullOrEmpty(snapshot.RefreshToken) ? null : RefreshToken.Parse(snapshot.RefreshToken),
					Scope = Scope.ParseOrDefault(entry.ScopeText),
				};
			}

			_refreshToken = string.IsNullOrEmpty(snapshot.RefreshToken) ? null : RefreshToken.Parse(snapshot.RefreshToken);
			_identityToken = snapshot.IdentityToken;
		}
	}

	/// <summary>Records a use of the sign-in.</summary>
	/// <param name="when">When it happened.</param>
	public void Touch(DateTimeOffset when)
	{
		lock (_lock)
		{
			_lastUsed = when;
		}
	}

	/// <summary>Marks the sign-in as ended, which cancels <see cref="Ended"/> and stops the expiry timer.</summary>
	/// <returns><see langword="true"/> for the one call that ended it.</returns>
	public bool TryEnd()
	{
		if (Interlocked.Exchange(ref _isEnded, 1) != 0)
		{
			return false;
		}

		StopExpiry();
		// The token is cancelled at once; whoever listens is told on another thread, not on the caller's.
		_ = _ended.CancelAsync();
		return true;
	}

	/// <summary>Records that the ended sign-in is forgotten.</summary>
	public void CompleteRelease() => _released.TrySetResult();

	/// <summary>Hands over the timer that ends an expired sign-in.</summary>
	/// <param name="timer">The timer, which the sign-in disposes.</param>
	public void WatchExpiry(ITimer timer)
	{
		lock (_lock)
		{
			_expiry = timer;
		}
	}

	/// <summary>Sets when the expiry timer looks again.</summary>
	/// <param name="due">How long from now.</param>
	public void ScheduleExpiry(TimeSpan due)
	{
		lock (_lock)
		{
			_expiry?.Change(due, Timeout.InfiniteTimeSpan);
		}
	}

	/// <summary>Disposes the expiry timer.</summary>
	public void StopExpiry()
	{
		lock (_lock)
		{
			_expiry?.Dispose();
			_expiry = null;
		}
	}

	/// <summary>Reads the access token of one kind of request and the refresh token.</summary>
	/// <param name="key">The resource and scope of the request.</param>
	/// <returns>The tokens, each <see langword="null"/> when there is none.</returns>
	public (UserToken? AccessToken, RefreshToken? RefreshToken) Read((string? Resource, string? Scope) key)
	{
		lock (_lock)
		{
			return (_accessTokens.GetValueOrDefault(key), _refreshToken);
		}
	}

	/// <summary>Stores a token response.</summary>
	/// <param name="key">The resource and scope of the request.</param>
	/// <param name="token">The access token with the refresh and identity tokens that came with it.</param>
	public void Write((string? Resource, string? Scope) key, UserToken token)
	{
		lock (_lock)
		{
			_accessTokens[key] = token;

			// A response without them keeps the ones from before.
			if (token.RefreshToken is { } refreshToken)
			{
				_refreshToken = refreshToken;
			}

			if (token.IdentityToken is { } identityToken)
			{
				_identityToken = identityToken.ToString();
			}
		}
	}

	/// <summary>Keeps the identity token of the sign-in.</summary>
	/// <param name="identityToken">The identity token.</param>
	public void SetIdentityToken(string identityToken)
	{
		lock (_lock)
		{
			_identityToken = identityToken;
		}
	}
}
