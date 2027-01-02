namespace GoldBull.ContainerRuntimes.Wslc;

/// <summary>
/// Turns a create request into the arguments of <c>wslc create</c>. Every property of the request is either applied here
/// or rejected, except the exposed ports.
/// </summary>
/// <remarks>
/// <c>wslc create</c> has no option to expose a port. Containers of a network reach every port, and a published port
/// needs no exposure, so nothing depends on it.
/// </remarks>
internal static class WslcCreateArguments
{
	/// <summary>
	/// Gets the settings of the request that the command cannot express.
	/// </summary>
	/// <param name="parameters">The create request.</param>
	/// <returns>The settings, each telling whether Docker on another runtime has it; empty if the request can be applied.</returns>
	public static IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters)
	{
		ArgumentNullException.ThrowIfNull(parameters);

		Models.HostConfig? host = parameters.HostConfig;
		ICollection<Models.EndpointSettings> endpoints = parameters.NetworkingConfig?.EndpointsConfig?.Values ?? [];
		List<SettingRejection> rejected = [];

		Reject(!string.IsNullOrEmpty(parameters.Platform), "Platform", true);
		Reject(host?.Privileged == true, "HostConfig.Privileged", true);
		Reject(host?.ExtraHosts is { Count: > 0 }, "HostConfig.ExtraHosts", true);
		Reject(!string.IsNullOrEmpty(host?.CgroupnsMode), "HostConfig.CgroupnsMode", true);
		Reject(!string.IsNullOrEmpty(host?.PidMode), "HostConfig.PidMode", true);
		Reject(host?.Binds is { Count: > 0 }, "HostConfig.Binds", true);
		Reject(host?.CapDrop is { Count: > 0 }, "HostConfig.CapDrop", true);
		Reject(host?.SecurityOpt is { Count: > 0 }, "HostConfig.SecurityOpt", true);
		Reject(host is { Memory: not 0 }, "HostConfig.Memory", true);
		Reject(host is { MemorySwap: not 0 }, "HostConfig.MemorySwap", true);
		Reject(host is { NanoCPUs: not 0 }, "HostConfig.NanoCPUs", true);
		Reject(host?.PidsLimit is > 0, "HostConfig.PidsLimit", true);
		Reject(host?.LogConfig is not null, "HostConfig.LogConfig", true);
		Reject(host?.Mounts?.Any(static mount => mount.Type == "bind" && !string.IsNullOrEmpty(mount.Source) && !IsWindowsPath(mount.Source)) == true, BindSource.Name, BindSource.SupportedByAnotherRuntime);
		Reject(host?.Mounts?.Any(static mount => mount.Type is not ("bind" or "volume" or "tmpfs")) == true, "HostConfig.Mounts.Type", false);
		Reject(endpoints.Any(static endpoint => !string.IsNullOrEmpty(endpoint.MacAddress)), "NetworkingConfig.EndpointsConfig.MacAddress", true);

		// The command takes one address, for a container with one network.
		Reject(endpoints.Count > 1 && endpoints.Any(static endpoint => !string.IsNullOrEmpty(endpoint.IPAddress)), "NetworkingConfig.EndpointsConfig.IPAddress", true);
		Reject(endpoints.Any(static endpoint => !string.IsNullOrEmpty(endpoint.Gateway)), "NetworkingConfig.EndpointsConfig.Gateway", false);

		// The command knows the shell form of a health check only, as docker does.
		Reject(parameters.Healthcheck?.Test is { Count: > 0 } test && test is not (["NONE"] or ["CMD-SHELL", _] or [""]), "Healthcheck.Test", false);

		return rejected;

		void Reject(bool condition, string name, bool supportedByAnotherRuntime)
		{
			if (condition)
			{
				rejected.Add(new SettingRejection(name, supportedByAnotherRuntime));
			}
		}
	}

	/// <summary>
	/// Gets the rejection of a bind source that is not a Windows path.
	/// </summary>
	/// <value>The rejection.</value>
	public static SettingRejection BindSource { get; } = new("HostConfig.Mounts.Source", SupportedByAnotherRuntime: true);

	/// <summary>
	/// Tells whether a bind source is an absolute Windows path.
	/// </summary>
	/// <param name="source">The bind source.</param>
	/// <returns><see langword="true" /> for a path with a drive letter or a network share.</returns>
	/// <remarks>
	/// For a Linux path such as that of the Docker socket, <c>wslc</c> creates a folder on the host instead of failing.
	/// </remarks>
	public static bool IsWindowsPath(string source)
		=> (source is [var drive, ':', '\\' or '/', ..] && char.IsAsciiLetter(drive))
			|| source is ['\\', '\\', not ('.' or '?'), ..];

	/// <summary>
	/// Builds the arguments.
	/// </summary>
	/// <param name="parameters">The create request.</param>
	/// <param name="runtime">The runtime, which translates host paths.</param>
	/// <param name="environment">The split environment of the request.</param>
	/// <param name="environmentFilePath">The env file holding <see cref="ContainerEnvironment.FileLines" />, if there are any.</param>
	/// <returns>The arguments, starting with <c>create</c>.</returns>
	/// <exception cref="RuntimeSettingNotSupportedException">The request holds a setting the command cannot express.</exception>
	/// <exception cref="ArgumentException">The request names no image, or a mount has no target.</exception>
	public static IReadOnlyList<string> Build(Models.CreateContainerParameters parameters, IContainerRuntime runtime, ContainerEnvironment environment, string? environmentFilePath)
	{
		IReadOnlyList<SettingRejection> rejected = GetRejectedSettings(parameters);

		if (rejected.Count > 0)
		{
			throw new RuntimeSettingNotSupportedException(runtime.Name, rejected[0]);
		}

		ArgumentException.ThrowIfNullOrEmpty(parameters.Image, nameof(parameters));

		// Pulling is a decision of the library, not of the command.
		List<string> arguments = ["create", "--pull", "never"];

		AddOption(arguments, "--name", parameters.Name);
		AddOption(arguments, "--hostname", parameters.Hostname);
		AddOption(arguments, "--user", parameters.User);
		AddOption(arguments, "--workdir", parameters.WorkingDir);

		foreach ((string name, string value) in parameters.Labels.OrderBy(static label => label.Key, StringComparer.Ordinal))
		{
			arguments.AddRange(["--label", $"{name}={value}"]);
		}

		if (environmentFilePath is not null)
		{
			arguments.AddRange(["--env-file", runtime.ToRuntimePath(environmentFilePath)]);
		}

		foreach (string name in environment.PassedVariables.Keys)
		{
			arguments.AddRange(["--env", name]);
		}

		AddHostSettings(arguments, parameters.HostConfig, runtime);
		AddHealthcheck(arguments, parameters.Healthcheck);
		AddNetworks(arguments, parameters.NetworkingConfig);

		// The option takes the executable only; its further elements lead the command, which starts the same process.
		List<string> command = [];

		if (parameters.Entrypoint is { Count: > 0 } entrypoint)
		{
			arguments.AddRange(["--entrypoint", entrypoint[0]]);
			command.AddRange(entrypoint.Skip(1));
		}

		command.AddRange(parameters.Cmd ?? []);
		arguments.Add(parameters.Image);
		arguments.AddRange(command);
		return arguments;
	}

	private static void AddHostSettings(List<string> arguments, Models.HostConfig? host, IContainerRuntime runtime)
	{
		if (host is null)
		{
			return;
		}

		if (host.AutoRemove)
		{
			arguments.AddRange(["--rm", "--label", $"{WslcContainerJson.AUTO_REMOVE_LABEL}=true"]);
		}

		foreach (string capability in host.CapAdd ?? [])
		{
			arguments.AddRange(["--cap-add", capability]);
		}

		foreach ((string port, IList<Models.PortBinding> bindings) in host.PortBindings ?? new Dictionary<string, IList<Models.PortBinding>>())
		{
			if (bindings is null or { Count: 0 })
			{
				arguments.AddRange(["--publish", port]);
				continue;
			}

			foreach (Models.PortBinding binding in bindings)
			{
				arguments.AddRange(["--publish", Publish(port, binding)]);
			}
		}

		foreach (Models.Mount mount in host.Mounts ?? [])
		{
			arguments.AddRange(["--mount", Mount(mount, runtime)]);
		}
	}

	private static string Publish(string port, Models.PortBinding binding)
	{
		if (string.IsNullOrEmpty(binding.HostIP))
		{
			return string.IsNullOrEmpty(binding.HostPort) ? port : $"{binding.HostPort}:{port}";
		}

		string address = binding.HostIP.Contains(':', StringComparison.Ordinal) ? $"[{binding.HostIP}]" : binding.HostIP;
		return $"{address}:{binding.HostPort}:{port}";
	}

	private static string Mount(Models.Mount mount, IContainerRuntime runtime)
	{
		ArgumentException.ThrowIfNullOrEmpty(mount.Target, nameof(mount));

		List<string> fields = [$"type={mount.Type}"];

		if (!string.IsNullOrEmpty(mount.Source))
		{
			fields.Add("source=" + (mount.Type == "bind" ? runtime.ToBindSource(mount.Source) : mount.Source));
		}

		fields.Add("target=" + mount.Target);

		if (mount.ReadOnly == true)
		{
			fields.Add("readonly");
		}

		// The command reads the value as one CSV record.
		return string.Join(',', fields.Select(static field => field.AsSpan().IndexOfAny(",\"\r\n") < 0
			? field
			: "\"" + field.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""));
	}

	private static void AddHealthcheck(List<string> arguments, Models.HealthcheckConfig? healthcheck)
	{
		if (healthcheck is null)
		{
			return;
		}

		if (healthcheck.Test is ["NONE"])
		{
			arguments.Add("--no-healthcheck");
			return;
		}

		if (healthcheck.Test is ["CMD-SHELL", string script])
		{
			arguments.AddRange(["--health-cmd", script]);
		}

		AddDuration(arguments, "--health-interval", healthcheck.Interval);
		AddDuration(arguments, "--health-timeout", healthcheck.Timeout);
		AddDuration(arguments, "--health-start-period", healthcheck.StartPeriod);

		if (healthcheck.Retries is > 0)
		{
			arguments.AddRange(["--health-retries", healthcheck.Retries.Value.ToString(CultureInfo.InvariantCulture)]);
		}
	}

	// The command splits a network value at commas and has no quoting; names and aliases of networks hold none.
	private static void AddNetworks(List<string> arguments, Models.NetworkingConfig? networking)
	{
		foreach ((string network, Models.EndpointSettings endpoint) in networking?.EndpointsConfig ?? new Dictionary<string, Models.EndpointSettings>())
		{
			arguments.AddRange(["--network", endpoint.Aliases is { Count: > 0 } aliases
				? string.Join(',', aliases.Select(static alias => "alias=" + alias).Prepend("name=" + network))
				: network]);

			AddOption(arguments, "--ip", endpoint.IPAddress);
		}
	}

	private static void AddOption(List<string> arguments, string option, string? value)
	{
		if (!string.IsNullOrEmpty(value))
		{
			arguments.AddRange([option, value]);
		}
	}

	// Zero means that the value of the image stays.
	private static void AddDuration(List<string> arguments, string option, TimeSpan? value)
	{
		if (value is { Ticks: > 0 } duration)
		{
			arguments.AddRange([option, string.Create(CultureInfo.InvariantCulture, $"{duration.Ticks * TimeSpan.NanosecondsPerTick}ns")]);
		}
	}
}
