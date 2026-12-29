// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

public sealed class ContainerConnectionStringProviderTests
{
	[Fact]
	public void ConfigureStoresContainerAndConfiguration()
	{
		Mock<IContainer> container = new();
		Mock<IContainerConfiguration> configuration = new();
		InspectableProvider provider = new();

		provider.Configure(container.Object, configuration.Object);

		Assert.Same(container.Object, provider.ConfiguredContainer);
		Assert.Same(configuration.Object, provider.ConfiguredConfiguration);
	}

	[Fact]
	public void GetConnectionStringReturnsHostConnectionString()
	{
		HostOnlyProvider provider = new("host-connection");

		string connectionString = provider.GetConnectionString();

		Assert.Equal("host-connection", connectionString);
	}

	[Fact]
	public void GetConnectionStringWithEmptyNameReturnsHostConnectionString()
	{
		HostOnlyProvider provider = new("host-connection");

		string connectionString = provider.GetConnectionString(string.Empty);

		Assert.Equal("host-connection", connectionString);
	}

	[Fact]
	public void GetConnectionStringThrowsWhenHostConnectionStringIsMissing()
	{
		HostOnlyProvider provider = new(string.Empty);

		Assert.Throws<ConnectionStringNotAvailableException>(() => provider.GetConnectionString());
	}

	[Fact]
	public void GetConnectionStringThrowsWhenContainerModeIsNotSupported()
	{
		HostOnlyProvider provider = new("host-connection");

		Assert.Throws<ConnectionStringModeNotSupportedException>(() => provider.GetConnectionString(ConnectionMode.Container));
	}

	[Fact]
	public void GetConnectionStringReturnsContainerConnectionStringWhenSupported()
	{
		HostAndContainerProvider provider = new("host-connection", "container-connection");

		string connectionString = provider.GetConnectionString(ConnectionMode.Container);

		Assert.Equal("container-connection", connectionString);
	}

	[Fact]
	public void GetConnectionStringThrowsWhenNamedConnectionStringIsRequested()
	{
		HostOnlyProvider provider = new("host-connection");

		Assert.Throws<ConnectionStringNameNotSupportedException>(() => provider.GetConnectionString("primary"));
	}

	private sealed class InspectableProvider : ContainerConnectionStringProvider<IContainer, IContainerConfiguration>
	{
		public IContainer ConfiguredContainer => Container;

		public IContainerConfiguration ConfiguredConfiguration => Configuration;

		protected override string GetHostConnectionString() => "host";
	}

	private sealed class HostOnlyProvider(string hostConnectionString) : ContainerConnectionStringProvider<IContainer, IContainerConfiguration>
	{
		private readonly string _hostConnectionString = hostConnectionString;

		protected override string GetHostConnectionString() => _hostConnectionString;
	}

	private sealed class HostAndContainerProvider(string hostConnectionString, string containerConnectionString) : ContainerConnectionStringProvider<IContainer, IContainerConfiguration>
	{
		private readonly string _hostConnectionString = hostConnectionString;

		private readonly string _containerConnectionString = containerConnectionString;

		protected override string GetHostConnectionString() => _hostConnectionString;

		protected override string GetContainerConnectionString() => _containerConnectionString;
	}
}
