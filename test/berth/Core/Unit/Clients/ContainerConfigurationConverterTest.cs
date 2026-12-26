// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;
	using System.Linq;

	using GoldBull.Berth.Clients;
	using GoldBull.Berth.Configurations;

	using Xunit;

	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The expected value is in lower case.")]
	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
	public static class ContainerConfigurationConverterTest
	{
		private const string Port = "2375";

		public sealed class ExposedPorts
		{
			[Fact]
			public void ShouldAddTcpPortSuffix()
			{
				// Given
				var containerConfiguration = new ContainerConfiguration(exposedPorts: new Dictionary<string, string> { { Port, null! } });

				// When
				var exposedPort = new ContainerConfigurationConverter(containerConfiguration).ExposedPorts!.Single().Key;

				// Then
				Assert.Equal($"{Port}/tcp", exposedPort);
			}

			[Theory]
			[InlineData("UDP")]
			[InlineData("TCP")]
			[InlineData("SCTP")]
			public void ShouldKeepPortSuffix(string portSuffix)
			{
				// Given
				var qualifiedPort = $"{Port}/{portSuffix}";

				var containerConfiguration = new ContainerConfiguration(exposedPorts: new Dictionary<string, string> { { qualifiedPort, null! } });

				// When
				var exposedPort = new ContainerConfigurationConverter(containerConfiguration).ExposedPorts!.Single().Key;

				// Then
				Assert.Equal($"{Port}/{portSuffix}".ToLowerInvariant(), exposedPort);
			}
		}

		public sealed class PortBindings
		{
			[Fact]
			public void ShouldAddTcpPortSuffix()
			{
				// Given
				var containerConfiguration = new ContainerConfiguration(portBindings: new Dictionary<string, string> { { Port, Port } });

				// When
				var portBinding = new ContainerConfigurationConverter(containerConfiguration).PortBindings!.Single().Key;

				// Then
				Assert.Equal($"{Port}/tcp", portBinding);
			}

			[Theory]
			[InlineData("UDP")]
			[InlineData("TCP")]
			[InlineData("SCTP")]
			public void ShouldKeepPortSuffix(string portSuffix)
			{
				// Given
				var qualifiedPort = $"{Port}/{portSuffix}";

				var containerConfiguration = new ContainerConfiguration(portBindings: new Dictionary<string, string> { { qualifiedPort, Port } });

				// When
				var portBinding = new ContainerConfigurationConverter(containerConfiguration).PortBindings!.Single().Key;

				// Then
				Assert.Equal($"{Port}/{portSuffix}".ToLowerInvariant(), portBinding);
			}
		}
	}
}
