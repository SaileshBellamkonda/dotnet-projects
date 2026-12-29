// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// A container with the client of NetTiller, the default drivers, scripted devices and the governance that a test wants, in the default credential domain (reached over a protocol like SSH) and in a domain named <c>lab</c> (reached over a protocol like Telnet).
/// </summary>
internal sealed class EngineRig : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Governance.PolicyEngine.Tests";

	/// <summary>The service key of the second credential domain.</summary>
	internal const string LAB = "lab";

	/// <summary>Initializes a new instance of the <see cref="EngineRig"/> class.</summary>
	/// <param name="governance">What the test does with the governance of the container.</param>
	/// <param name="configure">What the test does with the service collection before the container is built, or <see langword="null"/>.</param>
	internal EngineRig(Action<IGovernanceBuilder> governance, Action<IServiceCollection>? configure = null)
	{
		Ssh = new RecordingTransportFactory(TestProtocols.SSH, Time);
		Telnet = new RecordingTransportFactory(TestProtocols.TELNET, Time);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(Time);
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.Configure<PolicyEngineOptions>(static options => options.MatchTimeout = PolicyRules.MATCH_TIMEOUT);
		configure?.Invoke(services);
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Ssh).ConfigureGovernance(governance);
		_ = services.AddNetTiller(Domain, LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForTelnetLike(), Telnet);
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

	/// <summary>Creates the target of a device.</summary>
	/// <param name="host">The host.</param>
	/// <param name="roles">The roles of the actor, or <see langword="null"/> for an anonymous caller.</param>
	/// <param name="deviceType">The device type of the target, or <see langword="null"/> for the one of the domain (<c>linux</c>).</param>
	/// <returns>The target.</returns>
	internal static DeviceTarget Target(string host = PolicyRules.LONDON_HOST, IReadOnlyList<string>? roles = null, string? deviceType = null) => new(host, DeviceType: deviceType) { Actor = roles is null ? null : new OperationActor("alice", roles) };

	/// <inheritdoc/>
	public void Dispose() => Provider.Dispose();

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "engine-test-password";
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}
}
