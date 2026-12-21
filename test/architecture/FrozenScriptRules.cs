// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GoldBull.Architecture;

/// <summary>
/// The rule that a published database script is frozen: <c>database/postgresql/frozen-scripts.json</c> lists the published scripts with a hash, and once the manifest is
/// marked frozen, a listed script that changed or vanished, a script that is not listed and two scripts that share a number are reported.
/// </summary>
/// <remarks>
/// <para>
/// The version suffix lives only in the release tag, so the repository cannot tell by itself that it is at the stable release: the <c>frozen</c> switch of the manifest
/// carries that. While it is <see langword="false"/> the manifest must list nothing, and nothing blocks the editing of the baselines.
/// </para>
/// <para>
/// The hash is the SHA-256, in upper-case hex, of the script text with a byte-order mark removed and CRLF turned into LF, so that it does not depend on the line ends of the
/// checkout. <c>scripts/pwsh/Update-FrozenScripts.ps1</c> computes the same value.
/// </para>
/// <para>
/// A script is listed in the commit that adds it, so it is frozen from that commit. The rule is pure: it takes the manifest text and a map of script path to text, so its
/// tests need no git.
/// </para>
/// </remarks>
internal static partial class FrozenScriptRules
{
	/// <summary>The repository-relative path of the manifest.</summary>
	public const string MANIFEST_PATH = "database/postgresql/frozen-scripts.json";

	/// <summary>The repository-relative folder that holds one folder of scripts per schema.</summary>
	public const string SCRIPT_ROOT = "database/postgresql";

	/// <summary>The folder of a schema that holds its full-install scripts, which have no numbering rule of their own.</summary>
	private const string FULL_FOLDER = "full";

	/// <summary>The command that lists the scripts.</summary>
	private const string UPDATE_COMMAND = "pwsh scripts/pwsh/Update-FrozenScripts.ps1";

