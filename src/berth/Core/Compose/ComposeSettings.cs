#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

using GoldBull.Berth.Containers;
using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Selection;
using GoldBull.Berth.Runtimes.Wslc;

using Microsoft.Extensions.Logging;

namespace GoldBull.Berth.Compose;

/// <summary>
/// Turns a service into the settings of its container, and chooses the engine of the Linux services.
/// </summary>
internal static class ComposeSettings
{
	/// <summary>
	/// Puts the settings of a service into the parameters of its container.
	/// </summary>
	/// <param name="parameters">The parameters, to which the service is added.</param>
	/// <param name="plan">The service.</param>
	public static void Apply(CreateContainerParameters parameters, ComposeServicePlan plan)
	{
		ArgumentNullException.ThrowIfNull(parameters);
		ArgumentNullException.ThrowIfNull(plan);

		ComposeService service = plan.Service;

		if (service.Command is { Count: > 0 } command)
		{
			parameters.Cmd = [.. command];
		}
		else if (service.Command is not null)
		{
			throw Unsupported(service, "command", "an empty value");
		}

		if (service.Entrypoint is { Count: > 0 } entrypoint)
		{
			parameters.Entrypoint = [.. entrypoint];
		}
		else if (service.Entrypoint is not null)
		{
			throw Unsupported(service, "entrypoint", "an empty value");
		}

		parameters.Env = [.. parameters.Env ?? [], .. service.Environment.Select(static variable => $"{variable.Key}={variable.Value}")];
		parameters.User = service.User ?? parameters.User;
		parameters.WorkingDir = service.WorkingDirectory ?? parameters.WorkingDir;
		parameters.Hostname = service.Hostname ?? parameters.Hostname;
		parameters.Platform = Platform(service) ?? parameters.Platform;
		parameters.Healthcheck = HealthCheck(service) ?? parameters.Healthcheck;

		foreach ((string name, string value) in service.Labels)
		{
			parameters.Labels[name] = value;
		}

		parameters.Labels[ComposeContainer.ComposeProjectLabel] = plan.Project;
		parameters.Labels[ComposeContainer.ComposeServiceLabel] = service.Name;
		parameters.Labels[ComposeContainer.ComposeContainerNumberLabel] = plan.Instance.ToString(CultureInfo.InvariantCulture);

		parameters.HostConfig ??= new HostConfig();

		if (service.AddedCapabilities.Count > 0)
		{
			parameters.HostConfig.CapAdd = [.. parameters.HostConfig.CapAdd ?? [], .. service.AddedCapabilities];
		}

		if (plan.Mounts.Count > 0 || service.TemporaryFileSystems.Count > 0)
		{
			parameters.HostConfig.Mounts =
			[
				.. parameters.HostConfig.Mounts ?? [],
				.. plan.Mounts.Select(mount => Mount(service, mount)),
				.. service.TemporaryFileSystems.Select(path => TemporaryFileSystem(service, path)),
			];
		}

		AddPorts(parameters, plan);
	}

	/// <summary>
	/// Chooses the engine of the Linux services of a project: all of them leave <c>wslc</c> when one of them needs what
	/// only <c>wsl</c> can do.
	/// </summary>
	/// <param name="services">The parameters of the Linux services.</param>
	/// <param name="runtime">The configured engine.</param>
	/// <param name="get">Gets an engine by name.</param>
	/// <param name="getUnavailableReason">Tells why an engine cannot be used.</param>
	/// <param name="logger">The logger.</param>
	/// <returns>The name of the engine.</returns>
	public static string SelectLinuxRuntime(
		IEnumerable<CreateContainerParameters> services,
		IContainerRuntime runtime,
		Func<string, IContainerRuntime> get,
		Func<string, Exception?> getUnavailableReason,
		ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(runtime);

		if (runtime.Name != WslcRuntime.RuntimeName)
		{
			return runtime.Name;
		}

		string[] reasons =
		[
			.. services
				.SelectMany(runtime.GetRejectedSettings)
				.Where(static rejection => rejection.SupportedByAnotherRuntime)
				.Select(static rejection => rejection.Name)
				.Distinct(StringComparer.Ordinal),
		];

		return RuntimeRouting.Route(runtime, reasons, getUnavailableReason, get, logger).Name;
	}

