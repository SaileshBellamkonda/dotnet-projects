// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// A session write gate that allows every write and keeps the reason codes whose approval was given for each request it judged, which is what a write gate of a policy reads to tell a write whose approval was given from one that nobody was asked about.
/// </summary>
internal sealed class GateSpy : ISessionWriteGate
{
	private readonly Lock _gate = new();

	private readonly List<string[]> _approved = [];

	/// <summary>Gets the approved reason codes that the gate saw, one entry for each request it judged, in order.</summary>
	/// <value>The codes of each request.</value>
	public IReadOnlyList<string[]> Approved
	{
		get
		{
			lock (_gate)
			{
				return [.. _approved];
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		lock (_gate)
		{
			_approved.Add([.. request.Operation?.ApprovedReasonCodes ?? []]);
		}

		return ValueTask.FromResult(CommandPolicyDecision.Allow());
	}
}
