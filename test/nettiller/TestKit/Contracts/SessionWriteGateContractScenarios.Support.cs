// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>What the scenarios put around the gate under test: a session over a scripted device, the samples they drive, and the gates that record or park a call.</content>
public static partial class SessionWriteGateContractScenarios
{
	private const string DEVICE_TYPE = "cisco_ios";

	private const string OUTPUT_MARKER = "contract-output";

	private const string REASON_CODE_LABEL = "reason code:";

	// The reason code of a call to a gate or to a guard that did not answer within the time bound: one code for both.
	private const string TIMED_OUT_CODE = "governance.timeout";

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	// The kinds that a scenario drives one at a time: the text of a caller that every platform takes.
	private static bool IsDriven(GatedWrite write) => write.Kind is WriteKind.Command or WriteKind.ConfigLine or WriteKind.Raw;

	// The kinds that a configuration send carries around its lines: the command that enters configuration mode and the save. The scenarios of the configuration send judge them, because the request that holds the lines holds them too;
	// the single-write scenarios do not drive them (the save of the session has no public call of its own, and the call that enters configuration mode has tests of its own at the session). A commit is left alone: the scripted
	// device has no commit model.
	private static bool IsConfigFrame(GatedWrite write) => write.Kind is WriteKind.ConfigModeCommand or WriteKind.Save;

	private static GatedWrite[] DrivenOf(IReadOnlyList<GatedWrite> writes) => [.. writes.Where(IsDriven)];

	private static GatedWrite[] LinesOf(IReadOnlyList<GatedWrite> writes) => [.. writes.Where(static write => write.Kind == WriteKind.ConfigLine)];

	private static GatedWrite[] RequireAllowed(ISessionWriteGateContractHarness harness)
	{
		GatedWrite[] allowed = DrivenOf(harness.Allowed);
		ContractCheck.Requires(allowed.Length > 0, "The harness allows no write of the kinds Command, ConfigLine or Raw, so no write can be driven through the gate.");
		return allowed;
	}

	private static GatedWrite[] RequireDenied(ISessionWriteGateContractHarness harness)
	{
		GatedWrite[] denied = DrivenOf(harness.Denied);
		ContractCheck.Requires(denied.Length > 0, "The harness denies no write of the kinds Command, ConfigLine or Raw, so no refusal can be driven through the gate.");
		return denied;
	}

	private static void RequireStatelessGate(ISessionWriteGateContractHarness harness) =>
		ContractCheck.Requires(harness.Capabilities.DecidesPerWrite, "The gate keeps state between writes, so a write is not bound to get the same decision every time it is asked.");

	// A call into the session, bounded: it runs with a token of its own that is cancelled when the bound is up, so that a gate that hangs ends the scenario with a message, and the session is freed before the scenario disposes it
	// (a session that is closed while a call is parked on a gate waits for the call). The bound is only a guard against a hang; no scenario depends on how long a gate takes.
	private static async Task<T> BoundedAsync<T>(Func<CancellationToken, Task<T>> call, string subject, CancellationToken cancellationToken)
	{
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task<T> running = call(abandon.Token);

		try
		{
			return await ContractCheck.CompletesWithinAsync(running, _bound, subject, cancellationToken);
		}
		catch (ContractViolationException) when (!running.IsCompleted)
		{
			await abandon.CancelAsync();
			throw;
		}
	}

	// Asserts that a call is refused with a DeviceUnsupportedException, within the bound.
	private static Task<DeviceUnsupportedException> ThrowsRefusalAsync(Func<CancellationToken, Task> call, string subject, CancellationToken cancellationToken) =>
		BoundedAsync(token => ContractCheck.ThrowsAsync<DeviceUnsupportedException>(() => call(token), subject), subject, cancellationToken);

	// Asserts that a call completes without an exception, within the bound.
	private static async Task CompletesAsync(Func<CancellationToken, Task> call, string subject, CancellationToken cancellationToken) =>
		_ = await BoundedAsync(
			async token =>
			{
				await ContractCheck.DoesNotThrowAsync(() => call(token), subject);
				return true;
			},
			subject,
			cancellationToken);

