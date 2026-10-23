// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how a <see cref="NetTillerClient"/> wires the transcript of its sessions: one sink for the credential domain, built from <see cref="NetTillerOptions.SessionLogDirectory"/> or given by the caller, handed to
/// every session; the session id on the span; and a transcript that cannot be kept ending the call with a fixed message.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerClientTranscriptTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string NewHost() => $"transcript-{Guid.NewGuid():N}.example.test";

	[GeneratedRegex(@"^\d{8}T\d{6}Z-[0-9a-f]{32}-1\.ndjson$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TranscriptFileName();

	/// <summary>
	/// Verifies that a sink given to the client receives the transcript of the session: one transcript for the call, the device type of the session, what the device sent, and the close.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithATranscriptSink_RecordsTheSessionThroughIt()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		using ClientRig rig = new(transcriptSink: sink);

		// Act
		_ = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);

		// Assert
		TranscriptSessionInfo opened = Assert.Single(sink.Opened);
		Assert.Equal("linux", opened.DeviceType);
		Assert.Contains(sink.Transcript.Entries, static entry => entry.Direction == TranscriptDirection.Read);
		Assert.Equal(TranscriptDirection.Close, sink.Transcript.Entries[^1].Direction);
		Assert.Equal(1, sink.Transcript.Disposals);
	}

	/// <summary>
	/// Verifies that every call opens a transcript of its own at the one sink of the client.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_CalledTwice_OpensOneTranscriptPerSession()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		using ClientRig rig = new(transcriptSink: sink);

		// Act
		_ = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(2, sink.Opened.Count);
		Assert.NotEqual(sink.Opened[0].SessionId, sink.Opened[1].SessionId);
	}

	/// <summary>
	/// Verifies that a connection probe is recorded too: the login and the prompt it finds are part of the transcript.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WithATranscriptSink_RecordsTheProbeSession()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		using ClientRig rig = new(transcriptSink: sink);

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(ClientRig.Target, Ct);

		// Assert
		Assert.True(result.Connected);
		Assert.Single(sink.Opened);
		Assert.NotEmpty(sink.Transcript.ReadText);
	}

	/// <summary>
	/// Verifies that the secrets of the session never reach the sink: a device that prints the password in a command's output has it masked in the transcript.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheDevicePrintsThePassword_MasksItInTheTranscript()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		using ClientRig rig = new(transcriptSink: sink);
		rig.Transports.ConfigureLinux = static shell => shell.Outputs["echo it"] = [$"leaked {TestSessions.PASSWORD} here"];

		// Act
		_ = await rig.Client.SendCommandAsync(ClientRig.Target, "echo it", cancellationToken: Ct);

		// Assert
		Assert.Contains("leaked", sink.Transcript.ReadText, StringComparison.Ordinal);
		Assert.Contains("********", sink.Transcript.ReadText, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, sink.Transcript.ReadText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that without a session log directory and without a sink no transcript is kept: the sessions get no sink.
	/// </summary>
	/// <param name="directory">The configured directory: none, or blank.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public async Task SendCommandAsync_WithoutASessionLogDirectory_KeepsNoTranscript(string? directory)
	{
		// Arrange
		using ClientRig rig = new(o => o.SessionLogDirectory = directory);
		rig.Transports.ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"];

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
	}

	/// <summary>
	/// Verifies that a session log directory makes the client write one NDJSON file per session, named from the UTC time of the clock of the client and the identifier of the session, with no host in the name.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithASessionLogDirectory_WritesOneFilePerSession()
	{
		// Arrange
		using TempDirectory directory = new();
		string host = NewHost();
		using ClientRig rig = new(o => o.SessionLogDirectory = directory.Path);

		// Act
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(host), "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(host), "uname -r", cancellationToken: Ct);

		// Assert
		string[] names = [.. Directory.GetFiles(directory.Path).Select(static path => Path.GetFileName(path))];
		Assert.Equal(2, names.Length);
		Assert.All(names, static name => Assert.Matches(TranscriptFileName(), name));
		Assert.All(names, name => Assert.DoesNotContain(host, name, StringComparison.OrdinalIgnoreCase));
		Assert.StartsWith("20260101T000000Z-", names.Order(StringComparer.Ordinal).First(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a connection that fails before the session is open leaves no transcript file behind.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheTransportCannotConnect_LeavesNoTranscriptFile()
	{
		// Arrange
		using TempDirectory directory = new();
		using ClientRig rig = new(o => o.SessionLogDirectory = directory.Path);
		rig.Transports.FailNext(new DeviceConnectionException("refused"));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Empty(Directory.GetFiles(directory.Path));
	}

	/// <summary>
	/// Verifies that the connect span carries the identifier of the session that names its transcript, and that the span of a client without a transcript carries none.
	/// </summary>
	/// <param name="withTranscript">Whether the client keeps a transcript.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandAsync_PutsTheSessionIdOfTheTranscriptOnTheConnectSpan(bool withTranscript)
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		RecordingTranscriptSink sink = new();
		using ClientRig rig = new(transcriptSink: withTranscript ? sink : null);

		// Act
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(host), "uname -r", cancellationToken: Ct);

		// Assert
		Activity connect = Assert.Single(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_CONNECT);
		object? tag = connect.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_SESSION_ID);
		if (withTranscript)
		{
			Assert.Equal(Assert.Single(sink.Opened).SessionId.ToString("N", CultureInfo.InvariantCulture), tag);
		}
		else
		{
			Assert.Null(tag);
		}
	}

	/// <summary>
	/// Verifies that a transcript that cannot be opened ends the call with a fixed message that holds no text of the store, closes what was opened, and releases the device slot.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheTranscriptCannotBeOpened_FailsWithAFixedMessage_AndReleasesTheSlot()
	{
		// Arrange
		RecordingTranscriptSink sink = new() { OpenFailure = new IOException("/very/secret/path/is-not-writable") };
		using ClientRig rig = new(transcriptSink: sink);

		// Act
		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.DoesNotContain("secret", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("/very/", failure.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Contains("transport:dispose", rig.Events.Events);
	}

	/// <summary>
	/// Verifies that a transcript that fails while it is written ends the session with the same fixed message, and that the next call, with a working sink, is not affected.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheTranscriptFailsWhileWriting_FailsTheCall_AndTheNextCallStillWorks()
	{
		// Arrange
		RecordingTranscriptSink broken = new();
		broken.Transcript.FailAppend = static count => count >= 1 ? new IOException("disk full: /var/log/private") : null;
		using ClientRig rig = new(transcriptSink: broken);

		// Act
		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));
		broken.Transcript.FailAppend = null;
		CommandResult result = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("disk", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("/var/log", failure.Message, StringComparison.Ordinal);
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}
}
