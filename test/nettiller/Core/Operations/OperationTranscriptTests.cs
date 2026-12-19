// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental operation transcript

using System.Collections.Concurrent;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// What the operations of a lease record: one transcript per lease, messages redacted by name and masked for the secrets of the domain and of the call, and the envelope only where a body cannot be redacted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OperationTranscriptTests
{
	// The characters that XML and JSON writers escape, so that a mask of the written text alone would miss the secret.
	private const string CALL_SECRET = "call+se&cr<et\"é-fake";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceEndpointDescriptor Redacting { get; } = new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, PayloadRedaction = true };

	/// <summary>
	/// Verifies that a request and its reply are recorded with their correlation and operation name in a transcript of typed messages that carries the identifier of the lease, and that the end of the lease closes it.
	/// </summary>
	[Fact]
	public async Task Record_ARequestAndItsReply_WritesOneTranscriptOfTheLease()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		CapturingTranscriptSink sink = new();
		IDeviceOperationRunner runner = Build(rig, sink);
		DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);

		// Act
		_ = await runner.RunAsync(
			lease,
			OperationRunnerRig.Read,
			static (scope, _) =>
			{
				Assert.True(scope.Transcript.IsRecording);
				scope.Transcript.Record(TranscriptDirection.Write, Json("""{"get":"/a"}"""), "7");
				scope.Transcript.Record(TranscriptDirection.Read, Json("""{"value":"up"}"""), "7");
				scope.Transcript.RecordError("8", NetTillerFailureKind.ReadTimeout);
				return ValueTask.FromResult(0);
			},
			Ct);
		_ = await runner.RunAsync(lease, OperationRunnerRig.Read, static (scope, _) => Recorded(scope, Json("""{"second":true}""")), Ct);
		await lease.DisposeAsync();

		// Assert
		CapturedTranscript transcript = Assert.Single(sink.Sessions);
		Assert.Equal((lease.SessionId, "linux", TranscriptKind.Rpc), (transcript.Info.SessionId, transcript.Info.DeviceType, transcript.Info.Kind));
		TranscriptEntry[] entries = transcript.Entries;
		Assert.Equal(
			[TranscriptDirection.Write, TranscriptDirection.Read, TranscriptDirection.Error, TranscriptDirection.Write, TranscriptDirection.Close],
			entries.Select(static entry => entry.Direction));
		Assert.Equal(["7", "7", "8", null, null], entries.Select(static entry => entry.Correlation));
		Assert.All(entries[..4], static entry => Assert.Equal("echo.get", entry.Operation));
		Assert.Equal("""{"get":"/a"}""", entries[0].Text);
		Assert.Equal(nameof(NetTillerFailureKind.ReadTimeout), entries[2].Text);
		Assert.True(transcript.Disposed);
	}

	/// <summary>
	/// Verifies that a one-shot operation has a transcript of its own, and two leases two transcripts.
	/// </summary>
	[Fact]
	public async Task Record_OfOneShotOperations_WritesOneTranscriptEach()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		CapturingTranscriptSink sink = new();
		IDeviceOperationRunner runner = Build(rig, sink);

		// Act
		_ = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, static (scope, _) => Recorded(scope, Text("first")), Ct);
		_ = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, static (scope, _) => Recorded(scope, Text("second")), Ct);

		// Assert
		Assert.Equal(2, sink.Sessions.Count);
		Assert.Equal(2, sink.Sessions.Select(static session => session.Info.SessionId).Distinct().Count());
		Assert.All(sink.Sessions, static session => Assert.Equal([TranscriptDirection.Write, TranscriptDirection.Close], session.Entries.Select(static entry => entry.Direction)));
	}

	/// <summary>
	/// Verifies that an element with a listed name is masked.
	/// </summary>
	[Fact]
	public async Task Record_APayloadWithAPasswordElement_MasksIt()
	{
		// Act
		string recorded = await RecordOneAsync(Xml("<user><name>ops</name><password>hunter2-fake</password></user>"));

		// Assert
		Assert.Equal($"<user><name>ops</name><password>{SecretMasker.MASK}</password></user>", recorded);
	}

	/// <summary>
	/// Verifies that a secret of the credentials of the call that the device echoes under a name that is not listed is masked, in each format, also where the format escapes it.
	/// </summary>
	/// <param name="format">The format of the echo.</param>
	[Theory]
	[InlineData(PayloadFormat.Text)]
	[InlineData(PayloadFormat.Json)]
	[InlineData(PayloadFormat.Xml)]
	public async Task Record_AnEchoOfTheSecretOfTheCall_MasksIt(PayloadFormat format)
	{
		// Arrange
		DeviceCredentials credentials = new() { Token = CALL_SECRET };

		// Act
		string recorded = await RecordOneAsync(Echo(format, CALL_SECRET), credentials);

		// Assert
		Assert.Contains("***", recorded, StringComparison.Ordinal);
		Assert.DoesNotContain("-fake", recorded, StringComparison.Ordinal);
		Assert.Contains("remark", recorded, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the secrets of an answer of the credential provider, the vault of a host, are masked like those of the target.
	/// </summary>
	[Fact]
	public async Task Record_AnEchoOfASecretOfTheCredentialProvider_MasksIt()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		CapturingTranscriptSink sink = new();
		IDeviceOperationRunner runner = Build(rig, sink, services => services.AddSingleton<IDeviceCredentialProvider>(new Vault(new DeviceCredentials { Token = CALL_SECRET })));
		DeviceEndpointRequest request = rig.NewRequest();

		// Act
		_ = await runner.RunAsync(request with { Target = request.Target with { Credentials = null } }, OperationRunnerRig.Read, static (scope, _) => Recorded(scope, Echo(PayloadFormat.Json, CALL_SECRET)), Ct);

		// Assert
		Assert.DoesNotContain("-fake", sink.Sessions[0].Entries[0].Text, StringComparison.Ordinal);
		Assert.Contains("***", sink.Sessions[0].Entries[0].Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a redactor of a package that returns its input does not record the secrets of the domain or of the call, also not in a correlation.
	/// </summary>
	[Fact]
	public async Task Record_WithARedactorThatRemovesNothing_StillMasksTheSecrets()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		CapturingTranscriptSink sink = new();
		IDeviceOperationRunner runner = Build(
			rig,
			sink,
			static services => services.AddSingleton<IPayloadRedactor>(new FixedRedactor(static payload => payload)).AddSingleton<ISecretsContributor>(new Contributor("domain-secret-fake")));

		// Act
		_ = await runner.RunAsync(
			rig.NewRequest(),
			OperationRunnerRig.Read,
			static (scope, _) =>
			{
				scope.Transcript.Record(TranscriptDirection.Read, Json("""{"remark":"token-fake domain-secret-fake"}"""), "id-token-fake");
				scope.Transcript.RecordError("domain-secret-fake", NetTillerFailureKind.Unknown);
				return ValueTask.FromResult(0);
			},
			Ct);

		// Assert
		foreach (TranscriptEntry entry in sink.Sessions[0].Entries)
		{
			Assert.DoesNotContain("token-fake", $"{entry.Text} {entry.Correlation}", StringComparison.Ordinal);
			Assert.DoesNotContain("domain-secret-fake", $"{entry.Text} {entry.Correlation}", StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a protocol that does not redact its payloads records the envelope only, without a body.
	/// </summary>
	[Fact]
	public async Task Record_OfAProtocolThatDoesNotRedact_RecordsTheEnvelopeOnly()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		CapturingTranscriptSink sink = new();
		IDeviceOperationRunner runner = Build(rig, sink);

		// Act
		_ = await runner.RunAsync(
			rig.NewRequest(),
			OperationRunnerRig.Read,
			static (scope, _) =>
			{
				scope.Transcript.Record(TranscriptDirection.Write, Json("""{"body":"é"}"""), "3");
				scope.Transcript.Record(TranscriptDirection.Read, Text(null!));
				return ValueTask.FromResult(0);
			},
			Ct);

		// Assert
		TranscriptEntry entry = sink.Sessions[0].Entries[0];
		Assert.Equal((TranscriptDirection.Write, "3", "echo.get", "[payload withheld: 13 bytes]"), (entry.Direction, entry.Correlation, entry.Operation, entry.Text));
		Assert.Equal("[payload withheld: 0 bytes]", sink.Sessions[0].Entries[1].Text);
	}

	/// <summary>
	/// Verifies that a body that cannot be redacted records the envelope only, whether the redactor withholds it, fails, returns nothing or returns text that is not of its format.
	/// </summary>
	/// <param name="failure">How the redaction fails.</param>
	[Theory]
	[InlineData("not-valid")]
	[InlineData("throws")]
	[InlineData("null")]
	[InlineData("returns-not-valid")]
	public async Task Record_WhenTheBodyCannotBeRedacted_RecordsTheEnvelopeOnly(string failure)
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		CapturingTranscriptSink sink = new();
		Func<OperationPayload, OperationPayload>? redact = failure switch
		{
			"throws" => static _ => throw new InvalidOperationException("failure-fake"),
			"null" => static _ => null!,
			"returns-not-valid" => static _ => new OperationPayload(PayloadFormat.Xml, "<open>body-fake"),
			_ => null,
		};
		IDeviceOperationRunner runner = Build(rig, sink, services => _ = redact is null ? services : services.AddSingleton<IPayloadRedactor>(new FixedRedactor(redact)));

		// Act
		_ = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, static (scope, _) => Recorded(scope, Xml("<open>body-fake")), Ct);

		// Assert
		Assert.Equal("[payload withheld: 15 bytes]", sink.Sessions[0].Entries[0].Text);
	}

	/// <summary>
	/// Verifies that a redacted text above the limit of an entry is cut and says how long it was.
	/// </summary>
	[Fact]
	public async Task Record_ATextAboveTheEntryLimit_IsCut()
	{
		// Arrange: each of these characters is written as six in JSON.
		OperationPayload payload = Json($$"""{"remark":"{{new string('<', 200_000)}}"}""");

		// Act
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		CapturingTranscriptSink sink = new();
		_ = await Build(rig, sink).RunAsync(rig.NewRequest(), OperationRunnerRig.Read, (scope, _) => Recorded(scope, payload), Ct);

		// Assert
		TranscriptEntry entry = sink.Sessions[0].Entries[0];
		Assert.Equal(1024 * 1024, entry.Text!.Length);
		Assert.True(entry.OriginalLength > entry.Text.Length);
	}

	/// <summary>
	/// Verifies that the files of the session log directory record the operations without a registered sink, cut at the entry limit of a file, and read back as typed messages.
	/// </summary>
	[Fact]
	public async Task Record_WithASessionLogDirectory_WritesTranscriptFiles()
	{
		// Arrange
		DirectoryInfo directory = Directory.CreateTempSubdirectory("nettiller-operation-transcript-");
		try
		{
			await using OperationRunnerRig rig = new() { Descriptor = Redacting };
			IDeviceOperationRunner runner = rig.Build(configure: options => options.SessionLogDirectory = directory.FullName).GetRequiredService<IDeviceOperationRunner>();

			// Act
			_ = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, static (scope, _) => Recorded(scope, Text(new string('x', SessionTranscriptFileOptions.DEFAULT_MAX_ENTRY_CHARS + 1))), Ct);

			// Assert
			using StreamReader reader = File.OpenText(Assert.Single(Directory.GetFiles(directory.FullName, "*.ndjson", SearchOption.AllDirectories)));
			SessionRecording recording = await TranscriptReader.ReadAsync(reader, Ct);
			Assert.Equal(TranscriptKind.Rpc, recording.Session.Kind);
			TranscriptEntry entry = recording.Entries[0];
			Assert.Equal(("echo.get", SessionTranscriptFileOptions.DEFAULT_MAX_ENTRY_CHARS, SessionTranscriptFileOptions.DEFAULT_MAX_ENTRY_CHARS + 1), (entry.Operation, entry.Text!.Length, entry.OriginalLength));
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that a failure of the work is recorded as its sanitized description, without the message of an exception of another library.
	/// </summary>
	[Fact]
	public async Task Run_WhenTheWorkFails_RecordsTheSanitizedFailure()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		CapturingTranscriptSink sink = new();
		IDeviceOperationRunner runner = Build(rig, sink);

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(
			async () => await runner.RunAsync<int>(rig.NewRequest(), OperationRunnerRig.Read, static (_, _) => throw new InvalidOperationException("device-text-fake"), Ct));

		// Assert
		TranscriptEntry entry = sink.Sessions[0].Entries[0];
		Assert.Equal((TranscriptDirection.Error, "echo.get"), (entry.Direction, entry.Operation));
		Assert.Contains(nameof(InvalidOperationException), entry.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("device-text-fake", entry.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that nothing is recorded when no sink is registered, and that the handle says so.
	/// </summary>
	[Fact]
	public async Task Record_WithoutASink_DoesNothing()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };

		// Act
		bool recording = await rig.Runner.RunAsync(
			rig.NewRequest(),
			OperationRunnerRig.Read,
			static (scope, _) =>
			{
				scope.Transcript.Record(TranscriptDirection.Write, Text("nothing"));
				scope.Transcript.RecordError("1", NetTillerFailureKind.Unknown);
				return ValueTask.FromResult(scope.Transcript.IsRecording);
			},
			Ct) is { Value: true };

		// Assert
		Assert.False(recording);
	}

	/// <summary>
	/// Verifies that a message is a write or a read, and that a payload and a correlation of an error are given.
	/// </summary>
	[Fact]
	public async Task Record_WithAnArgumentThatIsNotAllowed_Throws()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		CapturingTranscriptSink sink = new();
		IDeviceOperationRunner runner = Build(rig, sink);

		// Act & Assert
		_ = await runner.RunAsync(
			rig.NewRequest(),
			OperationRunnerRig.Read,
			static (scope, token) =>
			{
				_ = Assert.Throws<ArgumentOutOfRangeException>(() => scope.Transcript.Record(TranscriptDirection.Close, Text("x")));
				_ = Assert.Throws<ArgumentOutOfRangeException>(() => scope.Transcript.Record(TranscriptDirection.Error, Text("x")));
				_ = Assert.Throws<ArgumentNullException>(() => scope.Transcript.Record(TranscriptDirection.Write, null!));
				_ = Assert.Throws<ArgumentNullException>(() => scope.Transcript.RecordError(null!, NetTillerFailureKind.Unknown));
				return ValueTask.FromResult(0);
			},
			Ct);
		Assert.Equal([TranscriptDirection.Close], sink.Sessions[0].Entries.Select(static entry => entry.Direction));
	}

	private static OperationPayload Text(string content) => new(PayloadFormat.Text, content);

	private static OperationPayload Json(string content) => new(PayloadFormat.Json, content);

	private static OperationPayload Xml(string content) => new(PayloadFormat.Xml, content);

	// The secret under a field whose name no list knows, escaped as the format requires.
	private static OperationPayload Echo(PayloadFormat format, string secret) => format switch
	{
		PayloadFormat.Json => Json(System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["remark"] = secret })),
		PayloadFormat.Xml => Xml($"<reply><remark>{System.Security.SecurityElement.Escape(secret)}</remark></reply>"),
		_ => Text($"remark: {secret}"),
	};

	private static ValueTask<int> Recorded(DeviceOperationScope scope, OperationPayload payload)
	{
		scope.Transcript.Record(TranscriptDirection.Write, payload);
		return ValueTask.FromResult(0);
	}

	private static IDeviceOperationRunner Build(OperationRunnerRig rig, CapturingTranscriptSink sink, Action<IServiceCollection>? services = null) =>
		rig.Build(collection =>
		{
			_ = collection.AddSingleton<ISessionTranscriptSink>(sink);
			services?.Invoke(collection);
		}).GetRequiredService<IDeviceOperationRunner>();

	private static async Task<string> RecordOneAsync(OperationPayload payload, DeviceCredentials? credentials = null)
	{
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		CapturingTranscriptSink sink = new();
		DeviceEndpointRequest request = rig.NewRequest();
		if (credentials is not null)
		{
			request = request with { Target = request.Target with { Credentials = credentials } };
		}

		_ = await Build(rig, sink).RunAsync(request, OperationRunnerRig.Read, (scope, _) => Recorded(scope, payload), Ct);
		return sink.Sessions[0].Entries[0].Text!;
	}

	private sealed class FixedRedactor(Func<OperationPayload, OperationPayload> redact) : IPayloadRedactor
	{
		public OperationPayload Redact(OperationPayload payload, PayloadRedactionContext context) => redact(payload);
	}

	private sealed class Contributor(string secret) : ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets() => [secret];
	}

	private sealed class Vault(DeviceCredentials credentials) : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) => ValueTask.FromResult<DeviceCredentials?>(credentials);
	}
}

