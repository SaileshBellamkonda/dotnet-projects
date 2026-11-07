// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// A container with the client of NetTiller, the default drivers and scripted devices, in the default credential domain (reached over a protocol like SSH) and in a domain named <c>lab</c> (reached over a protocol like Telnet), whose drivers scope is
/// configured by the test.
/// </summary>
internal sealed class ListsRig : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Governance.DenyLists.Tests";

	/// <summary>The service key of the second credential domain.</summary>
	internal const string LAB = "lab";

	/// <summary>Initializes a new instance of the <see cref="ListsRig"/> class.</summary>
	/// <param name="drivers">What the test does with the drivers scope of the container.</param>
	/// <param name="services">What the test adds to the services of the container after NetTiller is added, for example a second session write gate, or <see langword="null"/> for nothing.</param>
	internal ListsRig(Action<IDriversBuilder> drivers, Action<IServiceCollection>? services = null)
	{
		Ssh = new RecordingTransportFactory(TestProtocols.SSH, Time);
		Telnet = new RecordingTransportFactory(TestProtocols.TELNET, Time);
		ServiceCollection collection = new();
		_ = collection.AddSingleton<TimeProvider>(Time);
		_ = collection.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = collection.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Ssh).ConfigureDrivers(drivers);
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

	/// <summary>Gets the client of the default domain as the client that opens sessions.</summary>
	/// <value>The same client as <see cref="Client"/>.</value>
	internal INetTillerDeviceClient DeviceClient => Provider.GetRequiredService<INetTillerDeviceClient>();

	/// <summary>Gets the client of the <c>lab</c> domain as the client that opens sessions.</summary>
	/// <value>The same client as <see cref="LabClient"/>.</value>
	internal INetTillerDeviceClient LabDeviceClient => Provider.GetRequiredKeyedService<INetTillerDeviceClient>(LAB);

	/// <summary>Creates the target of a device.</summary>
	/// <param name="deviceType">The device type of the target.</param>
	/// <returns>The target.</returns>
	internal static DeviceTarget Target(string deviceType) => new("192.0.2.10", DeviceType: deviceType);

	/// <inheritdoc/>
	public void Dispose() => Provider.Dispose();

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "lists-test-password";
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}
}
