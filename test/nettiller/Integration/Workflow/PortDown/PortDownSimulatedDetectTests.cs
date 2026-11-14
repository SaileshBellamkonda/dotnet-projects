// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix when the target names no device type: the type is detected from the device's answer to the detection command (the simulated device answers it for the
/// platforms whose detection command the SSH mapper table shares with the simulator), and the detected type is the one every later request and both child pushes name. Each detection
/// probes the table's commands one after the other, so the platforms run at the same time. VyOS is in the table (its <c>show version</c> prints <c>Version: VyOS</c>) but its bounce after
/// detection is not repeated here, because its sessions are slower than most. FRRouting and SR Linux are not in the table (the table has no signature for either), so a target
/// of those platforms that names no device type is not detected, and they have no row here.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedDetectTests(PortDownFixture fixture) : IClassFixture<PortDownFixture>
{
	private const int TIMEOUT_MILLISECONDS = 300_000;

	// One platform without a commit model and one with: the bounce after detection only proves that the child pushes name the detected type.
	private static readonly string[] _restoredAfterDetection = ["cisco_ios", "juniper_junos"];

	private WorkflowIntegrationHost Host => fixture.Host;

	private static IEnumerable<PortPlatformCase> Detectable => PortPlatformCase.All.Where(static platform => platform.DetectCommand is not null && !platform.IsAlias);

	/// <summary>Verifies that the type of every platform that answers the detection command is detected, and the run goes on as for a named target.</summary>
	/// <returns>A task that completes when every platform has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Detected_OnEveryPlatformThatAnswersTheDetectionCommand()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		return PortDownScenarios.AcrossAsync(Detectable, platform => PortDownScenarios.DetectedAsync(Host, platform, token));
	}

	/// <summary>Verifies that after detection the bounce itself works: the child pushes name the detected type, on a platform with no commit model and on one with.</summary>
	/// <returns>A task that completes when every platform has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Detected_Restored_ChildPushesNameTheDetectedType()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		return PortDownScenarios.AcrossAsync(Detectable.Where(static platform => _restoredAfterDetection.Contains(platform.Key)), platform => PortDownScenarios.DetectedRestoredAsync(Host, platform, token));
	}
}
