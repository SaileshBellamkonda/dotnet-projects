// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Protocol.Middleware;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Authentication;

// What a request that was judged is answered with, and what it counts against the limits.
// Specification: RFC 4252 sections 4, 5.1 and 7.
internal sealed partial class SshServerAuthentication
{
	private static readonly TimeSpan KeyUseLimit = TimeSpan.FromSeconds(5);

	private async Task<SshAuthenticatedUser?> PassAsync(
		Run run,
		SshAuthenticationRequest request,
		SshAuthenticationRequirement requirement,
		SshServerAuthenticationResult result,
		List<string> offered,
		CancellationToken cancellationToken)
	{
		// A method that comes twice in a sequence needs two credentials, which only a fingerprint can tell apart.
		bool again = result.KeyFingerprint is string key ? run.Fingerprints.Contains(key) : run.History.Contains(request.MethodName);
		string? userName = request.UserName is { Length: > 0 } named ? named : result.UserName;

		// A restriction that cannot be applied leaves the credential unusable.
		if (again || string.IsNullOrEmpty(userName) || !SshKeyRestrictions.Understood(result.KeyOptions)
			|| !SshKeyRestrictions.Admits(result.KeyOptions, run.RemoteEndPoint))
		{
			await RejectAsync(run, request, offered, cancellationToken, result).ConfigureAwait(false);

			return null;
		}

		// A method names the user itself where the request names none. What the user has to pass is then what that name
		// asks, and every method of the login has to name the same one.
		if (userName != request.UserName)
		{
			SshAuthenticationRequirement? own = (run.Named is null || run.Named == userName)
				? await OwnRequirementAsync(run, userName, cancellationToken).ConfigureAwait(false)
				: null;

			if (own is null || !own.Sequences.Any(sequence => Passed(sequence, run.History) is int passed
				&& passed < sequence.Count && sequence[passed] == request.MethodName))
			{
				await RejectAsync(run, request, offered, cancellationToken, result).ConfigureAwait(false);

				return null;
			}

			run.Named = userName;
			run.Requirement = requirement = own;
		}

		run.History.Add(request.MethodName);
		run.Options.AddRange(result.KeyOptions);

		if (result.KeyFingerprint is string fingerprint)
		{
			run.Fingerprints.Add(fingerprint);
		}

		if (result.PublicKey is { } used)
		{
			run.Keys.Add(used);
		}

		if (requirement.Sequences.Any(sequence => sequence.Count > 0 && Passed(sequence, run.History) == sequence.Count))
		{
			return await CompleteAsync(run, request, requirement, userName, result, cancellationToken).ConfigureAwait(false);
		}

		await RecordPassedAsync(run, request, userName, result, "partial", cancellationToken).ConfigureAwait(false);
		await RecordAsync(run, request, SshServerAuthenticationDecision.Accepted, cancellationToken).ConfigureAwait(false);
		// As late as a refusal at the earliest.
		await HoldAsync(run, request, cancellationToken).ConfigureAwait(false);
		await run.Conversation.SendAsync(SshAuthenticationMessages.Failure(Offered(run, requirement), partialSuccess: true), cancellationToken)
			.ConfigureAwait(false);

		return null;
	}

