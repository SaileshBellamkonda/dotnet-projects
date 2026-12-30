// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using GoldBull.Utils.Processes;

namespace GoldBull.Workflow.Steps.Terraform.Internal;

/// <content>The runs of the program. No text of it goes into a failure or a log.</content>
internal sealed partial class TerraformSteps
{
	// The most of the output of an apply that is read before it is redacted and cut
	private const int MAX_TEXT_BYTES = 16 * 1024 * 1024;

	private Task<int> InitAsync(string directory, CancellationToken cancellationToken)
		=> RunAsync("init", ["init", "-input=false", "-no-color"], directory, target: null, cancellationToken, 0);

	private async Task<IReadOnlyList<(string Address, IReadOnlyList<string> Actions)>> ShowAsync(
		string plan, string directory, CancellationToken cancellationToken)
		=> TerraformPlanReader.Read(await ReadJsonAsync("show", ["show", "-json", "-no-color", plan], directory, cancellationToken).ConfigureAwait(false));

	private async Task<ReadOnlyMemory<byte>> ReadJsonAsync(
		string command, IReadOnlyList<string> arguments, string directory, CancellationToken cancellationToken)
	{
		MemoryStream stream = new();
		_ = await RunAsync(command, arguments, directory, stream, cancellationToken, 0).ConfigureAwait(false);

		// One byte more than the cap is let through, which tells a text at the cap from a longer one
		return stream.Length > options.MaxPlanJsonBytes
			? throw Refuse($"The JSON of {command} is longer than MaxPlanJsonBytes.")
			: stream.ToArray();
	}

	private async Task<int> RunAsync(
		string command,
		IReadOnlyList<string> arguments,
		string directory,
		MemoryStream? target,
		CancellationToken cancellationToken,
		params int[] success)
	{
		bool apply = command == "apply";
		ProcessRunRequest request = new()
		{
			FileName = options.BinaryPath,
			Arguments = arguments,
			WorkingDirectory = directory,
			Environment = BuildEnvironment(),
			Timeout = options.Timeout,
			StopGracePeriod = apply ? options.ApplyStopGracePeriod : TimeSpan.Zero,
			MaxOutputLength = options.MaxOutputLength,
			StandardOutputTarget = target,
			MaxStandardOutputBytes = apply ? MAX_TEXT_BYTES : options.MaxPlanJsonBytes + 1L,
		};

		ProcessRunResult result;
		try
		{
			result = await process.RunProgram(request, cancellationToken).ConfigureAwait(false);
		}
		catch (Win32Exception exception)
		{
			throw new ProgramNotStartedException($"The program cannot be started (system error {exception.NativeErrorCode}).");
		}
		catch (ProcessNotEndedException exception)
		{
			throw Refuse($"{command} could not be ended and may still be running (process {exception.ProcessId}).");
		}

		if (apply && result.Stop == ProcessStop.Killed)
		{
			throw Refuse("apply did not stop within ApplyStopGracePeriod and was killed: the state may be locked and incomplete.");
		}

		if (result.TimedOut)
		{
			throw Refuse(apply
				? $"apply ran longer than {options.Timeout} and was stopped: the state may be incomplete."
				: $"{command} ran longer than {options.Timeout} and was ended.");
		}

		return success.Contains(result.ExitCode) ? result.ExitCode : throw Refuse($"{command} ended with exit code {result.ExitCode}.");
	}

	// The program gets the named variables of the worker and nothing else
	private Dictionary<string, string> BuildEnvironment()
	{
		Dictionary<string, string> environment = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
		foreach (string name in options.InheritedEnvironment)
		{
			if (Environment.GetEnvironmentVariable(name) is { } value)
			{
				environment[name] = value;
			}
		}

		environment["TF_IN_AUTOMATION"] = "1";
		environment["TF_INPUT"] = "0";
		return environment;
	}
}
