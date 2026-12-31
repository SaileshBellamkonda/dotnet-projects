// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Ui.Components;

/// <summary>What is entered into the filters of the search, and the search it stands for. Times are UTC.</summary>
internal sealed class LogSearchForm
{
	/// <summary>The form of the times, which a <c>datetime-local</c> input takes.</summary>
	private const string TIME_FORMAT = "yyyy-MM-ddTHH:mm:ss";

	// The limit of the API, said here so that the user learns it before sending.
	private const int MAXIMUM_PROPERTIES = 8;

	private static readonly string[] s_timeFormats = [TIME_FORMAT, "yyyy-MM-ddTHH:mm"];

	public string From { get; set; } = string.Empty;

	public string To { get; set; } = string.Empty;

	/// <summary>Application ids separated by commas or spaces.</summary>
	public string Applications { get; set; } = string.Empty;

	public string Level { get; set; } = string.Empty;

	public string Trace { get; set; } = string.Empty;

	public string Text { get; set; } = string.Empty;

	/// <summary>One <c>key=value</c> on each line.</summary>
	public string Properties { get; set; } = string.Empty;

	/// <summary>Sets the range to the day that ends now, the last minute included.</summary>
	/// <param name="now">The time now.</param>
	public void SetLastDay(DateTimeOffset now)
	{
		DateTime end = now.UtcDateTime;
		end = end.AddTicks(-(end.Ticks % TimeSpan.TicksPerMinute)).AddMinutes(1);
		From = end.AddDays(-1).ToString(TIME_FORMAT, CultureInfo.InvariantCulture);
		To = end.ToString(TIME_FORMAT, CultureInfo.InvariantCulture);
	}

	/// <summary>Builds the search the filters stand for.</summary>
	/// <param name="request">The search, or <see langword="null"/> when a filter is not valid.</param>
	/// <param name="problem">What is wrong, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the filters are valid.</returns>
	public bool TryBuild([NotNullWhen(true)] out LogSearchRequest? request, [NotNullWhen(false)] out string? problem)
	{
		request = null;
		if (!TryReadTime(From, out DateTimeOffset from) || !TryReadTime(To, out DateTimeOffset to))
		{
			problem = "Enter the start and the end of the time range.";
			return false;
		}

		if (to <= from)
		{
			problem = "The end of the time range must be after its start.";
			return false;
		}

		List<Guid> applications = [];
		foreach (string entered in Applications.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			if (!Guid.TryParse(entered, out Guid application))
			{
				problem = "An application id is not a GUID.";
				return false;
			}

			applications.Add(application);
		}

		Dictionary<string, string> properties = new(StringComparer.Ordinal);
		foreach (string line in Properties.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			int equals = line.IndexOf('=', StringComparison.Ordinal);
			if (equals <= 0)
			{
				problem = "Write each property as key=value on a line of its own.";
				return false;
			}

			if (!properties.TryAdd(line[..equals].TrimEnd(), line[(equals + 1)..].TrimStart()))
			{
				problem = "A property is named twice.";
				return false;
			}
		}

		if (properties.Count > MAXIMUM_PROPERTIES)
		{
			problem = $"At most {MAXIMUM_PROPERTIES} properties can be searched.";
			return false;
		}

		problem = null;
		request = new LogSearchRequest
		{
			From = from,
			To = to,
			ApplicationIds = applications.Count == 0 ? null : applications,
			MinimumLevel = NotBlank(Level),
			TraceId = NotBlank(Trace)?.Trim(),
			Text = NotBlank(Text),
			Properties = properties.Count == 0 ? null : properties,
		};
		return true;
	}

	private static string? NotBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

	private static bool TryReadTime(string value, out DateTimeOffset time)
	{
		bool read = DateTime.TryParseExact(value, s_timeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed);
		time = read ? new DateTimeOffset(parsed, TimeSpan.Zero) : default;

		return read;
	}
}
