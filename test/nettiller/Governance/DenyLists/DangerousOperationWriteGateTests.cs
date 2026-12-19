// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the gate judges the operations of the experimental endpoint model

using GoldBull.NetTiller.Testing;

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The gate that refuses a typed operation by its name: the patterns of the endpoint descriptor of its protocol, in the credential domain of the call, and nothing of a command line.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DangerousOperationWriteGateTests
{
	private const string DENIED = "deny-list.dangerous-command";

	private const string ALLOWED = "policy.allowed";

	private const string PROTOCOL = "echo";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceEndpointDescriptor Echo(params string[] dangerous) => new() { Key = PROTOCOL, DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, DangerousOperations = dangerous };

	private static ServiceProvider Build(DeviceEndpointDescriptor descriptor)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "linux")
			.AddEndpointProtocol("Tests", descriptor)
			.ConfigureDrivers(static drivers => drivers.AddDangerousCommandLists());
		return services.BuildServiceProvider();
	}

	private static DangerousOperationWriteGate GateOf(IServiceProvider provider) => provider.GetServices<ISessionWriteGate>().OfType<DangerousOperationWriteGate>().Single();

	private static WriteGateRequest Request(string? operationName, string? protocol = PROTOCOL, string? domain = null, WriteKind kind = WriteKind.Operation, string text = "echo run /a") => new()
	{
		DeviceType = "linux",
		Writes = [new GatedWrite { Kind = kind, Text = text }],
		Operation = new PolicyContext
		{
			Kind = DeviceOperationKind.Management,
			Host = "dev-1",
			Port = 7,
			DeviceType = "linux",
			Identity = "dev-1:7",
			CredentialDomain = domain,
			OperationName = operationName,
			Protocol = protocol,
			Access = DeviceOperationAccess.Write,
		},
	};

	[Theory]
	[InlineData("echo.reboot", true)]
	[InlineData("echo.reboot.now", false)]
	[InlineData("echo.rebooted", false)]
	[InlineData("echo.reset.all", true)]
	[InlineData("echo.reset.all.now", true)]
	[InlineData("echo.reset", false)]
	[InlineData("echo.get", false)]
	public async Task EvaluateAsync_ANameThatAPatternOfTheDescriptorMatches_IsRefused(string operationName, bool denied)
	{
		// Arrange
		await using ServiceProvider provider = Build(Echo("echo.reboot", "echo.reset.*"));

		// Act
		CommandPolicyDecision decision = await GateOf(provider).EvaluateAsync(Request(operationName), Ct);

		// Assert
		Assert.Equal(!denied, decision.Allowed);
		Assert.False(decision.RequiresApproval);
		Assert.Equal(denied ? DENIED : ALLOWED, decision.ReasonCode);
	}

	// A star stands for characters of one segment only, unless it is the last segment on its own: then it takes the rest.
	[Theory]
	[InlineData("echo.image-*", "echo.image-activate", true)]
	[InlineData("echo.image-*", "echo.image-", true)]
	[InlineData("echo.image-*", "echo.image-a.b", false)]
	[InlineData("*.kill", "other.kill", true)]
	[InlineData("*.kill", "echo.session.kill", false)]
	[InlineData("echo.*.all", "echo.reset.all", true)]
	[InlineData("echo.*.all", "echo.all", false)]
	[InlineData("echo.*.*", "echo.a.b.c", true)]
	[InlineData("echo.*.*", "echo.a", false)]
	[InlineData("*", "reboot", true)]
	[InlineData("*", "echo.reboot", false)]
	[InlineData("echo.re*t", "echo.reset", true)]
	[InlineData("echo.re*t", "echo.resets", false)]
	[InlineData("echo.Reboot", "echo.reboot", false)]
	[InlineData("echo?reboot", "echo.reboot", false)]
	[InlineData("echo.re?oot", "echo.reboot", false)]
	[InlineData("echo.(reboot)", "echo.reboot", false)]
	public async Task EvaluateAsync_APatternIsAGlobOverTheSegmentsOfAName(string pattern, string operationName, bool denied)
	{
		// Arrange
		await using ServiceProvider provider = Build(Echo(pattern));

		// Act
		CommandPolicyDecision decision = await GateOf(provider).EvaluateAsync(Request(operationName), Ct);

		// Assert
		Assert.Equal(!denied, decision.Allowed);
	}

	// The longest pattern a descriptor may hold, and the longest name an operation may have.
	[Fact]
	public async Task EvaluateAsync_APatternOfTheLongestLength_IsMatched()
	{
		// Arrange
		string name = "echo." + new string('a', 59);
		await using ServiceProvider provider = Build(Echo(name));

		// Act
		CommandPolicyDecision decision = await GateOf(provider).EvaluateAsync(Request(name), Ct);

		// Assert
		Assert.Equal(64, name.Length);
		Assert.False(decision.Allowed);
	}

	// The command-line gate leaves the text of a commit and of a transfer alone because it is a label and a path; the name of a typed operation is neither.
	[Fact]
	public async Task EvaluateAsync_EveryKindOfWriteOfARefusedOperation_IsRefused()
	{
		// Arrange
		await using ServiceProvider provider = Build(Echo("echo.reboot"));
		DangerousOperationWriteGate gate = GateOf(provider);

		foreach (WriteKind kind in Enum.GetValues<WriteKind>())
		{
			// Act
			CommandPolicyDecision decision = await gate.EvaluateAsync(Request("echo.reboot", kind: kind), Ct);

			// Assert
			Assert.False(decision.Allowed, kind.ToString());
		}
	}

	[Fact]
	public async Task EvaluateAsync_ACommandLineRequest_IsNeverJudged()
	{
		// Arrange
		await using ServiceProvider provider = Build(Echo("*", "*.*"));
		DangerousOperationWriteGate gate = GateOf(provider);
		WriteGateRequest bare = new() { DeviceType = "linux", Writes = [new GatedWrite { Kind = WriteKind.Command, Text = "echo.reboot" }] };

		// Act
		CommandPolicyDecision withoutOperation = await gate.EvaluateAsync(bare, Ct);
		CommandPolicyDecision withoutName = await gate.EvaluateAsync(Request(operationName: null, protocol: null, kind: WriteKind.Command, text: "reload"), Ct);
		CommandPolicyDecision withoutProtocol = await gate.EvaluateAsync(Request("echo.reboot", protocol: null), Ct);

		// Assert
		Assert.True(withoutOperation.Allowed);
		Assert.True(withoutName.Allowed);
		Assert.True(withoutProtocol.Allowed);
	}

	[Fact]
	public async Task EvaluateAsync_AProtocolOrADomainWithoutADescriptor_IsAllowed()
	{
		// Arrange
		await using ServiceProvider provider = Build(Echo("echo.reboot"));
		DangerousOperationWriteGate gate = GateOf(provider);

		// Act
		CommandPolicyDecision otherProtocol = await gate.EvaluateAsync(Request("echo.reboot", protocol: "other"), Ct);
		CommandPolicyDecision otherDomain = await gate.EvaluateAsync(Request("echo.reboot", domain: "nowhere"), Ct);

		// Assert
		Assert.True(otherProtocol.Allowed);
		Assert.True(otherDomain.Allowed);
	}

	[Fact]
	public async Task EvaluateAsync_UsesTheDescriptorsOfTheCredentialDomainOfTheCall()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().AddEndpointProtocol("Tests", Echo("echo.reboot")).ConfigureDrivers(static drivers => drivers.AddDangerousCommandLists());
		_ = services.AddNetTiller(serviceKey: "edge").AddEndpointProtocol("Tests", Echo("echo.wipe"));
		await using ServiceProvider provider = services.BuildServiceProvider();
		DangerousOperationWriteGate gate = GateOf(provider);

		// Act
		CommandPolicyDecision defaultReboot = await gate.EvaluateAsync(Request("echo.reboot"), Ct);
		CommandPolicyDecision defaultWipe = await gate.EvaluateAsync(Request("echo.wipe"), Ct);
		CommandPolicyDecision edgeReboot = await gate.EvaluateAsync(Request("echo.reboot", domain: "edge"), Ct);
		CommandPolicyDecision edgeWipe = await gate.EvaluateAsync(Request("echo.wipe", domain: "edge"), Ct);

		// Assert
		Assert.Equal([false, true, true, false], [defaultReboot.Allowed, defaultWipe.Allowed, edgeReboot.Allowed, edgeWipe.Allowed]);
	}

	// The whole path of a typed operation: the runner asks the gate that installing the lists registered, and the work of a refused operation does not run.
	[Fact]
	public async Task RunAsync_OfARefusedOperation_IsRefusedBeforeItsWorkRuns()
	{
		// Arrange
		InMemoryEndpointDevice device = new InMemoryEndpointDevice().Reply(static _ => true, "reply-fake");
		DeviceEndpointDescriptor echo = Echo("echo.reboot");
		await using ServiceProvider provider = Build(echo);
		IDeviceOperationRunner runner = provider.GetRequiredService<IDeviceOperationRunner>();
		DeviceEndpointRequest request = new()
		{
			Target = new DeviceTarget("dev-1") { Credentials = new DeviceCredentials { Token = "token-fake" } },
			Descriptor = echo,
			Connect = device.ConnectAsync,
		};
		int works = 0;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await runner.RunAsync(request, Write("echo.reboot"), (_, _) => ValueTask.FromResult(++works), Ct));
		_ = await runner.RunAsync(request, Write("echo.set"), (_, _) => ValueTask.FromResult(++works), Ct);

		// Assert
		Assert.Contains(DENIED, refusal.Message, StringComparison.Ordinal);
		Assert.Equal(1, works);
	}

	private static DeviceOperationSpec Write(string name) => new()
	{
		Name = name,
		Access = DeviceOperationAccess.Write,
		Writes = [new DeviceWriteIntent { Kind = WriteKind.Operation, Text = "echo run /a" }],
	};
}
