// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: configuration lines of the <c>mikrotik_routeros</c> driver over real SSH. RouterOS has no configuration mode, no commit and nothing to save: a line takes effect when it is entered, so the family tests
/// are those of a platform without a commit model, and the login name carries the options that give the session a terminal it can use.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers a test class through its public visibility, and this class only inherits its tests.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikConfigTests() : ConfigFamilyTests("mikrotik_routeros")
{
	/// <summary>
	/// Verifies that the login name the client sends carries the options of the platform after the account (RouterOS reads them: no colours, no terminal detection, 512 columns and 1000 rows), that the server
	/// accepted the account named before them, and that the first command of the session is answered.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_OverRealSsh_LogsInWithTheSizeOptionsAfterTheAccount()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(DeviceType, cancellationToken: TestContext.Current.CancellationToken);
		DeviceScenario scenario = rig.Scenario;
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Contains(scenario.ShowExpected, result.Output, StringComparison.Ordinal);
		Assert.Equal([ScriptedCredentials.USER + "+ct512w1000h"], rig.Server.LoginNames);
		Assert.Equal([ScriptedCredentials.USER], rig.Server.Logins);
	}
}
