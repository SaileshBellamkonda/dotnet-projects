// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Tests of the session write gate that the lists register, asked directly with the requests that a session builds: which kinds of write are judged and which are not, how a text of several lines is judged, what a device type that has no list or no driver
/// gets, what the decision holds, that the gate needs no operation of a client call, and that the gate and the command policy decide alike because they read one list.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DangerousCommandWriteGateTests : IDisposable
{
	private const string DENIED = "deny-list.dangerous-command";

	private readonly ServiceProvider _provider = Build();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();

	private static ServiceProvider Build()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDefaultDrivers().AddDangerousCommandLists());
		return services.BuildServiceProvider();
	}

	private static GatedWrite Write(WriteKind kind, string text) => new() { Kind = kind, Text = text };

	private static WriteGateRequest Request(string deviceType, params IReadOnlyList<GatedWrite> writes) => new() { DeviceType = deviceType, Writes = writes };

	private DangerousCommandWriteGate Gate => _provider.GetServices<ISessionWriteGate>().OfType<DangerousCommandWriteGate>().Single();

	private async Task<CommandPolicyDecision> AskAsync(string deviceType, params IReadOnlyList<GatedWrite> writes) => await Gate.EvaluateAsync(Request(deviceType, writes), Ct);

	/// <summary>
	/// Verifies that the container hands out one gate of this package, and that the gate is the one that the verbs register.
	/// </summary>
	[Fact]
	public void TheContainer_HandsOutEachGateOfThisPackageOnce()
	{
		// Act
		Type[] gates = [.. _provider.GetServices<ISessionWriteGate>().Select(static gate => gate.GetType())];

		// Assert
		Assert.Equal([typeof(DangerousCommandWriteGate), typeof(DangerousOperationWriteGate)], gates);
	}

	/// <summary>
	/// Verifies that the gate judges the text of a command, a configuration line, the command that enters configuration mode, a raw write and a save command that a caller named, and refuses each that the list of the platform denies with the fixed reason
	/// code, and allows a text that the list does not hold.
	/// </summary>
	/// <param name="kind">The kind of the write.</param>
	/// <param name="text">The text of the write.</param>
	/// <param name="denied">Whether the gate refuses it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(WriteKind.Command, "reload", true)]
	[InlineData(WriteKind.Command, "RELOAD in 5", true)]
	[InlineData(WriteKind.Command, "show clock", false)]
	[InlineData(WriteKind.ConfigLine, "erase startup-config", true)]
	[InlineData(WriteKind.ConfigLine, "hostname lab1", false)]
	[InlineData(WriteKind.ConfigModeCommand, "format", true)]
	[InlineData(WriteKind.ConfigModeCommand, "configure terminal", false)]
	[InlineData(WriteKind.Raw, "write erase\r\n", true)]
	[InlineData(WriteKind.Raw, "show version\r\n", false)]
	[InlineData(WriteKind.Save, "write erase", true)]
	[InlineData(WriteKind.Save, "", false)]
	[InlineData(WriteKind.Save, "write memory", false)]
	public async Task EvaluateAsync_TheTextOfAJudgedKind_IsRefusedWhenTheListDeniesIt(WriteKind kind, string text, bool denied)
	{
		// Act
		CommandPolicyDecision decision = await AskAsync("cisco_ios", Write(kind, text));

		// Assert
		Assert.Equal(!denied, decision.Allowed);
		Assert.False(decision.RequiresApproval);
		Assert.Equal(denied ? DENIED : "policy.allowed", decision.ReasonCode);
	}

	/// <summary>
	/// Verifies that the comment of a commit and the direction and path of an upload are not judged, even when the text is a command of the list: neither is a command of the device, and a commit with a comment that begins with a word of a list is
	/// allowed, for every device type that has a list.
	/// </summary>
	/// <param name="deviceType">The device type of the request.</param>
	/// <param name="kind">The kind of the write.</param>
	/// <param name="text">The text of the write.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("cisco_ios", WriteKind.Commit, "reload")]
	[InlineData("cisco_ios", WriteKind.Commit, "write erase before the window")]
	[InlineData("linux", WriteKind.Commit, "reboot after the upgrade")]
	[InlineData("cisco_ios", WriteKind.FileTransfer, "reload")]
	[InlineData("cisco_ios", WriteKind.FileTransfer, "erase flash:/image.bin")]
	[InlineData("linux", WriteKind.FileTransfer, "reboot")]
	public async Task EvaluateAsync_TheTextOfACommitOrAnUpload_IsNotJudged(string deviceType, WriteKind kind, string text)
	{
		// Act
		CommandPolicyDecision decision = await AskAsync(deviceType, Write(kind, text));

		// Assert
		Assert.True(decision.Allowed);
	}

	/// <summary>
	/// Verifies that a kind of write that the gate does not know (a value that a later version of the core adds) is judged as text, so that it is refused when its text is on the list, and is not let through unseen.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ThePathOfAKindThatIsNotKnown_IsJudgedAsText()
	{
		// Act
		CommandPolicyDecision refused = await AskAsync("cisco_ios", Write((WriteKind)99, "reload"));
		CommandPolicyDecision allowed = await AskAsync("cisco_ios", Write((WriteKind)99, "show clock"));

		// Assert
		Assert.False(refused.Allowed);
		Assert.True(allowed.Allowed);
	}

	/// <summary>
	/// Verifies that a text of several lines is judged line by line, whichever kind it is and however the lines are ended, so that a dangerous line after a safe one is refused, and that a text of safe lines is allowed.
	/// </summary>
	/// <param name="kind">The kind of the write.</param>
	/// <param name="text">The text of the write.</param>
	/// <param name="denied">Whether the gate refuses it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(WriteKind.Raw, "show clock\r\nreload\r\n", true)]
	[InlineData(WriteKind.Raw, "show clock\nreload\n", true)]
	[InlineData(WriteKind.Raw, "show clock\rreload\r", true)]
	[InlineData(WriteKind.Raw, "show clock\r\n\r\n  WRITE   ERASE\r\n", true)]
	[InlineData(WriteKind.Raw, "show clock\r\nshow version\r\n", false)]
	[InlineData(WriteKind.Raw, "show reload\r\n", false)]
	[InlineData(WriteKind.Command, "show clock\nreload", true)]
	[InlineData(WriteKind.ConfigLine, "hostname lab1\r\nwrite erase", true)]
	public async Task EvaluateAsync_ATextOfSeveralLines_IsJudgedLineByLine(WriteKind kind, string text, bool denied)
	{
		// Act
		CommandPolicyDecision decision = await AskAsync("cisco_ios", Write(kind, text));

		// Assert
		Assert.Equal(!denied, decision.Allowed);
	}

	/// <summary>
	/// Verifies that a request is refused when any of its writes is, wherever the write stands, that a commit or an upload beside a dangerous command does not let it through, and that a request without a write is allowed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ARequest_IsRefusedWhenAnyOfItsWritesIsWhereverItStands()
	{
		// Act
		bool[] allowed =
		[
			(await AskAsync("cisco_ios", Write(WriteKind.ConfigLine, "reload"), Write(WriteKind.ConfigLine, "hostname lab1"), Write(WriteKind.Commit, string.Empty))).Allowed,
			(await AskAsync("cisco_ios", Write(WriteKind.ConfigLine, "hostname lab1"), Write(WriteKind.ConfigLine, "reload"), Write(WriteKind.Commit, string.Empty))).Allowed,
			(await AskAsync("cisco_ios", Write(WriteKind.Commit, "x"), Write(WriteKind.FileTransfer, "Put /x"), Write(WriteKind.ConfigLine, "write erase"))).Allowed,
			(await AskAsync("cisco_ios", Write(WriteKind.ConfigLine, "hostname lab1"), Write(WriteKind.Commit, "reload"))).Allowed,
			(await AskAsync("cisco_ios")).Allowed,
		];

		// Assert
		Assert.Equal([false, false, false, true, true], allowed);
	}

	/// <summary>
	/// Verifies that the gate answers from the device type of the request: a platform that has no list, a device type that no driver is registered for, a key with a protocol suffix and the generic platform are allowed, an alias of a platform and a key in another letter case
	/// answer with the list of the platform, and the same text is refused on the platform that lists it.
	/// </summary>
	/// <param name="deviceType">The device type of the request.</param>
	/// <param name="denied">Whether <c>reload</c> is refused for it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("cisco_ios", true)]
	[InlineData("cisco_xe", true)]
	[InlineData("cisco_ioswlc", true)]
	[InlineData("CISCO_IOS", true)]
	[InlineData("linux", false)]
	[InlineData("frr", false)]
	[InlineData("generic", false)]
	[InlineData("acme_os", false)]
	[InlineData("cisco_ios_ssh", false)]
	public async Task EvaluateAsync_TheDeviceTypeOfTheRequest_SelectsTheList(string deviceType, bool denied)
	{
		// Act
		CommandPolicyDecision decision = await AskAsync(deviceType, Write(WriteKind.Command, "reload"));

		// Assert
		Assert.Equal(!denied, decision.Allowed);
	}

	/// <summary>
	/// Verifies that a request that has no operation, as one of a session that was built by hand has none, is judged by its text and its device type alone, and that an operation does not change the decision.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ARequestWithoutAnOperation_IsJudgedByItsTextAlone()
	{
		// Arrange
		PolicyContext operation = new() { Kind = DeviceOperationKind.Execute, Host = "192.0.2.10", Port = 22, DeviceType = "cisco_ios", Identity = "192.0.2.10:22" };
		WriteGateRequest without = new() { DeviceType = "cisco_ios", Operation = null, Writes = [Write(WriteKind.Command, "reload")] };
		WriteGateRequest with = new() { DeviceType = "cisco_ios", Operation = operation, Writes = [Write(WriteKind.Command, "reload")] };

		// Act
		CommandPolicyDecision[] decisions = [await Gate.EvaluateAsync(without, Ct), await Gate.EvaluateAsync(with, Ct)];

		// Assert
		Assert.All(decisions, static decision => Assert.Equal(DENIED, decision.ReasonCode));
	}

	/// <summary>
	/// Verifies that the gate follows the lists of the container: a list that was updated is the list in force, and a list that was removed allows.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_FollowsTheListsOfTheContainer()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDefaultDrivers().AddDangerousCommandLists().UpdateDangerousCommandLists("cisco_ios", new DangerousCommandList { Commands = ["show tech-support"] }).RemoveDangerousCommandLists("linux"));
		await using ServiceProvider provider = services.BuildServiceProvider();
		DangerousCommandWriteGate gate = provider.GetServices<ISessionWriteGate>().OfType<DangerousCommandWriteGate>().Single();

		// Act
		bool[] allowed =
		[
			(await gate.EvaluateAsync(Request("cisco_ios", Write(WriteKind.Command, "reload")), Ct)).Allowed,
			(await gate.EvaluateAsync(Request("cisco_ios", Write(WriteKind.Command, "show tech-support")), Ct)).Allowed,
			(await gate.EvaluateAsync(Request("linux", Write(WriteKind.Command, "reboot")), Ct)).Allowed,
			(await gate.EvaluateAsync(Request("juniper_junos", Write(WriteKind.Command, "request system zeroize")), Ct)).Allowed,
		];

		// Assert
		Assert.Equal([true, false, true, false], allowed);
	}

	/// <summary>
	/// Verifies that the gate and the command policy decide alike for the same command, for a spread of commands that the lists deny and allow, because both read the list of the platform and nothing else.
	/// </summary>
	/// <param name="deviceType">The device type of the request.</param>
	/// <param name="command">The command.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("cisco_ios", "reload")]
	[InlineData("cisco_ios", "reload in 5")]
	[InlineData("cisco_ios", "show reload")]
	[InlineData("cisco_ios", "  WRITE   ERASE  ")]
	[InlineData("cisco_ios", "wr er")]
	[InlineData("cisco_ios", "")]
	[InlineData("linux", "sudo reboot")]
	[InlineData("linux", "rm -rf /*")]
	[InlineData("linux", "mkfs.ext4 /dev/sda1")]
	[InlineData("linux", "uptime; reboot")]
	[InlineData("mikrotik_routeros", "/system reset-configuration")]
	[InlineData("generic", "reload")]
	[InlineData("acme_os", "reload")]
	public async Task EvaluateAsync_ForACommand_DecidesAsTheCommandPolicyDoes(string deviceType, string command)
	{
		// Arrange
		ICommandPolicy policy = _provider.GetServices<ICommandPolicy>().Single();
		PolicyContext context = new() { Kind = DeviceOperationKind.SendCommand, Host = "192.0.2.10", Port = 22, DeviceType = deviceType, Identity = "192.0.2.10:22" };

		// Act
		CommandPolicyDecision fromPolicy = policy.Evaluate(context, [command]);
		CommandPolicyDecision fromGate = await AskAsync(deviceType, Write(WriteKind.Command, command));

		// Assert
		Assert.Equal(fromPolicy.Allowed, fromGate.Allowed);
		Assert.Equal(fromPolicy.ReasonCode, fromGate.ReasonCode);
	}

	/// <summary>
	/// Verifies that the gate refuses a missing request with the name of the parameter.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_WithoutARequest_Throws()
	{
		// Act
		ArgumentNullException failure = await Assert.ThrowsAsync<ArgumentNullException>(async () => await Gate.EvaluateAsync(null!, Ct));

		// Assert
		Assert.Equal("request", failure.ParamName);
	}
}
