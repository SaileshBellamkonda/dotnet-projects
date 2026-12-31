// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Sftp.Server.Middleware;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// Turns a path of the client into the one that is used, asks the path policies of the server about each use of it, and
/// records for the audit trail what is done to it and what was refused.
/// </summary>
/// <remarks>
/// <para>
/// The policies combine as authorization policies do: one that refuses, or fails, denies, and what none of them allows
/// is denied too. A use that a policy holds needs the approval of the server's approver besides, once for each use.
/// </para>
/// <para>
/// The middleware of the server over <see cref="SshSftpMiddlewareContext"/> are asked about a use the policies and the
/// approver allowed, before it is recorded. They can only refuse it.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 6.2.
/// </para>
/// </remarks>
internal sealed class SshSftpServerAccess(
	ISshSftpFileSystem files,
	IReadOnlyList<ISshPathPolicy> policies,
	SshAuthenticatedUser user,
	ISshConnection connection,
	ISshApprover approver,
	ISshAuditRecorder audit,
	ILogger logger)
{
	private const int LONGEST_PATH = 4096;

	// The property of a denial that names the middleware, as the server records it for its own requests.
	private const string MIDDLEWARE_PROPERTY = "middleware";

	public string UserName => user.UserName;

	/// <summary>Sets whether another process judges and records what is asked here, which then does neither.</summary>
	public bool JudgedElsewhere { private get; init; }

	/// <summary>Sets where the middleware of the connection are asked; <see langword="null"/> asks none.</summary>
	public ISshServerMiddlewareSlot? Middleware { private get; init; }

	/// <summary>Makes a path of the client absolute, and refuses one that no file system is to see.</summary>
	/// <exception cref="SshSftpException">Thrown when the path holds a null character or is too long.</exception>
	public string Absolute(string path)
	{
		string absolute = path.Length == 0 ? files.HomeDirectory
			: path[0] == '/' ? path
			: $"{files.HomeDirectory.TrimEnd('/')}/{path}";
		RefuseUnusable(absolute);

		return absolute;
	}

	/// <summary>Refuses a text no file system is to be given as a path.</summary>
	/// <exception cref="SshSftpException">
	/// Thrown when it holds a null character, which ends a name early for a system that is given it, or is too long.
	/// </exception>
	public static void RefuseUnusable(string path)
	{
		if (path.Contains('\0', StringComparison.Ordinal))
		{
			throw new SshSftpException("A path holds a null character.") { Status = SshSftpStatusCode.BadMessage };
		}

		if (path.Length > LONGEST_PATH)
		{
			throw new SshSftpException("The path is too long.") { Status = SshSftpStatusCode.InvalidFilename };
		}
	}

	/// <summary>Passes when the user may use a resolved path in a way, and the decision can be recorded.</summary>
	/// <exception cref="SshSftpException">Thrown with <see cref="SshSftpStatusCode.PermissionDenied"/> otherwise.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy that fails denies.")]
	public async ValueTask DemandAsync(string path, SshPathOperation operation, CancellationToken cancellationToken)
	{
		if (JudgedElsewhere)
		{
			return;
		}

		SshPathRequest asked = new() { User = user, Connection = connection, Path = path, Operation = operation };
		bool granted = false;
		bool held = false;

		foreach (ISshPathPolicy policy in policies)
		{
			SshAuthorizationDecision decision;

			try
			{
				decision = await policy.AuthorizeAsync(asked, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				SshSftpServerLog.PolicyFailed(logger, exception.GetType().Name);

				throw await RefusedAsync(path, operation, cancellationToken).ConfigureAwait(false);
			}

			if (decision is not (SshAuthorizationDecision.Abstain or SshAuthorizationDecision.Allow or SshAuthorizationDecision.RequireApproval))
			{
				throw await RefusedAsync(path, operation, cancellationToken).ConfigureAwait(false);
			}

			granted |= decision != SshAuthorizationDecision.Abstain;
			held |= decision == SshAuthorizationDecision.RequireApproval;
		}

		if (!granted
			|| (held && !(await approver.ApproveAsync(new SshApprovalRequest(asked), cancellationToken).ConfigureAwait(false)).Approved))
		{
			throw await RefusedAsync(path, operation, cancellationToken).ConfigureAwait(false);
		}

		await AllowAsync(path, operation, cancellationToken).ConfigureAwait(false);
	}

	// What follows the grant: the middleware, then the record of the decision.
	private async ValueTask AllowAsync(string path, SshPathOperation operation, CancellationToken cancellationToken = default)
	{
		bool refusedByMiddleware = false;

		ValueTask<bool> RecordAllowedAsync(CancellationToken cancellationToken = default) =>
			DecidedAsync(path, operation, SshAuditOutcome.Success, cancellationToken: cancellationToken);

		bool allowed = Middleware is { } middleware
			? await middleware.PassAsync(
				() => new SshSftpMiddlewareContext
				{
					ServerName = middleware.ServerName,
					RemoteEndPoint = middleware.RemoteEndPoint,
					LocalEndPoint = middleware.LocalEndPoint,
					Items = middleware.Items,
					User = user,
					Operation = operation,
					Path = path,
				},
				RecordAllowedAsync,
				async (name, token) =>
				{
					refusedByMiddleware = true;
					_ = await DecidedAsync(path, operation, SshAuditOutcome.Denied, name ?? string.Empty, token).ConfigureAwait(false);
				},
				cancellationToken).ConfigureAwait(false)
			: await RecordAllowedAsync(cancellationToken).ConfigureAwait(false);

		if (!allowed)
		{
			// A refusal of a middleware is recorded already.
			throw refusedByMiddleware ? Denied() : await RefusedAsync(path, operation, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Records what is about to be done to a path, once it was allowed.</summary>
	/// <param name="action">What is done, such as <c>remove</c>.</param>
	/// <param name="path">The resolved path it is done to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="other">Where to, for what has a second path.</param>
	/// <exception cref="SshSftpException">Thrown when the event cannot be taken; the operation is then not carried out.</exception>
	public async ValueTask RecordAsync(string action, string path, CancellationToken cancellationToken, string? other = null)
	{
		if (JudgedElsewhere)
		{
			return;
		}

		SshAuditEvent done = new()
		{
			Type = SshAuditEventTypes.FILE_OPERATION,
			Time = default,
			Outcome = SshAuditOutcome.Success,
			Action = action,
			Target = path,
		};

		if (other is not null)
		{
			done = done with { Properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["to"] = other } };
		}

		if (!await audit.RecordAsync(done, cancellationToken).ConfigureAwait(false))
		{
			throw new SshSftpException("The operation could not be recorded.") { Status = SshSftpStatusCode.Failure };
		}
	}

	private async ValueTask<SshSftpException> RefusedAsync(string path, SshPathOperation operation, CancellationToken cancellationToken)
	{
		_ = await DecidedAsync(path, operation, SshAuditOutcome.Denied, cancellationToken: cancellationToken).ConfigureAwait(false);

		return Denied();
	}

	private ValueTask<bool> DecidedAsync(
		string path,
		SshPathOperation operation,
		SshAuditOutcome outcome,
		string? middleware = null,
		CancellationToken cancellationToken = default)
	{
		SshAuditEvent decided = new()
		{
			Type = SshAuditEventTypes.POLICY_DECISION,
			Time = default,
			Outcome = outcome,
			Action = operation.ToString(),
			Target = path,
		};

		if (middleware is not null)
		{
			decided = decided with { Properties = new Dictionary<string, string>(StringComparer.Ordinal) { [MIDDLEWARE_PROPERTY] = middleware } };
		}

		return audit.RecordAsync(decided, cancellationToken);
	}

	public static SshSftpException Denied() => new("Permission denied.") { Status = SshSftpStatusCode.PermissionDenied };
}
