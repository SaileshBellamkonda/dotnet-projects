// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.LogMgmt.Api.Redaction;

/// <summary>
/// Masks the values of configured property keys, in the properties and wherever they are repeated in the message or the
/// exception, masks configured patterns and leaves the exception out.
/// </summary>
internal sealed class LogRedactor : ILogRedactor
{
	/// <summary>What stands for a hidden value.</summary>
	public const string MASK = "***";

	// What ingest puts at the end of a text it cut.
	private const char CUT = '\u2026';

	// A shorter rest of a secret at the end of a cut text is left, or ordinary words would be masked.
	private const int MINIMUM_CUT_VALUE = 4;

	private readonly HashSet<string> _keys;

	private readonly Regex[] _patterns;

	private readonly bool _showKeysToSensitiveReaders;

	/// <summary>Initializes a new instance of the <see cref="LogRedactor"/> class, which compiles the patterns.</summary>
	/// <param name="options">The settings, copied.</param>
	/// <exception cref="InvalidOperationException">Thrown when a pattern is empty, not a regular expression or needs backtracking.</exception>
	public LogRedactor(LogRedactionOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		_keys = new HashSet<string>(options.MaskedPropertyKeys, StringComparer.OrdinalIgnoreCase);
		_patterns = [.. options.Patterns.Select((pattern, index) => Compile(pattern, index, options.PatternTimeout))];
		_showKeysToSensitiveReaders = options.ShowMaskedPropertiesToSensitiveReaders;
	}

	/// <inheritdoc/>
	public bool MasksMessages => _keys.Count > 0 || _patterns.Length > 0;

	/// <inheritdoc/>
	public bool IsSensitiveProperty(string key) => _keys.Contains(key);

	/// <inheritdoc/>
	public LogRecord Redact(LogRecord record, bool canReadSensitive)
	{
		ArgumentNullException.ThrowIfNull(record);

		bool showKeys = canReadSensitive && _showKeysToSensitiveReaders;

		// A rendered message repeats the values of its properties, so hiding the property alone would hide nothing.
		string[] secrets = showKeys
			? []
			: [.. record.Properties.Where(property => IsSensitiveProperty(property.Key) && !string.IsNullOrWhiteSpace(property.Value)).Select(static property => property.Value)];
		LogRecord shown = new()
		{
			Id = record.Id,
			ApplicationId = record.ApplicationId,
			Timestamp = record.Timestamp,
			Level = record.Level,
			TraceId = record.TraceId,
			SpanId = record.SpanId,
			Message = Mask(record.Message, secrets),
			Exception = canReadSensitive && record.Exception is not null ? Mask(record.Exception, secrets) : null,
		};
		foreach ((string key, string value) in record.Properties)
		{
			shown.Properties[key] = !showKeys && IsSensitiveProperty(key) ? MASK : value;
		}

		return shown;
	}

	private static Regex Compile(string pattern, int index, TimeSpan timeout)
	{
		// The pattern is not repeated in the message: it can describe what is secret.
		string setting = $"Redaction:Patterns:{index}";
		if (string.IsNullOrEmpty(pattern))
		{
			throw new InvalidOperationException($"{setting} is empty.");
		}

		try
		{
			return new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, timeout);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
		{
			throw new InvalidOperationException($"{setting} is not a regular expression that works without backtracking, or the pattern timeout is not valid.", exception);
		}
	}

	// Where a value of a masked key stands in a text: as it is, with its quotes escaped as a rendered message has them,
	// and cut short when the value or the text was cut at ingest.
	private static void FindValue(string text, string value, List<(int Start, int End)> matches)
	{
		if (value.Length > 1 && value[^1] == CUT)
		{
			// The rest of the value is unknown, so everything after its start is masked.
			int start = text.IndexOf(value[..^1], StringComparison.Ordinal);
			if (start >= 0)
			{
				matches.Add((start, text.Length));
			}

			return;
		}

		FindAll(text, value, matches);
		if (value.Contains('"', StringComparison.Ordinal))
		{
			FindAll(text, value.Replace("\"", "\\\"", StringComparison.Ordinal), matches);
		}

		if (text.Length > 0 && text[^1] == CUT)
		{
			ReadOnlySpan<char> body = text.AsSpan(0, text.Length - 1);
			for (int length = Math.Min(value.Length - 1, body.Length); length >= MINIMUM_CUT_VALUE; length--)
			{
				if (body.EndsWith(value.AsSpan(0, length), StringComparison.Ordinal))
				{
					matches.Add((body.Length - length, body.Length));
					break;
				}
			}
		}
	}

	private static void FindAll(string text, string value, List<(int Start, int End)> matches)
	{
		for (int start = text.IndexOf(value, StringComparison.Ordinal); start >= 0; start = text.IndexOf(value, start + 1, StringComparison.Ordinal))
		{
			matches.Add((start, start + value.Length));
		}
	}

	// Every value and pattern is matched against the stored text and the matches are masked together, so that the mask of
	// one cannot keep another from matching.
	private string Mask(string text, string[] secrets)
	{
		List<(int Start, int End)> matches = [];
		foreach (string secret in secrets)
		{
			FindValue(text, secret, matches);
		}

		try
		{
			foreach (Regex pattern in _patterns)
			{
				foreach (ValueMatch match in pattern.EnumerateMatches(text))
				{
					if (match.Length > 0)
					{
						matches.Add((match.Index, match.Index + match.Length));
					}
				}
			}
		}
		catch (RegexMatchTimeoutException)
		{
			return MASK;
		}

		if (matches.Count == 0)
		{
			return text;
		}

		matches.Sort();
		StringBuilder masked = new();
		int copied = 0;
		(int start, int end) = matches[0];
		foreach ((int nextStart, int nextEnd) in matches.Skip(1))
		{
			if (nextStart <= end)
			{
				end = Math.Max(end, nextEnd);
				continue;
			}

			_ = masked.Append(text, copied, start - copied).Append(MASK);
			copied = end;
			(start, end) = (nextStart, nextEnd);
		}

		return masked.Append(text, copied, start - copied).Append(MASK).Append(text, end, text.Length - end).ToString();
	}
}
