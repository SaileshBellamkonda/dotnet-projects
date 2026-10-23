// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Drivers.Linux;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// End-to-end tests of retrieving the configuration of a Linux host through the registration chain a host writes:
/// <c>AddNetTiller(...).ConfigureDrivers(...)</c> with a Linux driver that <c>UpdateLinuxDriver</c> gave a configuration command, then
/// <see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/> against a scripted session.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxDriverConfigurationChainTests
{
	private const string HOST = "device.example.com";

	private const string COMMAND = "cat /etc/ssh/sshd_config";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private ServiceProvider Build(ScriptedDeviceFarm farm, Action<INetTillerBuilder>? customize)
	{
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(farm.Factory);
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(static o =>
		{
			o.DeviceType = "linux";
			o.Username = "ops";
			o.Password = "device-password";
			o.Port = 22;
		}).UseSshLikeProtocol();
		customize?.Invoke(builder);
		return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
	}

	private ScriptedDeviceFarm NewFarm()
	{
		ScriptedDeviceFarm farm = new(_time)
		{
			ConfigureLinux = static shell => shell.Outputs[COMMAND] = ["Port 22", "PermitRootLogin no"],
		};
		return farm;
	}

	/// <summary>
	/// Verifies that a session opened through the client (<see cref="INetTillerClient.ExecuteAsync{T}"/>, which the DTFx activities use to read the
	/// raw configuration) gets the configured driver from the client's registry, so <see cref="DeviceSession.GetConfigAsync"/> returns the text
	/// exactly as the device printed it.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_SessionGetConfig_WithAConfiguredLinuxDriver_ReturnsTheRawText()
	{
		// Arrange
		ScriptedDeviceFarm farm = NewFarm();
		await using ServiceProvider provider = Build(farm, static builder => builder.ConfigureDrivers(static drivers =>
			drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = COMMAND)));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		string text = await client.ExecuteAsync(new DeviceTarget(HOST), (session, token) => session.GetConfigAsync(ConfigSource.Running, token), Ct);

		// Assert
		Assert.Contains("Port 22", text, StringComparison.Ordinal);
		Assert.Contains("PermitRootLogin no", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the whole chain: the customization registered on the builder reaches the session, and the client returns the
	/// output of the configured command as the running configuration.
	/// </summary>
	[Theory]
	[InlineData("linux")]
	public async Task GetConfigAsync_WithAConfiguredLinuxDriver_RunsTheConfiguredCommand(string deviceType)
	{
		// Arrange
		ScriptedDeviceFarm farm = NewFarm();
		await using ServiceProvider provider = Build(farm, static builder => builder.ConfigureDrivers(static drivers =>
			drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = COMMAND)));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		ConfigSnapshot snapshot = await client.GetConfigAsync(new DeviceTarget(HOST, DeviceType: deviceType), ConfigSource.Running, Ct);

		// Assert
		Assert.Contains("Port 22", snapshot.Text, StringComparison.Ordinal);
		Assert.Contains("PermitRootLogin no", snapshot.Text, StringComparison.Ordinal);
		Assert.Equal(ConfigSource.Running, snapshot.Source);
		Assert.Contains(COMMAND + "\n", farm.Factory.Transports[0].Writes);
	}

	/// <summary>
	/// Verifies that only the running configuration is available, also on a configured driver.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_StartupOnAConfiguredLinuxDriver_IsUnsupported()
	{
		// Arrange
		ScriptedDeviceFarm farm = NewFarm();
		await using ServiceProvider provider = Build(farm, static builder => builder.ConfigureDrivers(static drivers =>
			drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = COMMAND)));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act and Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.GetConfigAsync(new DeviceTarget(HOST), ConfigSource.Startup, Ct));
	}

	/// <summary>
	/// Verifies that without the customization the built-in Linux driver has no configuration command, so reading the configuration is unsupported.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithTheBuiltInLinuxDriver_IsUnsupported()
	{
		// Arrange
		ScriptedDeviceFarm farm = NewFarm();
		await using ServiceProvider provider = Build(farm, customize: null);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act and Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.GetConfigAsync(new DeviceTarget(HOST), ConfigSource.Running, Ct));
	}
}
