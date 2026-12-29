// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// The engine the configuration names reaches the docker command as environment variables. The cases are those of
// the endpoint providers of the API client; its default endpoints are now the command's own.
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Unit.Configurations;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
[SuppressMessage("Performance", "CA1861:Avoid constant arrays as arguments", Justification = "Inline expected values keep each test readable.")]
public sealed class DockerEngineEnvironmentTest
{
	private const string DOCKER_HOST = "tcp://127.0.0.1:2375";

	private static readonly ICustomConfiguration _empty = new PropertiesFileConfiguration([]);

	private static readonly ICustomConfiguration _dockerHostConfiguration = new PropertiesFileConfiguration(["docker.host=" + DOCKER_HOST]);

	[Fact]
	public void NothingConfiguredSetsNoVariable() => Assert.Empty(DockerEngineEnvironment.Read(_empty, _empty));

	[Fact]
	public void DockerHostSetsTheHost()
	{
		Assert.Equal(DOCKER_HOST, DockerEngineEnvironment.Read(_dockerHostConfiguration, _empty)["DOCKER_HOST"]);
		Assert.Equal(DOCKER_HOST, DockerEngineEnvironment.Read(_empty, _dockerHostConfiguration)["DOCKER_HOST"]);
	}

	[Fact]
	public void TlsSettingsAreForwarded()
	{
		var properties = new PropertiesFileConfiguration(["docker.tls.verify=true", "docker.cert.path=/certificates"]);

		IReadOnlyDictionary<string, string> variables = DockerEngineEnvironment.Read(_empty, properties);

		Assert.Equal("1", variables["DOCKER_TLS_VERIFY"]);
		Assert.Equal("/certificates", variables["DOCKER_CERT_PATH"]);
	}
}
