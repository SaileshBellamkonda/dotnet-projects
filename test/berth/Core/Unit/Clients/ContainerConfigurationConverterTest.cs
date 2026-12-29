// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Clients;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The expected value is in lower case.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public static class ContainerConfigurationConverterTest
{
	private const string PORT = "2375";

	public sealed class ExposedPorts
	{
		[Fact]
		public void ShouldAddTcpPortSuffix()
		{
			// Given
			var containerConfiguration = new ContainerConfiguration(exposedPorts: new Dictionary<string, string> { { PORT, null! } });

			// When
			string exposedPort = new ContainerConfigurationConverter(containerConfiguration).ExposedPorts!.Single().Key;

			// Then
			Assert.Equal($"{PORT}/tcp", exposedPort);
		}

		[Theory]
		[InlineData("UDP")]
		[InlineData("TCP")]
		[InlineData("SCTP")]
		public void ShouldKeepPortSuffix(string portSuffix)
		{
			// Given
			string qualifiedPort = $"{PORT}/{portSuffix}";

			var containerConfiguration = new ContainerConfiguration(exposedPorts: new Dictionary<string, string> { { qualifiedPort, null! } });

			// When
			string exposedPort = new ContainerConfigurationConverter(containerConfiguration).ExposedPorts!.Single().Key;

			// Then
			Assert.Equal($"{PORT}/{portSuffix}".ToLowerInvariant(), exposedPort);
		}
	}

	public sealed class PortBindings
	{
		[Fact]
		public void ShouldAddTcpPortSuffix()
		{
			// Given
			var containerConfiguration = new ContainerConfiguration(portBindings: new Dictionary<string, string> { { PORT, PORT } });

			// When
			string portBinding = new ContainerConfigurationConverter(containerConfiguration).PortBindings!.Single().Key;

			// Then
			Assert.Equal($"{PORT}/tcp", portBinding);
		}

		[Theory]
		[InlineData("UDP")]
		[InlineData("TCP")]
		[InlineData("SCTP")]
		public void ShouldKeepPortSuffix(string portSuffix)
		{
			// Given
			string qualifiedPort = $"{PORT}/{portSuffix}";

			var containerConfiguration = new ContainerConfiguration(portBindings: new Dictionary<string, string> { { qualifiedPort, PORT } });

			// When
			string portBinding = new ContainerConfigurationConverter(containerConfiguration).PortBindings!.Single().Key;

			// Then
			Assert.Equal($"{PORT}/{portSuffix}".ToLowerInvariant(), portBinding);
		}
	}
}
