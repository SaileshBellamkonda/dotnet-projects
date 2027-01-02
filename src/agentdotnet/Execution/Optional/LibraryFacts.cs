// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Diagnostics;

using Microsoft.Build.Evaluation;
using Microsoft.Build.Execution;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// What an evaluation says about a project whose public API may be compared.
/// </summary>
internal sealed record LibraryFacts(bool IsLibrary, IReadOnlyList<string> Frameworks, string? Error = null)
{
	// A baseline is not restored, so what these packages set is missing there; the reference itself tells.
	private static readonly string[] _testPackages =
	[
		"Microsoft.NET.Test.Sdk", "MSTest", "TUnit", "xunit.v3", "xunit.v3.mtp-off", "xunit.v3.mtp-v1", "xunit.v3.mtp-v2",
	];

	public static LibraryFacts Read(string project)
	{
		try
		{
			using ProjectCollection collection = new();
			ProjectInstance instance = new(project, null, null, collection);
			string frameworks = instance.GetPropertyValue("TargetFrameworks");
			if (frameworks.Length == 0)
			{
				frameworks = instance.GetPropertyValue("TargetFramework");
			}

			string declared = instance.GetPropertyValue("IsTestProject");
			bool test = declared.Equals("true", StringComparison.OrdinalIgnoreCase)
				|| (!declared.Equals("false", StringComparison.OrdinalIgnoreCase)
					&& instance.GetItems("PackageReference").Any(static item => _testPackages.Contains(item.EvaluatedInclude, StringComparer.OrdinalIgnoreCase)));
			bool library = !test && instance.GetPropertyValue("OutputType") is "" or "Library";
			return new LibraryFacts(library, frameworks.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return new LibraryFacts(false, [], SecretRedactor.Redact(exception.Message));
		}
	}
}
