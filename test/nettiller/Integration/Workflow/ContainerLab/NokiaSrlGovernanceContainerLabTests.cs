// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The default deny list of <c>nokia_srl</c> against a REAL Nokia SR Linux node deployed by containerlab, through the batch of the workflow engine: every entry of the list is refused before it reaches the node, and the node is the same
/// one afterwards (see <see cref="GovernanceLab"/>). The list of this platform is not marked unverified because this class runs it against the real device.
/// </summary>
/// <param name="labFixture">The lab of this class.</param>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "SrLinux")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NokiaSrlGovernanceContainerLabTests(NokiaSrlLab labFixture) : IClassFixture<NokiaSrlLab>
{
	/// <summary>The longest a row may take, the deployment of the lab included: the value of the live tier of the standalone project, whose rows deploy the same labs.</summary>
	private const int TIMEOUT_MILLISECONDS = 300_000;

	/// <summary>Verifies that every entry of the default list of the platform is refused by the write gate of the worker and that the real node is untouched.</summary>
	/// <returns>A task that completes when the check has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DefaultList_EveryEntry_IsRefusedByTheBatchAndTheRealNodeIsUntouched()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		NetTillerDomain domain = new(null, ClabLabs.SrlDeviceOptions(lab, NokiaSrlLab.SRL_NODE)) { ScannedSecrets = [] };
		using LabTempDirectory sessionLogs = new();
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], services => GovernanceLab.Register(services, sessionLogs.Path), cancellationToken);
		DeviceTargetV2 target = ClabLabs.Target(lab, NokiaSrlLab.SRL_NODE, ClabLabs.SRL_DEVICE_TYPE, ClabLabs.SRL_SSH_PORT);

		await GovernanceLab.AssertEntriesAreRefusedAsync(
			lab,
			host.WorkerServices,
			sessionLogs.Path,
			NokiaSrlLab.SRL_NODE,
			ClabLabs.SRL_DEVICE_TYPE,
			["tools platform chassis reboot"],
			"show version",
			async command =>
			{
				(WorkflowSnapshot _, DeviceRunResultV2? result) = await host.RunAsync<DeviceRunInputV2, DeviceRunResultV2>(
					NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_NAME, NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_VERSION, new DeviceRunInputV2(target, new CommandRunSpecV2([command])), cancellationToken);
				return result;
			},
			cancellationToken);
	}
}