/// <summary>
/// A transcript sink that keeps what it is given, and can be told to fail or to hang when it opens, appends or closes.
/// </summary>
internal sealed class CapturingTranscriptSink : ISessionTranscriptSink
{
	private readonly ConcurrentQueue<CapturedTranscript> _sessions = new();

	/// <summary>Gets or sets what an open does first.</summary>
	public Func<Task>? OnOpen { get; init; }

	/// <summary>Gets or sets what an append does first.</summary>
	public Func<TranscriptEntry, Task>? OnAppend { get; init; }

	/// <summary>Gets or sets what the disposal of a transcript does.</summary>
	public Func<Task>? OnDispose { get; init; }

	/// <summary>Gets the transcripts that were opened, in order.</summary>
	public IReadOnlyList<CapturedTranscript> Sessions => [.. _sessions];

	/// <inheritdoc/>
	public async ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
	{
		if (OnOpen is { } open)
		{
			await open().ConfigureAwait(false);
		}

		CapturedTranscript transcript = new(this, session);
		_sessions.Enqueue(transcript);
		return transcript;
	}
}

/// <summary>
/// One transcript of a <see cref="CapturingTranscriptSink"/>.
/// </summary>
/// <param name="sink">The sink.</param>
/// <param name="info">What the transcript was opened with.</param>
internal sealed class CapturedTranscript(CapturingTranscriptSink sink, TranscriptSessionInfo info) : ISessionTranscript
{
	private readonly ConcurrentQueue<TranscriptEntry> _entries = new();

	/// <summary>Gets what the transcript was opened with.</summary>
	public TranscriptSessionInfo Info => info;

	/// <summary>Gets the entries, in order.</summary>
	public TranscriptEntry[] Entries => [.. _entries];

	/// <summary>Gets whether the transcript was disposed.</summary>
	public bool Disposed { get; private set; }

	/// <inheritdoc/>
	public async ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
	{
		if (sink.OnAppend is { } append)
		{
			await append(entry).ConfigureAwait(false);
		}

		_entries.Enqueue(entry);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (sink.OnDispose is { } dispose)
		{
			await dispose().ConfigureAwait(false);
		}

		Disposed = true;
	}
}
