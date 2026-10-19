// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Live;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// A live service that follows nothing by itself: a test says when the screens are to read again, and what the toolbar
/// shows.
/// </summary>
/// <remarks>
/// Screens take the real service in a host, and the real one is tested on its own with a clock the test moves. The screens'
/// own tests use this one, so that no timer or stream runs behind them. Public, as <see cref="FakeWorkflowApiClient"/> is,
/// because <see cref="WorkflowUiTestContext"/> exposes it through a protected property.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Exposed through a protected property on the public WorkflowUiTestContext base class.")]
public sealed class FakeWorkflowLiveService : IWorkflowLiveService
{
	private readonly List<Followed> _subscriptions = [];

	/// <inheritdoc/>
	public event EventHandler? StateChanged;

	/// <inheritdoc/>
	public WorkflowLiveState State { get; private set; } = Describe(WorkflowLiveMode.Idle, WorkflowLiveChoice.Live);

	/// <summary>Gets how many times <see cref="InitializeAsync"/> was called.</summary>
	public int Initializations { get; private set; }

	/// <summary>Gets the choices that were made, in order.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<WorkflowLiveChoice> Choices { get; } = [];

	/// <summary>Gets the subscriptions that have not ended, as <c>taskHub:instanceId</c>, in the order they were made.</summary>
	public IReadOnlyList<string> Following
	{
		get
		{
			lock (_subscriptions)
			{
				return [.. _subscriptions.Where(static subscription => subscription.Active).Select(static subscription => $"{subscription.TaskHub}:{subscription.InstanceId}")];
			}
		}
	}

	/// <summary>Gets how many subscriptions were ever made.</summary>
	public int Subscriptions
	{
		get
		{
			lock (_subscriptions)
			{
				return _subscriptions.Count;
			}
		}
	}

	/// <summary>Describes a state for a toolbar.</summary>
	/// <param name="mode">How the screens are kept up to date.</param>
	/// <param name="choice">What the user chose.</param>
	/// <param name="pushAvailable">Whether the stream is offered.</param>
	/// <param name="interval">The interval, for the modes that poll.</param>
	/// <returns>The state, with a default interval of 2 seconds.</returns>
	public static WorkflowLiveState Describe(WorkflowLiveMode mode, WorkflowLiveChoice choice, bool pushAvailable = true, TimeSpan? interval = null) => new()
	{
		Mode = mode,
		Choice = choice,
		PushAvailable = pushAvailable,
		PollingInterval = interval,
		DefaultInterval = TimeSpan.FromSeconds(2),
	};

	/// <summary>Shows a state in the toolbar.</summary>
	/// <param name="state">The state.</param>
	public void Show(WorkflowLiveState state)
	{
		ArgumentNullException.ThrowIfNull(state);

		State = state;
		StateChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Gets the options an instance was followed with.</summary>
	/// <param name="instanceId">The instance.</param>
	/// <returns>The options of its first subscription that has not ended, or <see langword="null"/> when none is.</returns>
	public WorkflowLiveSubscriptionOptions? OptionsOf(string instanceId)
	{
		lock (_subscriptions)
		{
			return _subscriptions.FirstOrDefault(subscription => subscription.Active && subscription.InstanceId == instanceId)?.Options;
		}
	}

	/// <summary>
	/// Asks every subscriber that has not ended to read again, one after the other as the real service does, and ends the
	/// subscriptions of those that are finished.
	/// </summary>
	/// <param name="reason">Why they are asked.</param>
	/// <param name="instanceId">The instance whose subscribers are asked, or <see langword="null"/> for all.</param>
	/// <returns>A task completing with what each answered.</returns>
	public async Task<IReadOnlyList<WorkflowLiveFollow>> NotifyAsync(WorkflowLiveRefreshReason reason, string? instanceId = null)
	{
		Followed[] targets;
		lock (_subscriptions)
		{
			targets = [.. _subscriptions.Where(subscription => subscription.Active && (instanceId is null || subscription.InstanceId == instanceId))];
		}

		List<WorkflowLiveFollow> answers = [];

		foreach (Followed subscription in targets)
		{
			if (!subscription.Active)
			{
				continue;
			}

			WorkflowLiveFollow answer = await subscription.Handler(reason, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
			answers.Add(answer);

			if (answer == WorkflowLiveFollow.Finished)
			{
				subscription.Dispose();
			}
		}

		return answers;
	}

	/// <inheritdoc/>
	public Task InitializeAsync(CancellationToken cancellationToken = default)
	{
		Initializations++;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task SetChoiceAsync(WorkflowLiveChoice choice, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(choice);

		Choices.Add(choice);
		Show(State with { Choice = choice });
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public IDisposable Subscribe(string taskHub, string instanceId, WorkflowLiveRefreshHandler handler, WorkflowLiveSubscriptionOptions? options = null)
	{
		Followed subscription = new(taskHub, instanceId, handler, options ?? new WorkflowLiveSubscriptionOptions());

		lock (_subscriptions)
		{
			_subscriptions.Add(subscription);
		}

		return subscription;
	}

	private sealed class Followed(string taskHub, string instanceId, WorkflowLiveRefreshHandler handler, WorkflowLiveSubscriptionOptions options) : IDisposable
	{
		private volatile bool _active = true;

		public string TaskHub { get; } = taskHub;

		public string InstanceId { get; } = instanceId;

		public WorkflowLiveRefreshHandler Handler { get; } = handler;

		public WorkflowLiveSubscriptionOptions Options { get; } = options;

		public bool Active => _active;

		public void Dispose() => _active = false;
	}
}
