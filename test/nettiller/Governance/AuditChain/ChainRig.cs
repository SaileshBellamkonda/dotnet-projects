// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// A container with the client of NetTiller, the default drivers, scripted devices and a hash-chained audit, in the default credential domain (reached over a protocol like SSH) and in a domain named <c>lab</c> (reached over a protocol like Telnet).
/// </summary>
internal sealed class ChainRig : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Governance.AuditChain.Tests";

	/// <summary>The service key of the second credential domain.</summary>
	internal const string LAB = "lab";

	/// <summary>Initializes a new instance of the <see cref="ChainRig"/> class.</summary>
	/// <param name="destination">The destination of the chain.</param>
	/// <param name="mode">What both domains do when the audit cannot record an event.</param>
	/// <param name="maxPendingRecords">The configured limit of pending records, or <see langword="null"/> for the default.</param>
	/// <param name="readTimeout">The wait of a read, or <see langword="null"/> for the default. Every scripted device advances the one fake clock while it waits, so a test with parallel operations gives a wait that the others cannot run out.</param>
	/// <param name="log">Where the container logs to, or <see langword="null"/> for nowhere.</param>
	/// <param name="sessionCloseTimeout">The bound that the client puts on a sink, or <see langword="null"/> for the default. The clock is fake and the scripted devices of parallel operations advance it, so a test with parallel operations gives a bound that they cannot reach.</param>
	internal ChainRig(Func<Stream> destination, AuditFailureMode mode = AuditFailureMode.FailOpen, int? maxPendingRecords = null, TimeSpan? sessionCloseTimeout = null, LogCapture? log = null, TimeSpan? readTimeout = null)
	{
		Ssh = new RecordingTransportFactory(TestProtocols.SSH, Time);
		Telnet = new RecordingTransportFactory(TestProtocols.TELNET, Time);
		Dictionary<string, string?> settings = maxPendingRecords is { } limit ? new() { ["NetTiller:Governance:AuditChain:MaxPendingRecords"] = limit.ToString(System.Globalization.CultureInfo.InvariantCulture) } : [];
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(Time);
		if (log is not null)
		{
			_ = services.AddSingleton(log);
			_ = services.AddSingleton(typeof(ILogger<>), typeof(CapturingLogger<>));
		}

		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
		_ = services.AddNetTillerWithDefaultDrivers(options => Domain(options, mode, sessionCloseTimeout, readTimeout)).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Ssh).ConfigureGovernance(governance => governance.AddHashChainedAudit(destination));
		_ = services.AddNetTiller(options => Domain(options, mode, sessionCloseTimeout, readTimeout), LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForTelnetLike(), Telnet);
		Provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
	}

	/// <summary>Gets the fake clock of the container.</summary>
	/// <value>The clock.</value>
	internal ManualTimeProvider Time { get; } = new();

	/// <summary>Gets the factory of the transports of the default domain.</summary>
	/// <value>The factory.</value>
	internal RecordingTransportFactory Ssh { get; }

	/// <summary>Gets the factory of the transports of the <c>lab</c> domain.</summary>
	/// <value>The factory.</value>
	internal RecordingTransportFactory Telnet { get; }

	/// <summary>Gets the container.</summary>
	/// <value>The container.</value>
	internal ServiceProvider Provider { get; }

	/// <summary>Gets the client of the default domain.</summary>
	/// <value>The client.</value>
	internal INetTillerClient Client => Provider.GetRequiredService<INetTillerClient>();

	/// <summary>Gets the client of the <c>lab</c> domain.</summary>
	/// <value>The client.</value>
	internal INetTillerClient LabClient => Provider.GetRequiredKeyedService<INetTillerClient>(LAB);

	/// <summary>Gets the status of the chain.</summary>
	/// <value>The status.</value>
	internal IAuditChainStatus Status => Provider.GetRequiredService<IAuditChainStatus>();

	/// <summary>Creates the target of a device.</summary>
	/// <param name="host">The host.</param>
	/// <param name="deviceType">The device type of the target, or <see langword="null"/> for the one of the domain (<c>linux</c>).</param>
	/// <returns>The target.</returns>
	internal static DeviceTarget Target(string host = "router-1.example.net", string? deviceType = null) => new(host, DeviceType: deviceType) { Actor = new OperationActor("alice", ["netops"]) };

	/// <inheritdoc/>
	public void Dispose() => Provider.Dispose();

	private static void Domain(NetTillerOptions options, AuditFailureMode mode, TimeSpan? sessionCloseTimeout, TimeSpan? readTimeout)
	{
		if (readTimeout is { } wait)
		{
			options.ReadTimeout = wait;
		}

		if (sessionCloseTimeout is { } bound)
		{
			options.SessionCloseTimeout = bound;
		}

		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "chain-test-password";
		options.SessionAcquireTimeout = TimeSpan.Zero;
		options.AuditFailureMode = mode;
	}
}
