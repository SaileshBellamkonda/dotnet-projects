// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerStepExecutorTests
{
	#region Scrubbing and bounding

	/// <summary>
	/// Verifies that a configured secret is removed from the failure everywhere, including <c>ToString</c>.
	/// </summary>
	[Fact]
	public async Task RunAsync_Failure_ScrubsConfiguredSecrets()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		StepFailureException failure = await CaptureFailureAsync(
			executor,
			_ => throw new DeviceAuthenticationException($"login failed for password {TestHarness.PASSWORD} and enable {TestHarness.ENABLE_SECRET}"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:AuthFailed] login failed for password *** and enable ***", failure.Message);
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.ENABLE_SECRET, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.FailureDetails?.ErrorType ?? string.Empty, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the secrets that the secrets contributors of the credential domain supply (those of the jump host of an SSH protocol, for example) are scrubbed from a failure too.
	/// </summary>
	[Fact]
	public async Task RunAsync_Failure_ScrubsTheSecretsOfTheContributors()
	{
		// Arrange
		FixedSecretsContributor contributor = new("jump-password-1", null, "jump-passphrase-1");
		NetTillerStepExecutor executor = TestHarness.Executor(secretsContributors: [contributor]);

		// Act
		StepFailureException failure = await CaptureFailureAsync(
			executor,
			_ => throw new DeviceAuthenticationException("bastion rejected jump-password-1 and jump-passphrase-1"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:AuthFailed] bastion rejected *** and ***", failure.Message);
		Assert.DoesNotContain("jump-password-1", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("jump-passphrase-1", failure.ToString(), StringComparison.Ordinal);
		Assert.Equal(1, contributor.Calls);
	}

	/// <summary>
	/// Verifies that a long message is bounded and collapsed to one line.
	/// </summary>
	[Fact]
	public async Task RunAsync_LongMessage_IsBoundedToOneLine()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		string message = "line one\r\nline two " + new string('x', 5_000);

		// Act
		StepFailureException failure = await CaptureFailureAsync(executor, _ => throw new DeviceReadTimeoutException(message), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		string reason = failure.Message["[NT:Timeout] ".Length..];
		Assert.Equal(NetTillerStepExecutor.MAX_FAILURE_MESSAGE_LENGTH, reason.Length);
		Assert.DoesNotContain('\n', reason);
		Assert.StartsWith("line one line two ", reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the diagnostic helpers used by the steps.
	/// </summary>
	[Fact]
	public void SafeMessage_And_CreateFailure_ScrubAndBound()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		string message = executor.SafeMessage($"a {TestHarness.PASSWORD}\nb");
		StepFailureException failure = executor.CreateFailure(DeviceErrorCodes.VERIFY_FAILED, $"x {TestHarness.ENABLE_SECRET}");

		// Assert
		Assert.Equal("a *** b", message);
		Assert.Equal("[NT:VerifyFailed] x ***", failure.Message);
	}

	/// <summary>
	/// Verifies that text that carries a code or a rollback token of the failure convention (it can come from a device, through a rejected line or a
	/// matched error) is neutralized in a message, so device text cannot pass for the code or the rollback outcome that the reason's own prefix states.
	/// </summary>
	[Fact]
	public void SafeMessage_TextThatLooksLikeACodeOrARollbackToken_IsNeutralized()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		string message = executor.SafeMessage("% [NT:AuthFailed] [NT:Rollback=RolledBack] from the device");
		StepFailureException failure = executor.CreateFailure(DeviceErrorCodes.CONFIG_REJECTED, "the device printed [NT:Rollback=RolledBack]");

		// Assert
		Assert.DoesNotContain("[NT:", message, StringComparison.Ordinal);
		Assert.Equal("% [NT.AuthFailed] [NT.Rollback=RolledBack] from the device", message);
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
	}

	/// <summary>
	/// Verifies that every control character of device-derived text is neutralized in a message, not only the code look-alike and the line breaks: an escape
	/// or operating-system-command sequence, a bell, a NUL, and the C1 controls become spaces, so nothing in a failure reason or a log line is interpreted by a
	/// terminal, and the bound on the length still holds.
	/// </summary>
	[Fact]
	public void SafeMessage_ControlCharactersOfDeviceText_AreNeutralizedAndTheBoundHolds()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		string evil = "\u001b]0;hijacked\u0007\u001b[31m% Invalid\0input\u009b2J\r\nforged: [NT:Timeout]\u2028";

		// Act
		string message = executor.SafeMessage(evil);
		string bounded = executor.SafeMessage(string.Concat(Enumerable.Repeat("\u001b[2Jx", 2_000)));

		// Assert
		Assert.Equal(" ]0;hijacked  [31m% Invalid input 2J forged: [NT.Timeout] ", message);
		Assert.DoesNotContain(message, static character => char.IsControl(character) || character is '\u2028' or '\u2029');
		Assert.Equal(NetTillerStepExecutor.MAX_FAILURE_MESSAGE_LENGTH, bounded.Length);
		Assert.EndsWith("...", bounded, StringComparison.Ordinal);
		Assert.DoesNotContain(bounded, static character => char.IsControl(character));
	}

	/// <summary>
	/// Verifies the device-derived fields of the failure that reaches a workflow: the matched error of a rejected line, the line itself, and the message
	/// of an exception, each with ESC, NUL, BEL and OSC sequences, come out as printable text in the reason and the log line.
	/// </summary>
	[Fact]
	public async Task RunAsync_DeviceTextWithControlCharacters_IsPrintableInTheFailureAndTheLog()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		DeviceConfigException rejected = new("x")
		{
			Command = "interface Gi0/1",
			MatchedError = "\u001b]0;pwned\u0007% Invalid\0 input\u001b[31m detected\r\n^",
		};

		// Act
		StepFailureException failure = await CaptureFailureAsync(executor, _ => throw rejected, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException other = await CaptureFailureAsync(executor, _ => throw new DeviceBusyException("busy\u001b[2J\u0007now"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] The device rejected the configuration line 'interface Gi0/1':  ]0;pwned % Invalid  input [31m detected ^", failure.Message);
		Assert.Equal("[NT:DeviceBusy] busy [2J now", other.Message);
		Assert.DoesNotContain(failure.Message + other.Message + logger.AllText, static character => char.IsControl(character) && character is not '\r' and not '\n');
	}

	/// <summary>
	/// Verifies that a failure raised from inside an operation through <see cref="NetTillerStepExecutor.CreateLoggedFailure"/> is reported once in the
	/// failure log like a failure the executor classified (Warning without an exception for a code, Error with the exception for an unknown one), and
	/// carries the rollback token only when a rollback ran.
	/// </summary>
	[Fact]
	public void CreateLoggedFailure_LogsOnceAndCarriesTheRollbackOutcome()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		DeviceTarget target = new("sw01.example.net");
		InvalidOperationException defect = new("defect");

		// Act
		StepFailureException classified = executor.CreateLoggedFailure(OPERATION, "cisco_ios", target, DeviceErrorCodes.TIMEOUT, "lost prompt", new DeviceReadTimeoutException("x"), NetTillerRollbackOutcome.Unknown, rollbackAttempted: true);
		StepFailureException unknown = executor.CreateLoggedFailure(OPERATION, "cisco_ios", target, DeviceErrorCodes.UNKNOWN, "odd", defect);
		StepFailureException withoutCause = executor.CreateLoggedFailure(OPERATION, "cisco_ios", target, DeviceErrorCodes.CONFIG_REJECTED, "rejected");

		// Assert
		Assert.Equal("[NT:Timeout] [NT:Rollback=Failed] lost prompt", classified.Message);
		Assert.Equal(typeof(DeviceReadTimeoutException).FullName, classified.FailureDetails?.ErrorType);
		Assert.Equal("[NT:Unknown] odd", unknown.Message);
		Assert.Equal("[NT:ConfigRejected] rejected", withoutCause.Message);
		Assert.Equal(3, logger.Entries.Count);
		Assert.Equal([LogLevel.Warning, LogLevel.Error, LogLevel.Warning], logger.Entries.Select(static entry => entry.Level));
		Assert.Same(defect, logger.Entries[1].Exception);
		Assert.Null(logger.Entries[0].Exception);
		Assert.Null(logger.Entries[2].Exception);
		Assert.All(logger.Entries, entry => Assert.Contains("Device=sw01.example.net:22", entry.Message, StringComparison.Ordinal));
	}

	#endregion
}
