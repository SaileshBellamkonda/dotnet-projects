// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public abstract class PortBindingTest : IAsyncLifetime
{
	private readonly IContainer _container;

	private PortBindingTest(ushort[] expectedPorts)
	{
		ContainerBuilder containerBuilder = new ContainerBuilder(CommonImages.Alpine).WithEntrypoint(CommonCommands.SleepInfinity);
		_container = expectedPorts.Aggregate(containerBuilder, (builder, port) => builder.WithPortBinding(port, true)).Build();
	}

	public async ValueTask InitializeAsync() => await _container.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	protected virtual ValueTask DisposeAsyncCore() => _container.DisposeAsync();

	public abstract class MappedPublicPorts(ushort[] expectedPorts) : PortBindingTest(expectedPorts)
	{
		private readonly ushort[] _expectedPorts = expectedPorts;

		[Fact]
		public void ShouldReturnExpectedPorts()
		{
			IReadOnlyDictionary<ushort, ushort> actualPorts = _container.GetMappedPublicPorts();
			Assert.Equal(_expectedPorts, actualPorts.Keys);
		}

		[Fact]
		public void ShouldThrowWhenNoPortsExist()
		{
			Exception? exception = Record.Exception(() => _container.GetMappedPublicPort());
			Assert.Equal(exception == null, _expectedPorts.Length > 0);
		}
	}

	public sealed class NoPortBindingTest()
		: MappedPublicPorts([]);

	public sealed class SinglePortBindingTest()
		: MappedPublicPorts([8080]);

	public sealed class MultiplePortBindingTest()
		: MappedPublicPorts([8080, 8081]);
}
