// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// The <c>ssh-userauth</c> service of one server connection: it reads the client's requests, runs the method each one
/// names, keeps count and says who logged in.
/// </summary>
/// <remarks>
/// <para>
/// The methods are the public contracts, so that a method of a consumer runs as a built-in one does. Every call into a
/// plug-in is left when the connection ends or the authentication takes too long; one that throws fails the request,
/// except that an <see cref="SshException"/> with a disconnect reason ends the connection with that reason.
/// </para>
/// <para>
/// Unless the settings allow it, an administrator does not log in, by any method. No method runs for such a name, so
/// the answer and the time it takes do not depend on the credential, and no password is changed for it.
/// </para>
/// <para>
/// Requests are answered in the order they arrive. A new request abandons the running one only where that one waits for
/// a message of the client. What the client sends behind a request that succeeds stays on the transport.
/// </para>
/// <para>
/// An instance holds no state of a connection and can serve all of them.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 4 to 6; RFC 4253 section 10.
/// </para>
/// </remarks>
internal sealed partial class SshServerAuthentication(SshServerAuthenticationSettings settings)
{
	private const string AUTHENTICATION_SERVICE = "ssh-userauth";
	private const string CONNECTION_SERVICE = "ssh-connection";
	private const string NONE = "none";
	private const string INTERACTIVE = "keyboard-interactive";

	// Answers other than to a public key query, such as asking for another password.
	private const int MAXIMUM_OTHER_ANSWERS = 10;

	/// <summary>Begins the login of one connection to an account.</summary>
	/// <returns>The login, which the caller disposes of, or <see langword="null"/> for a server without accounts.</returns>
	public ISshAccountLogin? BeginAccountLogin() => settings.Accounts is null ? null : settings.AccountPolicy?.BeginLogin();

	/// <summary>Accepts the service request of the client and authenticates it.</summary>
	/// <param name="transport">The server side of a connection that nothing has been read from yet.</param>
	/// <param name="remoteEndPoint">The address of the client, or <see langword="null"/> when the carrier has none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the user that logged in.</returns>
	/// <exception cref="SshException">
	/// Thrown when nobody logged in: the client broke the protocol, failed too often or took too long, or the connection
	/// ended. The connection is disconnected.
	/// </exception>
	public Task<SshAuthenticatedUser> RunAsync(SshTransport transport, EndPoint? remoteEndPoint, CancellationToken cancellationToken = default) =>
		RunAsync(transport, remoteEndPoint, accepted: null, audit: null, cancellationToken);

	/// <summary>
	/// Does what <see cref="RunAsync(SshTransport, EndPoint?, CancellationToken)"/> does, tells of the user before the
	/// client is told of its success, and records each attempt. A login that cannot be recorded ends the connection.
	/// </summary>
	/// <param name="transport">The server side of a connection that nothing has been read from yet.</param>
	/// <param name="remoteEndPoint">The address of the client, or <see langword="null"/> when the carrier has none.</param>
	/// <param name="accepted">What to tell, which has to return at once.</param>
	/// <param name="audit">What takes the audit events of the connection, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the user that logged in.</returns>
	public Task<SshAuthenticatedUser> RunAsync(
		SshTransport transport,
		EndPoint? remoteEndPoint,
		Action<SshAuthenticatedUser>? accepted,
		ISshAuditRecorder? audit,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(transport);

		return RunAsync(
			new SshTransportConversation(transport),
			new SshAuthenticationBinding(
				remoteEndPoint,
				transport.Registry,
				() => transport.Protection,
				transport.SessionId,
				transport.KeyExchangeState),
			accepted,
			audit,
			cancellationToken);
	}

