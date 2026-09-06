// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>The write gate: how the session asks <see cref="DeviceConnectionOptions.WriteGate"/> about the text of a caller before it writes it.</content>
public sealed partial class DeviceSession
{
	/// <summary>Asks the write gate about one write of the caller, and refuses the write when the gate does not allow it.</summary>
	/// <param name="kind">What the write is.</param>
	/// <param name="text">The text, as <see cref="GatedWrite.Text"/> describes it.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate.</param>
	/// <returns>A task that completes when the gate allowed the write; a session with no gate returns an already completed task and allocates nothing.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate denied the write, threw, answered nothing, or did not answer within the time bound of the client (<see cref="NetTillerOptions.GovernanceCallTimeout"/>); nothing was written, and the shell state is still known.</exception>
	private ValueTask AdmitAsync(WriteKind kind, string text, CancellationToken cancellationToken) => AdmitAsync(kind, text, earlierCommandsRan: false, cancellationToken);

	/// <summary>Asks the write gate about one write of the caller, knowing whether the session already sent commands of its caller, and refuses the write when the gate does not allow it.</summary>
	/// <param name="kind">What the write is.</param>
	/// <param name="text">The text, as <see cref="GatedWrite.Text"/> describes it.</param>
	/// <param name="earlierCommandsRan">Whether the session already sent commands of its caller, or something that changes
	/// the device, to the device (<see cref="HasSentCommands"/>, <see cref="HasSentChanges"/>), so that a refusal reports
	/// what they may have done (<see cref="DeviceStateImpact.Unknown"/>) and not that the device is untouched.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate.</param>
	/// <returns>A task that completes when the gate allowed the write; a session with no gate returns an already completed task and allocates nothing.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate denied the write, threw, answered nothing, or did not answer within the time bound of the client (<see cref="NetTillerOptions.GovernanceCallTimeout"/>); nothing was written, and the shell state is still known.</exception>
	private ValueTask AdmitAsync(WriteKind kind, string text, bool earlierCommandsRan, CancellationToken cancellationToken) =>
		_options.WriteGate is { } gate ? AdmitCoreAsync(gate, [new GatedWrite { Kind = kind, Text = text }], earlierCommandsRan, cancellationToken) : ValueTask.CompletedTask;

	/// <summary>Asks the write gate about a commit that the caller asked for with a request, and refuses the commit when the gate does not allow it.</summary>
	/// <param name="request">What the caller asked the commit to be: its comment is the text, and a confirm time is the detail.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate.</param>
	/// <returns>A task that completes when the gate allowed the commit; a session with no gate returns an already completed task and allocates nothing.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate denied the commit, threw, answered nothing, or did not answer within the time bound of the client (<see cref="NetTillerOptions.GovernanceCallTimeout"/>); nothing was written, and the shell state is still known.</exception>
	/// <remarks>The request says what the caller wants and not how the platform spells it, so only the confirm time is a member of the detail: a request has no label, no replace flag and no partial scope, and a check or the wait of a request is not one of the members.</remarks>
	private ValueTask AdmitCommitAsync(CommitRequest request, CancellationToken cancellationToken) =>
		_options.WriteGate is null ? ValueTask.CompletedTask : AdmitCommitAsync(request.Comment, request.ConfirmDelay is { } delay ? new CommitDetail { ConfirmDelay = delay } : null, cancellationToken);

	/// <summary>Asks the write gate about a commit, with what the commit asks for beyond its comment, and refuses the commit when the gate does not allow it.</summary>
	/// <param name="comment">The comment of the commit, which is the text; <see langword="null"/> for none.</param>
	/// <param name="detail">What the commit asks for beyond its comment, or <see langword="null"/> for a plain commit.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate.</param>
	/// <returns>A task that completes when the gate allowed the commit; a session with no gate returns an already completed task and allocates nothing.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate denied the commit, threw, answered nothing, or did not answer within the time bound of the client (<see cref="NetTillerOptions.GovernanceCallTimeout"/>); nothing was written, and the shell state is still known.</exception>
	private ValueTask AdmitCommitAsync(string? comment, CommitDetail? detail, CancellationToken cancellationToken) =>
		_options.WriteGate is { } gate ? AdmitCoreAsync(gate, [new GatedWrite { Kind = WriteKind.Commit, Text = comment ?? string.Empty, Commit = detail }], earlierCommandsRan: false, cancellationToken) : ValueTask.CompletedTask;

