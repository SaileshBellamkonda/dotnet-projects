// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <content>The per-vendor configuration changes the mixed tests push, and the independent reads that show whether a change is on the device.</content>
public sealed partial class MixedContainerLabTests
{
	/// <summary>The error pattern of Linux pushes: the <c>linux</c> driver has no default one, so a failed write would otherwise be reported <c>Applied</c>.</summary>
	private const string LINUX_ERROR_PATTERN = @"No such file|Permission denied|not found|Is a directory|Read-only";

	/// <summary>
	/// A change of one vendor and the way to put it back: <see cref="Apply"/> and <see cref="Revert"/> are the <see cref="ConfigChangeV2"/> a push sends, <see cref="IsApplied"/> reads the device itself (not through
	/// the code under test) and <see cref="ForceRevertAsync"/> undoes the change the same independent way, for a test that failed halfway.
	/// </summary>
	/// <param name="Vendor">The vendor name for messages (<c>nokia_srl</c>, <c>frr</c>, <c>linux</c>, <c>vyos</c>).</param>
	/// <param name="Nodes">The nodes the change goes to (one for a router, both hosts for Linux).</param>
	/// <param name="Apply">The change.</param>
	/// <param name="Revert">The change that undoes it.</param>
	/// <param name="IsApplied">Reads one node with the vendor's own means and tells whether the change is on it.</param>
	/// <param name="ForceRevertAsync">Undoes the change on one node with the vendor's own means; harmless when it is not there.</param>
	private sealed record VendorChange(
		string Vendor,
		IReadOnlyList<string> Nodes,
		ConfigChangeV2 Apply,
		ConfigChangeV2 Revert,
		Func<DeployedContainerLab, string, CancellationToken, Task<bool>> IsApplied,
		Func<DeployedContainerLab, string, CancellationToken, Task> ForceRevertAsync);

	/// <summary>SR Linux: <c>/system information contact</c>, committed (SR Linux has no save to wait for here: <see cref="ConfigPushSaveMode.None"/>).</summary>
	private static VendorChange SrlChange(string marker) => new(
		ClabLabs.SRL_DEVICE_TYPE,
		[MixedLab.SRL],
		new ConfigChangeV2([$"set / system information contact {marker}"]) { CommitAfter = true, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None },
		new ConfigChangeV2(["delete / system information contact"]) { CommitAfter = true, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None },
		async (lab, node, cancellationToken) => Regex.IsMatch(await MixedAddressing.SrlRunAsync(lab, node, "info from running / system information contact", cancellationToken), $@"\bcontact\s+{marker}\b"),
		async (lab, node, cancellationToken) => _ = await MixedAddressing.SrlScriptAsync(lab, node, ["enter candidate private", "delete / system information contact", "commit now"], cancellationToken));

