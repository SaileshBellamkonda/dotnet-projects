// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The rules that every question to an <see cref="ISessionWriteGate"/> follows, whether the gate is one that was registered, the composition of several, or one that the author of a session set by hand: it fails closed, and a
/// refusal is a <see cref="DeviceUnsupportedException"/> with fixed text.
/// </summary>
/// <remarks>
/// <para>
/// A gate that throws, or answers <see langword="null"/>, denies with the reason code <see cref="FAILED_CODE"/>, and what it threw is neither in the message nor chained, because it may quote the text of the write. The cancellation
/// of the caller is the exception: an <see cref="OperationCanceledException"/> that is thrown while the token of the caller is canceled is the caller's cancellation and is passed on; a gate that cancels itself while the caller
/// has not is a gate that failed, and denies. A fatal <see cref="OutOfMemoryException"/> is not caught.
/// </para>
/// <para>
/// The wait for a gate ends at the cancellation of the caller even when the gate ignores its token (see <see cref="AbandonableCalls"/>): a gate that hangs is abandoned, its late failure is read, and the caller is not held. A
/// gate that hangs while the caller does not cancel still holds the write unless the host asked for a time bound (<see cref="NetTillerOptions.GovernanceCallTimeout"/>): then a gate that has not answered at the bound denies with
/// <see cref="TIMED_OUT_CODE"/>, which is the same code as the one of a connection guard that ran out of time, and the
/// gate is abandoned like one that the caller stopped waiting for. The timer of the bound is armed immediately before
/// the gate is called, so a gate that blocks its calling thread cannot be abandoned while it blocks.
/// </para>
/// <para>
/// The message of a refusal holds the reason code and nothing else: never the text of a write, a pattern, a host or a device name. The code is part of the grammar of <see cref="ReasonCodes"/>, so it cannot carry free text.
/// </para>
/// </remarks>
internal static class SessionWriteGates
{
	/// <summary>The reason code of a gate that threw or answered nothing.</summary>
	internal const string FAILED_CODE = "gate.failed";

	/// <summary>The reason code of a gate that did not answer within the time bound; it is <see cref="ReasonCodes.TIMED_OUT_CODE"/>, the code of a guard that ran out of time as well.</summary>
	internal const string TIMED_OUT_CODE = ReasonCodes.TIMED_OUT_CODE;

	private static readonly CommandPolicyDecision _failed = CommandPolicyDecision.Deny(FAILED_CODE);

	private static readonly CommandPolicyDecision _timedOut = CommandPolicyDecision.Deny(TIMED_OUT_CODE);

	/// <summary>Asks a gate about the writes of a request, and turns a gate that fails into a denial.</summary>
	/// <param name="gate">The gate.</param>
	/// <param name="request">The writes and the operation.</param>
	/// <param name="cancellationToken">The token of the caller, which the gate observes.</param>
	/// <returns>A task that returns the decision of the gate, or a denial with <see cref="FAILED_CODE"/> when the gate threw or answered nothing.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="gate"/> or <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The caller canceled while the gate was asked.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. The wait ends at that cancellation even when the gate does not observe the token.</remarks>
	internal static ValueTask<CommandPolicyDecision> AskAsync(ISessionWriteGate gate, WriteGateRequest request, CancellationToken cancellationToken) => AskAsync(gate, request, bound: null, cancellationToken);

	/// <summary>Asks a gate about the writes of a request under a time bound, and turns a gate that fails, or does not answer in time, into a denial.</summary>
	/// <param name="gate">The gate.</param>
	/// <param name="request">The writes and the operation.</param>
	/// <param name="bound">The time bound, or <see langword="null"/> for none, which asks as <see cref="AskAsync(ISessionWriteGate, WriteGateRequest, CancellationToken)"/> does.</param>
	/// <param name="cancellationToken">The token of the caller, which the gate observes.</param>
	/// <returns>A task that returns the decision of the gate; a denial with <see cref="FAILED_CODE"/> when the gate threw or answered nothing; a denial with <see cref="TIMED_OUT_CODE"/> when it had not answered at the bound.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="gate"/> or <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The caller canceled while the gate was asked; the cancellation wins over the bound.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. The wait ends at that cancellation even when the gate does not observe the token.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a gate throws is a failure of the gate, which denies the write; its text may quote the write and is never passed on.")]
	internal static async ValueTask<CommandPolicyDecision> AskAsync(ISessionWriteGate gate, WriteGateRequest request, CallBound? bound, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(gate);
		ArgumentNullException.ThrowIfNull(request);

		try
		{
			if (bound is null)
			{
				return await AbandonableCalls.WaitAsync(gate.EvaluateAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false) ?? _failed;
			}

			// The delegate is static and the state is a tuple, so the question allocates no closure.
			(bool expired, CommandPolicyDecision? decision) = await AbandonableCalls.WaitAsync((gate, request), static (state, token) => state.gate.EvaluateAsync(state.request, token), bound, AbandonableCalls.GATE, cancellationToken).ConfigureAwait(false);
			return expired ? _timedOut : decision ?? _failed;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return _failed;
		}
	}