	/// <summary>Asks the write gate about everything a configuration send is going to write, before it writes the first line.</summary>
	/// <param name="commands">The configuration lines.</param>
	/// <param name="options">The options of the send.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate.</param>
	/// <returns>A task that completes when the gate allowed the whole list, or at once when the session has no gate or the send has nothing of the caller to write.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate denied the list, threw, or answered nothing; nothing was written.</exception>
	/// <remarks>A send with no line, no configuration-mode command of the caller, no commit and no save writes only text of the engine, so there is nothing to judge: the gate is not asked, because a request holds at least one write.</remarks>
	private ValueTask AdmitConfigAsync(IReadOnlyList<string> commands, ConfigOptions options, CancellationToken cancellationToken)
	{
		if (_options.WriteGate is not { } gate)
		{
			return ValueTask.CompletedTask;
		}

		GatedWrite[] writes = ConfigWritesOf(commands, options);
		return writes.Length == 0 ? ValueTask.CompletedTask : AdmitCoreAsync(gate, writes, earlierCommandsRan: false, cancellationToken);
	}

	/// <summary>Asks the write gate about one configuration line again, as the line is about to be written: the last guard behind the check of the whole list.</summary>
	/// <param name="commands">The configuration lines of the send.</param>
	/// <param name="index">The zero-based index of the line in <paramref name="commands"/>.</param>
	/// <param name="startPrompt">The prompt the first line of the send was typed at, which a driver reads to tell what the lines before it left open.</param>
	/// <param name="options">The options of the send, which decide how the device is left when the line is refused.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate and for the cleanup.</param>
	/// <returns>A task that completes when the gate allowed the line.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate denied the line, threw, or answered nothing. The lines before
	/// it stay written. The session has left configuration mode and, where the options ask for it, discarded the candidate,
	/// as it does for a line that the device rejects; when that cleanup fails, the session no longer vouches for the shell.
	/// <see cref="NetTillerException.DeviceStateImpact"/> is what a rejected line on the same platform would report, except
	/// that the refused line was never written, so it counts as no commit however it reads:
	/// <see cref="DeviceStateImpact.None"/> for the first line, otherwise what the driver says the device still holds of
	/// the lines before it (<see cref="DeviceStateImpact.Changed"/>, <see cref="DeviceStateImpact.None"/> after a discard
	/// that the device confirmed or a candidate that the session dropped with the mode,
	/// <see cref="DeviceStateImpact.Unknown"/> when the driver cannot tell). The text follows the impact (see
	/// <see cref="SessionWriteGates.Refusal"/>).</exception>
	private async ValueTask AdmitConfigLineAsync(IReadOnlyList<string> commands, int index, string startPrompt, ConfigOptions options, CancellationToken cancellationToken)
	{
		if (_options.WriteGate is not { } gate)
		{
			return;
		}

		if (await AskGateAsync(gate, [new GatedWrite { Kind = WriteKind.ConfigLine, Text = commands[index].TrimEnd() }], cancellationToken).ConfigureAwait(false) is not { } denial)
		{
			return;
		}

		RejectedSendCleanup cleanup = await CleanUpRejectedSendAsync(options, commitRefused: false, cancellationToken).ConfigureAwait(false);
		DeviceUnsupportedException refusal = Refused(denial, earlierLinesWritten: ConfigLinesSent > 0, ImpactAfterRefusedLine(commands, index, startPrompt, cleanup));
		if (cleanup.ShellAtPrompt)
		{
			throw ShellSafe(refusal);
		}

		// A refusal leaves the shell where it was, but not when the lines before it are still open and the session could not leave: the type alone would say that the shell is known.
		GiveUp(refusal);
		throw refusal;
	}

