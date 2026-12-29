// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "xUnit and the code under test pass the arguments.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The test calls the synchronous member on purpose.")]
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The asynchronous test lifetime releases the resource.")]
// wslc cannot add the extra host of a forwarded port, so the library moves these containers, and every later one of the
// process, to wsl. The wslc job therefore runs the tests with this trait in a process of their own.
[Trait("Process", "PortForwarding")]
public abstract class PortForwardingTest : IAsyncLifetime
{
	private readonly IContainer _container;

	private PortForwardingTest(IContainer container)
	{
		_container = container;
	}

	public async ValueTask InitializeAsync()
	{
		await _container.StartAsync()
			.ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task EstablishesHostConnection()
	{
		var exitCode = await _container.GetExitCodeAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		var (stdout, _) = await _container.GetLogsAsync(timestampsEnabled: false, ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(0, exitCode);
		Assert.Equal(bool.TrueString, stdout);
	}

	protected virtual ValueTask DisposeAsyncCore()
	{
		return _container.DisposeAsync();
	}

	[UsedImplicitly]
	[Collection(nameof(PortForwardingCollection))]
	public sealed class PortForwardingDefaultConfiguration : PortForwardingTest, IClassFixture<HostedService>
	{
		public PortForwardingDefaultConfiguration(HostedService fixture)
			: base(new ContainerBuilder(CommonImages.Alpine)
				.WithAutoRemove(false)
				.WithEntrypoint("nc")
				.WithCommand(HostedService.Host, fixture.Port.ToString(CultureInfo.InvariantCulture))
				.WithWaitStrategy(Wait.ForUnixContainer()
					.AddCustomWaitStrategy(new WaitUntil(), o => o.WithMode(WaitStrategyMode.OneShot)))
				.Build())
		{
		}
	}

	[UsedImplicitly]
	[Collection(nameof(PortForwardingCollection))]
	public sealed class PortForwardingNetworkConfiguration : PortForwardingTest, IClassFixture<HostedService>
	{
		public PortForwardingNetworkConfiguration(HostedService fixture)
			: base(new ContainerBuilder(CommonImages.Alpine)
				.WithAutoRemove(false)
				.WithEntrypoint("nc")
				.WithCommand(HostedService.Host, fixture.Port.ToString(CultureInfo.InvariantCulture))
				.WithNetwork(new NetworkBuilder().Build())
				.WithWaitStrategy(Wait.ForUnixContainer()
					.AddCustomWaitStrategy(new WaitUntil(), o => o.WithMode(WaitStrategyMode.OneShot)))
				.Build())
		{
		}
	}

	[UsedImplicitly]
	public sealed class HostedService : IAsyncLifetime
	{
		private readonly CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();

		private readonly TcpListener _tcpListener = new TcpListener(new IPEndPoint(IPAddress.Any, 0));

		public HostedService()
		{
			_tcpListener.Start();
		}

		public static string Host => "host.testcontainers.internal";

		public ushort Port => Convert.ToUInt16(((IPEndPoint)_tcpListener.LocalEndpoint).Port);

		public async ValueTask InitializeAsync()
		{
			await Task.WhenAny(TestcontainersSettings.ExposeHostPortsAsync(Port), AcceptSocketAsync())
				.ConfigureAwait(false);
		}

		public ValueTask DisposeAsync()
		{
			_cancellationTokenSource.Cancel();
			_cancellationTokenSource.Dispose();
			_tcpListener.Stop();

			return ValueTask.CompletedTask;
		}

		private async Task AcceptSocketAsync()
		{
			var sendBytes = Encoding.Default.GetBytes(bool.TrueString);

			using var socket = await _tcpListener.AcceptSocketAsync(_cancellationTokenSource.Token)
				.ConfigureAwait(false);

			_ = await socket.SendAsync(sendBytes, SocketFlags.None, _cancellationTokenSource.Token)
				.ConfigureAwait(false);
		}
	}

	private sealed class WaitUntil : IWaitUntil
	{
		public Task<bool> UntilAsync(IContainer container)
		{
			return Task.FromResult(TestcontainersStates.Exited.Equals(container.State));
		}
	}
}

[Collection(nameof(PortForwardingCollection))]
[Trait("Process", "PortForwarding")]
public sealed class PortForwardingDuplicateHostPortTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task SkipsAlreadyForwardedHostPort()
	{
		// Given
		const ushort port = 8080;

		await TestcontainersSettings.ExposeHostPortsAsync(port, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		var exception = await Record.ExceptionAsync(() => TestcontainersSettings.ExposeHostPortsAsync(port, TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Null(exception);
	}
}
