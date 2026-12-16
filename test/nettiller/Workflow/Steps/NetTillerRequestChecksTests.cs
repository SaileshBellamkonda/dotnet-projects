// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests of what the command and configuration steps refuse before a session is opened: a negative timeout, a control character in a
/// command line, a request pattern that is not a valid regular expression, and a pattern that Core could not evaluate in time. Each is a
/// non-retriable <c>Unsupported</c> failure, and none reaches the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerRequestChecksTests
{
	private const string SECRET_COMMAND_TEXT = "S3cr3t-After-The-Line-Break";

	private static NetTillerStepExecutor Executor(CapturingLogger? logger = null)
		=> TestHarness.Executor(logger: logger);

	private static NetTillerCommandSteps Commands(FakeNetTillerClient client, CapturingLogger? logger = null)
		=> new(client, new ClientDeviceRunner(client), Executor(logger), parser: null);

	private static NetTillerConfigSteps Configs(FakeNetTillerClient client, CapturingLogger? logger = null)
		=> new(client, new ClientDeviceRunner(client), Executor(logger));

	private static async Task<StepFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);

	private static void AssertUnsupported(StepFailureException failure)
	{
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	#region Negative timeouts

	/// <summary>
	/// Verifies that a negative read timeout is refused for every step that takes one, before a session is opened.
	/// </summary>
	/// <param name="milliseconds">The read timeout in milliseconds (-1 is <see cref="Timeout.InfiniteTimeSpan"/>).</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(-30_000)]
	public async Task ReadTimeout_WhenNegative_IsRefusedByEveryStepBeforeAnythingIsSent(int milliseconds)
	{
		// Arrange
		FakeNetTillerClient client = new();
		TimeSpan negative = TimeSpan.FromMilliseconds(milliseconds);

		// Act
		StepFailureException single = await ThrowsFailureAsync(() => Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show version") { ReadTimeout = negative }, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException batch = await ThrowsFailureAsync(() => Commands(client).SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version"]) { ReadTimeout = negative }, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException config = await ThrowsFailureAsync(() => Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { ReadTimeout = negative }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		foreach (StepFailureException failure in (StepFailureException[])[single, batch, config])
		{
			AssertUnsupported(failure);
			Assert.Equal("[NT:Unsupported] The read timeout must not be negative (zero means no limit).", failure.Message);
		}

		Assert.Empty(client.Commands);
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies that a zero read timeout (no limit, as in Core) is not a negative one and reaches the device.
	/// </summary>
	[Fact]
	public async Task ReadTimeout_WhenZero_IsAccepted()
	{
		// Arrange
		FakeNetTillerClient client = new();

		// Act
		await Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show version") { ReadTimeout = TimeSpan.Zero }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { ReadTimeout = TimeSpan.Zero }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(TimeSpan.Zero, Assert.Single(client.Commands).Options!.ReadTimeout);
		Assert.Equal(TimeSpan.Zero, Assert.Single(client.Configs).Options!.ReadTimeout);
	}

	#endregion

	#region Control characters

	/// <summary>
	/// Verifies that a command with an embedded line break or another control character is refused before anything is sent (it would run several
	/// commands), and that the failure never quotes the command.
	/// </summary>
	/// <param name="command">The command line.</param>
	[Theory]
	[InlineData("show version\nreload")]
	[InlineData("show version\r\nreload")]
	[InlineData("show version\rreload")]
	[InlineData("show\0version")]
	[InlineData("show \u001b[31mversion")]
	[InlineData("show version\u007f")]
	public async Task SendCommandV2Async_WithAControlCharacter_IsRefusedWithoutQuotingTheCommand(string command)
	{
		// Arrange
		FakeNetTillerClient client = new();

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandV2Async(new DeviceCommandRequestV2(command + SECRET_COMMAND_TEXT))).ConfigureAwait(true);

		// Assert
		AssertUnsupported(failure);
		Assert.Contains("control character", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_COMMAND_TEXT, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Commands);
	}

	/// <summary>
	/// Verifies the characters that stay allowed, the rule Core applies: a tab inside the line, and a trailing carriage return or line feed.
	/// </summary>
	/// <param name="command">The command line.</param>
	[Theory]
	[InlineData("show\tversion")]
	[InlineData("show version\n")]
	[InlineData("show version\r\n")]
	[InlineData("show version\r\n\r\n")]
	public async Task SendCommandV2Async_WithATabOrATrailingLineBreak_IsSent(string command)
	{
		// Arrange
		FakeNetTillerClient client = new();

		// Act
		await Commands(client).SendCommandV2Async(new DeviceCommandRequestV2(command), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(command, Assert.Single(client.Commands).Command);
	}

	/// <summary>
	/// Verifies that a batch names the position of the offending command, and sends nothing (not even the commands before it).
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_WithAControlCharacterInOneCommand_NamesItsPositionAndSendsNothing()
	{
		// Arrange
		FakeNetTillerClient client = new();

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock", $"show version\nreload {SECRET_COMMAND_TEXT}"]))).ConfigureAwait(true);

		// Assert
		AssertUnsupported(failure);
		Assert.Contains("command #1", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_COMMAND_TEXT, failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Commands);
	}

	/// <summary>
	/// Verifies that configuration lines, rollback lines, and the guard command are held to the same rule, and that each failure names which one.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WithAControlCharacterInALine_IsRefusedAndNamesTheKindOfLine()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException line = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(["a", "b\nc"]))).ConfigureAwait(true);
		StepFailureException rollback = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(["a"]) { RollbackCommands = ["x\0y"] })).ConfigureAwait(true);
		StepFailureException guard = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(["a"]) { Guard = new DeviceConfigGuardV2("show run\nreload") })).ConfigureAwait(true);

		// Assert
		Assert.Contains("configuration line #1", line.Message, StringComparison.Ordinal);
		Assert.Contains("rollback line #0", rollback.Message, StringComparison.Ordinal);
		Assert.Contains("guard command", guard.Message, StringComparison.Ordinal);
		Assert.All((StepFailureException[])[line, rollback, guard], AssertUnsupported);
		Assert.Empty(client.Configs);
		Assert.Empty(client.Commands);
	}

	private static bool Throws<TException>(Action action)
		where TException : Exception
	{
		try
		{
			action();
			return false;
		}
		catch (TException)
		{
			return true;
		}
	}

	#endregion
}
