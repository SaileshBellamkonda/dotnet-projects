// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of the write gate through the session-backed runner of the product activities: a gate that the host registers governs <c>Command/SendBatch</c> and <c>Config/Send</c> with no change to either activity or to the runner, because the
/// gate sits in the session that <see cref="INetTillerClient.ExecuteAsync{T}"/> hands to them.
/// </summary>
/// <remarks>
/// <para>
/// The activities run over a real client (<c>AddNetTiller</c>, the SSH-like protocol, a scripted Cisco IOS device) and the real <see cref="SessionDeviceRunner"/>. The device is privileged from the start and the credential domain has no
/// enable secret, so the client writes nothing besides the Enter and the terminal settings of the open and the logout of the close; the claim the tests make is therefore that none of the denied text is among the writes of the
/// transport, not that the transport saw nothing.
/// </para>
/// <para>
/// The gate is asked about each command of a batch as the command is sent (<see cref="DeviceSession.SendCommandAsync"/>), so the commands before a denied one have run: the batch is not checked as a whole, unlike a configuration
/// push, whose lines are all judged before the first is written.
/// </para>
/// <para>
/// The file upload does not run on a session: the client asks the gate once about the request, before it opens a connection, so the test of the upload shows that no transport is created and nothing on the device changes, with no change to the activity.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionDeviceRunnerGovernanceTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.DTFx.Activities.Tests";

	private const string NOTHING_WRITTEN = "The write was refused by the session write gate (reason code: gate.readonly). None of its text was written to the device.";

	private const string COMMANDS_RAN = "A command was refused by the session write gate (reason code: gate.readonly). The commands before it in the same batch had already run on the device, so the device may have changed: read its state before repeating the batch.";

	private static readonly string[] _lines = ["interface Gi0/1", "description uplink"];

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	/// <summary>Everything a test needs from the composition: the options of the domain, the client, the scripted device and the transports the factory created.</summary>
	private sealed record Rig(NetTillerOptions Core, INetTillerClient Client, CiscoIosScript Device, ScriptedFactory Transports);

	/// <summary>A gate that records what it was asked and denies the text it is told to deny, or everything.</summary>
	/// <param name="deniedText">The text to deny, or <see langword="null"/> to deny every request.</param>
	private sealed class RecordingGate(string? deniedText = null) : ISessionWriteGate
	{
		private readonly List<WriteGateRequest> _requests = [];

		public List<WriteGateRequest> Requests => _requests;

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			_requests.Add(request);
			bool denied = deniedText is null || request.Writes.Any(write => write.Text == deniedText);
			return ValueTask.FromResult(denied ? CommandPolicyDecision.Deny("gate.readonly") : CommandPolicyDecision.Allow());
		}
	}

	/// <summary>A runner that gives the work to the session-backed runner and keeps the library exception that ends it, so a test can read what the library said of the device.</summary>
	/// <param name="inner">The runner of the activities.</param>
	private sealed class CapturingRunner(IDeviceRunner inner) : IDeviceRunner
	{
		/// <summary>Gets the library exception that ended the last run, or <see langword="null"/> when none did.</summary>
		public NetTillerException? Failure { get; private set; }

		public async Task<T> RunAsync<T>(DeviceTarget target, Func<IDeviceOperations, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
		{
			try
			{
				return await inner.RunAsync(target, operation, cancellationToken).ConfigureAwait(false);
			}
			catch (NetTillerException failure)
			{
				Failure = failure;
				throw;
			}
		}
	}

	private sealed class ScriptedFactory(ManualTimeProvider time, CiscoIosScript device) : IDeviceTransportFactory
	{
		public List<ScriptedDeviceTransport> Transports { get; } = [];

		public string Name => TestProtocols.SSH;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			ScriptedDeviceTransport transport = device.Attach(time);
			Transports.Add(transport);
			return ValueTask.FromResult<IDeviceTransport>(transport);
		}
	}

	private Rig Build(ISessionWriteGate? gate)
	{
		NetTillerOptions core = TestHarness.CoreOptions(
			static options =>
			{
				options.PrivilegedModeSecret = null;
				options.MaxConcurrentSessionsPerDevice = 1;

				// A busy device fails at once: nothing advances the fake clock that a wait would be measured on.
				options.SessionAcquireTimeout = TimeSpan.Zero;
			});
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedFactory transports = new(_time, device);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IOptions<NetTillerOptions>>(Options.Create(core));
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), transports);
		if (gate is not null)
		{
			_ = builder.ConfigureGovernance(governance => governance.AddSessionWriteGate(gate));
		}

		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return new Rig(core, provider.GetRequiredService<INetTillerClient>(), device, transports);
	}

	private static NetTillerCommandActivities Commands(Rig rig) => new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core), parser: null);

	private static NetTillerCommandActivities Commands(Rig rig, IDeviceRunner runner) => new(rig.Client, runner, TestHarness.Executor(coreOptions: rig.Core), parser: null);

	private static NetTillerConfigActivities Configs(Rig rig) => new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core));

	private static IEnumerable<string> Written(Rig rig) => rig.Transports.Transports.SelectMany(static transport => transport.Writes);

	/// <summary>
	/// Verifies that a batch under a denying gate fails with the failure kind of a refusal and writes no command of the batch, with no change to the activity or the runner.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsV2Async_UnderADenyingGate_WritesNoCommandOfTheBatch()
	{
		// Arrange
		RecordingGate gate = new();
		Rig rig = Build(gate);
		rig.Device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		NetTillerCommandActivities activities = Commands(rig);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock", "show version"])));

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(Written(rig), static write => write.Contains("show clock", StringComparison.Ordinal) || write.Contains("show version", StringComparison.Ordinal));
		WriteGateRequest request = Assert.Single(gate.Requests);
		Assert.Equal(new GatedWrite { Kind = WriteKind.Command, Text = "show clock" }, Assert.Single(request.Writes));
		Assert.Equal(DeviceOperationKind.Execute, request.Operation!.Kind);
	}

	/// <summary>
	/// Verifies that declaring a batch as reading changes nothing for the write gate: a denied command is refused the same way, the gate is asked the same question and nothing is written.
	/// </summary>
	/// <param name="intent">The intent of the request.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceCommandIntent.MayChange)]
	[InlineData(DeviceCommandIntent.ReadOnly)]
	public async Task SendCommandsV2Async_ADeniedCommandDeclaredAsReading_IsStillDenied(DeviceCommandIntent intent)
	{
		// Arrange
		RecordingGate gate = new("reload");
		Rig rig = Build(gate);
		NetTillerCommandActivities activities = Commands(rig);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["reload"]) { Intent = intent }));

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(Written(rig), static write => write.Contains("reload", StringComparison.Ordinal));
		Assert.Equal(new GatedWrite { Kind = WriteKind.Command, Text = "reload" }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	/// <summary>
	/// Verifies, as the documented limit of a batch, that a command that is denied after earlier commands were allowed stops the batch there: the earlier commands have run, and the denied one never reaches the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsV2Async_WhenALaterCommandIsDenied_TheEarlierOnesHaveRun()
	{
		// Arrange
		Rig rig = Build(new RecordingGate("reload"));
		rig.Device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		NetTillerCommandActivities activities = Commands(rig);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock", "reload"])));

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Contains(Written(rig), static write => write.StartsWith("show clock", StringComparison.Ordinal));
		Assert.DoesNotContain(Written(rig), static write => write.Contains("reload", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a command that is denied after earlier commands of the batch ran fails the activity with the impact of the commands that ran: the library reports <see cref="DeviceStateImpact.Unknown"/>, and the failure of the activity carries the fixed text of a
	/// batch. The activity loops over single sends itself, so it is the session that notes the commands it ran, with no change to the activity or the runner.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsV2Async_WhenALaterCommandIsDenied_FailsWithTheImpactOfTheCommandsThatRan()
	{
		// Arrange
		Rig rig = Build(new RecordingGate("reload"));
		rig.Device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		CapturingRunner runner = new(new SessionDeviceRunner(rig.Client));
		NetTillerCommandActivities activities = Commands(rig, runner);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock", "reload"])));

		// Assert
		Assert.NotNull(runner.Failure);
		Assert.Equal(DeviceStateImpact.Unknown, runner.Failure.DeviceStateImpact);
		Assert.Equal(DeviceStateImpact.Unknown, TestHarness.Executor(coreOptions: rig.Core).Describe(runner.Failure).Impact);
		Assert.Equal($"[NT:Unsupported] {COMMANDS_RAN}", failure.Message);
		Assert.DoesNotContain(Written(rig), static write => write.Contains("reload", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the first command of a batch that is denied keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write for the activity too: no command ran before it, so the session has nothing to note.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsV2Async_WhenTheFirstCommandIsDenied_FailsWithNoImpactOnTheDevice()
	{
		// Arrange
		Rig rig = Build(new RecordingGate("reload"));
		CapturingRunner runner = new(new SessionDeviceRunner(rig.Client));
		NetTillerCommandActivities activities = Commands(rig, runner);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["reload", "show clock"])));

		// Assert
		Assert.NotNull(runner.Failure);
		Assert.Equal(DeviceStateImpact.None, runner.Failure.DeviceStateImpact);
		Assert.Equal(DeviceStateImpact.None, TestHarness.Executor(coreOptions: rig.Core).Describe(runner.Failure).Impact);
		Assert.Equal($"[NT:Unsupported] {NOTHING_WRITTEN}", failure.Message);
	}

	/// <summary>
	/// Verifies, as the control of the tests above, that the same composition without a gate runs the batch.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsV2Async_WithoutAGate_RunsTheBatch()
	{
		// Arrange
		Rig rig = Build(gate: null);
		rig.Device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		DeviceCommandBatchResultV2 result = await Commands(rig).SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock"]));

		// Assert
		Assert.Contains("12:00:00 UTC", Assert.Single(result.Results).Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a configuration push under a denying gate fails with the failure kind of a refusal before any line is written: not a line of the push, and not the command that enters configuration mode.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigV2Async_UnderADenyingGate_WritesNoLineOfThePush()
	{
		// Arrange
		RecordingGate gate = new();
		Rig rig = Build(gate);
		NetTillerConfigActivities activities = Configs(rig);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendConfigV2Async(new DeviceConfigRequestV2(_lines)));

		// Assert
		Assert.Contains("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(Written(rig), static write => write.Contains("interface", StringComparison.Ordinal) || write.Contains("description", StringComparison.Ordinal) || write.StartsWith("configure", StringComparison.Ordinal));
		Assert.Empty(rig.Device.AppliedConfig);
		Assert.False(rig.Device.InConfig);
		Assert.Equal(_lines, Assert.Single(gate.Requests).Writes.Select(static write => write.Text));
	}

	/// <summary>
	/// Verifies, as the control, that the same push without a gate is applied.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigV2Async_WithoutAGate_AppliesThePush()
	{
		// Arrange
		Rig rig = Build(gate: null);

		// Act
		DeviceConfigResultV2 result = await Configs(rig).SendConfigV2Async(new DeviceConfigRequestV2(_lines));

		// Assert
		Assert.True(result.Applied);
		Assert.Equal(_lines, rig.Device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a gate which allows a push is asked about the whole list first and then about each line, and that the push is applied.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigV2Async_UnderAnAllowingGate_AsksAboutTheWholeListAndAppliesThePush()
	{
		// Arrange
		RecordingGate gate = new("never-sent");
		Rig rig = Build(gate);

		// Act
		DeviceConfigResultV2 result = await Configs(rig).SendConfigV2Async(new DeviceConfigRequestV2(_lines));

		// Assert
		Assert.True(result.Applied);
		Assert.Equal(_lines, rig.Device.AppliedConfig);
		Assert.Equal(_lines, gate.Requests[0].Writes.Select(static write => write.Text));
		Assert.Equal(_lines.Length + 1, gate.Requests.Count);
	}

	/// <summary>
	/// Verifies that an upload under a denying gate fails with the failure kind of a refusal and changes nothing on the device: the client asks the gate once for the transfer, with the file system of the request joined to its remote path, before it opens a connection, so no transport is
	/// created, with no change to the activity or the runner (the file activity calls the client, not a session).
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UploadFileV2Async_UnderADenyingGate_OpensNothingAndChangesNothingOnTheDevice()
	{
		// Arrange
		RecordingGate gate = new();
		Rig rig = Build(gate);
		NetTillerFileActivities activities = new(rig.Client, TestHarness.Executor(coreOptions: rig.Core));
		DeviceFileUploadRequestV2 request = new("image.bin") { FileSystem = "flash:", InlineContentBase64 = Convert.ToBase64String("image bytes"u8.ToArray()) };

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.UploadFileV2Async(request));

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Transports.Transports);
		Assert.Empty(rig.Device.AppliedConfig);
		WriteGateRequest asked = Assert.Single(gate.Requests);
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = "Put flash:/image.bin" }, Assert.Single(asked.Writes));
		Assert.Equal(DeviceOperationKind.TransferFile, asked.Operation!.Kind);
	}
}
