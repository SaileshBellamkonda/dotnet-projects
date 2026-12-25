// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The drift of one configuration of every archived device, as <see cref="ConfigDriftAnalyzer.ReportAsync"/> gives it.
/// </summary>
/// <remarks>
/// The hunks are redacted configuration lines. Redaction is best effort, so treat a report as sensitive as the archive.
/// </remarks>
public sealed record ConfigDriftReport
{
	/// <summary>Gets when the report was made.</summary>
	/// <value>The time of the report.</value>
	public required DateTimeOffset CreatedAt { get; init; }

	/// <summary>Gets which configuration was compared.</summary>
	/// <value>The <see cref="ConfigSource"/> of the report.</value>
	public required ConfigSource Source { get; init; }

	/// <summary>Gets what the latest versions were compared with.</summary>
	/// <value><see langword="true"/> for the intended configurations, <see langword="false"/> for the previous versions.</value>
	public bool AgainstIntended { get; init; }

	/// <summary>Gets the drift of each device.</summary>
	/// <value>One entry for each device key, in ordinal order of the keys.</value>
	public required IReadOnlyList<ConfigDrift> Drifts { get; init; }

	/// <summary>Writes the report as JSON.</summary>
	/// <returns>The indented JSON with every member, the hunks included.</returns>
	public string ToJson() => JsonSerializer.Serialize(this, ConfigDriftReportJsonContext.Default.ConfigDriftReport);

	/// <summary>Writes the report as CSV.</summary>
	/// <returns>A header row and one row for each device, with CRLF line ends. The hunks are left out.</returns>
	/// <remarks>Every field goes through <see cref="ConfigReportCsv.Field"/>.</remarks>
	public string ToCsv()
	{
		StringBuilder csv = new("deviceKey,name,source,deviceType,status,added,removed,truncated,currentVersionId,baselineVersionId\r\n");
		foreach (ConfigDrift drift in Drifts)
		{
			string?[] fields =
			[
				drift.DeviceKey,
				drift.Name,
				drift.Source.ToString(),
				drift.DeviceType,
				drift.Status.ToString(),
				drift.AddedCount.ToString(CultureInfo.InvariantCulture),
				drift.RemovedCount.ToString(CultureInfo.InvariantCulture),
				drift.IsTruncated ? "true" : "false",
				drift.CurrentVersionId,
				drift.BaselineVersionId,
			];
			_ = csv.AppendJoin(',', fields.Select(ConfigReportCsv.Field)).Append("\r\n");
		}

		return csv.ToString();
	}

	/// <summary>Writes the report as Markdown.</summary>
	/// <returns>A count for each status, a table of the devices and the changed lines of each device that has hunks, with LF line ends.</returns>
	public string ToMarkdown()
	{
		StringBuilder markdown = new("# Configuration drift report\n\n");
		_ = markdown.Append(
			CultureInfo.InvariantCulture,
			$"Created {CreatedAt:O}. Source: {Source}. Compared with the {(AgainstIntended ? "intended configuration" : "previous version")}.\n\n");

		_ = markdown.Append("| Status | Devices |\n| --- | --- |\n");
		foreach (IGrouping<ConfigDriftStatus, ConfigDrift> status in Drifts.GroupBy(static drift => drift.Status).OrderBy(static group => group.Key))
		{
			_ = markdown.Append(CultureInfo.InvariantCulture, $"| {status.Key} | {status.Count()} |\n");
		}

		_ = markdown.Append("\n| Device | Name | Status | Added | Removed |\n| --- | --- | --- | --- | --- |\n");
		foreach (ConfigDrift drift in Drifts)
		{
			_ = markdown.Append(
				CultureInfo.InvariantCulture,
				$"| {Escape(drift.DeviceKey)} | {Escape(drift.Name)} | {drift.Status} | {drift.AddedCount} | {drift.RemovedCount} |\n");
		}

		foreach (ConfigDrift drift in Drifts.Where(static drift => drift.Hunks.Count > 0))
		{
			AppendChanges(markdown, drift);
		}

		return markdown.ToString();
	}

	// A key or a name must stay plain text: every punctuation mark that Markdown or HTML reads is escaped, and a control character cannot start a line.
	private static string Escape(string? value)
	{
		StringBuilder escaped = new();
		foreach (char c in value ?? string.Empty)
		{
			if ("\\`*_[]()<>|#!&~:@.".Contains(c, StringComparison.Ordinal))
			{
				_ = escaped.Append('\\');
			}

			_ = escaped.Append(char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c);
		}

		return escaped.ToString();
	}

	private static void AppendChanges(StringBuilder markdown, ConfigDrift drift)
	{
		string diff = new ConfigDiffResult { Hunks = drift.Hunks }.ToUnifiedDiff("baseline", "current").Replace('\r', ' ');

		// A fence that is longer than any run of backticks of the lines cannot be closed by them.
		int longest = 0;
		int run = 0;
		foreach (char c in diff)
		{
			run = c == '`' ? run + 1 : 0;
			longest = Math.Max(longest, run);
		}

		string fence = new('`', Math.Max(3, longest + 1));
		_ = markdown.Append("\n## ").Append(Escape(drift.DeviceKey)).Append("\n\n").Append(fence).Append("diff\n").Append(diff).Append(fence).Append('\n');
		if (drift.IsTruncated)
		{
			_ = markdown.Append("\nNot every change is shown.\n");
		}
	}
}

/// <summary>
/// The serialization metadata of <see cref="ConfigDriftReport"/>.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, WriteIndented = true)]
[JsonSerializable(typeof(ConfigDriftReport))]
internal sealed partial class ConfigDriftReportJsonContext : JsonSerializerContext;
