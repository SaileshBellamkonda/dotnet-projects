// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>An open client of one Service Bus, which the tests replace.</summary>
internal interface IServiceBusLink : IAsyncDisposable
{
	/// <summary>Gets whether the link can still be used.</summary>
	bool IsOpen { get; }

	/// <summary>Sends a message and waits until the service has accepted it.</summary>
	/// <param name="request">The destination and the message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the service has accepted the message.</returns>
	Task SendAsync(ServiceBusSendRequestV1 request, CancellationToken cancellationToken);

	/// <summary>Asks the service whether it can be reached and takes the sign-in, without sending a message.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the service has answered.</returns>
	Task ProbeAsync(CancellationToken cancellationToken);
}
