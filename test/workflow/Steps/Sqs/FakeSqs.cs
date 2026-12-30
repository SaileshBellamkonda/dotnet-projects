// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Sqs.Internal;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>Stands in for the AWS SDK: records what was opened and sent, and fails when told to.</summary>
internal sealed class FakeSqs
{
	public List<SqsConnectionSettings> Connections { get; } = [];

	public List<SqsSendRequestV1> Sent { get; } = [];

	public int Probes { get; private set; }

	public Exception? ConnectFailure { get; init; }

	public Exception? SendFailure { get; init; }

	public Exception? ProbeFailure { get; init; }

	/// <summary>Gets the message id the service answers with.</summary>
	public string ServiceMessageId { get; init; } = "service-1";

	public ISqsLink Connect(SqsConnectionSettings settings)
	{
		if (ConnectFailure is not null)
		{
			throw ConnectFailure;
		}

		Connections.Add(settings);
		return new Link(this);
	}

	private sealed class Link(FakeSqs sqs) : ISqsLink
	{
		public Task<SqsSendResultV1> SendAsync(SqsSendRequestV1 request, CancellationToken cancellationToken)
		{
			if (sqs.SendFailure is not null)
			{
				return Task.FromException<SqsSendResultV1>(sqs.SendFailure);
			}

			sqs.Sent.Add(request);
			return Task.FromResult(new SqsSendResultV1(request.Queue, request.MessageId, sqs.ServiceMessageId));
		}

		public Task ProbeAsync(CancellationToken cancellationToken)
		{
			sqs.Probes++;
			return sqs.ProbeFailure is null ? Task.CompletedTask : Task.FromException(sqs.ProbeFailure);
		}

		public void Dispose()
		{
			// Nothing is held.
		}
	}
}
