// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// We cannot run these tests in parallel because they interfere with the port
// forwarding tests. When the port forwarding container is running, Berth
// automatically inject the necessary extra hosts into the builder configuration
// using `WithPortForwarding()` internally. Depending on when the test framework
// starts the port forwarding container, these extra hosts can lead to flakiness.
// This happens because the reuse hash changes, resulting in two containers with
// the same labels running instead of one.
namespace GoldBull.Berth.Platform.Linux;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
[CollectionDefinition(nameof(ReusableResourceTest), DisableParallelization = true)]
[Collection(nameof(ReusableResourceTest))]
public sealed class ReusableResourceTest : IAsyncLifetime
{
	private readonly FilterByProperty _filters = [];

	private readonly IList<IAsyncDisposable> _disposables = [];

	private readonly string _labelKey = Guid.NewGuid().ToString("D");

	private readonly string _labelValue = Guid.NewGuid().ToString("D");

	public ReusableResourceTest()
	{
		_filters.Add("label", string.Join("=", _labelKey, _labelValue));
	}

	public async ValueTask InitializeAsync()
	{
		for (int _ = 0; _ < 3; _++)
		{
			IContainer container = new ContainerBuilder(CommonImages.Alpine)
				.WithEntrypoint(CommonCommands.SleepInfinity)
				.WithLabel(_labelKey, _labelValue)
				.WithReuse(true)
				.Build();

			INetwork network = new NetworkBuilder()
				.WithName(_labelKey)
				.WithLabel(_labelKey, _labelValue)
				.WithReuse(true)
				.Build();

			IVolume volume = new VolumeBuilder()
				.WithName(_labelKey)
				.WithLabel(_labelKey, _labelValue)
				.WithReuse(true)
				.Build();

			await Task.WhenAll(container.StartAsync(), network.CreateAsync(), volume.CreateAsync())
				.ConfigureAwait(false);

			_disposables.Add(container);
			_disposables.Add(network);
			_disposables.Add(volume);
		}
	}

