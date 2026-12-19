// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// The authentication state of a circuit, which turns anonymous as soon as the sign-in behind it ends, however it ends.
/// </summary>
/// <remarks>
/// <para>
/// It listens to the sign-in, and checks it periodically as well. A check does not count as a use, so an open but idle
/// page does not keep its sign-in alive.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed partial class UiRevalidatingAuthenticationStateProvider : RevalidatingServerAuthenticationStateProvider
{
	private readonly Lock _lock = new();
	private readonly ILogger<UiRevalidatingAuthenticationStateProvider> _logger;
	private readonly UiShellServerSettings _settings;
	private readonly IOptions<UiShellServerOptions> _options;
	private readonly UiUserSessionStore _sessions;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
		Justification = "Unregistered instead: disposing would wait for a running callback, which takes the same lock.")]
	private CancellationTokenRegistration _signInEnd;

	private bool _disposed;

	/// <summary>Creates the provider of one scope.</summary>
	/// <param name="loggerFactory">The logger factory.</param>
	/// <param name="settings">How users sign in.</param>
	/// <param name="options">How often to check.</param>
	/// <param name="sessions">The sign-ins; unused for the fixed user of development.</param>
	public UiRevalidatingAuthenticationStateProvider(
		ILoggerFactory loggerFactory,
		UiShellServerSettings settings,
		IOptions<UiShellServerOptions> options,
		UiUserSessionStore sessions)
		: base(loggerFactory)
	{
		_settings = settings;
		_options = options;
		_sessions = sessions;
		_logger = loggerFactory.CreateLogger<UiRevalidatingAuthenticationStateProvider>();
		AuthenticationStateChanged += OnAuthenticationStateChanged;
	}

	/// <inheritdoc/>
	protected override TimeSpan RevalidationInterval => _options.Value.SessionRevalidationInterval;

	/// <inheritdoc/>
	protected override async Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(authenticationState);

		return _settings.AuthenticationMode == UiAuthenticationMode.Development
			|| authenticationState.User.Identity?.IsAuthenticated != true
			|| await _sessions.TryGetAsync(authenticationState.User, cancellationToken).ConfigureAwait(false) is not null;
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			AuthenticationStateChanged -= OnAuthenticationStateChanged;

			lock (_lock)
			{
				_disposed = true;
				_signInEnd.Unregister();
			}
		}

		base.Dispose(disposing);
	}

	private void OnAuthenticationStateChanged(Task<AuthenticationState> authenticationState) => _ = FollowSignInAsync(authenticationState);

	[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The state is the one the host has just announced.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Nobody awaits this method, so whatever the state task fails with has to end here.")]
	private async Task FollowSignInAsync(Task<AuthenticationState> authenticationState)
	{
		ClaimsPrincipal user;

		try
		{
			user = (await authenticationState.ConfigureAwait(false)).User;
		}
		catch (Exception exception)
		{
			LogStateFailed(_logger, exception);
			return;
		}

		CancellationToken ended = await _sessions.TryGetAsync(user).ConfigureAwait(false) is { } session ? session.Ended : CancellationToken.None;

		lock (_lock)
		{
			_signInEnd.Unregister();
			_signInEnd = _disposed
				? default
				: ended.Register(static provider => ((UiRevalidatingAuthenticationStateProvider)provider!).TurnAnonymous(), this);
		}
	}

	private void TurnAnonymous()
		=> SetAuthenticationState(Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()))));

	[LoggerMessage(LogLevel.Warning, "The authentication state of a circuit could not be read, so it keeps following the sign-in it knew.")]
	private static partial void LogStateFailed(ILogger logger, Exception exception);
}
