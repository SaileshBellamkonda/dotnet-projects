// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Binds a message template to the parameters of a logging method: decides which parameters the template names, and reports the
/// placeholders and arguments that do not fit.
/// </summary>
/// <remarks>
/// The neutral message of a method is either the text of its attribute, bound by <see cref="LogMethodParser"/>, or the entry for its
/// resource key in a <c>.resx</c> file without a culture, bound by <see cref="GenerationPlanner"/> once it has read that file.
/// Both go through here so they get the same checks. Each diagnostic is reported where the thing that is wrong is written: a problem
/// of the template at the template (the attribute, or the entry of the resource file), a problem of a parameter at the parameter.
/// </remarks>
internal static class TemplateBinder
{
	private static readonly string[] _levelQualifiers = ["INFORMATION:", "INFO:", "WARNING:", "WARN:", "ERROR:", "ERR:", "CRITICAL:", "FATAL:", "DEBUG:", "TRACE:"];

	/// <summary>
	/// Reports special parameters the template names. The culture and the redactor provider cannot be template arguments (an error). The
	/// logger, the log level and the exception can, and the framework's generator accepts it with a warning, so a method moved over keeps
	/// compiling: they are turned into ordinary arguments, rendered in the message, and keep their other role, which the caller has already
	/// read before this runs.
	/// </summary>
	public static bool ClassifySpecialParameters(string methodName, MessageTemplate template, string message, List<LogParameterSpec> parameters, LocationInfo? methodLocation, List<DiagnosticInfo> diagnostics, out List<LogParameterSpec> updated)
	{
		updated = parameters;

		if (message.Length == 0)
		{
			return true;
		}

		bool ok = true;
		List<LogParameterSpec> result = [];

		foreach (LogParameterSpec parameter in parameters)
		{
			if (parameter.Kind == ParameterKind.Template || !template.Holes.Any(hole => Matches(hole, parameter)))
			{
				result.Add(parameter);
			}
			else if (parameter.Kind is ParameterKind.Exception or ParameterKind.Logger or ParameterKind.LogLevel)
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.SpecialParameterAlsoRendered, parameter.Location ?? methodLocation, methodName, parameter.Name, DescribeKind(parameter.Kind)));
				result.Add(parameter with { Kind = ParameterKind.Template });
			}
			else
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.SpecialParameterInTemplate, parameter.Location ?? methodLocation, methodName, parameter.Name, DescribeKind(parameter.Kind)));
				ok = false;
				result.Add(parameter);
			}
		}

		updated = result;

		return ok;
	}

	/// <summary>
	/// Checks that every placeholder has an argument, warns about arguments no placeholder uses, and about a message that starts with a
	/// level word or names a parameter whose value would render as its type name. templateLocation is where the
	/// template is written (the attribute, or the entry of the resource file) and methodLocation the method, for what
	/// has no better place.
	/// </summary>
	public static bool CheckPlaceholders(string methodName, MessageTemplate template, string message, List<LogParameterSpec> parameters, LocationInfo? templateLocation, LocationInfo? methodLocation, List<DiagnosticInfo> diagnostics)
	{
		if (message.Length == 0)
		{
			return true;
		}

		bool ok = true;
		LocationInfo? templateSite = templateLocation ?? methodLocation;

		string? qualifier = _levelQualifiers.FirstOrDefault(candidate => message.StartsWith(candidate, StringComparison.OrdinalIgnoreCase));

		if (qualifier is not null)
		{
			diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.RedundantLevelQualifier, templateSite, methodName, message.Substring(0, qualifier.Length)));
		}

		foreach (string name in template.Holes.Select(hole => hole.Name).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			if (!parameters.Any(parameter => Matches(name, parameter)))
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.PlaceholderWithoutArgument, templateSite, methodName, name));
				ok = false;
			}
		}

		foreach (LogParameterSpec argument in parameters.Where(parameter => parameter.Kind == ParameterKind.Template))
		{
			if (!template.Holes.Any(hole => Matches(hole, argument)))
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.ArgumentWithoutPlaceholder, argument.Location ?? methodLocation, methodName, argument.Name));
				continue;
			}

			if (argument.Classification is not null && template.Holes.Any(hole => Matches(hole, argument) && hole.Format is not null))
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.FormatOnClassifiedPlaceholder, templateSite, methodName, argument.Name));
			}

			if (argument.LacksToString && argument.Classification is null)
			{
				diagnostics.Add(DiagnosticInfo.Create(DiagnosticDescriptors.NoUsefulToString, argument.Location ?? methodLocation, methodName, argument.Name, argument.Type));
			}
		}

		return ok;
	}

	public static bool Matches(TemplateHole hole, LogParameterSpec parameter) => Matches(hole.Name, parameter);

	public static bool Matches(string holeName, LogParameterSpec parameter)
		=> string.Equals(holeName, parameter.Name, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(holeName, parameter.CodeName.TrimStart('@'), StringComparison.OrdinalIgnoreCase);

	public static string DescribeKind(ParameterKind kind) => kind switch
	{
		ParameterKind.Logger => "logger",
		ParameterKind.LogLevel => "log level",
		ParameterKind.Culture => "culture",
		ParameterKind.RedactorProvider => "redactor provider",
		ParameterKind.Exception => "exception",
		_ => "template",
	};
}
