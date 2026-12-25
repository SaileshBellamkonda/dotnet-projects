#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Configurations;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// Passes the engine settings of the library configuration to the <c>docker</c> command.
/// </summary>
/// <remarks>
/// The command reads the environment variables itself. The settings of the properties file reach it only as variables.
/// </remarks>
internal static class DockerEngineEnvironment
{
	/// <summary>
	/// Creates a docker runtime that honours the configured engine.
	/// </summary>
	/// <param name="runner">The runner the runtime starts commands with.</param>
	/// <returns>The runtime.</returns>
	public static DockerRuntime CreateRuntime(ICliRunner runner)
	{
		IReadOnlyDictionary<string, string> variables = Read(new TestcontainersHostConfiguration(), EnvironmentConfiguration.Instance, PropertiesFileConfiguration.Instance);

		return new DockerRuntime(
			variables.Count == 0 ? runner : new Runner(runner, variables),
			name => variables.TryGetValue(name, out string? value) ? value : Environment.GetEnvironmentVariable(name));
	}

	/// <summary>
	/// Reads the variables to set for the command.
	/// </summary>
	/// <param name="testcontainers">The settings that win: the <c>tc.host</c> property, used when it is a TCP address.</param>
	/// <param name="environment">The settings of the environment variables.</param>
	/// <param name="properties">The settings of the properties file.</param>
	/// <returns>The variables by name; empty when nothing is configured.</returns>
	public static IReadOnlyDictionary<string, string> Read(ICustomConfiguration testcontainers, ICustomConfiguration environment, ICustomConfiguration properties)
	{
		ArgumentNullException.ThrowIfNull(testcontainers);
		ArgumentNullException.ThrowIfNull(environment);
		ArgumentNullException.ThrowIfNull(properties);

		Dictionary<string, string> variables = new(StringComparer.Ordinal);

		Uri? testcontainersHost = testcontainers.GetDockerHost();

		Uri? host = "tcp".Equals(testcontainersHost?.Scheme, StringComparison.OrdinalIgnoreCase)
			? testcontainersHost
			: environment.GetDockerHost() ?? properties.GetDockerHost();

		if (host is not null)
		{
			variables["DOCKER_HOST"] = host.OriginalString;
		}
		else
		{
			Add(variables, "DOCKER_CONTEXT", environment.GetDockerContext() ?? properties.GetDockerContext());
		}

		Add(variables, "DOCKER_CERT_PATH", environment.GetDockerCertPath() ?? properties.GetDockerCertPath());

		if (environment.GetDockerTlsVerify() || properties.GetDockerTlsVerify())
		{
			variables["DOCKER_TLS_VERIFY"] = "1";
		}
		else if (environment.GetDockerTls() || properties.GetDockerTls())
		{
			variables["DOCKER_TLS"] = "1";
		}

		Add(variables, "DOCKER_API_VERSION", (environment.GetDockerApiVersion() ?? properties.GetDockerApiVersion())?.ToString());

		return variables;
	}

	private static void Add(Dictionary<string, string> variables, string name, string? value)
	{
		if (!string.IsNullOrEmpty(value))
		{
			variables[name] = value;
		}
	}

	// The variables of a command win over the configured ones.
	private sealed class Runner(ICliRunner inner, IReadOnlyDictionary<string, string> variables) : ICliRunner
	{
		public Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			Dictionary<string, string> environment = new(variables, StringComparer.Ordinal);

			foreach ((string name, string value) in command.Environment ?? new Dictionary<string, string>())
			{
				environment[name] = value;
			}

			return inner.RunAsync(command with { Environment = environment }, standardOutput, standardError, cancellationToken);
		}
	}
}
