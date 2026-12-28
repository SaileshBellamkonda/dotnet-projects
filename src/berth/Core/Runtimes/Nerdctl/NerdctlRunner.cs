#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Formats.Tar;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Nerdctl;

/// <summary>
/// Runs the commands of the docker runtime with <c>nerdctl</c>, changing what <c>nerdctl</c> does differently.
/// </summary>
/// <remarks>
/// <para>
/// <c>nerdctl</c> has no <c>--config</c> flag, takes no build context from its standard input, loads a built image without
/// <c>--load</c>, lists networks without <c>--no-trunc</c>, takes no options inside <c>--network</c> and has no
/// <c>network connect</c>.
/// </para>
/// <para>
/// A port that a container publishes without a host port gets one here (<see cref="NerdctlHostPorts" />).
/// </para>
/// <para>
/// It does not remove a container made with <c>create --rm</c>, so a stop removes it. Copies into or out of one
/// container run one after another, since it mounts the file system of a stopped container for each. Log times with
/// fractions are applied here, and the timestamps it puts inside a line written in pieces are taken out.
/// </para>
/// <para>Some of its messages are reworded so that the library classifies them as it does those of Docker.</para>
/// </remarks>
/// <param name="runner">Starts <c>nerdctl</c>.</param>
/// <param name="hostPorts">Chooses a host port; <see cref="NerdctlHostPorts.Next" /> unless another one is given.</param>
internal sealed partial class NerdctlRunner(ICliRunner runner, Func<ProtocolType, int>? hostPorts = null) : ICliRunner
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	public const string Executable = "nerdctl";

	private static readonly string[] Switches = ["--rm", "--privileged", "--no-healthcheck"];

	private readonly Func<ProtocolType, int> _hostPorts = hostPorts ?? NerdctlHostPorts.Next;

	private readonly ConcurrentDictionary<string, SemaphoreSlim> _copies = new(StringComparer.Ordinal);

	/// <inheritdoc />
	public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		List<string> arguments = [.. command.Arguments];
		Dictionary<string, string> environment = new(command.Environment ?? new Dictionary<string, string>(), StringComparer.Ordinal);

		// nerdctl does not read it; the docker commands set it to name the engine of their own configuration folder.
		_ = environment.Remove("DOCKER_HOST");

		if (arguments is ["--config", var folder, ..])
		{
			environment["DOCKER_CONFIG"] = folder;
			arguments.RemoveRange(0, 2);
		}

		command = command with { FileName = Executable, Environment = environment };

		switch (arguments)
		{
			case ["network", "connect", ..]:
				throw Rejected("NetworkConnect");
			case ["build", ..]:
				return await BuildAsync(command, arguments, standardOutput, standardError, cancellationToken)
					.ConfigureAwait(false);
			case ["start", "--attach", var id]:
				return await StartAttachedAsync(command, id, standardOutput, standardError, cancellationToken)
					.ConfigureAwait(false);
			case ["network", "ls", ..]:
				_ = arguments.Remove("--no-trunc");
				break;
			case ["create", ..]:
				AssignHostPorts(arguments);
				SplitNetworkOptions(arguments);
				break;
			case ["cp", var source, var target]:
				return await CopyAsync(command, source == "-" ? target : source, standardOutput, standardError, cancellationToken)
					.ConfigureAwait(false);
			case ["stop", var id]:
				return await StopAsync(command, id, standardOutput, standardError, cancellationToken)
					.ConfigureAwait(false);
			case ["logs", ..] when NerdctlLogWindow.Prepare(arguments) is { } window:
				return await FilterAsync(command with { Arguments = arguments }, standardOutput, standardError, window.Filter, window.Filter, cancellationToken)
					.ConfigureAwait(false);
		}

		command = command with { Arguments = arguments };

		if (arguments is not (["network" or "volume" or "exec", ..] or ["image", "inspect", ..]))
		{
			return await runner.RunAsync(command, standardOutput, standardError, cancellationToken)
				.ConfigureAwait(false);
		}

		using MemoryStream error = new();

		int exitCode = await runner.RunAsync(command, standardOutput, error, cancellationToken)
			.ConfigureAwait(false);

		string text = Encoding.UTF8.GetString(error.ToArray());
		// nerdctl exits with 1 for every command of exec that failed and names its exit code in a line of its own.
		if (arguments[0] == "exec" && exitCode != 0 && ExecFailed().Match(text) is { Success: true } failed)
		{
			exitCode = int.Parse(failed.Groups["code"].Value, CultureInfo.InvariantCulture);
			text = text[..failed.Index];
		}
		else if (exitCode != 0)
		{
			text = Reword(arguments[0], text);
		}

		byte[] written = Encoding.UTF8.GetBytes(text);

		await standardError.WriteAsync(written, cancellationToken)
			.ConfigureAwait(false);

		return exitCode;
	}

	private static RuntimeSettingNotSupportedException Rejected(string setting)
		=> new(NerdctlRuntime.RuntimeName, new SettingRejection(setting, SupportedByAnotherRuntime: true));

	private static string Reword(string group, string error)
	{
		if (group == "image")
		{
			return error.StartsWith("panic:", StringComparison.Ordinal)
				? "Error: nerdctl crashed while inspecting the image, as it does for an image without layers.\n"
				: error;
		}

		if (group == "exec")
		{
			// A refusal of nerdctl itself is its only line; anything else is the output of the command that ran.
			Match refusal = Fatal().Match(error.Trim());
			return refusal.Success ? $"Error response from daemon: {refusal.Groups["message"].Value}" : error;
		}

		(Regex missing, string kind) = group == "network" ? (MissingNetwork(), "network") : (MissingVolume(), "volume");
		string[] names = [.. missing.Matches(error).Select(static match => match.Groups["name"].Value)];

		return names.Length == 0 ? error : string.Concat(names.Select(name => $"Error: no such {kind}: {name}\n"));
	}

	private async Task<int> CopyAsync(CliCommand command, string containerPath, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		string id = containerPath.Split(':')[0];
		SemaphoreSlim turn = _copies.GetOrAdd(id, static _ => new SemaphoreSlim(1, 1));

		await turn.WaitAsync(cancellationToken)
			.ConfigureAwait(false);

		try
		{
			using MemoryStream error = new();

			int exitCode = await runner.RunAsync(command, standardOutput, error, cancellationToken)
				.ConfigureAwait(false);

			string text = Encoding.UTF8.GetString(error.ToArray());

			if (exitCode != 0 && text.Contains("unable to copy: source does not exist", StringComparison.Ordinal))
			{
				text = $"Error response from daemon: Could not find the file requested in container {id}\n";
			}

			await standardError.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken)
				.ConfigureAwait(false);

			return exitCode;
		}
		finally
		{
			_ = turn.Release();
		}
	}

	// "nerdctl start --attach" returns when the container ends, without waiting for what it still copies, so the output of
	// a short run is lost. The log of the container is complete, so it is started and its log followed instead.
	private async Task<int> StartAttachedAsync(CliCommand command, string id, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		CliResult before = await runner.CaptureAsync(command with { Arguments = ["container", "inspect", "--format", "{{.State.Status}} {{.State.FinishedAt}}", id] }, cancellationToken)
			.ConfigureAwait(false);

		string[] state = before.ExitCode == 0 ? before.OutputText.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];

		int exitCode = await runner.RunAsync(command with { Arguments = ["start", id] }, Stream.Null, standardError, cancellationToken)
			.ConfigureAwait(false);

		if (exitCode != 0)
		{
			return exitCode;
		}

		List<string> logs = ["logs", "--follow"];

		if (state is ["running", ..])
		{
			// Only what is written from now on, as attaching does.
			logs.AddRange(["--tail", "0"]);
		}
		else if (state is [_, var finished] && DateTimeOffset.TryParse(finished, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset ended) && ended.Year > 1)
		{
			// A container that ran before adds what follows its last end.
			decimal seconds = (decimal)(ended - DateTimeOffset.UnixEpoch).Ticks / TimeSpan.TicksPerSecond;
			logs.AddRange(["--since", seconds.ToString(CultureInfo.InvariantCulture)]);
		}

		logs.Add(id);

		return await RunAsync(command with { Arguments = logs }, standardOutput, standardError, cancellationToken)
			.ConfigureAwait(false);
	}

	private async Task<int> StopAsync(CliCommand command, string id, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		int exitCode = await runner.RunAsync(command, standardOutput, standardError, cancellationToken)
			.ConfigureAwait(false);

		if (exitCode != 0)
		{
			return exitCode;
		}

		CliResult autoRemove = await runner.CaptureAsync(command with { Arguments = ["container", "inspect", "--format", "{{.HostConfig.AutoRemove}}", id] }, cancellationToken)
			.ConfigureAwait(false);

		if (autoRemove.ExitCode == 0 && autoRemove.OutputText.Trim() == "true")
		{
			return await runner.RunAsync(command with { Arguments = ["rm", "--force", "--volumes", id] }, Stream.Null, standardError, cancellationToken)
				.ConfigureAwait(false);
		}

		return exitCode;
	}

	private async Task<int> FilterAsync(
		CliCommand command,
		Stream standardOutput,
		Stream standardError,
		Func<ReadOnlyMemory<byte>, ReadOnlyMemory<byte>?> outputFilter,
		Func<ReadOnlyMemory<byte>, ReadOnlyMemory<byte>?> errorFilter,
		CancellationToken cancellationToken)
	{
		using NerdctlLineStream output = new(standardOutput, outputFilter);
		using NerdctlLineStream error = new(standardError, errorFilter);

		int exitCode = await runner.RunAsync(command, output, error, cancellationToken)
			.ConfigureAwait(false);

		await output.CompleteAsync(cancellationToken)
			.ConfigureAwait(false);

		await error.CompleteAsync(cancellationToken)
			.ConfigureAwait(false);

		return exitCode;
	}

	// The places of the values of an option; the options end at the image, what follows belongs to the container's command.
	private static List<int> OptionValues(List<string> arguments, string option)
	{
		List<int> values = [];
		int index = 1;

		while (index < arguments.Count && arguments[index].StartsWith("--", StringComparison.Ordinal))
		{
			if (arguments[index] == option)
			{
				values.Add(index + 1);
			}

			index += Switches.Contains(arguments[index]) ? 1 : 2;
		}

		return values;
	}

	// --publish takes [[address:]hostport:]port[/protocol]; an empty or missing host port is filled in.
	private void AssignHostPorts(List<string> arguments)
	{
		foreach (int index in OptionValues(arguments, "--publish"))
		{
			string value = arguments[index];
			int slash = value.IndexOf('/', StringComparison.Ordinal);
			string ports = slash < 0 ? value : value[..slash];
			string protocol = slash < 0 ? "tcp" : value[(slash + 1)..];
			int colon = ports.LastIndexOf(':');

			// A host port that is given stays, and so do a range and a protocol that no socket here can ask for.
			if ((colon > 0 && ports[colon - 1] != ':') || ports[(colon + 1)..].Contains('-', StringComparison.Ordinal) || protocol is not ("tcp" or "udp"))
			{
				continue;
			}

			string port = _hostPorts(protocol == "udp" ? ProtocolType.Udp : ProtocolType.Tcp).ToString(CultureInfo.InvariantCulture);

			arguments[index] = colon < 0 ? $"{port}:{value}" : value.Insert(colon, port);
		}
	}

	// The docker commands give the options of an endpoint inside --network; nerdctl has flags of its own for two of them.
	private static void SplitNetworkOptions(List<string> arguments)
	{
		List<int> networks = OptionValues(arguments, "--network");

		List<string> options = [];

		foreach (int value in networks.Where(value => arguments[value].StartsWith("name=", StringComparison.Ordinal)))
		{
			string[] fields = arguments[value].Split(',');
			arguments[value] = fields[0]["name=".Length..];

			foreach (string[] option in fields.Skip(1).Select(static field => field.Split('=', 2)))
			{
				string flag = option[0] switch
				{
					"ip" when networks.Count == 1 => "--ip",
					"mac-address" when networks.Count == 1 => "--mac-address",
					"alias" => throw Rejected("NetworkingConfig.EndpointsConfig.Aliases"),
					_ => throw Rejected("NetworkingConfig.EndpointsConfig"),
				};

				options.AddRange([flag, option[1]]);
			}
		}

		arguments.InsertRange(1, options);
	}

	// nerdctl builds a folder only, so the context that would go to the standard input is unpacked into one.
	private async Task<int> BuildAsync(CliCommand command, List<string> arguments, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		if (arguments.Contains("--shm-size"))
		{
			throw Rejected($"{nameof(Models.ImageBuildParameters)}.{nameof(Models.ImageBuildParameters.ShmSize)}");
		}

		DirectoryInfo context = Directory.CreateTempSubdirectory("berth-");

		try
		{
			await TarFile.ExtractToDirectoryAsync(command.StandardInput!, context.FullName, overwriteFiles: true, cancellationToken)
				.ConfigureAwait(false);

			_ = arguments.Remove("--load");
			arguments[^1] = context.FullName;

			// nerdctl looks for the Dockerfile from the working directory, not from the context.
			int file = arguments.IndexOf("--file");

			if (file >= 0)
			{
				arguments[file + 1] = Path.GetFullPath(Path.Combine(context.FullName, arguments[file + 1]));
			}

			// After the error of the builder nerdctl adds a line of its own, which would end the message of the failure.
			return await FilterAsync(
					command with { Arguments = arguments, StandardInput = null },
					standardOutput,
					standardError,
					static line => line,
					static line => line.Span.IndexOf("level=fatal msg=\"no image was built\""u8) < 0 ? line : null,
					cancellationToken)
				.ConfigureAwait(false);
		}
		finally
		{
			context.Delete(recursive: true);
		}
	}

	[GeneratedRegex("""time="[^"\n]*" level=fatal msg="exec failed with exit code (?<code>\d+)"\s*\z""")]
	private static partial Regex ExecFailed();

	[GeneratedRegex("""\Atime="[^"]*" level=fatal msg="(?<message>.*)"\z""")]
	private static partial Regex Fatal();

	[GeneratedRegex("""no network found matching: (?<name>[^\s"\\]+)""")]
	private static partial Regex MissingNetwork();

	[GeneratedRegex("""volume \\?"(?<name>[^"\\]+)\\?": not found""")]
	private static partial Regex MissingVolume();
}
