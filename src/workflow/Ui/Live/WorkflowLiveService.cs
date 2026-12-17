// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// The live service of one browser tab: at most one events stream, the timer that stands in for it, the user's choice
/// between them and the pause while the tab is hidden.
/// </summary>
/// <remarks>
/// <para>
/// <strong>What runs.</strong> A subscription to an instance starts a <em>session</em>, which decides what to do from the
/// user's choice, whether the stream is offered, whether the tab can be seen and whether the user is still signed in. The
/// decision is taken again whenever one of them changes: a session is a loop over plans, and a change cancels the plan
/// that runs. A plan is to wait (off, hidden, signed out), to poll at an interval, or to follow the stream with polling
/// at the default interval while it is down.
/// </para>
/// <para>
/// <strong>What a subscriber is asked.</strong> One handler at a time, never two at once: signals that arrive while a
/// read runs are merged into one more read afterwards, a timer starts only once the read it asked for has ended, and the
/// strongest reason wins (a resync over a change over a poll).
/// </para>
/// <para>
/// <strong>Tokens in a circuit.</strong> The stream and the timer read through the same client as a click handler does.
/// Its credential comes from the circuit's authentication state and the server's token store at the moment of each
/// request, never from the HTTP request that started the circuit, so a request made from a timer a day later gets a fresh
/// token when the old one has expired. A stream carries the credential it was opened with, which the API checks once, so
/// an access token that expires while a stream is open does not end it. A stream that outlives the sign-in is closed here:
/// the service stops when the scope's <see cref="UiSessionState"/> reports a sign-in is needed or the authentication
/// state turns anonymous, and a <c>401</c> on opening the stream does the same.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed partial class WorkflowLiveService : IWorkflowLiveService, IAsyncDisposable
{
	/// <summary>The script of the component kit that reports when the tab is hidden or shown.</summary>
	public const string VISIBILITY_SCRIPT = "./_content/GoldBull.Ui/ui.js";

	/// <summary>How long a stream may take to answer with its first item before it counts as failed.</summary>
	public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);

	/// <summary>The pause before the first attempt to open the stream again.</summary>
	public static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(1);

	/// <summary>The longest pause between attempts to open the stream.</summary>
	public static readonly TimeSpan LongestRetry = TimeSpan.FromSeconds(30);

	/// <summary>How often a subscriber that is not told about everything by the stream is asked while the stream is open.</summary>
	public static readonly TimeSpan TimedInterval = TimeSpan.FromSeconds(3);

	private static readonly TimeSpan _serverDefaultInterval = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan _browserDefaultInterval = TimeSpan.FromSeconds(5);

	private readonly Lock _gate = new();
	private readonly IWorkflowApiClient _client;
	private readonly WorkflowPermissionProvider _permissions;
	private readonly WorkflowHubSelection _hubs;
	private readonly IJSRuntime _runtime;
	private readonly IUiPreferenceStore _preferences;
	private readonly TimeProvider _clock;
	private readonly UiSessionState? _sessionState;
	private readonly AuthenticationStateProvider? _authentication;
	private readonly ILogger _logger;
	private readonly TimeSpan _defaultInterval;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly CancellationToken _lifetimeToken;

	private WorkflowLiveChoice _choice = WorkflowLiveChoice.Live;
	private WorkflowLiveState _published;
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A session disposes itself when its loop has ended, which ending it brings about.")]
	private Session? _current;
	private Task? _started;
	private (string TaskHub, Task Read)? _capabilities;
	private bool _pushCapable;
	private bool _pushRefused;
	private bool _visible = true;
	private bool _signInRequired;
	private bool _disposed;
	private long _streamItems;
	private long _plansStarted;
	private IJSObjectReference? _module;
	private IJSObjectReference? _watcher;
	private DotNetObjectReference<WorkflowLiveService>? _self;

	/// <summary>Initializes the service of a tab.</summary>
	/// <param name="client">Opens the events stream, for the same user as the screens read with.</param>
	/// <param name="permissions">Tells whether the API offers the events stream.</param>
	/// <param name="hubs">The selected task hub, whose change drops what was learned about the API.</param>
	/// <param name="runtime">The script runtime of the tab.</param>
	/// <param name="preferences">Remembers the user's choice.</param>
	/// <param name="clock">The clock every timer and pause is made with.</param>
	/// <param name="sessionState">Tells that the user has to sign in again, or <see langword="null"/> where nothing does.</param>
	/// <param name="authentication">Tells that the user turned anonymous, or <see langword="null"/> where nothing does.</param>
	/// <param name="logger">The logger, or <see langword="null"/> for none.</param>
	/// <param name="defaultInterval">The interval used where the stream is not available or is down, or <see langword="null"/> for 2 seconds on the server and 5 seconds in the browser.</param>
	public WorkflowLiveService(
		IWorkflowApiClient client,
		WorkflowPermissionProvider permissions,
		WorkflowHubSelection hubs,
		IJSRuntime runtime,
		IUiPreferenceStore preferences,
		TimeProvider clock,
		UiSessionState? sessionState,
		AuthenticationStateProvider? authentication,
		ILogger? logger = null,
		TimeSpan? defaultInterval = null)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(permissions);
		ArgumentNullException.ThrowIfNull(hubs);
		ArgumentNullException.ThrowIfNull(runtime);
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(clock);

		_client = client;
		_permissions = permissions;
		_hubs = hubs;
		_runtime = runtime;
		_preferences = preferences;
		_clock = clock;
		_sessionState = sessionState;
		_authentication = authentication;
		_logger = logger ?? NullLogger.Instance;
		_defaultInterval = defaultInterval ?? (OperatingSystem.IsBrowser() ? _browserDefaultInterval : _serverDefaultInterval);
		_lifetimeToken = _lifetime.Token;

		_hubs.Switching += OnHubSwitching;

		if (_sessionState is not null)
		{
			_sessionState.Changed += OnSessionStateChanged;
			_signInRequired = _sessionState.SignInRequired;
		}

		if (_authentication is not null)
		{
			_authentication.AuthenticationStateChanged += OnAuthenticationStateChanged;
		}

		_published = ComputeState();
	}

	/// <inheritdoc/>
	public event EventHandler? StateChanged;

	/// <inheritdoc/>
	public WorkflowLiveState State => Volatile.Read(ref _published);

	/// <inheritdoc/>
	public async Task InitializeAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			await InitializeCoreAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			// The tab ended while the service was starting, which is an ordinary end and not the caller's cancellation.
		}
	}

	/// <inheritdoc/>
	public async Task SetChoiceAsync(WorkflowLiveChoice choice, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(choice);

		// What was remembered is read first, so that it cannot replace what is chosen now.
		await InitializeAsync(cancellationToken).ConfigureAwait(false);

		Session? session;
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_choice = choice;
			session = _current;
		}

		Replan(session);
		PublishState();

		await WorkflowLiveChoiceStorage.TryWriteAsync(_preferences, choice, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public IDisposable Subscribe(string taskHub, string instanceId, WorkflowLiveRefreshHandler handler, WorkflowLiveSubscriptionOptions? options = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(taskHub);
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentNullException.ThrowIfNull(handler);

		Session? replaced = null;
		Session session;
		Subscription subscription;
		bool start = false;

		lock (_gate)
		{
			if (_disposed)
			{
				return NoSubscription.Instance;
			}

			if (_current is { } followed
				&& string.Equals(followed.TaskHub, taskHub, StringComparison.Ordinal)
				&& string.Equals(followed.InstanceId, instanceId, StringComparison.Ordinal))
			{
				session = followed;
			}
			else
			{
				// One stream per tab: the instance that was followed is let go first.
				replaced = _current;
				session = new Session(taskHub, instanceId);
				_current = session;
				start = true;
			}

			subscription = new Subscription(this, session, handler, options ?? new WorkflowLiveSubscriptionOptions());
			session.Subscribers.Add(subscription);
		}

		if (replaced is not null)
		{
			End(replaced);
		}

		if (start)
		{
			_ = Task.Run(() => RunAsync(session), CancellationToken.None);
		}
		else if (subscription.Options.PollsWhenOff)
		{
			// A subscriber that polls when the user chose Off changes what the session does.
			Replan(session);
		}

		PublishState();

		return subscription;
	}

	/// <summary>
	/// Records that the browser tab was hidden or shown. The script of the component kit calls it.
	/// </summary>
	/// <param name="visible">Whether the tab can be seen.</param>
	/// <returns>A task that is already complete.</returns>
	[JSInvokable]
	public Task SetVisibilityAsync(bool visible)
	{
		Session? session;
		lock (_gate)
		{
			if (_disposed || _visible == visible)
			{
				return Task.CompletedTask;
			}

			_visible = visible;
			session = _current;
		}

		Replan(session);
		PublishState();

		return Task.CompletedTask;
	}

	/// <summary>Ends the service with its tab: the stream and the timers stop, and the script is let go.</summary>
	/// <returns>A task that completes once the browser has been told to stop reporting.</returns>
	public async ValueTask DisposeAsync()
	{
		Session? session;
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			session = _current;
			_current = null;
		}

		_hubs.Switching -= OnHubSwitching;

		if (_sessionState is not null)
		{
			_sessionState.Changed -= OnSessionStateChanged;
		}

		if (_authentication is not null)
		{
			_authentication.AuthenticationStateChanged -= OnAuthenticationStateChanged;
		}

		if (session is not null)
		{
			End(session);
		}

		await _lifetime.CancelAsync().ConfigureAwait(false);

		try
		{
			if (_watcher is not null)
			{
				await _watcher.InvokeVoidAsync("dispose").ConfigureAwait(false);
				await _watcher.DisposeAsync().ConfigureAwait(false);
			}

			if (_module is not null)
			{
				await _module.DisposeAsync().ConfigureAwait(false);
			}
		}
		catch (JSException)
		{
			// Nothing left to stop.
		}
		catch (JSDisconnectedException)
		{
			// The circuit is gone, and the listener with it.
		}

		_self?.Dispose();
		_lifetime.Dispose();
	}

	/// <summary>Gets how many plans sessions have started, which a test waits on to know that a session is running and not only about to.</summary>
	internal long PlansStarted => Interlocked.Read(ref _plansStarted);

	/// <summary>Gets how many items of the stream were read, which a test waits on instead of guessing how long reading takes.</summary>
	internal long StreamItems => Interlocked.Read(ref _streamItems);

	/// <summary>Gets whether the stream can be used: the API offers it to this user and has not refused it since.</summary>
	/// <remarks>Called under the lock.</remarks>
	private bool PushUsable => _pushCapable && !_pushRefused;

	[LoggerMessage(LogLevel.Warning, "The events stream of workflow instance '{instanceId}' failed; the screen is read on a timer until it opens again.")]
	private static partial void LogStreamFailed(ILogger logger, string instanceId, Exception exception);

	[LoggerMessage(LogLevel.Error, "Following workflow instance '{instanceId}' stopped because of an unexpected failure.")]
	private static partial void LogSessionFailed(ILogger logger, string instanceId, Exception exception);

	[LoggerMessage(LogLevel.Warning, "What the browser remembers and what the API offers could not be read; the defaults apply.")]
	private static partial void LogStartFailed(ILogger logger, Exception exception);

	[LoggerMessage(LogLevel.Warning, "A screen that follows workflow instance '{instanceId}' threw while it was read again.")]
	private static partial void LogHandlerFailed(ILogger logger, string instanceId, Exception exception);

	[LoggerMessage(LogLevel.Warning, "Whether the user is still signed in could not be told; the screens keep their updates.")]
	private static partial void LogSignInUnknown(ILogger logger, Exception exception);
}
