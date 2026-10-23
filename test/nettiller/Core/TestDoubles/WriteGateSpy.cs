// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A session write gate that allows every write and keeps every question it was asked, so that a test can read the context of the call that each write belonged to.
/// </summary>
internal sealed class WriteGateSpy : ISessionWriteGate
{
	private readonly Lock _gate = new();

	private readonly List<WriteGateRequest> _requests = [];

	/// <summary>Gets a snapshot of the questions, in the order they were asked.</summary>
	/// <value>The requests.</value>
	public IReadOnlyList<WriteGateRequest> Requests
	{
		get
		{
			lock (_gate)
			{
				return [.. _requests];
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		lock (_gate)
		{
			_requests.Add(request);
		}

		return ValueTask.FromResult(CommandPolicyDecision.Allow());
	}
}
