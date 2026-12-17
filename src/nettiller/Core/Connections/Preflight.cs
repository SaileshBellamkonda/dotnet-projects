// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The pure checks of a request, made before anything is sent to a device.
/// </summary>
/// <remarks>
/// <para>
/// A check reads only the request and what the driver says about its platform: it opens no connection, writes nothing, and reads no clock. The commands of a request are checked by
/// <see cref="ThrowIfCommandInvalid"/> and <see cref="ThrowIfCommandsInvalid"/>. <see cref="CheckConfig"/> returns every problem of a
/// request at once, so a caller fixes a request in one round; <see cref="ThrowIfConfigWouldNotPersist"/> throws the first. The same checks run before a connection is opened and again when a
/// session operation starts, ahead of its first write, so a request that is refused never leaves the device half configured.
/// </para>
/// <para>
/// Every message is fixed text. A message names the device type and the option at fault, and never quotes a line, a command, or device output.
/// </para>
/// </remarks>
internal static class Preflight
{
	// What a session checks before it writes: the request must be well formed and honourable. The persistence rule is not here: a session may stage a candidate and commit it in a later step.
	private static readonly Action<DeviceDriver, string, IReadOnlyList<string>, ConfigOptions>[] _requestChecks =
	[
		static (_, _, commands, options) => CommandText.ThrowIfInvalidConfigInput(commands, options),
		static (_, deviceType, _, options) => ThrowIfSaveContradictsStayingInConfigMode(deviceType, options),
		static (driver, deviceType, _, options) => ThrowIfThereIsNothingToSave(driver, deviceType, options),
		static (driver, deviceType, commands, options) => ThrowIfASaveIsAskedForWhereACommitPersists(driver, deviceType, commands.Count, options),
		static (driver, deviceType, commands, options) => ThrowIfASaveWouldNotHoldTheLines(driver, deviceType, commands.Count, options),
		static (_, deviceType, commands, options) => ThrowIfDiscardHasNothingToDiscard(deviceType, commands.Count, options),
		static (driver, deviceType, _, options) => ThrowIfDiscardUnusable(driver, deviceType, options),
		ThrowIfCommentUnusable,
		static (_, deviceType, commands, options) => ThrowIfDiscardMeetsACommitLine(deviceType, commands, options),
		ThrowIfCommitUnsupported,
		static (driver, deviceType, commands, options) => ThrowIfNoRejectionCanBeDetected(driver, deviceType, commands.Count, options),
	];

	// What a one-shot send checks before it connects: the request checks, with the persistence rule in the place the earlier messages expect it.
	private static readonly Action<DeviceDriver, string, IReadOnlyList<string>, ConfigOptions>[] _configChecks =
	[
		static (_, _, commands, options) => CommandText.ThrowIfInvalidConfigInput(commands, options),
		static (_, deviceType, _, options) => ThrowIfSaveContradictsStayingInConfigMode(deviceType, options),
		static (_, deviceType, commands, options) => ThrowIfDiscardHasNothingToDiscard(deviceType, commands.Count, options),
		ThrowIfPersistenceRuleViolated,
		static (driver, deviceType, _, options) => ThrowIfDiscardUnusable(driver, deviceType, options),
		ThrowIfCommentUnusable,
		static (_, deviceType, commands, options) => ThrowIfDiscardMeetsACommitLine(deviceType, commands, options),
		ThrowIfCommitUnsupported,
		static (driver, deviceType, commands, options) => ThrowIfNoRejectionCanBeDetected(driver, deviceType, commands.Count, options),
	];

	/// <summary>Checks a configuration request and returns every problem it has.</summary>
	/// <param name="driver">The driver of the platform.</param>
	/// <param name="deviceType">The device type, used in messages.</param>
	/// <param name="commands">The configuration lines of the request.</param>
	/// <param name="options">The configuration options of the request.</param>
	/// <returns>The problems, as the exceptions that refusing the request would throw, in the order of the checks; empty when the request is acceptable.</returns>
	/// <remarks>The exceptions are returned, not thrown: their stack traces are empty.</remarks>
	internal static IReadOnlyList<Exception> CheckConfig(DeviceDriver driver, string deviceType, IReadOnlyList<string> commands, ConfigOptions options)
	{
		ArgumentNullException.ThrowIfNull(driver);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(commands);
		ArgumentNullException.ThrowIfNull(options);

		List<Exception> problems = [];
		foreach (Action<DeviceDriver, string, IReadOnlyList<string>, ConfigOptions> check in _configChecks)
		{
			try
			{
				check(driver, deviceType, commands, options);
			}
			catch (Exception ex) when (ex is ArgumentException or DeviceUnsupportedException or DeviceConfigException)
			{
				problems.Add(ex);
			}
		}

		return problems;
	}

