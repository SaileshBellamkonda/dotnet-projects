// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connection;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// Authenticates one client connection: it asks the server for its methods and runs those of the caller, in the caller's
/// order, until the server lets the client in.
/// </summary>
/// <remarks>
/// <para>
/// A method runs when the server lists it, the caller allows it and the transport protects what it needs, and once
/// between two partial successes; after a partial success the server's new list is gone through from the start. A method
/// that gives up leaves the next one to try. A server that breaks the protocol ends the connection, whatever the running
/// method makes of the exception it gets.
/// </para>
/// <para>
/// An instance holds no state of a connection and can serve all of them.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 4 to 6.
/// </para>
/// </remarks>
internal sealed class SshClientAuthentication(SshClientAuthenticationSettings settings)
{
	private const string AUTHENTICATION_SERVICE = "ssh-userauth";
	private const string NONE = "none";

	// A server is followed through this many partial successes: far more than a sequence of methods has.
	private const int MAXIMUM_PARTIAL_SUCCESSES = 16;

	/// <summary>Asks for the authentication service and authenticates.</summary>
	/// <param name="transport">A connected client transport that no service has been asked on.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the name of the method the server accepted the client with.</returns>
	/// <exception cref="SshAuthenticationException">Thrown when no method is left that could succeed.</exception>
	/// <exception cref="SshException">Thrown when the server broke the protocol or the connection ended.</exception>
	public async Task<string> RunAsync(SshTransport transport, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(transport);

		try
		{
			return await AuthenticateAsync(transport, cancellationToken).ConfigureAwait(false);
		}
		catch (SshException exception) when (exception.DisconnectReason is SshDisconnectReason reason && !transport.Closed.IsCompleted)
		{
			await transport.DisconnectAsync(reason, cancellationToken: CancellationToken.None).ConfigureAwait(false);

			throw;
		}
	}

