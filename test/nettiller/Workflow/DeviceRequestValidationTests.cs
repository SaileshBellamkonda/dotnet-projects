// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Unit tests for <see cref="DeviceRequestValidation"/>: a valid request reports nothing, an invalid one reports every problem at once, in a fixed order and within a bound, and no message quotes the request.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceRequestValidationTests
{
	private const int MAX_COMMANDS = 3;
	private const string SECRET_WORD = "hunter2-should-never-be-quoted";

	#region A valid request

	/// <summary>
	/// Verifies that a well-formed request of every kind reports no problem, so the validator does not refuse what the worker accepts.
	/// </summary>
	[Fact]
	public void ValidRequests_ReportNoProblem()
	{
		// Arrange
		DeviceConnectionOverrideV2 connection = new("sw01.example.net", 2222, "cisco_ios");

		// Act & Assert
		Assert.Empty(DeviceRequestValidation.ValidateCommandRequest(new DeviceCommandRequestV2("show version", connection)));
		Assert.Empty(DeviceRequestValidation.ValidateCommandRequest(new DeviceCommandRequestV2("show version\r\n")));
		Assert.Empty(DeviceRequestValidation.ValidateCommandBatchRequest(new DeviceCommandBatchRequestV2(["a", "b", "c"], connection), MAX_COMMANDS));
		Assert.Empty(DeviceRequestValidation.ValidateConfigRequest(new DeviceConfigRequestV2(["ntp server 10.0.0.1"], connection) { RollbackCommands = [] }, MAX_COMMANDS));
		Assert.Empty(DeviceRequestValidation.ValidateCommitRequest(new DeviceConfigCommitRequestV2(connection) { CommitTimeout = TimeSpan.Zero }));
		Assert.Empty(DeviceRequestValidation.ValidateUploadRequest(new DeviceFileUploadRequestV2("flash:/x.bin", connection) { LocalPath = "x.bin" }, maxInlineBytes: 0));
		Assert.Empty(DeviceRequestValidation.ValidateDownloadRequest(new DeviceFileDownloadRequestV2("flash:/x.bin", "x.bin", connection)));
		Assert.Empty(DeviceRequestValidation.ValidateConnection(null));
	}

	#endregion

	#region Every problem at once

	/// <summary>
	/// Verifies that a configuration request with six independent problems reports all six, in the order the checks are made, so that a caller fixes everything in one go instead of one failure per attempt.
	/// </summary>
	[Fact]
	public void ValidateConfigRequest_WithSeveralProblems_ReportsThemAllInOrder()
	{
		// Arrange
		DeviceConfigRequestV2 request = new(["good", "bad\nline"], new DeviceConnectionOverrideV2("bad host", 70000, "cisco ios"))
		{
			CommitTimeout = TimeSpan.FromSeconds(-1),
			ReadTimeout = TimeSpan.FromSeconds(-2),
			Guard = new DeviceConfigGuardV2(" "),
			Options = DeviceConfigOptions.DiscardCandidateOnError | DeviceConfigOptions.StayInConfigMode,
		};

		// Act
		IReadOnlyList<string> problems = DeviceRequestValidation.ValidateConfigRequest(request, MAX_COMMANDS);

		// Assert
		Assert.Equal(
			[
				"The commit timeout must not be negative (zero means no limit).",
				"The read timeout must not be negative (zero means no limit).",
				"The configuration line #1 contains a control character (a line break, NUL, or another control character other than a tab), which would run more than one command. Send each command as a separate list element.",
				"The guard command must not be blank.",
				"The DiscardCandidateOnError option requires the CommitAfter option: without a commit the lines are meant to stay in the candidate configuration, and a discard would remove them.",
				"The DiscardCandidateOnError option cannot be combined with the StayInConfigMode option: staying in configuration mode keeps the lines in the candidate on purpose.",
				"The DiscardCandidateOnError option requires an ErrorPattern: a rejected line is detected only through it, and this worker does not fall back to a default pattern of the driver for a discard, so without a pattern nothing would ever be discarded.",
				"The overridden host must be a non-empty host name or address without whitespace.",
				"The overridden port must be between 1 and 65535.",
				"The overridden device type may contain only letters, digits, underscores, and hyphens.",
			],
			problems);
	}

	/// <summary>
	/// Verifies the limits of a list of commands: an empty list, one over the worker's maximum, a null element, and a control character in each of two lines are all reported together.
	/// </summary>
	[Fact]
	public void ValidateCommandBatchRequest_ReportsTheEmptyListTheCountTheNullElementAndEachBadLine()
	{
		// Arrange
		DeviceCommandBatchRequestV2 empty = new([]);
		DeviceCommandBatchRequestV2 broken = new(["ok", "a\tb", null!, "x\u0007y", "z\u0000"]) { ReadTimeout = TimeSpan.FromMilliseconds(-1) };

		// Act
		IReadOnlyList<string> emptyProblems = DeviceRequestValidation.ValidateCommandBatchRequest(empty, MAX_COMMANDS);
		IReadOnlyList<string> brokenProblems = DeviceRequestValidation.ValidateCommandBatchRequest(broken, MAX_COMMANDS);

		// Assert
		Assert.Equal(["At least one command must be supplied."], emptyProblems);
		Assert.Equal("The request contains 5 commands, which exceeds the configured maximum of 3.", brokenProblems[0]);
		Assert.Equal("A command must not be null.", brokenProblems[1]);
		Assert.Equal("The read timeout must not be negative (zero means no limit).", brokenProblems[2]);
		Assert.Contains("command #3 contains a control character", brokenProblems[3], StringComparison.Ordinal);
		Assert.Contains("command #4 contains a control character", brokenProblems[4], StringComparison.Ordinal);
		Assert.Equal(5, brokenProblems.Count);
	}

	/// <summary>
	/// Verifies that a rollback list may be empty (a push without a rollback) but is held to the same limits as the lines, under its own name.
	/// </summary>
	[Fact]
	public void ValidateConfigRequest_RollbackLines_AreCheckedUnderTheirOwnName()
	{
		// Arrange
		DeviceConfigRequestV2 request = new(["good"]) { RollbackCommands = ["no good", "bad\rline"] };

		// Act
		IReadOnlyList<string> problems = DeviceRequestValidation.ValidateConfigRequest(request, MAX_COMMANDS);

		// Assert
		Assert.Single(problems);
		Assert.Contains("The rollback line #1 contains a control character", problems[0], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the list is bounded: a request with a control character in every one of many lines reports at most the documented number of problems, so a badly broken request does not produce an
	/// unbounded list.
	/// </summary>
	[Fact]
	public void ValidateConfigRequest_WithManyBadLines_ReportsAtMostTheBound()
	{
		// Arrange
		string[] lines = [.. Enumerable.Repeat("a\nb", 100)];

		// Act
		IReadOnlyList<string> problems = DeviceRequestValidation.ValidateConfigRequest(new DeviceConfigRequestV2(lines), maxCommands: 500);

		// Assert
		Assert.Equal(NetTillerWorkflowConstants.MAX_VALIDATION_MESSAGES, problems.Count);
	}

	#endregion

	#region The text

	/// <summary>
	/// Verifies that no message quotes the request: a command, a line, a path and a guard that hold a recognizable word never appear in the problems.
	/// </summary>
	[Fact]
	public void Problems_NeverQuoteTheRequest()
	{
		// Arrange
		DeviceConfigRequestV2 config = new([$"{SECRET_WORD}\nmore"]) { Guard = new DeviceConfigGuardV2($"{SECRET_WORD}\nguard"), Connection = new DeviceConnectionOverrideV2($"{SECRET_WORD} host") };
		DeviceCommandRequestV2 command = new($"{SECRET_WORD}\nshow") { Connection = new DeviceConnectionOverrideV2(DeviceType: $"{SECRET_WORD} type") };

		// Act
		string text = string.Join(" ", DeviceRequestValidation.ValidateConfigRequest(config, MAX_COMMANDS).Concat(DeviceRequestValidation.ValidateCommandRequest(command)));

		// Assert
		Assert.NotEmpty(text);
		Assert.DoesNotContain(SECRET_WORD, text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceRequestValidation.Join"/> separates the problems, returns an empty text for none, and cuts a long list at the bound with a mark.
	/// </summary>
	[Fact]
	public void Join_SeparatesThemAndCutsAtTheBound()
	{
		// Arrange
		string[] many = [.. Enumerable.Repeat(new string('x', 200), 20)];

		// Act
		string joined = DeviceRequestValidation.Join(["one", "two"]);
		string cut = DeviceRequestValidation.Join(many);

		// Assert
		Assert.Equal("one; two", joined);
		Assert.Equal(string.Empty, DeviceRequestValidation.Join([]));
		Assert.Equal(NetTillerWorkflowConstants.MAX_VALIDATION_TEXT_LENGTH, cut.Length);
		Assert.EndsWith("...", cut, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the argument guards: a null request, a null list of commands, and a null list of problems are programming errors.
	/// </summary>
	[Fact]
	public void NullArguments_Throw()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => DeviceRequestValidation.ValidateCommandRequest(null!));
		Assert.Throws<ArgumentNullException>(() => DeviceRequestValidation.ValidateCommandBatchRequest(null!, MAX_COMMANDS));
		Assert.Throws<ArgumentNullException>(() => DeviceRequestValidation.ValidateCommandBatchRequest(new DeviceCommandBatchRequestV2(null!), MAX_COMMANDS));
		Assert.Throws<ArgumentNullException>(() => DeviceRequestValidation.ValidateConfigRequest(new DeviceConfigRequestV2(null!), MAX_COMMANDS));
		Assert.Throws<ArgumentNullException>(() => DeviceRequestValidation.ValidateCommitRequest(null!));
		Assert.Throws<ArgumentNullException>(() => DeviceRequestValidation.ValidateUploadRequest(null!, 1));
		Assert.Throws<ArgumentNullException>(() => DeviceRequestValidation.ValidateDownloadRequest(null!));
		Assert.Throws<ArgumentNullException>(() => DeviceRequestValidation.Join(null!));
	}

	#endregion

	#region Single commands, commits, files and connections

	/// <summary>
	/// Verifies the single command: blank, negative timeout and a control character are reported together, and a trailing line break alone is allowed.
	/// </summary>
	[Fact]
	public void ValidateCommandRequest_ReportsBlankNegativeTimeoutAndControlCharacters()
	{
		// Act
		IReadOnlyList<string> blank = DeviceRequestValidation.ValidateCommandRequest(new DeviceCommandRequestV2("  ") { ReadTimeout = TimeSpan.FromSeconds(-1) });
		IReadOnlyList<string> control = DeviceRequestValidation.ValidateCommandRequest(new DeviceCommandRequestV2("a\u001bb"));

		// Assert
		Assert.Equal(["The command must not be blank.", "The read timeout must not be negative (zero means no limit)."], blank);
		Assert.Single(control);
		Assert.StartsWith("The command contains a control character", control[0], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a negative commit timeout of a commit request is reported.
	/// </summary>
	[Fact]
	public void ValidateCommitRequest_ReportsANegativeCommitTimeout()
		=> Assert.Equal(["The commit timeout must not be negative (zero means no limit)."], DeviceRequestValidation.ValidateCommitRequest(new DeviceConfigCommitRequestV2 { CommitTimeout = TimeSpan.FromTicks(-1) }));

	/// <summary>
	/// Verifies the upload: a remote path is required, exactly one source is allowed, and an inline source is held to the worker's limit, or refused where inline uploads are off.
	/// </summary>
	/// <param name="localPath">The local path.</param>
	/// <param name="inline">The inline content.</param>
	/// <param name="maxInlineBytes">The worker's inline limit.</param>
	/// <param name="expected">The one problem expected.</param>
	[Theory]
	[InlineData("x.bin", "AAAA", 1024, "Exactly one of LocalPath and InlineContentBase64 must be set.")]
	[InlineData(null, null, 1024, "Exactly one of LocalPath and InlineContentBase64 must be set.")]
	[InlineData("  ", null, 1024, "Exactly one of LocalPath and InlineContentBase64 must be set.")]
	[InlineData(null, "AAAA", 0, "Inline uploads are disabled by the worker configuration; use a local path.")]
	[InlineData(null, "***not base64***", 1024, "The inline content is not valid base64.")]
	[InlineData(null, "AAAAAAAA", 5, "The inline content exceeds the configured maximum of 5 bytes.")]
	public void ValidateUploadRequest_ReportsTheSourceProblem(string? localPath, string? inline, int maxInlineBytes, string expected)
	{
		// Arrange
		DeviceFileUploadRequestV2 request = new("flash:/x.bin") { LocalPath = localPath, InlineContentBase64 = inline };

		// Act
		IReadOnlyList<string> problems = DeviceRequestValidation.ValidateUploadRequest(request, maxInlineBytes);

		// Assert
		Assert.Equal([expected], problems);
	}

	/// <summary>
	/// Verifies that inline content at exactly the limit is accepted, and the first byte over is not.
	/// </summary>
	[Fact]
	public void ValidateUploadRequest_InlineContent_IsHeldToTheLimitExactly()
	{
		// Arrange
		string atLimit = Convert.ToBase64String(new byte[6]);
		string over = Convert.ToBase64String(new byte[7]);

		// Act & Assert
		Assert.Empty(DeviceRequestValidation.ValidateUploadRequest(new DeviceFileUploadRequestV2("r") { InlineContentBase64 = atLimit }, maxInlineBytes: 6));
		Assert.Single(DeviceRequestValidation.ValidateUploadRequest(new DeviceFileUploadRequestV2("r") { InlineContentBase64 = over }, maxInlineBytes: 6));
	}

	/// <summary>
	/// Verifies that both paths of a download and the remote path of an upload are required, together.
	/// </summary>
	[Fact]
	public void ValidateDownloadAndUpload_RequireTheirPaths()
	{
		// Act
		IReadOnlyList<string> download = DeviceRequestValidation.ValidateDownloadRequest(new DeviceFileDownloadRequestV2(" ", string.Empty));
		IReadOnlyList<string> upload = DeviceRequestValidation.ValidateUploadRequest(new DeviceFileUploadRequestV2(string.Empty) { LocalPath = "x" }, maxInlineBytes: 0);

		// Assert
		Assert.Equal(["The remote path must not be blank.", "The local path must not be blank."], download);
		Assert.Equal(["The remote path must not be blank."], upload);
	}

	/// <summary>
	/// Verifies the shape rules of a connection override at their boundaries: a host of the longest allowed length and a port of 1 and 65535 pass, a host one longer, a port of 0 and 65536 do not.
	/// </summary>
	[Theory]
	[InlineData(253, 1, true)]
	[InlineData(253, 65535, true)]
	[InlineData(254, 22, false)]
	[InlineData(10, 0, false)]
	[InlineData(10, 65536, false)]
	public void ValidateConnection_HostAndPortBoundaries(int hostLength, int port, bool valid)
	{
		// Act
		IReadOnlyList<string> problems = DeviceRequestValidation.ValidateConnection(new DeviceConnectionOverrideV2(new string('h', hostLength), port));

		// Assert
		Assert.Equal(valid, problems.Count == 0);
	}

	/// <summary>
	/// Verifies the device-type rule: letters, digits, underscore and hyphen up to 64 characters pass; an empty one, a longer one and one with a space, a slash or a control character do not.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", true)]
	[InlineData("Cisco-IOS-2", true)]
	[InlineData("", false)]
	[InlineData("cisco ios", false)]
	[InlineData("cisco/ios", false)]
	[InlineData("cisco\tios", false)]
	public void ValidateConnection_DeviceType(string deviceType, bool valid)
		=> Assert.Equal(valid, DeviceRequestValidation.ValidateConnection(new DeviceConnectionOverrideV2(DeviceType: deviceType)).Count == 0);

	/// <summary>
	/// Verifies the longest device type: 64 characters pass, 65 do not.
	/// </summary>
	[Fact]
	public void ValidateConnection_DeviceTypeLength_IsBoundedAtTheDocumentedLimit()
	{
		// Act & Assert
		Assert.Empty(DeviceRequestValidation.ValidateConnection(new DeviceConnectionOverrideV2(DeviceType: new string('a', NetTillerWorkflowConstants.MAX_DEVICE_TYPE_LENGTH))));
		Assert.Single(DeviceRequestValidation.ValidateConnection(new DeviceConnectionOverrideV2(DeviceType: new string('a', NetTillerWorkflowConstants.MAX_DEVICE_TYPE_LENGTH + 1))));
	}

	#endregion

	#region Limits and cuts

	/// <summary>
	/// Verifies that a negative limit is a programming error and not a request that every limit refuses.
	/// </summary>
	[Fact]
	public void NegativeLimits_Throw()
	{
		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>("maxCommands", () => DeviceRequestValidation.ValidateCommandBatchRequest(new DeviceCommandBatchRequestV2(["show version"]), maxCommands: -1));
		Assert.Throws<ArgumentOutOfRangeException>("maxCommands", () => DeviceRequestValidation.ValidateConfigRequest(new DeviceConfigRequestV2(["hostname a"]), maxCommands: -1));
		Assert.Throws<ArgumentOutOfRangeException>("maxInlineBytes", () => DeviceRequestValidation.ValidateUploadRequest(new DeviceFileUploadRequestV2("flash:a") { LocalPath = "a" }, maxInlineBytes: -1));
		Assert.Empty(DeviceRequestValidation.ValidateUploadRequest(new DeviceFileUploadRequestV2("flash:a") { LocalPath = "a" }, maxInlineBytes: 0));
	}

	/// <summary>
	/// Verifies that the cut of a long text never leaves half of a surrogate pair behind.
	/// </summary>
	[Fact]
	public void Join_CutInsideASurrogatePair_DropsTheWholeCharacter()
	{
		// Arrange: the high surrogate of the emoji is the last character that would be kept.
		int kept = NetTillerWorkflowConstants.MAX_VALIDATION_TEXT_LENGTH - "...".Length;
		string problem = new string('a', kept - 1) + "\U0001F600" + new string('b', 20);

		// Act
		string cut = DeviceRequestValidation.Join([problem]);

		// Assert
		Assert.Equal(new string('a', kept - 1) + "...", cut);
	}

	#endregion
}
