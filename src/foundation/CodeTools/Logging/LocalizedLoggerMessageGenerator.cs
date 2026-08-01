// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text;

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Incremental source generator that implements <c>[LocalizedLoggerMessage]</c> methods.
/// </summary>
/// <remarks>
/// <para>
/// The generator is the culture-aware counterpart of the framework's <c>LoggerMessage</c> generator and is modeled on its
/// pipeline: attributed methods are found with <c>ForAttributeWithMetadataName</c>, read into value-comparable specs, gathered
/// and emitted one file per declaring type. It differs in that it also reads the <c>.resx</c> additional files of the
/// project (translations from the files whose name ends in a culture, the neutral text of a method with no message from the files
/// without one), bakes the texts into the generated code, never calls <c>LoggerMessage.Define</c>, redacts
/// parameters classified with <c>Microsoft.Extensions.Compliance</c> attributes, and tolerates a <see langword="null"/> logger.
/// </para>
/// <para>
/// Diagnostics travel the pipeline as <see cref="DiagnosticInfo"/> values and are turned into real diagnostics against the
/// current compilation in a separate output, so a diagnostic reported in C# source honors <c>#pragma warning disable</c>.
/// </para>
/// </remarks>
[Generator]
internal sealed class LocalizedLoggerMessageGenerator : IIncrementalGenerator
{
	/// <summary>
	/// The metadata name of the attribute that marks a logging method.
	/// </summary>
	public const string ATTRIBUTE_METADATA_NAME = "GoldBull.Logging.LocalizedLoggerMessageAttribute";

	/// <summary>
	/// The tracking names of the pipeline steps, so tests can assert which steps ran again after an edit.
	/// </summary>
	internal static class StepNames
	{
		/// <summary>Reads each attributed method.</summary>
		public const string PARSE_METHODS = nameof(PARSE_METHODS);

		/// <summary>Reads each <c>.resx</c> file whose name ends in a culture (or in something shaped like one).</summary>
		public const string READ_TRANSLATIONS = nameof(READ_TRANSLATIONS);

		/// <summary>Reads the <c>.resx</c> files without a culture, and only when a method has no message in its attribute.</summary>
		public const string READ_NEUTRAL = nameof(READ_NEUTRAL);

		/// <summary>Joins methods and translations into a plan.</summary>
		public const string PLAN = nameof(PLAN);

		/// <summary>Splits the plan into one model per declaring type.</summary>
		public const string CLASSES = nameof(CLASSES);
	}

