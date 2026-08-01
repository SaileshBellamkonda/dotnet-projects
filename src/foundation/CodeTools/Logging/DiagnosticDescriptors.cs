// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// The diagnostics of the <c>LocalizedLoggerMessage</c> generator. Every descriptor is listed in
/// <c>AnalyzerReleases.Unshipped.md</c> and documented in <c>docs/guide/logging.md</c>.
/// </summary>
internal static class DiagnosticDescriptors
{
	private const string CATEGORY = "GoldBull.Logging";

	// The one page that explains the diagnostics; every id links to the table in it.
	private const string HELP_LINK = "https://saileshbellamkonda.github.io/dotnet-projects/logging.html#14-diagnostics";

	// ---- Method shape ----

	public static readonly DiagnosticDescriptor NotPartial = Create("GBLOG001", "Logging method must be partial", "Logging method '{0}' must be partial", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor NotVoid = Create("GBLOG002", "Logging method must return void", "Logging method '{0}' must return void", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor HasBody = Create("GBLOG003", "Logging method must not have a body", "Logging method '{0}' must not have a body", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor InvalidMethodName = Create("GBLOG004", "Logging method name must not start with an underscore", "Logging method name '{0}' must not start with an underscore", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor GenericMethod = Create("GBLOG005", "Logging method must not be generic", "Logging method '{0}' must not be generic", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor ContainingTypeNotSupported = Create("GBLOG006", "Containing type must be a partial class, struct or record", "Logging method '{0}' is declared in '{1}', which must be a partial class, struct or record, nested only in partial types", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor UnsupportedParameter = Create("GBLOG007", "Logging method has an unsupported parameter", "Parameter '{1}' of logging method '{0}' cannot be used: out, params, scoped, pointer and ref-struct parameters are not supported", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor InvalidParameterName = Create("GBLOG008", "Logging method parameter name must not start with an underscore", "Parameter name '{1}' of logging method '{0}' must not start with an underscore", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor MissingLogger = Create("GBLOG009", "Logging method has no logger", "Logging method '{0}' has no ILogger: add an ILogger parameter, or declare an instance method in a type with exactly one ILogger field or primary-constructor parameter", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor MultipleLoggers = Create("GBLOG010", "Logging method has more than one logger", "Logging method '{0}' cannot pick a logger: '{1}' declares more than one ILogger field or primary-constructor parameter", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor MissingLevel = Create("GBLOG011", "Logging method has no log level", "Logging method '{0}' has no log level: set one on the attribute or add a LogLevel parameter", DiagnosticSeverity.Error);

	// ---- Templates ----

	public static readonly DiagnosticDescriptor MalformedTemplate = Create("GBLOG012", "Message template is malformed", "The message template of logging method '{0}' is malformed: {1}", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor PlaceholderWithoutArgument = Create("GBLOG013", "Placeholder has no argument", "Logging method '{0}' has the placeholder '{{{1}}}' but no parameter of that name", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor ArgumentWithoutPlaceholder = Create("GBLOG014", "Argument has no placeholder", "Parameter '{1}' of logging method '{0}' is not used by any placeholder of the message template", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor SpecialParameterInTemplate = Create("GBLOG015", "Template names a special parameter", "The message template of logging method '{0}' names '{1}', which is a {2} parameter and cannot be a template argument", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor SpecialParameterAlsoRendered = Create("GBLOG016", "Template names a parameter that has another role", "The message template of logging method '{0}' names the {2} parameter '{1}': it is rendered in the message and is still used as the {2}", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor DuplicateEventId = Create("GBLOG017", "Event id is used more than once", "Event id {1} is used by more than one logging method of '{0}'", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor DuplicateEventName = Create("GBLOG018", "Event name is used more than once", "Event name '{1}' is used by more than one logging method of '{0}'", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor MissingInterpolatedStringHandler = Create("GBLOG019", "DefaultInterpolatedStringHandler is not available", "Logging method '{0}' needs System.Runtime.CompilerServices.DefaultInterpolatedStringHandler, which the referenced framework does not provide", DiagnosticSeverity.Error);

	// ---- Translations ----

	public static readonly DiagnosticDescriptor InvalidResx = Create("GBLOG020", "Resource file is not valid", "Resource file '{0}' cannot be read: {1}", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor TranslationPlaceholderNotInNeutral = Create("GBLOG022", "Translation has an unknown placeholder", "Entry '{1}' of '{0}' uses the placeholder '{{{2}}}', which the neutral message does not have", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor TranslationOmitsPlaceholder = Create("GBLOG023", "Translation omits a placeholder", "Entry '{1}' of '{0}' does not use the placeholder '{{{2}}}' of the neutral message", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor MisspelledCultureInFileName = Create("GBLOG024", "Resource file name ends in an unknown culture", "Entry '{1}' of '{0}' is the message of a logging method, but '{2}' is not a culture, so the entry is ignored (for example Messages.de-DE.resx is a German translation of Messages.resx)", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor DuplicateResourceKey = Create("GBLOG025", "Resource key is used more than once", "Logging methods '{1}' and '{2}' share the resource key '{0}'; set ResourceKey on one of them", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor DuplicateKeyInCulture = Create("GBLOG026", "Translation key is defined more than once", "Entry '{2}' is defined more than once for the culture '{1}' ('{0}')", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor MalformedTranslationTemplate = Create("GBLOG027", "Translation is malformed", "Entry '{1}' of '{0}' is malformed: {2}", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor MissingMessage = Create("GBLOG028", "Logging method has no message", "Logging method '{0}' has no message: set one in the attribute or add the entry '{1}' to a .resx file whose name has no culture", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor CultureDataUnavailable = Create("GBLOG029", "Culture names cannot be verified", "The runtime knows no cultures (invariant globalization), so '{0}' was only checked for the shape of a culture name; unknown cultures such as 'zz' are not detected", DiagnosticSeverity.Warning);

	// ---- Classification ----

	public static readonly DiagnosticDescriptor MissingRedactorProvider = Create("GBLOG030", "Classified parameter has no redactor provider", "Logging method '{0}' classifies parameter '{1}' but has no IRedactorProvider: add an IRedactorProvider parameter, or declare an instance method in a type with exactly one IRedactorProvider field or primary-constructor parameter", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor MultipleRedactorProviders = Create("GBLOG031", "Logging method has more than one redactor provider", "Logging method '{0}' cannot pick an IRedactorProvider: '{1}' declares more than one", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor UnsupportedClassifiedParameter = Create("GBLOG032", "Parameter cannot be classified", "Parameter '{1}' of logging method '{0}' cannot carry a data classification: it is a {2} parameter", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor UnsupportedClassificationAttribute = Create("GBLOG033", "Classification attribute is not supported", "Parameter '{1}' of logging method '{0}' has a classification attribute the generator cannot use: {2}", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor FormatOnClassifiedPlaceholder = Create("GBLOG034", "Format on a classified placeholder is ignored", "The placeholder '{{{1}}}' of logging method '{0}' names a classified parameter, so its format specifier is ignored", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor MissingRequiredType = Create("GBLOG036", "Required type is missing", "Logging method '{0}' needs the type '{1}', which the compilation does not reference or which it can reach more than once", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor LanguageVersionTooLow = Create("GBLOG037", "C# language version is too low", "Logging method '{0}' generates code that needs C# {1} or later, and the project is compiled with C# {2}", DiagnosticSeverity.Error);

	public static readonly DiagnosticDescriptor RedundantLevelQualifier = Create("GBLOG038", "Message repeats the log level", "The message of logging method '{0}' starts with '{1}', which repeats the log level that every provider already records", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor NoUsefulToString = Create("GBLOG039", "Parameter renders as its type name", "Parameter '{1}' of logging method '{0}' has the type '{2}', which does not override ToString, so the message shows its type name", DiagnosticSeverity.Warning);

	public static readonly DiagnosticDescriptor PrimaryConstructorParameterHidden = Create("GBLOG035", "Primary constructor parameter is hidden", "Logging method '{0}' does not use the primary constructor parameter '{1}': a member or a parameter named '{1}' hides it inside the method", DiagnosticSeverity.Info);

	private static DiagnosticDescriptor Create(string id, string title, string messageFormat, DiagnosticSeverity severity)
		=> new(id, title, messageFormat, CATEGORY, severity, isEnabledByDefault: true, description: DiagnosticDescriptions.Get(id), helpLinkUri: HELP_LINK);
}
