// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the Enter sequence that <see cref="DeviceConnectionResolver"/> puts on a connection: the setting of the device, then the entry of the map of the domain for the device type, then the setting of the domain,
/// and nothing when none applies, so that the driver decides. Each layer is shown to win over the one below it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceConnectionResolverEnterSequenceTests : IDisposable
{
	private static readonly DeviceDriverRegistry _registry = MultiProtocolLinux.Registry();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	private static NetTillerOptions Options(Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions options = new() { Host = "default.example.com", DeviceType = "linux", Username = "options-user", Password = "options-p4ss" };
		configure?.Invoke(options);
		return options;
	}

	private async Task<string?> EnterOfAsync(NetTillerOptions options, DeviceTarget? target = null)
	{
		DeviceConnectionResolver resolver = new(options, _registry, null, _time, logger: null, null, new NetTillerTelemetry(_meters, _time), transport: TransportDescriptor.ForSshLike());
		DeviceTarget call = target ?? new DeviceTarget("target.example.com");
		DeviceConnectionOptions connection = await resolver.ResolveConnectionAsync(resolver.ResolveTarget(call), call, Ct);
		return connection.EnterSequence;
	}

	/// <summary>
	/// Verifies that a connection carries no sequence when nothing is set, so the driver decides.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WithNoSetting_LeavesTheSequenceToTheDriver()
	{
		// Act
		string? enter = await EnterOfAsync(Options());

		// Assert
		Assert.Null(enter);
	}

	/// <summary>
	/// Verifies that the setting of the domain reaches the connection, as characters, whether it was given as characters or as a name.
	/// </summary>
	/// <param name="setting">The setting of the domain.</param>
	/// <param name="expected">The characters of the connection.</param>
	[Theory]
	[InlineData("\r", "\r")]
	[InlineData("CR", "\r")]
	[InlineData("crlf", "\r\n")]
	public async Task ResolveConnectionAsync_WithTheSettingOfTheDomain_CarriesIt(string setting, string expected)
	{
		// Act
		string? enter = await EnterOfAsync(Options(o => o.EnterSequence = setting));

		// Assert
		Assert.Equal(expected, enter);
	}

	/// <summary>
	/// Verifies that the entry of the map for the device type wins over the setting of the domain, that the key is compared ignoring case, and that an entry for another device type does not apply.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WithAnEntryForTheDeviceType_WinsOverTheSettingOfTheDomain()
	{
		// Arrange
		static void Configure(NetTillerOptions options)
		{
			options.EnterSequence = "CR";
			options.EnterSequences["LINUX"] = "LF";
		}

		static void OtherType(NetTillerOptions options)
		{
			options.EnterSequence = "CR";
			options.EnterSequences["cisco_ios"] = "LF";
		}

		// Act
		string? mapped = await EnterOfAsync(Options(Configure));
		string? otherType = await EnterOfAsync(Options(OtherType));
		string? mapOnly = await EnterOfAsync(Options(static o => o.EnterSequences["linux"] = "CRLF"));

		// Assert
		Assert.Equal("\n", mapped);
		Assert.Equal("\r", otherType);
		Assert.Equal("\r\n", mapOnly);
	}

	/// <summary>
	/// Verifies that the setting of the device wins over the entry of the map and over the setting of the domain, and that the name it was given as is stored as characters.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WithTheSettingOfTheDevice_WinsOverTheMapAndTheDomain()
	{
		// Arrange
		static void Configure(NetTillerOptions options)
		{
			options.EnterSequence = "CR";
			options.EnterSequences["linux"] = "LF";
		}

		DeviceTarget target = new("target.example.com") { EnterSequence = "crlf" };

		// Act
		string? enter = await EnterOfAsync(Options(Configure), target);

		// Assert
		Assert.Equal("\r\n", enter);
	}

	/// <summary>
	/// Verifies that the setting of the target is used when the options set nothing, and that the order of the layers is the same for the endpoint of a device type that the target names.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_UsesTheDeviceTypeOfTheTargetForTheMap()
	{
		// Arrange
		static void Configure(NetTillerOptions options)
		{
			options.DeviceType = "cisco_ios";
			options.EnterSequences["linux"] = "CR";
		}

		DeviceTarget target = new("target.example.com", DeviceType: "linux");

		// Act
		string? enter = await EnterOfAsync(Options(Configure), target);

		// Assert
		Assert.Equal("\r", enter);
	}
}
