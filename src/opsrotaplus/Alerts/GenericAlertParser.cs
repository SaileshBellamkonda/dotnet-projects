// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Alerts.Internal;

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>Reads any JSON body through configured JMESPath expressions.</summary>
/// <remarks>The body becomes a group with one member, whose fingerprint is the value of the key field.</remarks>
public static class GenericAlertParser
{
	/// <summary>Reads one delivery.</summary>
	/// <param name="body">The body of the delivery.</param>
	/// <param name="source">The name of the source, usually the hook.</param>
	/// <param name="options">The paths that read the body.</param>
	/// <returns>The signal, with its texts cleaned and capped.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="source"/> is <see langword="null"/> or white space.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="AlertParseException">
	/// Thrown when there is no body, a path is not usable or the body has no value for the key. The message names the
	/// setting.
	/// </exception>
	public static AlertSignalV1 Parse(JsonNode? body, string source, GenericAlertOptions options)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(source);
		ArgumentNullException.ThrowIfNull(options);

		if (body is null)
		{
			throw new AlertParseException("There is no body.");
		}

		try
		{
			return Read(body, source, options);
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
		{
			// A name that occurs twice, or an escape that is half a character. The cause quotes the body.
			throw new AlertParseException("The body cannot be read.");
		}
	}

	private static AlertSignalV1 Read(JsonNode body, string source, GenericAlertOptions options)
	{
		if (string.IsNullOrWhiteSpace(options.KeyPath))
		{
			throw new AlertParseException("The setting Generic:KeyPath is required.");
		}

		bool trimmed = false;
		string key = PayloadText.Clean(PayloadReader.Scalar(Evaluate(body, options.KeyPath, "KeyPath")) ?? string.Empty);
		if (string.IsNullOrWhiteSpace(key))
		{
			throw new AlertParseException("The body has no usable value at the path of the setting Generic:KeyPath.");
		}

		key = PayloadText.Key(key, ref trimmed);

		AlertSignalStatusV1 status = AlertSignalStatusV1.Firing;
		if (options.StatusPath is { Length: > 0 } statusPath
			&& PayloadReader.Scalar(Evaluate(body, statusPath, "StatusPath")) is { } state
			&& (options.ResolvedValues.Count > 0 ? options.ResolvedValues : ["resolved", "ok"]).Contains(state, StringComparer.OrdinalIgnoreCase))
		{
			status = AlertSignalStatusV1.Resolved;
		}

		Dictionary<string, string> labels = Map(body, options.Labels, options.LabelsPath, "Labels", PayloadReader.MAX_LABEL_LENGTH, ref trimmed);
		Dictionary<string, string> annotations = Map(body, options.Annotations, options.AnnotationsPath, "Annotations", PayloadReader.MAX_ANNOTATION_LENGTH, ref trimmed);

		AlertSignalMemberV1 member = new()
		{
			Fingerprint = key,
			Status = status,
			Labels = labels,
			Annotations = annotations,
			StartsAt = PayloadReader.Time(Optional(body, options.StartsAtPath, "StartsAtPath")),
			EndsAt = PayloadReader.Time(Optional(body, options.EndsAtPath, "EndsAtPath")),
			GeneratorUrl = PayloadReader.WebAddress(Optional(body, options.GeneratorUrlPath, "GeneratorUrlPath"))
		};

		return new AlertSignalV1
		{
			Source = source,
			GroupKey = key,
			Status = status,
			Labels = labels,
			Annotations = annotations,
			Members = [member],
			Trimmed = trimmed
		};
	}

	// The configured names come first, so that the entry limit never leaves one of them out.
	private static Dictionary<string, string> Map(
		JsonNode body, IDictionary<string, string> paths, string? objectPath, string setting, int length, ref bool trimmed)
	{
		Dictionary<string, string> result = new(StringComparer.Ordinal);

		foreach ((string name, string path) in paths)
		{
			if (PayloadReader.Scalar(Evaluate(body, path, $"{setting}:{name}")) is { } value)
			{
				PayloadReader.Add(result, name, value, length, ref trimmed);
			}
		}

		if (objectPath is { Length: > 0 } && Evaluate(body, objectPath, setting + "Path") is JsonObject found)
		{
			foreach ((string name, JsonNode? node) in found)
			{
				if (PayloadReader.Scalar(node) is { } value)
				{
					PayloadReader.Add(result, name, value, length, ref trimmed);
				}
			}
		}

		return result;
	}

	private static string? Optional(JsonNode body, string? path, string setting)
		=> path is { Length: > 0 } ? PayloadReader.Scalar(Evaluate(body, path, setting)) : null;

	// The engine has the limits of the JMESPath options and keeps the parsed expressions.
	private static JsonNode? Evaluate(JsonNode body, string path, string setting)
	{
		try
		{
			return JmesPathEngine.Default.Parse(path).Evaluate(body);
		}
		catch (JmesPathException)
		{
			// The message of the engine can quote the body.
			throw new AlertParseException($"The expression of the setting Generic:{setting} is not valid for this body.");
		}
	}
}
