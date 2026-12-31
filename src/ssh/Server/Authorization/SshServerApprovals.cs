// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Policy;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// The approver of a server behind what makes its answer count: the time limit, the refusal of an approval by the user
/// who asks, and the audit record. It accepts nothing that it cannot show was accepted by someone else in time.
/// </summary>
/// <remarks>
/// <para>
/// Each question goes to the approver, and no answer is kept, so an approval is for one request of one connection.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshServerApprovals(
	ISshApprover? approver,
	TimeSpan timeout,
	TimeProvider time,
	ISshAuditRecorder? audit,
	SshCommandRedaction redaction,
	ILogger logger) : ISshApprover
{
	private const string APPROVED = "approved";
	private const string REFUSED = "refused";
	private const string TIMED_OUT = "timeout";
	private const string CANCELLED = "cancelled";

	/// <summary>Gets or sets what holds the idle limit of the connection while an approval is pending.</summary>
	public Func<ISshIdleHold?>? Held { get; set; }

	public ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default) =>
		AskAsync(request, over: null, cancellationToken);

	/// <summary>Gets an approver whose answer counts only while <paramref name="open"/> has not completed.</summary>
	public ISshApprover While(Task open) => new Bounded(this, open);

	private async ValueTask<SshApproval> AskAsync(SshApprovalRequest request, Task? over, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		// Held only where the approver is really asked.
		bool asks = approver is not null && !cancellationToken.IsCancellationRequested && over is not { IsCompleted: true };
		using ISshIdleHold? pending = asks ? Held?.Invoke() : null;
		(string result, string? name) = await WaitAsync(request, over, cancellationToken).ConfigureAwait(false);
		bool recorded = await RecordAsync(request, result, name, cancellationToken).ConfigureAwait(false);

		if (result == APPROVED && recorded)
		{
			pending?.Allow();
		}

		return new SshApproval { Approved = result == APPROVED && recorded, Approver = name };
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An approver is a plug-in; one that fails denies.")]
	private async ValueTask<(string Result, string? Approver)> WaitAsync(SshApprovalRequest request, Task? over, CancellationToken cancellationToken)
	{
		if (approver is null)
		{
			return ("no-approver", null);
		}

		// Nobody is asked about a request that was already given up.
		if (cancellationToken.IsCancellationRequested || over is { IsCompleted: true })
		{
			return (CANCELLED, null);
		}

		using CancellationTokenSource limit = new(timeout, time);
		using CancellationTokenSource asking = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
		TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenRegistration stop = asking.Token.Register(() => stopped.TrySetResult());
		Task ended = over is null ? stopped.Task : Task.WhenAny(stopped.Task, over);

		try
		{
			// On a task of its own, so that one that blocks or ignores its token cannot outlast the time limit.
			Task<SshApproval> answer = Task.Run(() => approver.ApproveAsync(request, asking.Token).AsTask(), CancellationToken.None);
			_ = await Task.WhenAny(answer, ended).ConfigureAwait(false);

			// An answer that arrives once the time is up, or the request given up, does not count.
			if (asking.IsCancellationRequested || over is { IsCompleted: true })
			{
				// Tells the approver, which the close of a channel alone would not.
				await asking.CancelAsync().ConfigureAwait(false);
				_ = answer.ContinueWith(static left => _ = left.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

				return (limit.IsCancellationRequested ? TIMED_OUT : CANCELLED, null);
			}

			SshApproval approval = await answer.ConfigureAwait(false);
			string? name = approval.Approver;

			if (!approval.Approved)
			{
				return (REFUSED, name);
			}

			if (string.IsNullOrWhiteSpace(name))
			{
				return ("unnamed", null);
			}

			if (!string.Equals(name.Trim(), request.User.UserName.Trim(), StringComparison.OrdinalIgnoreCase))
			{
				return (APPROVED, name);
			}

			// One's own approval does not count, and the request stays held until its time is up.
			_ = await RecordAsync(request, "self", name, cancellationToken).ConfigureAwait(false);
			await ended.ConfigureAwait(false);

			return (limit.IsCancellationRequested ? TIMED_OUT : CANCELLED, null);
		}
		catch (Exception exception)
		{
			if (asking.IsCancellationRequested)
			{
				return (limit.IsCancellationRequested ? TIMED_OUT : CANCELLED, null);
			}

			SshServerLog.PluginFailed(logger, "approver", SshServerTelemetry.ErrorType(exception));

			return ("error", null);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recorder is a plug-in; one that fails asks for a refusal.")]
	private async ValueTask<bool> RecordAsync(SshApprovalRequest request, string result, string? name, CancellationToken cancellationToken)
	{
		if (audit is null)
		{
			return true;
		}

		(string asked, string? target) = Describe(request);
		Dictionary<string, string> properties = new(StringComparer.Ordinal) { ["result"] = result, ["request"] = asked };

		if (name is not null)
		{
			properties["approver"] = name;
		}

		SshAuditEvent decided = new()
		{
			Type = SshAuditEventTypes.POLICY_DECISION,
			Time = default,
			Outcome = result == APPROVED ? SshAuditOutcome.Success : SshAuditOutcome.Denied,
			UserName = request.User.UserName,
			Action = "approval",
			Target = target,
			Properties = properties,
		};

		try
		{
			// The record of a request that was given up is still to be taken.
			return await audit
				.RecordAsync(decided, cancellationToken.IsCancellationRequested ? CancellationToken.None : cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshServerLog.PluginFailed(logger, "audit recorder", SshServerTelemetry.ErrorType(exception));

			return false;
		}
	}

	// What was asked for, and of what, as the other events of the connection name them.
	private (string Request, string? Target) Describe(SshApprovalRequest request)
	{
		if (request.Authorization is { } held)
		{
			return held switch
			{
				{ Kind: SshAuthorizationKind.Login } => ("login", null),
				{ RequestName: null } => ("channel-open", held.ChannelType),
				_ => (held.RequestName, redaction.Target(held)),
			};
		}

		if (request.Path is { } path)
		{
			return (path.Operation.ToString(), path.Path);
		}

		SshForwardingContext forwarding = request.Forwarding!;

		return (
			forwarding.Operation == SshForwardingOperation.Listen ? "forward-listen" : "forward-connect",
			forwarding.Endpoint.Port is 0 ? forwarding.Endpoint.Address : $"{forwarding.Endpoint.Address}:{forwarding.Endpoint.Port}");
	}

	private sealed class Bounded(SshServerApprovals approvals, Task open) : ISshApprover
	{
		public ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default) =>
			approvals.AskAsync(request, open, cancellationToken);
	}
}