	/// <summary>
	/// Computes the hash of a script text as the manifest records it.
	/// </summary>
	/// <param name="text">The text of the script.</param>
	/// <returns>The SHA-256 of the UTF-8 bytes of the text without a byte-order mark and with LF line ends, as 64 upper-case hex characters.</returns>
	public static string ComputeHash(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		string normalized = text.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal);

		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
	}

	/// <summary>
	/// Reads the scripts of every schema folder below <see cref="SCRIPT_ROOT"/>.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <returns>
	/// The text of each <c>*.pgsql</c> file, by <c>&lt;schema&gt;/&lt;file&gt;</c>, or <c>&lt;schema&gt;/full/&lt;file&gt;</c> for a full-install script,
	/// with forward slashes.
	/// </returns>
	public static Dictionary<string, string> ReadScripts(string repositoryRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

		Dictionary<string, string> scripts = new(StringComparer.Ordinal);
		string root = Path.Combine(repositoryRoot, SCRIPT_ROOT);

		foreach (string folder in Directory.EnumerateDirectories(root))
		{
			string schema = Path.GetFileName(folder);
			AddScripts(scripts, folder, schema);

			string full = Path.Combine(folder, FULL_FOLDER);
			if (Directory.Exists(full))
			{
				AddScripts(scripts, full, $"{schema}/{FULL_FOLDER}");
			}
		}

		return scripts;
	}

	private static void AddScripts(Dictionary<string, string> scripts, string folder, string prefix)
	{
		foreach (string file in Directory.EnumerateFiles(folder, "*.pgsql", SearchOption.TopDirectoryOnly))
		{
			scripts[$"{prefix}/{Path.GetFileName(file)}"] = File.ReadAllText(file);
		}
	}

	/// <summary>
	/// Judges the scripts against the manifest.
	/// </summary>
	/// <param name="manifestText">The text of the manifest.</param>
	/// <param name="scripts">The text of each script, by <c>&lt;schema&gt;/&lt;file&gt;</c>.</param>
	/// <returns>One line per finding, each with what to do about it; empty when the rule holds.</returns>
	public static List<string> Evaluate(string manifestText, IReadOnlyDictionary<string, string> scripts)
	{
		ArgumentNullException.ThrowIfNull(manifestText);
		ArgumentNullException.ThrowIfNull(scripts);

		List<string> findings = [];
		List<string> nameFindings = [];
		Dictionary<string, int> scriptNumbers = new(StringComparer.Ordinal);

		foreach (string path in scripts.Keys.Order(StringComparer.Ordinal))
		{
			if (TryParseKey(path, out _, out int number))
			{
				scriptNumbers[path] = number;
			}
			else
			{
				nameFindings.Add($"{path} is not <schema>/<nnnnn>-<slug>.pgsql: name a script with its number, five digits, and a slug, so that its place in the history is clear");
			}
		}

		if (!TryReadManifest(manifestText, findings, out bool frozen, out List<KeyValuePair<string, string>> listed))
		{
			return findings;
		}

		if (!frozen)
		{
			if (listed.Count > 0)
			{
				findings.Add(
					$"frozen is false but the manifest lists {listed.Count} script{(listed.Count == 1 ? string.Empty : "s")}: set frozen to true if the stable release is out, or empty the list ({UPDATE_COMMAND} -Freeze writes both together)");
			}

			return findings;
		}

		findings.AddRange(nameFindings);
		CheckListedScripts(listed, scripts, findings);
		CheckNumbers(listed, scriptNumbers, findings);

		return findings;
	}

	private static void CheckListedScripts(List<KeyValuePair<string, string>> listed, IReadOnlyDictionary<string, string> scripts, List<string> findings)
	{
		foreach ((string path, string hash) in listed)
		{
			if (!scripts.TryGetValue(path, out string? text))
			{
				findings.Add($"{path} was removed, but the manifest lists it as published: restore it; fix it with a new numbered script instead of deleting it");
			}
			else if (!string.Equals(ComputeHash(text), hash, StringComparison.Ordinal))
			{
				findings.Add($"{path} was changed after it was published: restore it; fix it with a new numbered script (the next number of its schema) instead of editing it");
			}
		}
	}

	private static void CheckNumbers(List<KeyValuePair<string, string>> listed, Dictionary<string, int> scriptNumbers, List<string> findings)
	{
		HashSet<string> listedPaths = [.. listed.Select(static entry => entry.Key)];
		IEnumerable<IGrouping<string, KeyValuePair<string, int>>> bySchema = scriptNumbers.GroupBy(static entry => SchemaOf(entry.Key), StringComparer.Ordinal);
		HashSet<string> schemas = [.. bySchema.Select(static group => group.Key), .. listed.Select(static entry => SchemaOf(entry.Key))];

		foreach (string schema in schemas.Order(StringComparer.Ordinal))
		{
			// The full-install scripts of a schema are a group of their own: they need distinct numbers, not consecutive ones.
			bool full = schema.EndsWith($"/{FULL_FOLDER}", StringComparison.Ordinal);
			List<int> listedNumbers = [.. listed.Where(entry => SchemaOf(entry.Key) == schema).Select(static entry => NumberOf(entry.Key))];
			int highestListed = full || listedNumbers.Count == 0 ? 0 : listedNumbers.Max();
			List<KeyValuePair<string, int>> unlisted =
			[
				.. scriptNumbers.Where(entry => SchemaOf(entry.Key) == schema && !listedPaths.Contains(entry.Key)).OrderBy(static entry => entry.Key, StringComparer.Ordinal),
			];

			foreach ((string path, int number) in unlisted.Where(entry => entry.Value <= highestListed))
			{
				findings.Add(
					$"{path} takes a number that a published script of schema {schema} has, or one below the highest published number {highestListed:D5}: give it the next number, {highestListed + 1:D5}, or above");
			}

			foreach ((string path, int _) in unlisted.Where(entry => entry.Value > highestListed))
			{
				findings.Add($"{path} is not listed in {MANIFEST_PATH}: run {UPDATE_COMMAND} and commit the manifest together with the script");
			}

			IEnumerable<KeyValuePair<string, int>> numbered =
			[
				.. listed.Where(entry => SchemaOf(entry.Key) == schema).Select(static entry => KeyValuePair.Create(entry.Key, NumberOf(entry.Key))),
				.. unlisted.Where(entry => entry.Value > highestListed),
			];

			foreach (IGrouping<int, KeyValuePair<string, int>> shared in numbered.GroupBy(static entry => entry.Value).Where(static group => group.Count() > 1))
			{
				findings.Add($"{string.Join(" and ", shared.Select(static entry => entry.Key))} share the number {shared.Key:D5}: a schema has one script per number");
			}

			if (full)
			{
				continue;
			}

			HashSet<int> present = [.. listedNumbers, .. unlisted.Select(static entry => entry.Value)];

			for (int number = 1; number < present.Max(); number++)
			{
				if (!present.Contains(number))
				{
					findings.Add($"schema {schema} has no script {number:D5}, but a later one exists: number the scripts of a schema without a gap");
				}
			}
		}
	}

	private static bool TryReadManifest(string manifestText, List<string> findings, out bool frozen, out List<KeyValuePair<string, string>> listed)
	{
		frozen = false;
		listed = [];

		JsonDocument document;

		try
		{
			document = JsonDocument.Parse(manifestText);
		}
		catch (JsonException exception)
		{
			findings.Add($"{MANIFEST_PATH} is not valid JSON ({exception.Message}): restore it, or write it again with {UPDATE_COMMAND}");

			return false;
		}

		using (document)
		{
			JsonElement root = document.RootElement;

			if (root.ValueKind != JsonValueKind.Object)
			{
				findings.Add($"{MANIFEST_PATH} must be an object with 'frozen' and 'scripts'");

				return false;
			}

			bool valid = true;
			JsonElement frozenElement = default;
			JsonElement scriptsElement = default;

			foreach (JsonProperty property in root.EnumerateObject())
			{
				switch (property.Name)
				{
					case "frozen":
						frozenElement = property.Value;
						break;
					case "scripts":
						scriptsElement = property.Value;
						break;
					default:
						findings.Add($"{MANIFEST_PATH} has an unknown property '{property.Name}': remove it");
						valid = false;
						break;
				}
			}

			if (frozenElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
			{
				findings.Add($"{MANIFEST_PATH} needs a boolean 'frozen': false until the stable release, true afterwards");
				valid = false;
			}

			if (scriptsElement.ValueKind != JsonValueKind.Object)
			{
				findings.Add($"{MANIFEST_PATH} needs an object 'scripts' that maps a script path to its hash");
				valid = false;
			}

			if (!valid)
			{
				return false;
			}

			frozen = frozenElement.GetBoolean();
			valid = ReadListed(scriptsElement, findings, listed);

			return valid;
		}
	}

	private static bool ReadListed(JsonElement scriptsElement, List<string> findings, List<KeyValuePair<string, string>> listed)
	{
		bool valid = true;
		string? previous = null;
		HashSet<string> seen = new(StringComparer.Ordinal);

		foreach (JsonProperty entry in scriptsElement.EnumerateObject())
		{
			string path = entry.Name;
			string? hash = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString() : null;

			if (!seen.Add(path))
			{
				findings.Add($"{path} is listed twice in {MANIFEST_PATH}: keep one entry");
				valid = false;

				continue;
			}

			if (previous is not null && string.CompareOrdinal(previous, path) > 0)
			{
				findings.Add($"{path} is not in ordinal order in {MANIFEST_PATH}: sort the entries (a rewrite with {UPDATE_COMMAND} does)");
				valid = false;
			}

			previous = path;

			if (!TryParseKey(path, out _, out _))
			{
				findings.Add($"{path} is not <schema>/<nnnnn>-<slug>.pgsql, the form of an entry of {MANIFEST_PATH}");
				valid = false;
			}

			if (hash is null || !HashPattern().IsMatch(hash))
			{
				findings.Add($"The hash of {path} is not 64 upper-case hex characters: write it with {UPDATE_COMMAND}");
				valid = false;

				continue;
			}

			listed.Add(new KeyValuePair<string, string>(path, hash));
		}

		return valid;
	}

	private static bool TryParseKey(string path, out string schema, out int number)
	{
		Match match = ScriptPattern().Match(path);
		schema = match.Success ? match.Groups["schema"].Value : string.Empty;
		number = match.Success ? int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture) : 0;

		return match.Success;
	}

	// The folder of a script, which is its schema, followed by /full for a full-install script.
	private static string SchemaOf(string path) => path[..path.LastIndexOf('/')];

	private static int NumberOf(string path) => TryParseKey(path, out _, out int number) ? number : 0;

	[GeneratedRegex("^(?<schema>[a-z][a-z0-9_]*)/(?:full/)?(?<number>[0-9]{5})-[a-z0-9][a-z0-9_-]*\\.pgsql$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ScriptPattern();

	[GeneratedRegex("^[0-9A-F]{64}$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex HashPattern();
}
