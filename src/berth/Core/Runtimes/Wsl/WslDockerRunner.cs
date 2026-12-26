#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Wsl;

/// <summary>
/// Runs the commands of the docker runtime with the client inside the distribution.
/// </summary>
/// <remarks>
/// The arguments follow <c>wsl.exe --exec</c>, which starts the client without a shell and passes each argument on as it
/// is. The variables of a command reach it through <c>WSLENV</c>, so their values never become arguments.
/// </remarks>
/// <param name="runner">Starts <c>wsl.exe</c>.</param>
/// <param name="distribution">The distribution, which is made and started before the first command.</param>
internal sealed class WslDockerRunner(ICliRunner runner, WslDistribution distribution) : ICliRunner
{
	private const string Client = "/usr/bin/docker";

	/// <inheritdoc />
	public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		IReadOnlyDictionary<string, string> variables = command.Environment ?? new Dictionary<string, string>();

		// WSLENV is a list separated by colons, in which a slash starts the flags of an entry.
		string? unlisted = variables.Keys.FirstOrDefault(static name => name.AsSpan().IndexOfAny(':', '/') >= 0);

		if (unlisted is not null)
		{
			throw new RuntimeSettingNotSupportedException(WslRuntime.RuntimeName, new SettingRejection($"Env[{unlisted}]", SupportedByAnotherRuntime: true));
		}

		await distribution.EnsureStartedAsync(cancellationToken)
			.ConfigureAwait(false);

		CliCommand inside = WslCli.Exec(distribution.Name, [Client, .. command.Arguments]);
		Dictionary<string, string> environment = new(inside.Environment!, StringComparer.Ordinal);

		foreach ((string name, string value) in variables)
		{
			environment[name] = value;
		}

		// Replaces what the user forwards to their distributions: a forwarded DOCKER_HOST would leave this one.
		environment["WSLENV"] = string.Join(':', variables.Keys.Select(static name => name + "/u"));

		using TailStream error = new(standardError);

		int exitCode = await runner.RunAsync(inside with { Environment = environment, StandardInput = command.StandardInput }, standardOutput, error, cancellationToken)
			.ConfigureAwait(false);

		// Commands fail in ordinary use, such as the checks of a wait strategy, and looking again costs several commands.
		// So only a failure of wsl.exe itself, or a message of the client that names the socket, makes the next command look.
		if (exitCode == -1 || (exitCode != 0 && error.Tail.Span.IndexOf("/var/run/docker.sock"u8) >= 0))
		{
			distribution.Invalidate();
		}

		return exitCode;
	}
}
