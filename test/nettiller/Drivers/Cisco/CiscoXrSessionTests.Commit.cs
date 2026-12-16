// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

public sealed partial class CiscoXrSessionTests
{
	#region Commit

	/// <summary>
	/// Verifies that committing from exec mode enters configuration mode first and sends a plain <c>commit</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_FromExecMode_EntersConfigModeThenCommits()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure terminal\n", "\n", "commit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.EndsWith("(config)#", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that the comment of <see cref="DeviceSession.CommitAsync"/> becomes <c>commit comment</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithComment_SendsCommitComment()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit comment Nightly change"], device.Commits);
	}

	/// <summary>
	/// Verifies every command combination the commit builds, and that replace is answered with <c>yes</c>.
	/// </summary>
	[Theory]
	[InlineData(null, null, null, false, "commit")]
	[InlineData(null, "c1", null, false, "commit comment c1")]
	[InlineData("nightly", null, null, false, "commit label nightly")]
	[InlineData(null, null, 60, false, "commit confirmed 60")]
	[InlineData("nightly", "c1", null, false, "commit label nightly comment c1")]
	[InlineData("nightly", null, 60, false, "commit label nightly confirmed 60")]
	[InlineData(null, null, null, true, "commit replace")]
	[InlineData("nightly", null, null, true, "commit replace label nightly")]
	[InlineData(null, "c1", null, true, "commit replace comment c1")]
	[InlineData(null, null, 60, true, "commit replace confirmed 60")]
	[InlineData("nightly", "c1", null, true, "commit replace label nightly comment c1")]
	[InlineData("nightly", null, 60, true, "commit replace label nightly confirmed 60")]
	[InlineData(null, "c1", 60, false, "commit confirmed 60 comment c1")]
	[InlineData("nightly", "c1", 60, true, "commit replace label nightly confirmed 60 comment c1")]
	public async Task CommitAsync_WithOptions_BuildsTheCommitLine(string? label, string? comment, int? confirmDelay, bool replace, string expected)
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		CiscoXrCommitOptions options = new() { Label = label, Comment = comment, ConfirmDelay = confirmDelay, Replace = replace };

		// Act
		await driver.CommitAsync(session, options, Ct);

		// Assert
		Assert.Equal([expected], device.Commits);
		Assert.Equal(replace, transport.Writes.Contains("yes\n"));
		Assert.DoesNotContain("y\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that the confirmation for a large configuration is answered with <c>y</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceAsksForConfirmation_AnswersY()
	{
		// Arrange
		XrScript device = new("router") { RequireLargeConfigConfirmation = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure terminal\n", "\n", "commit\n", "y\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("This could be a few minutes", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that commits from other sessions abort the commit with <c>n</c> and raise a configuration exception.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenOtherSessionsCommitted_AbortsWithNAndThrows()
	{
		// Arrange
		XrScript device = new("router") { OtherCommitsOccurred = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		await session.SendConfigAsync(["description uplink"], null, Ct);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Contains("n\n", transport.Writes);
		Assert.Equal("commit", exception.Command);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.False(string.IsNullOrWhiteSpace(exception.Output));
		AssertMessageHoldsNoLineOf(exception.Message, exception.Output);
		Assert.Empty(device.Commits);
		Assert.Equal(["description uplink"], device.Candidate);
	}

	/// <summary>
	/// Verifies that a failed commit raises a configuration exception that carries the device output but not in its message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceReportsFailure_ThrowsDeviceConfigException()
	{
		// Arrange
		XrScript device = new("router") { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal("Failed to", exception.MatchedError);
		Assert.False(string.IsNullOrWhiteSpace(exception.Output));
		AssertMessageHoldsNoLineOf(exception.Message, exception.Output);
	}

	/// <summary>
	/// Verifies that a commit line the device answers with the parser's invalid-input error is a failed commit, not a success: nothing is committed, and
	/// the exception carries a fixed marker (not device text) and the output.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceAnswersInvalidInput_ThrowsDeviceConfigException()
	{
		// Arrange
		XrScript device = new("router") { RejectCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("% Invalid input", exception.MatchedError);
		Assert.Equal("commit", exception.Command);
		Assert.Contains("Invalid input detected", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("Invalid input", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a send with <see cref="ConfigOptions.CommitAfter"/> does not report <see cref="ConfigResult.Committed"/> for a commit line the device
	/// refused: the send throws.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheCommitLineIsRefusedAsInvalidInput_Throws()
	{
		// Arrange
		XrScript device = new("router") { RejectCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["description uplink"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal("% Invalid input", exception.MatchedError);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that the error replies of the commit dialog that start with an error word are failures too, keyed on the start of a reply line.
	/// </summary>
	/// <param name="reply">The device's reply to the commit line, before the prompt.</param>
	/// <param name="expectedMarker">The fixed marker of the exception.</param>
	[Theory]
	[InlineData("ERROR: the commit could not be processed\r\n", "ERROR")]
	[InlineData("  ERROR the configuration is locked\r\n", "ERROR")]
	[InlineData("% Invalid input detected at '^' marker.\r\n", "% Invalid input")]
	public async Task CommitAsync_WhenTheReplyReadsAsAnError_ThrowsWithAFixedMarker(string reply, string expectedMarker)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		transport.On("commit\n", "commit\r\n" + reply + "RP/0/RP0/CPU0:router(config)#");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal(expectedMarker, exception.MatchedError);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.DoesNotContain(reply.Trim(), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply that says a part of the commit failed is a rejected commit that names a marker: the failure kind is the rejection, it is not retriable, and the message holds no device text.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheReplyReportsAFailedItem_IsAConfigRejectionWithAMarker()
	{
		// Arrange
		const string REPLY = "% Failed to commit one or more configuration items\r\n";
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		transport.On("commit\n", "commit\r\n" + REPLY + "RP/0/RP0/CPU0:router(config)#");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("Failed to", exception.MatchedError);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.DoesNotContain(REPLY.Trim(), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that only the device's replies are searched: a comment that contains the error words (echoed with the commit line) is not a failure.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithErrorWordsInTheComment_IsNotAFailure()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		await session.CommitAsync("ERROR Failed to fix % Invalid input", Ct);

		// Assert
		Assert.Equal(["commit comment ERROR Failed to fix % Invalid input"], device.Commits);
	}

	/// <summary>
	/// Verifies that a label with a second word is refused before anything is sent: XR reads the label as one word, so the rest of the line would be parsed
	/// as another keyword.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAMultiWordLabel_ThrowsArgumentExceptionWithoutWriting()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, new CiscoXrCommitOptions { Label = "nightly run" }, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.DoesNotContain("nightly", exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a one-word label is sent.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithASingleWordLabel_SendsIt()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		await driver.CommitAsync(session, new CiscoXrCommitOptions { Label = "nightly-run" }, Ct);

		// Assert
		Assert.Equal(["commit label nightly-run"], device.Commits);
	}

	/// <summary>
	/// Verifies that unsupported delays, question marks and control characters are rejected before anything is sent.
	/// </summary>
	[Theory]
	[InlineData(null, "why?", null)]
	[InlineData(null, "why?", 60)]
	[InlineData("nt?", null, null)]
	[InlineData(null, null, 0)]
	[InlineData(null, null, -5)]
	[InlineData(null, "line one\nline two", null)]
	[InlineData("bad\rlabel", null, null)]
	[InlineData("two words", null, null)]
	public async Task CommitAsync_WithInvalidOptions_ThrowsArgumentExceptionWithoutWriting(string? label, string? comment, int? confirmDelay)
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		CiscoXrCommitOptions options = new() { Label = label, Comment = comment, ConfirmDelay = confirmDelay };
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, options, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a comment with a line break cannot inject a second command through the standard commit API.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithLineBreakInComment_ThrowsArgumentException()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync("ok\nno commit", Ct);

		// Assert
		await Assert.ThrowsAsync<ArgumentException>(() => commit);
		Assert.DoesNotContain(transport.Writes, write => write.Contains("no commit", StringComparison.Ordinal));
	}

	#endregion
}
