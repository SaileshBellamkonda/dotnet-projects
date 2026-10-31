// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the options of an IOS XR commit: which delays, labels and comments make a commit line, which are refused before anything is written, and what the refusal says about them.
/// </summary>
/// <remarks>The device is the IOS XR script, which accepts a commit line only in the shape the vendor syntax allows.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrCommitOptionsTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a trial commit sends the delay as a number of seconds unchanged: the product enforces no range, so a delay below, inside and above the range of the vendor documents, and the largest number, are all
	/// sent, and the device decides.
	/// </summary>
	/// <param name="seconds">The delay.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(29)]
	[InlineData(30)]
	[InlineData(300)]
	[InlineData(301)]
	[InlineData(3600)]
	[InlineData(1000000)]
	[InlineData(int.MaxValue)]
	public async Task CommitAsync_WithConfirmDelay_BuildsTheSecondsLine(int seconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { ConfirmDelay = seconds }, Ct);

		// Assert
		Assert.Equal([$"commit confirmed {seconds}"], device.Commits);
		Assert.Contains($"commit confirmed {seconds}\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a delay that is not above zero is refused before anything is written.
	/// </summary>
	/// <param name="seconds">The delay.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(int.MinValue)]
	public async Task CommitAsync_WithAConfirmDelayThatIsNotPositive_ThrowsWithoutWriting(int seconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, new CiscoXrCommitOptions { ConfirmDelay = seconds }, Ct));

		// Assert
		Assert.Equal("options", failure.ParamName);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a trial commit takes a label and a comment, both in one line with the comment last.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAConfirmDelay_AcceptsALabelAndAComment()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { Label = "alpha", Comment = "note", ConfirmDelay = 30 }, Ct);

		// Assert
		Assert.Contains("commit label alpha confirmed 30 comment note\n", transport.Writes);
		Assert.Equal(["commit label alpha confirmed 30 comment note"], device.Commits);
	}

	/// <summary>
	/// Verifies the labels that are sent: the product checks only that a label is one word without control characters, so the first character and the length are not limited.
	/// </summary>
	/// <param name="label">The label.</param>
	[Theory]
	[InlineData("-x")]
	[InlineData("9abc")]
	[InlineData("a;b")]
	[InlineData("a/b")]
	[InlineData("ä")]
	public async Task CommitAsync_WithALabelOfAnyShapeInOneWord_SendsIt(string label)
	{
		// Arrange
		(DeviceSession session, _, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { Label = label }, Ct);

		// Assert
		Assert.Equal(["commit label " + label], device.Commits);
	}

	/// <summary>
	/// Verifies that a label of a thousand characters is sent whole.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAVeryLongLabel_SendsItWhole()
	{
		// Arrange
		string label = new('l', 1000);
		(DeviceSession session, _, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { Label = label }, Ct);

		// Assert
		Assert.Equal(["commit label " + label], device.Commits);
	}

	/// <summary>
	/// Verifies that an empty label means no label.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAnEmptyLabelAndComment_SendsAPlainCommit()
	{
		// Arrange
		(DeviceSession session, _, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { Label = string.Empty, Comment = string.Empty }, Ct);

		// Assert
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that a label with white space anywhere in it, or with a control character, is refused before anything is written.
	/// </summary>
	/// <param name="label">The label.</param>
	[Theory]
	[InlineData(" ")]
	[InlineData("a b")]
	[InlineData("a\tb")]
	[InlineData("a\rb")]
	[InlineData("a\nb")]
	[InlineData("a\u007Fb")]
	public async Task CommitAsync_WithALabelThatIsNotOneCleanWord_ThrowsWithoutWriting(string label)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, new CiscoXrCommitOptions { Label = label }, Ct));

		// Assert
		Assert.Equal("options", failure.ParamName);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies the comments that are sent: quotes, a hash, a semicolon, a backslash and non-ASCII letters pass, white space inside is kept, a leading space is kept, and trailing white space is cut off.
	/// </summary>
	/// <param name="comment">The comment.</param>
	/// <param name="expected">The commit line the device receives.</param>
	[Theory]
	[InlineData("say \"hi\"", "commit comment say \"hi\"")]
	[InlineData("ticket #123", "commit comment ticket #123")]
	[InlineData("a;b", "commit comment a;b")]
	[InlineData("back\\slash", "commit comment back\\slash")]
	[InlineData("ünï", "commit comment ünï")]
	[InlineData("c 1", "commit comment c 1")]
	[InlineData(" lead", "commit comment  lead")]
	[InlineData("trail  ", "commit comment trail")]
	public async Task CommitAsync_WithACommentOfAnyShapeOnOneLine_SendsItWithoutTrailingWhiteSpace(string comment, string expected)
	{
		// Arrange
		(DeviceSession session, _, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { Comment = comment }, Ct);

		// Assert
		Assert.Equal([expected], device.Commits);
	}

	/// <summary>
	/// Verifies that a comment with a control character is refused before anything is written, with an argument error that does not quote the comment.
	/// </summary>
	/// <param name="comment">The comment.</param>
	[Theory]
	[InlineData("a\tb")]
	[InlineData("a\rb")]
	[InlineData("a\nb")]
	[InlineData("a\u007Fb")]
	public async Task CommitAsync_WithACommentThatHoldsAControlCharacter_ThrowsWithoutWriting(string comment)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, new CiscoXrCommitOptions { Comment = comment }, Ct));

		// Assert
		Assert.Equal("options", failure.ParamName);
		Assert.DoesNotContain(comment, failure.Message, StringComparison.Ordinal);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a comment which holds the Unicode line separator (U+2028) is not refused: it is sent in the commit line as it was given. The behaviour is recorded deliberately, not endorsed, because a line
	/// separator in a comment is probably unintended; the control characters that are refused are those of <see cref="CommitAsync_WithACommentThatHoldsAControlCharacter_ThrowsWithoutWriting"/>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithALineSeparatorInTheComment_SendsTheCommentAsGiven()
	{
		// Arrange
		const string COMMENT = "a\u2028b";
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { Comment = COMMENT }, Ct);

		// Assert
		Assert.Contains("commit comment " + COMMENT + "\n", transport.Writes);
		Assert.Equal(["commit comment " + COMMENT], device.Commits);
	}

	/// <summary>
	/// Verifies that a comment that is a single space is a plain commit: trailing white space is cut off, so nothing is left of the comment.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAOneSpaceComment_SendsAPlainCommit()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { Comment = " " }, Ct);

		// Assert
		Assert.Contains("commit\n", transport.Writes);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies the order of the words of the commit line when every option is given: replace, the label, then the comment.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithReplaceLabelAndComment_BuildsTheLineInTheFixedOrder()
	{
		// Arrange
		(DeviceSession session, _, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		CiscoXrCommitOptions options = new() { Replace = true, Label = "alpha", Comment = "c 1" };

		// Act
		CommitPlan plan = driver.PlanOf(options);
		_ = await driver.CommitAsync(session, options, Ct);

		// Assert
		Assert.Equal("commit replace label alpha comment c 1", plan.Line);
		Assert.Equal(["commit replace label alpha comment c 1"], device.Commits);
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, XrScript Device)> OpenAsync()
	{
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		return (session, transport, device);
	}
}
