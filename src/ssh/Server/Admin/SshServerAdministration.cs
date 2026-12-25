// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>The administration of one server.</summary>
/// <remarks>
/// <para>
/// An action is asked of the authorizer, then recorded, then carried out. Whatever fails on the way refuses it.
/// </para>
/// <para>
/// Specification: RFC 4253 section 11.1.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The semaphore has no wait handle.")]
internal sealed class SshServerAdministration(
	SshServerAdministrationOptions options,
	ISshServerConnections connections,
	ISshServerSessionOutput output,
	ISshServerControl control,
	SshServerReconfiguration reconfiguration,
	ISshAdministrationAuthorizer? authorizer,
	ISshSessionWatchPolicy? watchPolicy,
	ISshAuditRecorder? audit,
	TimeProvider time) : ISshServerAdministration
{
	// One reload at a time, so that the last one recorded is the one in force.
	private readonly SemaphoreSlim _reloading = new(1);
	private int _watches;

	public async ValueTask<IReadOnlyList<SshServerConnectionInfo>> ListSessionsAsync(SshAdminPrincipal principal, CancellationToken cancellationToken = default)
	{
		await AuthorizeAsync(principal, SshAdministrationAction.List, session: null, target: null, cancellationToken).ConfigureAwait(false);
		await RecordOrRefuseAsync(principal, SshAdministrationAction.List, SshAdministrationAuditActions.LIST, target: null, cancellationToken)
			.ConfigureAwait(false);

		return connections.List();
	}

	public async ValueTask<ISshSessionWatch?> WatchAsync(SshAdminPrincipal principal, string connectionId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connectionId);
		SshServerConnectionInfo? session = Find(connectionId);
		await AuthorizeAsync(principal, SshAdministrationAction.Watch, session, connectionId, cancellationToken).ConfigureAwait(false);

		if (session is null)
		{
			_ = await RecordAsync(principal, SshAdministrationAuditActions.WATCH, SshAuditOutcome.Failure, connectionId, cancellationToken)
				.ConfigureAwait(false);

			return null;
		}

		SshSessionWatchDecision? decision = await DecideAsync(principal, session, cancellationToken).ConfigureAwait(false);

		if (decision?.Allowed != true)
		{
			throw await RefuseAsync(principal, SshAdministrationAction.Watch, connectionId, "The watch policy does not allow this watch.", cancellationToken)
				.ConfigureAwait(false);
		}

		if (Interlocked.Increment(ref _watches) > options.MaximumWatches)
		{
			_ = Interlocked.Decrement(ref _watches);

			throw await RefuseAsync(principal, SshAdministrationAction.Watch, connectionId, "Too many watches are running.", cancellationToken)
				.ConfigureAwait(false);
		}

		SshSessionWatch watch = new(connectionId, options.WatcherBufferSize, () => EndedAsync(principal, connectionId));
		bool started = false;

		try
		{
			await RecordOrRefuseAsync(principal, SshAdministrationAction.Watch, SshAdministrationAuditActions.WATCH, connectionId, cancellationToken)
				.ConfigureAwait(false);
			started = true;
			byte[] notice = decision.TellUser ? Encoding.UTF8.GetBytes(options.WatchNotice + "\r\n") : [];
			IDisposable? observation = output.Observe(connectionId, watch, notice);

			if (observation is null)
			{
				// The session ended meanwhile.
				await watch.DisposeAsync().ConfigureAwait(false);

				return null;
			}

			watch.Observes(observation);

			return watch;
		}
		finally
		{
			if (!started)
			{
				_ = Interlocked.Decrement(ref _watches);
			}
		}
	}

	public async ValueTask<bool> TerminateAsync(SshAdminPrincipal principal, string connectionId, string? description = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connectionId);
		SshServerConnectionInfo? session = Find(connectionId);
		await AuthorizeAsync(principal, SshAdministrationAction.Terminate, session, connectionId, cancellationToken).ConfigureAwait(false);

		if (session is null)
		{
			_ = await RecordAsync(principal, SshAdministrationAuditActions.TERMINATE, SshAuditOutcome.Failure, connectionId, cancellationToken)
				.ConfigureAwait(false);

			return false;
		}

		await RecordOrRefuseAsync(principal, SshAdministrationAction.Terminate, SshAdministrationAuditActions.TERMINATE, connectionId, cancellationToken)
			.ConfigureAwait(false);

		return await connections.DisconnectAsync(connectionId, SshDisconnectReason.ByApplication, description, cancellationToken)
			.ConfigureAwait(false);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever makes the new configuration fail, the old one stays.")]
	public async ValueTask ReloadAsync(SshAdminPrincipal principal, CancellationToken cancellationToken = default)
	{
		await AuthorizeAsync(principal, SshAdministrationAction.Reload, session: null, target: null, cancellationToken).ConfigureAwait(false);
		await _reloading.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			ISshPreparedConfiguration prepared;

			try
			{
				// The server takes the container over, also where it refuses it.
				prepared = await control.PrepareAsync(reconfiguration.Build(), cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				_ = await RecordAsync(principal, SshAdministrationAuditActions.RELOAD, SshAuditOutcome.Failure, target: null, cancellationToken)
					.ConfigureAwait(false);

				throw new SshServerReloadException("The configuration was not reloaded: " + exception.Message, exception);
			}

			await using (prepared.ConfigureAwait(false))
			{
				await RecordOrRefuseAsync(principal, SshAdministrationAction.Reload, SshAdministrationAuditActions.RELOAD, target: null, cancellationToken)
					.ConfigureAwait(false);

				// A drain or stop can begin after the check; the success that was recorded is then put right.
				if (!prepared.Apply())
				{
					_ = await RecordAsync(principal, SshAdministrationAuditActions.RELOAD, SshAuditOutcome.Failure, target: null, CancellationToken.None)
						.ConfigureAwait(false);

					throw new SshServerReloadException("The configuration was not reloaded: the server drains or stops.");
				}
			}
		}
		finally
		{
			_ = _reloading.Release();
		}
	}

	public async ValueTask DrainAsync(SshAdminPrincipal principal, CancellationToken cancellationToken = default)
	{
		await AuthorizeAsync(principal, SshAdministrationAction.Drain, session: null, target: null, cancellationToken).ConfigureAwait(false);
		await RecordOrRefuseAsync(principal, SshAdministrationAction.Drain, SshAdministrationAuditActions.DRAIN, target: null, cancellationToken)
			.ConfigureAwait(false);

		// The drain goes on when the caller stops waiting for it.
		await DrainToTheEndAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	private async Task DrainToTheEndAsync()
	{
		using CancellationTokenSource deadline = new(options.DrainTimeout, time);
		await control.DrainAsync(deadline.Token).ConfigureAwait(false);
	}

	private static string NameOf(SshAdministrationAction action) => action switch
	{
		SshAdministrationAction.List => SshAdministrationAuditActions.LIST,
		SshAdministrationAction.Watch => SshAdministrationAuditActions.WATCH,
		SshAdministrationAction.Terminate => SshAdministrationAuditActions.TERMINATE,
		SshAdministrationAction.Reload => SshAdministrationAuditActions.RELOAD,
		_ => SshAdministrationAuditActions.DRAIN,
	};

	private SshServerConnectionInfo? Find(string connectionId) =>
		connections.List().FirstOrDefault(session => session.ConnectionId == connectionId);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An authorizer is a plug-in; one that fails refuses.")]
	private async ValueTask AuthorizeAsync(
		SshAdminPrincipal principal,
		SshAdministrationAction action,
		SshServerConnectionInfo? session,
		string? target,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(principal);
		ArgumentException.ThrowIfNullOrWhiteSpace(principal.Name, nameof(principal));
		cancellationToken.ThrowIfCancellationRequested();
		bool allowed = false;

		if (authorizer is not null)
		{
			try
			{
				allowed = await authorizer.AuthorizeAsync(
					new SshAdministrationRequest { Principal = principal, Action = action, Session = session },
					cancellationToken).ConfigureAwait(false);
			}
			catch (Exception) when (!cancellationToken.IsCancellationRequested)
			{
				allowed = false;
			}
		}

		if (!allowed)
		{
			throw await RefuseAsync(principal, action, target, "The administrator is not authorized for this action.", cancellationToken)
				.ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A watch policy is a plug-in; one that fails refuses.")]
	private async ValueTask<SshSessionWatchDecision?> DecideAsync(SshAdminPrincipal principal, SshServerConnectionInfo session, CancellationToken cancellationToken)
	{
		if (watchPolicy is null)
		{
			return null;
		}

		try
		{
			return await watchPolicy.DecideAsync(principal, session, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			return null;
		}
	}

	private async ValueTask<SshAdministrationDeniedException> RefuseAsync(
		SshAdminPrincipal principal,
		SshAdministrationAction action,
		string? target,
		string message,
		CancellationToken cancellationToken)
	{
		_ = await RecordAsync(principal, NameOf(action), SshAuditOutcome.Denied, target, cancellationToken).ConfigureAwait(false);

		return new SshAdministrationDeniedException(message) { Principal = principal, Action = action };
	}

	private async ValueTask RecordOrRefuseAsync(
		SshAdminPrincipal principal,
		SshAdministrationAction action,
		string auditAction,
		string? target,
		CancellationToken cancellationToken)
	{
		if (!await RecordAsync(principal, auditAction, SshAuditOutcome.Success, target, cancellationToken).ConfigureAwait(false))
		{
			throw new SshAdministrationDeniedException("The action cannot be audited, so it is not carried out.") { Principal = principal, Action = action };
		}
	}

	// As elsewhere in the server, where nothing takes events each one counts as taken.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recorder is a plug-in; one that fails asks for a refusal.")]
	private async ValueTask<bool> RecordAsync(SshAdminPrincipal principal, string action, SshAuditOutcome outcome, string? target, CancellationToken cancellationToken)
	{
		if (audit is null)
		{
			return true;
		}

		try
		{
			return await audit.RecordAsync(
				new SshAuditEvent
				{
					Type = SshAuditEventTypes.ADMINISTRATION,
					Time = time.GetUtcNow(),
					Outcome = outcome,
					Action = action,
					Target = target,
					UserName = principal.Name,
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			return false;
		}
	}

	private async Task EndedAsync(SshAdminPrincipal principal, string connectionId)
	{
		_ = Interlocked.Decrement(ref _watches);
		_ = await RecordAsync(principal, SshAdministrationAuditActions.WATCH_END, SshAuditOutcome.Success, connectionId, CancellationToken.None)
			.ConfigureAwait(false);
	}
}
