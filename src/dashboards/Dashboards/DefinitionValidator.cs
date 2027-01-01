// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using System.Xml;

namespace GoldBull.Dashboards;

/// <summary>
/// Checks a definition, which is untrusted input. The limits apply to the whole definition; what a data source declares
/// is checked widget by widget against the catalog of the viewer. A reason never repeats a value of the definition.
/// </summary>
[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "The validator is a registered service that the catalog and the planner are given.")]
public sealed class DefinitionValidator
{
	private const int MAXIMUM_BYTES = 256 * 1024;
	private const int MAXIMUM_WIDGETS = 24;
	private const int MAXIMUM_TITLE = 200;
	private const int MAXIMUM_DESCRIPTION = 2000;
	private const int MAXIMUM_ID = 64;
	private const int MAXIMUM_NAME = 128;
	private const int MAXIMUM_VALUE = 256;
	private const int MAXIMUM_TEXT = 4000;
	private const int MAXIMUM_FILTERS = 20;
	private const int MAXIMUM_VALUES = 50;
	private const int MAXIMUM_SELECTIONS = 8;
	private const int MINIMUM_REFRESH = 30;
	private const int MAXIMUM_REFRESH = 86400;
	private static readonly TimeSpan _maximumRange = TimeSpan.FromDays(366);

	/// <summary>Reads stored or submitted text and checks it.</summary>
	/// <param name="json">The JSON text.</param>
	/// <param name="definition">The definition when the text could be read, also when it breaks a limit; otherwise <see langword="null"/>.</param>
	/// <returns>What is wrong; empty when nothing is.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is <see langword="null"/>.</exception>
	/// <remarks>A definition of a later format version is only read: its limits are unknown.</remarks>
	public IReadOnlyList<string> Parse(string json, out DashboardDefinition? definition)
	{
		ArgumentNullException.ThrowIfNull(json);
		definition = null;

		if (json.Length > MAXIMUM_BYTES || Encoding.UTF8.GetByteCount(json) > MAXIMUM_BYTES)
		{
			return ["The definition is larger than 256 KiB."];
		}

		try
		{
			definition = DashboardDefinitionJson.Deserialize(json);
		}
		catch (JsonException)
		{
			return ["The text is not a dashboard definition."];
		}

		return definition.SchemaVersion > DashboardDefinition.CURRENT_SCHEMA_VERSION ? [] : Check(definition);
	}

	/// <summary>Checks the limits of a definition of the current format.</summary>
	/// <param name="definition">The definition.</param>
	/// <returns>What is wrong; empty when nothing is.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="definition"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<string> Validate(DashboardDefinition definition)
	{
		ArgumentNullException.ThrowIfNull(definition);

		List<string> problems = Check(definition);

		return problems.Count == 0 && Encoding.UTF8.GetByteCount(DashboardDefinitionJson.Serialize(definition)) > MAXIMUM_BYTES
			? ["The definition is larger than 256 KiB."]
			: problems;
	}

