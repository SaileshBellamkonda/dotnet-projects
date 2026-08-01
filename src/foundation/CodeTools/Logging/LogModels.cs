// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// The role a parameter of a logging method plays.
/// </summary>
internal enum ParameterKind
{
	/// <summary>An ordinary argument of the message template.</summary>
	Template,

	/// <summary>The <c>ILogger</c> the message is written to.</summary>
	Logger,

	/// <summary>The exception that accompanies the message.</summary>
	Exception,

	/// <summary>The <c>LogLevel</c> that supplies the level at run time.</summary>
	LogLevel,

	/// <summary>The <c>CultureInfo</c> that overrides the log culture.</summary>
	Culture,

	/// <summary>The <c>IRedactorProvider</c> that redacts classified parameters.</summary>
	RedactorProvider,
}

/// <summary>
/// Whether a parameter's value can be <see langword="null"/>, and how to test for it.
/// </summary>
internal enum NullKind
{
	/// <summary>A non-nullable value type.</summary>
	Never,

	/// <summary>A reference type, or an unconstrained type parameter.</summary>
	Reference,

	/// <summary>A <c>Nullable&lt;T&gt;</c>.</summary>
	NullableValue,
}

/// <summary>
/// A data-classification attribute on a parameter, as source text the generated code can instantiate.
/// </summary>
/// <param name="AttributeType">The attribute type, fully qualified.</param>
/// <param name="ConstructorArguments">The constructor arguments as C# source, or an empty string.</param>
internal sealed record ClassificationSpec(string AttributeType, string ConstructorArguments);

/// <summary>
/// One parameter of a logging method.
/// </summary>
internal sealed record LogParameterSpec(
	string Name,
	string CodeName,
	string Type,
	string Qualifier,
	ParameterKind Kind,
	bool IsEnumerable,
	NullKind Nullability,
	ClassificationSpec? Classification,
	bool LacksToString,
	LocationInfo? Location);

/// <summary>
/// One level of the type nesting a logging method sits in.
/// </summary>
/// <param name="Keyword">The declaration keyword: <c>class</c>, <c>struct</c>, <c>record</c> or <c>record struct</c>.</param>
/// <param name="Name">The type name with its type parameters, for example <c>Outer&lt;T&gt;</c>.</param>
internal sealed record TypeNode(string Keyword, string Name);

/// <summary>
/// The type, with its namespace and enclosing types, that declares one or more logging methods.
/// </summary>
/// <param name="Namespace">The namespace, or an empty string for the global namespace.</param>
/// <param name="Types">The enclosing types, outermost first, ending with the declaring type.</param>
/// <param name="MetadataKey">The metadata name including generic arity and nesting, for example <c>Ns.Outer+Inner`1</c>.</param>
internal sealed record ContainerSpec(string Namespace, EquatableArray<TypeNode> Types, string MetadataKey)
{
	/// <summary>
	/// Gets the dotted chain of type names used as the first part of a default resource key, without type parameters.
	/// </summary>
	public string TypeChain => string.Join(".", Types.Select(type => StripTypeParameters(type.Name)));

	/// <summary>
	/// Gets the name of the declaring type, for messages.
	/// </summary>
	public string DisplayName => string.Join(".", Types.Select(type => type.Name));

	private static string StripTypeParameters(string name)
	{
		int angle = name.IndexOf('<');

		return angle < 0 ? name : name.Substring(0, angle);
	}
}

/// <summary>
/// Everything the generator needs to know about one <c>[LocalizedLoggerMessage]</c> method.
/// </summary>
/// <remarks>
/// A method whose attribute sets no message is <c>pending</c> (<see cref="MessagePending"/>): its neutral text is the entry for
/// its resource key in a <c>.resx</c> file without a culture, which only the planner can see. Until then
/// <see cref="Message"/> is empty, <see cref="Template"/> is the empty template and the template-dependent checks have not run.
/// </remarks>
internal sealed record LogMethodSpec(
	ContainerSpec Container,
	string Name,
	string Modifiers,
	bool IsExtensionMethod,
	string LoggerExpression,
	string? RedactorProviderExpression,
	int? LevelConstant,
	string? LevelParameter,
	int EventId,
	bool EventIdIsExplicit,
	string? EventName,
	bool SkipEnabledCheck,
	string Message,
	bool MessagePending,
	MessageTemplate Template,
	string ResourceKey,
	string? ExceptionExpression,
	string? CultureExpression,
	EquatableArray<LogParameterSpec> Parameters,
	LocationInfo? Location,
	LocationInfo? AttributeLocation,
	bool HasDocumentation)
{
	/// <summary>
	/// Gets the spec without any position: where the method, its attribute and its parameters are written is needed to report on them, and
	/// never to write the code, so the models the emitter gets must not carry it.
	/// </summary>
	/// <returns>A copy of the spec that is equal for the same method wherever it is written.</returns>
	public LogMethodSpec WithoutLocations()
		=> this with
		{
			Location = null,
			AttributeLocation = null,
			Parameters = new EquatableArray<LogParameterSpec>(Parameters.Select(parameter => parameter with { Location = null })),
		};
}

