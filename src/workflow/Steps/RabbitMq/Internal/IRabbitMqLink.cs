// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>An open connection to a broker, as the publish step uses it.</summary>
/// <remarks>The seam of the client library: a test stands in a link that answers what a real broker cannot be made to answer.</remarks>
internal interface IRabbitMqLink : IAsyncDisposable
{
	/// <summary>Gets whether the connection can still be used.</summary>
	bool IsOpen { get; }

	/// <summary>Publishes a message as mandatory and waits for the confirmation of the broker.</summary>
	/// <param name="request">The destination and the message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the broker confirmed and routed the message.</returns>
	Task PublishAsync(RabbitMqPublishRequestV1 request, CancellationToken cancellationToken);
}
