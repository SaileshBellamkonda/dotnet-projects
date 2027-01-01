// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Authentication;

// What is told of an attempt: to the guard that counts it, to telemetry, to the audit trail and, for a plug-in that
// fails, to the log.
// Specification: RFC 4252 section 5.
internal sealed partial class SshServerAuthentication
{
	// What one event takes of the properties of a method; SshServerAuthenticationResult.AuditProperties states these.
	private const int AUDIT_PROPERTIES = 16;
	private const int AUDIT_NAME_LENGTH = 64;
	private const int AUDIT_VALUE_LENGTH = 512;
	private const string CUT_MARK = "...";

	// The names of the properties that the server itself puts on its events.
	internal const string REASON = "reason";
	private const string USER_ID = "uid";
	private const string LOGIN_TYPE = "login-type";

	/// <summary>Asks the guard before an attempt, and holds the attempt back as long as it says.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The guard is a plug-in, and no answer means no.")]
	private async Task GuardAsync(Run run, SshAuthenticationRequest request, CancellationToken cancellationToken)
	{
		if (settings.Guard is not ISshAttemptGuard guard)
		{
			return;
		}

		SshAttemptVerdict verdict;

		try
		{
			verdict = await BoundedAsync(run, token => guard.CheckAsync(run.Attempt(request), token), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!IsFatal(exception, cancellationToken))
		{
			Failed("attempt guard", exception);
			verdict = default;
		}

		if (!verdict.Allowed)
		{
			if (run.Audit is { } audit)
			{
				_ = await audit
					.RecordAsync(Event(SshAuditEventTypes.LOCKOUT, SshAuditOutcome.Denied, request.UserName, request.MethodName), cancellationToken)
					.ConfigureAwait(false);
			}

			throw new SshDisconnectedException("No further attempt is taken.") { DisconnectReason = SshDisconnectReason.HostNotAllowedToConnect };
		}

		if (verdict.Delay > TimeSpan.Zero)
		{
			if (run.Audit is { } trail)
			{
				// The attempt goes on, only later, so nothing is refused for want of this event.
				_ = await trail
					.RecordAsync(
						Event(SshAuditEventTypes.LOCKOUT, SshAuditOutcome.Success, request.UserName, request.MethodName) with { Action = "delay" },
						cancellationToken)
					.ConfigureAwait(false);
			}

			await Task.Delay(verdict.Delay, settings.TimeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The guard is a plug-in; the answer to the request does not depend on it.")]
	private async Task RecordAsync(
		Run run,
		SshAuthenticationRequest request,
		SshServerAuthenticationDecision outcome,
		CancellationToken cancellationToken,
		SshServerAuthenticationResult? result = null)
	{
		SshServerTelemetry.CountAuthentication(request.MethodName, settings.Methods.Select(static method => method.Name), outcome);

		// A request for the list of methods tries no credential. A success is recorded before the client is told of it.
		if (outcome == SshServerAuthenticationDecision.Rejected && request.MethodName != NONE && run.Audit is { } audit)
		{
			// Nothing is refused for want of this event: the request fails as it is.
			SshAuditEvent failed = Attempted(request, SshAuditOutcome.Failure, request.UserName, result);

			if (!failed.Properties.ContainsKey(REASON) && NameRefusal(run) is { } reason)
			{
				failed = With(failed, (REASON, reason));
			}

			_ = await audit.RecordAsync(failed, cancellationToken).ConfigureAwait(false);
		}

		// A request for the list of methods tries no credential.
		if (settings.Guard is not ISshAttemptGuard guard || request.MethodName == NONE)
		{
			return;
		}

		try
		{
			await BoundedAsync(run, token => guard.RecordAsync(run.Attempt(request), outcome, token), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!IsFatal(exception, cancellationToken))
		{
			// The attempt is not counted; what the client is told does not change.
			Failed("attempt guard", exception);
		}
	}

	// What refuses a name whatever it offers.
	private string? NameRefusal(Run run)
	{
		if (settings.Accounts is not null && run.LookedUp && run.Account is null)
		{
			return NoAccount(run.LookupFailed);
		}

		if (run.Refused is not true)
		{
			return null;
		}

		return run.RefusalUnchecked
			? "Whether the name is that of an administrator could not be checked."
			: "The name is that of an administrator, which does not log in.";
	}

	private static string NoAccount(bool lookupFailed) =>
		lookupFailed ? "The account could not be looked up." : "There is no account of the name.";

	// What the server says replaces what a method said under the same name.
	private static SshAuditEvent With(SshAuditEvent auditEvent, params ReadOnlySpan<(string Name, string Value)> properties)
	{
		Dictionary<string, string> all = new(auditEvent.Properties, StringComparer.Ordinal);

		foreach ((string name, string value) in properties)
		{
			all[name] = value;
		}

		return auditEvent with { Properties = all };
	}

	// Of the session of an account: whose it is, and whether PAM took a password or only checked the account.
	private static SshAuditEvent OfAccount(SshAuditEvent auditEvent, SshAuthenticatedUser? user) => user?.Account is { } account
		? With(auditEvent, (USER_ID, account.Id), (LOGIN_TYPE, user.Methods.Contains("password") ? "password" : "account-only"))
		: auditEvent;

	// A credential that passed is recorded before the client learns of it; where that cannot be done, it does not.
	private static async ValueTask RecordPassedAsync(
		Run run,
		SshAuthenticationRequest request,
		string userName,
		SshServerAuthenticationResult? result,
		string? action,
		CancellationToken cancellationToken,
		SshAuthenticatedUser? session = null)
	{
		if (run.Audit is { } audit
			&& !await audit.RecordAsync(
					OfAccount(Attempted(request, SshAuditOutcome.Success, userName, result) with { Action = action }, session),
					cancellationToken)
				.ConfigureAwait(false))
		{
			throw new SshDisconnectedException("The login could not be recorded.") { DisconnectReason = SshDisconnectReason.ByApplication };
		}
	}

	private static async ValueTask RecordRefusedAsync(
		Run run,
		SshAuthenticatedUser user,
		string? reason,
		string? middleware,
		CancellationToken cancellationToken)
	{
		if (run.Audit is { } audit)
		{
			SshAuditEvent refused = OfAccount(
				Event(SshAuditEventTypes.POLICY_DECISION, SshAuditOutcome.Denied, user.UserName, method: null) with { Action = "login" },
				user);

			if (reason is not null)
			{
				refused = With(refused, (REASON, reason));
			}

			if (middleware is not null)
			{
				refused = With(refused, (SshServerRequestPipeline.MIDDLEWARE_PROPERTY, middleware));
			}

			_ = await audit.RecordAsync(refused, cancellationToken).ConfigureAwait(false);
		}
	}

	private static SshAuditEvent Attempted(
		SshAuthenticationRequest request,
		SshAuditOutcome outcome,
		string? userName,
		SshServerAuthenticationResult? result)
	{
		SshAuditEvent attempted = Event(SshAuditEventTypes.AUTHENTICATION, outcome, userName, request.MethodName);

		return result is null
			? attempted
			: attempted with { KeyFingerprint = result.KeyFingerprint, Properties = Bounded(result.AuditProperties) };
	}

	// A method and its plug-ins put text of the peer in here, so one event cannot be made to hold a packet's worth.
	private static Dictionary<string, string> Bounded(IReadOnlyDictionary<string, string> properties) => properties
		.Where(static property => property.Key.Length <= AUDIT_NAME_LENGTH && property.Value is not null)
		.OrderBy(static property => property.Key, StringComparer.Ordinal)
		.Take(AUDIT_PROPERTIES)
		.ToDictionary(static property => property.Key, static property => Cut(property.Value), StringComparer.Ordinal);

	private static string Cut(string value)
	{
		if (value.Length <= AUDIT_VALUE_LENGTH)
		{
			return value;
		}

		// A character of two units is not split.
		int kept = AUDIT_VALUE_LENGTH - CUT_MARK.Length;
		kept -= char.IsHighSurrogate(value[kept - 1]) ? 1 : 0;

		return string.Concat(value.AsSpan(0, kept), CUT_MARK);
	}

	// The time and the connection are filled in by what takes the event.
	private static SshAuditEvent Event(string type, SshAuditOutcome outcome, string? userName, string? method) => new()
	{
		Type = type,
		Time = default,
		Outcome = outcome,
		UserName = userName,
		Method = method,
	};

	private void Failed(string plugin, Exception exception) =>
		SshServerLog.PluginFailed(settings.Logger, plugin, SshServerTelemetry.ErrorType(exception));
}
