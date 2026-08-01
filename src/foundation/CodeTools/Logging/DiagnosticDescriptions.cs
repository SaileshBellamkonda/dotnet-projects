// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// The longer description of every diagnostic, shown next to its title in an IDE.
/// </summary>
/// <remarks>
/// The text is the row of the diagnostics table in <c>docs/guide/logging.md</c> without its backticks, which is the one place that describes a
/// rule in full; a test compares the two, so they cannot drift apart.
/// </remarks>
internal static class DiagnosticDescriptions
{
	private static readonly Dictionary<string, string> _byId = new(StringComparer.Ordinal)
	{
		["GBLOG001"] = "The logging method is not partial.",
		["GBLOG002"] = "The logging method does not return void.",
		["GBLOG003"] = "The logging method has a body.",
		["GBLOG004"] = "The method name starts with an underscore.",
		["GBLOG005"] = "The logging method is generic.",
		["GBLOG006"] = "The declaring type, or an enclosing type, is not a partial class, struct or record, or is a file-local type (a generated file cannot complete it).",
		["GBLOG007"] = "A parameter is out, params, scoped, a pointer (or an array of pointers) or a ref struct.",
		["GBLOG008"] = "A parameter name starts with an underscore.",
		["GBLOG009"] = "There is no logger: no ILogger parameter, and no single ILogger field or primary-constructor parameter.",
		["GBLOG010"] = "The type has more than one ILogger field or primary-constructor parameter.",
		["GBLOG011"] = "No level: the attribute sets none and there is no LogLevel parameter.",
		["GBLOG012"] = "The message template is malformed.",
		["GBLOG013"] = "A placeholder has no parameter of that name.",
		["GBLOG014"] = "A parameter is not used by any placeholder.",
		["GBLOG015"] = "The template names the culture or the redactor-provider parameter, which cannot be template arguments.",
		["GBLOG016"] = "The template names the logger, level or exception parameter: the message renders it as an argument, and it is still used as the logger, the level or the exception.",
		["GBLOG017"] = "An explicit event id is used by more than one method of the type.",
		["GBLOG018"] = "An event name is used by more than one method of the type.",
		["GBLOG019"] = "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler is not available in the referenced framework.",
		["GBLOG020"] = "A .resx file that holds translations, or the neutral text of a method with no message, cannot be read (invalid XML).",
		["GBLOG022"] = "A translation uses a placeholder the neutral message does not have.",
		["GBLOG023"] = "A translation omits a placeholder of the neutral message.",
		["GBLOG024"] = "An entry that is the message of a logging method sits in a .resx file whose name ends in something shaped like a culture that is not one (Messages.deu-DE.resx, Messages.zz.resx); the entry is ignored.",
		["GBLOG025"] = "Two methods share a resource key.",
		["GBLOG026"] = "A key is defined more than once for one culture.",
		["GBLOG027"] = "A translation, or a neutral text read from a .resx file, is not a well-formed template.",
		["GBLOG028"] = "A logging method has no message: the attribute sets none and no .resx file without a culture has an entry for its resource key.",
		["GBLOG029"] = "The runtime knows no cultures (invariant globalization), so file names could only be checked for the shape of a culture name.",
		["GBLOG030"] = "A classified parameter has no IRedactorProvider.",
		["GBLOG031"] = "The type has more than one IRedactorProvider field or primary-constructor parameter.",
		["GBLOG032"] = "A classification is applied to a parameter that cannot carry one.",
		["GBLOG033"] = "The classification attribute is not supported (several attributes, named arguments, or a non-constant argument).",
		["GBLOG034"] = "A format is given for a classified placeholder and is ignored.",
		["GBLOG035"] = "A primary constructor parameter of the right type is not used as the logger or the redactor provider, because a member of another type or a parameter of the method has the same name and hides it inside the method.",
		["GBLOG036"] = "A framework type the generated code needs (ILogger, LogLevel, Exception, CultureInfo, IEnumerable) is not referenced, or is declared in more than one referenced assembly and in none of the project's own source.",
		["GBLOG037"] = "The project is compiled with a C# language version older than the generated code needs (C# 9).",
		["GBLOG038"] = "The message starts with a level word (INFO:, WARN:, ERROR:, DEBUG: and the like), which every provider already records as the level.",
		["GBLOG039"] = "A template argument has a type that does not override ToString (no IFormattable, enum, collection or record), so the message shows its type name.",
	};

	/// <summary>
	/// Gets the description of a diagnostic.
	/// </summary>
	/// <param name="id">The diagnostic id, for example <c>GBLOG001</c>.</param>
	/// <returns>The description.</returns>
	public static string Get(string id) => _byId[id];
}
