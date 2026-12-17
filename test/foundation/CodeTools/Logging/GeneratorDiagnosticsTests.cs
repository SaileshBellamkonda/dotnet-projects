// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of every diagnostic of the generator: each one is reported for the source that deserves it, not reported for the
/// closest source that does not, carries the severity of its descriptor and points at the right file; and the descriptors
/// agree with <c>AnalyzerReleases.Unshipped.md</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class GeneratorDiagnosticsTests
{
	private const string SOURCE_PATH = "/src/File0.cs";
	private const string RESX_PATH = "/src/LogMessages.de.resx";
	private const string NEUTRAL_PATH = "/src/Texts.resx";
	private const string PENDING_ATTR = "[LocalizedLoggerMessage(LogLevel.Information)]";
	private const string CULTURE_DATA_UNAVAILABLE = "GBLOG029";
	private const string ATTR = "[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]";
	private const string OWN_ATTRIBUTE_WITHOUT_LOGGING = """
		using System;

		namespace GoldBull.Logging
		{
			[AttributeUsage(AttributeTargets.Method)]
			public sealed class LocalizedLoggerMessageAttribute : Attribute
			{
				public LocalizedLoggerMessageAttribute(string message) { }
			}
		}

		public static partial class Log
		{
			[GoldBull.Logging.LocalizedLoggerMessage("Hello.")]
			public static partial void Hello();
		}
		""";
	private const string RELEASES_FILE = "src/foundation/CodeTools/AnalyzerReleases.Unshipped.md";

	private const string MINIMAL_CORE_LIBRARY = """
		namespace System
		{
			public class Object { }
			public abstract class ValueType { }
			public struct Void { }
			public struct Int32 { }
			public struct Boolean { }
			public class String { }
			public abstract class Enum : ValueType { }
			public abstract class Attribute { }
			public class Exception { }
			public class Type { }
			public class Array { }
			public struct Nullable<T> where T : struct { }
			public abstract class Delegate { }
			public abstract class MulticastDelegate : Delegate { }
		}

		namespace System.Globalization
		{
			public class CultureInfo { }
		}

		namespace System.Collections
		{
			public interface IEnumerable { }
		}

		namespace Microsoft.Extensions.Logging
		{
			public interface ILogger { }

			public enum LogLevel { Information = 2 }
		}

		namespace GoldBull.Logging
		{
			public sealed class LocalizedLoggerMessageAttribute : System.Attribute
			{
				public LocalizedLoggerMessageAttribute(Microsoft.Extensions.Logging.LogLevel level, string message) { }
			}
		}

		public static partial class Log
		{
			[GoldBull.Logging.LocalizedLoggerMessage(Microsoft.Extensions.Logging.LogLevel.Information, "Hello.")]
			public static partial void Hello(Microsoft.Extensions.Logging.ILogger logger);
		}
		""";

	private static readonly Lazy<Dictionary<string, DiagnosticCase>> _cases = new(BuildCases);

	/// <summary>
	/// Gets the id of every diagnostic the harness can provoke, as theory data. GBLOG029 is left out: it is reported only by a
	/// host that knows no cultures, and the harness runs on the real host, so the planner is tested directly instead.
	/// </summary>
	public static TheoryData<string> AllIds => ToTheoryData(Descriptors().Select(descriptor => descriptor.Id).Where(id => id != CULTURE_DATA_UNAVAILABLE));

	/// <summary>
	/// Gets the ids of the diagnostics that are warnings and that the harness can provoke.
	/// </summary>
	public static TheoryData<string> WarningIds => ToTheoryData(Descriptors().Where(descriptor => descriptor.DefaultSeverity == DiagnosticSeverity.Warning && descriptor.Id != CULTURE_DATA_UNAVAILABLE).Select(descriptor => descriptor.Id));

	/// <summary>
	/// Gets the ids of the errors after which the generator does not write the method.
	/// </summary>
	public static TheoryData<string> MethodRejectingIds => ToTheoryData(
		"GBLOG001", "GBLOG002", "GBLOG003", "GBLOG004", "GBLOG005", "GBLOG006", "GBLOG007", "GBLOG008", "GBLOG009", "GBLOG010", "GBLOG011",
		"GBLOG012", "GBLOG013", "GBLOG015", "GBLOG019", "GBLOG028", "GBLOG030", "GBLOG031", "GBLOG032", "GBLOG033");

	#region One table for every diagnostic

	/// <summary>
	/// The diagnostic is reported for the source that deserves it, with the descriptor's severity and a location in the right
	/// file, and is not reported for the nearest source that does not deserve it.
	/// </summary>
	[Theory]
	[MemberData(nameof(AllIds))]
	public void Report_PositiveAndNearMissSources_ReportOnlyThePositive(string id)
	{
		// Arrange
		DiagnosticCase diagnosticCase = Case(id);
		DiagnosticDescriptor descriptor = Descriptors().Single(candidate => candidate.Id == id);

		// Act
		List<GeneratorRun> positives = [.. diagnosticCase.Positives.Select(scenario => scenario.Run())];
		GeneratorRun nearMiss = diagnosticCase.NearMiss.Run();

		// Assert
		List<string> failures = [];

		for (int index = 0; index < positives.Count; index++)
		{
			GeneratorRun positive = positives[index];
			string where = id + " positive #" + index.ToString(CultureInfo.InvariantCulture) + " (reported " + string.Join(",", positive.GeneratorDiagnosticIds) + ")";
			Diagnostic? diagnostic = positive.GeneratorDiagnostics.FirstOrDefault(candidate => candidate.Id == id);

			if (diagnostic is null)
			{
				failures.Add(where + " does not report the diagnostic");
				continue;
			}

			if (diagnostic.Severity != descriptor.DefaultSeverity)
			{
				failures.Add(where + " reports severity " + diagnostic.Severity);
			}

			failures.AddRange(LocationProblems(diagnostic, positive, diagnosticCase, diagnosticCase.Positives[index]).Select(problem => where + " " + problem));
		}

		if (nearMiss.GeneratorDiagnosticIds.Any(reported => reported == id))
		{
			failures.Add(id + " near miss reports the diagnostic (" + string.Join(",", nearMiss.GeneratorDiagnosticIds) + ")");
		}

		Assert.Empty(failures);
	}

	/// <summary>
	/// The table has a row for every diagnostic in the release file but GBLOG029, which is tested through the planner, and for
	/// nothing else.
	/// </summary>
	[Fact]
	public void Table_CoversEveryDiagnosticOfTheReleaseFile()
	{
		// Arrange
		List<string> releaseIds = [.. ReadReleaseRows().Select(row => row.Id).Where(id => id != CULTURE_DATA_UNAVAILABLE)];

		// Act
		List<string> covered = [.. _cases.Value.Keys.OrderBy(id => id, StringComparer.Ordinal)];

		// Assert
		Assert.Equal(releaseIds.OrderBy(id => id, StringComparer.Ordinal), covered);
	}

	/// <summary>
	/// Asks for a diagnostic that has no row in the table, which is an error of the test and not a silent pass.
	/// </summary>
	[Fact]
	public void Case_UnknownId_Throws()
	{
		// Arrange & Act
		Exception? thrown = Record.Exception(() => Case("GBLOG999"));

		// Assert
		Assert.IsType<KeyNotFoundException>(thrown);
	}

	#endregion

	private sealed record ReleaseRow(string Id, string Category, string Severity, string Notes);

	private sealed record Scenario(
		IReadOnlyList<(string Path, string Text)> Sources,
		IReadOnlyList<(string Path, string Text)> Files,
		Func<string, bool>? IncludeReference = null,
		LanguageVersion LanguageVersion = LanguageVersion.Latest)
	{
		public GeneratorRun Run() => GeneratorHarness.RunFiles(Sources, Files, IncludeReference, LanguageVersion);
	}

	private sealed record DiagnosticCase(string Id, IReadOnlyList<Scenario> Positives, Scenario NearMiss, bool InTranslationFile);
}