	// What a name that a method gave has to pass, or nothing when it may not log in.
	private async Task<SshAuthenticationRequirement?> OwnRequirementAsync(Run run, string userName, CancellationToken cancellationToken)
	{
		string name = (await FindAccountAsync(run, userName, cancellationToken).ConfigureAwait(false)).Account?.Name ?? userName;

		return await IsRefusedAsync(run, name, cancellationToken).ConfigureAwait(false) != false
			? null
			: await RequirementAsync(run, name, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends the success, unless the login is not authorized or the account is refused.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The authorization is a plug-in, and no answer means no.")]
	private async Task<SshAuthenticatedUser?> CompleteAsync(
		Run run,
		SshAuthenticationRequest request,
		SshAuthenticationRequirement requirement,
		string userName,
		SshServerAuthenticationResult? result,
		CancellationToken cancellationToken)
	{
		(SshAccount? account, bool lookupFailed) = await FindAccountAsync(run, userName, cancellationToken).ConfigureAwait(false);
		// The login carries the spelling of the system, not the client's.
		userName = account?.Name ?? userName;
		SshAuthenticatedUser user = new()
		{
			UserName = userName,
			Account = account,
			Methods = [.. run.History],
			KeyFingerprints = [.. run.Fingerprints],
			KeyOptions = [.. run.Options],
			RemoteEndPoint = run.RemoteEndPoint,
		};
		string? refusal = settings.Accounts is not null && account is null ? NoAccount(lookupFailed) : null;
		bool authorized = refusal is null;

		if (authorized && settings.AuthorizeLogin is { } authorize)
		{
			try
			{
				authorized = await BoundedAsync(run, token => authorize(user, run.Audit, token), cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!IsFatal(exception, cancellationToken))
			{
				Failed("login authorization", exception);
				authorized = false;
			}
		}

		// The custom slot: what the built-in checks allowed can still be refused, and then as they refuse.
		string? middleware = null;

		if (authorized && run.Binding.PassLogin is { } pass)
		{
			try
			{
				SshMiddlewareResult passed = await BoundedAsync(run, token => pass(user, token), cancellationToken).ConfigureAwait(false);
				authorized = passed.Outcome == SshMiddlewareOutcome.Allowed;
				middleware = passed.Middleware;
			}
			catch (Exception exception) when (!IsFatal(exception, cancellationToken))
			{
				Failed("login middleware", exception);
				authorized = false;
			}
		}

		// Last, since it opens the session of the account.
		if (authorized && settings.Accounts is not null)
		{
			refusal = await FindAccountRefusalAsync(run, user, cancellationToken).ConfigureAwait(false);
		}

		if (!authorized || refusal is not null)
		{
			await RecordRefusedAsync(run, user, refusal, middleware, cancellationToken).ConfigureAwait(false);

			// The answer is that of any failed request. For keyboard-interactive the failure delay passes here too, as the
			// method does for a wrong answer; with accounts the rejection below is also held to its minimum time.
			run.Reset();

			if (request.MethodName == INTERACTIVE)
			{
				await Task.Delay(settings.Options.InteractiveFailureDelay, settings.TimeProvider, cancellationToken).ConfigureAwait(false);
			}

			await RejectAsync(run, request, Offered(run, requirement), cancellationToken, result).ConfigureAwait(false);

			return null;
		}

		// Before the client learns of it, so that no login goes unrecorded.
		await RecordPassedAsync(run, request, userName, result, action: null, cancellationToken, user).ConfigureAwait(false);
		await RecordAsync(run, request, SshServerAuthenticationDecision.Accepted, cancellationToken).ConfigureAwait(false);
		run.Accepted?.Invoke(user);
		await run.Conversation.SendAsync(SshAuthenticationMessages.Success(), cancellationToken).ConfigureAwait(false);
		await RecordKeyUsesAsync(run, userName, cancellationToken).ConfigureAwait(false);

		return user;
	}

	// A login stands whether or not its keys could be noted, and one that hangs holds the connection only so long.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recorder is a plug-in, and a login does not depend on it.")]
	private async Task RecordKeyUsesAsync(Run run, string userName, CancellationToken cancellationToken)
	{
		if (settings.KeyUses is not { } uses)
		{
			return;
		}

		foreach (SshPublicKey key in run.Keys)
		{
			try
			{
				await uses.RecordAsync(userName, key, settings.TimeProvider.GetUtcNow(), cancellationToken)
					.AsTask()
					.WaitAsync(KeyUseLimit, settings.TimeProvider, cancellationToken)
					.ConfigureAwait(false);
			}
			catch (Exception exception) when (!IsFatal(exception, cancellationToken))
			{
				Failed("key use recorder", exception);
			}
		}
	}

	private async Task RejectAsync(
		Run run,
		SshAuthenticationRequest request,
		IReadOnlyList<string> offered,
		CancellationToken cancellationToken,
		SshServerAuthenticationResult? result = null)
	{
		await RecordAsync(run, request, SshServerAuthenticationDecision.Rejected, cancellationToken, result).ConfigureAwait(false);
		await HoldAsync(run, request, cancellationToken).ConfigureAwait(false);
		await run.Conversation.SendAsync(SshAuthenticationMessages.Failure(offered, partialSuccess: false), cancellationToken).ConfigureAwait(false);

		Count(run);

		// A refused query is a query all the same.
		if (IsQuery(request))
		{
			CountQuery(run);
		}
	}

	// The system holds back a wrong password, and nothing else. So with accounts every answer to a password or to
	// keyboard-interactive that is not a success waits out one time, whatever the cause.
	private async ValueTask HoldAsync(Run run, SshAuthenticationRequest request, CancellationToken cancellationToken)
	{
		if (settings.Accounts is null || settings.AccountPolicy is not { } policy || request.MethodName is not ("password" or INTERACTIVE))
		{
			return;
		}

		TimeSpan left = policy.MinimumRefusalTime - settings.TimeProvider.GetElapsedTime(run.Heard);

		if (left > TimeSpan.Zero)
		{
			await Task.Delay(left, settings.TimeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	private static bool IsQuery(SshAuthenticationRequest request) =>
		request.MethodName == "publickey" && !request.MethodFields.IsEmpty && request.MethodFields.Span[0] == 0;

	private static SshDisconnectedException AskedTooOften() =>
		new("The client asked too often.") { DisconnectReason = SshDisconnectReason.NoMoreAuthMethodsAvailable };

	private void CountQuery(Run run)
	{
		// Gaps AUT-G4, AUT-G16.
		if (++run.Queries >= settings.Limits.MaximumPublicKeyQueries)
		{
			throw AskedTooOften();
		}
	}

	private void Count(Run run)
	{
		// Gaps AUT-G4, AUT-G16.
		if (++run.Failures >= settings.Limits.MaximumAuthenticationAttempts)
		{
			throw new SshDisconnectedException("The client failed too often.") { DisconnectReason = SshDisconnectReason.NoMoreAuthMethodsAvailable };
		}
	}
}