	/// <summary>Checks the query of one widget against what a data source declares to the current user.</summary>
	/// <param name="definition">The dashboard, which holds the time range.</param>
	/// <param name="widget">The widget.</param>
	/// <param name="catalog">The catalog of the widget's source for this user and scope.</param>
	/// <returns>What is wrong; empty when the widget can be queried or reads nothing.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public IReadOnlyList<string> ValidateWidget(DashboardDefinition definition, DashboardWidget widget, DataCatalog catalog)
	{
		ArgumentNullException.ThrowIfNull(definition);
		ArgumentNullException.ThrowIfNull(widget);
		ArgumentNullException.ThrowIfNull(catalog);

		if (widget.Data is not { } data || !IsKnownKind(widget.Kind))
		{
			return [];
		}

		DatasetDescriptor? dataset = catalog.Datasets.FirstOrDefault(candidate => string.Equals(candidate.Id, data.Dataset, StringComparison.Ordinal));

		if (dataset is null)
		{
			return ["The dataset is not available."];
		}

		List<string> problems = [];

		foreach (DashboardFilter filter in data.Filters)
		{
			CheckFilter(filter, dataset, problems);
		}

		if (dataset.Filters.Any(required => required.IsRequired && !data.Filters.Any(filter => string.Equals(filter.Field, required.Field, StringComparison.Ordinal))))
		{
			problems.Add("A required filter is missing.");
		}

		if (data.GroupBy?.Any(name => !dataset.GroupBy.Contains(name, StringComparer.Ordinal)) == true)
		{
			problems.Add("A group-by field is not offered.");
		}

		if (data.Measures?.Any(name => !dataset.Measures.Contains(name, StringComparer.Ordinal)) == true)
		{
			problems.Add("A measure is not offered.");
		}

		if (data.Sort is { } sort && !dataset.Fields.Any(field => string.Equals(field.Name, sort.Field, StringComparison.Ordinal)))
		{
			problems.Add("The sort field is not a field of the dataset.");
		}

		if (dataset.MaximumTimeRange is { } longest && TryDuration(definition.TimeRange.Last, out TimeSpan range) && range > longest)
		{
			problems.Add("The time range is longer than the dataset allows.");
		}

		return problems;
	}

	/// <summary>Reads a positive ISO 8601 duration of the format.</summary>
	/// <param name="text">The text.</param>
	/// <param name="duration">The duration.</param>
	/// <returns>Whether the text is one.</returns>
	internal static bool TryDuration(string text, out TimeSpan duration)
	{
		duration = default;

		if (text.Length is 0 or > MAXIMUM_ID)
		{
			return false;
		}

		try
		{
			duration = XmlConvert.ToTimeSpan(text);
		}
		catch (Exception exception) when (exception is FormatException or OverflowException)
		{
			return false;
		}

		return duration > TimeSpan.Zero;
	}

	/// <summary>Says whether this version renders a widget kind.</summary>
	/// <param name="kind">The kind.</param>
	/// <returns>Whether it is known.</returns>
	internal static bool IsKnownKind(string kind)
		=> kind is DashboardWidgetKinds.STAT or DashboardWidgetKinds.TIME_SERIES or DashboardWidgetKinds.BAR or DashboardWidgetKinds.TABLE or DashboardWidgetKinds.TEXT;

	private static bool Fits(string? text, int longest) => !string.IsNullOrWhiteSpace(text) && text.Length <= longest;

	private static List<string> Check(DashboardDefinition definition)
	{
		List<string> problems = [];

		Require(definition.SchemaVersion == DashboardDefinition.CURRENT_SCHEMA_VERSION, "The format version is not supported.", problems);
		Require(Fits(definition.Title, MAXIMUM_TITLE), "The title is empty or too long.", problems);
		Require(definition.Description.Length <= MAXIMUM_DESCRIPTION, "The description is too long.", problems);
		Require(definition.RefreshSeconds is 0 or (>= MINIMUM_REFRESH and <= MAXIMUM_REFRESH), "The refresh interval is out of range.", problems);
		Require(TryDuration(definition.TimeRange.Last, out TimeSpan range) && range <= _maximumRange, "The time range is not a duration of up to 366 days.", problems);

		if (definition.Widgets.Count > MAXIMUM_WIDGETS)
		{
			problems.Add("A dashboard holds at most 24 widgets.");

			return problems;
		}

		Require(definition.Widgets.Select(static widget => widget.Id).Distinct(StringComparer.Ordinal).Count() == definition.Widgets.Count, "Two widgets have one id.", problems);

		foreach (DashboardWidget widget in definition.Widgets)
		{
			CheckWidget(widget, problems);
		}

		return problems;
	}

