// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exec;

/// <summary>
/// Parses <c>containerlab exec --format json</c> standard output into a <see cref="ContainerLabExecResult"/>.
/// </summary>
/// <remarks>
/// <para>
/// Pure and stateless (no Docker or process coupling), the same spirit as
/// <see cref="Runner.ContainerLabArgumentBuilder"/>: fully unit-testable against a captured JSON sample without
/// Docker. Factored out of <see cref="DeployedContainerLab.ExecAsync"/> specifically so the real captured sample
/// shapes can be committed as Docker-free parser tests (see <c>test/foundation/ContainerLab/Exec/</c>).
/// </para>
/// <para>
/// <see cref="DeployedContainerLab.ExecAsync"/> only ever calls <see cref="Parse"/> after confirming
/// <c>containerlab exec</c>'s own process exited <c>0</c> — a non-zero exit there is the exec mechanism itself
/// failing (node not found, topology error) and is surfaced directly as
/// <see cref="Exceptions.ContainerLabErrorCodes.COMMAND_FAILED"/> without ever reaching this parser. This parser's
/// job is therefore limited to the one confirmed success shape: a single-element dictionary, keyed by the target
/// node's full container name, whose value is a single-element list of <see cref="ContainerLabExecCommandResult"/>.
/// Anything else — zero or multiple keys, zero or multiple list entries, malformed JSON, or a missing required
/// field — is unrecognized and surfaces as <see cref="Exceptions.ContainerLabErrorCodes.UNKNOWN"/> rather than
/// being guessed at.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabExecCommandResult"/>
/// <seealso cref="ContainerLabExecJsonContext"/>
/// <seealso cref="DeployedContainerLab.ExecAsync"/>
internal static class ContainerLabExecResultParser
{
	/// <summary>How many characters of unrecognized output an exception message quotes.</summary>
	private const int QUOTED_STDOUT_LIMIT = 512;

	/// <summary>
	/// Parses the standard output of a successful <c>containerlab exec --format json</c> run.
	/// </summary>
	/// <param name="stdout">The raw standard output text.</param>
	/// <returns>The parsed exec result.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stdout"/> is <see langword="null"/>.</exception>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown, coded <see cref="Exceptions.ContainerLabErrorCodes.UNKNOWN"/>, when <paramref name="stdout"/> does not match the one confirmed success shape:
	/// a single-element dictionary, keyed by the target node's full container name, whose value is a single-element list of
	/// <see cref="ContainerLabExecCommandResult"/>.
	/// </exception>
	public static ContainerLabExecResult Parse(string stdout)
	{
		ArgumentNullException.ThrowIfNull(stdout);

		Dictionary<string, List<ContainerLabExecCommandResult>>? parsed;
		try
		{
			parsed = JsonSerializer.Deserialize(stdout, ContainerLabExecJsonContext.Instance.DictionaryStringListContainerLabExecCommandResult);
		}
		catch (JsonException ex)
		{
			throw Unrecognized(stdout, ex);
		}

		if (parsed is not { Count: 1 })
		{
			throw Unrecognized(stdout, innerException: null);
		}

		List<ContainerLabExecCommandResult> commandResults = parsed.Values.Single();
		if (commandResults is not { Count: 1 })
		{
			throw Unrecognized(stdout, innerException: null);
		}

		ContainerLabExecCommandResult commandResult = commandResults[0];
		return new ContainerLabExecResult
		{
			Stdout = commandResult.Stdout,
			Stderr = commandResult.Stderr,
			ExitCode = commandResult.ReturnCode,
		};
	}

	private static Exceptions.ContainerLabException Unrecognized(string stdout, Exception? innerException)
	{
		// The output of a command can be of any size, so only its start goes into the message.
		string quoted = stdout.Length <= QUOTED_STDOUT_LIMIT
			? stdout
			: $"{stdout[..QUOTED_STDOUT_LIMIT]}... ({stdout.Length.ToString(CultureInfo.InvariantCulture)} characters in total)";
		string message = $"containerlab exec --format json output did not match the one confirmed success shape this library models (a single-element dictionary of a single-element command-result list). Raw stdout: {quoted}";
		return innerException is null
			? Exceptions.ContainerLabException.Create(Exceptions.ContainerLabErrorCodes.UNKNOWN, message)
			: Exceptions.ContainerLabException.Create(Exceptions.ContainerLabErrorCodes.UNKNOWN, message, innerException);
	}
}
