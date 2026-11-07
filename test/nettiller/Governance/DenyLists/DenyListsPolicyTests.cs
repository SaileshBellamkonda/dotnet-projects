// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Tests of the command policy that the verbs register: what it decides for the platform of a request (a list of the platform denies, no list allows, a device type that is not a key allows, an alias answers with its platform), what it never does (match
/// an abbreviation, show a command), and what the client does with it through two credential domains, one over a session protocol like SSH and one like Telnet, which are served by one list of one base device type.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DenyListsPolicyTests : IDisposable
{
	private const string CANARY = "canary-4711";

	private readonly List<ServiceProvider> _providers = [];

	private readonly List<ListsRig> _rigs = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		foreach (ListsRig rig in _rigs)
		{
			rig.Dispose();
		}
	}

	private static string Refusal(string code) => $"The request was refused by the command policy (reason code: {code}). Nothing was sent to the device.";

	private static PolicyContext Context(string deviceType) => new() { Kind = DeviceOperationKind.SendCommand, Host = "192.0.2.10", Port = 22, DeviceType = deviceType, Identity = "192.0.2.10:22" };

	private ICommandPolicy Policy(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers =>
		{
			_ = drivers.AddDefaultDrivers();
			configure(drivers);
		});
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider.GetServices<ICommandPolicy>().Single();
	}

	private ListsRig Rig(Action<IDriversBuilder> drivers)
	{
		ListsRig rig = new(drivers);
		_rigs.Add(rig);
		return rig;
	}

	#region The decision

	/// <summary>
	/// Verifies that the policy denies a command of the list of the platform, with the fixed reason code and nothing else, and allows a command that the list does not hold, for the device types written out here.
	/// </summary>
	/// <param name="deviceType">The device type of the request.</param>
	/// <param name="command">The command.</param>
	/// <param name="denied">Whether the policy denies it.</param>
	[Theory]
	[InlineData("cisco_ios", "reload", true)]
	[InlineData("cisco_ios", "reload in 5", true)]
	[InlineData("cisco_ios", "WRITE   ERASE", true)]
	[InlineData("cisco_ios", "delete /force flash:image.bin", true)]
	[InlineData("cisco_ios", "show clock", false)]
	[InlineData("cisco_ios", "show reload", false)]
	[InlineData("juniper_junos", "request system zeroize", true)]
	[InlineData("juniper_junos", "reload", false)]
	[InlineData("linux", "sudo reboot", true)]
	[InlineData("linux", "reload", false)]
	[InlineData("mikrotik_routeros", "/system reboot", true)]
	[InlineData("fortinet", "execute factoryreset", true)]
	public void Evaluate_ACommandOfTheListOfThePlatform_IsDeniedAndAnyOtherIsAllowed(string deviceType, string command, bool denied)
	{
		// Arrange
		ICommandPolicy policy = Policy(static drivers => drivers.AddDangerousCommandLists());

		// Act
		CommandPolicyDecision decision = policy.Evaluate(Context(deviceType), [command]);

		// Assert
		Assert.Equal(!denied, decision.Allowed);
		Assert.False(decision.RequiresApproval);
		Assert.Equal(denied ? "deny-list.dangerous-command" : "policy.allowed", decision.ReasonCode);
	}

	/// <summary>
	/// Verifies that the same text is denied on the device type whose list holds it and allowed on another, in one container.
	/// </summary>
	[Fact]
	public void Evaluate_TheSameCommandOnTwoDeviceTypes_IsDeniedOnOneAndAllowedOnTheOther()
	{
		// Arrange
		ICommandPolicy policy = Policy(static drivers => drivers.AddDangerousCommandLists());

		// Act
		bool[] allowed = [policy.Evaluate(Context("cisco_ios"), ["reload"]).Allowed, policy.Evaluate(Context("linux"), ["reload"]).Allowed, policy.Evaluate(Context("generic"), ["reload"]).Allowed];

		// Assert
		Assert.Equal([false, true, true], allowed);
	}

	/// <summary>
	/// Verifies that a request is denied when any command of it is on the list, whatever its position, and allowed when none is, and that an empty batch is allowed.
	/// </summary>
	[Fact]
	public void Evaluate_ABatch_IsDeniedWhenAnyCommandIsOnTheListWhereverItStands()
	{
		// Arrange
		ICommandPolicy policy = Policy(static drivers => drivers.AddDangerousCommandLists());

		// Act
		bool[] allowed =
		[
			policy.Evaluate(Context("cisco_ios"), ["reload", "show clock", "show version"]).Allowed,
			policy.Evaluate(Context("cisco_ios"), ["show clock", "reload", "show version"]).Allowed,
			policy.Evaluate(Context("cisco_ios"), ["show clock", "show version", "reload"]).Allowed,
			policy.Evaluate(Context("cisco_ios"), ["show clock", "show version"]).Allowed,
			policy.Evaluate(Context("cisco_ios"), []).Allowed,
		];

		// Assert
		Assert.Equal([false, false, false, true, true], allowed);
	}

	/// <summary>
	/// Verifies that an alias of a platform is answered with the list of its platform, the wireless controller that shares the description of Cisco IOS included, and that a device type with a protocol suffix, a device type that no driver is registered for and a platform that has no list are allowed: the policy judges the platforms that have a list.
	/// </summary>
	/// <param name="deviceType">The device type of the request.</param>
	/// <param name="denied">Whether <c>reload</c> is denied for it.</param>
	[Theory]
	[InlineData("cisco_ios", true)]
	[InlineData("cisco_xe", true)]
	[InlineData("cisco_ioswlc", true)]
	[InlineData("CISCO_IOS", true)]
	[InlineData("cisco_ios_ssh", false)]
	[InlineData("cisco_ios_telnet", false)]
	[InlineData("acme_os", false)]
	[InlineData("generic", false)]
	[InlineData("terminal_server", false)]
	public void Evaluate_ADeviceTypeThatIsNotKeyOfAListedPlatform_IsAllowed(string deviceType, bool denied)
	{
		// Arrange
		ICommandPolicy policy = Policy(static drivers => drivers.AddDangerousCommandLists());

		// Act
		bool allowed = policy.Evaluate(Context(deviceType), ["reload"]).Allowed;

		// Assert
		Assert.Equal(!denied, allowed);
	}

	/// <summary>
	/// Verifies that the policy matches text and nothing else: an abbreviation, an alias of a command and a command with a word in front of it are allowed, which is documented by this test, because a list is a guard against a slip and not an authorization system.
	/// </summary>
	/// <param name="command">The command as it is typed.</param>
	[Theory]
	[InlineData("rel")]
	[InlineData("wr er")]
	[InlineData("write erase-all")]
	[InlineData("erase startup")]
	[InlineData("del /force flash:x")]
	[InlineData("do reload")]
	[InlineData("reload_now")]
	public void Evaluate_AnAbbreviationOrAnAliasOfADangerousCommand_IsNotMatched(string command)
	{
		// Arrange
		ICommandPolicy policy = Policy(static drivers => drivers.AddDangerousCommandLists());

		// Act
		CommandPolicyDecision decision = policy.Evaluate(Context("cisco_ios"), [command]);

		// Assert
		Assert.True(decision.Allowed);
	}

	/// <summary>
	/// Verifies that the policy follows the lists of the container: a list that was updated is the one in force, a list that was removed allows, a driver that was removed leaves the device type allowed, and a list added for a driver that came later denies.
	/// </summary>
	[Fact]
	public void Evaluate_FollowsTheListsOfTheContainer()
	{
		// Arrange
		ICommandPolicy updated = Policy(static drivers => drivers.AddDangerousCommandLists().UpdateDangerousCommandLists("cisco_ios", new DangerousCommandList { Commands = ["show tech-support"] }));
		ICommandPolicy removed = Policy(static drivers => drivers.AddDangerousCommandLists().RemoveDangerousCommandLists("cisco_ios"));
		ICommandPolicy gone = Policy(static drivers => drivers.AddDangerousCommandLists().RemoveDriver("cisco_ios"));
		ICommandPolicy added = Policy(static drivers =>
		{
			PlatformDescriptor acme = new() { Name = "acme_os" };
			_ = drivers.AddDangerousCommandLists("acme_os", new DangerousCommandList { Commands = ["acme wipe"] }).AddDriver(acme, () => new DescriptorDriver(acme));
		});

		// Act
		bool[] allowed =
		[
			updated.Evaluate(Context("cisco_ios"), ["reload"]).Allowed,
			updated.Evaluate(Context("cisco_ios"), ["show tech-support"]).Allowed,
			removed.Evaluate(Context("cisco_ios"), ["reload"]).Allowed,
			gone.Evaluate(Context("cisco_ios"), ["reload"]).Allowed,
			added.Evaluate(Context("acme_os"), ["acme wipe now"]).Allowed,
			added.Evaluate(Context("acme_os"), ["acme show"]).Allowed,
		];

		// Assert
		Assert.Equal([true, false, true, true, false, true], allowed);
	}

	/// <summary>
	/// Verifies that the policy refuses a missing context and a missing list of commands, and a missing command in the list, with the name of the parameter.
	/// </summary>
	[Fact]
	public void Evaluate_WithMissingArguments_Throws()
	{
		// Arrange
		ICommandPolicy policy = Policy(static drivers => drivers.AddDangerousCommandLists());

		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentNullException>(() => policy.Evaluate(null!, ["reload"])).ParamName,
			Assert.Throws<ArgumentNullException>(() => policy.Evaluate(Context("cisco_ios"), null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => policy.Evaluate(Context("cisco_ios"), ["show clock", null!])).ParamName,
		];

		// Assert
		Assert.Equal(["context", "commands", "command"], names);
	}

	/// <summary>
	/// Verifies that a container that never added the lists has no policy of this package, so nothing of the lists is in force.
	/// </summary>
	[Fact]
	public void AContainerWithoutTheLists_HasNoPolicyOfThisPackage()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDefaultDrivers().RemoveDangerousCommandLists("cisco_ios"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICommandPolicy[] policies = [.. provider.GetServices<ICommandPolicy>()];

		// Assert
		Assert.Empty(policies);
	}

	#endregion

	#region Through the client

	/// <summary>
	/// Verifies that the same list of <c>cisco_ios</c> denies in the credential domain that reaches the device over a protocol like SSH and in the one that reaches it over a protocol like Telnet, with the fixed refusal, before anything is opened, and that the same command is not refused on another device type of the same domain.
	/// </summary>
	/// <param name="telnet">Whether the request goes through the domain of the Telnet-like protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_OfADangerousCommand_IsRefusedInEveryDomainBeforeAnythingOpens(bool telnet)
	{
		// Arrange
		ListsRig rig = Rig(static drivers => drivers.AddDangerousCommandLists());
		INetTillerClient client = telnet ? rig.LabClient : rig.Client;
		RecordingTransportFactory transports = telnet ? rig.Telnet : rig.Ssh;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(ListsRig.Target("cisco_ios"), "reload in 5", cancellationToken: Ct));
		DeviceUnsupportedException batch = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandsAsync(ListsRig.Target("cisco_ios"), ["show clock", "write erase"], cancellationToken: Ct));
		DeviceUnsupportedException alias = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(ListsRig.Target("cisco_xe"), "reload", cancellationToken: Ct));

		// Assert
		Assert.Equal(Refusal("deny-list.dangerous-command"), refusal.Message);
		Assert.Equal(refusal.Message, batch.Message);
		Assert.Equal(refusal.Message, alias.Message);
		Assert.Empty(transports.Transports);
	}

	/// <summary>
	/// Verifies that a command that the list does not hold runs on the device type that has the list, in both domains, and returns its output, and that a request for another device type, whose list does not hold the command, runs too.
	/// </summary>
	/// <param name="telnet">Whether the request goes through the domain of the Telnet-like protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_OfACommandNotOnTheList_RunsOnTheDeviceTypeThatHasOne(bool telnet)
	{
		// Arrange
		ListsRig rig = Rig(static drivers => drivers.AddDangerousCommandLists());
		INetTillerClient client = telnet ? rig.LabClient : rig.Client;

		// Act
		CommandResult result = await client.SendCommandAsync(ListsRig.Target("cisco_ios"), "show clock", cancellationToken: Ct);

		// Assert
		Assert.Contains("12:00:00.000 UTC Mon Nov 17 2025", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a command on the list of another platform runs on a device type whose list does not hold it: <c>reload</c> is on the list of Cisco IOS and not on the list of Linux, so a Linux host is not refused it by this policy.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OfACommandOnTheListOfAnotherPlatform_IsNotRefusedForThisOne()
	{
		// Arrange
		ListsRig rig = Rig(static drivers => drivers.AddDangerousCommandLists());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => rig.Client.SendCommandAsync(ListsRig.Target("linux"), "reload", cancellationToken: Ct));

		// Assert
		Assert.DoesNotContain("refused by the command policy", failure?.Message ?? string.Empty, StringComparison.Ordinal);
		Assert.Single(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that a refusal carries the fixed text with the reason code and shows neither the command nor the command of the list that matched.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OfADangerousCommand_QuotesNothingInTheRefusal()
	{
		// Arrange
		ListsRig rig = Rig(static drivers => drivers.AddDangerousCommandLists());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(ListsRig.Target("cisco_ios"), $"reload {CANARY}", cancellationToken: Ct));

		// Assert
		string everything = refusal.ToString();
		Assert.DoesNotContain(CANARY, everything, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", everything, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(Refusal("deny-list.dangerous-command"), refusal.Message);
	}

	/// <summary>
	/// Verifies that without the lists the same request is not refused by a policy: the request opens a session.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithoutTheLists_IsNotRefused()
	{
		// Arrange
		ListsRig rig = Rig(static _ => { });

		// Act
		_ = await Record.ExceptionAsync(() => rig.Client.SendCommandAsync(ListsRig.Target("cisco_ios"), "reload", cancellationToken: Ct));

		// Assert
		Assert.Single(rig.Ssh.Transports);
	}

	#endregion
}
