// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Hosting;

// The order in which a server judges what a client asks for: a drain, the key restrictions, the policies with their
// approval, the custom slot, and then what records the request or does it. Each stage says what it applies to, and only
// the custom slot is common to every request. A check that one path alone has stays on that path, ahead of the slot.
// Specification: none (GoldBull design).
internal static class SshServerRequestPipeline
{
	/// <summary>Whether a drain refuses an open: what starts a session, and nothing else. Nothing is recorded for it.</summary>
	/// <param name="server">The connection that asks.</param>
	/// <param name="channelType">The type of the channel.</param>
	/// <param name="session">Whether the channel is served as a session, whatever its type is named.</param>
	public static bool Drains(SshServerConnection server, string channelType, bool session) =>
		server.Draining && (session || channelType == SshChannelTypes.SESSION);

	/// <summary>Runs every stage over a request whose allowance is all that is left to record.</summary>
	public static async ValueTask<bool> AllowsAsync(
		SshServerConnection server,
		SshAuthorizationRequest request,
		ISshApprover approver,
		CancellationToken cancellationToken) =>
		await JudgesAsync(server, request, approver, cancellationToken).ConfigureAwait(false)
		&& await PassAsync(token => RecordAllowedAsync(server, request, token), cancellationToken).ConfigureAwait(false);

	/// <summary>Asks the key restrictions, the policies and the approver, and records a denial.</summary>
	public static async ValueTask<bool> JudgesAsync(
		SshServerConnection server,
		SshAuthorizationRequest request,
		ISshApprover approver,
		CancellationToken cancellationToken)
	{
		bool allowed = await server.Settings.Authorization.AllowsAsync(request, approver, cancellationToken).ConfigureAwait(false);

		if (!allowed)
		{
			_ = await server.Audit.DeniedAsync(request, cancellationToken).ConfigureAwait(false);
		}

		return allowed;
	}

	/// <summary>Judges a command that a key sets, which the policies alone are asked about, and records a denial.</summary>
	public static async ValueTask<bool> JudgesForcedCommandAsync(
		SshServerConnection server,
		SshAuthorizationRequest runs,
		ISshApprover approver,
		CancellationToken cancellationToken)
	{
		bool allowed = await server.Settings.Authorization.AllowsForcedCommandAsync(runs, approver, cancellationToken).ConfigureAwait(false);

		if (!allowed)
		{
			_ = await server.Audit.DeniedAsync(runs, cancellationToken).ConfigureAwait(false);
		}

		return allowed;
	}

	/// <summary>Judges one thing an attach asks for, and records a denial; a policy that fails leaves no event.</summary>
	/// <remarks>An approval that waits is given up when the attaching connection ends.</remarks>
	public static async ValueTask<SshSessionAttachDecision> JudgesAttachAsync(
		SshServerConnection attaching,
		ISshConnection connection,
		SshAuthorizationRequest asked,
		bool forced,
		CancellationToken cancellationToken)
	{
		SshSessionAttachDecision decision = await attaching.Settings.Authorization
			.JudgeAsync(asked, attaching.Approvals.While(connection.Closed), forced, cancellationToken)
			.ConfigureAwait(false);

		if (decision is SshSessionAttachDecision.Refused or SshSessionAttachDecision.NotApproved)
		{
			_ = await attaching.Audit.DeniedAsync(asked, cancellationToken).ConfigureAwait(false);
		}

		return decision;
	}

	/// <summary>Records an allowance where what is allowed leaves no event of its own.</summary>
	/// <returns><see langword="false"/> when it cannot be recorded, and so is not allowed.</returns>
	public static ValueTask<bool> RecordAllowedAsync(
		SshServerConnection server,
		SshAuthorizationRequest request,
		CancellationToken cancellationToken) =>
		HasEventOfItsOwn(request) ? ValueTask.FromResult(true) : server.Audit.AllowedAsync(request, cancellationToken);

	/// <summary>The custom slot, after every built-in judge and before what records or does the request. It is empty.</summary>
	/// <param name="next">What follows the slot.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	public static ValueTask<bool> PassAsync(Func<CancellationToken, ValueTask<bool>> next, CancellationToken cancellationToken) =>
		next(cancellationToken);

	/// <summary>The custom slot of a request that its caller records and does.</summary>
	public static ValueTask<bool> PassAsync(CancellationToken cancellationToken) =>
		PassAsync(static _ => ValueTask.FromResult(true), cancellationToken);

	// An accepted channel, a command, a shell and a subsystem are recorded as such where they start.
	private static bool HasEventOfItsOwn(SshAuthorizationRequest request) => request.Kind switch
	{
		SshAuthorizationKind.ChannelOpen => true,
		SshAuthorizationKind.ChannelRequest => request.ChannelType == SshChannelTypes.SESSION
			&& request.RequestName is SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL or SshSessionRequestNames.SUBSYSTEM,
		_ => false,
	};
}
