// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The scenarios of the PortDown simulation matrix that depend on a vendor's wording and configuration syntax: classifying a port from the status text (up, shut down, not found),
/// the diagnostics the catalog runs, the dry run, the built-in deny list, and the device refusing the shutdown line. Every platform runs them; a derived class names its platforms by
/// hiding <see cref="Platforms"/>. The real <c>PortDown</c> workflow, the real steps and drivers and a real SSH server run end to end; only the device is simulated, and
/// its text is ours (see <see cref="PortStatusRenderer"/>).
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class PortDownSimulatedCoreTests(PortDownFixture fixture) : IClassFixture<PortDownFixture>
{
	/// <summary>The longest a row may take: the slowest platform needs several real seconds for every SSH session.</summary>
	protected const int TIMEOUT_MILLISECONDS = 300_000;

	/// <summary>Gets the platforms of the class, as theory data of <see cref="PortPlatformCase.Key"/>; a derived class hides it.</summary>
	public static TheoryData<string> Platforms => [];

	/// <summary>Gets the host of this class.</summary>
	private protected WorkflowIntegrationHost Host => fixture.Host;

	/// <summary>Verifies that a port that is up ends as <c>AlreadyUp</c> and the device is sent no configuration.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task AlreadyUp_EndsAsAlreadyUpAndConfiguresNothing(string key) => PortDownScenarios.AlreadyUpAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a port the device does not have ends as <c>NotFound</c> in the platform's wording of "no such interface".</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task NotFound_EndsAsNotFoundAndConfiguresNothing(string key) => PortDownScenarios.NotFoundAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a status text no pattern of the platform recognises leaves the port unknown: it ends as <c>Unverifiable</c> and the device is sent no configuration.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task UnknownState_EndsAsUnverifiableAndConfiguresNothing(string key) => PortDownScenarios.UnknownStateAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a port somebody shut down ends as <c>SkippedAdminDown</c> and is left as found.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task SkippedAdminDown_LeavesThePortAsFound(string key) => PortDownScenarios.SkippedAdminDownAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that diagnosis only ends as <c>Diagnosed</c> and runs the catalog's diagnostic commands for the port, in order.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task Diagnosed_RunsTheCatalogsDiagnosticCommands(string key) => PortDownScenarios.DiagnosedAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a dry run ends as <c>Planned</c> with the catalog's lines as the planned commands and sends the device nothing.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task Planned_ListsTheBounceAndSendsNothing(string key) => PortDownScenarios.PlannedAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a protected port (management, loopback) that is down ends as <c>SkippedByPolicy</c> even where an allow pattern would let it.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task SkippedByPolicy_BuiltInDenyListProtectsManagementPorts(string key) => PortDownScenarios.SkippedByBuiltInDenyListAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that a device which refuses the shutdown line ends the bounce as <c>RemediationFailed</c> with the platform's error code and leaves the port as found (see
	/// <see cref="PortPlatformCase.RejectedShutdownErrorCode"/> for the platforms that differ).
	/// </summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task RejectedShutdown_FailsTheBounceAndLeavesThePortAsFound(string key) => PortDownScenarios.RejectedShutdownAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
