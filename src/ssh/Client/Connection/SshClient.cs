// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Pooling;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Protocol.Transport;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>The settings of a client that one connect works with.</summary>
internal sealed record SshClientSettings(SshLimits Limits, SshClientAuthenticationOptions Authentication, SshKeepaliveOptions Keepalive);

/// <summary>One client of a container: it opens the carrier, checks the host key and authenticates.</summary>
/// <remarks>Specification: RFC 4251 section 4.1; RFC 4252 section 5; RFC 4253 sections 4, 7 and 10.</remarks>
/// <param name="provider">The services of the container.</param>
/// <param name="name">The name of the client, or <see langword="null"/> for the unnamed one.</param>
/// <param name="methods">The authentication methods registered with the client, in their order.</param>
internal sealed class SshClient(IServiceProvider provider, string? name, IReadOnlyList<ISshClientAuthenticationMethod> methods) : ISshClient
{
	private const string LOG_CATEGORY = "GoldBull.Ssh.Client";

	private static readonly SshTcpCarrierConnector _tcp = new();

	/// <summary>Gets what the client logs to, or <see langword="null"/> when the container has no logger factory.</summary>
	public ILogger? Logger => provider.GetService<ILoggerFactory>()?.CreateLogger(LOG_CATEGORY);

	public ValueTask<ISshConnection> ConnectAsync(SshConnectionIdentity identity, CancellationToken cancellationToken = default)
	{
		Check(identity);

		return ConnectAsync(identity, CurrentSettings(), pinned: null, cancellationToken);
	}

	/// <summary>Refuses an identity that names no server or no user.</summary>
	public static void Check(SshConnectionIdentity identity)
	{
		ArgumentNullException.ThrowIfNull(identity);
		ArgumentException.ThrowIfNullOrWhiteSpace(identity.HostName, nameof(identity));
		ArgumentException.ThrowIfNullOrEmpty(identity.UserName, nameof(identity));
		ArgumentOutOfRangeException.ThrowIfLessThan(identity.Port, 1, nameof(identity));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(identity.Port, ushort.MaxValue, nameof(identity));
	}

	/// <summary>Gets the settings of the client as configuration has them now.</summary>
	public SshClientSettings CurrentSettings() => new(
		provider.GetRequiredService<IOptionsMonitor<SshLimits>>().Get(name ?? Options.DefaultName),
		provider.GetRequiredService<IOptionsMonitor<SshClientAuthenticationOptions>>().Get(name ?? Options.DefaultName),
		provider.GetRequiredService<IOptionsMonitor<SshKeepaliveOptions>>().Get(name ?? Options.DefaultName));

	/// <summary>
	/// Connects with settings that were read before. <paramref name="pinned"/> gets the keys an unknown host key has to
	/// be one of; see <see cref="SshHostKeyCheck"/>.
	/// </summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The transport takes the carrier over.")]
	public async ValueTask<ISshConnection> ConnectAsync(
		SshConnectionIdentity identity,
		SshClientSettings settings,
		Func<IReadOnlyList<SshPublicKey>>? pinned,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// Everything is looked up before the carrier is opened, so that a registration that is wrong leaves none behind.
		ISshRegistry registry = Required<ISshRegistry>();
		SshLimits limits = settings.Limits;
		TimeProvider clock = provider.GetService<TimeProvider>() ?? TimeProvider.System;
		SshClientAuthenticationOptions options = Copy(settings.Authentication);
		SshHostKeyCheck hostKey = HostKeyCheck(identity, options, registry, pinned);
		ILogger? logger = Logger;
		SshClientTransportOptions transportOptions = new()
		{
			Registry = registry,
			HostName = identity.HostName,
			Port = identity.Port,
			HostKeyVerifier = hostKey,
			Limits = limits,
			TimeProvider = clock,
			Random = provider.GetService<ISshRandom>(),
			Extensions = [.. Services<ISshExtension>()],
			Logger = logger,
		};
		SshClientAuthentication authentication = new(new SshClientAuthenticationSettings
		{
			HostName = identity.HostName,
			Port = identity.Port,
			UserName = identity.UserName,
			Methods = identity.Credentials?.Methods ?? methods,
			Options = options,
			BannerHandler = Optional<ISshBannerHandler>(),
		});
		SshExitReports exits = new();
		SshClientForwarding forwarding = new([.. Handlers<ISshForwardingProtocol>()], [.. Handlers<ISshForwardingConnector>()], limits, clock);
		SshConnectionOptions connectionOptions = new()
		{
			UserName = identity.UserName,
			Limits = limits,
			TimeProvider = clock,
			ChannelHandlers = forwarding.Handlers(Handlers<ISshChannelHandler>()),
			ChannelRequestHandlers = exits.Combine(Handlers<ISshChannelRequestHandler>()),
			GlobalRequestHandlers = [.. Handlers<ISshGlobalRequestHandler>()],
			Subsystems = [.. Handlers<ISshSubsystem>()],
		};

		TimeSpan? interval = settings.Keepalive.Interval;
		int mostMissed = settings.Keepalive.MaximumMissedReplies;
		ISshCarrierConnector connector = identity.CarrierConnector ?? provider.GetService<ISshCarrierConnector>() ?? _tcp;

		long started = clock.GetTimestamp();
		using Activity? span = SshClientTelemetry.StartConnect(connector is SshTcpCarrierConnector);
		SshTransport? transport = null;
		SshActivityCarrier? activity;
		SshConnection connection;
		string method;

		try
		{
			ISshCarrier carrier = await OpenAsync(connector, identity, limits, clock, cancellationToken).ConfigureAwait(false);
			activity = interval is null ? null : new SshActivityCarrier(carrier, clock);

			try
			{
				transport = await SshTransport.ConnectAsync(activity ?? carrier, transportOptions, cancellationToken).ConfigureAwait(false);
			}
			catch (SshException exception) when (hostKey.Refused)
			{
				throw hostKey.Failure(registry, exception);
			}

			method = await AuthenticateAsync(authentication, transport, limits, clock, cancellationToken).ConfigureAwait(false);

			// What the connection starts from here on is no part of the connect.
			span?.Stop();
			connection = SshConnection.Start(transport, connectionOptions);
		}
		catch (Exception failure)
		{
			SshClientTelemetry.Fail(span, failure);
			SshClientTelemetry.RecordConnect(clock.GetElapsedTime(started), failure);
			SshClientLog.ConnectFailed(logger, SshClientTelemetry.ErrorType(failure));

			if (transport is not null)
			{
				await transport.DisposeAsync().ConfigureAwait(false);
			}

			throw;
		}

		SshClientTelemetry.RecordConnect(clock.GetElapsedTime(started), failure: null);
		SshClientTelemetry.CountOpen(connection.Closed);
		SshClientLog.Connected(logger, method);

		if (activity is not null)
		{
			SshKeepalive.Start(connection, activity, interval!.Value, mostMissed, clock, logger);
		}

		return new SshClientConnection(connection, exits, hostKey.Key, forwarding);
	}

