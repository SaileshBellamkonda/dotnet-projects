#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// Turns a build request into the arguments of <c>wslc build</c>. Every setting of the request is either applied here or
/// rejected.
/// </summary>
/// <remarks>
/// The build arguments stand on the command line: <c>wslc</c> hands them to a builder inside its virtual machine, which
/// does not see the variables of the calling process. Secrets go through files.
/// </remarks>
internal static class WslcBuildArguments
{
	/// <summary>
	/// Rejects the settings the command cannot express.
	/// </summary>
	/// <param name="runtimeName">The name of the runtime.</param>
	/// <param name="request">The build request.</param>
	/// <exception cref="RuntimeSettingNotSupportedException">The request holds such a setting.</exception>
	public static void ThrowIfRejected(string runtimeName, ImageBuildRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		Models.ImageBuildParameters parameters = request.Parameters;

		// The second value tells whether docker on another runtime has the setting.
		(string Name, bool IsSet, bool Elsewhere)[] inexpressible =
		[
			(nameof(parameters.Platform), !string.IsNullOrEmpty(parameters.Platform), true),
			(nameof(parameters.NetworkMode), !string.IsNullOrEmpty(parameters.NetworkMode), true),
			(nameof(parameters.ShmSize), parameters.ShmSize is not null, true),
			(nameof(parameters.ExtraHosts), parameters.ExtraHosts is { Count: > 0 }, true),
			(nameof(parameters.CacheFrom), parameters.CacheFrom is { Count: > 0 }, true),
			(nameof(request.Ssh), request.Ssh is { Count: > 0 }, true),
			(nameof(parameters.AuthConfigs), parameters.AuthConfigs is { Count: > 0 }, false),
			(nameof(parameters.CPUPeriod), parameters.CPUPeriod is not null, false),
			(nameof(parameters.CPUQuota), parameters.CPUQuota is not null, false),
			(nameof(parameters.CPUSetCPUs), !string.IsNullOrEmpty(parameters.CPUSetCPUs), false),
			(nameof(parameters.CPUShares), parameters.CPUShares is not null, false),
			(nameof(parameters.ForceRemove), parameters.ForceRemove is false, false),
			(nameof(parameters.Memory), parameters.Memory is not null, false),
			(nameof(parameters.MemorySwap), parameters.MemorySwap is not null, false),
			(nameof(parameters.Outputs), !string.IsNullOrEmpty(parameters.Outputs), false),
			(nameof(parameters.RemoteContext), !string.IsNullOrEmpty(parameters.RemoteContext), false),
			(nameof(parameters.Remove), parameters.Remove is false, false),
			(nameof(parameters.Squash), parameters.Squash is true, false),
			(nameof(parameters.Version), !string.IsNullOrEmpty(parameters.Version) && parameters.Version != "2", false),
		];

		(string? name, _, bool elsewhere) = inexpressible.FirstOrDefault(static setting => setting.IsSet);

		if (name is not null)
		{
			throw new RuntimeSettingNotSupportedException(runtimeName, new SettingRejection($"{nameof(Models.ImageBuildParameters)}.{name}", elsewhere));
		}

		// A name with an equals sign would set another argument, one with a dash would be read as an option.
		foreach (string argument in parameters.BuildArgs?.Keys ?? [])
		{
			if (argument.Length == 0 || argument[0] == '-' || argument.Contains('=', StringComparison.Ordinal))
			{
				throw new RuntimeSettingNotSupportedException(runtimeName, new SettingRejection($"{nameof(Models.ImageBuildParameters)}.{nameof(parameters.BuildArgs)}[{argument.Split('=')[0]}]", SupportedByAnotherRuntime: false));
			}
		}
	}

	/// <summary>
	/// Builds the arguments for a build context on the standard input.
	/// </summary>
	/// <param name="request">The build request.</param>
	/// <param name="secretPaths">The files holding the secrets, by identifier.</param>
	/// <returns>The arguments, starting with <c>build</c>.</returns>
	public static IReadOnlyList<string> Build(ImageBuildRequest request, IReadOnlyDictionary<string, string> secretPaths)
	{
		Models.ImageBuildParameters parameters = request.Parameters;

		List<string> arguments = ["build", "--progress", parameters.SuppressOutput is true ? "quiet" : "plain"];

		AddOption(arguments, "--file", parameters.Dockerfile);
		AddOption(arguments, "--target", parameters.Target);

		if (parameters.NoCache is true)
		{
			arguments.Add("--no-cache");
		}

		if (!string.IsNullOrEmpty(parameters.Pull) && parameters.Pull != "0" && !bool.FalseString.Equals(parameters.Pull, StringComparison.OrdinalIgnoreCase))
		{
			arguments.Add("--pull");
		}

		AddEach(arguments, "--tag", parameters.Tags);
		AddEach(arguments, "--build-arg", parameters.BuildArgs?.Select(static argument => $"{argument.Key}={argument.Value}"));
		AddEach(arguments, "--label", parameters.Labels.Select(static label => $"{label.Key}={label.Value}"));

		// The command reads the value as one CSV record.
		AddEach(arguments, "--secret", secretPaths.Select(static secret => $"id={secret.Key},{Field("src=" + secret.Value)}"));

		arguments.Add("-");
		return arguments;
	}

	private static string Field(string field)
		=> field.AsSpan().IndexOfAny(",\"\r\n") < 0 ? field : "\"" + field.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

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
