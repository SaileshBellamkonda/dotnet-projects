// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Reads the SARIF 2.1 error log of a compilation.
/// </summary>
public static class SarifReader
{
	private const string VERSION = "2.1.0";

	/// <summary>
	/// Reads the diagnostics of one compilation.
	/// </summary>
	/// <param name="path">The SARIF file.</param>
	/// <param name="project">The project that was compiled.</param>
	/// <param name="targetFramework">The target framework that was compiled, or <see langword="null"/> when it is not known.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the diagnostics that are not suppressed. Its status is
	/// <see cref="CheckOutcome.Unknown"/>, without diagnostics, when the file cannot be read as a SARIF 2.1 log.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> or <paramref name="project"/> is blank.</exception>
	public static async Task<ProjectDiagnostics> ReadAsync(string path, string project, string? targetFramework, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentException.ThrowIfNullOrWhiteSpace(project);

		ProjectDiagnostics result = new() { Project = project, TargetFramework = targetFramework, Status = CheckOutcome.Unknown };
		try
		{
			FileStream stream = File.OpenRead(path);
			await using (stream.ConfigureAwait(false))
			{
				using JsonDocument document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
				return result with { Status = CheckOutcome.Clean, Diagnostics = ReadLog(document.RootElement, project, targetFramework) };
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or InvalidOperationException)
		{
			return result with { Detail = $"The SARIF log '{path}' is missing or is not a SARIF 2.1.0 log." };
		}
	}

	private static List<BuildDiagnostic> ReadLog(JsonElement log, string project, string? targetFramework)
	{
		if (Required(log, "version", JsonValueKind.String).GetString() != VERSION)
		{
			throw new InvalidDataException("The file is not a SARIF 2.1.0 log.");
		}

		JsonElement runs = Required(log, "runs", JsonValueKind.Array);
		if (runs.GetArrayLength() == 0)
		{
			throw new InvalidDataException("The log holds no run.");
		}

		List<BuildDiagnostic> diagnostics = [];
		foreach (JsonElement run in runs.EnumerateArray())
		{
			JsonElement? rules = Optional(run, "tool", JsonValueKind.Object) is JsonElement tool
				&& Optional(tool, "driver", JsonValueKind.Object) is JsonElement driver
					? Optional(driver, "rules", JsonValueKind.Array)
					: null;
			foreach (JsonElement result in Required(run, "results", JsonValueKind.Array).EnumerateArray())
			{
				if (!IsSuppressed(result))
				{
					diagnostics.Add(ReadResult(result, rules, project, targetFramework));
				}
			}
		}

		return diagnostics;
	}

	private static BuildDiagnostic ReadResult(JsonElement result, JsonElement? rules, string project, string? targetFramework)
	{
		string id = (Optional(result, "ruleId", JsonValueKind.String)
			?? Required(Required(result, "rule", JsonValueKind.Object), "id", JsonValueKind.String)).GetString()!;
		BuildDiagnostic diagnostic = new()
		{
			Id = id,
			Severity = Optional(result, "level", JsonValueKind.String)?.GetString() switch
			{
				"error" => BuildSeverity.Error,
				"note" or "none" => BuildSeverity.Info,
				_ => BuildSeverity.Warning,
			},
			Message = Required(Required(result, "message", JsonValueKind.Object), "text", JsonValueKind.String).GetString()!,
			Project = project,
			TargetFramework = targetFramework,
			HelpLink = FindHelpLink(result, rules, id),
		};

		if (Optional(result, "locations", JsonValueKind.Array) is not JsonElement locations
			|| locations.GetArrayLength() == 0
			|| Optional(locations[0], "physicalLocation", JsonValueKind.Object) is not JsonElement location)
		{
			return diagnostic;
		}

		JsonElement? region = Optional(location, "region", JsonValueKind.Object);
		string? uri = Optional(location, "artifactLocation", JsonValueKind.Object) is JsonElement artifact
			? Optional(artifact, "uri", JsonValueKind.String)?.GetString()
			: null;
		return diagnostic with
		{
			File = uri is null ? null : ToPath(uri),
			Line = ReadNumber(region, "startLine"),
			Column = ReadNumber(region, "startColumn"),
		};
	}

	private static bool IsSuppressed(JsonElement result)
	{
		if (Optional(result, "suppressions", JsonValueKind.Array) is not JsonElement suppressions)
		{
			return false;
		}

		foreach (JsonElement suppression in suppressions.EnumerateArray())
		{
			if (Optional(suppression, "status", JsonValueKind.String)?.GetString() is null or "accepted")
			{
				return true;
			}
		}

		return false;
	}

	private static Uri? FindHelpLink(JsonElement result, JsonElement? rules, string id)
	{
		if (rules is not JsonElement all)
		{
			return null;
		}

		// Several rules may share an id; the index names the one that applies.
		int? index = ReadNumber(result, "ruleIndex");
		JsonElement? rule = index >= 0 && index < all.GetArrayLength() && HasId(all[index.Value], id) ? all[index.Value] : null;
		if (rule is null)
		{
			foreach (JsonElement candidate in all.EnumerateArray())
			{
				if (HasId(candidate, id))
				{
					rule = candidate;
					break;
				}
			}
		}

		return rule is JsonElement found
			&& Uri.TryCreate(Optional(found, "helpUri", JsonValueKind.String)?.GetString(), UriKind.Absolute, out Uri? link)
			&& (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp)
				? link
				: null;
	}

	private static bool HasId(JsonElement rule, string id) => Optional(rule, "id", JsonValueKind.String)?.GetString() == id;

	private static string ToPath(string uri) =>
		Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed) && parsed.IsFile ? parsed.LocalPath : Uri.UnescapeDataString(uri);

	private static int? ReadNumber(JsonElement? element, string name)
	{
		if (element is not JsonElement parent || Optional(parent, name, JsonValueKind.Number) is not JsonElement value)
		{
			return null;
		}

		return value.TryGetInt32(out int number) ? number : throw new InvalidDataException($"'{name}' is not a whole number.");
	}

	private static JsonElement Required(JsonElement parent, string name, JsonValueKind kind) =>
		Optional(parent, name, kind) ?? throw new InvalidDataException($"'{name}' is missing.");

	private static JsonElement? Optional(JsonElement parent, string name, JsonValueKind kind)
	{
		if (parent.ValueKind != JsonValueKind.Object)
		{
			throw new InvalidDataException($"The parent of '{name}' is not an object.");
		}

		if (!parent.TryGetProperty(name, out JsonElement value))
		{
			return null;
		}

		return value.ValueKind == kind ? value : throw new InvalidDataException($"'{name}' has the wrong type.");
	}
}
