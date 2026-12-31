// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Forwarding;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// Registers the broker and its client.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshBrokerServiceCollectionExtensions
{
	/// <summary>
	/// The name of the SSH client the unnamed broker connects with. A named broker's client has its name, a dot and this.
	/// </summary>
	public const string CLIENT_NAME = "GoldBull.Ssh.Broker";

	/// <summary>Adds <see cref="SshBroker"/> and <see cref="SshBrokerClient"/>.</summary>
	/// <remarks>
	/// <para>
	/// Register an <see cref="ISshBrokerTargetResolver"/> as well, keyed by <paramref name="name"/> when one is given.
	/// An <see cref="ISshBrokerIdentityCheck"/> registered the same way replaces the built-in check, and the clock
	/// registered as <see cref="TimeProvider"/> is used. Sharing stays off until
	/// <see cref="SshBrokerOptions.Enabled"/> is set, and the application that is the broker calls
	/// <see cref="SshBroker.StartAsync"/>.
	/// </para>
	/// <para>
	/// The broker connects with a client of its own, whose builder is returned: set its limits, its carrier, its audit
	/// sinks and its command redactor there. The redactor masks the command lines that the broker records too. It must have no handler for the channels or requests of a server and no forwarding, and the broker
	/// cannot be made when it has one. A connection that is not shared is made with the client of
	/// <paramref name="name"/>.
	/// </para>
	/// </remarks>
	/// <param name="services">The services.</param>
	/// <param name="configure">What sets the options, or <see langword="null"/> to leave them.</param>
	/// <param name="name">The name of the broker, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The builder of the client the broker connects with.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static ISshClientBuilder AddSshBroker(this IServiceCollection services, Action<SshBrokerOptions>? configure = null, string? name = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		string own = name is null ? CLIENT_NAME : name + "." + CLIENT_NAME;
		services.AddSshClient(name);
		ISshClientBuilder builder = services.AddSshClient(own);
		OptionsBuilder<SshBrokerOptions> options = services.AddOptions<SshBrokerOptions>(name ?? Options.DefaultName)
			.Validate(
				static settings => settings.MaximumBufferedBytes >= SshBrokerProtocol.MINIMUM_BUFFERED
					&& settings.IdleTimeout > TimeSpan.Zero
					&& settings.IdleTimeout <= TimeSpan.FromDays(49),
				"A setting of the broker is out of range.")
			.ValidateOnStart();

		if (configure is not null)
		{
			options.Configure(configure);
		}

		// Brokered connections are made in the broker, so middleware of the brokered client would be skipped.
		options.Validate<SshClientMiddlewarePipelines>(
			(_, pipelines) => !HasMiddleware(pipelines, name),
			$"The {(name is null ? "unnamed client" : $"client '{name}'")} is brokered and has middleware, which brokering skips; "
			+ $"register it on the broker's client '{own}'.");

		if (name is null)
		{
			services.AddSingleton(provider => Broker(provider, name: null, own));
			services.AddSingleton(provider => new SshBrokerClient(
				provider.GetRequiredService<IOptionsMonitor<SshBrokerOptions>>().Get(Options.DefaultName),
				provider.GetRequiredService<ISshClient>(),
				provider.GetRequiredService<ISshBrokerTargetResolver>(),
				provider.GetService<ISshBrokerIdentityCheck>()));
		}
		else
		{
			services.AddKeyedSingleton(name, (provider, _) => Broker(provider, name, own));
			services.AddKeyedSingleton(name, (provider, _) => new SshBrokerClient(
				provider.GetRequiredService<IOptionsMonitor<SshBrokerOptions>>().Get(name),
				provider.GetRequiredKeyedService<ISshClient>(name),
				provider.GetRequiredKeyedService<ISshBrokerTargetResolver>(name),
				provider.GetKeyedService<ISshBrokerIdentityCheck>(name)));
		}

		return builder;
	}

	private static SshBroker Broker(IServiceProvider provider, string? name, string own)
	{
		RequireNoHandler<ISshChannelHandler>(provider, own);
		RequireNoHandler<ISshChannelRequestHandler>(provider, own);
		RequireNoHandler<ISshGlobalRequestHandler>(provider, own);
		RequireNoHandler<ISshSubsystem>(provider, own);
		RequireNoHandler<ISshForwardingProtocol>(provider, own);
		RequireNoHandler<ISshForwardingConnector>(provider, own);

		return new SshBroker(
			provider.GetRequiredService<IOptionsMonitor<SshBrokerOptions>>().Get(name ?? Options.DefaultName),
			provider.GetRequiredKeyedService<ISshClient>(own),
			name is null ? provider.GetRequiredService<ISshBrokerTargetResolver>() : provider.GetRequiredKeyedService<ISshBrokerTargetResolver>(name),
			name is null ? provider.GetService<ISshBrokerIdentityCheck>() : provider.GetKeyedService<ISshBrokerIdentityCheck>(name),
			provider.GetSshAuditRecorder(own) is ISshAuditRecorder recorder ? new RecordedAudit(recorder) : null,
			provider.GetService<TimeProvider>(),
			provider.GetKeyedService<ISshCommandRedactor>(own));
	}

	private static bool HasMiddleware(SshClientMiddlewarePipelines pipelines, string? name) =>
		!(pipelines.For<SshConnectMiddlewareContext>(name).IsEmpty
			&& pipelines.For<SshOperationMiddlewareContext>(name).IsEmpty
			&& pipelines.For<SshClientCommandMiddlewareContext>(name).IsEmpty
			&& pipelines.For<SshClientShellMiddlewareContext>(name).IsEmpty
			&& pipelines.For<SshClientSubsystemMiddlewareContext>(name).IsEmpty
			&& pipelines.For<SshClientForwardingMiddlewareContext>(name).IsEmpty);

	// A handler would take what a server opens or asks on a connection that several processes share.
	private static void RequireNoHandler<T>(IServiceProvider provider, string own)
		where T : class
	{
		if (provider.GetSshHandlers<T>(own, SshBuilderRole.Client).Any())
		{
			throw new InvalidOperationException($"The client of the broker must have no {typeof(T).Name}.");
		}
	}

	private sealed class RecordedAudit(ISshAuditRecorder recorder) : ISshAuditSink
	{
		public async ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			if (!await recorder.RecordAsync(auditEvent, cancellationToken).ConfigureAwait(false))
			{
				throw new SshBrokerException("The audit did not take the event.");
			}
		}
	}
}