	/// <summary>FRR: a description on a data port (no commit model, nothing saved).</summary>
	private static VendorChange FrrChange(string marker, string port) => new(
		ClabLabs.FRR_DEVICE_TYPE,
		[MixedLab.FRR],
		new ConfigChangeV2([$"interface {port}", $"description {marker}"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None },
		new ConfigChangeV2([$"interface {port}", "no description"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None },
		async (lab, node, cancellationToken) => Regex.IsMatch(await MixedAddressing.FrrRunAsync(lab, node, "show running-config", cancellationToken), $@"^ description {marker}\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),
		async (lab, node, cancellationToken) => _ = await MixedAddressing.FrrConfigAsync(lab, node, [$"interface {port}", "no description"], cancellationToken));

	/// <summary>Linux, as a CONFIGURATION change: a line appended to the file the driver reads as its running configuration (<see cref="MixedLab.LINUX_CONFIG_FILE"/>) on one host.</summary>
	private static VendorChange LinuxConfigChange(string marker, string node) => new(
		MixedLab.LINUX_DEVICE_TYPE,
		[node],
		new ConfigChangeV2([$"echo {marker} >> {MixedLab.LINUX_CONFIG_FILE}"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None, ErrorPattern = LINUX_ERROR_PATTERN },
		new ConfigChangeV2([$"sed -i '/^{marker}$/d' {MixedLab.LINUX_CONFIG_FILE}"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None, ErrorPattern = LINUX_ERROR_PATTERN },
		async (lab, host, cancellationToken) => (await MixedAddressing.LinuxAsync(lab, host, $"cat {MixedLab.LINUX_CONFIG_FILE}", cancellationToken)).Split('\n').Contains(marker),
		async (lab, host, cancellationToken) => _ = await MixedAddressing.LinuxAsync(lab, host, $"sed -i '/^{marker}$/d' {MixedLab.LINUX_CONFIG_FILE}", cancellationToken));

	/// <summary>Linux, as a plain marker FILE on both hosts (what a fleet push of a file looks like).</summary>
	private static VendorChange LinuxMarkerChange(string marker) => new(
		MixedLab.LINUX_DEVICE_TYPE,
		[MixedLab.H1, MixedLab.H2],
		new ConfigChangeV2([$"echo {marker} > /var/tmp/{marker}"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None, ErrorPattern = LINUX_ERROR_PATTERN },
		new ConfigChangeV2([$"rm -f /var/tmp/{marker}"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None, ErrorPattern = LINUX_ERROR_PATTERN },
		async (lab, host, cancellationToken) => (await FleetLabs.ExistsAsync(lab, host, $"/var/tmp/{marker}", cancellationToken)) && await MixedAddressing.LinuxAsync(lab, host, $"cat /var/tmp/{marker}", cancellationToken) == marker,
		async (lab, host, cancellationToken) => _ = await MixedAddressing.LinuxAsync(lab, host, $"rm -f /var/tmp/{marker}", cancellationToken));

	/// <summary>VyOS: a description on the loopback, committed (the removal is a <c>delete</c> line: NetTiller refuses a commit with nothing staged).</summary>
	private VendorChange VyosChange(string marker) => new(
		ClabLabs.VYOS_DEVICE_TYPE,
		[MixedLab.VYOS],
		new ConfigChangeV2([$"set interfaces loopback lo description {marker}"]) { CommitAfter = true, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None },
		new ConfigChangeV2(["delete interfaces loopback lo description"]) { CommitAfter = true, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None },
		async (lab, node, cancellationToken) => (await MixedAddressing.VyosOpAsync(lab, node, "show configuration commands", cancellationToken)).Contains($"interfaces loopback lo description '{marker}'", StringComparison.Ordinal),
		async (lab, node, cancellationToken) =>
		{
			using MixedVyosClient vyos = MixedVyosClient.Create(lab, labFixture);
			await vyos.CommitAsync(["delete interfaces loopback lo description"], cancellationToken);
		});

	/// <summary>Pushes one change to one device through <c>Config/Push</c> and returns its result (the orchestration must have completed).</summary>
	private static async Task<ConfigPushResultV2> PushAsync(NetTillerWorkerHost host, DeviceTargetV2 target, ConfigChangeV2 change, CancellationToken cancellationToken)
	{
		(OrchestrationState state, ConfigPushResultV2? result) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
			NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(target, change) { Retry = _singleAttempt }, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		return result!;
	}

	/// <summary>Undoes a change on every node with the vendor's own means, ignoring a failure (it runs after a failed test, which must keep its own failure).</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Restoring the lab runs in a finally block: whatever goes wrong there must not replace the failure of the test.")]
	private static async Task ForceRevertAsync(DeployedContainerLab lab, VendorChange change)
	{
		foreach (string node in change.Nodes)
		{
			try
			{
				await change.ForceRevertAsync(lab, node, CancellationToken.None);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				Note($"Restoring {node} after a failed test did not work: {ex.GetType().Name}: {ex.Message}");
			}
		}
	}
}
