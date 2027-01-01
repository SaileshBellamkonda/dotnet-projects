// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Text.RegularExpressions;

using Npgsql;

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The tool: runs the <c>status</c>, <c>plan</c>, <c>apply</c>, <c>index-logs</c> and <c>verify-logs</c> commands.
/// </summary>
/// <remarks>
/// No output repeats a connection string. A message is printed only for the exceptions whose message cannot hold one: the
/// ones of the server, of a failed network connection and of the script source. Of any other exception only the type is
/// named.
/// </remarks>
internal static partial class DatabaseApplication
{
	/// <summary>
	/// The environment variable that holds the connection string when <c>--connection</c> is not given.
	/// </summary>
	internal const string CONNECTION_VARIABLE = "GOLDBULL_DB_CONNECTION";

	private const string UNUSABLE_CONNECTION =
		"the connection string cannot be used: check its keywords and quote a value that holds ';' or '='";

	private const string HELP =
		"Deploys the GoldBull PostgreSQL schema scripts.\n"
		+ "\n"
		+ $"Usage: {DeployArgumentsParser.SYNOPSIS}\n"
		+ "\n"
		+ "Commands:\n"
		+ "  status   Show the installed and available version of each schema.\n"
		+ "  plan     List the scripts that apply would run. Changes nothing.\n"
		+ "           '+' marks a script that runs in the transaction of the line above.\n"
		+ "           '(forced repair)' marks a repair of a schema that was not selected.\n"
		+ "           '(replay)' marks an old script that --replay runs.\n"
		+ "  apply    Run the pending scripts and stop at the first failure. Each script has its own\n"
		+ "           transaction, except that a script which breaks a schema shares one with its repair.\n"
		+ "  index-logs\n"
		+ "           Build the indexes of logging.logs that a script left to build, one partition at a\n"
		+ "           time, while entries are written. It can be stopped and run again.\n"
		+ "  verify-logs\n"
		+ "           Compare the log entries with their signed checkpoints. Changes nothing.\n"
		+ "\n"
		+ "Options:\n"
		+ "  --schema <name>        Work on this schema and the schemas it depends on. Repeat for more. Default: all.\n"
		+ "  --path <folder>        Read schemas.json and the scripts from a folder instead of the built-in ones.\n"
		+ $"  --connection <string>  The Npgsql connection string. It wins over {CONNECTION_VARIABLE}.\n"
		+ "  --dry-run              index-logs only. List the indexes to build and change nothing.\n"
		+ "  --replay               plan and apply only. For a schema that the database is past a break of, and\n"
		+ "                         that no full-install script covers: run its old scripts and their repairs in\n"
		+ "                         one transaction. A function body can still fail when it is called.\n"
		+ "  --public-key <file>    verify-logs only. A trusted public key in PEM form. Repeat after a key change.\n"
		+ "  --published <file>     verify-logs only. The published checkpoints. Without it, the removal of the\n"
		+ "                         newest checkpoints cannot be seen.\n"
		+ "  -h, --help             Print this help.\n"
		+ "\n"
		+ "Connection:\n"
		+ $"  Set {CONNECTION_VARIABLE} to keep the password off the process list, which shows the arguments\n"
		+ "  of every program to other users of the machine.\n"
		+ "\n"
		+ "Exit codes: 0 done, 1 a script or the database failed or an index is left invalid, 2 usage error, 130 cancelled.\n"
		+ "verify-logs also: 3 altered, removed or added, 4 nothing altered but not all of it can be proven.\n";