	/// <summary>Does the same for an authority, which decides itself what the authentication is bound to.</summary>
	/// <param name="conversation">What the protocol side reads and writes.</param>
	/// <param name="binding">The session identifier, the address and what else of the connection counts.</param>
	/// <param name="accepted">What to tell, which has to return at once.</param>
	/// <param name="audit">What takes the audit events of the connection, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the user that logged in.</returns>
	public async Task<SshAuthenticatedUser> RunAsync(
		ISshAuthorityConversation conversation,
		SshAuthenticationBinding binding,
		Action<SshAuthenticatedUser>? accepted,
		ISshAuditRecorder? audit,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(conversation);
		// Gap AUT-G16.
		using CancellationTokenSource timeout = new(settings.Limits.AuthenticationTimeout, settings.TimeProvider);
		using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

		try
		{
			Run run = new(conversation, binding, accepted, audit);

			return await AuthenticateAsync(run, ending.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			await conversation.DisconnectAsync(SshDisconnectReason.ByApplication, "Authentication took too long.", CancellationToken.None)
				.ConfigureAwait(false);

			throw new SshDisconnectedException("The client did not authenticate in time.") { DisconnectReason = SshDisconnectReason.ByApplication };
		}
		catch (SshException exception) when (exception.DisconnectReason is SshDisconnectReason reason && !conversation.Closed.IsCompleted)
		{
			await conversation.DisconnectAsync(reason, cancellationToken: CancellationToken.None).ConfigureAwait(false);

			throw;
		}
	}

	private static SshException Violation(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	/// <summary>Says whether a failure of a plug-in ends the connection, or the request alone.</summary>
	private static bool IsFatal(Exception exception, CancellationToken cancellationToken) =>
		exception is SshDisconnectedException or SshException { DisconnectReason: not null }
		|| (exception is OperationCanceledException && cancellationToken.IsCancellationRequested);

	/// <summary>Waits for a call into a plug-in no longer than the connection and the authentication last.</summary>
	private static async Task<T> BoundedAsync<T>(Run run, Func<CancellationToken, ValueTask<T>> call, CancellationToken cancellationToken)
	{
		using CancellationTokenSource own = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task<T> task = call(own.Token).AsTask();

		try
		{
			await Task.WhenAny(task, run.Conversation.Closed).WaitAsync(cancellationToken).ConfigureAwait(false);

			return task.IsCompleted
				? await task.ConfigureAwait(false)
				: throw new SshDisconnectedException("The connection ended during authentication.");
		}
		finally
		{
			// A call that is left is told to stop, and its failure is observed here since nothing awaits it.
			if (!task.IsCompleted)
			{
				await own.CancelAsync().ConfigureAwait(false);
				_ = task.ContinueWith(static left => _ = left.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
			}
		}
	}

	private static Task<bool> BoundedAsync(Run run, Func<CancellationToken, ValueTask> call, CancellationToken cancellationToken) =>
		BoundedAsync(run, token => CompletedAsync(call(token)), cancellationToken);

	private static async ValueTask<bool> CompletedAsync(ValueTask call)
	{
		await call.ConfigureAwait(false);

		return true;
	}

	private static void Zero(ReadOnlyMemory<byte> secret)
	{
		if (MemoryMarshal.TryGetArray(secret, out ArraySegment<byte> segment))
		{
			CryptographicOperations.ZeroMemory(segment);
		}
	}

	/// <summary>Gets how many methods of a sequence were passed, in its order.</summary>
	private static int Passed(IReadOnlyList<string> sequence, List<string> history)
	{
		int passed = 0;

		foreach (string method in history)
		{
			if (passed < sequence.Count && sequence[passed] == method)
			{
				passed++;
			}
		}

		return passed;
	}

	private async Task<SshAuthenticatedUser> AuthenticateAsync(Run run, CancellationToken cancellationToken)
	{
		if (await run.Conversation.AcceptServiceAsync(cancellationToken).ConfigureAwait(false) != AUTHENTICATION_SERVICE)
		{
			throw new SshDisconnectedException("Only the authentication service can start before authentication.")
			{
				DisconnectReason = SshDisconnectReason.ServiceNotAvailable,
			};
		}

		if (settings.Options.Banner is { Length: > 0 } banner)
		{
			await run.Conversation.SendAsync(SshAuthenticationMessages.Banner(banner), cancellationToken).ConfigureAwait(false);
		}

		try
		{
			while (true)
			{
				SshMessage message = run.Next ?? await run.Conversation.ReceiveAsync(cancellationToken).ConfigureAwait(false);
				run.Next = null;

				// Numbers from 60 belong to a running method, and from 80 to the time after authentication.
				// Gap AUT-G17.
				if (message.Number != SshMessageNumbers.USERAUTH_REQUEST)
				{
					throw Violation($"Message {message.Number} came before authentication.");
				}

				try
				{
					SshAuthenticatedUser? user = await HandleAsync(run, SshAuthenticationMessages.ParseRequest(message), cancellationToken)
						.ConfigureAwait(false);

					if (user is not null)
					{
						return user;
					}
				}
				finally
				{
					Zero(message.Body);
				}
			}
		}
		finally
		{
			// A request that abandoned another one can be left unhandled when the connection ends.
			if (run.Next is SshMessage left)
			{
				Zero(left.Body);
			}
		}
	}

	/// <summary>Answers one request and returns the user when it completed the authentication.</summary>
	private async Task<SshAuthenticatedUser?> HandleAsync(Run run, SshAuthenticationRequest request, CancellationToken cancellationToken)
	{
		run.Name(request);
		run.Heard = settings.TimeProvider.GetTimestamp();

		// Such a request is refused without a lookup.
		if (request.UserName is null || request.ServiceName != CONNECTION_SERVICE)
		{
			await RejectAsync(run, request, [.. settings.Methods.Where(method => Protects(run, method)).Select(static method => method.Name)], cancellationToken)
				.ConfigureAwait(false);

			return null;
		}

		// What the server decides about the name, it decides about the account, however the client spells it. The methods
		// get the name as it was sent, which a signature covers.
		if (!run.LookedUp)
		{
			(run.Account, run.LookupFailed) = await FindAccountAsync(run, request.UserName, cancellationToken).ConfigureAwait(false);
			run.LookedUp = true;
		}

		string name = run.Account?.Name ?? request.UserName;
		SshAuthenticationRequirement requirement = run.Requirement ??= await RequirementAsync(run, name, cancellationToken)
			.ConfigureAwait(false);

		// Looked up for every name before its first method, whatever the client then sends.
		if (run.Refused is null)
		{
			bool? administrator = await IsRefusedAsync(run, name, cancellationToken).ConfigureAwait(false);
			run.Refused = administrator ?? true;
			run.RefusalUnchecked = administrator is null;
		}

		bool refused = run.Refused.Value;

		// After a partial success "none" would skip the rest of a sequence.
		bool admitsNone = request.MethodName == NONE && requirement.AllowsNone && run.History.Count == 0 && Allows(run, NONE);

		// An account of the operating system is never entered without proof, whatever the policy of the application says.
		if (admitsNone && settings.Accounts is not null)
		{
			SshServerLog.NoneRefusedForAccounts(settings.Logger);
			admitsNone = false;
		}

		// The guard is asked about "none" only where it can log the user in. A refused one still counts as a failed request.
		if (request.MethodName != NONE || admitsNone)
		{
			await GuardAsync(run, request, cancellationToken).ConfigureAwait(false);
		}

		if (admitsNone && !refused)
		{
			return await CompleteAsync(run, request, requirement, request.UserName, result: null, cancellationToken).ConfigureAwait(false);
		}

		List<string> offered = Offered(run, requirement);
		ISshServerAuthenticationMethod? method = !refused && offered.Contains(request.MethodName)
			? settings.Methods.First(candidate => candidate.Name == request.MethodName)
			: null;

		// Gap AUT-G14.
		if (method is null)
		{
			await RejectAsync(run, request, offered, cancellationToken).ConfigureAwait(false);

			return null;
		}

		// After the guard, so that what it holds back does not count towards the time of a refusal.
		run.Heard = settings.TimeProvider.GetTimestamp();
		SshServerAuthenticationResult? result = await RunMethodAsync(run, method, request, cancellationToken).ConfigureAwait(false);

		if (result is null)
		{
			// The client went on to another request: this one gets no answer. It counts all the same, so that a method
			// that tells something between its messages cannot be asked without end.
			await RecordAsync(run, request, SshServerAuthenticationDecision.Rejected, cancellationToken).ConfigureAwait(false);
			Count(run);

			return null;
		}

		switch (result.Decision)
		{
			case SshServerAuthenticationDecision.Answered:
				await RecordAsync(run, request, SshServerAuthenticationDecision.Answered, cancellationToken).ConfigureAwait(false);

				// An answered request costs no attempt, so these have limits of their own.
				if (IsQuery(request))
				{
					CountQuery(run);
				}
				else if (++run.Answered >= MAXIMUM_OTHER_ANSWERS)
				{
					throw AskedTooOften();
				}

				return null;

			case SshServerAuthenticationDecision.Accepted:
				return await PassAsync(run, request, requirement, result, offered, cancellationToken).ConfigureAwait(false);

			default:
				await RejectAsync(run, request, offered, cancellationToken, result).ConfigureAwait(false);

				return null;
		}
	}

	private static bool Protects(Run run, ISshServerAuthenticationMethod method) =>
		(run.Binding.Protection() & method.RequiredProtection) == method.RequiredProtection && Allows(run, method.Name)
		&& method.IsAvailable(run.Binding.KeyExchangeState);

	private static bool Allows(Run run, string method) => run.Binding.Registry.Restriction?.AllowsAuthenticationMethod(method) ?? true;

	/// <summary>Gets the methods that can go on: the next one of each sequence that the server has and may run here.</summary>
	private List<string> Offered(Run run, SshAuthenticationRequirement requirement)
	{
		List<string> offered = [];

		foreach (IReadOnlyList<string> sequence in requirement.Sequences)
		{
			int passed = Passed(sequence, run.History);

			if (passed < sequence.Count && !offered.Contains(sequence[passed])
				&& settings.Methods.Any(method => method.Name == sequence[passed] && Protects(run, method)))
			{
				offered.Add(sequence[passed]);
			}
		}

		return offered;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The policy is a plug-in, and no answer means no.")]
	private async Task<SshAuthenticationRequirement> RequirementAsync(Run run, string userName, CancellationToken cancellationToken)
	{
		if (settings.Policy is not ISshAuthenticationPolicy policy)
		{
			return new SshAuthenticationRequirement { Sequences = [.. settings.Methods.Select(static method => (IReadOnlyList<string>)[method.Name])] };
		}

		try
		{
			return await BoundedAsync(run, token => policy.GetRequirementAsync(userName, run.RemoteEndPoint, token), cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Exception exception) when (!IsFatal(exception, cancellationToken))
		{
			Failed("authentication policy", exception);

			return new SshAuthenticationRequirement();
		}
	}

	/// <summary>Resolves a name of a server with operating system accounts; a failure finds no account.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A name that cannot be looked up has no account.")]
	private async Task<(SshAccount? Account, bool Failed)> FindAccountAsync(Run run, string userName, CancellationToken cancellationToken)
	{
		if (settings.Accounts is not ISshAccountProvider accounts)
		{
			return (null, false);
		}

		try
		{
			return (await BoundedAsync(run, token => accounts.FindAsync(userName, token), cancellationToken).ConfigureAwait(false), false);
		}
		catch (Exception exception) when (!IsFatal(exception, cancellationToken))
		{
			Failed("account provider", exception);

			return (null, true);
		}
	}

	/// <summary>Asks the account checks about a login; the reason to refuse it, or <see langword="null"/>.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The checks are a plug-in, and no answer means no.")]
	private async Task<string?> FindAccountRefusalAsync(Run run, SshAuthenticatedUser user, CancellationToken cancellationToken)
	{
		if (run.Binding.AccountLogin is not ISshAccountLogin login)
		{
			return "The account checks are not available.";
		}

		try
		{
			return await BoundedAsync(run, token => login.FindRefusalAsync(user, token), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!IsFatal(exception, cancellationToken))
		{
			Failed("account checks", exception);

			return "The account could not be checked.";
		}
	}

	/// <summary>
	/// Says whether the settings keep a name from logging in as that of an administrator, or <see langword="null"/> when
	/// that cannot be judged, which keeps it out too.
	/// </summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A name that cannot be judged is refused.")]
	private async Task<bool?> IsRefusedAsync(Run run, string userName, CancellationToken cancellationToken)
	{
		if (settings.Options.AllowAdministratorLogin)
		{
			return false;
		}

		try
		{
			// Asking the system can block, on a domain for long.
			return await BoundedAsync(run, token => new ValueTask<bool>(Task.Run(() => settings.IsAdministrator(userName), token)), cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Exception exception) when (!IsFatal(exception, cancellationToken))
		{
			Failed("administrator check", exception);

			return null;
		}
	}

	/// <summary>Runs a method; <see langword="null"/> when a new request abandoned it.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The method is a plug-in; its failure fails the request.")]
	private async Task<SshServerAuthenticationResult?> RunMethodAsync(
		Run run,
		ISshServerAuthenticationMethod method,
		SshAuthenticationRequest request,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource abandoned = new();
		SshServerAuthenticationContext context = new(
			run.Conversation, run.Binding, method.Messages, request, settings.PublicKeys, abandoned)
		{
			CountFromNow = () => run.Heard = settings.TimeProvider.GetTimestamp(),
		};
		SshServerAuthenticationResult result;

		try
		{
			result = await BoundedAsync(run, token => AbandonableAsync(method, context, abandoned.Token, token), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!IsFatal(exception, cancellationToken))
		{
			result = new SshServerAuthenticationResult();

			// Neither a request the client gave up nor one it broke the rules of is a failure of the method.
			if (!abandoned.IsCancellationRequested && context.Violation is null)
			{
				Failed("authentication method", exception);
				result = new SshServerAuthenticationResult
				{
					AuditProperties = new Dictionary<string, string>(StringComparer.Ordinal) { [REASON] = "The attempt could not be checked." },
				};
			}
		}
		finally
		{
			context.Close();

			// Kept whatever ends the method, so that the request is handled or erased.
			run.Next = context.Abandoning;
		}

		// What the context saw stands, whatever the method made of the exception it got for it.
		if (context.Violation is SshException violation)
		{
			throw violation;
		}

		return context.Abandoning is null ? result : null;
	}

	/// <summary>Runs a method under a token that also ends when the client goes on to another request.</summary>
	private static async ValueTask<SshServerAuthenticationResult> AbandonableAsync(
		ISshServerAuthenticationMethod method,
		SshServerAuthenticationContext context,
		CancellationToken abandoned,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(abandoned, cancellationToken);

		return await method.AuthenticateAsync(context, either.Token).ConfigureAwait(false);
	}
}
