// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Container;

/// <summary>Records the <c>docker</c> commands of the step and answers them as an engine with no container does.</summary>
internal sealed class FakeCli : ICliRunner
{
	public List<CliCommand> Commands { get; } = [];

	/// <summary>Gets the text of the env files, read while their command ran.</summary>
	public List<string> EnvironmentFiles { get; } = [];

	/// <summary>Gets or sets what <c>logs</c> writes and returns.</summary>
	public Func<Stream, Stream, int> Logs { get; set; } = static (output, _) =>
	{
		output.Write("done\n"u8);
		return 0;
	};

	/// <summary>Gets or sets what <c>version</c> says the engine runs on.</summary>
	public string ServerOs { get; set; } = "linux";

	/// <summary>Gets or sets what <c>create</c> warns about.</summary>
	public string Warnings { get; set; } = string.Empty;

	/// <summary>Gets or sets what the start of <c>create</c> throws.</summary>
	public Exception? OnCreate { get; set; }

	/// <summary>Gets or sets the error <c>create</c> ends with.</summary>
	public string? CreateError { get; set; }

	/// <summary>Gets or sets the error <c>rm</c> ends with.</summary>
	public string? RemoveError { get; set; }

	/// <summary>Gets the arguments of the one command with this name.</summary>
	public IReadOnlyList<string> Arguments(string command)
		=> Assert.Single(Commands, entry => entry.Arguments[0] == command).Arguments;

	public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		Commands.Add(command);
		List<string> arguments = [.. command.Arguments];
		int exitCode = 0;
		switch (arguments[0])
		{
			case "container":
				standardError.Write("Error response from daemon: No such container: x\n"u8);
				exitCode = 1;
				break;
			case "create":
				if (OnCreate is not null)
				{
					throw OnCreate;
				}

				if (CreateError is not null)
				{
					standardError.Write(Encoding.UTF8.GetBytes(CreateError));
					exitCode = 1;
					break;
				}

				int file = arguments.IndexOf("--env-file");
				if (file >= 0)
				{
					EnvironmentFiles.Add(await File.ReadAllTextAsync(arguments[file + 1], cancellationToken).ConfigureAwait(false));
				}

				standardOutput.Write("0123abcd\n"u8);
				standardError.Write(Encoding.UTF8.GetBytes(Warnings));
				break;
			case "version":
				standardOutput.Write(Encoding.UTF8.GetBytes($"{{\"Server\":{{\"Os\":\"{ServerOs}\"}}}}\n"));
				break;
			case "wait":
				standardOutput.Write(Encoding.UTF8.GetBytes("0\n"));
				break;
			case "logs":
				exitCode = Logs(standardOutput, standardError);
				break;
			case "rm" when RemoveError is not null:
				standardError.Write(Encoding.UTF8.GetBytes(RemoveError));
				exitCode = 1;
				break;
			default:
				break;
		}

		return exitCode;
	}
}
