// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Builds one pack from the bytes of its file, or refuses it whole. Nothing is skipped and nothing is guessed: a rule that is half understood would report a
/// device as compliant with a check that was never run.
/// </summary>
/// <remarks>Messages name the rule and the member. The one thing they take from the file is a rule id, and only one that has the form of an id.</remarks>
/// <param name="archive">The archive options whose platform patterns the literals are tested with, or <see langword="null"/>.</param>
internal sealed class RulePackBuilder(ConfigArchiveOptions? archive)
{
	private const string ID_FORM = "must have 1 to 64 letters, digits, dots, hyphens or underscores";

	// Enough for the deepest pack that is allowed; a document that nests further is refused before it is walked.
	private static readonly JsonDocumentOptions _documentOptions = new()
	{
		MaxDepth = 32,
		AllowTrailingCommas = false,
		CommentHandling = JsonCommentHandling.Disallow,
		AllowDuplicateProperties = false,
	};

	// The names a message may repeat from the path of a serializer error: any other is text of the file.
	private static readonly FrozenSet<string> _memberNames = FrozenSet.Create(
		StringComparer.Ordinal,
		"id", "version", "rules", "title", "severity", "appliesTo", "check", "remediation", "references", "deviceTypes", "roles", "sites", "tags", "excludedDevices",
		"kind", "literal", "regex", "requireSection", "when", "checks", "lines");

	private int _patterns;

	/// <summary>Builds the pack.</summary>
	/// <param name="content">The bytes of the file.</param>
	/// <returns>The pack.</returns>
	/// <exception cref="InvalidDataException">The content is not a rule pack.</exception>
	/// <exception cref="ArgumentException">A platform pattern of the archive options is not a valid regular expression.</exception>
	internal ComplianceRulePack Build(byte[] content)
	{
		ReadOnlyMemory<byte> text = content.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? content.AsMemory(Encoding.UTF8.Preamble.Length) : content;
		if (!Utf8.IsValid(text.Span))
		{
			throw NotJson();
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(text, _documentOptions);
			if (document.RootElement.ValueKind != JsonValueKind.Object)
			{
				throw Refused("it is not a JSON object");
			}

			RulePackDocument pack = Read(document.RootElement, RulePackJsonContext.Default.RulePackDocument, "the pack");
			string id = Id(pack.Id, "the pack");
			string version = pack.Version is { } value && FeatureNames.IsValidName(value) ? value : throw Refused($"the pack, member 'version' {ID_FORM}");

			return new ComplianceRulePack
			{
				Id = id,
				Version = version,
				Rules = Rules(pack.Rules),
				Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
			};
		}
		catch (Exception ex) when (ex is JsonException or InvalidOperationException)
		{
			// An InvalidOperationException comes from an escape that names no character. Neither message is passed on, because both can quote the file.
			throw NotJson();
		}
	}

	private static InvalidDataException Refused(string problem) => new($"The rule pack is refused: {problem}.");

	private static InvalidDataException NotJson() => Refused("it is not valid JSON in UTF-8, or a member stands twice");

	private static T Read<T>(JsonElement element, JsonTypeInfo<T> type, string where)
		where T : class
	{
		try
		{
			return element.Deserialize(type) ?? throw Refused($"{where} is not a JSON object");
		}
		catch (JsonException exception)
		{
			string path = exception.Path ?? string.Empty;
			string member = path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : string.Empty;
			bool known = member.Length > 0 && member.Split('.').All(static part => _memberNames.Contains(part.Split('[')[0]));
			throw Refused(known
				? $"{where}, member '{member}' is not known or has a value of the wrong type"
				: $"{where} has an unknown member or a value of the wrong type");
		}
	}

	private static string Id(string? value, string where) =>
		value is not null && FeatureNames.IsValidName(value) ? value : throw Refused($"{where}, member 'id' {ID_FORM}");

	private static ReadOnlyCollection<string> Texts(List<string?>? values, string where, string member)
	{
		if (values is null)
		{
			return ReadOnlyCollection<string>.Empty;
		}

		return values.Any(string.IsNullOrWhiteSpace)
			? throw Refused($"{where}, member '{member}' holds a blank value")
			: values.Select(static value => value!).ToList().AsReadOnly();
	}

	private ReadOnlyCollection<ComplianceRule> Rules(List<JsonElement>? elements)
	{
		if (elements is null || elements.Count == 0)
		{
			throw Refused("the pack, member 'rules' must hold at least one rule");
		}

		if (elements.Count > ComplianceRulePackLoader.MAX_RULES)
		{
			throw Refused($"the pack holds more than {ComplianceRulePackLoader.MAX_RULES} rules");
		}

		List<ComplianceRule> rules = new(elements.Count);
		HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
		for (int index = 0; index < elements.Count; index++)
		{
			ComplianceRule rule = Rule(elements[index], index + 1);
			if (!ids.Add(rule.Id))
			{
				throw Refused($"rule '{rule.Id}', member 'id' is used twice");
			}

			rules.Add(rule);
		}

		return rules.AsReadOnly();
	}

