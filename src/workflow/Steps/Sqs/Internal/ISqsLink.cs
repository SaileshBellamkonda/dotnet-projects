// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>A client of one connection, which the steps and the tester call.</summary>
internal interface ISqsLink : IDisposable
{
	/// <summary>Sends the message of a request.</summary>
	/// <param name="request">The queue and the message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the ids of the sent message.</returns>
	Task<SqsSendResultV1> SendAsync(SqsSendRequestV1 request, CancellationToken cancellationToken);

	/// <summary>Asks the service whether it accepts the connection, without sending a message.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the service answered.</returns>
	Task ProbeAsync(CancellationToken cancellationToken);
}