	/// <summary>Asks the gate about the writes of a call before anything is sent, and refuses the call when the gate does: the admission of a call whose writes are all known up front.</summary>
	/// <param name="operation">The context of the call, which keeps the reason code of a refusal for the audit.</param>
	/// <param name="gate">The write gate.</param>
	/// <param name="writes">The writes of the call.</param>
	/// <param name="cancellationToken">A token to cancel the question.</param>
	/// <returns>A task that ends when the gate has allowed the writes.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate refused.</exception>
	internal static async ValueTask AdmitAsync(DeviceOperationContext operation, ISessionWriteGate gate, GatedWrite[] writes, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(operation);

		CommandPolicyDecision decision = await AskAsync(gate, RequestOf(writes, operation.DeviceType, operation), cancellationToken).ConfigureAwait(false);
		if (!decision.Allowed)
		{
			operation.NoteDenial(decision.ReasonCode);
			throw Refusal(decision, earlierLinesWritten: false);
		}
	}

	/// <summary>Puts the time bound on the gate that the container hands over, whatever its shape.</summary>
	/// <param name="gate">The gate of the container: a composition of the registered gates (<see cref="CompositeSessionWriteGate"/>), a single registered gate as it is, or <see langword="null"/> when none was registered.</param>
	/// <param name="bound">The time bound of the credential domain, or <see langword="null"/> for none.</param>
	/// <returns><paramref name="gate"/> as it is when there is no gate or no bound, so that a domain without a bound pays
	/// nothing; a composition rebuilt with the bound; a single gate wrapped in a composition of one that carries it. The
	/// bound is put on each gate, not on the whole composition, so that every gate has the whole time.</returns>
	internal static ISessionWriteGate? Bound(ISessionWriteGate? gate, CallBound? bound) =>
		gate is null || bound is null
			? gate
			: gate is CompositeSessionWriteGate composite ? composite.WithBound(bound) : new CompositeSessionWriteGate([gate], bound);

