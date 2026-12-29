// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The results of one run of a rule pack over devices.
/// </summary>
/// <remarks>
/// A report is made from the reports of the devices and reads no clock, so the same archive versions, device facts, pack, run id and time give the same report.
/// </remarks>
public sealed record ComplianceReport
{
	/// <summary>Gets the identifier of the run.</summary>
	public required string RunId { get; init; }

	/// <summary>Gets when the run was made.</summary>
	public required DateTimeOffset CreatedAt { get; init; }

	/// <summary>Gets the identifier of the rule pack.</summary>
	public required string PackId { get; init; }

	/// <summary>Gets the version of the rule pack.</summary>
	public required string PackVersion { get; init; }

	/// <summary>Gets the hash of the bytes of the rule pack.</summary>
	public required string PackSha256 { get; init; }

	/// <summary>Gets the rules of the pack, in the order of the pack.</summary>
	public required IReadOnlyList<ComplianceReportRule> Rules { get; init; }

	/// <summary>Gets the reports of the devices, in the order they were given.</summary>
	public required IReadOnlyList<ComplianceDeviceReport> Devices { get; init; }

	/// <summary>Gets how many results of each kind the run has.</summary>
	public ComplianceCounts Counts => ComplianceCounts.Of(Devices.SelectMany(static device => device.Results));

	/// <summary>Makes the report of a run.</summary>
	/// <param name="runId">The identifier of the run.</param>
	/// <param name="createdAt">When the run was made.</param>
	/// <param name="pack">The rule pack of the run.</param>
	/// <param name="devices">The reports of the devices, each made with <paramref name="pack"/>.</param>
	/// <returns>The report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="runId"/> is blank or a device was checked with another pack.</exception>
	public static ComplianceReport Create(string runId, DateTimeOffset createdAt, ComplianceRulePack pack, IEnumerable<ComplianceDeviceReport> devices)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(runId);
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(devices);

		ComplianceDeviceReport[] reports = [.. devices];
		if (!reports.All(report => string.Equals(report.PackSha256, pack.Sha256, StringComparison.Ordinal)))
		{
			throw new ArgumentException("A device was checked with another rule pack than the one of the run.", nameof(devices));
		}

