// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Tests of the lists as the container enforces them on every path that reaches a device, through the client of two credential domains (one over a session protocol like SSH, one like Telnet): the calls that the command policy judges
/// (a command, a batch, a configuration send, a configuration read), and the paths that only the session write gate sees (a caller-defined operation, a session that a caller holds, a raw write, a configuration push). A refusal is fixed text with the
/// reason code, and what a refused write would have sent never reaches the transport.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DenyListsGateTests : IDisposable
{
	private const string CODE = "deny-list.dangerous-command";

	private const string CANARY = "canary-4711";

	private readonly List<ListsRig> _rigs = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ListsRig rig in _rigs)
		{
			rig.Dispose();
		}
	}

	private static string PolicyRefusal(string code) => $"The request was refused by the command policy (reason code: {code}). Nothing was sent to the device.";

	private static string GateRefusal(string code) => $"The write was refused by the session write gate (reason code: {code}). None of its text was written to the device.";

	private static string BatchRefusal(string code) =>
		$"A command was refused by the session write gate (reason code: {code}). The commands before it in the same batch had already run on the device, so the device may have changed: read its state before repeating the batch.";

	private static bool Wrote(RecordingTransportFactory transports, string text) => transports.Writes.Any(write => write.Contains(text, StringComparison.OrdinalIgnoreCase));

	private static Task<int> Run(INetTillerClient client, string deviceType, Func<DeviceSession, CancellationToken, Task> operation) =>
		client.ExecuteAsync(
			ListsRig.Target(deviceType),
			async (session, token) =>
			{
				await operation(session, token);
				return 0;
			},
			Ct);

	private ListsRig Rig(Action<IDriversBuilder> drivers, Action<IServiceCollection>? services = null)
	{
		ListsRig rig = new(drivers, services);
		_rigs.Add(rig);
		return rig;
	}

	private ListsRig WithTheLists() => Rig(static drivers => drivers.AddDangerousCommandLists());

	#region The calls that the command policy judges

	/// <summary>
	/// Verifies that a configuration send with a line of the list is refused by the policy in both domains before anything is opened, and that a configuration read with a command of the list is too.
	/// </summary>
	/// <param name="telnet">Whether the request goes through the domain of the Telnet-like protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsyncAndGetConfigAsync_WithADangerousText_AreRefusedByThePolicyBeforeAnythingOpens(bool telnet)
	{
		// Arrange
		ListsRig rig = WithTheLists();
		INetTillerClient client = telnet ? rig.LabClient : rig.Client;
		RecordingTransportFactory transports = telnet ? rig.Telnet : rig.Ssh;

		// Act
		DeviceUnsupportedException send = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendConfigAsync(ListsRig.Target("cisco_ios"), ["hostname lab1", "write erase"], cancellationToken: Ct));
		DeviceUnsupportedException read = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.GetConfigAsync(ListsRig.Target("cisco_ios"), ConfigSource.Running, new ConfigRetrievalOptions { Command = "reload" }, Ct));

		// Assert
		Assert.Equal(PolicyRefusal(CODE), send.Message);
		Assert.Equal(PolicyRefusal(CODE), read.Message);
		Assert.Empty(transports.Transports);
	}

	#endregion

	#region A caller-defined operation

	/// <summary>
	/// Verifies that a command of the list that an operation of the caller sends is refused in both domains with the fixed text and the reason code, and is never written to the device, whether it is the first command or one that follows a command that ran.
	/// </summary>
	/// <param name="telnet">Whether the request goes through the domain of the Telnet-like protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_ACommandOfTheList_IsRefusedInEveryDomainAndNeverWritten(bool telnet)
	{
		// Arrange
		ListsRig rig = WithTheLists();
		INetTillerClient client = telnet ? rig.LabClient : rig.Client;
		RecordingTransportFactory transports = telnet ? rig.Telnet : rig.Ssh;

		// Act
		DeviceUnsupportedException first = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(client, "cisco_ios", (session, token) => session.SendCommandAsync("reload in 5", cancellationToken: token)));
		DeviceUnsupportedException second = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => Run(
				client,
				"cisco_ios",
				async (session, token) =>
				{
					_ = await session.SendCommandAsync("show clock", cancellationToken: token);
					_ = await session.SendCommandAsync("write erase", cancellationToken: token);
				}));

		// Assert
		Assert.Equal(GateRefusal(CODE), first.Message);
		Assert.Equal(BatchRefusal(CODE), second.Message);
		Assert.True(Wrote(transports, "show clock"));
		Assert.False(Wrote(transports, "reload"));
		Assert.False(Wrote(transports, "erase"));
	}

	/// <summary>
	/// Verifies that a command that the list does not hold runs through an operation of the caller on the device type that has the list, and that a command of the list of another platform runs on a platform whose list does not hold it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_ACommandThatTheListDoesNotHold_Runs()
	{
		// Arrange
		ListsRig rig = WithTheLists();
		string output = string.Empty;

		// Act
		_ = await Run(rig.Client, "cisco_ios", async (session, token) => output = (await session.SendCommandAsync("show clock", cancellationToken: token)).Output);
		Exception? linux = await Record.ExceptionAsync(() => Run(rig.Client, "linux", (session, token) => session.SendCommandAsync("reload", cancellationToken: token)));

		// Assert
		Assert.Contains("12:00:00.000 UTC Mon Nov 17 2025", output, StringComparison.Ordinal);
		Assert.DoesNotContain("refused by the session write gate", linux?.Message ?? string.Empty, StringComparison.Ordinal);
		Assert.True(Wrote(rig.Ssh, "reload"));
	}

	/// <summary>
	/// Verifies that a configuration push with a line of the list is refused before its first line is written: the lines that precede the dangerous one are not written either.
	/// </summary>
	/// <param name="telnet">Whether the request goes through the domain of the Telnet-like protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_AConfigLineOfTheList_IsRefusedBeforeTheFirstLineIsWritten(bool telnet)
	{
		// Arrange
		ListsRig rig = WithTheLists();
		INetTillerClient client = telnet ? rig.LabClient : rig.Client;
		RecordingTransportFactory transports = telnet ? rig.Telnet : rig.Ssh;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(client, "cisco_ios", (session, token) => session.SendConfigAsync(["hostname lab1", "write erase"], cancellationToken: token)));

		// Assert
		Assert.Equal(GateRefusal(CODE), refusal.Message);
		Assert.False(Wrote(transports, "hostname lab1"));
		Assert.False(Wrote(transports, "write erase"));
	}

	/// <summary>
	/// Verifies that a command of the list that a caller chose to enter configuration mode with, and a command of the list that a configuration read names, are refused by the gate and never written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_AConfigModeCommandOrAReadCommandOfTheList_IsRefused()
	{
		// Arrange
		ListsRig rig = WithTheLists();

		// Act
		DeviceUnsupportedException enter = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "cisco_ios", (session, token) => session.EnterConfigModeAsync("reload", token)));
		DeviceUnsupportedException read = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => Run(rig.Client, "cisco_ios", (session, token) => session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "write erase" }, token)));

		// Assert
		Assert.Equal(GateRefusal(CODE), enter.Message);
		Assert.Equal(GateRefusal(CODE), read.Message);
		Assert.False(Wrote(rig.Ssh, "reload"));
		Assert.False(Wrote(rig.Ssh, "erase"));
	}

	/// <summary>
	/// Verifies that a refusal of the gate is fixed text that quotes neither the command nor the command of the list that matched.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_TheRefusal_QuotesNothing()
	{
		// Arrange
		ListsRig rig = WithTheLists();

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "cisco_ios", (session, token) => session.SendCommandAsync($"reload {CANARY}", cancellationToken: token)));

		// Assert
		string everything = refusal.ToString();
		Assert.DoesNotContain(CANARY, everything, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", everything, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(GateRefusal(CODE), refusal.Message);
	}

	#endregion

	#region A session that a caller holds

	/// <summary>
	/// Verifies that a raw write with a line of the list is refused when the line stands after a safe one, whichever way the lines are ended (a line feed, a carriage return and a line feed, or a lone carriage return), and when it is the only line, that nothing of
	/// the write reaches the device, and that the session is still usable afterwards.
	/// </summary>
	/// <param name="data">The text of the raw write.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("show clock\r\nreload\r\n")]
	[InlineData("show clock\nreload\n")]
	[InlineData("show clock\rreload\r")]
	[InlineData("show clock\n\n  RELOAD in 5")]
	[InlineData("show clock\r\nshow version\r\nwrite erase\r\n")]
	[InlineData("reload\r\n")]
	public async Task OpenAsync_ARawWriteWithALineOfTheList_IsRefusedWhereverTheLineStands(string data)
	{
		// Arrange
		ListsRig rig = WithTheLists();
		await using DeviceSessionLease lease = await rig.DeviceClient.OpenAsync(ListsRig.Target("cisco_ios"), cancellationToken: Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => lease.Session.WriteAsync(data, Ct));
		CommandResult after = await lease.Session.SendCommandAsync("show clock", cancellationToken: Ct);

		// Assert
		Assert.Equal(GateRefusal(CODE), refusal.Message);
		Assert.False(Wrote(rig.Ssh, "reload"));
		Assert.False(Wrote(rig.Ssh, "erase"));
		Assert.False(Wrote(rig.Ssh, "show version"));
		Assert.Contains("12:00:00.000 UTC Mon Nov 17 2025", after.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a raw write whose lines the list does not hold is written as it is, on a session that has no client operation behind it, so the gate decides from the device type and the text alone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_ARawWriteWithoutALineOfTheList_IsWritten()
	{
		// Arrange
		ListsRig rig = WithTheLists();
		await using DeviceSessionLease lease = await rig.DeviceClient.OpenAsync(ListsRig.Target("cisco_ios"), cancellationToken: Ct);

		// Act
		await lease.Session.WriteAsync("show clock\r\nshow version\r\n", Ct);

		// Assert
		Assert.True(Wrote(rig.Ssh, "show version"));
	}

	/// <summary>
	/// Verifies that a held session refuses a command of the list in the domain of the Telnet-like protocol as it does in the other one: the list belongs to the device type and not to the protocol.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_ACommandOfTheList_IsRefusedInTheTelnetDomainToo()
	{
		// Arrange
		ListsRig rig = WithTheLists();
		await using DeviceSessionLease lease = await rig.LabDeviceClient.OpenAsync(ListsRig.Target("cisco_ios"), cancellationToken: Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => lease.Session.SendCommandAsync("reload", cancellationToken: Ct));

		// Assert
		Assert.Equal(GateRefusal(CODE), refusal.Message);
		Assert.False(Wrote(rig.Telnet, "reload"));
	}

	#endregion

	#region Several gates, and none

	/// <summary>
	/// Verifies that the gate of the lists works beside another gate: a write that the other gate allows and the lists deny is refused with the reason code of the lists, a write that the lists allow and the other gate denies is refused with the code of
	/// the other gate, so a denial of either is a denial, whichever was registered first.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_BesideAnotherGate_IsRefusedWhenEitherDenies()
	{
		// Arrange
		ListsRig rig = Rig(static drivers => drivers.AddDangerousCommandLists(), static services => services.AddSingleton<ISessionWriteGate>(new DenyingGate("show clock", "other.denied")));

		// Act
		DeviceUnsupportedException ours = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "cisco_ios", (session, token) => session.SendCommandAsync("reload", cancellationToken: token)));
		DeviceUnsupportedException theirs = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "cisco_ios", (session, token) => session.SendCommandAsync("show clock", cancellationToken: token)));
		_ = await Run(rig.Client, "cisco_ios", (session, token) => session.SendCommandAsync("show version", cancellationToken: token));

		// Assert
		Assert.Equal(GateRefusal(CODE), ours.Message);
		Assert.Equal(GateRefusal("other.denied"), theirs.Message);
		Assert.Equal(2, rig.Provider.GetServices<ISessionWriteGate>().Count());
	}

	/// <summary>
	/// Verifies that a container that never added the lists has no gate of this package and refuses nothing of the list.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AContainerWithoutTheLists_HasNoGateOfThisPackage()
	{
		// Arrange
		ListsRig rig = Rig(static _ => { });

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(rig.Client, "cisco_ios", (session, token) => session.SendCommandAsync("reload", cancellationToken: token)));

		// Assert
		Assert.Empty(rig.Provider.GetServices<ISessionWriteGate>());
		Assert.DoesNotContain("refused by the session write gate", failure?.Message ?? string.Empty, StringComparison.Ordinal);
		Assert.True(Wrote(rig.Ssh, "reload"));
	}

	#endregion

	private sealed class DenyingGate(string text, string code) : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
			ValueTask.FromResult(request.Writes.Any(write => string.Equals(write.Text, text, StringComparison.Ordinal)) ? CommandPolicyDecision.Deny(code) : CommandPolicyDecision.Allow());
	}
}
