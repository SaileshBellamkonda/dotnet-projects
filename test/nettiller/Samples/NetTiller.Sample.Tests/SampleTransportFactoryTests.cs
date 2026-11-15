// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The factory of the sample transport: its name, what it refuses before it connects to anything, the fixed messages of those refusals, and what it opens.
/// </summary>
public sealed class SampleTransportFactoryTests
{
	private const string SECRET_HOST = "host-that-must-not-be-quoted.example.com";

	private const string SECRET_PASSWORD = "password-that-must-not-be-quoted";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTransportRequest Request(int port = 4000, bool openShell = true, string host = SECRET_HOST) => new()
	{
		Host = host,
		Port = port,
		DeviceType = SampleNames.DEVICE_TYPE,
		OpenShell = openShell,
		Username = "operator",
		Password = SECRET_PASSWORD,
	};

	[Fact]
	public void Name_IsTheNameOfTheTransport_AndTheKeyOfTheDescriptorIsIt()
	{
		SampleTransportFactory factory = new(new LoopbackDevice());

		Assert.Equal("sample", factory.Name);
		Assert.Equal(SampleTransportFactory.TRANSPORT_NAME, factory.Name);
		Assert.Equal("sample", SampleTransportFactory.Descriptor.Key);
	}

	[Fact]
	public void Constructor_WithoutADevice_Throws() => _ = Assert.Throws<ArgumentNullException>(static () => new SampleTransportFactory(null!));

	[Fact]
	public async Task CreateAsync_WithoutARequest_Throws()
	{
		SampleTransportFactory factory = new(new LoopbackDevice());

		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await factory.CreateAsync(null!, Ct));
	}

	[Fact]
	public async Task CreateAsync_WithoutAShell_IsRefusedWithAFixedMessage_AndConnectsToNothing()
	{
		LoopbackDevice device = new();
		SampleTransportFactory factory = new(device);

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await factory.CreateAsync(Request(openShell: false), Ct));

		Assert.Equal(SampleTransportFactory.NO_SHELL_MESSAGE, failure.Message);
		Assert.DoesNotContain(SECRET_HOST, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, device.Connections);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(65536)]
	public async Task CreateAsync_WithoutAUsablePort_IsRefusedWithAFixedMessage_AndConnectsToNothing(int port)
	{
		LoopbackDevice device = new();
		SampleTransportFactory factory = new(device);

		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(async () => await factory.CreateAsync(Request(port), Ct));

		Assert.StartsWith("Port: must be from 1 to 65535.", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_HOST, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, device.Connections);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(60)]
	public async Task CreateAsync_WithoutAUsableCloseTimeout_IsRefusedWithAFixedMessage_AndConnectsToNothing(int days)
	{
		LoopbackDevice device = new();
		SampleTransportFactory factory = new(device);
		DeviceTransportRequest request = new()
		{
			Host = SECRET_HOST,
			Port = 4000,
			DeviceType = SampleNames.DEVICE_TYPE,
			Password = SECRET_PASSWORD,
			SessionCloseTimeout = TimeSpan.FromDays(days),
		};

		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(async () => await factory.CreateAsync(request, Ct));

		Assert.StartsWith("SessionCloseTimeout: must be ", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_HOST, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, device.Connections);
	}

	[Fact]
	public async Task CreateAsync_WithTheLargestCloseTimeout_OpensTheTransport_ThatClosesAtOnce()
	{
		LoopbackDevice device = new();
		SampleTransportFactory factory = new(device);
		DeviceTransportRequest request = new()
		{
			Host = SECRET_HOST,
			Port = 4000,
			DeviceType = SampleNames.DEVICE_TYPE,
			SessionCloseTimeout = TimeSpan.FromMilliseconds(int.MaxValue),
		};

		IDeviceTransport transport = await factory.CreateAsync(request, Ct);
		await transport.DisposeAsync();

		Assert.Equal(1, device.Connections);
		Assert.Equal(0, device.OpenConnections);
	}

	[Fact]
	public async Task CreateAsync_WithSeveralProblems_ReportsEachOfThemInOneMessage()
	{
		SampleTransportFactory factory = new(new LoopbackDevice());

		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(async () => await factory.CreateAsync(Request(port: 0, host: " "), Ct));

		Assert.Contains("Host: must not be empty.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Port: must be from 1 to 65535.", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task CreateAsync_WithACancelledToken_Throws_AndConnectsToNothing()
	{
		LoopbackDevice device = new();
		SampleTransportFactory factory = new(device);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await factory.CreateAsync(Request(), cancelled.Token));

		Assert.Equal(0, device.Connections);
	}

	[Fact]
	public async Task CreateAsync_WithAValidRequest_OpensAnAbortableTransport_ThatTheDeviceSeesAsOpenUntilItIsDisposed()
	{
		LoopbackDevice device = new();
		SampleTransportFactory factory = new(device);

		IDeviceTransport transport = await factory.CreateAsync(Request(), Ct);

		Assert.True(transport.IsAlive);
		Assert.IsAssignableFrom<IAbortableTransport>(transport);
		Assert.Equal(1, device.Connections);
		Assert.Equal(1, device.OpenConnections);

		await transport.DisposeAsync();

		Assert.Equal(1, device.Connections);
		Assert.Equal(0, device.OpenConnections);
	}

	[Fact]
	public async Task CreateAsync_UsesNoCredential_NothingOfTheRequestReachesTheDevice()
	{
		LoopbackDevice device = new(prompt: null);
		SampleTransportFactory factory = new(device);

		IDeviceTransport transport = await factory.CreateAsync(Request(), Ct);
		await transport.DisposeAsync();

		Assert.Equal(string.Empty, device.Received);
	}
}
