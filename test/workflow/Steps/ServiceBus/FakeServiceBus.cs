// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Workflow.Steps.ServiceBus.Internal;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>Stands in for the client library: records what was opened and sent, and fails when told to.</summary>
internal sealed class FakeServiceBus
{
	public List<ServiceBusConnectionSettings> Connections { get; } = [];

	public List<ServiceBusSendRequestV1> Sent { get; } = [];

	public Exception? ConnectFailure { get; set; }

	public Exception? SendFailure { get; init; }

	public Exception? ProbeFailure { get; init; }

	/// <summary>Gets or sets whether the links opened so far are lost.</summary>
	public bool Closed { get; set; }

	public int DisposedLinks { get; private set; }

	/// <summary>Gets or sets how many of the next connections fail.</summary>
	public int ConnectFailures { get; set; }

	public Exception? CheckFailure { get; init; }

	public Exception? SettleFailure { get; init; }

	public List<(ServiceBusSource Source, int MaxConcurrentCalls, TimeSpan MaxLockRenewal)> Subscriptions { get; } = [];

	public bool IsSubscribed => _subscribed is not null;

	public List<string?> Completed { get; } = [];

	public List<(string? MessageId, string Reason)> DeadLetters { get; } = [];

	private Subscribed? _subscribed;

	/// <summary>Hands a message to the consumer; the task ends when the handler has returned.</summary>
	public Task DeliverAsync(string id = "id-1", string body = "{}")
		=> _subscribed!.Handle(new ServiceBusDelivery
		{
			Message = new WorkflowTriggerMessage(id, null, "application/json", Encoding.UTF8.GetBytes(body), new Dictionary<string, string>(), null),
			CompleteAsync = _ => Settle(() => Completed.Add(id)),
			DeadLetterAsync = (reason, _) => Settle(() => DeadLetters.Add((id, reason))),
		});

	/// <summary>Ends the running receive, as a failure that it cannot get over does.</summary>
	public void CloseSubscription(Exception reason) => _ = _subscribed!.Ended.TrySetResult(reason);

	/// <summary>Reports a failure that the running receive gets over.</summary>
	public Task ReportAsync(Exception failure) => _subscribed!.Report(failure);

	private Task Settle(Action settle)
	{
		if (SettleFailure is not null)
		{
			return Task.FromException(SettleFailure);
		}

		settle();
		return Task.CompletedTask;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connector owns the link; it holds nothing.")]
	public Task<IServiceBusLink> ConnectAsync(ServiceBusConnectionSettings settings, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Connections.Add(settings);
		Closed = false;
		if (ConnectFailures > 0)
		{
			ConnectFailures--;
			return Task.FromException<IServiceBusLink>(new IOException("The service is away."));
		}

		return ConnectFailure is null ? Task.FromResult<IServiceBusLink>(new Link(this)) : Task.FromException<IServiceBusLink>(ConnectFailure);
	}

	private sealed class Link(FakeServiceBus bus) : IServiceBusLink
	{
		public bool IsOpen => !bus.Closed;

		public Task SendAsync(ServiceBusSendRequestV1 request, CancellationToken cancellationToken)
		{
			if (bus.SendFailure is not null)
			{
				return Task.FromException(bus.SendFailure);
			}

			bus.Sent.Add(request);
			return Task.CompletedTask;
		}

		public Task ProbeAsync(CancellationToken cancellationToken)
			=> bus.ProbeFailure is null ? Task.CompletedTask : Task.FromException(bus.ProbeFailure);

		public Task CheckSourceAsync(ServiceBusSource source, CancellationToken cancellationToken)
			=> bus.CheckFailure is null ? Task.CompletedTask : Task.FromException(bus.CheckFailure);

		public Task<IServiceBusSubscription> SubscribeAsync(
			ServiceBusSource source, int maxConcurrentCalls, TimeSpan maxLockRenewal, Func<ServiceBusDelivery, Task> handle,
			Func<Exception, Task> report, CancellationToken cancellationToken)
		{
			bus.Subscriptions.Add((source, maxConcurrentCalls, maxLockRenewal));
			Subscribed subscribed = new(bus, handle, report);
			bus._subscribed = subscribed;
			return Task.FromResult<IServiceBusSubscription>(subscribed);
		}

		public ValueTask DisposeAsync()
		{
			bus.DisposedLinks++;
			return ValueTask.CompletedTask;
		}
	}

	private sealed class Subscribed(FakeServiceBus bus, Func<ServiceBusDelivery, Task> handle, Func<Exception, Task> report) : IServiceBusSubscription
	{
		public TaskCompletionSource<Exception> Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<Exception> Closed => Ended.Task;

		public Func<ServiceBusDelivery, Task> Handle => handle;

		public Func<Exception, Task> Report => report;

		public ValueTask DisposeAsync()
		{
			_ = Interlocked.CompareExchange(ref bus._subscribed, null, this);
			return ValueTask.CompletedTask;
		}
	}
}
