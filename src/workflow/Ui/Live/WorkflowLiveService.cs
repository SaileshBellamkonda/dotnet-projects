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

	// What the browser remembers and what the API offers, each read once (the second for each task hub).
	private Task InitializeCoreAsync()
	{
		string taskHub = _hubs.Current;
		TaskCompletionSource? startSource = null;
		TaskCompletionSource? capabilitySource = null;
		Task started;
		Task capabilities;

		lock (_gate)
		{
			if (_started is null)
			{
				startSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				_started = startSource.Task;
			}

			started = _started;

			if (_capabilities is not { } known || !string.Equals(known.TaskHub, taskHub, StringComparison.Ordinal))
			{
				capabilitySource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				_capabilities = (taskHub, capabilitySource.Task);
			}

			capabilities = _capabilities.Value.Read;
		}

		// Started outside the lock: both read through the browser or the API, and may complete at once.
		if (startSource is not null)
		{
			_ = CompleteAsync(startSource, StartAsync);
		}

		if (capabilitySource is not null)
		{
			_ = CompleteAsync(capabilitySource, ReadCapabilitiesAsync);
		}

		return Task.WhenAll(started, capabilities);
	}

	// A start that fails leaves the defaults in place: the screens are then read on a timer, which needs nothing from it.
	private async Task CompleteAsync(TaskCompletionSource source, Func<Task> work)
	{
		try
		{
			await work().ConfigureAwait(false);
			source.TrySetResult();
		}
		catch (OperationCanceledException)
		{
			source.TrySetCanceled(_lifetimeToken);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			LogStartFailed(_logger, exception);
			source.TrySetResult();
		}
	}

	// The script that watches the tab, and the choice that was remembered. Neither exists before the tab is interactive.
	private async Task StartAsync()
	{
		try
		{
			_module = await _runtime.InvokeAsync<IJSObjectReference>("import", _lifetimeToken, VISIBILITY_SCRIPT).ConfigureAwait(false);
			_self = DotNetObjectReference.Create(this);
			_watcher = await _module.InvokeAsync<IJSObjectReference>("watchVisibility", _lifetimeToken, _self).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException)
		{
			// Without the script the tab counts as visible, and it is followed whether it can be seen or not.
		}

		WorkflowLiveChoice? remembered = await WorkflowLiveChoiceStorage.TryReadAsync(_preferences, _runtime, _lifetimeToken).ConfigureAwait(false);

		if (remembered is not null)
		{
			Session? session;
			lock (_gate)
			{
				_choice = remembered;
				session = _current;
			}

			Replan(session);
		}

		PublishState();
	}

	// The discovery document says whether the API has the stream, and the user needs the right to read for it.
	private async Task ReadCapabilitiesAsync()
	{
		bool offered;

		try
		{
			offered = await _permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_EVENTS, _lifetimeToken).ConfigureAwait(false)
				&& await _permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_READ, _lifetimeToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (WorkflowApiCall.IsTransportFailure(exception, _lifetimeToken))
		{
			// Better to poll than to wait for an API that cannot say.
			offered = false;
		}
		catch (OperationCanceledException)
		{
			return;
		}

		Session? session;
		lock (_gate)
		{
			_pushCapable = offered;
			_pushRefused = false;
			session = _current;
		}

		Replan(session);
		PublishState();
	}

	// One session follows one instance until its last subscription ends. It never ends by itself.
	private async Task RunAsync(Session session)
	{
		CancellationToken lifetime = session.Token;

		try
		{
			await InitializeAsync(lifetime).ConfigureAwait(false);

			PlanKind? previous = null;

			while (!lifetime.IsCancellationRequested)
			{
				Plan plan;
				CancellationTokenSource planSource;

				lock (_gate)
				{
					plan = Decide(session);
					planSource = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
					session.PlanSource = planSource;

					// What was missed while nothing was followed is read as soon as it is followed again.
					if (previous == PlanKind.Wait && plan.Kind != PlanKind.Wait)
					{
						session.NeedsResync = true;
					}
				}

				previous = plan.Kind;
				Interlocked.Increment(ref _plansStarted);
				PublishState();

				try
				{
					switch (plan.Kind)
					{
						case PlanKind.Poll:
							await PollAsync(session, plan.Interval, planSource.Token).ConfigureAwait(false);
							break;

						case PlanKind.Push:
							await PushAsync(session, planSource.Token).ConfigureAwait(false);
							break;

						default:
							await new TaskCompletionSource().Task.WaitAsync(planSource.Token).ConfigureAwait(false);
							break;
					}
				}
				catch (OperationCanceledException) when (!lifetime.IsCancellationRequested)
				{
					// The plan changed, which is why it was canceled.
				}
				finally
				{
					lock (_gate)
					{
						if (ReferenceEquals(session.PlanSource, planSource))
						{
							session.PlanSource = null;
						}
					}

					planSource.Dispose();
				}
			}
		}
		catch (OperationCanceledException)
		{
			// The tab left the instance.
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A bug here stops following, which is better than ending the circuit.
			LogSessionFailed(_logger, session.InstanceId, exception);
		}
		finally
		{
			session.Dispose();
		}
	}

	// What to do now, from what the user chose and what the tab and the API allow. Called under the lock.
	private Plan Decide(Session session)
	{
		if (_signInRequired)
		{
			return new Plan(PlanKind.Wait, WorkflowLiveMode.SignInRequired, null);
		}

		if (session.Gone)
		{
			return new Plan(PlanKind.Wait, WorkflowLiveMode.Idle, null);
		}

		bool polls = _choice.IsOff && session.Subscribers.Any(static subscription => subscription.Options.PollsWhenOff);

		if (_choice.IsOff && !polls)
		{
			return new Plan(PlanKind.Wait, WorkflowLiveMode.Off, null);
		}

		if (!_visible)
		{
			return new Plan(PlanKind.Wait, WorkflowLiveMode.Paused, null);
		}

		if (polls)
		{
			return new Plan(PlanKind.Poll, WorkflowLiveMode.Polling, _defaultInterval);
		}

		if (_choice.IsLive)
		{
			return PushUsable
				? new Plan(PlanKind.Push, WorkflowLiveMode.Live, null)
				: new Plan(PlanKind.Poll, WorkflowLiveMode.Polling, _defaultInterval);
		}

		return new Plan(PlanKind.Poll, WorkflowLiveMode.Polling, _choice.Interval);
	}

	private async Task PollAsync(Session session, TimeSpan? interval, CancellationToken cancellationToken)
	{
		TimeSpan every = interval ?? _defaultInterval;

		if (TakeResync(session))
		{
			await DispatchAsync(session, WorkflowLiveRefreshReason.Resync, timedOnly: false).WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		while (true)
		{
			// The next look is an interval after the last one has ended, so a slow read never piles up.
			await PauseAsync(every, cancellationToken).ConfigureAwait(false);
			await DispatchAsync(session, WorkflowLiveRefreshReason.Poll, timedOnly: false).WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// Follows the stream. It returns only when the plan has to be decided again, which is when the stream is refused or the
	// sign-in has ended: every other failure is waited out with polling and tried again.
	private async Task PushAsync(Session session, CancellationToken cancellationToken)
	{
		lock (_gate)
		{
			// The stream's first item is the resync.
			session.NeedsResync = false;
			session.StreamUp = false;
			session.StreamFailed = false;
		}

		using CancellationTokenSource push = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task timed = TimedAsync(session, push.Token);

		try
		{
			while (true)
			{
				if (await TryFollowAsync(session, push.Token).ConfigureAwait(false) is { } stop)
				{
					stop();
					return;
				}

				SetStream(session, up: false);

				TimeSpan retry;
				lock (_gate)
				{
					retry = session.Retry;
					session.Retry = TimeSpan.FromTicks(Math.Min((retry * 2).Ticks, LongestRetry.Ticks));
				}

				// While the stream is down the screens are read at the default interval, until it is time to try again.
				using CancellationTokenSource pause = new(retry, _clock);
				using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(push.Token, pause.Token);

				try
				{
					await PollAsync(session, _defaultInterval, waiting.Token).ConfigureAwait(false);
				}
				catch (OperationCanceledException) when (!push.IsCancellationRequested)
				{
					// Time to open the stream again.
				}
			}
		}
		finally
		{
			await push.CancelAsync().ConfigureAwait(false);

			try
			{
				await timed.ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				// Ended with the stream.
			}
		}
	}

	// Reads the stream until it ends or fails. Returns what to do about it when that is more than trying again.
	private async Task<Action?> TryFollowAsync(Session session, CancellationToken cancellationToken)
	{
		using CancellationTokenSource attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		using ITimer connecting = _clock.CreateTimer(static state => ((CancellationTokenSource)state!).Cancel(), attempt, ConnectTimeout, Timeout.InfiniteTimeSpan);

		try
		{
			await foreach (WorkflowLiveEvent item in _client.WatchWorkflowEventsAsync(session.TaskHub, session.InstanceId, attempt.Token).ConfigureAwait(false))
			{
				connecting.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
				Interlocked.Increment(ref _streamItems);

				if (item.Kind == WorkflowLiveEventKind.Resync)
				{
					// The stream answers: the pause before the next attempt starts again from the first one.
					lock (_gate)
					{
						session.Retry = FirstRetry;
					}

					SetStream(session, up: true);
					_ = DispatchAsync(session, WorkflowLiveRefreshReason.Resync, timedOnly: false);
				}
				else
				{
					_ = DispatchAsync(session, WorkflowLiveRefreshReason.Change, timedOnly: false);
				}
			}
		}
		catch (Exception) when (cancellationToken.IsCancellationRequested)
		{
			// However the read ended, the plan that asked for it is over.
			throw new OperationCanceledException(cancellationToken);
		}
		catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
		{
			return SignInNeeded;
		}
		catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
		{
			return () => Gone(session);
		}
		catch (HttpRequestException exception) when (exception.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotImplemented)
		{
			return StreamRefused;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A lost connection, a server that stopped, a proxy's page, a stream that said nothing in time.
			LogStreamFailed(_logger, session.InstanceId, exception);
		}

		return null;
	}

	// While the stream is open, a subscriber that the stream tells nothing about (a log) is asked on a timer. While it is
	// down, polling asks everybody.
	private async Task TimedAsync(Session session, CancellationToken cancellationToken)
	{
		while (true)
		{
			await PauseAsync(TimedInterval, cancellationToken).ConfigureAwait(false);

			bool due;
			lock (_gate)
			{
				due = session.StreamUp && session.Subscribers.Any(static subscription => subscription.Options.TimedWhileLive);
			}

			if (due)
			{
				await DispatchAsync(session, WorkflowLiveRefreshReason.Poll, timedOnly: true).WaitAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private async Task PauseAsync(TimeSpan duration, CancellationToken cancellationToken)
	{
		TaskCompletionSource elapsed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using ITimer timer = _clock.CreateTimer(static state => ((TaskCompletionSource)state!).TrySetResult(), elapsed, duration, Timeout.InfiniteTimeSpan);

		await elapsed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	private bool TakeResync(Session session)
	{
		lock (_gate)
		{
			bool needed = session.NeedsResync;
			session.NeedsResync = false;
			return needed;
		}
	}

	// Asks the subscribers to read, merging with what is already waiting. The task completes once nothing is waiting.
	private Task DispatchAsync(Session session, WorkflowLiveRefreshReason reason, bool timedOnly)
	{
		TaskCompletionSource started;

		lock (_gate)
		{
			if (timedOnly)
			{
				if (session.PendingReason is null)
				{
					session.PendingReason = WorkflowLiveRefreshReason.Poll;
					session.PendingTimedOnly = true;
				}
			}
			else
			{
				session.PendingReason = session.PendingReason is { } pending && pending < reason ? pending : reason;
				session.PendingTimedOnly = false;
			}

			if (session.Draining is { } draining)
			{
				return draining;
			}

			started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			session.Draining = started.Task;
		}

		// Off the thread of the caller, which may be the one reading the stream.
		_ = Task.Run(() => DrainAsync(session, started), CancellationToken.None);

		return started.Task;
	}

	private async Task DrainAsync(Session session, TaskCompletionSource done)
	{
		try
		{
			while (true)
			{
				WorkflowLiveRefreshReason reason;
				Subscription[] targets;

				lock (_gate)
				{
					if (session.PendingReason is not { } pending || session.Ended)
					{
						session.PendingReason = null;
						session.PendingTimedOnly = false;
						session.Draining = null;
						return;
					}

					reason = pending;
					bool timedOnly = session.PendingTimedOnly;
					session.PendingReason = null;
					session.PendingTimedOnly = false;

					// What the user switched off is not read by itself, whoever else is polled for.
					bool off = _choice.IsOff;
					targets = [.. session.Subscribers.Where(subscription => subscription.Active
						&& (!timedOnly || subscription.Options.TimedWhileLive)
						&& (!off || subscription.Options.PollsWhenOff))];
				}

				foreach (Subscription subscription in targets)
				{
					if (!subscription.Active)
					{
						continue;
					}

					WorkflowLiveFollow follow = await AskAsync(subscription, reason, session).ConfigureAwait(false);

					if (follow == WorkflowLiveFollow.Finished)
					{
						subscription.Dispose();
					}
				}
			}
		}
		finally
		{
			done.TrySetResult();
		}
	}

	private async Task<WorkflowLiveFollow> AskAsync(Subscription subscription, WorkflowLiveRefreshReason reason, Session session)
	{
		try
		{
			return await subscription.Handler(reason, session.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (session.Token.IsCancellationRequested)
		{
			return WorkflowLiveFollow.Finished;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A subscriber that cannot keep this from throwing is asked again at the next change.
			LogHandlerFailed(_logger, session.InstanceId, exception);
			return WorkflowLiveFollow.Continue;
		}
	}

	private void SetStream(Session session, bool up)
	{
		lock (_gate)
		{
			session.StreamUp = up;
			session.StreamFailed = !up;
		}

		PublishState();
	}

	private void Remove(Subscription subscription)
	{
		Session session = subscription.Session;
		bool last;
		bool pollingEnded;

		lock (_gate)
		{
			if (!subscription.Active)
			{
				return;
			}

			bool polled = session.Subscribers.Any(static other => other.Options.PollsWhenOff);
			subscription.Active = false;
			session.Subscribers.Remove(subscription);
			last = session.Subscribers.Count == 0 && ReferenceEquals(_current, session);
			pollingEnded = polled && !session.Subscribers.Any(static other => other.Options.PollsWhenOff);

			if (last)
			{
				_current = null;
			}
		}

		if (last)
		{
			End(session);
		}
		else if (pollingEnded && !session.Ended)
		{
			// The last subscriber that polls when the user chose Off has gone, so the plan is no longer to poll.
			Replan(session);
		}

		PublishState();
	}

	// Ends a session: its subscribers are let go, and the stream and the timers stop.
	private void End(Session session)
	{
		CancellationTokenSource? plan;

		lock (_gate)
		{
			if (session.Ended)
			{
				return;
			}

			session.Ended = true;

			foreach (Subscription subscription in session.Subscribers)
			{
				subscription.Active = false;
			}

			session.Subscribers.Clear();

			if (ReferenceEquals(_current, session))
			{
				_current = null;
			}

			plan = session.PlanSource;
		}

		session.Cancel();
		CancelQuietly(plan);
		PublishState();
	}

	// What the plan was decided from has changed, so the plan that runs is canceled and decided again.
	private void Replan(Session? session)
	{
		CancellationTokenSource? plan;

		if (session is null)
		{
			return;
		}

		lock (_gate)
		{
			plan = session.PlanSource;
		}

		CancelQuietly(plan);
	}

	// A plan that ended meanwhile is already over, and the next one is decided from the new state.
	private static void CancelQuietly(CancellationTokenSource? plan)
	{
		try
		{
			plan?.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// Over already.
		}
	}

	private void SignInNeeded()
	{
		Session? session;

		lock (_gate)
		{
			_signInRequired = true;
			session = _current;
		}

		// The client reports a refusal itself; a client of a host's own may not.
		_sessionState?.ReportSignInRequired();
		Replan(session);
		PublishState();
	}

	private void StreamRefused()
	{
		Session? session;

		lock (_gate)
		{
			_pushRefused = true;
			session = _current;
		}

		Replan(session);
		PublishState();
	}

	private void Gone(Session session)
	{
		lock (_gate)
		{
			session.Gone = true;
		}

		Replan(session);
		PublishState();
	}

	private void OnHubSwitching()
	{
		Session? session;

		lock (_gate)
		{
			// What the API offers is learned again for the next hub.
			_capabilities = null;
			_pushRefused = false;
			session = _current;
		}

		if (session is not null)
		{
			End(session);
		}
	}

	private void OnSessionStateChanged(object? sender, EventArgs e) => SignInNeeded();

	private void OnAuthenticationStateChanged(Task<AuthenticationState> authenticationState) => _ = FollowSignInAsync(authenticationState);

	private async Task FollowSignInAsync(Task<AuthenticationState> authenticationState)
	{
		try
		{
			AuthenticationState state = await authenticationState.ConfigureAwait(false);

			// The circuit turned anonymous: its sign-in has ended, and a stream of it must not go on.
			if (state.User.Identity?.IsAuthenticated != true)
			{
				SignInNeeded();
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			LogSignInUnknown(_logger, exception);
		}
	}

	private void PublishState()
	{
		WorkflowLiveState state;
		bool changed;

		lock (_gate)
		{
			state = ComputeState();
			changed = !state.Equals(_published);
			_published = state;
		}

		if (changed)
		{
			StateChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	// Called under the lock, or before the service is shared.
	private WorkflowLiveState ComputeState()
	{
		WorkflowLiveMode mode;
		TimeSpan? interval = null;

		if (_signInRequired)
		{
			mode = WorkflowLiveMode.SignInRequired;
		}
		else if (_current is not { } session)
		{
			mode = WorkflowLiveMode.Idle;
		}
		else
		{
			Plan plan = Decide(session);
			mode = plan.Mode;
			interval = plan.Interval;

			if (plan.Kind == PlanKind.Push)
			{
				if (session.StreamUp)
				{
					mode = WorkflowLiveMode.Live;
				}
				else if (session.StreamFailed)
				{
					mode = WorkflowLiveMode.Reconnecting;
					interval = _defaultInterval;
				}
				else
				{
					mode = WorkflowLiveMode.Connecting;
				}
			}
		}

		return new WorkflowLiveState
		{
			Mode = mode,
			Choice = _choice,
			PushAvailable = PushUsable,
			PollingInterval = interval,
			DefaultInterval = _defaultInterval,
		};
	}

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

	private enum PlanKind
	{
		Wait,
		Poll,
		Push,
	}

	private readonly record struct Plan(PlanKind Kind, WorkflowLiveMode Mode, TimeSpan? Interval);

	/// <summary>One followed instance: who follows it, what its plan is and what is waiting to be dispatched.</summary>
	private sealed class Session : IDisposable
	{
		private readonly CancellationTokenSource _lifetime = new();
		private readonly CancellationToken _token;

		public Session(string taskHub, string instanceId)
		{
			TaskHub = taskHub;
			InstanceId = instanceId;
			_token = _lifetime.Token;
		}

		public string TaskHub { get; }

		public string InstanceId { get; }

		/// <summary>Gets a token that is canceled when the session ends. Taken once: the source is not asked again.</summary>
		public CancellationToken Token => _token;

		public List<Subscription> Subscribers { get; } = [];

		public CancellationTokenSource? PlanSource { get; set; }

		public bool NeedsResync { get; set; }

		public bool StreamUp { get; set; }

		public bool StreamFailed { get; set; }

		public bool Gone { get; set; }

		/// <summary>Gets or sets the pause before the next attempt to open the stream; back to the first one once the stream answers.</summary>
		public TimeSpan Retry { get; set; } = FirstRetry;

		public bool Ended { get; set; }

		public WorkflowLiveRefreshReason? PendingReason { get; set; }

		public bool PendingTimedOnly { get; set; }

		public Task? Draining { get; set; }

		public void Cancel()
		{
			try
			{
				_lifetime.Cancel();
			}
			catch (ObjectDisposedException)
			{
				// Already over.
			}
		}

		public void Dispose() => _lifetime.Dispose();
	}

	private sealed class Subscription(WorkflowLiveService owner, Session session, WorkflowLiveRefreshHandler handler, WorkflowLiveSubscriptionOptions options) : IDisposable
	{
		public Session Session { get; } = session;

		public WorkflowLiveRefreshHandler Handler { get; } = handler;

		public WorkflowLiveSubscriptionOptions Options { get; } = options;

		public volatile bool Active = true;

		public void Dispose() => owner.Remove(this);
	}

	private sealed class NoSubscription : IDisposable
	{
		public static NoSubscription Instance { get; } = new();

		public void Dispose()
		{
			// Nothing was started.
		}
	}
}
