// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Joins the logging methods of a compilation with the <c>.resx</c> files that hold their messages, checks them against each
/// other and decides what each declaring type needs generated.
/// </summary>
/// <remarks>
/// <para>
/// The result depends only on the values it is given, so the incremental pipeline can cache it. Everything is sorted ordinally
/// before it is used, because the order in which the compiler hands over syntax trees and additional files is not specified
/// and the generated source must be byte-identical from one build to the next. Methods are ordered by what they are (type, resource
/// key, name, parameter types with their `in` and `ref readonly` modifiers) and never by where they are written, and the models carry no position, so moving a method does not
/// change what is emitted.
/// </para>
/// </remarks>
internal static class GenerationPlanner
{
	/// <summary>
	/// Plans the generated code of a compilation.
	/// </summary>
	/// <param name="methodSpecs">Every logging method; a method whose attribute sets no message is pending.</param>
	/// <param name="files">The <c>.resx</c> files whose name ends in a culture or in something shaped like one; already read.</param>
	/// <param name="neutralFiles">The <c>.resx</c> files without a culture; empty unless a method is pending, because they are only read to find the message of a pending method.</param>
	/// <param name="cancellationToken">A token that cancels the work between two methods or classes.</param>
	/// <returns>The classes to emit and the diagnostics to report.</returns>
	public static GenerationPlan Plan(IReadOnlyList<LogMethodSpec> methodSpecs, IReadOnlyList<TranslationFileSpec> files, IReadOnlyList<TranslationFileSpec> neutralFiles, CancellationToken cancellationToken = default)
	{
		List<DiagnosticInfo> diagnostics = [];

		// Only an entry whose key is the resource key of a method means anything; the rest of a .resx file is somebody else's text.
		HashSet<string> methodKeys = new(methodSpecs.Select(method => method.ResourceKey), StringComparer.Ordinal);

		ReportUnverifiedCultures(files, methodKeys, diagnostics);

		List<LogMethodSpec> methods = [.. BindPendingMessages(methodSpecs, neutralFiles, diagnostics)
			.OrderBy(method => method.Container.MetadataKey, StringComparer.Ordinal)
			.ThenBy(method => method.ResourceKey, StringComparer.Ordinal)
			.ThenBy(method => method.Name, StringComparer.Ordinal)
			.ThenBy(method => string.Join(",", method.Parameters.Select(parameter => parameter.Qualifier + parameter.Type)), StringComparer.Ordinal)];

		Dictionary<string, Dictionary<string, TranslationEntry>> entriesByCulture = ReadCultures(files, methodKeys, diagnostics);

		Dictionary<string, LogMethodSpec> methodsByKey = [];
		HashSet<string> ambiguousKeys = new(StringComparer.Ordinal);

		foreach (LogMethodSpec method in methods)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (methodsByKey.TryGetValue(method.ResourceKey, out LogMethodSpec? first))
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.DuplicateResourceKey, method.Location, method.ResourceKey, first.Name, method.Name));
				ambiguousKeys.Add(method.ResourceKey);
			}
			else
			{
				methodsByKey[method.ResourceKey] = method;
			}
		}

		Dictionary<(string Culture, string Key), TemplateVariant> translations = ValidateTranslations(entriesByCulture, methodsByKey, ambiguousKeys, diagnostics);

		List<LogClassModel> classes = [];

		foreach (IGrouping<string, LogMethodSpec> group in methods.GroupBy(method => method.Container.MetadataKey, StringComparer.Ordinal))
		{
			cancellationToken.ThrowIfCancellationRequested();
			classes.Add(BuildClass([.. group], translations, ambiguousKeys, diagnostics));
		}

		return new GenerationPlan(new EquatableArray<LogClassModel>(MakeHintNamesUnique(classes)), new EquatableArray<DiagnosticInfo>(diagnostics));
	}

	/// <summary>
	/// Makes the file names unique. The compiler compares them without regard to case, and C# does not: <c>Log</c> and <c>LOG</c> are two
	/// types, and the second file added under a name that only differs in case makes the whole generator fail. The classes arrive sorted by
	/// their metadata name, so the name each one gets does not depend on the order the compiler handed the files over in.
	/// </summary>
	private static List<LogClassModel> MakeHintNamesUnique(List<LogClassModel> classes)
	{
		HashSet<string> taken = new(StringComparer.OrdinalIgnoreCase);
		List<LogClassModel> named = [];

		foreach (LogClassModel model in classes)
		{
			string hintName = model.HintName;

			// A counter cannot clash with the name of another type: no identifier is made of digits only.
			for (int number = 1; !taken.Add(hintName); number++)
			{
				hintName = model.Container.MetadataKey + "." + number.ToString(CultureInfo.InvariantCulture) + ".LocalizedLog.g.cs";
			}

			named.Add(model with { HintName = hintName });
		}

		return named;
	}

	/// <summary>
	/// Gives every pending method the message it has in a <c>.resx</c> file without a culture, and drops the ones that have none.
	/// </summary>
	private static List<LogMethodSpec> BindPendingMessages(IReadOnlyList<LogMethodSpec> methodSpecs, IReadOnlyList<TranslationFileSpec> neutralFiles, List<DiagnosticInfo> diagnostics)
	{
		List<LogMethodSpec> bound = [];
		Dictionary<string, TranslationEntry>? neutralEntries = null;

		// A duplicate neutral entry only matters for the method that reads it, so it is reported whether or not other methods are pending.
		HashSet<string> pendingKeys = new(methodSpecs.Where(method => method.MessagePending).Select(method => method.ResourceKey), StringComparer.Ordinal);

		foreach (LogMethodSpec method in methodSpecs.OrderBy(method => method.Container.MetadataKey, StringComparer.Ordinal).ThenBy(method => method.Name, StringComparer.Ordinal))
		{
			if (!method.MessagePending)
			{
				bound.Add(method);
				continue;
			}

			neutralEntries ??= ReadNeutralEntries(neutralFiles, pendingKeys, diagnostics);

			if (!neutralEntries.TryGetValue(method.ResourceKey, out TranslationEntry? entry))
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.MissingMessage, method.Location, method.Name, method.ResourceKey));
				continue;
			}

			string fileName = CultureNames.GetFileName(entry.Location?.FilePath ?? string.Empty);

			if (entry.Template is not MessageTemplate template)
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.MalformedTranslationTemplate, entry.Location, fileName, entry.Key, entry.TemplateError!));
				continue;
			}

			List<LogParameterSpec> parameters = [.. method.Parameters];

			if (!TemplateBinder.ClassifySpecialParameters(method.Name, template, entry.Value, parameters, method.Location, diagnostics, out parameters)
				|| !TemplateBinder.CheckPlaceholders(method.Name, template, entry.Value, parameters, entry.Location ?? method.Location, method.Location, diagnostics))
			{
				continue;
			}

			bound.Add(method with { Message = entry.Value, MessagePending = false, Template = template, Parameters = new EquatableArray<LogParameterSpec>(parameters) });
		}

		return bound;
	}

	/// <summary>
	/// Collects the entries of the files without a culture that are the messages of pending methods.
	/// </summary>
	private static Dictionary<string, TranslationEntry> ReadNeutralEntries(IReadOnlyList<TranslationFileSpec> files, HashSet<string> pendingKeys, List<DiagnosticInfo> diagnostics)
	{
		Dictionary<string, TranslationEntry> result = new(StringComparer.Ordinal);

		foreach (TranslationFileSpec file in files.OrderBy(file => file.Path, StringComparer.Ordinal))
		{
			if (file.Error is not null)
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.InvalidResx, new LocationInfo(file.Path, default, default), CultureNames.GetFileName(file.Path), file.Error));
				continue;
			}

			foreach (TranslationEntry entry in file.Entries.Where(entry => pendingKeys.Contains(entry.Key)))
			{
				if (result.ContainsKey(entry.Key))
				{
					diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.DuplicateKeyInCulture, entry.Location, CultureNames.GetFileName(file.Path), "(neutral)", entry.Key));
				}
				else
				{
					result[entry.Key] = entry;
				}
			}
		}

		return result;
	}

	/// <summary>
	/// Warns once when the host knows no cultures and a file whose culture could only be checked for its shape holds the message of a method.
	/// </summary>
	private static void ReportUnverifiedCultures(IReadOnlyList<TranslationFileSpec> files, HashSet<string> methodKeys, List<DiagnosticInfo> diagnostics)
	{
		TranslationFileSpec? first = files
			.Where(file => file.CultureUnverified && file.Entries.Any(entry => methodKeys.Contains(entry.Key)))
			.OrderBy(file => file.Path, StringComparer.Ordinal)
			.FirstOrDefault();

		if (first is not null)
		{
			diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.CultureDataUnavailable, new LocationInfo(first.Path, default, default), CultureNames.GetFileName(first.Path)));
		}
	}

	private static Dictionary<string, Dictionary<string, TranslationEntry>> ReadCultures(IReadOnlyList<TranslationFileSpec> files, HashSet<string> methodKeys, List<DiagnosticInfo> diagnostics)
	{
		Dictionary<string, Dictionary<string, TranslationEntry>> result = new(StringComparer.Ordinal);

		foreach (TranslationFileSpec file in files.OrderBy(file => file.Path, StringComparer.Ordinal))
		{
			LocationInfo fileLocation = new(file.Path, default, default);

			if (file.Culture is null)
			{
				// A name that ends in something shaped like a culture but is not one: the message may have been meant as a translation.
				if (file.InvalidCulture is not null)
				{
					foreach (TranslationEntry entry in file.Entries.Where(entry => methodKeys.Contains(entry.Key)))
					{
						diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.MisspelledCultureInFileName, entry.Location ?? fileLocation, CultureNames.GetFileName(file.Path), entry.Key, file.InvalidCulture));
					}
				}

				continue;
			}

			if (file.Error is not null)
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.InvalidResx, fileLocation, CultureNames.GetFileName(file.Path), file.Error));
				continue;
			}

			if (!result.TryGetValue(file.Culture, out Dictionary<string, TranslationEntry>? entries))
			{
				entries = new Dictionary<string, TranslationEntry>(StringComparer.Ordinal);
				result[file.Culture] = entries;
			}

			foreach (TranslationEntry entry in file.Entries.Where(entry => methodKeys.Contains(entry.Key)))
			{
				if (entries.ContainsKey(entry.Key))
				{
					diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.DuplicateKeyInCulture, entry.Location, CultureNames.GetFileName(file.Path), file.Culture, entry.Key));
				}
				else
				{
					entries[entry.Key] = entry;
				}
			}
		}

		return result;
	}

	private static Dictionary<(string Culture, string Key), TemplateVariant> ValidateTranslations(
		Dictionary<string, Dictionary<string, TranslationEntry>> entriesByCulture,
		Dictionary<string, LogMethodSpec> methodsByKey,
		HashSet<string> ambiguousKeys,
		List<DiagnosticInfo> diagnostics)
	{
		Dictionary<(string Culture, string Key), TemplateVariant> valid = [];

		foreach (string culture in entriesByCulture.Keys.OrderBy(name => name, StringComparer.Ordinal))
		{
			foreach (TranslationEntry entry in entriesByCulture[culture].Values.OrderBy(entry => entry.Key, StringComparer.Ordinal))
			{
				string fileName = CultureNames.GetFileName(entry.Location?.FilePath ?? string.Empty);

				// The key of a method that was dropped (it has no message): nothing to translate.
				if (!methodsByKey.TryGetValue(entry.Key, out LogMethodSpec? method))
				{
					continue;
				}

				if (ambiguousKeys.Contains(entry.Key))
				{
					continue;
				}

				if (entry.Template is not MessageTemplate template)
				{
					diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.MalformedTranslationTemplate, entry.Location, fileName, entry.Key, entry.TemplateError!));
					continue;
				}

				if (CheckPlaceholders(method, template, entry, fileName, diagnostics))
				{
					valid[(culture, entry.Key)] = new TemplateVariant(template, template.ToOriginalFormat(NameSpelling(method)));
				}
			}
		}

		return valid;
	}

	private static bool CheckPlaceholders(LogMethodSpec method, MessageTemplate translation, TranslationEntry entry, string fileName, List<DiagnosticInfo> diagnostics)
	{
		HashSet<string> neutralNames = new(method.Template.Holes.Select(hole => hole.Name), StringComparer.OrdinalIgnoreCase);
		HashSet<string> translatedNames = new(translation.Holes.Select(hole => hole.Name), StringComparer.OrdinalIgnoreCase);
		bool valid = true;

		foreach (string name in translation.Holes.Select(hole => hole.Name).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			if (!neutralNames.Contains(name))
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.TranslationPlaceholderNotInNeutral, entry.Location, fileName, entry.Key, name));
				valid = false;
			}
		}

		if (valid)
		{
			foreach (string name in method.Template.Holes.Select(hole => hole.Name).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (!translatedNames.Contains(name))
				{
					diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.TranslationOmitsPlaceholder, entry.Location, fileName, entry.Key, name));
				}
			}
		}

		return valid;
	}

	/// <summary>
	/// Maps a placeholder name, in whatever casing a translation spelled it, to the spelling the neutral message uses, which is
	/// also the name of the structured property.
	/// </summary>
	private static Func<string, string> NameSpelling(LogMethodSpec method)
	{
		Dictionary<string, string> spellings = new(StringComparer.OrdinalIgnoreCase);

		foreach (TemplateHole hole in method.Template.Holes)
		{
			if (!spellings.ContainsKey(hole.Name))
			{
				spellings[hole.Name] = hole.Name;
			}
		}

		return name => spellings.TryGetValue(name, out string? spelling) ? spelling : name;
	}

	private static LogClassModel BuildClass(
		List<LogMethodSpec> methods,
		Dictionary<(string Culture, string Key), TemplateVariant> translations,
		HashSet<string> ambiguousKeys,
		List<DiagnosticInfo> diagnostics)
	{
		ContainerSpec container = methods[0].Container;

		List<string> cultures = [.. translations.Keys
			.Where(entry => methods.Any(method => method.ResourceKey == entry.Key && !ambiguousKeys.Contains(method.ResourceKey)))
			.Select(entry => entry.Culture)
			.Distinct(StringComparer.Ordinal)
			.OrderBy(name => name, StringComparer.Ordinal)];

		List<LogMethodModel> models = [];
		Dictionary<string, int> nameCounts = new(StringComparer.Ordinal);
		HashSet<string> usedNames = new(StringComparer.Ordinal);

		foreach (LogMethodSpec method in methods)
		{
			TemplateVariant neutral = new(method.Template, method.Message);
			List<TemplateVariant> variants = [neutral];

			foreach (string culture in cultures)
			{
				variants.Add(Resolve(method, culture, translations, ambiguousKeys) ?? neutral);
			}

			nameCounts.TryGetValue(method.Name, out int seen);

			string uniqueName = seen == 0 ? method.Name : method.Name + seen.ToString(CultureInfo.InvariantCulture);

			// An overload's numbered name ("Hello1") may be the name of another method; keep counting until it is free.
			while (!usedNames.Add(uniqueName))
			{
				seen++;
				uniqueName = method.Name + seen.ToString(CultureInfo.InvariantCulture);
			}

			nameCounts[method.Name] = seen + 1;

			// Where the method, its attribute and its parameters are written is not part of what is emitted: dropping it from the model keeps an
			// edit above the method from emitting the same text again. Diagnostics, which do need the positions, are built from the specs.
			models.Add(new LogMethodModel(method.WithoutLocations(), uniqueName, new EquatableArray<TemplateVariant>(variants)));
		}

		ReportDuplicateEvents(container, methods, diagnostics);

		return new LogClassModel(container, new EquatableArray<string>(cultures), new EquatableArray<LogMethodModel>(models), LogClassEmitter.GetHintName(container));
	}

	/// <summary>
	/// Finds the translation of a method for a culture: its own, else the nearest ancestor culture's, else none.
	/// </summary>
	private static TemplateVariant? Resolve(LogMethodSpec method, string culture, Dictionary<(string Culture, string Key), TemplateVariant> translations, HashSet<string> ambiguousKeys)
	{
		if (ambiguousKeys.Contains(method.ResourceKey))
		{
			return null;
		}

		for (string? current = culture; current is not null; current = CultureNames.Parent(current))
		{
			if (translations.TryGetValue((current, method.ResourceKey), out TemplateVariant? variant))
			{
				return variant;
			}
		}

		return null;
	}

	private static void ReportDuplicateEvents(ContainerSpec container, List<LogMethodSpec> methods, List<DiagnosticInfo> diagnostics)
	{
		HashSet<int> ids = [];
		HashSet<string> names = new(StringComparer.Ordinal);

		foreach (LogMethodSpec method in methods)
		{
			if (method.EventIdIsExplicit && !ids.Add(method.EventId))
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.DuplicateEventId, method.Location, container.DisplayName, method.EventId.ToString(CultureInfo.InvariantCulture)));
			}

			if (method.EventName is not null && !names.Add(method.EventName))
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.DuplicateEventName, method.Location, container.DisplayName, method.EventName));
			}
		}
	}
}
