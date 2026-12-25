#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// Turns a build request into the arguments of <c>docker build</c>. Every parameter is either applied here or rejected.
/// </summary>
internal static class DockerBuildArguments
{
	/// <summary>
	/// Throws for a parameter the command cannot express.
	/// </summary>
	/// <param name="runtimeName">The name of the runtime.</param>
	/// <param name="parameters">The build parameters.</param>
	/// <exception cref="RuntimeSettingNotSupportedException">A parameter cannot be applied.</exception>
	public static void ThrowIfRejected(string runtimeName, Models.ImageBuildParameters parameters)
	{
		ArgumentNullException.ThrowIfNull(parameters);

		(string Name, bool IsSet)[] inexpressible =
		[
			(nameof(parameters.AuthConfigs), parameters.AuthConfigs is { Count: > 0 }),
			(nameof(parameters.CPUPeriod), parameters.CPUPeriod is not null),
			(nameof(parameters.CPUQuota), parameters.CPUQuota is not null),
			(nameof(parameters.CPUSetCPUs), !string.IsNullOrEmpty(parameters.CPUSetCPUs)),
			(nameof(parameters.CPUShares), parameters.CPUShares is not null),
			(nameof(parameters.ForceRemove), parameters.ForceRemove is false),
			(nameof(parameters.Memory), parameters.Memory is not null),
			(nameof(parameters.MemorySwap), parameters.MemorySwap is not null),
			(nameof(parameters.Outputs), !string.IsNullOrEmpty(parameters.Outputs)),
			(nameof(parameters.RemoteContext), !string.IsNullOrEmpty(parameters.RemoteContext)),
			(nameof(parameters.Remove), parameters.Remove is false),
			(nameof(parameters.Squash), parameters.Squash is true),
			(nameof(parameters.Version), !string.IsNullOrEmpty(parameters.Version) && parameters.Version != "2"),
		];

		string? rejected = inexpressible.FirstOrDefault(static setting => setting.IsSet).Name;

		if (rejected is not null)
		{
			throw new RuntimeSettingNotSupportedException(runtimeName, new SettingRejection($"{nameof(Models.ImageBuildParameters)}.{rejected}", SupportedByAnotherRuntime: false));
		}

		// The value travels as a variable of the command, which must not change how the command itself runs.
		foreach (string name in parameters.BuildArgs?.Keys ?? [])
		{
			if (name.Length == 0 || name.Contains('=', StringComparison.Ordinal) || (!IsBuilderSetting(name) && ContainerEnvironment.ConfiguresCommand(name)))
			{
				throw new RuntimeSettingNotSupportedException(runtimeName, new SettingRejection($"{nameof(Models.ImageBuildParameters)}.{nameof(parameters.BuildArgs)}[{name.Split('=')[0]}]", SupportedByAnotherRuntime: false));
			}
		}
	}

	/// <summary>
	/// Builds the arguments of a build whose context arrives on standard input.
	/// </summary>
	/// <param name="request">The build request.</param>
	/// <param name="secretPaths">The file that holds each secret, by secret ID.</param>
	/// <returns>The arguments, starting with <c>build</c>.</returns>
	public static IReadOnlyList<string> Build(ImageBuildRequest request, IReadOnlyDictionary<string, string> secretPaths)
	{
		Models.ImageBuildParameters parameters = request.Parameters;

		// Without loading, a builder outside the engine would keep the image to itself.
		List<string> arguments = ["build", "--progress", "plain", "--load"];

		AddOption(arguments, "--file", parameters.Dockerfile);
		AddOption(arguments, "--target", parameters.Target);
		AddOption(arguments, "--platform", parameters.Platform);
		AddOption(arguments, "--network", parameters.NetworkMode);
		AddOption(arguments, "--shm-size", parameters.ShmSize?.ToString(CultureInfo.InvariantCulture));

		if (parameters.NoCache is true)
		{
			arguments.Add("--no-cache");
		}

		if (!string.IsNullOrEmpty(parameters.Pull) && parameters.Pull != "0" && !bool.FalseString.Equals(parameters.Pull, StringComparison.OrdinalIgnoreCase))
		{
			arguments.Add("--pull");
		}

		if (parameters.SuppressOutput is true)
		{
			arguments.Add("--quiet");
		}

		AddEach(arguments, "--add-host", parameters.ExtraHosts);
		AddEach(arguments, "--cache-from", parameters.CacheFrom);
		AddEach(arguments, "--tag", parameters.Tags);
		AddEach(arguments, "--build-arg", parameters.BuildArgs?.Select(static argument => IsBuilderSetting(argument.Key) ? $"{argument.Key}={argument.Value}" : argument.Key));
		AddEach(arguments, "--label", parameters.Labels.Select(static label => $"{label.Key}={label.Value}"));
		AddEach(arguments, "--secret", secretPaths.Select(static secret => $"id={secret.Key},src={secret.Value}"));
		AddEach(arguments, "--ssh", request.Ssh?.Select(static ssh => ssh.Value.Any() ? $"{ssh.Key}={string.Join(',', ssh.Value)}" : ssh.Key));

		arguments.Add("-");
		return arguments;
	}

	/// <summary>
	/// Returns the variables that hold the values of the build arguments named on the command line.
	/// </summary>
	/// <param name="parameters">The build parameters.</param>
	/// <returns>The variables by name.</returns>
	public static IReadOnlyDictionary<string, string> Variables(Models.ImageBuildParameters parameters)
		=> (parameters.BuildArgs ?? new Dictionary<string, string>())
			.Where(static argument => !IsBuilderSetting(argument.Key))
			.ToDictionary(static argument => argument.Key, static argument => argument.Value ?? string.Empty, StringComparer.Ordinal);

	// The builder's own build arguments are settings, not secrets; as variables they would configure the command.
	private static bool IsBuilderSetting(string name) => name.StartsWith("BUILDKIT_", StringComparison.Ordinal);

	private static void AddOption(List<string> arguments, string option, string? value)
	{
		if (!string.IsNullOrEmpty(value))
		{
			arguments.AddRange([option, value]);
		}
	}

	private static void AddEach(List<string> arguments, string option, IEnumerable<string>? values)
	{
		foreach (string value in values ?? [])
		{
			arguments.AddRange([option, value]);
		}
	}
}