	/// <summary>Throws the first problem of a configuration request.</summary>
	/// <param name="driver">The driver of the platform.</param>
	/// <param name="deviceType">The device type, used in messages.</param>
	/// <param name="commands">The configuration lines of the request.</param>
	/// <param name="options">The configuration options of the request.</param>
	/// <exception cref="ArgumentException">Thrown when a line holds a line break or a control character.</exception>
	/// <exception cref="DeviceUnsupportedException">Thrown when the options ask for something the platform cannot do.</exception>
	/// <exception cref="DeviceConfigException">Thrown when the change would be lost without an error; its <see cref="NetTillerException.DeviceStateImpact"/> is <see cref="DeviceStateImpact.None"/>, because nothing was sent.</exception>
	internal static void ThrowIfConfigWouldNotPersist(DeviceDriver driver, string deviceType, IReadOnlyList<string> commands, ConfigOptions options)
	{
		ArgumentNullException.ThrowIfNull(driver);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(commands);
		ArgumentNullException.ThrowIfNull(options);

		foreach (Action<DeviceDriver, string, IReadOnlyList<string>, ConfigOptions> check in _configChecks)
		{
			check(driver, deviceType, commands, options);
		}
	}

	/// <summary>Throws the first problem of a configuration request that a session can refuse before it writes.</summary>
	/// <param name="driver">The driver of the platform.</param>
	/// <param name="deviceType">The device type, used in messages.</param>
	/// <param name="commands">The configuration lines of the request.</param>
	/// <param name="options">The configuration options of the request, as the caller wrote them.</param>
	/// <exception cref="ArgumentException">Thrown when a line holds a line break or a control character.</exception>
	/// <exception cref="DeviceUnsupportedException">Thrown when the options ask for something the platform cannot do.</exception>
	/// <remarks>The checks are those of <see cref="ThrowIfConfigWouldNotPersist"/> without its persistence rule, which only a one-shot send enforces.</remarks>
	internal static void ThrowIfConfigRequestInvalid(DeviceDriver driver, string deviceType, IReadOnlyList<string> commands, ConfigOptions options)
	{
		ArgumentNullException.ThrowIfNull(driver);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(commands);
		ArgumentNullException.ThrowIfNull(options);

		foreach (Action<DeviceDriver, string, IReadOnlyList<string>, ConfigOptions> check in _requestChecks)
		{
			check(driver, deviceType, commands, options);
		}
	}

	/// <summary>Throws when a command is not one line of printable text.</summary>
	/// <param name="command">The command line.</param>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the command holds a line break inside the line or another control character other than a tab; the message does not quote it.</exception>
	internal static void ThrowIfCommandInvalid(string command) => CommandText.ThrowIfNotSingleLine(command, nameof(command));

	/// <summary>Throws when a command of a batch is missing or is not one line of printable text, before any of them is sent.</summary>
	/// <param name="commands">The command lines.</param>
	/// <exception cref="ArgumentNullException"><paramref name="commands"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a command is <see langword="null"/> or holds a line break inside the line or another control character other than a tab; the message names the number of the command and never quotes it.</exception>
	internal static void ThrowIfCommandsInvalid(IReadOnlyList<string> commands)
	{
		ArgumentNullException.ThrowIfNull(commands);

		for (int index = 0; index < commands.Count; index++)
		{
			string? command = commands[index];
			if (command is null)
			{
				throw new ArgumentException($"Command number {index + 1} is null.", nameof(commands));
			}

			if (!CommandText.IsSingleLine(command))
			{
				throw new ArgumentException(
					$"Command number {index + 1} is not a single line of printable text: it contains a line break inside the line or another control character (only a tab is allowed). Nothing was sent. Send one element per command, and raw keystrokes with WriteAsync.",
					nameof(commands));
			}
		}
	}

	/// <summary>Judges whether a read-back confirms a change, treating a read that was cut off as unable to confirm anything.</summary>
	/// <param name="truncated">Whether the read reached the output limit.</param>
	/// <param name="confirmed">Whether the text that was read confirms the change.</param>
	/// <returns><see cref="VerifyOutcome.Unverifiable"/> when the read was truncated, whatever it held; otherwise <see cref="VerifyOutcome.Verified"/> or <see cref="VerifyOutcome.Mismatch"/>.</returns>
	internal static VerifyOutcome Judge(bool truncated, bool confirmed) =>
		truncated ? VerifyOutcome.Unverifiable : confirmed ? VerifyOutcome.Verified : VerifyOutcome.Mismatch;