	/// <inheritdoc />
	public void Initialize(IncrementalGeneratorInitializationContext context)
	{
		IncrementalValuesProvider<LogMethodParseResult> parsed = context.SyntaxProvider
			.ForAttributeWithMetadataName(
				ATTRIBUTE_METADATA_NAME,
				static (node, _) => node is MethodDeclarationSyntax,
				static (syntaxContext, cancellationToken) => LogMethodParser.Parse(syntaxContext, cancellationToken))
			.WithTrackingName(StepNames.PARSE_METHODS);

		// Every .resx file of the project is a candidate: the name says only whether it holds translations (a culture before
		// ".resx"), a misspelled culture, or neutral text. Whether an entry is a log message is decided by its key.
		IncrementalValuesProvider<AdditionalText> resxFiles = context.AdditionalTextsProvider
			.Where(static text => text.Path.EndsWith(".resx", StringComparison.OrdinalIgnoreCase));

		IncrementalValuesProvider<TranslationFileSpec> translations = resxFiles
			.Where(static text => ClassifyFile(text) != ResxKind.Neutral)
			.Select(static (text, cancellationToken) => ReadFile(text, cancellationToken))
			.WithTrackingName(StepNames.READ_TRANSLATIONS);

		IncrementalValueProvider<ImmutableArray<AdditionalText>> neutralTexts = resxFiles
			.Where(static text => ClassifyFile(text) == ResxKind.Neutral)
			.Collect();

		IncrementalValueProvider<ImmutableArray<LogMethodSpec>> methods = parsed
			.Where(static result => result.Spec is not null)
			.Select(static (result, _) => result.Spec!)
			.Collect();

		// A file without a culture is read only for the message of a method that has none in its attribute; with no such
		// method nothing is parsed and an edit of those files re-runs nothing.
		IncrementalValueProvider<bool> needsNeutralFiles = methods.Select(static (specs, _) => specs.Any(static spec => spec.MessagePending));

		IncrementalValueProvider<ImmutableArray<TranslationFileSpec>> neutralFiles = neutralTexts
			.Combine(needsNeutralFiles)
			.Select(static (pair, cancellationToken) => pair.Right
				? pair.Left.Select(text => ReadFile(text, cancellationToken)).ToImmutableArray()
				: ImmutableArray<TranslationFileSpec>.Empty)
			.WithTrackingName(StepNames.READ_NEUTRAL);

		IncrementalValueProvider<GenerationPlan> plan = methods
			.Combine(translations.Collect())
			.Combine(neutralFiles)
			.Select(static (pair, cancellationToken) => GenerationPlanner.Plan(pair.Left.Left, pair.Left.Right, pair.Right, cancellationToken))
			.WithTrackingName(StepNames.PLAN);

		IncrementalValuesProvider<LogClassModel> classes = plan
			.SelectMany(static (generationPlan, _) => generationPlan.Classes)
			.WithTrackingName(StepNames.CLASSES);

		context.RegisterSourceOutput(classes, static (output, model) =>
			output.AddSource(model.HintName, SourceText.From(LogClassEmitter.Emit(model, output.CancellationToken), Encoding.UTF8)));

		IncrementalValueProvider<ImmutableArray<DiagnosticInfo>> methodDiagnostics = parsed
			.SelectMany(static (result, _) => result.Diagnostics)
			.Collect();

		IncrementalValueProvider<(ImmutableArray<DiagnosticInfo> Methods, GenerationPlan Plan)> allDiagnostics = methodDiagnostics.Combine(plan);

		context.RegisterSourceOutput(allDiagnostics.Combine(context.CompilationProvider), static (output, pair) =>
		{
			// This runs for every change to the compilation, which is every keystroke in the project, and nearly always has nothing to say. The
			// map from a path to its syntax tree is only worth building when a diagnostic is there to find its tree in.
			if (pair.Left.Methods.Length == 0 && pair.Left.Plan.Diagnostics.Length == 0)
			{
				return;
			}

			Dictionary<string, SyntaxTree> trees = [];

			foreach (SyntaxTree tree in pair.Right.SyntaxTrees)
			{
				if (!trees.ContainsKey(tree.FilePath))
				{
					trees.Add(tree.FilePath, tree);
				}
			}

			foreach (DiagnosticInfo info in pair.Left.Methods.Concat(pair.Left.Plan.Diagnostics))
			{
				output.ReportDiagnostic(info.ToDiagnostic(trees));
			}
		});
	}

	private static ResxKind ClassifyFile(AdditionalText text)
		=> CultureNames.Classify(text.Path, KnownCultures.Host, out _, out _, out _);

	private static TranslationFileSpec ReadFile(AdditionalText text, CancellationToken cancellationToken)
	{
		_ = CultureNames.Classify(text.Path, KnownCultures.Host, out string? culture, out string? misspelledCulture, out bool unverified);

		SourceText? source = text.GetText(cancellationToken);

		if (source is null)
		{
			return new TranslationFileSpec(text.Path, culture, misspelledCulture, unverified, EquatableArray<TranslationEntry>.Empty, "the file could not be read");
		}

		string? error = ResxReader.Read(text.Path, source.ToString(), out EquatableArray<TranslationEntry> entries);

		return new TranslationFileSpec(text.Path, culture, misspelledCulture, unverified, entries, error);
	}
}
