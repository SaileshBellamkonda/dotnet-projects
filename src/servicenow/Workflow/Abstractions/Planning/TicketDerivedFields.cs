// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// Computes the derived fields of a ticket by running each field's text steps over its source field.
/// </summary>
/// <remarks>
/// <para>
/// The steps are the ones of <see cref="JsonLogicTextTransforms"/>, the implementation behind the JsonLogic text operators, so a derived field and the same operators written into the rule
/// give the same text. A derived value is computed once for a ticket, before any pair is compared, instead of once for every pair.
/// </para>
/// <para>
/// A step that finds nothing yields the empty text, never null: <see cref="TicketTextOp.Extract"/> without a match is empty, and an empty value is what
/// <see cref="TicketDerivedFieldV1.SkipIfEmpty"/> reacts to.
/// </para>
/// </remarks>
internal static class TicketDerivedFields
{
	private const string NORMALIZE_NONE = "None";
	private const string NORMALIZE_TRIM = "Trim";
	private const string NORMALIZE_COLLAPSE_WHITESPACE = "CollapseWhitespace";
	private const string NORMALIZE_IGNORE_CASE = "IgnoreCase";

	/// <summary>
	/// The derived values of one ticket.
	/// </summary>
	/// <param name="Values">The value of each derived field by name; never null.</param>
	/// <param name="Skipped"><see langword="true"/> when a field with <see cref="TicketDerivedFieldV1.SkipIfEmpty"/> came out empty, so the ticket is left out of the matching.</param>
	internal sealed record Outcome(Dictionary<string, string> Values, bool Skipped);

	/// <summary>
	/// Computes every derived field of one ticket.
	/// </summary>
	/// <param name="definitions">The derived fields.</param>
	/// <param name="record">The ticket as the provider returned it; a source field that is missing reads as the empty text.</param>
	/// <returns>The values and whether the ticket is skipped.</returns>
	/// <exception cref="JsonLogicException">A step cannot be applied, for example the text is longer than <see cref="JsonLogicTextTransforms.MAX_TEXT_LENGTH"/>.</exception>
	public static Outcome Compute(IReadOnlyList<TicketDerivedFieldV1> definitions, IReadOnlyDictionary<string, string?> record)
	{
		ArgumentNullException.ThrowIfNull(definitions);
		ArgumentNullException.ThrowIfNull(record);

		Dictionary<string, string> values = new(definitions.Count, StringComparer.Ordinal);
		bool skipped = false;
		foreach (TicketDerivedFieldV1 definition in definitions)
		{
			string value = Run(definition.Steps, record.TryGetValue(definition.Source, out string? source) ? source : null);
			values[definition.Name] = value;
			if (definition.SkipIfEmpty && value.Length == 0)
			{
				skipped = true;
			}
		}

		return new Outcome(values, skipped);
	}

	/// <summary>
	/// Runs the steps of one derived field over a text.
	/// </summary>
	/// <param name="steps">The steps, in order.</param>
	/// <param name="text">The source text, or <see langword="null"/> for the empty text.</param>
	/// <returns>The resulting text; never null.</returns>
	/// <exception cref="JsonLogicException">A step cannot be applied.</exception>
	public static string Run(IReadOnlyList<TicketTextStepV1> steps, string? text)
	{
		ArgumentNullException.ThrowIfNull(steps);

		string current = text ?? string.Empty;
		foreach (TicketTextStepV1 step in steps)
		{
			current = Apply(step, current);
		}

		return current;
	}

	/// <summary>
	/// Checks that a step has the arguments its operation needs and that they can be used.
	/// </summary>
	/// <param name="step">The step.</param>
	/// <returns>An error message, or <see langword="null"/> when the step is valid.</returns>
	public static string? Check(TicketTextStepV1 step)
	{
		ArgumentNullException.ThrowIfNull(step);

		if (!Enum.IsDefined(step.Op))
		{
			return "A step names an operation that does not exist.";
		}

		bool filter = step.Op is TicketTextOp.ExcludeLines or TicketTextOp.IncludeLines;
		if (filter)
		{
			if (step.Mode is not { } mode || !Enum.IsDefined(mode))
			{
				return string.Create(CultureInfo.InvariantCulture, $"The {step.Op} step needs a Mode (Regex, StartsWith, EndsWith, Contains or Equals).");
			}

			return JsonLogicTextTransforms.CheckLineFilter(ToCore(mode), step.Pattern, step.Options) is { } filterError
				? string.Create(CultureInfo.InvariantCulture, $"The {step.Op} step is not valid: {filterError}")
				: null;
		}

		if (step.Mode is not null)
		{
			return string.Create(CultureInfo.InvariantCulture, $"The {step.Op} step does not take a Mode; only ExcludeLines and IncludeLines do.");
		}

		switch (step.Op)
		{
			case TicketTextOp.Extract or TicketTextOp.ExtractAll or TicketTextOp.Replace:
				if (JsonLogicTextTransforms.CheckRegex(step.Pattern, step.Options) is { } regexError)
				{
					return string.Create(CultureInfo.InvariantCulture, $"The {step.Op} step is not valid: {regexError}");
				}

				if (step.Group is < 0)
				{
					return string.Create(CultureInfo.InvariantCulture, $"The {step.Op} step needs a Group of zero or more.");
				}

				if (step.Op is TicketTextOp.ExtractAll && step.Separator is null)
				{
					return "The ExtractAll step needs a Separator.";
				}

				return step.Op is TicketTextOp.Replace && step.Replacement is null ? "The Replace step needs a Replacement (it may be empty)." : null;
			default:
				// Normalize.
				if (step.Pattern is not null)
				{
					return "The Normalize step takes no Pattern.";
				}

				return TryParseNormalizeOptions(step.Options, out _, out _, out _) is { } normalizeError
					? string.Create(CultureInfo.InvariantCulture, $"The Normalize step is not valid: {normalizeError}")
					: null;
		}
	}

