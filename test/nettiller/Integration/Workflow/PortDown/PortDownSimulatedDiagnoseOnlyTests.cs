// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix on the platforms PortDown only diagnoses (PAN-OS and FortiOS, whose link-state commands and wording the catalog does not claim to know), and on device types
/// that end without an interface being inspected: those with no profile (generic, terminal servers, wireless controllers), those whose profile has no key in the driver registry, and Telnet device
/// types, which a worker without the Telnet package cannot connect to.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedDiagnoseOnlyTests(PortDownFixture fixture) : IClassFixture<PortDownFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private WorkflowIntegrationHost Host => fixture.Host;

	/// <summary>Gets the platforms PortDown only diagnoses.</summary>
	public static TheoryData<string> Platforms => PortPlatformCase.Keys(static platform => !platform.SupportsRemediation);

	/// <summary>Gets device types with no profile in the catalog: platforms without one, names the registry does not hold, and names that carry a protocol suffix, which no registry holds.</summary>
	public static TheoryData<string> UnsupportedTypes => ["generic", "generic_termserver", "terminal_server", "cisco_ioswlc", "cisco_ioswlc_telnet", "cisco_asa_telnet", "linux_telnet", "not_a_real_os"];

	/// <summary>Verifies that a device type with no profile ends as unsupported, without a connection.</summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(UnsupportedTypes))]
	public Task Unsupported_DeviceTypeWithNoProfileEndsWithoutAConnection(string deviceType) => PortDownScenarios.UnsupportedAsync(Host, deviceType, TestContext.Current.CancellationToken);

	/// <summary>Verifies that diagnosis only ends as <c>Diagnosed</c> and runs the catalog's diagnostic commands for the port, in order.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task Diagnosed_RunsTheCatalogsDiagnosticCommands(string key) => PortDownScenarios.DiagnosedAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that asked to remediate, PortDown cannot classify the port, ends as <c>Unverifiable</c> and sends no configuration.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task Remediate_EndsAsUnverifiableAndConfiguresNothing(string key) => PortDownScenarios.NotRemediableAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
