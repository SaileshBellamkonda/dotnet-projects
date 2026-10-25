// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;
using GoldBull.NetTiller.DTFx.Planning;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the port-down orchestration on the real in-process engine for the <c>nokia_srl</c> platform, with the device answering the status command with the text a real SR Linux CLI printed (see
/// <see cref="SrLinuxCaptures"/>): a port the device reports as absent is reported as not found, on its own, and never touched.
/// </summary>
/// <remarks>
/// The CLI of this platform draws a two-line prompt (a context line over the prompt line) and frames the output of <c>show interface</c> between rule lines. The text the worker returns has the prompt
/// removed; a port that does not exist prints the two rule lines and nothing between them, and a line the CLI cannot parse prints <c>Parsing error:</c>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownNokiaOrchestrationTests
{
	private static PortDownInputV2 InputOf(string interfaceName, PortDownActions actions = PortDownActions.DiagnoseAndRemediate) => new(new DeviceTargetV2("r1", "r1", DeviceType: "nokia_srl"), [interfaceName])
	{
		Actions = actions,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.Zero,
		RecoveryTimeout = TimeSpan.FromMilliseconds(100),
		RecoveryInterval = TimeSpan.FromMilliseconds(20),
		StabilizationPeriod = TimeSpan.Zero,
		Retry = OrchestrationTestData.FastRetry,
	};

	private static Task<HarnessRun<PortDownResultV2>> RunAsync(NetTillerOrchestrationHarness harness, PortDownInputV2 input)
		=> harness.RunAsync<PortDownResultV2>(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that a port the device does not have ends as not found, on its own outcome, with nothing sent, whatever line ends the device used, and for a diagnosis as well as for a remediation: the
	/// two rule lines with nothing between them are the device's way of saying that the port is absent, and it is not a port that is down.
	/// </summary>
	/// <param name="crlf">Whether the device ended its lines with <c>\r\n</c>, as it does on the wire.</param>
	/// <param name="actions">What the run is asked to do.</param>
	[Theory]
	[InlineData(false, PortDownActions.DiagnoseAndRemediate)]
	[InlineData(true, PortDownActions.DiagnoseAndRemediate)]
	[InlineData(false, PortDownActions.Diagnose)]
	[InlineData(true, PortDownActions.Remediate)]
	public async Task PortDown_NokiaPortTheDeviceReportsAsAbsent_IsNotFoundAndNothingIsSent(bool crlf, PortDownActions actions)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		string status = crlf ? SrLinuxCaptures.ShowInterfaceMissing.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n" : SrLinuxCaptures.ShowInterfaceMissing;
		harness.Fleet.Device("r1").OnCommand = (_, _) => status;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("ethernet-1/99", actions));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(DeviceOutcome.Succeeded, run.Result.Outcome);
		Assert.Equal(PortDownOutcome.NotFound, entry.Outcome);
		Assert.Equal(PortState.NotFound, entry.InitialState);
		Assert.Null(entry.Diagnostics);
		Assert.Null(entry.PlannedCommands);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a line the CLI cannot parse ("Parsing error:") is not found as well, so a command the device rejected is never read as a port that is down.
	/// </summary>
	[Fact]
	public async Task PortDown_NokiaRejectedCommand_IsNotFoundAndNothingIsSent()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => SrLinuxCaptures.ParsingError;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("ethernet-1/1.0"));

		// Assert
		Assert.Equal(PortDownOutcome.NotFound, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that one absent port does not stop the others of the same run: the present port is read and classified from its own text, and the absent one is reported as not found.
	/// </summary>
	[Fact]
	public async Task PortDown_NokiaOneAbsentPortAndOnePresentPort_ReportsEachOnItsOwn()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, command) => command.EndsWith("ethernet-1/99", StringComparison.Ordinal) ? SrLinuxCaptures.ShowInterfaceMissing : SrLinuxCaptures.ShowInterfaceUp;
		PortDownInputV2 input = new(new DeviceTargetV2("r1", "r1", DeviceType: "nokia_srl"), ["ethernet-1/1", "ethernet-1/99"]) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(["ethernet-1/1", "ethernet-1/99"], run.Result.Interfaces.Select(static entry => entry.Interface));
		Assert.Equal([PortDownOutcome.AlreadyUp, PortDownOutcome.NotFound], run.Result.Interfaces.Select(static entry => entry.Outcome));
	}
}
