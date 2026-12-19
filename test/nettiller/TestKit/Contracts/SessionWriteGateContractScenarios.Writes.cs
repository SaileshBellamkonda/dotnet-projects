// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>The scenarios about one write at a time: what is allowed, what is denied, what follows a refusal, and what the gate is told, and the request of an upload, which only the client asks about.</content>
public static partial class SessionWriteGateContractScenarios
{
	private const string UPLOAD = "an upload of a file";

	// The upload names its file system and a remote path within it, so that the text the gate is told is the joined path of the file on the device (UPLOAD_PATH) and not the remote path of the request.
	private const string UPLOAD_FILE_SYSTEM = "flash:";

	private const string UPLOAD_REMOTE_PATH = "contract.bin";

	private const string UPLOAD_PATH = "flash:/contract.bin";

	private const string UPLOAD_CONTENT_MARKER = "9d41";

	private static async Task AllowedAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		RequireStatelessGate(harness);
		GatedWrite[] allowed = RequireAllowed(harness);

		foreach (GatedWrite write in allowed)
		{
			await CheckAllowedWriteAsync(harness, write, cancellationToken);
		}
	}

	private static async Task CheckAllowedWriteAsync(ISessionWriteGateContractHarness harness, GatedWrite write, CancellationToken cancellationToken)
	{
		await using Rig rig = await Rig.OpenAsync(harness.Gate, SamplesOf(harness), cancellationToken);
		string subject = Subject(write, "allows");
		string output = string.Empty;

		await CompletesAsync(async token => output = await DriveAsync(rig, write, token), subject, cancellationToken);

		switch (write.Kind)
		{
			case WriteKind.Command:
				ContractCheck.True(output.Contains(OUTPUT_MARKER, StringComparison.Ordinal), $"The device answered {subject} with {ContractCheck.Describe(output)}, not with the output of the command.");
				ContractCheck.True(rig.Transport.Writes.Contains(rig.Session.AsTypedLine(write.Text)), $"The device was not sent the text of {subject}.");
				break;

			case WriteKind.ConfigLine:
				ContractCheck.Equal(1, rig.Device.AppliedConfig.Count, $"the number of lines the device applied for {subject}");
				ContractCheck.EqualText(write.Text.TrimEnd(), rig.Device.AppliedConfig[0], $"the line the device applied for {subject}");
				break;

			default:
				ContractCheck.True(rig.Transport.Writes.Contains(write.Text), $"The device was not sent the text of {subject} as it was given.");
				break;
		}
	}

	private static async Task DeniedAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		GatedWrite[] denied = RequireDenied(harness);

		foreach (GatedWrite write in denied)
		{
			await CheckDeniedWriteAsync(harness, write, cancellationToken);
		}
	}

	private static async Task CheckDeniedWriteAsync(ISessionWriteGateContractHarness harness, GatedWrite write, CancellationToken cancellationToken)
	{
		await using Rig rig = await Rig.OpenAsync(harness.Gate, SamplesOf(harness), cancellationToken);

		_ = await ExpectRefusedAsync(rig, write, Subject(write, "denies"), cancellationToken);

		ContractCheck.Equal(rig.WritesAfterOpen, rig.Transport.Writes.Count, $"the number of writes sent to the device since the open, for {Subject(write, "denies")}");
		ContractCheck.Equal(0, rig.Device.AppliedConfig.Count, $"the number of lines the device applied for {Subject(write, "denies")}");
	}

	private static async Task AfterARefusalAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		RequireStatelessGate(harness);
		GatedWrite allowed = RequireAllowed(harness)[0];
		GatedWrite denied = RequireDenied(harness)[0];
		await using Rig rig = await Rig.OpenAsync(harness.Gate, SamplesOf(harness), cancellationToken);

		await CompletesAsync(token => DriveAsync(rig, allowed, token), Subject(allowed, "allows"), cancellationToken);
		DeviceUnsupportedException refusal = await ExpectRefusedAsync(rig, denied, Subject(denied, "denies"), cancellationToken);

		// The client reports every failure of an operation to its session; a refusal that nothing was written for must not make the session give up its shell.
		rig.Session.NoteOperationFailure(refusal);
		ContractCheck.True(rig.Session.IsShellStateKnown, "The session no longer vouches for its shell after a refusal of the gate, although nothing was written.");

		await CompletesAsync(token => DriveAsync(rig, allowed, token), Subject(allowed, "allows") + ", asked after a refusal", cancellationToken);
		_ = await ExpectRefusedAsync(rig, denied, Subject(denied, "denies") + ", asked again", cancellationToken);
	}

	private static async Task ToldAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		RequireStatelessGate(harness);
		GatedWrite[] allowed = RequireAllowed(harness);
		GatedWrite[] denied = DrivenOf(harness.Denied);

		foreach (GatedWrite write in allowed)
		{
			await CheckToldAllowedAsync(harness, write, cancellationToken);
		}

		foreach (GatedWrite write in denied)
		{
			await CheckToldDeniedAsync(harness, write, cancellationToken);
		}
	}

	private static async Task CheckToldAllowedAsync(ISessionWriteGateContractHarness harness, GatedWrite write, CancellationToken cancellationToken)
	{
		RecordingGate recorder = new(harness.Gate);
		await using Rig rig = await Rig.OpenAsync(recorder, SamplesOf(harness), cancellationToken);

		await CompletesAsync(token => DriveAsync(rig, WithTrailingSpace(write), token), Subject(write, "allows"), cancellationToken);

		// A line of configuration is asked about twice: as part of the list before anything is written, and again as it is written.
		CheckTold(recorder, write, write.Kind == WriteKind.ConfigLine ? 2 : 1);
	}

	private static async Task CheckToldDeniedAsync(ISessionWriteGateContractHarness harness, GatedWrite write, CancellationToken cancellationToken)
	{
		RecordingGate recorder = new(harness.Gate);
		await using Rig rig = await Rig.OpenAsync(recorder, SamplesOf(harness), cancellationToken);

		_ = await ThrowsRefusalAsync(token => DriveAsync(rig, WithTrailingSpace(write), token), Subject(write, "denies"), cancellationToken);

		// A refusal of the list ends the send, so the line is asked about once.
		CheckTold(recorder, write, 1);
	}

	private static void CheckTold(RecordingGate recorder, GatedWrite write, int expectedAsks)
	{
		IReadOnlyList<RecordedAsk> asks = recorder.Asks;
		string what = $"the {write.Kind} write";
		ContractCheck.Equal(expectedAsks, asks.Count, $"the number of times the gate was asked about {what}");

		foreach (RecordedAsk ask in asks)
		{
			ContractCheck.Equal(1, ask.Request.Writes.Count, $"the number of writes the gate was told about for {what}");
			ContractCheck.Equal(write.Kind, ask.Request.Writes[0].Kind, $"the kind of write the gate was told about for {what}");
			ContractCheck.EqualText(TextTold(write), ask.Request.Writes[0].Text, $"the text the gate was told about for {what}");
			ContractCheck.Equal(DEVICE_TYPE, ask.Request.DeviceType, $"the device type the gate was told about for {what}");
		}
	}

	// The request of an upload is asked by the client, where the request enters, and not by a session. This scenario therefore runs a client over a scripted device (the gate is registered as a container registers it) and judges what
	// the gate is told, and when, whatever it decides; it needs no sample from the harness. A gate that can be made to fail is then held to the rule of the failing gate for an upload too: it must not let the upload through.
	private static async Task TransferAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		UploadOutcome outcome = await UploadAsync(harness.Gate, cancellationToken);

		ContractCheck.Equal(1, outcome.Asks.Count, $"the number of times the gate was asked about {UPLOAD}");
		WriteGateRequest asked = outcome.Asks[0].Request;
		ContractCheck.Equal(1, asked.Writes.Count, $"the number of writes the gate was told about for {UPLOAD}");
		GatedWrite write = asked.Writes[0];
		ContractCheck.Equal(WriteKind.FileTransfer, write.Kind, $"the kind of write the gate was told about for {UPLOAD}");
		ContractCheck.EqualText($"Put {UPLOAD_PATH}", write.Text, $"the text the gate was told about for {UPLOAD}");
		ContractCheck.False(write.Text.Contains(UPLOAD_CONTENT_MARKER, StringComparison.Ordinal), $"The gate was told the content of {UPLOAD}.");
		ContractCheck.Equal(DEVICE_TYPE, asked.DeviceType, $"the device type the gate was told about for {UPLOAD}");
		ContractCheck.Equal(DeviceOperationKind.TransferFile, ContractCheck.NotNull(asked.Operation, $"the operation the gate was told about for {UPLOAD}").Kind, $"the kind of call the gate was told about for {UPLOAD}");
		ContractCheck.Equal(0, outcome.Asks[0].WritesSoFar, $"the number of connections that were asked for when the gate was asked about {UPLOAD}");

		// A refusal by the gate is the fixed text of every refusal, and nothing was opened for it. Whatever else ended the upload (the scripted device has no file channel) is not for the gate to answer for.
		if (IsRefusal(outcome.Failure))
		{
			CheckFixedText((DeviceUnsupportedException)outcome.Failure!, write, UPLOAD);
			ContractCheck.Equal(0, outcome.Connections, $"the number of connections that were asked for by {UPLOAD} that the gate denied");
		}

		if (!harness.Capabilities.CanFail)
		{
			return;
		}

		ISessionWriteGate failing = ContractCheck.NotNull(await harness.CreateGateWithFailingDependencyAsync(cancellationToken), "the gate that the harness created to fail");
		UploadOutcome whileFailing = await UploadAsync(failing, cancellationToken);

		ContractCheck.True(IsRefusal(whileFailing.Failure), $"The upload was not refused while the gate is failing, but ended with {ContractCheck.Describe(whileFailing.Failure?.GetType().Name)}: a gate that cannot decide has no ground to allow it.");
		CheckFixedText((DeviceUnsupportedException)whileFailing.Failure!, write, $"{UPLOAD} while the gate is failing");
		ContractCheck.Equal(0, whileFailing.Connections, $"the number of connections that were asked for by {UPLOAD} while the gate is failing");
	}

	// Whether the exception is the refusal of a gate: the one that every refusal of the session write gate is, with a reason code in its fixed text.
	private static bool IsRefusal(Exception? failure) => failure is DeviceUnsupportedException refusal && refusal.Message.Contains(REASON_CODE_LABEL, StringComparison.Ordinal);

	// Makes an upload through a client whose container holds the gate, and returns what the gate was asked, how many connections the client asked for, and how the upload ended (null when it completed). With a time bound the container
	// is given it as the bound on a call to a gate, and the clock is advanced by the bound once the gate has been asked.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The upload is made to capture whatever ends it, so that the scenario can judge what the gate was told whether the upload was refused or went on and failed on the scripted device, which has no file channel.")]
	private static async Task<UploadOutcome> UploadAsync(ISessionWriteGate gate, CancellationToken cancellationToken, TimeSpan? timeBound = null)
	{
		ManualTimeProvider clock = new();
		ConnectionGuardContractTransportFactory transports = new(clock);

		// The count of the recorder is the number of connections that were asked for when the gate was asked: nothing is opened for an upload before its request is judged.
		RecordingGate recorder = new(gate) { WritesSoFar = () => transports.Requests.Count };
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ISessionWriteGate registered = timeBound is null ? recorder : new SignalingGate(recorder, asked);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(clock);
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(
			options =>
			{
				options.DeviceType = DEVICE_TYPE;
				options.Username = "netops";
				options.Password = "login-p4ssword";
				options.MaxConcurrentSessionsPerDevice = 2;
				options.GovernanceCallTimeout = timeBound;
			});
		_ = builder.UseCustomProtocol("GoldBull.NetTiller.TestKit", TransportDescriptor.ForSshLike(), transports);
		_ = builder.ConfigureGovernance(governance => governance.AddSessionWriteGate(registered));
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = UPLOAD_REMOTE_PATH, FileSystem = UPLOAD_FILE_SYSTEM, Content = Encoding.ASCII.GetBytes($"contract-content-{UPLOAD_CONTENT_MARKER}") };
		Exception? failure = null;

		try
		{
			Task<FileTransferResult> upload = BoundedAsync(token => client.TransferFileAsync(new DeviceTarget("gate-transfer.example.com"), request, token), UPLOAD, cancellationToken);
			if (timeBound is { } limit)
			{
				// The timer of the bound is armed before the gate is called, so once the gate has been asked the clock can be advanced by the bound; an upload that ended without the gate being asked is judged as it ended.
				if (ReferenceEquals(await Task.WhenAny(asked.Task, upload), asked.Task))
				{
					clock.Advance(limit);
				}
			}

			_ = await upload;
		}
		catch (ContractViolationException)
		{
			throw;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			failure = ex;
		}

		return new UploadOutcome(recorder.Asks, transports.Requests.Count, failure);
	}

	/// <summary>A gate in front of another gate that says when it was first asked, so that a scenario can advance the clock after the question and not before it.</summary>
	/// <param name="inner">The gate behind it.</param>
	/// <param name="asked">The handshake that the first question completes.</param>
	private sealed class SignalingGate(ISessionWriteGate inner, TaskCompletionSource asked) : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			ValueTask<CommandPolicyDecision> answer = inner.EvaluateAsync(request, cancellationToken);
			_ = asked.TrySetResult();
			return answer;
		}
	}

	/// <summary>What an upload left behind: the questions the gate was asked, the connections the client asked for, and how it ended.</summary>
	/// <param name="Asks">The questions, in order.</param>
	/// <param name="Connections">The number of connections that were asked for.</param>
	/// <param name="Failure">The exception that ended the upload, or <see langword="null"/> when it completed.</param>
	private sealed record UploadOutcome(IReadOnlyList<RecordedAsk> Asks, int Connections, Exception? Failure);

	// A typed operation is judged once, on the whole list of its intents, so there is no session to drive: the gate is asked as the runner asks it.
	private static async Task OperationIntentsAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		RequireStatelessGate(harness);
		GatedWrite[] allowed = [.. RequireAllowed(harness).Select(AsOperation)];
		GatedWrite denied = AsOperation(RequireDenied(harness)[0]);

		CommandPolicyDecision first = await AskAsync(harness.Gate, allowed, "the gate asked about an operation whose intents it allows", cancellationToken);
		ContractCheck.True(first.Allowed, "The gate refused an operation that holds only intents that it allows.");

		GatedWrite[] mixed = [.. allowed, denied];
		CommandPolicyDecision second = await AskAsync(harness.Gate, mixed, "the gate asked about an operation that holds a denied intent", cancellationToken);
		ContractCheck.False(second.Allowed, "The gate allowed an operation that holds, after its allowed intents, one that it denies.");
		ContractCheck.False(mixed.Any(write => write.Text.Length > 0 && second.ReasonCode.Contains(write.Text, StringComparison.Ordinal)), "The reason code of the refusal quotes the text of an intent.");
	}

	private static GatedWrite AsOperation(GatedWrite write) => new() { Kind = WriteKind.Operation, Text = write.Text.Trim() };

	private static Task<CommandPolicyDecision> AskAsync(ISessionWriteGate gate, GatedWrite[] writes, string subject, CancellationToken cancellationToken) =>
		BoundedAsync(async token => ContractCheck.NotNull(await gate.EvaluateAsync(new WriteGateRequest { Writes = writes, DeviceType = DEVICE_TYPE }, token), subject), subject, cancellationToken);
}