		return new ComplianceReport
		{
			RunId = runId,
			CreatedAt = createdAt,
			PackId = pack.Id,
			PackVersion = pack.Version,
			PackSha256 = pack.Sha256,
			Rules = pack.Rules
				.Select(static rule => new ComplianceReportRule { Id = rule.Id, Title = rule.Title, Severity = rule.Severity, Remediation = rule.Remediation })
				.ToList()
				.AsReadOnly(),
			Devices = reports.AsReadOnly(),
		};
	}

	/// <summary>Writes the report as JSON.</summary>
	/// <returns>The JSON text.</returns>
	public string ToJson() => JsonSerializer.Serialize(this, ComplianceReportJsonContext.Default.ComplianceReport);

	/// <summary>Writes the report as CSV: a row for each evidence line, and one row for a result that has none.</summary>
	/// <returns>The CSV text, with a header row. A cell that a spreadsheet would read as a formula is written as text (see <see cref="ConfigReportCsv.Field"/>).</returns>
	public string ToCsv()
	{
		StringBuilder csv = new("runId,createdAt,packId,packVersion,packSha256,deviceKey,name,deviceType,archiveVersionId,configHash,ruleId,title,severity,outcome,lineNumber,line\r\n");
		ILookup<string, ComplianceReportRule> rules = Rules.ToLookup(static rule => rule.Id, StringComparer.Ordinal);
		foreach (ComplianceDeviceReport device in Devices)
		{
			foreach (ComplianceRuleResult result in device.Results)
			{
				// A result without evidence still has a row.
				foreach (ComplianceEvidence? evidence in result.Evidence.DefaultIfEmpty())
				{
					string?[] fields =
					[
						RunId,
						CreatedAt.ToString("O", CultureInfo.InvariantCulture),
						PackId,
						PackVersion,
						PackSha256,
						device.DeviceKey,
						device.Name,
						device.DeviceType,
						device.ArchiveVersionId,
						device.ConfigHash,
						result.RuleId,
						rules[result.RuleId].FirstOrDefault()?.Title,
						result.Severity.ToString(),
						result.Outcome.ToString(),
						evidence?.LineNumber.ToString(CultureInfo.InvariantCulture),
						evidence?.Line,
					];
					_ = csv.AppendJoin(',', fields.Select(ConfigReportCsv.Field)).Append("\r\n");
				}
			}
		}

		return csv.ToString();
	}

	/// <summary>Writes the report as Markdown.</summary>
	/// <returns>The Markdown text. Titles, names and remediation texts are escaped, and configuration lines stand in code blocks.</returns>
	public string ToMarkdown()
	{
		StringBuilder markdown = new("# Configuration compliance report\n\n");
		_ = markdown.Append(
			CultureInfo.InvariantCulture,
			$"Run {Escape(RunId)}, created {CreatedAt:O}. Pack {Escape(PackId)} {Escape(PackVersion)}, SHA-256 {Escape(PackSha256)}.\n\n");
		AppendCounts(markdown, Counts);

		ILookup<string, ComplianceReportRule> rules = Rules.ToLookup(static rule => rule.Id, StringComparer.Ordinal);
		foreach (ComplianceDeviceReport device in Devices)
		{
			AppendDevice(markdown, device, rules);
		}

		return markdown.ToString();
	}

	private static void AppendCounts(StringBuilder markdown, ComplianceCounts counts) =>
		_ = markdown.Append(
			CultureInfo.InvariantCulture,
			$"| Passed | Failed | Not applicable | Error |\n| --- | --- | --- | --- |\n| {counts.Passed} | {counts.Failed} | {counts.NotApplicable} | {counts.Error} |\n");

	private static void AppendDevice(StringBuilder markdown, ComplianceDeviceReport device, ILookup<string, ComplianceReportRule> rules)
	{
		_ = markdown.Append("\n## ").Append(Escape(device.DeviceKey)).Append("\n\n");
		_ = markdown.Append(
			CultureInfo.InvariantCulture,
			$"Name: {Escape(device.Name)}. Type: {Escape(device.DeviceType)}. Archive version: {Escape(device.ArchiveVersionId)}.");
		if (device.ConfigHash.Length > 0)
		{
			_ = markdown.Append(CultureInfo.InvariantCulture, $" Configuration hash: {Escape(device.ConfigHash)}.");
		}

		_ = markdown.Append("\n\n");
		AppendCounts(markdown, device.Counts);

		_ = markdown.Append("\n| Rule | Title | Severity | Result |\n| --- | --- | --- | --- |\n");
		foreach (ComplianceRuleResult result in device.Results)
		{
			_ = markdown.Append(
				CultureInfo.InvariantCulture,
				$"| {Escape(result.RuleId)} | {Escape(rules[result.RuleId].FirstOrDefault()?.Title)} | {result.Severity} | {result.Outcome} |\n");
		}

		foreach (ComplianceRuleResult result in device.Results)
		{
			string? remediation = result.Outcome == ComplianceOutcome.Failed ? rules[result.RuleId].FirstOrDefault()?.Remediation : null;
			if (result.Evidence.Count == 0 && remediation is null)
			{
				continue;
			}

			_ = markdown.Append("\n### ").Append(Escape(result.RuleId)).Append('\n');
			if (remediation is not null)
			{
				_ = markdown.Append("\nRemediation: ").Append(Escape(remediation)).Append('\n');
			}

			if (result.Evidence.Count > 0)
			{
				AppendEvidence(markdown, result.Evidence);
			}
		}
	}

	private static void AppendEvidence(StringBuilder markdown, IReadOnlyList<ComplianceEvidence> evidence)
	{
		StringBuilder block = new();
		foreach (ComplianceEvidence line in evidence)
		{
			_ = block.Append(CultureInfo.InvariantCulture, $"{line.LineNumber}: {OneLine(line.Line)}\n");
		}

		// A fence that is longer than any run of backticks of the lines cannot be closed by them.
		int longest = 0;
		int run = 0;
		for (int index = 0; index < block.Length; index++)
		{
			run = block[index] == '`' ? run + 1 : 0;
			longest = Math.Max(longest, run);
		}

		string fence = new('`', Math.Max(3, longest + 1));
		_ = markdown.Append('\n').Append(fence).Append("text\n").Append(block).Append(fence).Append('\n');
	}

	// A text of a rule or a device stays plain text: what Markdown or HTML reads is escaped, the colon, dot and at sign that make links included.
	private static string Escape(string? value)
	{
		StringBuilder escaped = new();
		foreach (char character in OneLine(value ?? string.Empty))
		{
			if ("\\`*_[]()<>|#!&~:@.$".Contains(character, StringComparison.Ordinal))
			{
				_ = escaped.Append('\\');
			}

			_ = escaped.Append(character);
		}

		return escaped.ToString();
	}

	// A control character or a line separator could start a line of its own.
	private static string OneLine(string value) =>
		string.Create(value.Length, value, static (characters, text) =>
		{
			for (int index = 0; index < text.Length; index++)
			{
				characters[index] = char.IsControl(text[index]) || text[index] is '\u2028' or '\u2029' ? ' ' : text[index];
			}
		});
}

/// <summary>
/// The source generated shape of the JSON of a report.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, WriteIndented = true)]
[JsonSerializable(typeof(ComplianceReport))]
internal sealed partial class ComplianceReportJsonContext : JsonSerializerContext;
