// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Conformance;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Runs what every approval gate has to do against the Slack gate, where shown means a card with buttons.</summary>
public sealed class SlackWorkflowApprovalGateConformanceTests : WorkflowApprovalGateConformanceTests, IDisposable
{
	private readonly Dictionary<IWorkflowApprovalGate, SlackGateHost> _hosts = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (SlackGateHost host in _hosts.Values)
		{
			host.Dispose();
		}
	}

	/// <inheritdoc/>
	protected override Task<IWorkflowApprovalGate> CreateGateAsync(CancellationToken cancellationToken)
	{
		SlackGateHost host = new();
		_hosts.Add(host.Gate, host);
		return Task.FromResult<IWorkflowApprovalGate>(host.Gate);
	}

	/// <inheritdoc/>
	protected override Task<int> CountOpenAsync(IWorkflowApprovalGate gate, string approvalId, CancellationToken cancellationToken)
		=> Task.FromResult(_hosts[gate].CountOpen(approvalId));
}
