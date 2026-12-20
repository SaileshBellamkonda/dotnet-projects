// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core;

public sealed partial class CoreNetTillerServiceCollectionExtensionsTests
{
	#region Builder extensions

	/// <summary>
	/// Verifies that without customization the registry holds the built-in drivers: it is built from the model that <c>AddNetTiller</c> seeded, key for key as the frozen default registry is, and it is not that registry.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_WithoutAnyCall_ResolvesARegistryOfTheBuiltInDrivers()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller().UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotSame(DeviceDriverRegistry.Default, registry);
		Assert.Equal(DeviceDriverRegistry.Default.DeviceTypes, registry.DeviceTypes);
		Assert.Equal(4, registry.DeviceTypes.Count);
		Assert.All((string[])["endpoint_only", "generic", "generic_termserver", "terminal_server"], key => Assert.True(registry.IsSupported(key), key));
		Assert.False(registry.IsSupported("linux"));
		Assert.False(registry.IsSupported("frr"));
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], key => Assert.False(registry.IsSupported(key), key));
		Assert.All((string[])["cisco_ios", "cisco_xe", "cisco_ioswlc", "cisco_xr", "cisco_nxos", "cisco_asa"], key => Assert.False(registry.IsSupported(key), key));
	}

	/// <summary>
	/// Verifies that a container with <c>AddNetTiller</c> alone holds no Linux driver: a command to a <c>linux</c> device is refused as an unsupported device type before anything connects, and a transfer of a file to one is refused the same way before the
	/// scripted farm is asked for a connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddNetTiller_WithoutTheLinuxDriver_RefusesACommandAndAFileTransferToALinuxDevice()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceTarget target = new(HOST, DeviceType: "linux");
		FileTransferRequest upload = new() { Direction = FileTransferDirection.Put, RemotePath = "/var/tmp/backup.tgz", Content = Encoding.ASCII.GetBytes("archive bytes") };

		// Act
		DeviceUnsupportedException command = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(target, "uname -r", cancellationToken: Ct));
		DeviceUnsupportedException transfer = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.TransferFileAsync(target, upload, Ct));

		// Assert
		Assert.Equal("Unsupported device type 'linux'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", command.Message);
		Assert.Equal(command.Message, transfer.Message);
		Assert.Empty(_farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that the verb of the Linux package puts the driver into the container, and with it the device type <c>linux</c> and the command set of its file transfer: the command that was refused without the driver reaches the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddLinuxDriver_OnTheDriversScope_MakesTheLinuxDeviceTypeAndItsCommandSetAvailable()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddLinuxDriver());
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST, DeviceType: "linux"), "uname -r", cancellationToken: Ct);
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotNull(result);
		Assert.Equal("linux", Assert.Single(_farm.Factory.Connections).DeviceType);
		Assert.Equal(5, registry.DeviceTypes.Count);
		Assert.True(registry.IsSupported("linux"));
		Assert.True(registry.TryGetFileTransferCommandSet("linux", out _));
		Assert.False(DeviceDriverRegistry.Default.IsSupported("linux"));
		Assert.False(registry.IsSupported("frr"));
	}

	/// <summary>
	/// Verifies that a container with <c>AddNetTiller</c> alone holds no FRR driver: a command to a <c>frr</c> device is refused as an unsupported device type before anything connects.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddNetTiller_WithoutTheFrrDriver_RefusesACommandToAFrrDevice()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceTarget target = new(HOST, DeviceType: "frr");

		// Act
		DeviceUnsupportedException command = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(target, "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal("Unsupported device type 'frr'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", command.Message);
		Assert.Empty(_farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that the verb of the Frr package puts the driver into the container, and with it the device type <c>frr</c>: the command that was refused without the driver reaches the scripted device, which answers it, and the driver adds no command set for file
	/// transfer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddFrrDriver_OnTheDriversScope_MakesTheFrrDeviceTypeAvailable()
	{
		// Arrange
		_farm.ConfigureFrr = static device => device.ShowOutputs["show version"] = ["FRRouting 10.7.1_git (n1) on Linux(6.8.0)."];
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddFrrDriver());
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST, DeviceType: "frr"), "show version", cancellationToken: Ct);
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Contains("FRRouting 10.7.1_git", result.Output, StringComparison.Ordinal);
		Assert.Equal("frr", Assert.Single(_farm.Factory.Connections).DeviceType);
		Assert.Equal(5, registry.DeviceTypes.Count);
		Assert.True(registry.IsSupported("frr"));
		Assert.False(registry.IsSupported("linux"));
		Assert.False(registry.TryGetFileTransferCommandSet("frr", out _));
		Assert.False(DeviceDriverRegistry.Default.IsSupported("frr"));
	}

	/// <summary>
	/// Verifies that a container with <c>AddNetTiller</c> alone holds no VyOS driver: a command to a <c>vyos</c> device, and to a device of each of its two aliases, is refused as an unsupported device type before anything connects.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public async Task AddNetTiller_WithoutTheVyosDriver_RefusesACommandToAVyosDevice(string deviceType)
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceTarget target = new(HOST, DeviceType: deviceType);

		// Act
		DeviceUnsupportedException command = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(target, "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal($"Unsupported device type '{deviceType}'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", command.Message);
		Assert.Empty(_farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that the verb of the Vyos package puts the driver into the container, and with it the device types <c>vyos</c>, <c>vyatta_vyos</c> and <c>brocade_vyos</c>: the command that was refused without the driver reaches the scripted device, which answers it,
	/// and the driver adds no command set for file transfer.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public async Task AddVyosDriver_OnTheDriversScope_MakesTheThreeVyosDeviceTypesAvailable(string deviceType)
	{
		// Arrange
		_farm.ConfigureVyos = static device => device.ShowOutputs["show version"] = ["Version:          VyOS 2026.03"];
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddVyosDriver());
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST, DeviceType: deviceType), "show version", cancellationToken: Ct);
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Contains("VyOS 2026.03", result.Output, StringComparison.Ordinal);
		Assert.Equal(deviceType, Assert.Single(_farm.Factory.Connections).DeviceType);
		Assert.Single(_farm.VyosDevices);
		Assert.Equal(7, registry.DeviceTypes.Count);
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], key => Assert.True(registry.IsSupported(key), key));
		Assert.False(registry.IsSupported("linux"));
		Assert.False(registry.TryGetFileTransferCommandSet("vyos", out _));
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], static key => Assert.False(DeviceDriverRegistry.Default.IsSupported(key), key));
	}

	/// <summary>
	/// Verifies that ConfigureDrivers adds a device type on a copy of the built-in set and leaves the shared default untouched.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_AddsADeviceTypeWithoutChangingTheDefaultRegistry()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller().UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddDriver("custom_linux", static () => new TerminalServerDriver()));
		ServiceProvider provider = Build(services);

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotSame(DeviceDriverRegistry.Default, registry);
		Assert.True(registry.IsSupported("custom_linux"));
		Assert.False(registry.IsSupported("custom_linux_ssh"));
		Assert.True(registry.IsSupported("generic"));
		Assert.False(DeviceDriverRegistry.Default.IsSupported("custom_linux"));
	}

	/// <summary>
	/// Verifies that customizations from every builder, keyed or not, apply to the one shared registry, in registration order.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_FromSeveralBuilders_AppliesToTheSharedRegistryInOrder()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers().UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddDriver("shared_type", static () => new TerminalServerDriver()));
		services.AddNetTiller(serviceKey: "lab").UseSshLikeProtocol().ConfigureDrivers(static drivers =>
		{
			drivers.RemoveDriver("shared_type");
			drivers.AddDriver("lab_type", static () => new TerminalServerDriver());
		});
		ServiceProvider provider = Build(services);

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.False(registry.IsSupported("shared_type"));
		Assert.True(registry.IsSupported("lab_type"));
	}

	/// <summary>
	/// Verifies that a custom device type is usable through the client end to end.
	/// </summary>
	[Fact]
	public async Task ConfigureDrivers_CustomDeviceType_IsUsableThroughTheClient()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(Domain("default-user")).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddDriver("custom_linux", static () => AllDrivers.Registry.Resolve("linux")));
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST, DeviceType: "custom_linux"), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.NotNull(result);
		Assert.Equal("custom_linux", _farm.Factory.Connections[0].DeviceType);
	}

	/// <summary>
	/// Verifies that a registry registered by the application before AddNetTiller is kept and the customizations are ignored.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_WithAPreRegisteredRegistry_KeepsTheApplicationsRegistry()
	{
		// Arrange
		DeviceDriverRegistry own = DeviceDriverRegistry.CreateEmptyBuilder().Add("only_type", static () => new TerminalServerDriver()).Build();
		ServiceCollection services = NewServices();
		services.AddSingleton(own);
		services.AddNetTiller().UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddDriver("ignored_type", static () => new TerminalServerDriver()));
		ServiceProvider provider = Build(services);

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Same(own, registry);
		Assert.False(registry.IsSupported("ignored_type"));
	}

	/// <summary>
	/// Verifies that UseOutputParser registers the parser as a singleton, replaces an earlier registration, and returns the builder.
	/// </summary>
	[Fact]
	public void UseOutputParser_ReplacesAnEarlierParserAndReturnsTheBuilder()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton<ICliOutputParser>(new FakeParser());
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseSshLikeProtocol();

		// Act
		INetTillerBuilder returned = builder.UseOutputParser<OtherParser>();
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Same(builder, returned);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		Assert.IsType<OtherParser>(parser);
		Assert.Same(parser, provider.GetRequiredService<ICliOutputParser>());
		Assert.Equal(1, Count<ICliOutputParser>(services));
	}

	/// <summary>
	/// Verifies that a keyed UseOutputParser registers for its own key only.
	/// </summary>
	[Fact]
	public void UseOutputParser_OnAKeyedBuilder_RegistersForThatKeyOnly()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").UseSshLikeProtocol().UseOutputParser<OtherParser>();
		ServiceProvider provider = Build(services);

		// Act & Assert
		Assert.IsType<OtherParser>(provider.GetRequiredKeyedService<ICliOutputParser>("lab"));
		Assert.Null(provider.GetService<ICliOutputParser>());
	}

	/// <summary>
	/// Verifies that UseCredentialProvider registers a singleton provider for the credential domain and replaces an earlier one.
	/// </summary>
	[Fact]
	public void UseCredentialProvider_ReplacesAnEarlierProviderPerDomain()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton<IDeviceCredentialProvider>(new RecordingCredentialProvider(null));
		services.AddNetTillerWithDefaultDrivers().UseSshLikeProtocol().UseCredentialProvider<StaticCredentialProvider>();
		services.AddNetTiller(serviceKey: "lab").UseSshLikeProtocol().UseCredentialProvider<StaticCredentialProvider>();
		ServiceProvider provider = Build(services);

		// Act
		IDeviceCredentialProvider defaultProvider = provider.GetRequiredService<IDeviceCredentialProvider>();
		IDeviceCredentialProvider labProvider = provider.GetRequiredKeyedService<IDeviceCredentialProvider>("lab");

		// Assert
		Assert.IsType<StaticCredentialProvider>(defaultProvider);
		Assert.IsType<StaticCredentialProvider>(labProvider);
		Assert.NotSame(defaultProvider, labProvider);
		Assert.Equal(1, Count<IDeviceCredentialProvider>(services));
	}

	/// <summary>
	/// Verifies that the credential provider registered with UseCredentialProvider supplies the credentials.
	/// </summary>
	[Fact]
	public async Task UseCredentialProvider_SuppliesTheCredentialsOfTheClient()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(Domain("options-user")).UseSshLikeProtocol().UseCredentialProvider<StaticCredentialProvider>();
		ServiceProvider provider = Build(services);

		// Act
		await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("static-user", _farm.Factory.Connections[0].Username);
	}

	#endregion
}
