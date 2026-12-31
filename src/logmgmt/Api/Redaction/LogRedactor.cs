// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.LogMgmt.Api.Redaction;

/// <summary>Masks configured property keys and patterns and leaves the exception out.</summary>
internal sealed class LogRedactor : ILogRedactor
{
	/// <summary>What stands for a hidden value.</summary>
	public const string MASK = "***";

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
	public bool MasksMessages => _patterns.Length > 0;

	/// <inheritdoc/>
	public bool IsSensitiveProperty(string key) => _keys.Contains(key);

	/// <inheritdoc/>
	public LogRecord Redact(LogRecord record, bool canReadSensitive)
	{
		ArgumentNullException.ThrowIfNull(record);

		LogRecord shown = new()
		{
			Id = record.Id,
			ApplicationId = record.ApplicationId,
			Timestamp = record.Timestamp,
			Level = record.Level,
			TraceId = record.TraceId,
			SpanId = record.SpanId,
			Message = Mask(record.Message),
			Exception = canReadSensitive && record.Exception is not null ? Mask(record.Exception) : null,
		};
		bool showKeys = canReadSensitive && _showKeysToSensitiveReaders;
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

	// Every pattern is matched against the stored text and the matches are masked together, so that the mask of one
	// pattern cannot keep another from matching.
	private string Mask(string text)
	{
		List<(int Start, int End)> matches = [];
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
