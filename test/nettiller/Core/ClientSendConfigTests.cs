// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="NetTillerClient.SendConfigAsync"/>: it runs on the pipeline of the other operations (filters, lease, telemetry), and a request that can never succeed is refused before the credentials
/// are looked up, a slot is taken, or a connection is opened.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClientSendConfigTests
{
	private const string DEVICE_TYPE = "candidate_test";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static string NewHost() => $"cfg-{Guid.NewGuid():N}.example.test";

	private static ClientRig NewRig(CandidateDevice device, ManualTimeProvider time, PlatformDescriptor descriptor, EventLog events, IEnumerable<INetTillerOperationFilter>? filters = null, IDeviceCredentialProvider? credentials = null) =>
		new(
			static options => options.DeviceType = DEVICE_TYPE,
			credentials,
			filters,
			registry: DescriptorDriver.RegistryOf(descriptor),
			sessions: new FakeDeviceSessionFactory(_ => device.Attach()),
			eventLog: events,
			time: time);

	/// <summary>
	/// Verifies that a send runs on the pipeline: the filter sees the operation with its kind and its number of lines, one lease is taken and released, and the device is committed.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_RunsOnThePipelineOfTheOtherOperations()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		EventLog events = new();
		RecordingOperationFilter filter = new("f", events);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), events, [filter]);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(Target, ["set a", "set b"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal(["set a", "set b"], device.Running);
		DeviceOperationContext context = Assert.Single(filter.Contexts);
		Assert.Equal(DeviceOperationKind.SendConfig, context.Kind);
		Assert.Equal(2, context.CommandCount);
		Assert.Equal(["f:before", "lease:acquire", "lease:release", "f:after"], events.Events);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(DeviceLeaseFailurePolicy.FailClosed, Assert.Single(rig.Leases.Requests).FailurePolicy);
	}

	/// <summary>
	/// Verifies that a dry run through the client plans the send and leaves the device as it was: nothing is entered, written, committed or saved, the lines come back as the planned ones, and the call still takes and releases
	/// a lease. A client call logs in and logs out, which is the engine's text, so the check is that none of the text of the caller reaches the device.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithDryRun_PlansTheSendAndLeavesTheDeviceUntouched()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog());

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(Target, ["set a  ", "set b"], new ConfigOptions { DryRun = true, CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.IsDryRun);
		Assert.Equal(["set a", "set b"], result.PlannedLines);
		Assert.False(result.Committed);
		Assert.False(result.Saved);
		Assert.Equal(string.Empty, result.Output);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Saves);
		Assert.False(device.InConfig);
		ScriptedDeviceTransport transport = Assert.Single(Assert.IsType<FakeDeviceSessionFactory>(rig.Sessions).Transports);
		Assert.DoesNotContain(transport.Writes, static write => write.StartsWith("set ", StringComparison.Ordinal) || write.StartsWith("configure", StringComparison.Ordinal) || write.StartsWith("commit", StringComparison.Ordinal) || write.StartsWith("save", StringComparison.Ordinal));
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that the refusal of a change that would not persist applies to a dry run as well: the request is planned only when a real send of it would be accepted, so the refusal comes before anything is opened.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithDryRunAndAChangeThatWouldNotPersist_ThrowsBeforeAnythingIsOpened()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog());

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => rig.Client.SendConfigAsync(Target, ["set a"], new ConfigOptions { DryRun = true }, Ct));

		// Assert
		Assert.Contains("CommitAfter", failure.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that a send leaves a config-send span with a nested connect span, both successful.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_RecordsAConfigSendSpanWithANestedConnectSpan()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog());

		// Act
		_ = await rig.Client.SendConfigAsync(new DeviceTarget(host), ["set a"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal([NetTillerTelemetryNames.SPAN_CONNECT, NetTillerTelemetryNames.SPAN_CONFIG_SEND], [.. spans.Spans.Select(static span => span.OperationName)]);
		Assert.All(spans.Spans, static span => Assert.Equal(NetTillerTelemetryNames.OUTCOME_SUCCESS, span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_OUTCOME) as string));
	}

	/// <summary>
	/// Verifies that a line that is not one line of printable text is refused for every device type, an unknown one included, before the device type is looked at or anything is opened.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithALineThatIsNotOneLine_ThrowsBeforeAnythingIsResolvedOrOpened()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		RecordingCredentialProvider credentials = new(null);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog(), credentials: credentials);

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.SendConfigAsync(new DeviceTarget(ClientRig.HOST, DeviceType: "no_such_device"), ["set a\nreload"], cancellationToken: Ct));

		// Assert
		Assert.DoesNotContain("reload", failure.Message, StringComparison.Ordinal);
		Assert.Empty(credentials.Requests);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that an unknown device type is refused before anything is opened.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAnUnknownDeviceType_ThrowsUnsupportedBeforeAnythingIsOpened()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog());

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(new DeviceTarget(ClientRig.HOST, DeviceType: "no_such_device"), ["set a"], cancellationToken: Ct));

		// Assert
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a change that a platform with a commit model would lose or leave inactive is refused before the credentials are looked up, a slot is taken, or a connection is opened.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAChangeThatWouldNotPersist_ThrowsBeforeAnythingIsOpened()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		RecordingCredentialProvider credentials = new(null);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog(), credentials: credentials);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => rig.Client.SendConfigAsync(Target, ["set a"], cancellationToken: Ct));

		// Assert
		Assert.Contains("CommitAfter", failure.Message, StringComparison.Ordinal);
		Assert.Empty(credentials.Requests);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that the refusal of a change that would not persist reaches the caller as it is and reports that the device was not touched, as a caller that retries on this value needs it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAChangeThatWouldNotPersist_ReportsNoImpactOnTheDevice()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog());

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => rig.Client.SendConfigAsync(Target, ["set a"], cancellationToken: Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a commit comment the platform would refuse only after the lines are on the device is refused before anything is opened, without quoting it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAnUnusableCommitComment_ThrowsBeforeAnythingIsOpened()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with { Features = CommitFeatures.Comment, CommentTemplate = "commit comment \"" + CommitSpec.COMMENT_TOKEN + "\"", CommentRejectedCharacters = "\"" },
		};
		using ClientRig rig = NewRig(device, time, descriptor, new EventLog());

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => rig.Client.SendConfigAsync(Target, ["set a"], new ConfigOptions { CommitAfter = true, CommitComment = "say \"CHG-1234\"" }, Ct));

		// Assert
		Assert.Contains("commit comment", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("CHG-1234", failure.Message, StringComparison.Ordinal);
		Assert.IsAssignableFrom<ArgumentException>(failure.InnerException);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a save the platform does not have is refused before anything is opened.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithASaveThePlatformDoesNotHave_ThrowsBeforeAnythingIsOpened()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base() with { Save = null }, new EventLog());

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => rig.Client.SendConfigAsync(Target, ["set a"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct));

		// Assert
		Assert.Contains("has no save command", failure.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a rejected line reaches the caller as it is, that the session is closed, and that the lease is released.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejected_ThrowsTheRejectionAndReleasesTheLease()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog());

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => rig.Client.SendConfigAsync(Target, ["set a", "bad line"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(0, failure.RetainedLineCount);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that the null arguments are refused.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithNullArguments_Throws()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog());

		// Act
		// Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.SendConfigAsync(null!, ["set a"], cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.SendConfigAsync(Target, null!, cancellationToken: Ct));
	}

	/// <summary>
	/// Verifies that a token that is already cancelled is honoured before anything is opened.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithACancelledToken_ThrowsBeforeAnythingIsOpened()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time);
		using ClientRig rig = NewRig(device, time, CandidateDescriptors.Base(), new EventLog());
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.SendConfigAsync(Target, ["set a"], new ConfigOptions { CommitAfter = true }, cancelled.Token));
		Assert.Empty(rig.Leases.Requests);
	}
}
