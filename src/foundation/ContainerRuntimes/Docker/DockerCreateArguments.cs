namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>
/// Turns a create request into the arguments of <c>docker create</c>. Every property of the request is either applied here
/// or rejected.
/// </summary>
internal static class DockerCreateArguments
{
	/// <summary>
	/// Gets the settings of the request that the command cannot express.
	/// </summary>
	/// <param name="parameters">The create request.</param>
	/// <returns>The settings; empty if the request can be applied.</returns>
	public static IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters)
	{
		ArgumentNullException.ThrowIfNull(parameters);

		List<string> rejected = [];

		// The command knows the shell form of a health check only.
		if (parameters.Healthcheck?.Test is { Count: > 0 } test && !IsNone(test) && !IsShell(test) && !IsInherited(test))
		{
			rejected.Add("Healthcheck.Test");
		}

		if (parameters.NetworkingConfig?.EndpointsConfig?.Values.Any(endpoint => !string.IsNullOrEmpty(endpoint.Gateway)) == true)
		{
			rejected.Add("NetworkingConfig.EndpointsConfig.Gateway");
		}

		if (parameters.HostConfig?.Mounts?.Any(mount => mount.Type is not ("bind" or "volume" or "tmpfs" or "npipe")) == true)
		{
			rejected.Add("HostConfig.Mounts.Type");
		}

		return [.. rejected.Select(static name => new SettingRejection(name, SupportedByAnotherRuntime: false))];
	}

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
		AddOption(arguments, "--platform", parameters.Platform);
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

		foreach (string port in parameters.ExposedPorts?.Keys ?? [])
		{
			arguments.AddRange(["--expose", port]);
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
			arguments.Add("--rm");
		}

		if (host.Privileged)
		{
			arguments.Add("--privileged");
		}

		AddOption(arguments, "--cgroupns", host.CgroupnsMode);
		AddOption(arguments, "--pid", host.PidMode);

		foreach (string bind in host.Binds ?? [])
		{
			arguments.AddRange(["--volume", Bind(bind, runtime)]);
		}

		foreach (string capability in host.CapAdd ?? [])
		{
			arguments.AddRange(["--cap-add", capability]);
		}

		foreach (string capability in host.CapDrop ?? [])
		{
			arguments.AddRange(["--cap-drop", capability]);
		}

		foreach (string option in host.SecurityOpt ?? [])
		{
			arguments.AddRange(["--security-opt", option]);
		}

		AddLimits(arguments, host);

		foreach (string extraHost in host.ExtraHosts ?? [])
		{
			arguments.AddRange(["--add-host", extraHost]);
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

	private static void AddLimits(List<string> arguments, Models.HostConfig host)
	{
		AddNumber(arguments, "--memory", host.Memory);
		AddNumber(arguments, "--memory-swap", host.MemorySwap);

		if (host.NanoCPUs != 0)
		{
			arguments.AddRange(["--cpus", (host.NanoCPUs / 1_000_000_000m).ToString("0.#########", CultureInfo.InvariantCulture)]);
		}

		AddNumber(arguments, "--pids-limit", host.PidsLimit ?? 0);
		AddOption(arguments, "--log-driver", host.LogConfig?.Type);

		foreach ((string name, string value) in (host.LogConfig?.Config ?? new Dictionary<string, string>()).OrderBy(static option => option.Key, StringComparer.Ordinal))
		{
			arguments.AddRange(["--log-opt", $"{name}={value}"]);
		}
	}

	private static void AddNumber(List<string> arguments, string option, long value)
	{
		if (value != 0)
		{
			arguments.AddRange([option, value.ToString(CultureInfo.InvariantCulture)]);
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

	// Only a source with a drive letter is a path of the host that the runtime may have to translate.
	private static string Bind(string bind, IContainerRuntime runtime)
	{
		if (bind.Length < 2 || !char.IsAsciiLetter(bind[0]) || bind[1] != ':')
		{
			return bind;
		}

		int separator = bind.IndexOf(':', 2);
		return separator < 0 ? bind : runtime.ToBindSource(bind[..separator]) + bind[separator..];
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

		return ToCsv(fields);
	}

	private static void AddHealthcheck(List<string> arguments, Models.HealthcheckConfig? healthcheck)
	{
		if (healthcheck is null)
		{
			return;
		}

		if (healthcheck.Test is { Count: > 0 } test)
		{
			if (IsNone(test))
			{
				arguments.Add("--no-healthcheck");
				return;
			}

			if (IsShell(test))
			{
				arguments.AddRange(["--health-cmd", test[1]]);
			}
		}

		AddDuration(arguments, "--health-interval", healthcheck.Interval);
		AddDuration(arguments, "--health-timeout", healthcheck.Timeout);
		AddDuration(arguments, "--health-start-period", healthcheck.StartPeriod);

		if (healthcheck.Retries is > 0)
		{
			arguments.AddRange(["--health-retries", healthcheck.Retries.Value.ToString(CultureInfo.InvariantCulture)]);
		}
	}

	private static void AddNetworks(List<string> arguments, Models.NetworkingConfig? networking)
	{
		foreach ((string network, Models.EndpointSettings endpoint) in networking?.EndpointsConfig ?? new Dictionary<string, Models.EndpointSettings>())
		{
			List<string> fields = [.. (endpoint.Aliases ?? []).Select(static alias => "alias=" + alias)];

			if (!string.IsNullOrEmpty(endpoint.MacAddress))
			{
				fields.Add("mac-address=" + endpoint.MacAddress);
			}

			if (!string.IsNullOrEmpty(endpoint.IPAddress))
			{
				fields.Add("ip=" + endpoint.IPAddress);
			}

			arguments.AddRange(["--network", fields.Count == 0 ? network : ToCsv([$"name={network}", .. fields])]);
		}
	}

	// The command reads these values as one CSV record.
	private static string ToCsv(IEnumerable<string> fields)
		=> string.Join(',', fields.Select(static field => field.AsSpan().IndexOfAny(",\"\r\n") < 0
			? field
			: "\"" + field.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""));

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

	private static bool IsNone(IList<string> test) => test is ["NONE"];

	private static bool IsShell(IList<string> test) => test is ["CMD-SHELL", _];

	private static bool IsInherited(IList<string> test) => test is [""];
}