	private async Task<string> AuthenticateAsync(SshTransport transport, CancellationToken cancellationToken)
	{
		await transport.RequestServiceAsync(AUTHENTICATION_SERVICE, cancellationToken).ConfigureAwait(false);
		SshClientInbox inbox = new(transport, new SshClientBanners(settings));

		SshClientAuthenticationContext context;
		IReadOnlyList<string> remaining;

		if (Allows(transport, NONE))
		{
			// The request for no authentication is how a client learns the methods.
			using CancellationTokenSource asking = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			context = new SshClientAuthenticationContext(transport, settings, inbox, NONE, [], asking, cancellationToken);
			await context.SendRequestAsync(ReadOnlyMemory<byte>.Empty, cancellationToken).ConfigureAwait(false);
			SshAuthenticationReply reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

			if (reply.Status == SshAuthenticationStatus.Success)
			{
				await RecordAsync(NONE, keyFingerprint: null, SshAuditOutcome.Success, action: null, cancellationToken).ConfigureAwait(false);

				return NONE;
			}

			remaining = reply.RemainingMethods;
		}
		else
		{
			// Without that request every method of the caller is taken to be open until the server says otherwise.
			remaining = [.. settings.Methods.Select(static method => method.Name)];
		}

		HashSet<ISshClientAuthenticationMethod> tried = new(ReferenceEqualityComparer.Instance);
		int partialSuccesses = 0;
		SshException? failure = null;

		while (Next(transport, remaining, tried) is ISshClientAuthenticationMethod method)
		{
			tried.Add(method);
			using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			context = new SshClientAuthenticationContext(transport, settings, inbox, method.Name, method.Messages, stop, cancellationToken);

			try
			{
				await method.AuthenticateAsync(context, stop.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (context.Violated && !cancellationToken.IsCancellationRequested)
			{
				// What the server did is thrown when the run is settled.
			}
			catch (SshException exception) when (exception is not SshDisconnectedException && exception.DisconnectReason is null)
			{
				failure = exception;
			}

			await context.SettleAsync(cancellationToken).ConfigureAwait(false);

			if (context.Outcome?.Status is SshAuthenticationStatus status)
			{
				await RecordAsync(
					method.Name,
					context.SentKeyFingerprint,
					status == SshAuthenticationStatus.Failure ? SshAuditOutcome.Failure : SshAuditOutcome.Success,
					status == SshAuthenticationStatus.PartialSuccess ? "partial" : null,
					cancellationToken).ConfigureAwait(false);
			}

			switch (context.Outcome?.Status)
			{
				case SshAuthenticationStatus.Success:
					return method.Name;

				case SshAuthenticationStatus.PartialSuccess:
					remaining = context.Outcome.RemainingMethods;
					tried.Clear();

					if (++partialSuccesses > MAXIMUM_PARTIAL_SUCCESSES)
					{
						throw await ExhaustedAsync(transport, remaining, partial: true, failure).ConfigureAwait(false);
					}

					break;

				case SshAuthenticationStatus.Failure:
					remaining = context.Outcome.RemainingMethods;

					break;
			}
		}

		throw await ExhaustedAsync(transport, remaining, partialSuccesses > 0, failure).ConfigureAwait(false);
	}

	// A success that cannot be recorded ends the connection; a failure is one already.
	private async ValueTask RecordAsync(
		string method,
		string? keyFingerprint,
		SshAuditOutcome outcome,
		string? action,
		CancellationToken cancellationToken)
	{
		if (settings.Audit is not { } audit)
		{
			return;
		}

		SshAuditEvent attempt = new()
		{
			Type = SshAuditEventTypes.AUTHENTICATION,
			Time = default,
			Outcome = outcome,
			Method = method,
			KeyFingerprint = keyFingerprint,
			Action = action,
		};

		if (!await audit.RecordAsync(attempt, cancellationToken).ConfigureAwait(false) && outcome == SshAuditOutcome.Success)
		{
			throw new SshException("The login could not be recorded.") { DisconnectReason = SshDisconnectReason.ByApplication };
		}
	}

	private static bool Allows(SshTransport transport, string method) =>
		transport.Registry.Restriction?.AllowsAuthenticationMethod(method) ?? true;

	/// <summary>Gets the first method of the caller that can go on, or <see langword="null"/> when none is left.</summary>
	private ISshClientAuthenticationMethod? Next(
		SshTransport transport,
		IReadOnlyList<string> remaining,
		HashSet<ISshClientAuthenticationMethod> tried)
	{
		IList<string> allowed = settings.Options.AllowedMethods;

		return settings.Methods.FirstOrDefault(method => !tried.Contains(method)
			&& remaining.Contains(method.Name)
			&& (allowed.Count == 0 || allowed.Contains(method.Name))
			&& Allows(transport, method.Name)
			&& (transport.Protection & method.RequiredProtection) == method.RequiredProtection);
	}

	private static async ValueTask<SshAuthenticationException> ExhaustedAsync(
		SshTransport transport,
		IReadOnlyList<string> remaining,
		bool partial,
		SshException? failure)
	{
		await transport.DisconnectAsync(SshDisconnectReason.NoMoreAuthMethodsAvailable, cancellationToken: CancellationToken.None)
			.ConfigureAwait(false);
		string listed = remaining.Count == 0 ? "none" : string.Join(',', remaining.Select(SshPeerText.ForLog));

		return new SshAuthenticationException($"Authentication failed. The server can continue with: {listed}.", failure)
		{
			RemainingMethods = remaining,
			PartialSuccess = partial,
		};
	}
}

/// <summary>What a client connection is authenticated with.</summary>
/// <remarks>Specification: RFC 4252 sections 5 and 5.4.</remarks>
internal sealed class SshClientAuthenticationSettings
{
	/// <summary>Gets the name of the server, as the caller gave it.</summary>
	/// <value>A host name or an address.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port of the server.</summary>
	/// <value>The port.</value>
	public required int Port { get; init; }

	/// <summary>Gets the user to log in as.</summary>
	/// <value>The user name.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the methods, in the order they are tried.</summary>
	/// <value>The methods of the caller's credentials.</value>
	public required IReadOnlyList<ISshClientAuthenticationMethod> Methods { get; init; }

	/// <summary>Gets the authentication options of the connection.</summary>
	/// <value>The defaults unless set.</value>
	public SshClientAuthenticationOptions Options { get; init; } = new();

	/// <summary>Gets what takes the banners of the server.</summary>
	/// <value><see langword="null"/> to drop them.</value>
	public ISshBannerHandler? BannerHandler { get; init; }

	/// <summary>Gets what each attempt is recorded with, or <see langword="null"/> for none.</summary>
	public SshClientAudit? Audit { get; init; }
}
