// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.IO;
	using System.Runtime.InteropServices;
	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Configurations;
	using Xunit;

	public sealed class DockerEndpointAuthenticationProviderTest
	{
		private const string DockerHost = "tcp://127.0.0.1:2375";

		private static readonly ICustomConfiguration DockerHostConfiguration = new PropertiesFileConfiguration(new[] { "docker.host=" + DockerHost });

		[Theory]
		[ClassData(typeof(AuthProviderTestData))]
		internal void AuthProviderShouldBeApplicable(IDockerEndpointAuthenticationProvider authProvider, bool isApplicable)
		{
			Assert.Equal(isApplicable, authProvider.IsApplicable());
		}

		[Theory]
		[ClassData(typeof(AuthConfigTestData))]
		internal void AuthConfigShouldGetDockerClientEndpoint(IDockerEndpointAuthenticationConfiguration authConfig, Uri dockerClientEndpoint)
		{
			using (var dockerClient = authConfig.GetDockerClientBuilder().Build())
			{
				Assert.Equal(dockerClientEndpoint, authConfig.Endpoint);
				Assert.Equal(dockerClientEndpoint, dockerClient.Options.Endpoint);
			}
		}

		public sealed class TestcontainersHostEndpointAuthenticationProviderTest
		{
			[Fact]
			public void GetDockerHostOverrideReturnsNull()
			{
				ICustomConfiguration customConfiguration = new TestcontainersEndpointAuthenticationProvider("host.override=host.docker.internal");
				Assert.Null(customConfiguration.GetDockerHostOverride());
			}

			[Fact]
			public void GetDockerSocketOverrideReturnsNull()
			{
				ICustomConfiguration customConfiguration = new TestcontainersEndpointAuthenticationProvider("docker.socket.override=/var/run/docker.sock");
				Assert.Null(customConfiguration.GetDockerSocketOverride());
			}
		}

		private sealed class AuthProviderTestData : TheoryData<IDockerEndpointAuthenticationProvider, bool>
		{
			public AuthProviderTestData()
			{
				var defaultConfiguration = new PropertiesFileConfiguration(Array.Empty<string>());
				Add(new EnvironmentEndpointAuthenticationProvider(defaultConfiguration), false);
				Add(new EnvironmentEndpointAuthenticationProvider(DockerHostConfiguration), true);
				Add(new EnvironmentEndpointAuthenticationProvider(Array.Empty<ICustomConfiguration>()), false);
				Add(new EnvironmentEndpointAuthenticationProvider(defaultConfiguration, DockerHostConfiguration), true);
				Add(new NpipeEndpointAuthenticationProvider(), RuntimeInformation.IsOSPlatform(OSPlatform.Windows));
				Add(new UnixEndpointAuthenticationProvider(), !RuntimeInformation.IsOSPlatform(OSPlatform.Windows));
				Add(new TestcontainersEndpointAuthenticationProvider(string.Empty), false);
				Add(new TestcontainersEndpointAuthenticationProvider("tc.host=" + DockerHost), true);
			}
		}

		private sealed class AuthConfigTestData : TheoryData<IDockerEndpointAuthenticationConfiguration, Uri>
		{
			public AuthConfigTestData()
			{
				Add(new EnvironmentEndpointAuthenticationProvider(DockerHostConfiguration).GetAuthConfig(), new Uri(DockerHost));
				Add(new NpipeEndpointAuthenticationProvider().GetAuthConfig(), new Uri("npipe://./pipe/docker_engine"));
				Add(new UnixEndpointAuthenticationProvider().GetAuthConfig(), new Uri("unix:///var/run/docker.sock"));
				Add(new TestcontainersEndpointAuthenticationProvider("tc.host=" + DockerHost).GetAuthConfig(), new Uri(DockerHost));
			}
		}
	}
}
