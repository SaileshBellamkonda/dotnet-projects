// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the shell-less platform and the operation runner are experimental

using GoldBull.NetTiller.Core.Operations;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Tests of the built-in device type of a device without a shell, <c>endpoint_only</c>, and of the description that says so (<see cref="PlatformDescriptor.HasNoShell"/>): it validates, no session protocol reaches it and the
/// endpoint of a protocol that brings its own connection does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndpointOnlyPlatformTests
{
	private const string KEY = "endpoint_only";

	private const string REFUSAL = "This device type has no shell, so it takes no session protocol. Use a client of one of its endpoint protocols, or another device type.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static PlatformDescriptor Shellless => new() { Name = "acme_pdu", HasNoShell = true, AcceptedLogins = [] };

	/// <summary>
	/// Verifies that the registry of the library alone holds the device type, described as a platform without a shell: no login style and nothing that only a command line has.
	/// </summary>
	[Fact]
	public void TheBuiltInRegistry_HoldsTheDeviceType_WithoutAnyCommandLine()
	{
		// Act
		bool found = DeviceDriverRegistry.Default.TryGetPlatform(KEY, out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.Equal(KEY, platform!.Name);
		Assert.Empty(platform.Aliases);
		Assert.True(platform.HasNoShell);
		Assert.Empty(platform.AcceptedLogins);
		Assert.Empty(platform.Setup);
		Assert.Null(platform.Config);
		Assert.Null(platform.Enable);
		Assert.Empty(platform.Detection);
		Assert.Empty(platform.Validate());
	}

	/// <summary>
	/// Verifies that the container of a host holds the device type without any driver verb.
	/// </summary>
	[Fact]
	public void AddNetTiller_HoldsTheDeviceType()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.True(provider.GetRequiredService<DeviceDriverRegistry>().IsSupported(KEY));
	}

	/// <summary>
	/// Verifies that a package can describe a device without a shell of its own.
	/// </summary>
	[Fact]
	public void Validate_APlatformWithoutAShell_IsValid() => Assert.Empty(Shellless.Validate());

	/// <summary>
	/// Verifies that a platform without a shell states nothing that only a command line has; each such member is reported.
	/// </summary>
	/// <param name="member">The member that is set.</param>
	[Theory]
	[InlineData(nameof(PlatformDescriptor.AcceptedLogins))]
	[InlineData(nameof(PlatformDescriptor.DialogLogin))]
	[InlineData(nameof(PlatformDescriptor.Setup))]
	[InlineData(nameof(PlatformDescriptor.Enable))]
	[InlineData(nameof(PlatformDescriptor.Config))]
	[InlineData(nameof(PlatformDescriptor.ErrorPatterns))]
	[InlineData(nameof(PlatformDescriptor.Save))]
	[InlineData(nameof(PlatformDescriptor.Retrieval))]
	[InlineData(nameof(PlatformDescriptor.Detection))]
	[InlineData(nameof(PlatformDescriptor.FileTransferPlatform))]
	[InlineData(nameof(PlatformDescriptor.SupportsMultipleChannels))]
	public void Validate_APlatformWithoutAShell_ThatStatesACommandLine_ReportsIt(string member)
	{
		// Arrange
		PlatformDescriptor generic = DeviceDriverRegistry.Default.TryGetPlatform("generic", out PlatformDescriptor? found) ? found : throw new InvalidOperationException();
		PlatformDescriptor descriptor = member switch
		{
			nameof(PlatformDescriptor.AcceptedLogins) => Shellless with { AcceptedLogins = generic.AcceptedLogins },
			nameof(PlatformDescriptor.DialogLogin) => Shellless with { DialogLogin = new DialogLoginSpec() },
			nameof(PlatformDescriptor.Setup) => Shellless with { Setup = [new SetupStep { Command = "terminal length 0" }] },
			nameof(PlatformDescriptor.Enable) => Shellless with { Enable = new EnableSpec { Command = "enable", SecretPattern = "word", ExitCommand = "disable" } },
			nameof(PlatformDescriptor.Config) => Shellless with { Config = new ConfigSpec() },
			nameof(PlatformDescriptor.ErrorPatterns) => Shellless with { ErrorPatterns = [new ErrorPattern { Pattern = "^%", Origin = PatternOrigin.Documentation, Source = "test" }] },
			nameof(PlatformDescriptor.Save) => Shellless with { Save = new SaveSpec { Command = "write" } },
			nameof(PlatformDescriptor.Retrieval) => Shellless with { Retrieval = new ConfigRetrievalSpec { RunningCommand = "show" } },
			nameof(PlatformDescriptor.Detection) => Shellless with { Detection = [new DetectionSignature { Pattern = "acme" }] },
			nameof(PlatformDescriptor.FileTransferPlatform) => Shellless with { FileTransferPlatform = "acme_pdu" },
			_ => Shellless with { SupportsMultipleChannels = true },
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Contains(violations, violation => violation.Path == member && violation.Message == "A platform without a shell has none of this.");
	}

	/// <summary>
	/// Verifies that a command to the device type is refused with a fixed text, over a session protocol and in a domain that selected none, and that nothing connects.
	/// </summary>
	/// <param name="selected">Whether the domain selected a session protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ACommandToTheDeviceType_IsRefused(bool selected)
	{
		// Arrange
		ScriptedDeviceFarm farm = new(new ManualTimeProvider());
		ServiceCollection services = new();
		services.Replace(ServiceDescriptor.Singleton<IDeviceSessionFactory>(farm.Factory));
		INetTillerBuilder builder = services.AddNetTiller(static options =>
		{
			options.Username = "operator";
			options.Password = "password-fake";
		});
		if (selected)
		{
			_ = builder.UseSshLikeProtocol();
		}

		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(new DeviceTarget("device.example", DeviceType: KEY), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(REFUSAL, refusal.Message);
		Assert.Empty(farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that the configuration calls are refused as well, and that nothing connects.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AConfigurationCallToTheDeviceType_IsRefused()
	{
		// Arrange
		ScriptedDeviceFarm farm = new(new ManualTimeProvider());
		ServiceCollection services = new();
		services.Replace(ServiceDescriptor.Singleton<IDeviceSessionFactory>(farm.Factory));
		_ = services.AddNetTiller(static options =>
		{
			options.Username = "operator";
			options.Password = "password-fake";
		}).UseSshLikeProtocol();
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceTarget target = new("device.example", DeviceType: KEY);

		// Act & Assert
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.GetConfigAsync(target, cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendConfigAsync(target, ["hostname lab"], cancellationToken: Ct));
		Assert.Empty(farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that the endpoint of a protocol with a connection of its own opens on the device type although a session protocol is selected: the platform is not asked whether it accepts that protocol.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AnEndpointOfItsOwnConnection_OpensOnTheDeviceType()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IDeviceOperationRunner runner = rig.Build(static services => services.AddNetTiller().UseSshLikeProtocol()).GetRequiredService<IDeviceOperationRunner>();
		DeviceEndpointRequest request = rig.NewRequest();
		request = request with { Target = request.Target with { DeviceType = KEY } };

		// Act
		await using DeviceEndpointLease lease = await runner.OpenEndpointAsync(request, Ct);

		// Assert
		Assert.Equal(EndpointCarrier.Own, request.Descriptor.Carrier);
		Assert.Equal(KEY, lease.Endpoint.DeviceType);
	}
}