	private static void CheckWidget(DashboardWidget widget, List<string> problems)
	{
		Require(Fits(widget.Id, MAXIMUM_ID), "A widget id is empty or too long.", problems);
		Require(Fits(widget.Kind, MAXIMUM_ID), "A widget kind is empty or too long.", problems);
		Require(widget.Title.Length <= MAXIMUM_TITLE, "A widget title is too long.", problems);
		Require(widget.Width is >= 1 and <= 12, "A widget width is not 1 to 12.", problems);
		Require(widget.Height is "small" or "medium" or "large", "A widget height is not known.", problems);

		if (widget.Kind == DashboardWidgetKinds.TEXT && widget.Options.TryGetValue("text", out JsonElement text))
		{
			Require(text.ValueKind == JsonValueKind.String && text.GetString()!.Length <= MAXIMUM_TEXT, "A text widget holds no text of up to 4000 characters.", problems);
		}

		if (widget.Data is not { } data)
		{
			return;
		}

		Require(Fits(data.Source, MAXIMUM_ID), "A data source name is empty or too long.", problems);
		Require(Fits(data.Dataset, MAXIMUM_NAME), "A dataset name is empty or too long.", problems);
		Require(data.Scope is null || Fits(data.Scope, MAXIMUM_NAME), "A scope is empty or too long.", problems);
		Require(data.Limit is null or > 0, "A row limit is not positive.", problems);
		Require(data.Bucket is null || TryDuration(data.Bucket, out _), "A bucket is not a duration.", problems);
		Require(data.Sort is null || Fits(data.Sort.Field, MAXIMUM_NAME), "A sort field is empty or too long.", problems);
		Require(IsSelection(data.GroupBy) && IsSelection(data.Measures), "Too many or too long group-by fields or measures.", problems);
		Require(
			data.Filters.Count <= MAXIMUM_FILTERS && data.Filters.All(static filter => Fits(filter.Field, MAXIMUM_NAME) && Fits(filter.Operator, MAXIMUM_ID)
				&& filter.Values.Count <= MAXIMUM_VALUES && filter.Values.All(static value => value.Length <= MAXIMUM_VALUE)),
			"Too many or too long filters or filter values.",
			problems);
	}

	private static bool IsSelection(IReadOnlyList<string>? names)
		=> names is null || (names.Count <= MAXIMUM_SELECTIONS && names.All(static name => Fits(name, MAXIMUM_NAME)));

	private static void CheckFilter(DashboardFilter filter, DatasetDescriptor dataset, List<string> problems)
	{
		DataFilterDescriptor? field = dataset.Filters.FirstOrDefault(candidate => string.Equals(candidate.Field, filter.Field, StringComparison.Ordinal));

		if (field is null)
		{
			problems.Add("A filter field is not offered.");
		}
		else if (!TryOperator(filter.Operator, out DataFilterOperator comparison) || !field.Operators.Contains(comparison))
		{
			problems.Add("A filter operator is not offered for its field.");
		}
		else if (filter.Values.Count == 0 || (comparison != DataFilterOperator.In && filter.Values.Count != 1))
		{
			problems.Add("A filter has the wrong number of values.");
		}
		else if (field.AllowedValues.Count > 0 && filter.Values.Any(value => !field.AllowedValues.Contains(value, StringComparer.Ordinal)))
		{
			problems.Add("A filter value is not one of the offered values.");
		}
	}

	/// <summary>Reads the operator of a stored filter.</summary>
	/// <param name="text">The stored text.</param>
	/// <param name="comparison">The operator.</param>
	/// <returns>Whether this version knows it.</returns>
	internal static bool TryOperator(string text, out DataFilterOperator comparison)
	{
		(bool known, comparison) = text switch
		{
			"equals" => (true, DataFilterOperator.Equals),
			"in" => (true, DataFilterOperator.In),
			"startsWith" => (true, DataFilterOperator.StartsWith),
			_ => (false, default),
		};

		return known;
	}

	private static void Require(bool holds, string problem, List<string> problems)
	{
		if (!holds && !problems.Contains(problem))
		{
			problems.Add(problem);
		}
	}
}