	/// <summary>
	/// Maps the contract's match mode to the one of the text transforms.
	/// </summary>
	/// <param name="mode">The contract's mode.</param>
	/// <returns>The mode of <see cref="JsonLogicTextTransforms"/>.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
	public static TextLineMatchMode ToCore(TicketLineMatchMode mode) => mode switch
	{
		TicketLineMatchMode.Regex => TextLineMatchMode.Regex,
		TicketLineMatchMode.StartsWith => TextLineMatchMode.StartsWith,
		TicketLineMatchMode.EndsWith => TextLineMatchMode.EndsWith,
		TicketLineMatchMode.Contains => TextLineMatchMode.Contains,
		TicketLineMatchMode.Equals => TextLineMatchMode.Equals,
		_ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The match mode is not defined."),
	};

	/// <summary>
	/// Reads the options of a <see cref="TicketTextOp.Normalize"/> step.
	/// </summary>
	/// <param name="options">A comma-separated subset of <c>Trim</c>, <c>CollapseWhitespace</c> and <c>IgnoreCase</c>, or <c>None</c>; <see langword="null"/> or white space means all three.</param>
	/// <param name="trim">Receives whether leading and trailing white space is removed.</param>
	/// <param name="collapseWhitespace">Receives whether a run of white space becomes one space.</param>
	/// <param name="ignoreCase">Receives whether the text is lower-cased.</param>
	/// <returns>An error message, or <see langword="null"/> when the options are valid.</returns>
	public static string? TryParseNormalizeOptions(string? options, out bool trim, out bool collapseWhitespace, out bool ignoreCase)
	{
		trim = collapseWhitespace = ignoreCase = true;
		if (string.IsNullOrWhiteSpace(options))
		{
			return null;
		}

		trim = collapseWhitespace = ignoreCase = false;
		bool none = false;
		foreach (string raw in options.Split(','))
		{
			string name = raw.Trim();
			if (name.Equals(NORMALIZE_NONE, StringComparison.OrdinalIgnoreCase))
			{
				none = true;
			}
			else if (name.Equals(NORMALIZE_TRIM, StringComparison.OrdinalIgnoreCase))
			{
				trim = true;
			}
			else if (name.Equals(NORMALIZE_COLLAPSE_WHITESPACE, StringComparison.OrdinalIgnoreCase))
			{
				collapseWhitespace = true;
			}
			else if (name.Equals(NORMALIZE_IGNORE_CASE, StringComparison.OrdinalIgnoreCase))
			{
				ignoreCase = true;
			}
			else
			{
				trim = collapseWhitespace = ignoreCase = true;
				return string.Create(CultureInfo.InvariantCulture, $"The Normalize option '{(name.Length > 32 ? name[..32] + "..." : name)}' is not known; use {NORMALIZE_TRIM}, {NORMALIZE_COLLAPSE_WHITESPACE}, {NORMALIZE_IGNORE_CASE} or {NORMALIZE_NONE}.");
			}
		}

		if (none && (trim || collapseWhitespace || ignoreCase))
		{
			trim = collapseWhitespace = ignoreCase = true;
			return string.Create(CultureInfo.InvariantCulture, $"The Normalize option {NORMALIZE_NONE} cannot be combined with another option.");
		}

		return null;
	}

	private static string Apply(TicketTextStepV1 step, string text) => step.Op switch
	{
		TicketTextOp.ExcludeLines => JsonLogicTextTransforms.ExcludeLines(text, ToCore(step.Mode ?? throw MissingArgument(step, nameof(step.Mode))), step.Pattern ?? throw MissingArgument(step, nameof(step.Pattern)), step.Options),
		TicketTextOp.IncludeLines => JsonLogicTextTransforms.IncludeLines(text, ToCore(step.Mode ?? throw MissingArgument(step, nameof(step.Mode))), step.Pattern ?? throw MissingArgument(step, nameof(step.Pattern)), step.Options),
		TicketTextOp.Extract => JsonLogicTextTransforms.Extract(text, step.Pattern ?? throw MissingArgument(step, nameof(step.Pattern)), step.Group, step.Options) ?? string.Empty,
		TicketTextOp.ExtractAll => string.Join(step.Separator, JsonLogicTextTransforms.ExtractAll(text, step.Pattern ?? throw MissingArgument(step, nameof(step.Pattern)), step.Group, step.Options)),
		TicketTextOp.Replace => JsonLogicTextTransforms.Replace(text, step.Pattern ?? throw MissingArgument(step, nameof(step.Pattern)), step.Replacement ?? throw MissingArgument(step, nameof(step.Replacement)), step.Options),
		TicketTextOp.Normalize => Normalize(step, text),
		_ => throw new ArgumentOutOfRangeException(nameof(step), step.Op, "The step operation is not defined."),
	};

	private static string Normalize(TicketTextStepV1 step, string text)
	{
		if (TryParseNormalizeOptions(step.Options, out bool trim, out bool collapseWhitespace, out bool ignoreCase) is { } error)
		{
			throw new ArgumentException(error, nameof(step));
		}

		return JsonLogicTextTransforms.Normalize(text, trim, collapseWhitespace, ignoreCase);
	}

	private static ArgumentException MissingArgument(TicketTextStepV1 step, string member)
		=> new(string.Create(CultureInfo.InvariantCulture, $"The {step.Op} step needs a {member}."), nameof(step));
}