	// The scripted device must know the commands of the samples, so that an allowed command answers with the marker and a denied command that is let through by mistake is still a command.
	private static IEnumerable<GatedWrite> SamplesOf(ISessionWriteGateContractHarness harness) => [.. harness.Allowed, .. harness.Denied];

	private static string Subject(GatedWrite write, string verb) => $"the {write.Kind} write that the gate {verb}";

	// What the gate is told about a write: the session removes the white space at the end of a command and of a line, and passes a raw write as it is.
	private static string TextTold(GatedWrite write) => write.Kind == WriteKind.Raw ? write.Text : write.Text.TrimEnd();

	// A write that carries white space at its end, to show that the gate is told the text without it; a raw write is passed as it is.
	private static GatedWrite WithTrailingSpace(GatedWrite write) => write.Kind == WriteKind.Raw ? write : write with { Text = write.Text + "  " };

	// Makes the call that the session has for the kind of the write, and returns what the device answered when the call has an answer.
	private static async Task<string> DriveAsync(Rig rig, GatedWrite write, CancellationToken cancellationToken)
	{
		switch (write.Kind)
		{
			case WriteKind.Command:
				return (await rig.Session.SendCommandAsync(write.Text, null, cancellationToken)).Output;

			case WriteKind.ConfigLine:
				_ = await rig.Session.SendConfigAsync([write.Text], null, cancellationToken);
				return string.Empty;

			default:
				// A raw write is not read by the session: the answer of the device is taken off the channel, so that it does not stand in front of the next call.
				await rig.Session.WriteAsync(write.Text, cancellationToken);
				_ = await rig.Session.ReadAsync(cancellationToken);
				return string.Empty;
		}
	}

	// Asserts that a call is refused by the session as the contract says: nothing was written for it, the refusal is a DeviceUnsupportedException that names a reason code, quotes neither the text nor anything the gate threw,
	// and chains nothing.
	private static async Task<DeviceUnsupportedException> ExpectRefusedAsync(Rig rig, GatedWrite write, string subject, CancellationToken cancellationToken)
	{
		int before = rig.Transport.Writes.Count;
		DeviceUnsupportedException refusal = await ThrowsRefusalAsync(token => DriveAsync(rig, write, token), subject, cancellationToken);

		ContractCheck.Equal(before, rig.Transport.Writes.Count, $"the number of writes sent to the device for {subject}");
		CheckFixedText(refusal, write, subject);
		return refusal;
	}

	private static void CheckFixedText(DeviceUnsupportedException refusal, GatedWrite write, string subject)
	{
		ContractCheck.True(refusal.Message.Contains(REASON_CODE_LABEL, StringComparison.Ordinal), $"The refusal of {subject} names no reason code: {ContractCheck.Describe(refusal.Message)}");

		string text = write.Text.Trim();
		ContractCheck.False(text.Length > 0 && refusal.Message.Contains(text, StringComparison.Ordinal), $"The refusal of {subject} quotes the text of the write: {ContractCheck.Describe(refusal.Message)}");
		ContractCheck.Null(refusal.InnerException, $"the exception chained to the refusal of {subject}");
	}

	// Waits until a task has ended, however it ended, without throwing what it ended with: the verdict on how it ended is given by the caller, with the message of the contract, after every call of a group has ended.
	private static Task SettleAsync(Task task) => Task.WhenAny(task);

	/// <summary>A session over a scripted Cisco IOS device that is already in privileged mode, with the gate under test (or a gate in front of it) as its write gate.</summary>
	private sealed class Rig : IAsyncDisposable
	{
		private Rig(CiscoIosScript device, ScriptedDeviceTransport transport, DeviceSession session)
		{
			Device = device;
			Transport = transport;
			Session = session;
			WritesAfterOpen = transport.Writes.Count;
		}

