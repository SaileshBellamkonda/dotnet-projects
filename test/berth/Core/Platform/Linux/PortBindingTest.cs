// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests;

using System.Diagnostics.CodeAnalysis;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public abstract class PortBindingTest : IAsyncLifetime
{
	private readonly IContainer _container;

	private PortBindingTest(ushort[] expectedPorts)
	{
		var containerBuilder = new ContainerBuilder(CommonImages.Alpine).WithEntrypoint(CommonCommands.SleepInfinity);
		_container = expectedPorts.Aggregate(containerBuilder, (builder, port) => builder.WithPortBinding(port, true)).Build();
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

	protected virtual ValueTask DisposeAsyncCore()
	{
		return _container.DisposeAsync();
	}

	public abstract class MappedPublicPorts : PortBindingTest
	{
		private readonly ushort[] _expectedPorts;

		protected MappedPublicPorts(ushort[] expectedPorts)
			: base(expectedPorts)
		{
			_expectedPorts = expectedPorts;
		}

		[Fact]
		public void ShouldReturnExpectedPorts()
		{
			var actualPorts = _container.GetMappedPublicPorts();
			Assert.Equal(_expectedPorts, actualPorts.Keys);
		}

		[Fact]
		public void ShouldThrowWhenNoPortsExist()
		{
			var exception = Record.Exception(() => _container.GetMappedPublicPort());
			Assert.Equal(exception == null, _expectedPorts.Length > 0);
		}
	}

	public sealed class NoPortBindingTest()
		: MappedPublicPorts(Array.Empty<ushort>());

	public sealed class SinglePortBindingTest()
		: MappedPublicPorts(new ushort[] { 8080 });

	public sealed class MultiplePortBindingTest()
		: MappedPublicPorts(new ushort[] { 8080, 8081 });
}
