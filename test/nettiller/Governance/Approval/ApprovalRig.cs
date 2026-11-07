// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// A container with the client of NetTiller, the default drivers, scripted devices and the governance that a test wants, in the default credential domain (reached over a protocol like SSH) and in a domain named <c>lab</c> (reached over a protocol like Telnet). The container has no
/// configuration, because the package needs none, and its clock is a fake clock, so a test drives the timeout of an approval by advancing it.
/// </summary>
internal sealed class ApprovalRig : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Governance.Approval.Tests";

	/// <summary>The service key of the second credential domain.</summary>
	internal const string LAB = "lab";

	/// <summary>The host of the devices of the tests.</summary>
	internal const string HOST = "192.0.2.10";

	/// <summary>Initializes a new instance of the <see cref="ApprovalRig"/> class.</summary>
	/// <param name="governance">What the test does with the governance of the container.</param>
	/// <param name="services">What the test adds to the services of the container after NetTiller is added, for example a command policy that asks for approval, or <see langword="null"/> for nothing.</param>
	internal ApprovalRig(Action<IGovernanceBuilder> governance, Action<IServiceCollection>? services = null)
	{
		Ssh = new RecordingTransportFactory(TestProtocols.SSH, Time);
		Telnet = new RecordingTransportFactory(TestProtocols.TELNET, Time);
		ServiceCollection collection = new();
		_ = collection.AddSingleton<TimeProvider>(Time);
		_ = collection.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Ssh).ConfigureGovernance(governance);
		_ = collection.AddNetTiller(Domain, LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForTelnetLike(), Telnet);
		services?.Invoke(collection);
		Provider = collection.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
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
	/// <param name="actor">The identity of the actor, or <see langword="null"/> for an anonymous caller.</param>
	/// <returns>The target.</returns>
	internal static DeviceTarget Target(string? actor = null) => new(HOST) { Actor = actor is null ? null : new OperationActor(actor, ["netops"]) };

	/// <inheritdoc/>
	public void Dispose() => Provider.Dispose();

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "approval-test-password";
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}
}