	private ComplianceRule Rule(JsonElement element, int position)
	{
		string where = element.ValueKind == JsonValueKind.Object
			&& element.TryGetProperty("id", out JsonElement written)
			&& written.ValueKind == JsonValueKind.String
			&& written.GetString() is { } name
			&& FeatureNames.IsValidName(name)
				? $"rule '{name}'"
				: $"rule {position}";

		if (element.ValueKind != JsonValueKind.Object)
		{
			throw Refused($"{where} is not a JSON object");
		}

		RuleDocument document = Read(element, RulePackJsonContext.Default.RuleDocument, where);
		string id = Id(document.Id, where);
		string title = string.IsNullOrWhiteSpace(document.Title) ? throw Refused($"{where}, member 'title' is missing") : document.Title;
		ComplianceSeverity severity = document.Severity switch
		{
			"low" => ComplianceSeverity.Low,
			"medium" => ComplianceSeverity.Medium,
			"high" => ComplianceSeverity.High,
			"critical" => ComplianceSeverity.Critical,
			_ => throw Refused($"{where}, member 'severity' must be low, medium, high or critical"),
		};

		AppliesToDocument narrowed = document.AppliesTo ?? new AppliesToDocument();
		ComplianceAppliesTo appliesTo = new()
		{
			DeviceTypes = Texts(narrowed.DeviceTypes, where, "appliesTo.deviceTypes"),
			Roles = Texts(narrowed.Roles, where, "appliesTo.roles"),
			Sites = Texts(narrowed.Sites, where, "appliesTo.sites"),
			Tags = Texts(narrowed.Tags, where, "appliesTo.tags"),
			ExcludedDevices = Texts(narrowed.ExcludedDevices, where, "appliesTo.excludedDevices"),
		};

		RuleContext context = new(where, PatternSets(appliesTo.DeviceTypes));
		return new ComplianceRule
		{
			Id = id,
			Title = title,
			Severity = severity,
			AppliesTo = appliesTo,
			Check = Check(document.Check, context, "check", [], 0),
			Remediation = document.Remediation,
			References = Texts(document.References, where, "references"),
		};
	}

	// The secret line patterns of each platform the rule applies to; a rule that names no platform applies to all of them.
	private List<string[]> PatternSets(IReadOnlyList<string> deviceTypes)
	{
		IDictionary<string, IList<string>>? named = archive?.UncoveredPlatforms;
		IEnumerable<IList<string>?> sets = deviceTypes.Count == 0
			? [[], .. named?.Values ?? []]
			: deviceTypes.Select(type => named is not null && named.TryGetValue(type, out IList<string>? patterns) ? patterns : []);

		// As the archive does: a blank pattern names nothing.
		return [.. sets.Select(static patterns => patterns?.Where(static pattern => !string.IsNullOrWhiteSpace(pattern)).ToArray() ?? [])];
	}

	private ComplianceCheck Check(CheckDocument? document, RuleContext rule, string path, IReadOnlyList<string> parents, int sections)
	{
		if (document is null)
		{
			throw rule.Refused(path, "is missing");
		}

		ComplianceCheckKind kind = document.Kind switch
		{
			"present" => ComplianceCheckKind.Present,
			"absent" => ComplianceCheckKind.Absent,
			"section" => ComplianceCheckKind.Section,
			"ordered" => ComplianceCheckKind.Ordered,
			_ => throw rule.Refused($"{path}.kind", "must be present, absent, section or ordered"),
		};

		bool isSection = kind == ComplianceCheckKind.Section;
		if (!isSection)
		{
			string? member = document.Checks is not null ? "checks" : document.RequireSection is not null ? "requireSection" : document.When is not null ? "when" : null;
			if (member is not null)
			{
				throw rule.Refused($"{path}.{member}", "belongs to a section check only");
			}
		}

		if (kind is not (ComplianceCheckKind.Ordered or ComplianceCheckKind.Absent) && document.Lines is not null)
		{
			throw rule.Refused($"{path}.lines", "belongs to an ordered or an absent check only");
		}

		if (kind == ComplianceCheckKind.Ordered)
		{
			return document.Literal is null && document.Regex is null
				? new ComplianceCheck { Kind = kind, Lines = Lines(document.Lines, rule, $"{path}.lines", parents) }
				: throw rule.Refused(path, "of an ordered check names its patterns in 'lines' only");
		}

		if (kind == ComplianceCheckKind.Absent && document.Lines is not null)
		{
			return document.Literal is null && document.Regex is null
				? new ComplianceCheck { Kind = kind, Lines = Lines(document.Lines, rule, $"{path}.lines", parents) }
				: throw rule.Refused($"{path}.lines", "cannot stand beside 'literal' or 'regex'");
		}

		System.Text.RegularExpressions.Regex? expression = Pattern(document.Literal, document.Regex, rule, path, parents, isSection);
		if (!isSection)
		{
			return new ComplianceCheck { Kind = kind, Literal = document.Literal, Regex = document.Regex, Expression = expression };
		}

		if (sections == ComplianceRulePackLoader.MAX_SECTION_DEPTH)
		{
			throw rule.Refused(path, $"nests more than {ComplianceRulePackLoader.MAX_SECTION_DEPTH} sections");
		}

		if (document.Checks is null || document.Checks.Count == 0)
		{
			throw rule.Refused($"{path}.checks", "must hold at least one check");
		}

		// A parent that is an expression has no text to repeat; the literal parents around it still count.
		IReadOnlyList<string> inner = document.Literal is null ? parents : [.. parents, document.Literal];
		return new ComplianceCheck
		{
			Kind = kind,
			Literal = document.Literal,
			Regex = document.Regex,
			Expression = expression,
			RequireSection = document.RequireSection ?? false,
			// The condition is a line of the block, so it is tested below the parents of the checks inside.
			When = document.When is null ? null : Line(document.When, rule, $"{path}.when", inner),
			Checks = document.Checks.Select((check, index) => Check(check, rule, $"{path}.checks[{index}]", inner, sections + 1)).ToList().AsReadOnly(),
		};
	}

