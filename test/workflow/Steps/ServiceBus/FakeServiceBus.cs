// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connector owns the link; it holds nothing.")]
	public Task<IServiceBusLink> ConnectAsync(ServiceBusConnectionSettings settings, CancellationToken cancellationToken)
	{
		Connections.Add(settings);
		Closed = false;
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

		public ValueTask DisposeAsync()
		{
			bus.DisposedLinks++;
			return ValueTask.CompletedTask;
		}
	}
}
