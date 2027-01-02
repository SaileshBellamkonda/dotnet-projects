// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Build.Evaluation;
using Microsoft.Build.Execution;

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// What an evaluation says about a project whose public API may be compared.
/// </summary>
internal sealed record LibraryFacts(bool IsLibrary, IReadOnlyList<string> Frameworks, string? Error = null)
{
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

			bool library = instance.GetPropertyValue("OutputType") is "" or "Library"
				&& !instance.GetPropertyValue("IsTestProject").Equals("true", StringComparison.OrdinalIgnoreCase);
			return new LibraryFacts(library, frameworks.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return new LibraryFacts(false, [], SecretRedactor.Redact(exception.Message));
		}
	}
}
