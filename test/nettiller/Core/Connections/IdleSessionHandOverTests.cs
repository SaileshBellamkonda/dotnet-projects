// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests name the experimental lease groups and use the endpoint double

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Verifies, over the container that <c>AddNetTiller</c> builds, that an idle pooled connection gives up its device slot to a caller of any other pool: the session pool of a command-line client, the pool of the endpoint requests and
/// those of another credential domain.
/// </summary>
/// <remarks>
/// <para>
/// Every device has one slot and no call waits for one, so a call that a pool does not make room for ends at once with <see cref="DeviceBusyException"/>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IdleSessionHandOverTests : IAsyncDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private const string DEVICE = "shared-device";

	private const string LAB = "lab";

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedTransportFactory _transports;

	private readonly InMemoryEndpointDevice _endpoint = new InMemoryEndpointDevice().Reply(static _ => true, "reply-fake");

	private readonly ServiceProvider _provider;

	public IdleSessionHandOverTests()
	{
		_transports = new ScriptedTransportFactory(TestProtocols.SSH, _time)
		{
			ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
		};

		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), _transports);
		_ = services.AddNetTiller(Domain, LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), _transports);
		_provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => new("device.example.com") { DeviceKey = DEVICE };

	public async ValueTask DisposeAsync() => await _provider.DisposeAsync();

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.SessionAcquireTimeout = TimeSpan.Zero;
		options.SessionPoolEnabled = true;
	}

	private INetTillerClient Client(string? domain) =>
		domain is null ? _provider.GetRequiredService<INetTillerClient>() : _provider.GetRequiredKeyedService<INetTillerClient>(domain);

	private IDeviceOperationRunner Runner(string? domain) =>
		domain is null ? _provider.GetRequiredService<IDeviceOperationRunner>() : _provider.GetRequiredKeyedService<IDeviceOperationRunner>(domain);

	private DeviceEndpointRequest Endpoint(string? group = EndpointLeaseGroups.Session) => new()
	{
		Target = Target with { Credentials = new DeviceCredentials { Token = "token-fake" } },
		Descriptor = new DeviceEndpointDescriptor { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, LeaseGroup = group },
		Connect = _endpoint.ConnectAsync,
		Reuse = true,
	};

	private async Task LeaveAnIdleEndpointAsync(string? domain, string? group = EndpointLeaseGroups.Session)
	{
		DeviceEndpointLease lease = await Runner(domain).OpenEndpointAsync(Endpoint(group), Ct);
		await lease.DisposeAsync();
	}

	/// <summary>Verifies that an endpoint of the group <c>session</c> gets the slot that an idle pooled command-line session holds, in the same credential domain and from another one.</summary>
	/// <param name="pooledDomain">The domain of the pooled session.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public async Task AnIdlePooledSession_GivesUpItsSlot_ToAnEndpointOfTheSessionGroup(string? pooledDomain)
	{
		// Arrange
		_ = await Client(pooledDomain).SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		ScriptedDeviceTransport pooled = Assert.Single(_transports.Transports);

		// Act
		await using DeviceEndpointLease lease = await Runner(null).OpenEndpointAsync(Endpoint(), Ct);

		// Assert
		Assert.True(pooled.Disposed);
	}

	/// <summary>Verifies that a command-line call gets the slot that an idle endpoint connection of the group <c>session</c> holds, whether the call takes part in the session pool or not.</summary>
	/// <param name="endpointDomain">The domain of the endpoint.</param>
	/// <param name="pooledCall">Whether the call that needs the slot takes part in the session pool.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(null, true)]
	[InlineData(null, false)]
	[InlineData(LAB, true)]
	public async Task AnIdleEndpoint_OfTheSessionGroup_GivesUpItsSlot_ToACommandLineCall(string? endpointDomain, bool pooledCall)
	{
		// Arrange
		await LeaveAnIdleEndpointAsync(endpointDomain);

		// Act
		bool served = pooledCall
			? (await Client(null).SendCommandAsync(Target, "uname -r", cancellationToken: Ct)).Output.Contains("6.8.0", StringComparison.Ordinal)
			: (await Client(null).TestConnectionAsync(Target, Ct)).Connected;

		// Assert
		Assert.True(served);
	}

	/// <summary>Verifies that the pooled command-line session of one credential domain gives up its slot to a call of another, which the cap of the device counts with it.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AnIdlePooledSession_GivesUpItsSlot_ToAnotherCredentialDomain()
	{
		// Arrange
		_ = await Client(LAB).SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		ScriptedDeviceTransport pooled = Assert.Single(_transports.Transports);

		// Act
		_ = await Client(null).SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.True(pooled.Disposed);
		Assert.Equal(2, _transports.Transports.Count);
	}

	/// <summary>Verifies that the idle endpoint connection of one credential domain gives up its slot to a request of another, in a group of a protocol's own too.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AnIdleEndpoint_GivesUpItsSlot_ToAnotherCredentialDomain()
	{
		// Arrange
		await LeaveAnIdleEndpointAsync(LAB, group: null);

		// Act
		await using DeviceEndpointLease lease = await Runner(null).OpenEndpointAsync(Endpoint(group: null), Ct);

		// Assert
		Assert.Equal(2, _endpoint.ConnectionsOpened);
	}
}
