// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Runtimes.Docker;

	using Xunit;

	// The engine the configuration names reaches the docker command as environment variables. The cases are those of
	// the endpoint providers of the API client; its default endpoints are now the command's own.
	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
	[SuppressMessage("Performance", "CA1861:Avoid constant arrays as arguments", Justification = "Inline expected values keep each test readable.")]
	public sealed class DockerEngineEnvironmentTest
	{
		private const string DockerHost = "tcp://127.0.0.1:2375";

		private static readonly ICustomConfiguration Empty = new PropertiesFileConfiguration(Array.Empty<string>());

		private static readonly ICustomConfiguration DockerHostConfiguration = new PropertiesFileConfiguration(new[] { "docker.host=" + DockerHost });

		private static readonly ICustomConfiguration NoTestcontainersHost = new TestcontainersHostConfiguration(string.Empty);

		[Fact]
		public void NothingConfiguredSetsNoVariable()
		{
			Assert.Empty(DockerEngineEnvironment.Read(NoTestcontainersHost, Empty, Empty));
		}

		[Fact]
		public void DockerHostSetsTheHost()
		{
			Assert.Equal(DockerHost, DockerEngineEnvironment.Read(NoTestcontainersHost, DockerHostConfiguration, Empty)["DOCKER_HOST"]);
			Assert.Equal(DockerHost, DockerEngineEnvironment.Read(NoTestcontainersHost, Empty, DockerHostConfiguration)["DOCKER_HOST"]);
		}

		[Fact]
		public void TestcontainersHostWins()
		{
			var testcontainers = new TestcontainersHostConfiguration("tc.host=tcp://127.0.0.1:1234");

			Assert.Equal("tcp://127.0.0.1:1234", DockerEngineEnvironment.Read(testcontainers, DockerHostConfiguration, Empty)["DOCKER_HOST"]);
		}

		[Fact]
		public void TestcontainersHostThatIsNotTcpIsIgnored()
		{
			var testcontainers = new TestcontainersHostConfiguration("tc.host=unix:///var/run/docker.sock");

			Assert.Empty(DockerEngineEnvironment.Read(testcontainers, Empty, Empty));
		}

		[Fact]
		public void TlsSettingsAreForwarded()
		{
			var properties = new PropertiesFileConfiguration(new[] { "docker.tls.verify=true", "docker.cert.path=/certificates" });

			var variables = DockerEngineEnvironment.Read(NoTestcontainersHost, Empty, properties);

			Assert.Equal("1", variables["DOCKER_TLS_VERIFY"]);
			Assert.Equal("/certificates", variables["DOCKER_CERT_PATH"]);
		}

		public sealed class TestcontainersHostConfigurationTest
		{
			[Fact]
			public void GetDockerHostOverrideReturnsNull()
			{
				ICustomConfiguration customConfiguration = new TestcontainersHostConfiguration("host.override=host.docker.internal");
				Assert.Null(customConfiguration.GetDockerHostOverride());
			}

			[Fact]
			public void GetDockerSocketOverrideReturnsNull()
			{
				ICustomConfiguration customConfiguration = new TestcontainersHostConfiguration("docker.socket.override=/var/run/docker.sock");
				Assert.Null(customConfiguration.GetDockerSocketOverride());
			}
		}
	}
}
