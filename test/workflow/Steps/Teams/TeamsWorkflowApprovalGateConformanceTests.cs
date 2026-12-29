// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Conformance;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>
/// Runs what every approval gate has to do against the Teams gate with a bot route, where shown means a card with actions. A card of a webhook
/// cannot be taken back, so its routes are covered apart.
/// </summary>
public sealed class TeamsWorkflowApprovalGateConformanceTests : WorkflowApprovalGateConformanceTests, IDisposable
{
	private readonly Dictionary<IWorkflowApprovalGate, TeamsGateHost> _hosts = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (TeamsGateHost host in _hosts.Values)
		{
			host.Dispose();
		}
	}

	/// <inheritdoc/>
	protected override Task<IWorkflowApprovalGate> CreateGateAsync(CancellationToken cancellationToken)
	{
		TeamsGateHost host = new();
		_hosts.Add(host.Gate, host);
		return Task.FromResult<IWorkflowApprovalGate>(host.Gate);
	}

	/// <inheritdoc/>
	protected override Task<int> CountOpenAsync(IWorkflowApprovalGate gate, string approvalId, CancellationToken cancellationToken)
		=> Task.FromResult(_hosts[gate].CountOpen(approvalId));
}
