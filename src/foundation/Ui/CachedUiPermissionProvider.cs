// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;

namespace GoldBull.Ui;

/// <summary>
/// A permission provider that looks up everything the current user may do once and answers from that until the user
/// changes.
/// </summary>
/// <remarks>
/// <para>
/// A module derives from it, implements the lookup and registers the type as its scoped
/// <see cref="IUiPermissionProvider"/>. Questions asked while a lookup is running share it. A question that can be
/// answered without waiting is answered at once, so that a component rendering for the first time needs no second pass.
/// </para>
/// <para>
/// Only a lookup that succeeded is kept: after a failure or a cancellation the next question looks up again. What was
/// kept is dropped when the authentication state changes, when another identity is seen, and on
/// <see cref="Invalidate"/>.
/// </para>
/// <para>
/// A lookup that takes longer than <see cref="LookupTimeout"/> fails with a <see cref="TimeoutException"/>. A server
/// renders a page only once what the page waits for has answered, so a backend that never does would otherwise hold up
/// every page that asks.
/// </para>
/// </remarks>
public abstract class CachedUiPermissionProvider : IUiPermissionProvider, IDisposable
{
	private readonly AuthenticationStateProvider _authenticationStateProvider;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly Lock _gate = new();
	private volatile int _generation;
	private Lookup? _lookup;
	private bool _disposed;

	/// <summary>
	/// Initializes the provider and starts watching for changes of the authentication state.
	/// </summary>
	/// <param name="authenticationStateProvider">Tells who the current user is.</param>
	/// <exception cref="ArgumentNullException"><paramref name="authenticationStateProvider"/> is <see langword="null"/>.</exception>
	protected CachedUiPermissionProvider(AuthenticationStateProvider authenticationStateProvider)
	{
		ArgumentNullException.ThrowIfNull(authenticationStateProvider);

		_authenticationStateProvider = authenticationStateProvider;
		_authenticationStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
	}

	/// <inheritdoc/>
	public event EventHandler? Changed;

	/// <inheritdoc/>
	public abstract string ModuleId { get; }

	/// <summary>
	/// Gets how long a lookup may take before it is given up as failed.
	/// </summary>
	/// <value>Ten seconds by default; <see cref="Timeout.InfiniteTimeSpan"/> waits for as long as the lookup takes.</value>
	protected virtual TimeSpan LookupTimeout => TimeSpan.FromSeconds(10);

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="permission"/> is empty or white space.</exception>
	/// <exception cref="ObjectDisposedException">The provider has been disposed.</exception>
	/// <exception cref="OperationCanceledException">The wait was cancelled, or the lookup itself was.</exception>
	/// <remarks>
	/// <para>
	/// <paramref name="cancellationToken"/> ends the wait of this caller only; a running lookup continues for the others.
	/// An error of the lookup is passed on to everyone who waits for it.
	/// </para>
	/// <para>
	/// An answer that was overtaken by <see cref="Invalidate"/> is discarded and the question is asked again.
	/// </para>
	/// </remarks>
	public async ValueTask<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(permission);

		while (true)
		{
			int generation = _generation;
			AuthenticationState state = await _authenticationStateProvider.GetAuthenticationStateAsync()
				.WaitAsync(cancellationToken)
				.ConfigureAwait(false);
			IReadOnlySet<string> granted = await GetOrStartLookup(state.User)
				.WaitAsync(cancellationToken)
				.ConfigureAwait(false);

			if (generation == _generation)
			{
				return granted.Contains(permission);
			}
		}
	}

	/// <summary>
	/// Drops what was looked up and tells listeners to ask again.
	/// </summary>
	/// <remarks>
	/// Called for a change of the authentication state. A module calls it when something else that its answers depend on
	/// changes, such as the tenant the user is looking at.
	/// </remarks>
	public void Invalidate()
	{
		lock (_gate)
		{
			_generation++;
			_lookup = null;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Releases the provider and cancels a lookup that is still running.
	/// </summary>
	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Looks up every permission the user holds.
	/// </summary>
	/// <param name="user">The user to look up.</param>
	/// <param name="cancellationToken">Cancelled when the provider is disposed, and when <see cref="LookupTimeout"/> has passed.</param>
	/// <returns>A task completing with the names of the permissions the user holds.</returns>
	/// <remarks>
	/// A failure is reported by throwing; returning an empty set instead would be kept as the answer. The method can run
	/// off the renderer's synchronization context. Pass the token on to whatever it calls, so that a lookup that was given
	/// up does not keep a request open.
	/// </remarks>
	protected abstract Task<IReadOnlySet<string>> LoadPermissionsAsync(ClaimsPrincipal user, CancellationToken cancellationToken);

	/// <summary>
	/// Releases what the provider holds.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (!disposing)
		{
			return;
		}

		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_lookup = null;
		}

		_authenticationStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	/// <summary>
	/// Names the identity of a user, or <see langword="null"/> when nothing in it identifies one reliably.
	/// </summary>
	private static string? IdentityOf(ClaimsPrincipal user)
	{
		if (user.Identity is not { IsAuthenticated: true } identity)
		{
			return string.Empty;
		}

		string? subject = user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? identity.Name;

		return subject is null ? null : string.Join('\n', identity.AuthenticationType, user.FindFirst("iss")?.Value, subject);
	}

	private Task<IReadOnlySet<string>> GetOrStartLookup(ClaimsPrincipal user)
	{
		string? identity = IdentityOf(user);
		TaskCompletionSource<IReadOnlySet<string>> completion;
		CancellationToken cancellationToken;

		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			if (_lookup is { } lookup && lookup.Serves(user, identity))
			{
				return lookup.Permissions;
			}

			completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
			cancellationToken = _lifetime.Token;
			_lookup = new Lookup(user, identity, completion.Task);
		}

		// Started outside the lock, so that the derived class never runs inside it. The task ends in the completion source.
		_ = LoadAsync(user, completion, cancellationToken);

		return completion.Task;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Whatever the lookup throws is handed to those who wait for it.")]
	private async Task LoadAsync(ClaimsPrincipal user, TaskCompletionSource<IReadOnlySet<string>> completion, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = new(LookupTimeout);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

		try
		{
			// Waits for the token as well, so that a lookup that ignores it is still given up.
			completion.SetResult(await LoadPermissionsAsync(user, limit.Token).WaitAsync(limit.Token).ConfigureAwait(false));
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			completion.SetException(new TimeoutException($"The permissions of the module {ModuleId} were not looked up within {LookupTimeout}."));
		}
		catch (OperationCanceledException exception)
		{
			completion.SetCanceled(exception.CancellationToken);
		}
		catch (Exception exception)
		{
			completion.SetException(exception);
		}
	}

	private void OnAuthenticationStateChanged(Task<AuthenticationState> state) => Invalidate();

	private sealed record Lookup(ClaimsPrincipal User, string? Identity, Task<IReadOnlySet<string>> Permissions)
	{
		// A failed or cancelled lookup serves nobody, which is what makes the next question look up again.
		public bool Serves(ClaimsPrincipal user, string? identity)
			=> !Permissions.IsFaulted
				&& !Permissions.IsCanceled
				&& (identity is null ? ReferenceEquals(User, user) : string.Equals(Identity, identity, StringComparison.Ordinal));
	}
}
