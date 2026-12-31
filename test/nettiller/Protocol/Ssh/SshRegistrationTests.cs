// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Registering the SSH transport on a NetTiller builder.
/// </summary>
public sealed class SshRegistrationTests
{
	private const string FINGERPRINT = "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789+/AbCdE";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public void UseSshProtocol_RegistersTheFactory_TheCapabilityProvider_AndTheValidator()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceTransportFactory[] factories = [.. provider.GetServices<IDeviceTransportFactory>()];

		IDeviceTransportFactory factory = Assert.Single(factories);
		Assert.Equal("ssh", factory.Name);
		Assert.Single(provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>());
		Assert.Single(provider.GetServices<IDeviceCapabilityProvider<IDeviceChannelProvider>>());
		Assert.Contains(provider.GetServices<IValidateOptions<SshOptions>>(), static validator => validator is SshOptionsValidator);
	}

	[Fact]
	public void UseSshProtocol_Twice_AddsNoSecondFactory_AndRunsBothCallbacksInOrder()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = builder.UseSshProtocol(static options => options.MaxConcurrentChannels = 5);
		_ = builder.UseSshProtocol(static options => options.KeepAliveInterval = TimeSpan.FromSeconds(3));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		Assert.Single(provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>());
		SshOptions options = provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue;
		Assert.Equal(5, options.MaxConcurrentChannels);
		Assert.Equal(TimeSpan.FromSeconds(3), options.KeepAliveInterval);
	}

	[Fact]
	public void UseSshProtocol_ForAKeyedDomain_RegistersAKeyedFactory_WithOptionsOfThatName()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(static options => options.MaxConcurrentChannels = 2);
		_ = services.AddNetTiller(serviceKey: "lab").UseSshProtocol(static options => options.MaxConcurrentChannels = 9);
		using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceTransportFactory unkeyed = Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		IDeviceTransportFactory? keyed = provider.GetKeyedService<IDeviceTransportFactory>("lab");

		Assert.NotNull(keyed);
		Assert.NotSame(unkeyed, keyed);
		Assert.Equal("ssh", keyed.Name);
		IOptionsMonitor<SshOptions> monitor = provider.GetRequiredService<IOptionsMonitor<SshOptions>>();
		Assert.Equal(2, monitor.CurrentValue.MaxConcurrentChannels);
		Assert.Equal(9, monitor.Get("lab").MaxConcurrentChannels);
		Assert.Single(provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>());
	}

	[Fact]
	public void UseSshProtocol_FromConfiguration_BindsEveryOption()
	{
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["NetTiller:Ssh:HostKeyVerification"] = "AcceptAny",
			["NetTiller:Ssh:KeepAliveInterval"] = "00:00:05",
			["NetTiller:Ssh:AllowKeyboardInteractive"] = "false",
			["NetTiller:Ssh:MaxConcurrentChannels"] = "7",
			["NetTiller:Ssh:HostKeyFingerprints:device.example@22"] = FINGERPRINT,
			["NetTiller:Ssh:JumpHost:Host"] = "bastion.example",
			["NetTiller:Ssh:JumpHost:Port"] = "2200",
			["NetTiller:Ssh:JumpHost:Username"] = "ops",
			["NetTiller:Ssh:JumpHost:Password"] = "pw",
		}).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol("NetTiller:Ssh");
		using ServiceProvider provider = services.BuildServiceProvider();

		SshOptions options = provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue;

		Assert.Equal(SshHostKeyVerificationMode.AcceptAny, options.HostKeyVerification);
		Assert.Equal(TimeSpan.FromSeconds(5), options.KeepAliveInterval);
		Assert.False(options.AllowKeyboardInteractive);
		Assert.Equal(7, options.MaxConcurrentChannels);
		Assert.Equal(FINGERPRINT, options.HostKeyFingerprints["device.example@22"]);
		Assert.Equal("bastion.example", options.JumpHost?.Host);
		Assert.Equal(2200, options.JumpHost?.Port);
		Assert.Equal("ops", options.JumpHost?.Username);
		Assert.True(HostKeyPins.Contains(options.HostKeyFingerprints, "device.example", 22));
	}

	[Fact]
	public void UseSshProtocol_RefusesBadArguments()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerSshBuilderExtensions.UseSshProtocol(null!));
		_ = Assert.Throws<ArgumentException>(() => builder.UseSshProtocol(" "));
	}

	[Fact]
	public void InvalidOptions_FailTheFirstUse_ListingEveryProblem()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(static options =>
		{
			options.MaxConcurrentChannels = 0;
			options.HostKeyFingerprints["device.example:22"] = "bad";
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue);

		Assert.Equal(2, failure.Failures.Count());
	}

	[Fact]
	public async Task ValidateOnStart_FailsTheStartOfTheHost()
	{
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Ssh:MaxConcurrentChannels"] = "0" }).Build();
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices((context, services) =>
			{
				_ = services.AddSingleton(configuration);
				_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true);
			})
			.Build();

		_ = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));
	}

	[Fact]
	public async Task Factory_ThatIsResolvedFromTheContainer_ConnectsWithItsOptions()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(options => options.HostKeyFingerprints[HostKeyPins.EndpointKey(CarrierServer.HOST, server.Port)] = server.FingerprintSha256);
		using ServiceProvider provider = services.BuildServiceProvider();
		IDeviceTransportFactory factory = provider.GetServices<IDeviceTransportFactory>().Single();

		await using IDeviceTransport transport = await factory.CreateAsync(SshHarness.Request(server), Ct);

		await AuthenticationScenarios.AssertShellAnswersAsync(transport, Ct);
	}

	[Fact]
	public async Task Factory_ReadsTheCurrentOptions_AtEveryConnect()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshOptions options = new();
		SshTransportFactory factory = new(() => options, SshHarness.Stack);

		// No pin yet: the options are read when the connection is made, so adding the pin afterwards makes the next connect work.
		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(async () => await factory.CreateAsync(SshHarness.Request(server), Ct));
		options.HostKeyFingerprints[HostKeyPins.EndpointKey(CarrierServer.HOST, server.Port)] = server.FingerprintSha256;
		await using IDeviceTransport transport = await factory.CreateAsync(SshHarness.Request(server), Ct);

		Assert.True(transport.IsAlive);
	}

	[Fact]
	public async Task Factory_RefusesAnInvalidRequest_BeforeOpeningAnything()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshTransportFactory factory = SshHarness.Factory(SshHarness.Pinned(server));
		DeviceTransportRequest invalid = SshHarness.Request(CarrierServer.HOST, 0);

		_ = await Assert.ThrowsAsync<ArgumentException>(async () => await factory.CreateAsync(invalid, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await factory.CreateAsync(null!, Ct));
		Assert.Equal(0, server.AcceptedConnections);
	}
}
