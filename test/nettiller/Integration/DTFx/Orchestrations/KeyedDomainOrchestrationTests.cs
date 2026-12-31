// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Keyed credential domains through the orchestrations: a target that names <c>ServiceKey = "lab"</c> is served by the <c>lab</c> registration of the activities (task names
/// carry the key as a prefix) and logs in with the <c>lab</c> account, while every other target uses the default domain and its account.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KeyedDomainOrchestrationTests(DtfxFixture fixture) : IClassFixture<DtfxFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private DtfxHost Host => fixture.Host;

	private static ScriptedServerOptions OnlyAccount(string user, string password) => new() { Accounts = new Dictionary<string, string>(StringComparer.Ordinal) { [user] = password } };

	private Task<DtfxRun<DeviceRunResultV2>> RunAsync(DeviceTargetV2 target, CancellationToken testToken) =>
		Host.RunDeviceAsync(new DeviceRunInputV2(target, new CommandRunSpecV2(["show version"])) { Retry = DtfxOperations.Retry(1) }, testToken);

	#region Routing

	/// <summary>
	/// Verifies that a target in the <c>lab</c> domain is served by the <c>lab</c> activities: every scheduled task carries the <c>lab/</c> prefix, and the device sees the
	/// <c>lab</c> account log in (it accepts no other).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_ForATargetInTheLabDomain_UsesTheLabActivitiesAndTheLabAccount()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(OnlyAccount(ScriptedCredentials.LAB_USER, ScriptedCredentials.LAB_PASSWORD), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		DtfxRun<DeviceRunResultV2> run = await RunAsync(DtfxOperations.Target(device, "cisco_ios", serviceKey: DtfxDomain.LAB), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Completed.Outcome);
		Assert.Equal([ScriptedCredentials.LAB_USER], device.Logins);
		Assert.Equal([$"{DtfxDomain.LAB}/{DtfxOperations.SEND_BATCH}"], run.History.ScheduledNames);
	}

	/// <summary>
	/// Verifies that the domains do not share credentials: the default account is refused by a device that only knows the <c>lab</c> account, and the <c>lab</c> account by a
	/// device that only knows the default account, each as <c>AuthFailed</c> with no retry.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WithTheOtherDomainsAccount_FailsAuthFailed()
	{
		// Arrange
		await using ScriptedSshServer labOnly = await DeviceScenarios.For("cisco_ios").StartServerAsync(OnlyAccount(ScriptedCredentials.LAB_USER, ScriptedCredentials.LAB_PASSWORD), cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer defaultOnly = await DeviceScenarios.For("cisco_ios").StartServerAsync(OnlyAccount(ScriptedCredentials.USER, ScriptedCredentials.PASSWORD), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DtfxRun<DeviceRunResultV2>[] runs = await Task.WhenAll(
			RunAsync(DtfxOperations.Target(labOnly, "cisco_ios", "lab-only-with-default"), testToken),
			RunAsync(DtfxOperations.Target(defaultOnly, "cisco_ios", "default-only-with-lab", DtfxDomain.LAB), testToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, runs[0].Completed.ErrorCode);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, runs[1].Completed.ErrorCode);
		Assert.Empty(labOnly.Logins);
		Assert.Empty(defaultOnly.Logins);
		Assert.Equal(1, runs[0].History.Scheduled(DtfxOperations.SEND_BATCH));
	}

	/// <summary>
	/// Verifies a fleet that mixes the domains: each child orchestration routes its device to its own domain (the child histories carry the <c>lab/</c> prefix or none), and
	/// every device sees only the account of its domain.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_OnAFleetOfBothDomains_RoutesEachDeviceToItsOwnCredentials()
	{
		// Arrange
		await using ScriptedSshServer defaultDevice = await DeviceScenarios.For("cisco_ios").StartServerAsync(OnlyAccount(ScriptedCredentials.USER, ScriptedCredentials.PASSWORD), cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer labDevice = await DeviceScenarios.For("cisco_ios").StartServerAsync(OnlyAccount(ScriptedCredentials.LAB_USER, ScriptedCredentials.LAB_PASSWORD), cancellationToken: TestContext.Current.CancellationToken);
		FleetRunInputV2 input = new(
			[DtfxOperations.Target(defaultDevice, "cisco_ios", "default-device"), DtfxOperations.Target(labDevice, "cisco_ios", "lab-device", DtfxDomain.LAB)],
			new CommandRunSpecV2(["show version"]))
		{
			Retry = DtfxOperations.Retry(1),
		};

		// Act
		DtfxRun<FleetResultV2> run = await Host.RunFleetAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, run.Completed.Summary.Succeeded);
		Assert.Equal([ScriptedCredentials.USER], defaultDevice.Logins);
		Assert.Equal([ScriptedCredentials.LAB_USER], labDevice.Logins);
		IReadOnlyList<(OrchestrationState State, DtfxHistory History)> tree = await Host.GetTreeAsync(run.InstanceId);
		string[] scheduled = [.. tree.SelectMany(static node => node.History.ScheduledNames)];
		Assert.Contains(DtfxOperations.SEND_BATCH, scheduled);
		Assert.Contains($"{DtfxDomain.LAB}/{DtfxOperations.SEND_BATCH}", scheduled);
		Assert.Equal(2, scheduled.Length);
	}

	#endregion
}
