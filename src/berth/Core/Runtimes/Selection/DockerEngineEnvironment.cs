namespace GoldBull.Berth.Runtimes.Selection;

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
		IReadOnlyDictionary<string, string> variables = Read(EnvironmentConfiguration.Instance, PropertiesFileConfiguration.Instance);

		return DockerRuntime.Create(runner, variables);
	}

	/// <summary>
	/// Reads the variables to set for the command.
	/// </summary>
	/// <param name="environment">The settings of the environment variables.</param>
	/// <param name="properties">The settings of the properties file.</param>
	/// <returns>The variables by name; empty when nothing is configured.</returns>
	public static IReadOnlyDictionary<string, string> Read(ICustomConfiguration environment, ICustomConfiguration properties)
	{
		ArgumentNullException.ThrowIfNull(environment);
		ArgumentNullException.ThrowIfNull(properties);

		Dictionary<string, string> variables = new(StringComparer.Ordinal);

		Uri? host = environment.GetDockerHost() ?? properties.GetDockerHost();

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
}
