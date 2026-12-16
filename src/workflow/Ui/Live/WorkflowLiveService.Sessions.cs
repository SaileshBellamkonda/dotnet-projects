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

internal sealed partial class WorkflowLiveService
{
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
