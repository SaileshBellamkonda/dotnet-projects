// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
[SuppressMessage("Performance", "CA1861:Avoid constant arrays as arguments", Justification = "Inline expected values keep each test readable.")]
public sealed class ComposableTest
{
	private static readonly ComposableEnumerable<string> _appendListFlag =
		new AppendEnumerable<string>(new[] { "-l" });

	private static readonly ComposableEnumerable<string> _overwriteWithSearchArg =
		new OverwriteEnumerable<string>(new[] { "pattern", "*.log" });

	[Fact]
	public void AppendsFlagAfterInitialArgument()
	{
		IEnumerable<string> command = new ComposableContainerBuilder()
			.WithCommand("foo")
			.WithCommand(_appendListFlag)
			.GetCommand();

		Assert.Equal(new[] { "foo", "-l" }, command);
	}

	[Fact]
	public void OverwritesArgumentCompletely()
	{
		IEnumerable<string> command = new ComposableContainerBuilder()
			.WithCommand("foo")
			.WithCommand(_overwriteWithSearchArg)
			.GetCommand();

		Assert.Equal(new[] { "pattern", "*.log" }, command);
	}

	[Fact]
	public void OverwritesThenAppendsFlag()
	{
		IEnumerable<string> command = new ComposableContainerBuilder()
			.WithCommand("foo")
			.WithCommand(_overwriteWithSearchArg)
			.WithCommand(_appendListFlag)
			.GetCommand();

		Assert.Equal(new[] { "pattern", "*.log", "-l" }, command);
	}

	private sealed class ComposableContainerBuilder : ContainerBuilder<ComposableContainerBuilder, DockerContainer, ContainerConfiguration>
	{
		public ComposableContainerBuilder() : this(new ContainerConfiguration())
			=> DockerResourceConfiguration = Init().DockerResourceConfiguration;

		private ComposableContainerBuilder(ContainerConfiguration configuration) : base(configuration)
			=> DockerResourceConfiguration = configuration;

		protected override ContainerConfiguration DockerResourceConfiguration { get; }

		public IEnumerable<string> GetCommand()
			=> DockerResourceConfiguration.Command;

		public override DockerContainer Build()
			=> new(DockerResourceConfiguration);

		protected override ComposableContainerBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
			=> Merge(DockerResourceConfiguration, new ContainerConfiguration(resourceConfiguration));

		protected override ComposableContainerBuilder Clone(IContainerConfiguration resourceConfiguration)
			=> Merge(DockerResourceConfiguration, new ContainerConfiguration(resourceConfiguration));

		protected override ComposableContainerBuilder Merge(ContainerConfiguration oldValue, ContainerConfiguration newValue)
			=> new(new ContainerConfiguration(oldValue, newValue));
	}
}
