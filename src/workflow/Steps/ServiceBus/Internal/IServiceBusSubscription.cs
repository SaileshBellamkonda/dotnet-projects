// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>A running receive from one queue or subscription. Disposing it stops the receive and waits for the handlers.</summary>
internal interface IServiceBusSubscription : IAsyncDisposable
{
	/// <summary>Gets what completes when the receive cannot go on, with what ended it.</summary>
	Task<Exception> Closed { get; }
}
