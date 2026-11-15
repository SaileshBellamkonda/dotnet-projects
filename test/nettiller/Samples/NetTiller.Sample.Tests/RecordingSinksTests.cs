// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The recording sinks and the hook of the sample on their own, without a client: what they keep, in which order, and what they refuse.
/// </summary>
public sealed class RecordingSinksTests
{
	private static TranscriptSessionInfo Session() => new() { SessionId = Guid.NewGuid(), DeviceType = SampleNames.DEVICE_TYPE };

	private static DeviceOperationContext Context(DeviceOperationKind kind) => new(kind, SampleHost.HOST, SampleHost.PORT, SampleNames.DEVICE_TYPE, "identity");

	[Fact]
	public async Task OpenAsync_KeepsTheSessionsInTheOrderTheyWereOpened()
	{
		RecordingTranscriptSink sink = new();
		TranscriptSessionInfo first = Session();
		TranscriptSessionInfo second = Session();

		await using ISessionTranscript one = await sink.OpenAsync(first, SampleHost.Ct);
		await using ISessionTranscript two = await sink.OpenAsync(second, SampleHost.Ct);

		Assert.Equal([first, second], sink.Sessions.Select(static transcript => transcript.Info));
		Assert.Same(one, sink.Sessions[0]);
		Assert.Same(two, sink.Sessions[1]);
	}

	[Fact]
	public async Task OpenAsync_WithoutASession_Throws()
	{
		RecordingTranscriptSink sink = new();

		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await sink.OpenAsync(null!, SampleHost.Ct));
	}

	[Fact]
	public async Task AppendAsync_KeepsTheEntriesInOrder_AndIgnoresWhatComesAfterTheDispose()
	{
		RecordingTranscriptSink sink = new();
		ISessionTranscript transcript = await sink.OpenAsync(Session(), SampleHost.Ct);
		RecordedTranscript recorded = Assert.Single(sink.Sessions);

		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromMilliseconds(1), TranscriptDirection.Read, "one"), SampleHost.Ct);
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromMilliseconds(2), TranscriptDirection.Write, "two"), SampleHost.Ct);
		Assert.False(recorded.IsDisposed);
		await transcript.DisposeAsync();
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromMilliseconds(3), TranscriptDirection.Read, "three"), SampleHost.Ct);

		Assert.True(recorded.IsDisposed);
		Assert.Equal(["one", "two"], recorded.Entries.Select(static entry => entry.Text));
	}

	[Fact]
	public async Task WriteAsync_KeepsTheEventsInOrder()
	{
		RecordingAuditSink sink = new();
		AuditEvent first = Event(DeviceOperationKind.SendCommand);
		AuditEvent second = Event(DeviceOperationKind.GetConfig);

		await sink.WriteAsync(first, SampleHost.Ct);
		await sink.WriteAsync(second, SampleHost.Ct);

		Assert.Equal([first, second], sink.Events);
	}

	[Fact]
	public async Task WriteAsync_WithoutAnEvent_Throws()
	{
		RecordingAuditSink sink = new();

		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await sink.WriteAsync(null!, SampleHost.Ct));
	}

	[Fact]
	public async Task RequestAsync_AllowsEveryOperation_AndKeepsItsKinds()
	{
		RecordingApprovalHook hook = new();

		ApprovalDecision first = await hook.RequestAsync(Context(DeviceOperationKind.SendConfig), SampleHost.Ct);
		ApprovalDecision second = await hook.RequestAsync(Context(DeviceOperationKind.TransferFile), SampleHost.Ct);

		Assert.True(first.Allowed);
		Assert.True(second.Allowed);
		Assert.Equal(ApprovalDecision.ALLOWED_CODE, first.ReasonCode);
		Assert.Equal([DeviceOperationKind.SendConfig, DeviceOperationKind.TransferFile], hook.Kinds);
	}

	[Fact]
	public async Task RequestAsync_WithoutAContext_Throws()
	{
		RecordingApprovalHook hook = new();

		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await hook.RequestAsync(null!, SampleHost.Ct));
	}

	private static AuditEvent Event(DeviceOperationKind kind) => new()
	{
		Timestamp = DateTimeOffset.UnixEpoch,
		Kind = kind,
		Host = SampleHost.HOST,
		Port = SampleHost.PORT,
		DeviceType = SampleNames.DEVICE_TYPE,
		Identity = "identity",
		Outcome = AuditOutcome.Succeeded,
		Duration = TimeSpan.Zero,
	};
}