	public async ValueTask DisposeAsync() => await Task.WhenAll(_disposables
			.Take(3)
			.Select(disposable =>
			{
				// We do not want to leak resources, but `WithCleanUp(true)` cannot be used
				// alongside `WithReuse(true)`. As a workaround, we set the `SessionId` using
				// reflection afterward to delete the container, network, and volume.
				disposable.AsDynamic()._configuration.SessionId = ResourceCleanup.DefaultSessionId;
				return disposable.DisposeAsync().AsTask();
			}))
			.ConfigureAwait(true);

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ShouldReuseExistingResource()
	{
		IContainerRuntime runtime = RuntimeProvider.Get(null);

		IReadOnlyList<ContainerListResponse> containers = await runtime.Containers.ListAsync(_filters, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		IReadOnlyList<NetworkResponse> networks = await runtime.Networks.ListAsync(_filters, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		IReadOnlyList<VolumeResponse> response = await runtime.Volumes.ListAsync(_filters, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Single(containers);
		Assert.Single(networks);
		Assert.Single(response);
	}

	public static class ReuseHashTest
	{
		public sealed class EqualTest
		{
			[Fact]
			[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
			public void ForKnownConfiguration()
			{
				// Given
				var env = new Dictionary<string, string>
				{
					["keyA"] = "valueA",
					["keyB"] = "valueB"
				};

				// When
				string hash = new ReuseHashContainerBuilder()
					.WithEnvironment(env)
					.WithLabel("labelA", "A")
					.WithLabel("labelB", "B")
					.GetReuseHash();

				// Then

				// The hash is calculated from the minified JSON. For readability, the JSON
				// shown below is formatted. `Dtj7Jx6NVlbDUnA3vmH1nNZw+o8=` is the
				// Base64-encoded SHA-1 hash for this JSON (minified):
				//
				// {
				//     "Image": null,
				//     "Name": null,
				//     "Entrypoint": null,
				//     "Command": [],
				//     "Environments": {
				//         "keyA": "valueA",
				//         "keyB": "valueB"
				//     },
				//     "ExposedPorts": {},
				//     "PortBindings": {},
				//     "NetworkAliases": [],
				//     "Labels": {
				//         "labelA": "A",
				//         "labelB": "B",
				//         "gb.berth": "true",
				//         "gb.berth.lang": "dotnet"
				//     }
				// }
				Assert.Equal("Dtj7Jx6NVlbDUnA3vmH1nNZw+o8=", hash);
			}

			[Fact]
			[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
			public void ForSameConfigurationInDifferentOrder()
			{
				// Given
				var env1 = new Dictionary<string, string>
				{
					["keyA"] = "valueA",
					["keyB"] = "valueB"
				};

				var env2 = new Dictionary<string, string>
				{
					["keyB"] = "valueB",
					["keyA"] = "valueA"
				};

				// When
				string hash1 = new ReuseHashContainerBuilder()
					.WithEnvironment(env1)
					.WithLabel("labelA", "A")
					.WithLabel("labelB", "B")
					.GetReuseHash();

				string hash2 = new ReuseHashContainerBuilder()
					.WithEnvironment(env2)
					.WithLabel("labelB", "B")
					.WithLabel("labelA", "A")
					.GetReuseHash();

				// Then
				Assert.Equal(hash1, hash2);
			}

			[Fact]
			[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
			public void ForCustomReuseHashProvider()
			{
				// Given
				const string customHash = "custom-hash";

				// When
				string hash = new ReuseHashContainerBuilder()
					.WithReuse(_ => customHash)
					.GetReuseHash();

				// Then
				Assert.Equal(customHash, hash);
			}
		}

		public sealed class NotEqualTest
		{
			[Fact]
			[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
			public void ForDifferentNames()
			{
				string hash1 = new ReuseHashContainerBuilder().WithName("Name1").GetReuseHash();
				string hash2 = new ReuseHashContainerBuilder().WithName("Name2").GetReuseHash();
				Assert.NotEqual(hash1, hash2);
			}
		}
	}

	public static class UnsupportedBuilderConfigurationTest
	{
		private const string ENABLED_CLEAN_UP_EXCEPTION_MESSAGE = "Reuse cannot be used in conjunction with WithCleanUp(true). (Parameter 'Reuse')";

		private const string ENABLED_AUTO_REMOVE_EXCEPTION_MESSAGE = "Reuse cannot be used in conjunction with WithAutoRemove(true). (Parameter 'Reuse')";

		public sealed class ContainerBuilderTest
		{
			public static bool CleanupIsDisabled => !BerthSettings.CleanupEnabled;

			[Fact(SkipWhen = nameof(CleanupIsDisabled), Skip = "Cleanup is turned off, so WithCleanUp(true) asks for nothing that reuse would conflict with.")]
			[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
			public void EnabledCleanUpThrowsException()
			{
				// Given
				ContainerBuilder containerBuilder = new ContainerBuilder(CommonImages.Alpine).WithReuse(true).WithCleanUp(true);

				// When
				ArgumentException exception = Assert.Throws<ArgumentException>(containerBuilder.Build);

				// Then
				Assert.Equal(ENABLED_CLEAN_UP_EXCEPTION_MESSAGE, exception.Message);
			}

			[Fact]
			[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
			public void EnabledAutoRemoveThrowsException()
			{
				// Given
				ContainerBuilder containerBuilder = new ContainerBuilder(CommonImages.Alpine).WithReuse(true).WithAutoRemove(true);

				// When
				ArgumentException exception = Assert.Throws<ArgumentException>(containerBuilder.Build);

				// Then
				Assert.Equal(ENABLED_AUTO_REMOVE_EXCEPTION_MESSAGE, exception.Message);
			}
		}

		public sealed class NetworkBuilderTest
		{
			public static bool CleanupIsDisabled => !BerthSettings.CleanupEnabled;

			[Fact(SkipWhen = nameof(CleanupIsDisabled), Skip = "Cleanup is turned off, so WithCleanUp(true) asks for nothing that reuse would conflict with.")]
			[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
			public void EnabledCleanUpThrowsException()
			{
				// Given
				NetworkBuilder networkBuilder = new NetworkBuilder().WithReuse(true).WithCleanUp(true);

				// When
				ArgumentException exception = Assert.Throws<ArgumentException>(networkBuilder.Build);

				// Then
				Assert.Equal(ENABLED_CLEAN_UP_EXCEPTION_MESSAGE, exception.Message);
			}
		}

		public sealed class VolumeBuilderTest
		{
			public static bool CleanupIsDisabled => !BerthSettings.CleanupEnabled;

			[Fact(SkipWhen = nameof(CleanupIsDisabled), Skip = "Cleanup is turned off, so WithCleanUp(true) asks for nothing that reuse would conflict with.")]
			[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
			public void EnabledCleanUpThrowsException()
			{
				// Given
				VolumeBuilder volumeBuilder = new VolumeBuilder().WithReuse(true).WithCleanUp(true);

				// When
				ArgumentException exception = Assert.Throws<ArgumentException>(volumeBuilder.Build);

				// Then
				Assert.Equal(ENABLED_CLEAN_UP_EXCEPTION_MESSAGE, exception.Message);
			}
		}
	}

	private sealed class ReuseHashContainerBuilder : ContainerBuilder<ReuseHashContainerBuilder, DockerContainer, ContainerConfiguration>
	{
		public ReuseHashContainerBuilder() : this(new ContainerConfiguration())
		{
			// By default, the constructor calls `Init()`, which sets up the default builder
			// configurations, including ones for the port forwarding container if it's running.
			// To avoid applying those settings during tests, this class intentionally doesn't
			// call `Init()`.
		}

		private ReuseHashContainerBuilder(ContainerConfiguration configuration) : base(configuration)
			=> DockerResourceConfiguration = configuration;

		protected override ContainerConfiguration DockerResourceConfiguration { get; }

		public string GetReuseHash()
			=> DockerResourceConfiguration.GetReuseHash();

		public override DockerContainer Build()
			=> new(DockerResourceConfiguration);

		protected override ReuseHashContainerBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
			=> Merge(DockerResourceConfiguration, new ContainerConfiguration(resourceConfiguration));

		protected override ReuseHashContainerBuilder Clone(IContainerConfiguration resourceConfiguration)
			=> Merge(DockerResourceConfiguration, new ContainerConfiguration(resourceConfiguration));

		protected override ReuseHashContainerBuilder Merge(ContainerConfiguration oldValue, ContainerConfiguration newValue)
			=> new(new ContainerConfiguration(oldValue, newValue));
	}
}