	private ReadOnlyCollection<ComplianceLinePattern> Lines(List<LineDocument?>? lines, RuleContext rule, string path, IReadOnlyList<string> parents)
	{
		if (lines is null || lines.Count == 0)
		{
			throw rule.Refused(path, "must hold at least one line");
		}

		return lines.Select((line, index) => Line(line, rule, $"{path}[{index}]", parents)).ToList().AsReadOnly();
	}

	private ComplianceLinePattern Line(LineDocument? line, RuleContext rule, string path, IReadOnlyList<string> parents)
	{
		// A line that is null has neither pattern, so it is refused here.
		System.Text.RegularExpressions.Regex? expression = Pattern(line?.Literal, line?.Regex, rule, path, parents, opensSection: false);
		return new ComplianceLinePattern { Literal = line!.Literal, Regex = line.Regex, Expression = expression };
	}

	// Checks the one pattern of a check or a line, and returns the compiled expression when it is one.
	private System.Text.RegularExpressions.Regex? Pattern(string? literal, string? regex, RuleContext rule, string path, IReadOnlyList<string> parents, bool opensSection)
	{
		if ((literal is null) == (regex is null))
		{
			throw rule.Refused(path, "must have either 'literal' or 'regex'");
		}

		if (++_patterns > ComplianceRulePackLoader.MAX_PATTERNS)
		{
			throw Refused($"the pack holds more than {ComplianceRulePackLoader.MAX_PATTERNS} patterns");
		}

		string member = literal is null ? $"{path}.regex" : $"{path}.literal";
		string pattern = literal ?? regex!;
		if (pattern.Length > ComplianceRulePackLoader.MAX_PATTERN_CHARS)
		{
			throw rule.Refused(member, $"is longer than {ComplianceRulePackLoader.MAX_PATTERN_CHARS} characters");
		}

		if (literal is null)
		{
			return Compile(pattern, rule, member);
		}

		// A literal is matched from the start of a line without its indentation, so one that starts with white space or holds a line break is never found.
		if (literal.Length == 0 || char.IsWhiteSpace(literal[0]) || literal.Any(static character => char.IsControl(character) || character is '\u2028' or '\u2029'))
		{
			throw rule.Refused(member, "must not be empty, start with white space or hold a control character");
		}

		// Comment lines are kept out of the checks, so such a literal is never found either and an absent check with it would always pass.
		if (literal is ['!' or '#', ..] || literal.StartsWith("/*", StringComparison.Ordinal))
		{
			throw rule.Refused(member, "starts a comment, which no check reads");
		}

		return rule.PatternSets.Any(patterns => RulePackSecretProbe.IsMasked(literal, parents, opensSection, patterns))
			? throw rule.Refused(member, $"names a value the engine never sees, because redaction masks it; write {ConfigRedactor.MASK} in its place")
			: null;
	}

	// The linear engine alone: a pattern that needs backtracking is refused here, not when a device is checked.
	private static System.Text.RegularExpressions.Regex Compile(string pattern, RuleContext rule, string member)
	{
		if (string.IsNullOrWhiteSpace(pattern))
		{
			throw rule.Refused(member, "is blank");
		}

		try
		{
			return new System.Text.RegularExpressions.Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, System.Text.RegularExpressions.Regex.InfiniteMatchTimeout);
		}
		catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
		{
			// The message of the parser quotes the pattern, so it is left out.
			throw rule.Refused(member, "is not a regular expression that the linear engine can run");
		}
	}

	/// <summary>What the parts of one rule share.</summary>
	/// <param name="Where">The name of the rule in messages.</param>
	/// <param name="PatternSets">The secret line patterns of each platform the rule applies to.</param>
	private sealed record RuleContext(string Where, List<string[]> PatternSets)
	{
		public InvalidDataException Refused(string member, string problem) => RulePackBuilder.Refused($"{Where}, member '{member}' {problem}");
	}
}