/// <summary>
/// The outcome of reading one method: the spec when the method is usable, and what is wrong with it otherwise.
/// </summary>
internal sealed record LogMethodParseResult(LogMethodSpec? Spec, EquatableArray<DiagnosticInfo> Diagnostics);

/// <summary>
/// The text of one translation entry and where it was written.
/// </summary>
/// <remarks>
/// The text is parsed as a template when the file is read, which is a step of its own that is cached per file, instead of every time the
/// plan is made, which happens after any change to any method or file.
/// </remarks>
/// <param name="Key">The name of the entry.</param>
/// <param name="Value">The text of the entry.</param>
/// <param name="Location">Where the entry is written.</param>
/// <param name="Template">The text as a template, or <see langword="null"/> when it is not a well-formed one.</param>
/// <param name="TemplateError">What is wrong with the text when <paramref name="Template"/> is <see langword="null"/>.</param>
internal sealed record TranslationEntry(string Key, string Value, LocationInfo? Location, MessageTemplate? Template, string? TemplateError)
{
	/// <summary>
	/// Creates an entry, parsing its text.
	/// </summary>
	/// <param name="key">The name of the entry.</param>
	/// <param name="value">The text of the entry.</param>
	/// <param name="location">Where the entry is written.</param>
	/// <returns>The entry.</returns>
	public static TranslationEntry Create(string key, string value, LocationInfo? location)
		=> MessageTemplate.TryParse(value, out MessageTemplate template, out string error)
			? new TranslationEntry(key, value, location, template, null)
			: new TranslationEntry(key, value, location, null, error);
}

/// <summary>
/// One <c>.resx</c> file that holds log messages.
/// </summary>
/// <param name="Path">The file path.</param>
/// <param name="Culture">The normalized culture name of a translation file; <see langword="null"/> for a file without a culture and for a misspelled culture.</param>
/// <param name="InvalidCulture">The text where a culture belongs when it is shaped like one but the host does not know it; otherwise <see langword="null"/>.</param>
/// <param name="CultureUnverified"><see langword="true"/> when the host knows no cultures, so <paramref name="Culture"/> was only checked for shape.</param>
/// <param name="Entries">The entries of the file.</param>
/// <param name="Error">What went wrong reading the file, or <see langword="null"/>.</param>
internal sealed record TranslationFileSpec(string Path, string? Culture, string? InvalidCulture, bool CultureUnverified, EquatableArray<TranslationEntry> Entries, string? Error);

/// <summary>
/// One rendering of a message: its template and the text recorded as <c>{OriginalFormat}</c>.
/// </summary>
internal sealed record TemplateVariant(MessageTemplate Template, string OriginalFormat);

/// <summary>
/// A logging method with the renderings it has for every culture of its class.
/// </summary>
/// <param name="Spec">The method.</param>
/// <param name="UniqueName">The method name made unique among overloads, used to name the generated state type.</param>
/// <param name="Variants">The renderings, indexed by slot: slot 0 is the neutral message, slot <c>n</c> the class culture <c>n - 1</c>.</param>
internal sealed record LogMethodModel(LogMethodSpec Spec, string UniqueName, EquatableArray<TemplateVariant> Variants);

/// <summary>
/// A declaring type with its logging methods and the cultures any of them is translated into.
/// </summary>
/// <param name="Container">The declaring type.</param>
/// <param name="Cultures">The normalized culture names, ordinally sorted; culture <c>n</c> owns slot <c>n + 1</c>.</param>
/// <param name="Methods">The methods, in a stable order.</param>
/// <param name="HintName">The name of the generated file, unique among the files of the compilation also when two types differ only in case.</param>
internal sealed record LogClassModel(ContainerSpec Container, EquatableArray<string> Cultures, EquatableArray<LogMethodModel> Methods, string HintName);

/// <summary>
/// Everything the generator derived from one compilation: what to emit and what to report.
/// </summary>
internal sealed record GenerationPlan(EquatableArray<LogClassModel> Classes, EquatableArray<DiagnosticInfo> Diagnostics);
