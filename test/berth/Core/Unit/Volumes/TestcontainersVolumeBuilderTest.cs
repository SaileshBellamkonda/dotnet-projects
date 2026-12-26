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
	using GoldBull.Berth.Volumes;

	using JetBrains.Annotations;

	using Microsoft.Extensions.Logging.Abstractions;

	using Xunit;

	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
	public sealed class TestcontainersVolumeBuilderTest : IClassFixture<TestcontainersVolumeBuilderTest.DockerVolume>
	{
		private static readonly string VolumeName = Guid.NewGuid().ToString("D");

		private static readonly KeyValuePair<string, string> Label = new KeyValuePair<string, string>(TestcontainersClient.TestcontainersLabel + ".volume.test", Guid.NewGuid().ToString("D"));

		private static readonly KeyValuePair<string, string> ParameterModifier = new KeyValuePair<string, string>(TestcontainersClient.TestcontainersLabel + ".parameter.modifier", Guid.NewGuid().ToString("D"));

		private readonly IVolume _volume;

		public TestcontainersVolumeBuilderTest(DockerVolume volume)
		{
			_volume = volume;
		}

		[Fact]
		public void GetNameThrowsInvalidOperationException()
		{
			_ = Assert.Throws<InvalidOperationException>(() => new VolumeBuilder()
				.WithName(VolumeName)
				.Build()
				.Name);
		}

		[Fact]
		public void GetNameReturnsVolumeName()
		{
			Assert.Equal(VolumeName, _volume.Name);
		}

		[Fact]
		public async Task CreateVolumeAssignsLabels()
		{
			// Given
			var client = new TestcontainersClient(RuntimeProvider.Get(null), NullLogger.Instance);

			// When
			var volumeResponse = await client.Volume.ByIdAsync(_volume.Name, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Equal(Label.Value, Assert.Contains(Label.Key, volumeResponse.Labels!));
			Assert.Equal(ParameterModifier.Value, Assert.Contains(ParameterModifier.Key, volumeResponse.Labels!));
		}

		[UsedImplicitly]
		public sealed class DockerVolume : IVolume, IAsyncLifetime
		{
			private readonly IVolume _volume = new VolumeBuilder()
				.WithName(VolumeName)
				.WithLabel(Label.Key, Label.Value)
				.WithCreateParameterModifier(parameterModifier => parameterModifier.Labels.Add(ParameterModifier.Key, ParameterModifier.Value))
				.Build();

			public string Name => _volume.Name;

			public async ValueTask InitializeAsync()
			{
				await CreateAsync()
					.ConfigureAwait(false);
			}

			public ValueTask DisposeAsync()
			{
				return _volume.DisposeAsync();
			}

			public Task CreateAsync(CancellationToken ct = default)
			{
				return _volume.CreateAsync(ct);
			}

			public Task DeleteAsync(CancellationToken ct = default)
			{
				return _volume.DeleteAsync(ct);
			}
		}
	}
}
