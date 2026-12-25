// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Defence;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Asks the address policies of the application and the attempt guard about a connection, before any key exchange.</summary>
/// <remarks>
/// <para>
/// The lists of the settings are applied before, at the accept. A denial wins, and no answer, in time or at all, is one.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshServerAdmission(
	IReadOnlyList<ISshAddressPolicy> policies,
	ISshAttemptGuard guard,
	TimeSpan limit,
	TimeProvider time,
	ILogger logger)
{
	/// <summary>Says whether a connection goes on.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The policies and the guard are plug-ins, and no answer means no.")]
	public async Task<bool> AdmitsAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = new(limit, time);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

		try
		{
			// A plug-in that watches no token is left behind.
			Task<SshAttemptVerdict> asked = AskAsync(remoteEndPoint, either.Token);
			SshAttemptVerdict verdict = await asked.WaitAsync(either.Token).ConfigureAwait(false);

			if (verdict is { Allowed: true, Delay: var delay } && delay > TimeSpan.Zero)
			{
				await Task.Delay(delay, time, cancellationToken).ConfigureAwait(false);
			}

			return verdict.Allowed;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshServerLog.AdmissionFailed(logger, SshServerTelemetry.ErrorType(exception));

			return false;
		}
	}

	private async Task<SshAttemptVerdict> AskAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken)
	{
		foreach (ISshAddressPolicy policy in policies)
		{
			SshAuthorizationDecision decision = await policy.AuthorizeAsync(remoteEndPoint, cancellationToken).ConfigureAwait(false);

			// An approval is bound to a user, and there is none yet, so a policy that wants one refuses.
			if (decision is not (SshAuthorizationDecision.Abstain or SshAuthorizationDecision.Allow))
			{
				return default;
			}
		}

		return await guard.CheckAsync(new SshAuthenticationAttempt { RemoteEndPoint = remoteEndPoint }, cancellationToken).ConfigureAwait(false);
	}
}