	/// <summary>Tells whether the request of a file transfer may change a file of the device, and so is asked of the gate.</summary>
	/// <param name="request">The request.</param>
	/// <returns><see langword="false"/> for a download, which only reads the device; <see langword="true"/> for every other
	/// direction: an upload, which writes a file (with the move of a staged upload into place and the deletes that clean up
	/// an upload that did not complete), and any direction that is added later, which is asked until it is shown to only
	/// read the device.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	internal static bool IsMutation(FileTransferRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return request.Direction != FileTransferDirection.Get;
	}

	/// <summary>Creates the write that stands for the request of a file transfer.</summary>
	/// <param name="plan">The plan of the transfer, which holds the request and its remote path split into the file system and the path within it.</param>
	/// <returns>
	/// A write of the kind <see cref="WriteKind.FileTransfer"/> whose text is the direction of the transfer, one space and the path of the file: the file system of the plan joined to the path within it
	/// by the command set of the platform, so that a rule on a prefix such as the label of a file system sees a request that names its file system separately from the path. A plan that has no file system (the request and its remote path
	/// name none, and the default of the platform or the device decides) keeps the remote path as the caller gave it. Never the local path and never the content.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
	internal static GatedWrite WriteOf(FileTransferPlan plan)
	{
		ArgumentNullException.ThrowIfNull(plan);

		string path = plan.FileSystem is { } fileSystem ? plan.CommandSet.Join(fileSystem, plan.Path) : plan.Request.RemotePath;
		return new GatedWrite { Kind = WriteKind.FileTransfer, Text = $"{plan.Request.Direction} {path}" };
	}

	/// <summary>Creates the question that a gate is asked: the writes, the platform and the client call they belong to.</summary>
	/// <param name="writes">The pending writes; at least one.</param>
	/// <param name="deviceType">The registry key of the platform.</param>
	/// <param name="operation">The client call that is being served, or <see langword="null"/> when no client call is running, as for a session that was built by hand.</param>
	/// <returns>The request. <see cref="WriteGateRequest.Operation"/> is the context that the command policies see for <paramref name="operation"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="writes"/> or <paramref name="deviceType"/> is <see langword="null"/>.</exception>
	internal static WriteGateRequest RequestOf(GatedWrite[] writes, string deviceType, DeviceOperationContext? operation)
	{
		ArgumentNullException.ThrowIfNull(writes);
		ArgumentNullException.ThrowIfNull(deviceType);

		return new WriteGateRequest
		{
			Writes = Array.AsReadOnly(writes),
			DeviceType = deviceType,
			Operation = operation is null ? null : PolicyContext.From(operation),
		};
	}

	/// <summary>Creates the exception for a refused write.</summary>
	/// <param name="decision">The denial.</param>
	/// <param name="earlierLinesWritten">Whether lines of the same configuration send were already written when the write was refused.</param>
	/// <param name="impact">What the refusal left of the device, or <see langword="null"/> for the default:
	/// <see cref="DeviceStateImpact.None"/> when nothing of the send was written, otherwise
	/// <see cref="DeviceStateImpact.Unknown"/>, because lines that were written are not known to have been taken back. A
	/// session that cleaned up after a send that was stopped part of the way passes what it could tell.</param>
	/// <returns>
	/// The exception, not yet thrown. Its message is fixed text that holds the reason code of <paramref name="decision"/> and nothing else, and its <see cref="NetTillerException.DeviceStateImpact"/> is the impact, so that the layers above the session do not read a
	/// partly applied send as one that left the device untouched. The text follows what the impact says: when no line was written before the refused one it says that none of the text was written; when lines were written and
	/// the device is not left without them (<see cref="DeviceStateImpact.Changed"/> or
	/// <see cref="DeviceStateImpact.Unknown"/>) it says that the change may be partly applied; when lines were written and
	/// the impact is <see cref="DeviceStateImpact.None"/> (a discard that the device confirmed, or a candidate that the
	/// session dropped with the mode) it says that nothing of the send is applied.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	internal static DeviceUnsupportedException Refusal(CommandPolicyDecision decision, bool earlierLinesWritten, DeviceStateImpact? impact = null)
	{
		ArgumentNullException.ThrowIfNull(decision);

		DeviceStateImpact reported = impact ?? (earlierLinesWritten ? DeviceStateImpact.Unknown : DeviceStateImpact.None);
		string message = (earlierLinesWritten, reported) switch
		{
			(false, _) => $"The write was refused by the session write gate (reason code: {decision.ReasonCode}). None of its text was written to the device.",
			(true, DeviceStateImpact.None) => $"A configuration line was refused by the session write gate (reason code: {decision.ReasonCode}). The lines before it had been written to the device, but the cleanup of the send left the device without any of them, so nothing of this send is applied.",
			_ => $"A configuration line was refused by the session write gate (reason code: {decision.ReasonCode}). The lines before it had already been written to the device, so the change may be partly applied: read the device configuration before retrying it or rolling it back.",
		};

		return new DeviceUnsupportedException(message) { DeviceStateImpact = reported };
	}

	/// <summary>Creates the exception for a command that was refused after earlier commands of the caller had run on the same session.</summary>
	/// <param name="decision">The denial.</param>
	/// <returns>
	/// The exception, not yet thrown. Its message is fixed text that holds the reason code of <paramref name="decision"/> and nothing else, and says that the commands before it had already run. Its <see cref="NetTillerException.DeviceStateImpact"/> is
	/// <see cref="DeviceStateImpact.Unknown"/>: the refused command wrote nothing, but the engine cannot tell whether a command that ran changed the device, and a command is not known to leave it untouched.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	/// <remarks>The text names a batch for every caller alike: a client batch, a caller-defined operation and a session that a caller holds all get it, as the session cannot tell how the caller sequences its commands.</remarks>
	internal static DeviceUnsupportedException RefusalAfterEarlierCommands(CommandPolicyDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);

		return new DeviceUnsupportedException($"A command was refused by the session write gate (reason code: {decision.ReasonCode}). The commands before it in the same batch had already run on the device, so the device may have changed: read its state before repeating the batch.")
		{
			DeviceStateImpact = DeviceStateImpact.Unknown,
		};
	}
}
