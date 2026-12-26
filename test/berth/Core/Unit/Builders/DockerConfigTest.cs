// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.Diagnostics.CodeAnalysis;
	using System.Globalization;
	using System.IO;
	using System.Runtime.CompilerServices;
	using System.Security.Cryptography;
	using System.Text;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Testing;

	using JetBrains.Annotations;

	using Xunit;

	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The expected value is in lower case.")]
	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
	[SuppressMessage("Performance", "CA1861:Avoid constant arrays as arguments", Justification = "Inline expected values keep each test readable.")]
	[SuppressMessage("Performance", "CA1863:Use 'CompositeFormat'", Justification = "The format string is used by one test.")]
	public static class DockerConfigTests
	{
		public sealed class DockerContextConfigurationTests
		{
			[Fact]
			public void ReturnsActiveEndpointWhenDockerContextIsEmpty()
			{
				// Given
				ICustomConfiguration customConfiguration = new PropertiesFileConfiguration(new[] { "docker.context=" });
				var dockerConfig = new DockerConfig(customConfiguration);

				// When
				var currentEndpoint = dockerConfig.GetCurrentEndpoint();

				// Then
				Assert.Equal(DockerCli.GetCurrentEndpoint(), currentEndpoint);
			}

			[Fact]
			public void ReturnsDefaultEndpointWhenDockerContextIsDefault()
			{
				// Given
				ICustomConfiguration customConfiguration = new PropertiesFileConfiguration(new[] { "docker.context=default" });
				var dockerConfig = new DockerConfig(customConfiguration);

				// When
				var currentEndpoint = dockerConfig.GetCurrentEndpoint();

				// Then
				Assert.Equal(DockerCli.GetCurrentEndpoint("default"), currentEndpoint);
			}

			[Fact]
			public void ReturnsConfiguredEndpointWhenDockerContextIsCustomFromPropertiesFile()
			{
				// Given
				using var context = new ConfigMetaFile("custom", new Uri("tcp://127.0.0.1:2375/"));

				ICustomConfiguration customConfiguration = new PropertiesFileConfiguration(new[] { "docker.context=custom", $"docker.config={context.DockerConfigDirectoryPath}" });
				var dockerConfig = new DockerConfig(customConfiguration);

				// When
				var currentEndpoint = dockerConfig.GetCurrentEndpoint();

				// Then
				Assert.Equal(new Uri("tcp://127.0.0.1:2375/"), currentEndpoint);
			}

			[Fact]
			public void ReturnsConfiguredEndpointWhenDockerContextIsCustomFromConfigFile()
			{
				// Given
				using var context = new ConfigMetaFile("custom", new Uri("tcp://127.0.0.1:2375/"));

				// This test reads the current context JSON node from the Docker config file.
				ICustomConfiguration customConfiguration = new PropertiesFileConfiguration(new[] { $"docker.config={context.DockerConfigDirectoryPath}" });
				var dockerConfig = new DockerConfig(customConfiguration);

				// When
				var currentEndpoint = dockerConfig.GetCurrentEndpoint();

				// Then
				Assert.Equal(new Uri("tcp://127.0.0.1:2375/"), currentEndpoint);
			}

			[SkipIfHostOrContextIsSet]
			public void ReturnsActiveEndpointWhenDockerContextIsUnset()
			{
				var currentEndpoint = new DockerConfig().GetCurrentEndpoint();
				Assert.Equal(DockerCli.GetCurrentEndpoint(), currentEndpoint);
			}

			[Fact]
			public void ThrowsWhenDockerContextNotFound()
			{
				// Given
				ICustomConfiguration customConfiguration = new PropertiesFileConfiguration(new[] { "docker.context=missing" });
				var dockerConfig = new DockerConfig(customConfiguration);

				// When
				var exception = Assert.Throws<DockerConfigurationException>(() => dockerConfig.GetCurrentEndpoint());

				// Then
				Assert.Equal("The Docker context 'missing' does not exist.", exception.Message);
				Assert.IsType<DirectoryNotFoundException>(exception.InnerException);
			}

			[Fact]
			public void ThrowsWhenDockerHostNotFound()
			{
				// Given
				using var context = new ConfigMetaFile("custom", null);

				ICustomConfiguration customConfiguration = new PropertiesFileConfiguration(new[] { "docker.context=custom", $"docker.config={context.DockerConfigDirectoryPath}" });
				var dockerConfig = new DockerConfig(customConfiguration);

				// When
				var exception = Assert.Throws<DockerConfigurationException>(() => dockerConfig.GetCurrentEndpoint());

				// Then
				Assert.StartsWith("The Docker host is null or empty in ", exception.Message, StringComparison.Ordinal);
				Assert.Contains(context.DockerConfigDirectoryPath, exception.Message, StringComparison.Ordinal);
				Assert.EndsWith(" (JSONPath: Endpoints.docker.Host).", exception.Message, StringComparison.Ordinal);
				Assert.Null(exception.InnerException);
			}
		}

		public sealed class DockerHostConfigurationTests
		{
			[Fact]
			public void ReturnsActiveEndpointWhenDockerHostIsEmpty()
			{
				// Given
				ICustomConfiguration customConfiguration = new PropertiesFileConfiguration(new[] { "docker.host=" });
				var dockerConfig = new DockerConfig(customConfiguration);

				// When
				var currentEndpoint = dockerConfig.GetCurrentEndpoint();

				// Then
				Assert.Equal(DockerCli.GetCurrentEndpoint(), currentEndpoint);
			}

			[Fact]
			public void ReturnsConfiguredEndpointWhenDockerHostIsSet()
			{
				// Given
				using var context = new ConfigMetaFile("custom", null);

				ICustomConfiguration customConfiguration = new PropertiesFileConfiguration(new[] { "docker.host=tcp://127.0.0.1:2375/", $"docker.config={context.DockerConfigDirectoryPath}" });
				var dockerConfig = new DockerConfig(customConfiguration);

				// When
				var currentEndpoint = dockerConfig.GetCurrentEndpoint();

				// Then
				Assert.Equal(new Uri("tcp://127.0.0.1:2375/"), currentEndpoint);
			}
		}

		private sealed class SkipIfHostOrContextIsSet : FactAttribute
		{
			public SkipIfHostOrContextIsSet(
				[CallerFilePath][CanBeNull] string? sourceFilePath = null,
				[CallerLineNumber] int sourceLineNumber = -1)
				: base(sourceFilePath, sourceLineNumber)
			{
				const string reason = "The Docker CLI doesn't know about ~/.testcontainers.properties file.";
				var dockerHost = PropertiesFileConfiguration.Instance.GetDockerHost();
				var dockerContext = PropertiesFileConfiguration.Instance.GetDockerContext();
				Skip = dockerHost != null || dockerContext != null ? reason : null;
			}
		}

		private sealed class ConfigMetaFile : IDisposable
		{
			private const string ConfigFileJson = "{{\"currentContext\":\"{0}\"}}";

			private const string MetaFileJson = "{{\"Name\":\"{0}\",\"Metadata\":{{}},\"Endpoints\":{{\"docker\":{{\"Host\":\"{1}\",\"SkipTLSVerify\":false}}}}}}";

			public ConfigMetaFile(string context, Uri? endpoint, [CallerMemberName] string caller = "")
			{
				DockerConfigDirectoryPath = Path.Combine(TestSession.TempDirectoryPath, caller);
				var dockerContextHash = Convert.ToHexString(SHA256.HashData(Encoding.Default.GetBytes(context))).ToLowerInvariant();
				var dockerContextMetaDirectoryPath = Path.Combine(DockerConfigDirectoryPath, "contexts", "meta", dockerContextHash);
				_ = Directory.CreateDirectory(dockerContextMetaDirectoryPath);
				File.WriteAllText(Path.Combine(DockerConfigDirectoryPath, "config.json"), string.Format(CultureInfo.CurrentCulture, ConfigFileJson, context));
				File.WriteAllText(Path.Combine(dockerContextMetaDirectoryPath, "meta.json"), endpoint == null ? "{}" : string.Format(CultureInfo.CurrentCulture, MetaFileJson, context, endpoint.AbsoluteUri));
			}

			public string DockerConfigDirectoryPath { get; }

			public void Dispose()
			{
				Directory.Delete(DockerConfigDirectoryPath, true);
			}
		}
	}
}