	private static void ThrowIfCommentUnusable(DeviceDriver driver, string deviceType, IReadOnlyList<string> commands, ConfigOptions options)
	{
		if (!options.CommitAfter || !driver.SupportsCommit || driver.Platform.Commit.CommentProblem(options.CommitComment) is not { } rule)
		{
			return;
		}

		// A comment that the commit line cannot carry would be refused only after the lines are on the device; the rule is stated, the comment never is.
		throw new DeviceUnsupportedException(
			$"The commit comment cannot be used on device type '{deviceType}' and nothing was sent to the device: {rule}",
			new ArgumentException(rule, nameof(options)));
	}

	private static void ThrowIfCommitUnsupported(DeviceDriver driver, string deviceType, IReadOnlyList<string> commands, ConfigOptions options)
	{
		if (options.CommitAfter && !driver.SupportsCommit)
		{
			throw new DeviceUnsupportedException($"Device type '{deviceType}' does not support commit.");
		}
	}

	// A platform whose lines take effect as they are entered and that has no save command cannot honour SaveAfter at all: the send is refused before the first line, because the lines would be applied and the send would then
	// fail on the save. A platform that needs a commit to persist is not judged here (see ThrowIfASaveIsAskedForWhereACommitPersists and the persistence rule).
	private static void ThrowIfThereIsNothingToSave(DeviceDriver driver, string deviceType, ConfigOptions options)
	{
		if (options.SaveAfter && driver.Platform.Save is null && !driver.RequiresCommitToPersist)
		{
			throw new DeviceUnsupportedException(
				$"Device type '{deviceType}' has no save command, so SaveAfter cannot be honoured: the lines would be applied and the send would then fail on the save. Remove SaveAfter (on this platform configuration takes effect as the lines are entered, and there is nothing to save).");
		}
	}

	// A session may stage a candidate and commit it later, so it does not run the persistence rule. A send that asks to save, on a platform that needs a commit to persist and has no save command, could only fail at the save:
	// after the lines were written, and after the commit where it also commits. It is refused before the first line, as a one-shot send refuses it.
	private static void ThrowIfASaveIsAskedForWhereACommitPersists(DeviceDriver driver, string deviceType, int lineCount, ConfigOptions options)
	{
		if (options.SaveAfter && driver.Platform.Save is null && driver.RequiresCommitToPersist)
		{
			throw ACommitIsWhatPersists(deviceType, lineCount);
		}
	}

	// A platform that needs a commit to persist and has a save command saves what is committed. A send of lines that asks to save and does not commit would save without them and report them saved, so it is refused before the first of
	// them; a save in a send without lines is not judged, since it holds no line that the save could miss.
	private static void ThrowIfASaveWouldNotHoldTheLines(DeviceDriver driver, string deviceType, int lineCount, ConfigOptions options)
	{
		if (options.SaveAfter && !options.CommitAfter && lineCount > 0 && driver.Platform.Save is not null && driver.RequiresCommitToPersist)
		{
			throw new DeviceUnsupportedException(
				$"Device type '{deviceType}' applies configuration only when it is committed, so a save in a send that does not commit would not hold the lines of this send. Commit them in the same call (CommitAfter), or remove SaveAfter.");
		}
	}

	private static DeviceUnsupportedException ACommitIsWhatPersists(string deviceType, int lineCount) =>
		new(lineCount == 0
			? $"Device type '{deviceType}' has no save command: a commit is what persists configuration on this platform, so there is nothing to save."
			: $"Device type '{deviceType}' has no save command: a commit is what persists configuration on this platform. Remove SaveAfter and commit the change (CommitAfter).");

	// The refusals of the persistence rule are made before anything is sent: they report no impact on the device, like every other refusal of a request.
	private static void ThrowIfPersistenceRuleViolated(DeviceDriver driver, string deviceType, IReadOnlyList<string> commands, ConfigOptions options)
	{
		if (options.SaveAfter && driver.Platform.Save is null)
		{
			ThrowIfThereIsNothingToSave(driver, deviceType, options);

			throw ACommitIsWhatPersists(deviceType, commands.Count);
		}

		if (commands.Count == 0)
		{
			if (options.CommitAfter && driver.DiscardsUncommittedOnExit)
			{
				throw new DeviceUnsupportedException(
					$"Device type '{deviceType}' keeps uncommitted configuration per session and discards it when the session ends, so a commit in a new session commits nothing. Send the configuration lines and commit them in the same call (CommitAfter).");
			}

			return;
		}

		if (!driver.RequiresCommitToPersist || options.CommitAfter)
		{
			return;
		}

		if (driver.DiscardsUncommittedOnExit)
		{
			throw new DeviceConfigException(
				$"Device type '{deviceType}' applies configuration only when it is committed and discards uncommitted changes when the session ends, so this change would be lost without an error. Commit it in the same call (CommitAfter).")
			{
				DeviceStateImpact = DeviceStateImpact.None,
			};
		}

		if (options.ExitConfigMode || options.SaveAfter)
		{
			throw new DeviceConfigException(
				$"Device type '{deviceType}' applies configuration only when it is committed. Without a commit the change stays pending in the shared candidate configuration, inactive, until any later commit activates it. Commit it in the same call (CommitAfter), or stage it deliberately by neither leaving configuration mode nor saving.")
			{
				DeviceStateImpact = DeviceStateImpact.None,
			};
		}
	}