	/// <summary>
	/// Runs one command.
	/// </summary>
	/// <param name="args">The arguments of the process.</param>
	/// <param name="connectionVariable">The value of <see cref="CONNECTION_VARIABLE"/>, or <see langword="null"/> when it is not set.</param>
	/// <param name="standardOutput">The stream that receives the result.</param>
	/// <param name="standardError">The stream that receives the line of an error.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code; see <see cref="ExitCodes"/>.</returns>
	/// <remarks>Text goes to the streams as UTF-8 without a byte order mark and with line feeds.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "An unhandled exception would print its message and stack, which can hold parts of the connection string.")]
	internal static async Task<int> RunAsync(
		IReadOnlyList<string> args,
		string? connectionVariable,
		Stream standardOutput,
		Stream standardError,
		CancellationToken cancellationToken = default)
	{
		try
		{
			return await ExecuteAsync(args, connectionVariable, standardOutput, standardError, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return Fail(standardError, ExitCodes.CANCELLED, "cancelled");
		}
		catch (PostgresException exception) when (exception.SqlState == "3D000" || exception.SqlState.StartsWith("28", StringComparison.Ordinal))
		{
			// The server repeats the database or user name, which holds the password when a ';' is missing before it.
			return Fail(standardError, ExitCodes.DEPLOYMENT_ERROR,
				$"{exception.SqlState}: the server refused the connection; check the database name, user name and password of the connection string");
		}
		catch (InvalidDataException exception)
		{
			// A version function of the database that is not trusted; the message is the runner's own.
			return Fail(standardError, ExitCodes.DEPLOYMENT_ERROR, exception.Message);
		}
		catch (Exception exception)
		{
			return Fail(standardError, ExitCodes.DEPLOYMENT_ERROR, Describe(exception));
		}
	}

	// Only the messages that cannot hold a part of the connection string are repeated.
	private static string Describe(Exception exception) => exception switch
	{
		PostgresException server => $"{server.SqlState}: {server.MessageText}",
		NpgsqlException { InnerException: (SocketException or TimeoutException) and { } cause } network => network.Message + ": " + cause.Message,
		NpgsqlException network => network.Message,
		SocketException socket => "the server cannot be reached: " + socket.Message,
		_ => $"unexpected failure ({exception.GetType().Name})",
	};

	private static async Task<int> ExecuteAsync(
		IReadOnlyList<string> args,
		string? connectionVariable,
		Stream standardOutput,
		Stream standardError,
		CancellationToken cancellationToken)
	{
		if (!DeployArgumentsParser.TryParse(args, out DeployArguments? arguments, out string? error))
		{
			return Fail(standardError, ExitCodes.USAGE_ERROR, error);
		}

		if (arguments.Command == DeployCommand.Help)
		{
			Write(standardOutput, HELP);
			return ExitCodes.SUCCESS;
		}

		string? connectionString = arguments.ConnectionString ?? connectionVariable;
		if (string.IsNullOrWhiteSpace(connectionString))
		{
			return Fail(standardError, ExitCodes.USAGE_ERROR, "no connection string: set " + CONNECTION_VARIABLE + " or give --connection");
		}

		if (arguments.Command == DeployCommand.IndexLogs)
		{
			return await IndexLogsAsync(connectionString, arguments, standardOutput, standardError, cancellationToken).ConfigureAwait(false);
		}

		if (arguments.Command == DeployCommand.VerifyLogs)
		{
			return await VerifyLogsAsync(connectionString, arguments, standardOutput, standardError, cancellationToken).ConfigureAwait(false);
		}

		IScriptSource source = arguments.ScriptFolder is null ? new EmbeddedScriptSource() : new DirectoryScriptSource(arguments.ScriptFolder);
		ScriptCatalog catalog;
		try
		{
			catalog = ScriptCatalog.Load(source);
		}
		catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
		{
			return Fail(standardError, ExitCodes.USAGE_ERROR, "the scripts cannot be read: " + exception.Message);
		}

		string? unknown = arguments.Schemas.FirstOrDefault(schema => !catalog.Schemas.Contains(schema));
		if (unknown is not null)
		{
			// The value is repeated only when it looks like a name.
			string named = PlainName().IsMatch(unknown) ? $" '{unknown}'" : string.Empty;

			return Fail(standardError, ExitCodes.USAGE_ERROR, $"unknown schema{named}; the schemas are: {string.Join(", ", catalog.Schemas)}");
		}

		try
		{
			DeploymentRunner runner = new(source, connectionString)
			{
				Replay = arguments.Replay,
				Waiting = () => WriteNotices(standardError, ["waiting for another deployment of this database to finish"]),
			};

			return arguments.Command switch
			{
				DeployCommand.Status => await StatusAsync(runner, arguments, standardOutput, standardError, cancellationToken).ConfigureAwait(false),
				DeployCommand.Plan => await PlanAsync(runner, arguments, standardOutput, standardError, cancellationToken).ConfigureAwait(false),
				_ => await ApplyAsync(runner, arguments, standardOutput, standardError, cancellationToken).ConfigureAwait(false),
			};
		}
		catch (ArgumentException)
		{
			// The schemas are checked above, so only the connection string is left. Npgsql repeats parts of it in messages.
			return Fail(standardError, ExitCodes.USAGE_ERROR, UNUSABLE_CONNECTION);
		}
	}

	private static async Task<int> IndexLogsAsync(
		string connectionString,
		DeployArguments arguments,
		Stream standardOutput,
		Stream standardError,
		CancellationToken cancellationToken)
	{
		try
		{
			string? failure = await new LogIndexRunner(connectionString)
				.RunAsync(arguments.DryRun, line => Write(standardOutput, OneLine(line) + "\n"), cancellationToken)
				.ConfigureAwait(false);

			return failure is null ? ExitCodes.SUCCESS : Fail(standardError, ExitCodes.DEPLOYMENT_ERROR, failure);
		}
		catch (ArgumentException)
		{
			return Fail(standardError, ExitCodes.USAGE_ERROR, UNUSABLE_CONNECTION);
		}
	}

	private static async Task<int> VerifyLogsAsync(
		string connectionString,
		DeployArguments arguments,
		Stream standardOutput,
		Stream standardError,
		CancellationToken cancellationToken)
	{
		try
		{
			(int exitCode, string? error) = await LogVerification
				.RunAsync(connectionString, arguments, line => Write(standardOutput, OneLine(line) + "\n"), cancellationToken)
				.ConfigureAwait(false);

			return error is null ? exitCode : Fail(standardError, exitCode, error);
		}
		catch (ArgumentException)
		{
			return Fail(standardError, ExitCodes.USAGE_ERROR, UNUSABLE_CONNECTION);
		}
	}

	private static async Task<int> StatusAsync(
		DeploymentRunner runner,
		DeployArguments arguments,
		Stream standardOutput,
		Stream standardError,
		CancellationToken cancellationToken)
	{
		IReadOnlyList<SchemaStatus> status = await runner.GetStatusAsync(arguments.Schemas, cancellationToken).ConfigureAwait(false);
		int width = Math.Max(13, status.Max(static schema => schema.Schema.Length) + 2);

		StringBuilder text = new();
		text.Append("schema".PadRight(width)).Append("installed  available\n");
		foreach (SchemaStatus schema in status)
		{
			text.Append(CultureInfo.InvariantCulture, $"{schema.Schema.PadRight(width)}{schema.Installed,9}  {schema.Available,9}\n");
		}

		WriteNotices(
			standardError,
			[.. status.Where(static schema => schema.Installed > schema.Available)
				.Select(static schema => DeploymentPlanner.NewerSchemaNotice(schema.Schema, schema.Installed, schema.Available))]);
		Write(standardOutput, text.ToString());
		return ExitCodes.SUCCESS;
	}

	private static async Task<int> PlanAsync(
		DeploymentRunner runner,
		DeployArguments arguments,
		Stream standardOutput,
		Stream standardError,
		CancellationToken cancellationToken)
	{
		DeploymentPlan plan = await runner.PlanAsync(arguments.Schemas, cancellationToken).ConfigureAwait(false);
		if (plan.Refusal is not null)
		{
			return Fail(standardError, ExitCodes.DEPLOYMENT_ERROR, plan.Refusal);
		}

		WriteNotices(standardError, plan.Notices);

		StringBuilder text = new();
		foreach (IReadOnlyList<DatabaseScript> group in plan.Groups)
		{
			for (int index = 0; index < group.Count; index++)
			{
				text.Append(index == 0 ? string.Empty : "+ ").Append(group[index].Path)
					.Append(plan.Forced.Contains(group[index].Id) ? " (forced repair)" : string.Empty)
					.Append(plan.Replayed.Contains(group[index].Id) ? " (replay)\n" : "\n");
			}
		}

		Write(standardOutput, plan.Groups.Count == 0 ? "No pending scripts.\n" : text.ToString());
		return ExitCodes.SUCCESS;
	}

	private static async Task<int> ApplyAsync(
		DeploymentRunner runner,
		DeployArguments arguments,
		Stream standardOutput,
		Stream standardError,
		CancellationToken cancellationToken)
	{
		DeploymentResult result = await runner.ApplyAsync(arguments.Schemas, cancellationToken).ConfigureAwait(false);
		if (result.Refusal is not null)
		{
			return Fail(standardError, ExitCodes.DEPLOYMENT_ERROR, result.Refusal);
		}

		WriteNotices(standardError, result.Notices);

		StringBuilder text = new();
		foreach (DatabaseScript script in result.Applied)
		{
			text.Append("applied ").Append(script.Path).Append('\n');
		}

		int count = result.Applied.Count;
		text.Append(count == 0 && result.Failure is null
			? "No pending scripts.\n"
			: string.Create(CultureInfo.InvariantCulture, $"{count} script{(count == 1 ? string.Empty : "s")} applied.\n"));
		Write(standardOutput, text.ToString());

		if (result.Failure is not { } failure)
		{
			return ExitCodes.SUCCESS;
		}

		int exitCode = failure.Interruption is OperationCanceledException ? ExitCodes.CANCELLED : ExitCodes.DEPLOYMENT_ERROR;

		return Fail(standardError, exitCode, Describe(failure));
	}

	private static string Describe(ScriptFailure failure)
	{
		string scripts = "Scripts of its transaction: " + string.Join(", ", failure.Group.Select(static script => script.Path));
		string unknown = "The outcome of its transaction is unknown; check with status. " + scripts;
		if (failure.Interruption is { } interruption)
		{
			string reason = interruption is OperationCanceledException ? "cancelled" : Describe(interruption);

			return failure.OutcomeUnknown
				? $"{failure.Script.Path}: the run stopped ({reason}). {unknown}"
				: $"{failure.Script.Path}: the run stopped ({reason}) before its transaction began, so none of it ran.";
		}

		if (failure.EndedTransaction)
		{
			string error = failure.SqlState.Length == 0 ? string.Empty : $" and then failed ({failure.SqlState}: {failure.Message})";

			return $"{failure.Script.Path} ended its own transaction{error}, so what it did may already be committed. "
				+ "Check the database before the next run. " + scripts;
		}

		if (failure.OutcomeUnknown)
		{
			return $"{failure.Script.Path} failed: {failure.SqlState}: {failure.Message}. {unknown}";
		}

		string replay = string.Empty;
		if (failure.ReplayedFromVersion is { } version && IsRejection(failure.SqlState))
		{
			replay = $". The replay was rejected: the schema '{failure.Script.Schema}' cannot be replayed on this database"
				+ (version == 0 ? " and needs a full-install script" : string.Empty);
		}

		return failure.Group.Count > 1
			? $"{failure.Script.Path} failed: {failure.SqlState}: {failure.Message}. Its transaction was rolled back, so none of these ran: "
				+ string.Join(", ", failure.Group.Select(static script => script.Path)) + replay
			: $"{failure.Script.Path} failed and was rolled back: {failure.SqlState}: {failure.Message}";
	}

	// A lock, a resource, an operator, a missing right, a read-only server or a guard of a script stopped the statement, which
	// says nothing about whether the old scripts still fit.
	private static bool IsRejection(string sqlState) =>
		sqlState is not ("55P03" or "42501" or "25006")
		&& !(sqlState.Length >= 2 && sqlState[..2] is "08" or "40" or "53" or "57" or "58" or "SV");

	private static void WriteNotices(Stream standardError, IReadOnlyList<string> notices)
	{
		foreach (string notice in notices)
		{
			Write(standardError, "notice: " + OneLine(notice) + "\n");
		}
	}

	// One line, whatever a server or a file system puts into a message.
	private static string OneLine(string message) =>
		string.Concat(message.ReplaceLineEndings(" ").Select(static c => char.IsControl(c) ? ' ' : c));

	private static int Fail(Stream standardError, int exitCode, string message)
	{
		Write(standardError, "error: " + OneLine(message) + "\n");
		return exitCode;
	}

	private static void Write(Stream stream, string text)
	{
		stream.Write(Encoding.UTF8.GetBytes(text));
		stream.Flush();
	}

	[GeneratedRegex("^[a-z0-9_]{1,63}\\z", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex PlainName();
}
