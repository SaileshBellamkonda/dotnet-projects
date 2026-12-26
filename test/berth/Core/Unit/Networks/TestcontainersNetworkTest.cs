// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System.Diagnostics.CodeAnalysis;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Testing;
	using GoldBull.Berth.Tests.Fixtures;

	using Xunit;

	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "xUnit and the code under test pass the arguments.")]
	public sealed class TestcontainersNetworkTest : IClassFixture<NetworkFixture>, IAsyncLifetime
	{
		private const string AliasSuffix = "-alias";

		private readonly IContainer _container1;

		private readonly IContainer _container2;

		public TestcontainersNetworkTest(NetworkFixture networkFixture)
		{
			RuntimeSkips.IfNoNetworkAliases();

			var containerBuilder = new ContainerBuilder(CommonImages.Alpine)
				.WithEntrypoint(CommonCommands.SleepInfinity)
				.WithNetwork(networkFixture.Network.Name);

			_container1 = containerBuilder
				.WithNetworkAliases(nameof(_container1) + AliasSuffix)
				.Build();

			_container2 = containerBuilder
				.WithNetworkAliases(nameof(_container2) + AliasSuffix)
				.Build();
		}

		public async ValueTask InitializeAsync()
		{
			await Task.WhenAll(_container1.StartAsync(), _container2.StartAsync())
				.ConfigureAwait(false);
		}

		public async ValueTask DisposeAsync()
		{
			await Task.WhenAll(_container1.DisposeAsync().AsTask(), _container2.DisposeAsync().AsTask())
				.ConfigureAwait(false);
		}

		[Fact]
		public async Task PingContainer()
		{
			// Given
			const string destination = nameof(_container2) + AliasSuffix;

			// When
			var execResult = await _container1.ExecAsync(new[] { "ping", "-c", "1", destination }, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Equal(0, execResult.ExitCode);
		}
	}
}