	private static void ThrowIfDiscardUnusable(DeviceDriver driver, string deviceType, ConfigOptions options)
	{
		if (!options.DiscardCandidateOnError)
		{
			return;
		}

		if (!driver.SupportsCandidateDiscard)
		{
			throw new DeviceUnsupportedException(
				$"Device type '{deviceType}' cannot discard a candidate configuration, so ConfigOptions.DiscardCandidateOnError is not supported. Platforms with a private candidate lose an uncommitted change when the session leaves configuration mode, and platforms without a commit model have none.");
		}

		if (!options.CommitAfter)
		{
			throw new DeviceUnsupportedException(
				"ConfigOptions.DiscardCandidateOnError requires ConfigOptions.CommitAfter: without a commit the lines are meant to stay in the candidate (staging), and a discard would remove them.");
		}

		if (!options.ExitConfigMode)
		{
			throw new DeviceUnsupportedException(
				"ConfigOptions.DiscardCandidateOnError cannot be combined with ConfigOptions.ExitConfigMode = false: staying in configuration mode keeps the lines in the candidate on purpose.");
		}

		if (string.IsNullOrEmpty(options.ErrorPattern))
		{
			throw new DeviceUnsupportedException(
				"ConfigOptions.DiscardCandidateOnError requires the caller's own ConfigOptions.ErrorPattern: a rejected line is detected only through it, and this option does not fall back to DeviceDriver.DefaultErrorPattern for a discard, so without one nothing would ever be discarded.");
		}
	}

	// A send whose pattern would be empty without the caller choosing it reads every rejected line as accepted. The caller chooses an empty pattern only by passing an empty string; the platform's own default
	// is read from the driver, so a custom driver without one is covered too. With no lines (a commit only, a save only) there is nothing to reject.
	private static void ThrowIfNoRejectionCanBeDetected(DeviceDriver driver, string deviceType, int lineCount, ConfigOptions options)
	{
		if (lineCount == 0 || options.ErrorPattern is not null || driver.DefaultErrorPattern.Length != 0)
		{
			return;
		}

		throw new DeviceUnsupportedException(
			$"Device type '{deviceType}' has no default error pattern, so a configuration line that the device rejects could not be detected and would be reported as accepted. Set ConfigOptions.ErrorPattern: pass a pattern that matches what this platform prints for a rejected line, or pass an empty string to accept that a rejected line is reported as accepted.");
	}

	private static void ThrowIfDiscardHasNothingToDiscard(string deviceType, int lineCount, ConfigOptions options)
	{
		if (options.DiscardCandidateOnError && lineCount == 0)
		{
			throw new DeviceUnsupportedException(
				$"ConfigOptions.DiscardCandidateOnError has no meaning without configuration lines on device type '{deviceType}': a commit-only call commits what is already pending in the candidate, which is not the change of this call, and a discard would remove it.");
		}
	}

	private static void ThrowIfDiscardMeetsACommitLine(string deviceType, IReadOnlyList<string> lines, ConfigOptions options)
	{
		if (!options.DiscardCandidateOnError)
		{
			return;
		}

		for (int index = 0; index < lines.Count; index++)
		{
			if (lines[index] is { } line && DeviceDriver.IsCommitLine(line))
			{
				throw new DeviceUnsupportedException(
					$"ConfigOptions.DiscardCandidateOnError cannot be combined with a commit command among the configuration lines (line number {index + 1}) on device type '{deviceType}': the commit would make the lines before it live, and the discard after a later rejected line would read as clean although they are on the device. Send no commit line and use ConfigOptions.CommitAfter, which commits after the last line.");
			}
		}
	}

	private static void ThrowIfSaveContradictsStayingInConfigMode(string deviceType, ConfigOptions options)
	{
		if (options.SaveAfter && options.EnterConfigMode && !options.ExitConfigMode)
		{
			throw new DeviceUnsupportedException(
				$"ConfigOptions.SaveAfter cannot be combined with ConfigOptions.EnterConfigMode = true and ConfigOptions.ExitConfigMode = false on device type '{deviceType}': the save would be sent from the configuration prompt, where the device may not accept it, yet the result would report it as saved. Leave ExitConfigMode on, or save with a separate call.");
		}
	}
}
