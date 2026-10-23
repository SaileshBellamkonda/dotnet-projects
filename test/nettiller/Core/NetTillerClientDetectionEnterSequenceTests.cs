// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Detection;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the Enter key of the session that <see cref="INetTillerClient.DetectDeviceTypeAsync"/> opens. The session is a generic one, which sends a line feed, so a router that does not take one is detected only when the target
/// carries its own sequence or the hint names a device type whose settings give one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientDetectionEnterSequenceTests : IDisposable
{
	private readonly ManualTimeProvider _time = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	private async Task<string?> EnterOfProbeAsync(DeviceTarget target, Action<NetTillerOptions>? configure = null, DeviceDriverRegistry? registry = null)
	{
		FakeDeviceSessionFactory sessions = new(_ => DetectionDevices.Linux.Attach(_time));
		ClientRig rig = new(configure, sessions: sessions, time: _time, registry: registry);
		_disposables.Add(rig);

		_ = await rig.Client.DetectDeviceTypeAsync(target, cancellationToken: Ct);

		DeviceConnectionOptions connection = Assert.Single(sessions.Connections);
		Assert.Equal("generic", connection.DeviceType);
		return connection.EnterSequence;
	}

	/// <summary>
	/// Verifies that the probe sends the sequence of the target, whatever the hint and the settings of the domain say.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithTheSettingOfTheTarget_UsesItForTheProbe()
	{
		// Arrange
		DeviceTarget target = new(ClientRig.HOST, DeviceType: "mikrotik_routeros") { EnterSequence = "LF" };

		// Act
		string? enter = await EnterOfProbeAsync(target, static o => o.EnterSequence = "CR", AllDrivers.Registry);

		// Assert
		Assert.Equal("\n", enter);
	}

	/// <summary>
	/// Verifies that without a setting of the target the hint decides: the probe sends what the hinted device type would send, which is the sequence of its driver when the domain sets none.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithAHint_UsesTheSequenceOfTheHintedDriver()
	{
		// Arrange
		DeviceTarget target = new(ClientRig.HOST, DeviceType: "mikrotik_routeros");

		// Act
		string? enter = await EnterOfProbeAsync(target, registry: AllDrivers.Registry);

		// Assert
		Assert.Equal("\r", enter);
	}

	/// <summary>
	/// Verifies that the entry of the map of the domain for the hinted device type, then the setting of the domain, win over the sequence of the hinted driver.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithAHint_UsesTheSettingsOfTheDomainBeforeTheDriver()
	{
		// Arrange
		DeviceTarget target = new(ClientRig.HOST, DeviceType: "mikrotik_routeros");

		// Act
		string? fromTheMap = await EnterOfProbeAsync(target, static o => o.EnterSequences["mikrotik_routeros"] = "LF", AllDrivers.Registry);
		string? fromTheDomain = await EnterOfProbeAsync(target, static o => o.EnterSequence = "CRLF", AllDrivers.Registry);

		// Assert
		Assert.Equal("\n", fromTheMap);
		Assert.Equal("\r\n", fromTheDomain);
	}

	/// <summary>
	/// Verifies that the sequence that the host set for the driver reaches the probe through the hint.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithAHint_UsesTheSequenceTheHostSetForTheDriver()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(DriverScopes.OWNER, DriverScopes.Definition("acme_os")).UpdateEnterSequence("acme_os", "CR"));
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Act
		string? enter = await EnterOfProbeAsync(new DeviceTarget(ClientRig.HOST, DeviceType: "acme_os"), registry: registry);

		// Assert
		Assert.Equal("\r", enter);
	}

	/// <summary>
	/// Verifies that with no hint, or a hint that no driver answers to, and no setting, the probe carries no sequence and the generic driver sends its line feed.
	/// </summary>
	/// <param name="deviceType">The device type of the target, or <see langword="null"/>.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("no_such_platform")]
	[InlineData("linux")]
	public async Task DetectDeviceTypeAsync_WithoutAUsableHint_LeavesTheSequenceToTheGenericDriver(string? deviceType)
	{
		// Act
		string? enter = await EnterOfProbeAsync(new DeviceTarget(ClientRig.HOST, DeviceType: deviceType), registry: AllDrivers.Registry);

		// Assert
		Assert.True(enter is null or "\n", enter);
	}

	/// <summary>
	/// Verifies that the setting of the domain reaches the probe when the target has no hint.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithoutAHint_UsesTheSettingOfTheDomain()
	{
		// Act
		string? enter = await EnterOfProbeAsync(new DeviceTarget(ClientRig.HOST), static o => o.EnterSequence = "CR", AllDrivers.Registry);

		// Assert
		Assert.Equal("\r", enter);
	}
}
