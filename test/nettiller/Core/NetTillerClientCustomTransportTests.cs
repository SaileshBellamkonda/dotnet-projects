// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of a custom transport that the credential domain selects: the host registers the platform and the transport factory, the protocol of the domain names the transport, and the selection is the consent to use it.
/// This is the path that the direct open of a transport by name, which the registration tests also cover, does not take.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientCustomTransportTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly ManualTimeProvider _time = new();

	private readonly TelemetryMeterFactory _meters = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_meters.Dispose();
	}

	private ServiceProvider Build(Action<IServiceCollection> register, IConfiguration? configuration = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<IConfiguration>(configuration ?? new ConfigurationBuilder().Build());
		register(services);
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private ScriptedTransportFactory Scripted(string name) => new(name, _time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };

	private ServiceProvider BuildDomain(ScriptedTransportFactory acme, string? key) =>
		Build(services => services
			.AddNetTillerWithDefaultDrivers(

				// A busy device fails at once: nothing advances the fake clock that a wait would be measured on.
				static o => o.SessionAcquireTimeout = TimeSpan.Zero,
				key)
			.ConfigureDrivers(static drivers => drivers.Add(TestDriverDefinitions.OWNER, new DriverDefinition(TestDriverDefinitions.GROUP, CustomTransport.Descriptor, static platform => new DescriptorDriver(platform))))
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(CustomTransport.NAME), acme));

	/// <summary>
	/// Verifies that a custom protocol that a credential domain selects with its verb is used with no option set, for the default domain and for a keyed one: the selection is the consent. The factory of the protocol is asked once
	/// with the port, the device type and no credential the domain was not given.
	/// </summary>
	/// <param name="keyed">Whether the domain has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ACustomProtocolSelectedWithItsVerb_IsUsedWithNoOptionSet(bool keyed)
	{
		// Arrange
		ScriptedTransportFactory acme = Scripted(CustomTransport.NAME);
		using ServiceProvider provider = BuildDomain(acme, keyed ? "lab" : null);
		INetTillerClient client = keyed ? provider.GetRequiredKeyedService<INetTillerClient>("lab") : provider.GetRequiredService<INetTillerClient>();

		// Act
		CommandResult result = await client.SendCommandAsync(CustomTransport.Target(), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		DeviceTransportRequest request = Assert.Single(acme.Requests);
		Assert.Equal(4000, request.Port);
		Assert.Equal(CustomTransport.KEY, request.DeviceType);
		Assert.Null(request.Username);
	}

	/// <summary>
	/// Verifies that a configuration that still holds the key of the consent option that was removed binds without a failure, with start-up validation on and with every other key bound, and has no effect: the custom protocol that the domain
	/// selected with its verb is used although the key says no.
	/// </summary>
	[Fact]
	public async Task AConfigurationHoldingTheRemovedConsentKey_BindsWithoutEffect()
	{
		// Arrange
		ScriptedTransportFactory acme = Scripted(CustomTransport.NAME);
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["NetTiller:AllowCustomTransports"] = "false",
				["NetTiller:SessionAcquireTimeout"] = "00:00:07",
			})
			.Build();
		using ServiceProvider provider = Build(
			services => services
				.AddNetTiller("NetTiller", validateOptionsOnStart: true)
				.ConfigureDrivers(static drivers => drivers.Add(TestDriverDefinitions.OWNER, new DriverDefinition(TestDriverDefinitions.GROUP, CustomTransport.Descriptor, static platform => new DescriptorDriver(platform))))
				.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(CustomTransport.NAME), acme),
			configuration);

		// Act
		provider.GetRequiredService<IStartupValidator>().Validate();
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(CustomTransport.Target(), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(7), options.SessionAcquireTimeout);
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		_ = Assert.Single(acme.Requests);
	}

	/// <summary>
	/// Verifies that a domain that selected a custom protocol whose login style the platform of the device type does not accept is refused with the fixed text of the driver, and that the factory of the protocol is never asked.
	/// </summary>
	[Fact]
	public async Task AProtocolWhoseLoginStyleThePlatformDoesNotAccept_IsRefusedBeforeTheFactoryIsAsked()
	{
		// Arrange
		ScriptedTransportFactory other = Scripted("another");
		using ServiceProvider provider = Build(services => services
			.AddNetTillerWithDefaultDrivers()
			.ConfigureDrivers(static drivers => drivers.Add(TestDriverDefinitions.OWNER, new DriverDefinition(TestDriverDefinitions.GROUP, CustomTransport.Descriptor, static platform => new DescriptorDriver(platform))))
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom("another") with { Login = TransportLoginStyle.InBandDialog }, other));

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(CustomTransport.Target(), "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(ProtocolSupport.NOT_SUPPORTED, failure.Message);
		Assert.Empty(other.Requests);
	}

	/// <summary>
	/// Verifies that a device type of a custom protocol without a port is refused before the transport is asked for anything, because the library has no default port for it.
	/// </summary>
	[Fact]
	public async Task ACustomProtocolWithoutAPort_IsRefusedBeforeAnythingIsOpened()
	{
		// Arrange
		ScriptedTransportFactory acme = Scripted(CustomTransport.NAME);
		using ServiceProvider provider = BuildDomain(acme, key: null);
		DeviceTarget target = new("device.example.com", DeviceType: CustomTransport.KEY);

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains("no default port", failure.Message, StringComparison.Ordinal);
		Assert.Empty(acme.Requests);
	}

	/// <summary>
	/// Verifies that a file transfer to a device type of a custom protocol is not refused by the plan (only Telnet has no file channel by its nature), and that when no capability provider serves the connection the transfer
	/// ends with the refusal that says the connection offers no file channel.
	/// </summary>
	[Fact]
	public async Task ATransferOverACustomProtocol_NeedsAFileChannelFromACapabilityProvider()
	{
		// Arrange
		ScriptedTransportFactory acme = Scripted(CustomTransport.NAME);
		using ServiceProvider provider = BuildDomain(acme, key: null);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = "/tmp/image.bin", Content = new ReadOnlyMemory<byte>([1, 2, 3]) };

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().TransferFileAsync(CustomTransport.Target(), request, Ct));

		// Assert
		Assert.Contains("offers no file channel", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Telnet", failure.Message, StringComparison.Ordinal);
	}
}