	// What the device holds after the last guard refused a line: the first line leaves it untouched, and for a later one the driver judges it as it does for a rejected line, from its candidate model and from what the cleanup did.
	// The gate was asked about a line of the send, and the line was never written, so the model is told that the line at the index was not: a refused line that reads like a commit committed nothing, and only the lines before it can
	// have made the lines before it live.
	private DeviceStateImpact ImpactAfterRefusedLine(IReadOnlyList<string> commands, int index, string startPrompt, RejectedSendCleanup cleanup)
	{
		if (ConfigLinesSent == 0)
		{
			return DeviceStateImpact.None;
		}

		RejectedSend refused = new(commands, index, cleanup.DiscardConfirmed, cleanup.DiscardFailed, cleanup.Cleanup) { StartPrompt = startPrompt, RejectedLineWritten = false };
		return _driver.RetainedLineCountAfterRejection(refused) switch
		{
			0 => DeviceStateImpact.None,
			null => DeviceStateImpact.Unknown,
			_ => DeviceStateImpact.Changed,
		};
	}

	private async ValueTask AdmitCoreAsync(ISessionWriteGate gate, GatedWrite[] writes, bool earlierCommandsRan, CancellationToken cancellationToken)
	{
		if (await AskGateAsync(gate, writes, cancellationToken).ConfigureAwait(false) is { } denial)
		{
			throw ShellSafe(Refused(denial, earlierLinesWritten: false, earlierCommandsRan: earlierCommandsRan));
		}
	}

	/// <summary>Asks the write gate.</summary>
	/// <param name="gate">The gate of the session.</param>
	/// <param name="writes">The pending writes.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate.</param>
	/// <returns>The denial, or <see langword="null"/> when the gate allowed the writes.</returns>
	private async ValueTask<CommandPolicyDecision?> AskGateAsync(ISessionWriteGate gate, GatedWrite[] writes, CancellationToken cancellationToken)
	{
		CommandPolicyDecision decision = await SessionWriteGates.AskAsync(gate, RequestOf(writes), cancellationToken).ConfigureAwait(false);
		return decision.Allowed ? null : decision;
	}

	// The question: what is about to be written, the platform, and the client call the session is serving, if there is one. A session with no operation (built by hand) asks with none: the gate decides what that means.
	private WriteGateRequest RequestOf(GatedWrite[] writes) => SessionWriteGates.RequestOf(writes, DeviceType, CurrentOperation);

	/// <summary>Lists, in the order the session writes them, everything a configuration send writes for its caller.</summary>
	/// <param name="commands">The configuration lines.</param>
	/// <param name="options">The options of the send.</param>
	/// <returns>The configuration-mode command the caller chose (when the send enters configuration mode with it), every
	/// line without the white space at its end, the commit when the send commits (text: its comment, and no detail: the
	/// options of a send hold a comment and a wait and nothing else of a commit), and the save when it saves. The commands
	/// of the engine are not listed.</returns>
	private static GatedWrite[] ConfigWritesOf(IReadOnlyList<string> commands, ConfigOptions options)
	{
		List<GatedWrite> writes = new(commands.Count + 3);
		if (options.EnterConfigMode && options.ConfigModeCommand is { Length: > 0 } modeCommand)
		{
			writes.Add(new GatedWrite { Kind = WriteKind.ConfigModeCommand, Text = modeCommand.TrimEnd() });
		}

		foreach (string command in commands)
		{
			writes.Add(new GatedWrite { Kind = WriteKind.ConfigLine, Text = command.TrimEnd() });
		}

		if (options.CommitAfter)
		{
			writes.Add(new GatedWrite { Kind = WriteKind.Commit, Text = options.CommitComment ?? string.Empty });
		}

		if (options.SaveAfter)
		{
			writes.Add(new GatedWrite { Kind = WriteKind.Save, Text = string.Empty });
		}

		return [.. writes];
	}

	// The single place that makes the exception of a refusal, so that whatever is recorded about a refusal is recorded for every entry alike: the reason code goes on the operation the session is serving, which is how the audit
	// records the call as denied even when a step of the product catches this exception. A session with no operation (built by hand) has nowhere to note it.
	// A refused command, after commands of the caller ran on the session (earlierCommandsRan), reports what those commands may have done; every other refusal reports what was written of its own send (earlierLinesWritten, impact).
	private DeviceUnsupportedException Refused(CommandPolicyDecision denial, bool earlierLinesWritten, DeviceStateImpact? impact = null, bool earlierCommandsRan = false)
	{
		CurrentOperation?.NoteDenial(denial.ReasonCode);
		return earlierCommandsRan ? SessionWriteGates.RefusalAfterEarlierCommands(denial) : SessionWriteGates.Refusal(denial, earlierLinesWritten, impact);
	}
}
