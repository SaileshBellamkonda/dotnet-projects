// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Authentication;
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
internal sealed class SshServerAuthentication(SshServerAuthenticationSettings settings)
{
	private const string AUTHENTICATION_SERVICE = "ssh-userauth";
	private const string CONNECTION_SERVICE = "ssh-connection";
	private const string NONE = "none";
	private const string INTERACTIVE = "keyboard-interactive";

	// Answers other than to a public key query, such as asking for another password.
	private const int MAXIMUM_OTHER_ANSWERS = 10;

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
		RunAsync(transport, remoteEndPoint, accepted: null, cancellationToken);

	/// <summary>
	/// Does what <see cref="RunAsync(SshTransport, EndPoint?, CancellationToken)"/> does, and tells of the user before the
	/// client is told of its success.
	/// </summary>
	/// <param name="transport">The server side of a connection that nothing has been read from yet.</param>
	/// <param name="remoteEndPoint">The address of the client, or <see langword="null"/> when the carrier has none.</param>
	/// <param name="accepted">What to tell, which has to return at once.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the user that logged in.</returns>
	public async Task<SshAuthenticatedUser> RunAsync(
		SshTransport transport,
		EndPoint? remoteEndPoint,
		Action<SshAuthenticatedUser>? accepted,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(transport);
		using CancellationTokenSource timeout = new(settings.Limits.AuthenticationTimeout, settings.TimeProvider);
		using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

		try
		{
			return await AuthenticateAsync(new Run(transport, remoteEndPoint, accepted), ending.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			await transport.DisconnectAsync(SshDisconnectReason.ByApplication, "Authentication took too long.", CancellationToken.None)
				.ConfigureAwait(false);

			throw new SshDisconnectedException("The client did not authenticate in time.") { DisconnectReason = SshDisconnectReason.ByApplication };
		}
		catch (SshException exception) when (exception.DisconnectReason is SshDisconnectReason reason && !transport.Closed.IsCompleted)
		{
			await transport.DisconnectAsync(reason, cancellationToken: CancellationToken.None).ConfigureAwait(false);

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
			await Task.WhenAny(task, run.Transport.Closed).WaitAsync(cancellationToken).ConfigureAwait(false);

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
		if (await run.Transport.AcceptServiceAsync(cancellationToken).ConfigureAwait(false) != AUTHENTICATION_SERVICE)
		{
			throw new SshDisconnectedException("Only the authentication service can start before authentication.")
			{
				DisconnectReason = SshDisconnectReason.ServiceNotAvailable,
			};
		}

		if (settings.Options.Banner is { Length: > 0 } banner)
		{
			await run.Transport.SendAsync(SshAuthenticationMessages.Banner(banner), cancellationToken).ConfigureAwait(false);
		}

		try
		{
			while (true)
			{
				SshMessage message = run.Next ?? await run.Transport.ReceiveAsync(cancellationToken).ConfigureAwait(false);
				run.Next = null;

				// Numbers from 60 belong to a running method, and from 80 to the time after authentication.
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

		// Such a request is refused without a lookup.
		if (request.UserName is null || request.ServiceName != CONNECTION_SERVICE)
		{
			await RejectAsync(run, request, [.. settings.Methods.Where(method => Protects(run, method)).Select(static method => method.Name)], cancellationToken)
				.ConfigureAwait(false);

			return null;
		}

		SshAuthenticationRequirement requirement = run.Requirement ??= await RequirementAsync(run, request.UserName, cancellationToken)
			.ConfigureAwait(false);

		// Looked up for every name before its first method, whatever the client then sends.
		bool refused = run.Refused ??= await IsRefusedAsync(run, request.UserName, cancellationToken).ConfigureAwait(false);

		// After a partial success "none" would skip the rest of a sequence.
		bool admitsNone = request.MethodName == NONE && requirement.AllowsNone && run.History.Count == 0 && Allows(run, NONE);

		// The guard is asked about "none" only where it can log the user in. A refused one still counts as a failed request.
		if (request.MethodName != NONE || admitsNone)
		{
			await GuardAsync(run, request, cancellationToken).ConfigureAwait(false);
		}

		if (admitsNone && !refused)
		{
			return await CompleteAsync(run, request, requirement, request.UserName, cancellationToken).ConfigureAwait(false);
		}

		List<string> offered = Offered(run, requirement);
		ISshServerAuthenticationMethod? method = !refused && offered.Contains(request.MethodName)
			? settings.Methods.First(candidate => candidate.Name == request.MethodName)
			: null;

		if (method is null)
		{
			await RejectAsync(run, request, offered, cancellationToken).ConfigureAwait(false);

			return null;
		}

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
				await RejectAsync(run, request, offered, cancellationToken).ConfigureAwait(false);

				return null;
		}
	}

	private static bool Protects(Run run, ISshServerAuthenticationMethod method) =>
		(run.Transport.Protection & method.RequiredProtection) == method.RequiredProtection && Allows(run, method.Name);

	private static bool Allows(Run run, string method) => run.Transport.Registry.Restriction?.AllowsAuthenticationMethod(method) ?? true;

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
			return new SshAuthenticationRequirement();
		}
	}

	/// <summary>Says whether the settings keep a name from logging in as that of an administrator.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A name that cannot be judged is refused.")]
	private async Task<bool> IsRefusedAsync(Run run, string userName, CancellationToken cancellationToken)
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
			return true;
		}
	}

	/// <summary>Runs a method; <see langword="null"/> when a new request abandoned it.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The method is a plug-in; its failure fails the request.")]
	private static async Task<SshServerAuthenticationResult?> RunMethodAsync(
		Run run,
		ISshServerAuthenticationMethod method,
		SshAuthenticationRequest request,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource abandoned = new();
		SshServerAuthenticationContext context = new(run.Transport, method.Messages, request, run.RemoteEndPoint, abandoned);
		SshServerAuthenticationResult result;

		try
		{
			result = await BoundedAsync(run, token => AbandonableAsync(method, context, abandoned.Token, token), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!IsFatal(exception, cancellationToken))
		{
			result = new SshServerAuthenticationResult();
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
			await RejectAsync(run, request, offered, cancellationToken).ConfigureAwait(false);

			return null;
		}

		// A method names the user itself where the request names none. What the user has to pass is then what that name
		// asks, and every method of the login has to name the same one.
		if (userName != request.UserName)
		{
			SshAuthenticationRequirement? own = (run.Named is null || run.Named == userName)
				&& !await IsRefusedAsync(run, userName, cancellationToken).ConfigureAwait(false)
					? await RequirementAsync(run, userName, cancellationToken).ConfigureAwait(false)
					: null;

			if (own is null || !own.Sequences.Any(sequence => Passed(sequence, run.History) is int passed
				&& passed < sequence.Count && sequence[passed] == request.MethodName))
			{
				await RejectAsync(run, request, offered, cancellationToken).ConfigureAwait(false);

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

		if (requirement.Sequences.Any(sequence => sequence.Count > 0 && Passed(sequence, run.History) == sequence.Count))
		{
			return await CompleteAsync(run, request, requirement, userName, cancellationToken).ConfigureAwait(false);
		}

		await RecordAsync(run, request, SshServerAuthenticationDecision.Accepted, cancellationToken).ConfigureAwait(false);
		await run.Transport.SendAsync(SshAuthenticationMessages.Failure(Offered(run, requirement), partialSuccess: true), cancellationToken)
			.ConfigureAwait(false);

		return null;
	}

	/// <summary>Sends the success, unless the login is not authorized.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The authorization is a plug-in, and no answer means no.")]
	private async Task<SshAuthenticatedUser?> CompleteAsync(
		Run run,
		SshAuthenticationRequest request,
		SshAuthenticationRequirement requirement,
		string userName,
		CancellationToken cancellationToken)
	{
		SshAuthenticatedUser user = new()
		{
			UserName = userName,
			Methods = [.. run.History],
			KeyFingerprints = [.. run.Fingerprints],
			KeyOptions = [.. run.Options],
			RemoteEndPoint = run.RemoteEndPoint,
		};
		bool authorized = true;

		if (settings.AuthorizeLogin is { } authorize)
		{
			try
			{
				authorized = await BoundedAsync(run, token => authorize(user, token), cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!IsFatal(exception, cancellationToken))
			{
				authorized = false;
			}
		}

		if (!authorized)
		{
			// The answer is that of any failed request, and as late, so that it does not say the credential was right.
			run.Reset();

			if (request.MethodName == INTERACTIVE)
			{
				await Task.Delay(settings.Options.InteractiveFailureDelay, settings.TimeProvider, cancellationToken).ConfigureAwait(false);
			}

			await RejectAsync(run, request, Offered(run, requirement), cancellationToken).ConfigureAwait(false);

			return null;
		}

		await RecordAsync(run, request, SshServerAuthenticationDecision.Accepted, cancellationToken).ConfigureAwait(false);
		run.Accepted?.Invoke(user);
		await run.Transport.SendAsync(SshAuthenticationMessages.Success(), cancellationToken).ConfigureAwait(false);

		return user;
	}

	private async Task RejectAsync(Run run, SshAuthenticationRequest request, IReadOnlyList<string> offered, CancellationToken cancellationToken)
	{
		await RecordAsync(run, request, SshServerAuthenticationDecision.Rejected, cancellationToken).ConfigureAwait(false);
		await run.Transport.SendAsync(SshAuthenticationMessages.Failure(offered, partialSuccess: false), cancellationToken).ConfigureAwait(false);

		Count(run);

		// A refused query is a query all the same.
		if (IsQuery(request))
		{
			CountQuery(run);
		}
	}

	private static bool IsQuery(SshAuthenticationRequest request) =>
		request.MethodName == "publickey" && !request.MethodFields.IsEmpty && request.MethodFields.Span[0] == 0;

	private static SshDisconnectedException AskedTooOften() =>
		new("The client asked too often.") { DisconnectReason = SshDisconnectReason.NoMoreAuthMethodsAvailable };

	private void CountQuery(Run run)
	{
		if (++run.Queries >= settings.Limits.MaximumPublicKeyQueries)
		{
			throw AskedTooOften();
		}
	}

	private void Count(Run run)
	{
		if (++run.Failures >= settings.Limits.MaximumAuthenticationAttempts)
		{
			throw new SshDisconnectedException("The client failed too often.") { DisconnectReason = SshDisconnectReason.NoMoreAuthMethodsAvailable };
		}
	}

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
			verdict = default;
		}

		if (!verdict.Allowed)
		{
			throw new SshDisconnectedException("No further attempt is taken.") { DisconnectReason = SshDisconnectReason.HostNotAllowedToConnect };
		}

		if (verdict.Delay > TimeSpan.Zero)
		{
			await Task.Delay(verdict.Delay, settings.TimeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The guard is a plug-in; the answer to the request does not depend on it.")]
	private async Task RecordAsync(
		Run run,
		SshAuthenticationRequest request,
		SshServerAuthenticationDecision outcome,
		CancellationToken cancellationToken)
	{
		SshServerTelemetry.CountAuthentication(request.MethodName, settings.Methods.Select(static method => method.Name), outcome);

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
		}
	}

	/// <summary>What one connection has come to.</summary>
	private sealed class Run(SshTransport transport, EndPoint? remoteEndPoint, Action<SshAuthenticatedUser>? accepted)
	{
		private string? _userName;
		private string? _serviceName;

		public SshTransport Transport => transport;

		public EndPoint? RemoteEndPoint => remoteEndPoint;

		public Action<SshAuthenticatedUser>? Accepted => accepted;

		/// <summary>Gets or sets a request that was read while the one before it ran.</summary>
		public SshMessage? Next { get; set; }

		public SshAuthenticationRequirement? Requirement { get; set; }

		/// <summary>Gets or sets the user that methods named, where the requests name none.</summary>
		public string? Named { get; set; }

		/// <summary>Gets or sets whether the user is kept out as an administrator; <see langword="null"/> until asked.</summary>
		public bool? Refused { get; set; }

		public List<string> History { get; } = [];

		public HashSet<string> Fingerprints { get; } = new(StringComparer.Ordinal);

		public List<SshAuthorizedKeyOption> Options { get; } = [];

		public int Failures { get; set; }

		public int Queries { get; set; }

		public int Answered { get; set; }

		/// <summary>Drops what was passed when the user or the service is another one than before.</summary>
		public void Name(SshAuthenticationRequest request)
		{
			if (request.UserName != _userName || request.ServiceName != _serviceName)
			{
				_userName = request.UserName;
				_serviceName = request.ServiceName;
				Reset();
			}
		}

		public void Reset()
		{
			Requirement = null;
			Refused = null;
			Named = null;
			History.Clear();
			Fingerprints.Clear();
			Options.Clear();
		}

		public SshAuthenticationAttempt Attempt(SshAuthenticationRequest request) => new()
		{
			RemoteEndPoint = remoteEndPoint,
			UserName = request.UserName,
			Method = request.MethodName,
			IsQuery = IsQuery(request),
		};
	}
}

/// <summary>What the authentication of a server connection is run with.</summary>
/// <remarks>Specification: RFC 4252 sections 4 and 5.</remarks>
internal sealed class SshServerAuthenticationSettings
{
	/// <summary>Gets the methods, in the order they are listed to a client.</summary>
	/// <value>Only those the server can run: a method without its verifier is left out.</value>
	public required IReadOnlyList<ISshServerAuthenticationMethod> Methods { get; init; }

	/// <summary>Gets what says which methods a user has to pass.</summary>
	/// <value>Without one, any one method is enough.</value>
	public ISshAuthenticationPolicy? Policy { get; init; }

	/// <summary>Gets what counts attempts across connections.</summary>
	/// <value><see langword="null"/> for no guard.</value>
	public ISshAttemptGuard? Guard { get; init; }

	/// <summary>Gets what decides about a login after its credentials passed.</summary>
	/// <value><see langword="null"/> allows every login.</value>
	public Func<SshAuthenticatedUser, CancellationToken, ValueTask<bool>>? AuthorizeLogin { get; init; }

	/// <summary>Gets the limits on attempts, queries and time.</summary>
	/// <value>The defaults unless set.</value>
	public SshLimits Limits { get; init; } = new();

	/// <summary>Gets what says whether a user name stands for an administrator.</summary>
	/// <value>The accounts of this computer unless set.</value>
	public Func<string, bool> IsAdministrator { get; init; } =
		static userName => SshAdministratorAccounts.IsAdministrator(userName, NullLogger.Instance);

	/// <summary>Gets the server options: the banner, the failure delay and whether an administrator can log in.</summary>
	/// <value>The defaults unless set.</value>
	public SshServerOptions Options { get; init; } = new();

	/// <summary>Gets the clock of the authentication timeout and of delays.</summary>
	/// <value><see cref="TimeProvider.System"/> unless set.</value>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;
}
