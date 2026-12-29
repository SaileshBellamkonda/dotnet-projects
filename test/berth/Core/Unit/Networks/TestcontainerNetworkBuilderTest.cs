// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Networks;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
public sealed class TestcontainerNetworkBuilderTest(TestcontainerNetworkBuilderTest.DockerNetwork network) : IClassFixture<TestcontainerNetworkBuilderTest.DockerNetwork>
{
	private static readonly string _networkName = Guid.NewGuid().ToString("D");

	private static readonly KeyValuePair<string, string> _option = new("mtu", "1350");

	private static readonly KeyValuePair<string, string> _label = new(BerthClient.BERTH_LABEL + ".network.test", Guid.NewGuid().ToString("D"));

	private static readonly KeyValuePair<string, string> _parameterModifier = new(BerthClient.BERTH_LABEL + ".parameter.modifier", Guid.NewGuid().ToString("D"));

	private readonly INetwork _network = network;

	[Fact]
	public void GetNameThrowsInvalidOperationException() => _ = Assert.Throws<InvalidOperationException>(() => new NetworkBuilder()
																	 .WithName(_networkName)
																	 .Build()
																	 .Name);

	[Fact]
	public void GetNameReturnsNetworkName() => Assert.Equal(_networkName, _network.Name);

	[Fact]
	public async Task CreateNetworkAssignsOptions()
	{
		RuntimeSkips.IfNoNetworkOptions();

		// Given
		var client = new BerthClient(RuntimeProvider.Get(null), NullLogger.Instance);

		// When
		NetworkResponse networkResponse = await client.Network.ByIdAsync(_network.Name, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(_option.Value, Assert.Contains(_option.Key, networkResponse.Options!));
	}

	[Fact]
	public async Task CreateNetworkAssignsLabels()
	{
		// Given
		var client = new BerthClient(RuntimeProvider.Get(null), NullLogger.Instance);

		// When
		NetworkResponse networkResponse = await client.Network.ByIdAsync(_network.Name, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(_label.Value, Assert.Contains(_label.Key, networkResponse.Labels!));
		Assert.Equal(_parameterModifier.Value, Assert.Contains(_parameterModifier.Key, networkResponse.Labels!));
	}

	[UsedImplicitly]
	public sealed class DockerNetwork : INetwork, IAsyncLifetime
	{
		private readonly INetwork _network = new NetworkBuilder()
			.WithName(_networkName)
			.WithOption(_option.Key, _option.Value)
			.WithLabel(_label.Key, _label.Value)
			.WithCreateParameterModifier(parameterModifier => parameterModifier.Labels.Add(_parameterModifier.Key, _parameterModifier.Value))
			.Build();

		public string Name => _network.Name;

		public async ValueTask InitializeAsync() => await CreateAsync()
				.ConfigureAwait(false);

		public ValueTask DisposeAsync() => _network.DisposeAsync();

		public Task CreateAsync(CancellationToken ct = default) => _network.CreateAsync(ct);

		public Task DeleteAsync(CancellationToken ct = default) => _network.DeleteAsync(ct);
	}
}