	private static async ValueTask<string> AuthenticateAsync(
		SshClientAuthentication authentication,
		SshTransport transport,
		SshLimits limits,
		TimeProvider clock,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = new(limits.AuthenticationTimeout, clock);
		using CancellationTokenSource both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
		using Activity? span = SshClientTelemetry.StartAuthentication();

		try
		{
			string method = await authentication.RunAsync(transport, both.Token).ConfigureAwait(false);
			span?.SetTag("ssh.auth.method", method);

			return method;
		}
		catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			await transport.DisconnectAsync(SshDisconnectReason.ByApplication, cancellationToken: CancellationToken.None).ConfigureAwait(false);

			SshDisconnectedException late = new("Authentication did not finish in time.")
			{
				DisconnectReason = SshDisconnectReason.ByApplication,
				Disconnect = new SshDisconnect { Reason = SshDisconnectReason.ByApplication, SentByPeer = false },
			};
			SshClientTelemetry.Fail(span, late);

			throw late;
		}
		catch (Exception failure)
		{
			SshClientTelemetry.Fail(span, failure);

			throw;
		}
	}

	private static SshClientAuthenticationOptions Copy(SshClientAuthenticationOptions options)
	{
		SshClientAuthenticationOptions copy = new()
		{
			RefuseUnverifiedHostKeys = options.RefuseUnverifiedHostKeys,
			DeliverBanners = options.DeliverBanners,
			MaximumBanners = options.MaximumBanners,
			MaximumBannerLength = options.MaximumBannerLength,
			MaximumPromptRounds = options.MaximumPromptRounds,
			MaximumPrompts = options.MaximumPrompts,
			MaximumPasswordChangeRounds = options.MaximumPasswordChangeRounds,
		};

		foreach (string method in options.AllowedMethods)
		{
			copy.AllowedMethods.Add(method);
		}

		return copy;
	}

	// The trust of the connection stands in place of all that is registered. Without a verifier or a store, no key is
	// trusted.
	private SshHostKeyCheck HostKeyCheck(
		SshConnectionIdentity identity,
		SshClientAuthenticationOptions options,
		ISshRegistry registry,
		Func<IReadOnlyList<SshPublicKey>>? pinned)
	{
		ISshHostKeyVerifier verifier;
		ISshUnknownHostKeyPolicy? unknownKeys;

		if (identity.HostTrust is SshHostTrust trust)
		{
			verifier = trust.Verifier;
			unknownKeys = trust.UnknownKeys;
		}
		else
		{
			verifier = Optional<ISshHostKeyVerifier>()
				?? (Optional<ISshKnownHostStore>() is ISshKnownHostStore store ? new SshKnownHostVerifier(store) : new NothingKnown());
			unknownKeys = Optional<ISshUnknownHostKeyPolicy>();
		}

		bool mayAccept = !options.RefuseUnverifiedHostKeys && registry.Restriction is not { AllowsUnknownHostKeys: false };

		return new SshHostKeyCheck(verifier, mayAccept ? unknownKeys : null, pinned);
	}

	private static async ValueTask<ISshCarrier> OpenAsync(
		ISshCarrierConnector connector,
		SshConnectionIdentity identity,
		SshLimits limits,
		TimeProvider clock,
		CancellationToken cancellationToken)
	{
		EndPoint target = IPAddress.TryParse(identity.HostName, out IPAddress? address)
			? new IPEndPoint(address, identity.Port)
			: new DnsEndPoint(identity.HostName, identity.Port);
		using CancellationTokenSource limit = new(limits.HandshakeTimeout, clock);
		using CancellationTokenSource both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);

		try
		{
			return await connector.ConnectAsync(target, both.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			throw new SshCarrierException("The server could not be reached in time.", exception);
		}
	}

	private T Required<T>()
		where T : class => name is null ? provider.GetRequiredService<T>() : provider.GetRequiredKeyedService<T>(name);

	private T? Optional<T>()
		where T : class => name is null ? provider.GetService<T>() : provider.GetKeyedService<T>(name);

	private IEnumerable<T> Services<T>()
		where T : class => name is null ? provider.GetServices<T>() : provider.GetKeyedServices<T>(name);

	// Never those of a server, one of the same name included.
	private IEnumerable<T> Handlers<T>()
		where T : class => provider.GetSshHandlers<T>(name, SshBuilderRole.Client);

	private sealed class NothingKnown : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Unknown });
	}
}
