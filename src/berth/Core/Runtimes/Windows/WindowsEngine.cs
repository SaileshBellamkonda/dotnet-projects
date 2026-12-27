#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Windows;

/// <summary>
/// Finds the Docker engine that runs Windows containers and runs the commands of the docker runtime against it.
/// </summary>
/// <remarks>
/// The engine the command is configured for is asked first, then the named pipes of Docker Desktop and of the Windows
/// service. The first that reports Windows as its server system is kept. A failed search is repeated by the next command.
/// </remarks>
/// <param name="runner">Starts <c>docker.exe</c>.</param>
/// <param name="getEnvironmentVariable">Reads the environment.</param>
/// <param name="probeTimeout">The longest time one engine may take to answer.</param>
internal sealed class WindowsEngine(ICliRunner runner, Func<string, string?> getEnvironmentVariable, TimeSpan probeTimeout) : ICliRunner
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	public const string Executable = "docker.exe";

	private const string HostVariable = "DOCKER_HOST";

	// Docker Desktop keeps its Windows engine on a pipe of its own; an engine installed as a service uses the second.
	private static readonly string[] Pipes = ["npipe:////./pipe/dockerDesktopWindowsEngine", "npipe:////./pipe/docker_engine"];

	private volatile Found? _found;

	/// <inheritdoc />
	public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		Found found = await FindAsync(cancellationToken)
			.ConfigureAwait(false);

		Dictionary<string, string> environment = new(StringComparer.Ordinal);

		if (found.Pipe is not null)
		{
			environment[HostVariable] = found.Pipe;
		}

		// The variables of a command win, such as the engine that a pull with its own configuration folder names.
		foreach ((string name, string value) in command.Environment ?? new Dictionary<string, string>())
		{
			environment[name] = value;
		}

		return await runner.RunAsync(command with { FileName = Executable, Environment = environment }, standardOutput, standardError, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>
	/// Gets the address of the engine, searching for it if it is not known yet.
	/// </summary>
	/// <returns>The address, or <see langword="null" /> when no Windows engine answers.</returns>
	public Uri? GetEndpoint()
	{
		try
		{
			// Task.Run keeps a caller with a synchronization context from blocking itself.
			Found found = Task.Run(() => FindAsync(CancellationToken.None)).GetAwaiter().GetResult();
			return Uri.TryCreate(found.Host, UriKind.Absolute, out Uri? endpoint) ? endpoint : null;
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}

	/// <summary>
	/// Gets the value <c>DOCKER_HOST</c> has for the commands, when it is known without asking the command.
	/// </summary>
	/// <returns>The pipe that was found, else the value of the environment.</returns>
	public string? GetHostVariable()
	{
		_ = GetEndpoint();
		return _found?.Pipe ?? getEnvironmentVariable(HostVariable);
	}

	private async Task<Found> FindAsync(CancellationToken cancellationToken)
	{
		if (_found is { } known)
		{
			return known;
		}

		List<string> answers = [];

		foreach (string? pipe in new string?[] { null }.Concat(Pipes))
		{
			string tried = pipe ?? "the configured engine";
			(int exitCode, string output, string error) = await AskAsync(pipe, ["version", "--format", "{{.Server.Os}}"], cancellationToken)
				.ConfigureAwait(false);

			if (exitCode == 0 && output.Equals("windows", StringComparison.OrdinalIgnoreCase))
			{
				string host = pipe ?? await GetConfiguredHostAsync(cancellationToken).ConfigureAwait(false);
				return _found = new Found(pipe, host);
			}

			answers.Add(exitCode == 0 ? $"{tried} (server system '{output}')" : $"{tried} (no answer: {error})");
		}

		throw new InvalidOperationException($"No Docker engine for Windows containers answered. Asked: {string.Join(", ", answers)}.");
	}

	private async Task<string> GetConfiguredHostAsync(CancellationToken cancellationToken)
	{
		string? host = getEnvironmentVariable(HostVariable);

		if (!string.IsNullOrEmpty(host))
		{
			return host;
		}

		(int exitCode, string output, _) = await AskAsync(null, ["context", "inspect", "--format", "{{.Endpoints.docker.Host}}"], cancellationToken)
			.ConfigureAwait(false);

		return exitCode == 0 ? output : string.Empty;
	}

	// The error is what docker.exe wrote, so that the message of a failed search says why each engine did not answer.
	private async Task<(int ExitCode, string Output, string Error)> AskAsync(string? pipe, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
	{
		CliCommand command = new(Executable, arguments)
		{
			Environment = pipe is null ? null : new Dictionary<string, string>(StringComparer.Ordinal) { [HostVariable] = pipe },
		};

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(probeTimeout);

		try
		{
			CliResult result = await runner.CaptureAsync(command, limit.Token)
				.ConfigureAwait(false);

			string error = result.ErrorText.ReplaceLineEndings(" ").Trim();

			return (result.ExitCode, result.OutputText.Trim(), error.Length > 0 ? error : $"exit code {result.ExitCode}");
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return (-1, string.Empty, $"nothing within {probeTimeout.TotalSeconds} seconds");
		}
		catch (Win32Exception exception)
		{
			throw new InvalidOperationException($"{Executable} could not be started.", exception);
		}
	}

	private sealed record Found(string? Pipe, string Host);
}
