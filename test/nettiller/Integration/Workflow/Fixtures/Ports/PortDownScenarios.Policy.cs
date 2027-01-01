// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

internal static partial class PortDownScenarios
{
	#region Policy

	/// <summary>A protected port (a management or loopback name) that is down is never bounced, even where an allow pattern would let it: <see cref="PortDownOutcome.SkippedByPolicy"/>.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedByBuiltInDenyListAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.ProtectedName) with { AllowPatterns = [".*"] }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedByPolicy, result);
		Assert.Equal(PortState.OperDown, result.InitialState);
		AssertNothingConfigured(rig);
	}

	/// <summary>A port that a deny pattern of the caller names is not bounced, and a dry run does not plan it either.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedByDenyPatternAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
		PortDownInputV2 input = rig.Input(platform.LongName) with { DenyPatterns = [$"^{Regex.Escape(platform.LongName)}$"], DryRun = true };

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(input, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedByPolicy, result);
		Assert.Null(result.PlannedCommands);
		AssertNothingConfigured(rig);
	}

	/// <summary>When the caller supplies allow patterns and none matches the port, the port is not bounced.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedByAllowListMissAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { AllowPatterns = ["^no-such-port$"] }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedByPolicy, result);
		AssertNothingConfigured(rig);
	}

	/// <summary>A Linux host is never bounced unless the caller names the interface in an allow pattern.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedWithoutExplicitAllowAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { AllowPatterns = null }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedByPolicy, result);
		AssertNothingConfigured(rig);
	}

	/// <summary>
	/// A platform with a shared candidate (Junos) is not bounced without the opt-in: <see cref="PortDownOutcome.SkippedRequiresOptIn"/> and no configuration is sent. A dry run still
	/// plans the commands, so the caller sees what the opt-in would do.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedRequiresOptInAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
		PortDownInputV2 input = rig.Input(platform.LongName) with { AllowSharedCandidateCommit = false };

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(input, cancellationToken);
		WorkflowRun<PortDownResultV2> dryRun = await host.RunPortDownAsync(input with { DryRun = true }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedRequiresOptIn, result);
		Assert.Null(result.PlannedCommands);
		PortDownInterfaceResultV2 planned = Single(platform, dryRun.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedRequiresOptIn, planned);
		Assert.True(platform.Bounce(platform.LongName).SequenceEqual(planned.PlannedCommands ?? []), $"{platform.Key}: planned {string.Join(" | ", planned.PlannedCommands ?? [])}");
		AssertNothingConfigured(rig);
	}

	#endregion
}
