// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.TextExtract.Reading;

namespace GoldBull.TextExtract.Model;

/// <summary>
/// A rule of a template after it was read and checked: the regex that extracts its captures and its actions.
/// </summary>
/// <remarks>
/// <para>
/// The rule is immutable once built, except for the lazily built screen. <see cref="Extractor"/> is built from
/// <see cref="WrappedPattern"/> with the ordinary (backtracking) engine and the match timeout of the template; the screen
/// is built from the same text with the non-backtracking engine in addition, which is why the text is kept. It is built
/// when it is first asked for: by reading with <see cref="TemplateOptions.RequireScreens"/>, by
/// <see cref="TextExtractTemplate.Prepare(CancellationToken)"/> or by an extraction that tries the rule.
/// </para>
/// <para>
/// The screen lives in a <see cref="Lazy{T}"/> that is created together with the rule and uses
/// <see cref="LazyThreadSafetyMode.PublicationOnly"/>: racing threads may each run the factory, but only a completely
/// built regex is ever stored or used, and every caller then sees the one that was stored first. A factory that throws
/// stores nothing, so the next caller tries again.
/// </para>
/// </remarks>
internal sealed class CompiledRule
{
	private readonly Lazy<Regex?> _screen;

	/// <summary>
	/// Initializes a rule; the required members are set by the caller afterwards.
	/// </summary>
	internal CompiledRule()
	{
		_screen = new Lazy<Regex?>(BuildScreen, LazyThreadSafetyMode.PublicationOnly);
	}

	/// <summary>
	/// Gets the 1-based line of the <c>match</c> directive in the template.
	/// </summary>
	internal required int TemplateLine { get; init; }

	/// <summary>
	/// Gets the regex that extracts the captures of the rule.
	/// </summary>
	internal required Regex Extractor { get; init; }

	/// <summary>
	/// Gets the pattern text that both the extractor and a screen are built from: the anchor wrapper around the expansion.
	/// </summary>
	internal required string WrappedPattern { get; init; }

	/// <summary>
	/// Gets a value indicating whether the pattern is free of the constructs that the non-backtracking engine does not
	/// support, so that a screen may be built for the rule.
	/// </summary>
	internal required bool CanHaveScreen { get; init; }

	/// <summary>
	/// Gets the fields the rule references, in the order of their references.
	/// </summary>
	internal required RuleFieldReference[] References { get; init; }

	/// <summary>
	/// Gets the record action of the rule.
	/// </summary>
	internal required RecordAction RecordAction { get; init; }

	/// <summary>
	/// Gets the flow action of the rule.
	/// </summary>
	internal required FlowAction FlowAction { get; init; }

	/// <summary>
	/// Gets the zero-based index of the target state of a <c>goto</c>, or <c>-1</c> for any other rule.
	/// </summary>
	internal int GotoStateIndex { get; init; } = -1;

	/// <summary>
	/// Gets the text of the <c>abort</c> action, or <see langword="null"/> when the rule has no <c>abort</c> or no text.
	/// </summary>
	internal string? AbortText { get; init; }

	/// <summary>
	/// Gets the screen of the rule, building it the first time it is needed.
	/// </summary>
	/// <returns>
	/// The regex that accepts a line exactly when the extractor does, in time linear in the line; <see langword="null"/>
	/// when the rule has no screen, either because its pattern uses a construct the non-backtracking engine does not
	/// support or because the platform refused to build one.
	/// </returns>
	/// <remarks>
	/// <para>
	/// A refusal of the platform (<see cref="NotSupportedException"/>, which includes
	/// <see cref="PlatformNotSupportedException"/>) is an expected outcome and not a failure: the rule runs without a
	/// screen from then on and no diagnostic is produced. This is the one exception the engine catches; every other
	/// exception from building the screen propagates.
	/// </para>
	/// </remarks>
	internal Regex? GetScreen()
	{
		return CanHaveScreen ? _screen.Value : null;
	}

	/// <summary>
	/// Builds the screen, or reports that the platform refuses to.
	/// </summary>
	/// <returns>The screen, or <see langword="null"/> when the platform throws <see cref="NotSupportedException"/>.</returns>
	private Regex? BuildScreen()
	{
		try
		{
			return RegexFactory.CreateScreen(WrappedPattern, Extractor.MatchTimeout);
		}
		catch (NotSupportedException)
		{
			return null;
		}
	}
}
