namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>
/// Translates each <c>GB_BERTH_DOCKER_*</c> variable into the <c>DOCKER_*</c> variable of Docker, which it overrides.
/// </summary>
/// <remarks><c>GB_BERTH_DOCKER_SOCKET_OVERRIDE</c> is a setting of Berth and is not translated.</remarks>
internal static class DockerVariables
{
	private const string PREFIX = "GB_BERTH_";

	private const string DOCKER_PREFIX = "DOCKER_";

	private const string SOCKET_OVERRIDE = PREFIX + "DOCKER_SOCKET_OVERRIDE";

	/// <summary>
	/// Reads a variable of the process.
	/// </summary>
	/// <param name="name">The name of the variable.</param>
	/// <returns>The value, or <see langword="null" /> when the variable is not set.</returns>
	public static string? Read(string name) => Read(name, Environment.GetEnvironmentVariable);

	/// <summary>
	/// Reads a variable, taking a Docker variable from its <c>GB_BERTH_</c> form when that is set.
	/// </summary>
	/// <param name="name">The name of the variable.</param>
	/// <param name="getEnvironmentVariable">Reads the environment.</param>
	/// <returns>The value, or <see langword="null" /> when neither variable is set.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="name" /> or <paramref name="getEnvironmentVariable" /> is <see langword="null" />.</exception>
	public static string? Read(string name, Func<string, string?> getEnvironmentVariable)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

		if (IsTranslated(PREFIX + name) && getEnvironmentVariable(PREFIX + name) is { Length: > 0 } value)
		{
			return value;
		}

		return getEnvironmentVariable(name);
	}

	/// <summary>
	/// Sets the Docker variables that the <c>GB_BERTH_</c> variables of a process environment name.
	/// </summary>
	/// <param name="environment">The environment of a process.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="environment" /> is <see langword="null" />.</exception>
	public static void Translate(IDictionary<string, string?> environment)
	{
		ArgumentNullException.ThrowIfNull(environment);

		foreach (string name in environment.Keys.Where(IsTranslated).ToArray())
		{
			if (environment[name] is { Length: > 0 } value)
			{
				environment[name[PREFIX.Length..]] = value;
			}
		}
	}

	private static bool IsTranslated(string name)
		=> name.StartsWith(PREFIX + DOCKER_PREFIX, StringComparison.Ordinal) && !SOCKET_OVERRIDE.Equals(name, StringComparison.Ordinal);
}
