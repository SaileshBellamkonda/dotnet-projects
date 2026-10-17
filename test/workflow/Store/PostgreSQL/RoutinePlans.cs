// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Store;

/// <summary>Reads the plans of the statements a routine runs, which <c>EXPLAIN</c> of the call does not show.</summary>
internal static partial class RoutinePlans
{
	/// <summary>
	/// Reads the scans of table partitions out of plans that carry what each node did (<c>logAnalyze</c> of
	/// <see cref="ExplainAsync(NpgsqlDataSource, string, string, bool, CancellationToken)"/>).
	/// </summary>
	/// <param name="plans">The plans <see cref="ExplainAsync(NpgsqlDataSource, string, string, bool, CancellationToken)"/> returned.</param>
	/// <returns>One entry per scan node, in plan order.</returns>
	public static IReadOnlyList<PlanScan> ReadScans(string plans)
	{
		List<PlanScan> scans = [];
		foreach (Match node in ScanNodePattern().Matches(plans))
		{
			decimal rows = decimal.Parse(node.Groups["rows"].Value, CultureInfo.InvariantCulture);
			decimal loops = decimal.Parse(node.Groups["loops"].Value, CultureInfo.InvariantCulture);
			scans.Add(new PlanScan(
				node.Groups["node"].Value,
				node.Groups["index"].Success ? node.Groups["index"].Value : null,
				node.Groups["table"].Value,
				(long)Math.Round(rows * loops)));
		}

		return scans;
	}

	[GeneratedRegex(@"^\s*(?:->\s+)?(?<node>(?:Parallel )?(?:Index(?: Only)? Scan(?: Backward)?|Seq Scan|Bitmap Heap Scan)) (?:using (?<index>\S+) )?on (?<table>\S+)(?: \S+)?\s+\(cost=[^)]*\) \(actual time=[^ ]+ rows=(?<rows>[0-9.]+) loops=(?<loops>[0-9]+)\)",
		RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ScanNodePattern();

	/// <summary>Runs a call and returns the plans of the statements run inside it, as <c>auto_explain</c> reports them.</summary>
	/// <param name="dataSource">A data source of a superuser, which loading <c>auto_explain</c> takes.</param>
	/// <param name="call">The statement that calls the routine; it names the hub <c>@hub</c>.</param>
	/// <param name="hub">The hub to bind.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>The plans, one after the other.</returns>
	public static Task<string> ExplainAsync(NpgsqlDataSource dataSource, string call, string hub, CancellationToken cancellationToken)
		=> ExplainAsync(dataSource, call, hub, logAnalyze: false, cancellationToken);

	/// <summary>Runs a call and returns the plans of the statements run inside it, as <c>auto_explain</c> reports them.</summary>
	/// <param name="dataSource">A data source of a superuser, which loading <c>auto_explain</c> takes.</param>
	/// <param name="call">The statement that calls the routine; it names the hub <c>@hub</c>.</param>
	/// <param name="hub">The hub to bind.</param>
	/// <param name="logAnalyze">Whether the plans also carry what each node did, such as the rows it returned (<c>EXPLAIN ANALYZE</c>).</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>The plans, one after the other.</returns>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The callers pass fixed literals; values are bound parameters.")]
	public static async Task<string> ExplainAsync(NpgsqlDataSource dataSource, string call, string hub, bool logAnalyze, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			StringBuilder plans = new();
			void Collect(object sender, NpgsqlNoticeEventArgs notice) => plans.AppendLine(notice.Notice.MessageText);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				// SET LOCAL and the rollback keep the settings from the next user of the pooled connection.
				NpgsqlCommand settings = new($"""
					LOAD 'auto_explain';
					SET LOCAL auto_explain.log_min_duration = 0;
					SET LOCAL auto_explain.log_nested_statements = on;
					SET LOCAL auto_explain.log_level = notice;
					SET LOCAL auto_explain.log_analyze = {(logAnalyze ? "on" : "off")};
					""", connection, transaction);
				await using (settings.ConfigureAwait(false))
				{
					_ = await settings.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}

				connection.Notice += Collect;
				NpgsqlCommand command = new(call, connection, transaction);
				await using (command.ConfigureAwait(false))
				{
					_ = command.Parameters.AddWithValue("hub", hub);
					_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}

				connection.Notice -= Collect;
				await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
			}

			return plans.ToString();
		}
	}

	/// <summary>One scan node of a plan that carries what the nodes did.</summary>
	/// <param name="Node">The node type, such as <c>Index Scan Backward</c> or <c>Seq Scan</c>.</param>
	/// <param name="Index">The index the node scans, or <see langword="null"/> when it reads the table.</param>
	/// <param name="Table">The table or partition the node reads, as the plan names it.</param>
	/// <param name="Rows">The rows the node returned, over all of its loops.</param>
	internal sealed record PlanScan(string Node, string? Index, string Table, long Rows);
}
