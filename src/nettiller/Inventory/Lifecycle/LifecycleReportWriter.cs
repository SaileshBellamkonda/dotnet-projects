// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Writes a <see cref="LifecycleReport"/> to a stream as JSON, CSV or Markdown, in UTF-8.
/// </summary>
/// <remarks>
/// <para>
/// Every format writes every section of the report, dates as <c>yyyy-MM-dd</c> and statuses and reasons by name. Device text is untrusted: CSV puts an apostrophe before a cell that would start a formula and quotes
/// as RFC 4180 says, and Markdown escapes pipes and line breaks.
/// </para>
/// <para>
/// <b>CSV.</b> The file starts with a byte order mark, so that a spreadsheet reads it as UTF-8. Each section is a header row followed by its rows. The first
/// column of every row holds the name of the section, and shorter rows are padded so that all rows have the same number of cells.
/// </para>
/// <para>
/// <b>JSON</b> holds the members of the report, with every attribute of a skipped device. CSV and Markdown show its manufacturer, model, part number and site.
/// </para>
/// <para>The stream stays open.</para>
/// </remarks>
public static class LifecycleReportWriter
{
	private static readonly SearchValues<char> _quoted = SearchValues.Create(",;\"\r\n");

	/// <summary>Writes the report as one JSON object.</summary>
	/// <param name="report">The report.</param>
	/// <param name="destination">The stream to write to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	public static async Task WriteJsonAsync(LifecycleReport report, Stream destination, CancellationToken cancellationToken)
	{
		Check(report, destination, cancellationToken);
		await JsonSerializer.SerializeAsync(destination, report, LifecycleReportJsonContext.Default.LifecycleReport, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Writes the report as CSV.</summary>
	/// <param name="report">The report.</param>
	/// <param name="destination">The stream to write to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	public static async Task WriteCsvAsync(LifecycleReport report, Stream destination, CancellationToken cancellationToken)
	{
		Check(report, destination, cancellationToken);
		await WriteTextAsync(Csv(report), destination, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Writes the report as Markdown.</summary>
	/// <param name="report">The report.</param>
	/// <param name="destination">The stream to write to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	public static async Task WriteMarkdownAsync(LifecycleReport report, Stream destination, CancellationToken cancellationToken)
	{
		Check(report, destination, cancellationToken);
		await WriteTextAsync(Markdown(report), destination, cancellationToken).ConfigureAwait(false);
	}

	// Called from async methods only, so these failures belong to the task, as those of the writing do.
	private static void Check(LifecycleReport report, Stream destination, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(report);
		ArgumentNullException.ThrowIfNull(destination);
		cancellationToken.ThrowIfCancellationRequested();
	}

	private static async Task WriteTextAsync(string text, Stream destination, CancellationToken cancellationToken) =>
		await destination.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken).ConfigureAwait(false);

	private static string Csv(LifecycleReport report)
	{
		LifecycleReportTable[] tables = [.. LifecycleReportTable.Of(report)];
		int width = 1 + tables.Max(static table => table.Columns.Length);

		StringBuilder csv = new("\uFEFF");
		foreach (LifecycleReportTable table in tables)
		{
			AppendCsvRow(csv, "Section", table.Columns, width);
			foreach (string?[] row in table.Rows)
			{
				AppendCsvRow(csv, table.Title, row, width);
			}
		}

		return csv.ToString();
	}

	private static void AppendCsvRow(StringBuilder csv, string section, string?[] cells, int width)
	{
		_ = csv.Append(CsvField(section));
		foreach (string? cell in cells)
		{
			_ = csv.Append(',').Append(CsvField(cell));
		}

		_ = csv.Append(',', width - 1 - cells.Length).Append("\r\n");
	}

	// A spreadsheet runs a cell that starts like a formula, also with the full width forms of the signs. The semicolon separates cells in some locales.
	private static string CsvField(string? value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return string.Empty;
		}

		string safe = "=+-@\t\r\n\uFF1D\uFF0B\uFF0D\uFF20".Contains(value[0], StringComparison.Ordinal) ? "'" + value : value;

		return safe.AsSpan().ContainsAny(_quoted) ? "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : safe;
	}

	private static string Markdown(LifecycleReport report)
	{
		StringBuilder markdown = new("# Hardware lifecycle report\n");
		if (report.IsStale)
		{
			_ = markdown.Append("\nThe inventory listing is stale: it was served from a cache because the source could not be read.\n");
		}

		foreach (LifecycleReportTable table in LifecycleReportTable.Of(report))
		{
			_ = markdown.Append("\n## ").Append(table.Title).Append("\n\n");
			string?[][] rows = [.. table.Rows];
			if (rows.Length == 0)
			{
				_ = markdown.Append("None.\n");
				continue;
			}

			AppendMarkdownRow(markdown, table.Columns);
			AppendMarkdownRow(markdown, [.. table.Columns.Select(static _ => "---")], escape: false);
			foreach (string?[] row in rows)
			{
				AppendMarkdownRow(markdown, row);
			}
		}

		return markdown.ToString();
	}

	private static void AppendMarkdownRow(StringBuilder markdown, string?[] cells, bool escape = true)
	{
		_ = markdown.Append('|');
		foreach (string? cell in cells)
		{
			_ = markdown.Append(' ');
			foreach (char c in cell ?? string.Empty)
			{
				// The backslash is escaped too, or one in the text would undo the escape of the mark behind it.
				if (escape && "\\`*_[]()<>|#!&~".Contains(c, StringComparison.Ordinal))
				{
					_ = markdown.Append('\\');
				}

				_ = markdown.Append(char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c);
			}

			_ = markdown.Append(" |");
		}

		_ = markdown.Append('\n');
	}
}
