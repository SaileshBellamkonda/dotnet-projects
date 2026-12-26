// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Clients;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Networks;

	using JetBrains.Annotations;

	using Microsoft.Extensions.Logging.Abstractions;

	using Xunit;

	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
	public sealed class TestcontainerNetworkBuilderTest : IClassFixture<TestcontainerNetworkBuilderTest.DockerNetwork>
	{
		private static readonly string NetworkName = Guid.NewGuid().ToString("D");

		private static readonly KeyValuePair<string, string> Option = new KeyValuePair<string, string>("mtu", "1350");

		private static readonly KeyValuePair<string, string> Label = new KeyValuePair<string, string>(TestcontainersClient.TestcontainersLabel + ".network.test", Guid.NewGuid().ToString("D"));

		private static readonly KeyValuePair<string, string> ParameterModifier = new KeyValuePair<string, string>(TestcontainersClient.TestcontainersLabel + ".parameter.modifier", Guid.NewGuid().ToString("D"));

		private readonly INetwork _network;

		public TestcontainerNetworkBuilderTest(DockerNetwork network)
		{
			_network = network;
		}

		[Fact]
		public void GetNameThrowsInvalidOperationException()
		{
			_ = Assert.Throws<InvalidOperationException>(() => new NetworkBuilder()
				.WithName(NetworkName)
				.Build()
				.Name);
		}

		[Fact]
		public void GetNameReturnsNetworkName()
		{
			Assert.Equal(NetworkName, _network.Name);
		}

		[Fact]
		public async Task CreateNetworkAssignsOptions()
		{
			RuntimeSkips.IfNoNetworkOptions();

			// Given
			var client = new TestcontainersClient(RuntimeProvider.Get(null), NullLogger.Instance);

			// When
			var networkResponse = await client.Network.ByIdAsync(_network.Name, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Equal(Option.Value, Assert.Contains(Option.Key, networkResponse.Options!));
		}

		[Fact]
		public async Task CreateNetworkAssignsLabels()
		{
			// Given
			var client = new TestcontainersClient(RuntimeProvider.Get(null), NullLogger.Instance);

			// When
			var networkResponse = await client.Network.ByIdAsync(_network.Name, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Equal(Label.Value, Assert.Contains(Label.Key, networkResponse.Labels!));
			Assert.Equal(ParameterModifier.Value, Assert.Contains(ParameterModifier.Key, networkResponse.Labels!));
		}

		[UsedImplicitly]
		public sealed class DockerNetwork : INetwork, IAsyncLifetime
		{
			private readonly INetwork _network = new NetworkBuilder()
				.WithName(NetworkName)
				.WithOption(Option.Key, Option.Value)
				.WithLabel(Label.Key, Label.Value)
				.WithCreateParameterModifier(parameterModifier => parameterModifier.Labels.Add(ParameterModifier.Key, ParameterModifier.Value))
				.Build();

			public string Name => _network.Name;

			public async ValueTask InitializeAsync()
			{
				await CreateAsync()
					.ConfigureAwait(false);
			}

			public ValueTask DisposeAsync()
			{
				return _network.DisposeAsync();
			}

			public Task CreateAsync(CancellationToken ct = default)
			{
				return _network.CreateAsync(ct);
			}

			public Task DeleteAsync(CancellationToken ct = default)
			{
				return _network.DeleteAsync(ct);
			}
		}
	}
}