	private static NotSupportedException Unsupported(ComposeService service, string key, string what)
		=> new($"The compose key 'services.{service.Name}.{key}' with {what} is not supported.");

	/// <summary>
	/// Gets the platform that the engine has to be asked for: only one other than that of this machine, which
	/// <c>wslc</c> cannot apply.
	/// </summary>
	/// <param name="service">The service.</param>
	/// <returns>The platform, or <see langword="null" />.</returns>
	public static string? Platform(ComposeService service)
	{
		ArgumentNullException.ThrowIfNull(service);

		if (service.Platform != ComposePlatform.Linux || service.PlatformName?.Split('/') is not [_, string architecture, ..])
		{
			return null;
		}

		string host = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "amd64";

		return architecture == host ? null : service.PlatformName;
	}

	private static HealthcheckConfig? HealthCheck(ComposeService service)
	{
		if (service.HealthCheck is not { } check)
		{
			return null;
		}

		if (check.Disabled)
		{
			return new HealthcheckConfig { Test = ["NONE"] };
		}

		// The engines take the shell form only, so the words of the other form are quoted for the shell.
		IList<string>? test = check.Test switch
		{
			[] => null,
			["CMD-SHELL", ..] => [.. check.Test],
			["CMD", ..] => ["CMD-SHELL", string.Join(' ', check.Test.Skip(1).Select(word => Quote(word, service.Platform)))],
			_ => throw Unsupported(service, "healthcheck.test", $"the form '{check.Test[0]}'"),
		};

		return new HealthcheckConfig
		{
			Test = test,
			Interval = check.Interval,
			Timeout = check.Timeout,
			StartPeriod = check.StartPeriod,
			Retries = check.Retries,
		};
	}

	private static string Quote(string word, ComposePlatform platform)
	{
		if (word.Length > 0 && word.All(static character => char.IsAsciiLetterOrDigit(character) || "-_./=:".Contains(character, StringComparison.Ordinal)))
		{
			return word;
		}

		return platform == ComposePlatform.Windows
			? $"\"{word.Replace("\"", "\\\"", StringComparison.Ordinal)}\""
			: $"'{word.Replace("'", "'\\''", StringComparison.Ordinal)}'";
	}

	private static Mount Mount(ComposeService service, ComposeMount mount)
	{
		if (mount.Size is not null || mount.Mode is not null)
		{
			throw Unsupported(service, "volumes.tmpfs", "a size or a mode");
		}

		return new Mount { Type = mount.Type, Source = mount.Source, Target = mount.Target, ReadOnly = mount.ReadOnly };
	}

	private static Mount TemporaryFileSystem(ComposeService service, string path)
		=> path.Contains(':', StringComparison.Ordinal)
			? throw Unsupported(service, "tmpfs", "options")
			: new Mount { Type = "tmpfs", Target = path };

	private static void AddPorts(CreateContainerParameters parameters, ComposeServicePlan plan)
	{
		parameters.ExposedPorts ??= new Dictionary<string, EmptyStruct>(StringComparer.Ordinal);

		foreach (ComposePort port in plan.Service.Expose)
		{
			parameters.ExposedPorts[Key(port)] = default;
		}

		if (plan.Ports.Count == 0)
		{
			return;
		}

		parameters.HostConfig!.PortBindings ??= new Dictionary<string, IList<PortBinding>>(StringComparer.Ordinal);

		foreach (IGrouping<string, ComposePort> port in plan.Ports.GroupBy(Key, StringComparer.Ordinal))
		{
			parameters.ExposedPorts[port.Key] = default;
			parameters.HostConfig.PortBindings[port.Key] =
			[
				.. port.Select(static binding => new PortBinding
				{
					HostIP = binding.HostIp,
					HostPort = binding.HostPort?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
				}),
			];
		}
	}

	/// <summary>
	/// Gets the name by which the engines know a port, such as <c>80/tcp</c>.
	/// </summary>
	/// <param name="port">The port.</param>
	/// <returns>The name.</returns>
	public static string Key(ComposePort port)
	{
		ArgumentNullException.ThrowIfNull(port);

		return string.Create(CultureInfo.InvariantCulture, $"{port.ContainerPort}/{port.Protocol}");
	}
}
