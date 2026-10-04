// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.RegularExpressions;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests that pin the text the generator writes. Most tests look at one property of the output; these keep a whole file per scenario in
/// <c>Baselines/</c>, so a change to the emitter shows up as a diff of the generated code that a reviewer can read.
/// </summary>
/// <remarks>
/// To accept a change on purpose, run the tests with the environment variable <c>GOLDBULL_UPDATE_BASELINES=1</c>: the files in the source
/// folder are rewritten and nothing is compared; build again, and the next run compares against them. The text is compared with <c>\n</c> line endings and the version of the
/// generator replaced by <c>%VERSION%</c>, so a checkout with other line endings or another build number still matches.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class BaselineTests
{
	private const string UPDATE_VARIABLE = "GOLDBULL_UPDATE_BASELINES";
	private const string FOLDER = "Baselines";
	private const string PROJECT_FILE = "CodeTools.Tests.csproj";

	private static readonly Dictionary<string, (string Source, (string Path, string Text)[] Translations)> _scenarios = new(StringComparer.Ordinal)
	{
		["StaticWithPlaceholders"] = (LogSource.StaticClass("""
			[LocalizedLoggerMessage(1, LogLevel.Information, "Order {OrderId} costs {Amount:N2} on {Date:d}.", EventName = "OrderPlaced")]
			public static partial void OrderPlaced(ILogger logger, int orderId, decimal amount, DateTime date);

			[LocalizedLoggerMessage(LogLevel.Error, "Operation {Operation} failed.")]
			public static partial void OperationFailed(ILogger logger, string operation, Exception exception);
			"""), []),

		["PlainMessage"] = (LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Started.")]
			public static partial void Started(ILogger? logger);
			"""), []),

		["Translated"] = (LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Price {Price:C} for {Count} items.")]
			public static partial void Price(ILogger logger, decimal price, int count);
			"""), [("/src/LogMessages.de.resx", ResxText.Create(("Log.Price", "Preis {Price:C} für {Count} Stück."))), ("/src/LogMessages.de-AT.resx", ResxText.Create(("Log.Price", "Preis {Price:C} für {Count} Stk.")))]),

		["Classified"] = (LogSource.WithClassification("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Call {Phone} or {Other}, user {User}.")]
				public static partial void Call(ILogger logger, [Secret] string phone, [Secret] string? other, [Labelled("user", Sensitivity.High)] int user, IRedactorProvider? redactors);
			}
			"""), []),

		["InstanceWithFieldLogger"] = (LogSource.ServiceClass("""
			[LocalizedLoggerMessage("Dynamic {Value} with culture.")]
			public partial void Write(LogLevel level, int value, CultureInfo culture);

			/// <summary>Documented by hand.</summary>
			[LocalizedLoggerMessage(LogLevel.Debug, "Skipped {Id}.", SkipEnabledCheck = true)]
			public partial void Skip(int id);
			"""), []),

		["NestedGeneric"] = (LogSource.Wrap("""
			namespace Company.Product
			{
				internal static partial class Outer
				{
					internal static partial class Inner<T>
					{
						[LocalizedLoggerMessage(LogLevel.Information, "Nested {Value}, tags {Tags}, count {Count}.")]
						public static partial void Write(ILogger logger, T value, IEnumerable<string>? tags, int? count);
					}
				}
			}
			"""), []),
	};

	/// <summary>
	/// Gets the names of the scenarios; each has a file of the same name in the <c>Baselines</c> folder.
	/// </summary>
	public static TheoryData<string> Scenarios => [.. _scenarios.Keys.OrderBy(name => name, StringComparer.Ordinal)];

	/// <summary>
	/// What the generator writes for a scenario is what its baseline file holds.
	/// </summary>
	/// <param name="name">The scenario.</param>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public void Generate_Scenario_MatchesItsBaseline(string name)
	{
		// Arrange
		(string source, (string Path, string Text)[] translations) = _scenarios[name];

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, translations);
		string actual = Describe(run);

		// Assert
		RunAssert.Clean(run);

		if (Environment.GetEnvironmentVariable(UPDATE_VARIABLE) == "1")
		{
			File.WriteAllText(Path.Combine(SourceFolder(), name + ".txt"), actual, new UTF8Encoding(false));

			return;
		}

		string baseline = Path.Combine(AppContext.BaseDirectory, FOLDER, name + ".txt");
		Assert.True(File.Exists(baseline), "No baseline for " + name + ". Run the tests with " + UPDATE_VARIABLE + "=1 to write it, and review the file.");
		Assert.Equal(Normalize(File.ReadAllText(baseline)), actual);
	}

	/// <summary>
	/// Every baseline file belongs to a scenario, so a renamed or removed scenario does not leave a stale file behind.
	/// </summary>
	[Fact]
	public void Baselines_EveryFile_BelongsToAScenario()
	{
		// Arrange
		string folder = Path.Combine(AppContext.BaseDirectory, FOLDER);

		// Act
		List<string> files = [.. Directory.EnumerateFiles(folder, "*.txt").Select(file => Path.GetFileNameWithoutExtension(file)).OrderBy(name => name, StringComparer.Ordinal)];

		// Assert
		Assert.Equal([.. _scenarios.Keys.OrderBy(name => name, StringComparer.Ordinal)], files);
	}

	[GeneratedRegex("""GeneratedCodeAttribute\("GoldBull\.CodeTools", "[^"]*"\)""")]
	private static partial Regex GeneratedCodeVersion();

	private static string Describe(GeneratorRun run)
	{
		StringBuilder builder = new();

		foreach (KeyValuePair<string, string> file in run.GeneratedSources.OrderBy(pair => pair.Key, StringComparer.Ordinal))
		{
			builder.Append("// ===== ").Append(file.Key).Append(" =====\n").Append(file.Value);

			if (!file.Value.EndsWith('\n'))
			{
				builder.Append('\n');
			}
		}

		return Normalize(builder.ToString());
	}

	private static string Normalize(string text)
		=> GeneratedCodeVersion().Replace(text.Replace("\r\n", "\n", StringComparison.Ordinal), "GeneratedCodeAttribute(\"GoldBull.CodeTools\", \"%VERSION%\")");

	/// <summary>
	/// Finds the <c>Baselines</c> folder of the source tree, which is where an update writes: the tests run from a build output folder
	/// below the folder of the project file.
	/// </summary>
	private static string SourceFolder()
	{
		DirectoryInfo? folder = new(AppContext.BaseDirectory);

		while (folder is not null && !File.Exists(Path.Combine(folder.FullName, PROJECT_FILE)))
		{
			folder = folder.Parent;
		}

		Assert.NotNull(folder);

		return Directory.CreateDirectory(Path.Combine(folder.FullName, FOLDER)).FullName;
	}
}