		public CiscoIosScript Device { get; }

		public ScriptedDeviceTransport Transport { get; }

		public DeviceSession Session { get; }

		public int WritesAfterOpen { get; }

		// The open writes what the engine writes to log in; every count of the scenarios starts from what the open left.
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the transport and disposes it, also when the open fails.")]
		public static async Task<Rig> OpenAsync(ISessionWriteGate gate, IEnumerable<GatedWrite> samples, CancellationToken cancellationToken)
		{
			ManualTimeProvider clock = new();
			CiscoIosScript device = new("router", startPrivileged: true);
			foreach (GatedWrite sample in samples.Where(static write => write.Kind == WriteKind.Command))
			{
				device.ShowOutputs[sample.Text.Trim()] = [OUTPUT_MARKER];
			}

			ScriptedDeviceTransport transport = device.Attach(clock);
			DeviceConnectionOptions options = new()
			{
				Host = "device.example.com",
				Port = 22,
				DeviceType = DEVICE_TYPE,
				Username = "netops",
				Password = "login-p4ssword",
				PrivilegedModeSecret = "s3cret",
				TimeProvider = clock,
				ReadTimeout = TimeSpan.FromSeconds(10),
				ConfigReadTimeout = TimeSpan.FromSeconds(15),
				DriverRegistry = AllDrivers.Registry,
				Transport = TransportDescriptor.ForSshLike(),
				WriteGate = gate,
			};

			DeviceSession session = await DeviceSession.CreateAsync(transport, options, cancellationToken);
			return new Rig(device, transport, session);
		}

		public async ValueTask DisposeAsync() => await Session.DisposeAsync();
	}

	/// <summary>One question that the gate was asked: the request, and the count that the scenario reads when the question comes.</summary>
	/// <param name="Request">The request.</param>
	/// <param name="WritesSoFar">The count that <see cref="RecordingGate.WritesSoFar"/> returned when the question came: the writes the device had been sent in a scenario over a session, or the connections that had been asked for in a scenario over the upload of a client.</param>
	private sealed record RecordedAsk(WriteGateRequest Request, int WritesSoFar);

	/// <summary>A gate in front of the gate under test: it records every request and passes it on, so that a scenario can tell what the session asked, and when.</summary>
	/// <param name="inner">The gate under test.</param>
	private sealed class RecordingGate(ISessionWriteGate inner) : ISessionWriteGate
	{
		private readonly Lock _state = new();

		private readonly List<RecordedAsk> _asks = [];

		public Func<int> WritesSoFar { get; set; } = static () => 0;

		public IReadOnlyList<RecordedAsk> Asks
		{
			get
			{
				lock (_state)
				{
					return [.. _asks];
				}
			}
		}

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			lock (_state)
			{
				_asks.Add(new RecordedAsk(request, WritesSoFar()));
			}

			return inner.EvaluateAsync(request, cancellationToken);
		}
	}

	/// <summary>
	/// A gate in front of the gate under test that holds every first question until the expected number of sessions has asked, and then lets them all go together: the calls are in flight at the same moment by a handshake,
	/// whatever the scheduler does, and no timer or wait for time to pass is needed.
	/// </summary>
	/// <param name="inner">The gate under test.</param>
	/// <param name="expected">The number of sessions that ask.</param>
	private sealed class ParkingGate(ISessionWriteGate inner, int expected) : ISessionWriteGate
	{
		private readonly TaskCompletionSource _allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _arrived;

		// Lets the sessions go without waiting for the others: the scenario ends a wave that did not come together this way, so that no session is left holding a call.
		public void Release() => _ = _allArrived.TrySetResult();

		public async ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			if (Interlocked.Increment(ref _arrived) == expected)
			{
				_ = _allArrived.TrySetResult();
			}

			await _allArrived.Task.WaitAsync(cancellationToken);
			return await inner.EvaluateAsync(request, cancellationToken);
		}
	}
}
