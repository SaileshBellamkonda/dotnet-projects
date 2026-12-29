// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Tests.Unit;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
public sealed class BerthVolumeBuilderTest : IClassFixture<BerthVolumeBuilderTest.DockerVolume>
{
	private static readonly string VolumeName = Guid.NewGuid().ToString("D");

	private static readonly KeyValuePair<string, string> Label = new KeyValuePair<string, string>(BerthClient.BERTH_LABEL + ".volume.test", Guid.NewGuid().ToString("D"));

	private static readonly KeyValuePair<string, string> ParameterModifier = new KeyValuePair<string, string>(BerthClient.BERTH_LABEL + ".parameter.modifier", Guid.NewGuid().ToString("D"));

	private readonly IVolume _volume;

	public BerthVolumeBuilderTest(DockerVolume volume)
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
		var client = new BerthClient(RuntimeProvider.Get(null), NullLogger.Instance);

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
