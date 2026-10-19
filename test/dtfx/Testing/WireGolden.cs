// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit;

namespace GoldBull.DTFx.Testing;

/// <summary>
/// Compares the JSON an activity DTO is stored as in the orchestration history with a committed golden file, so that renaming a property, changing its type or dropping it fails a test
/// instead of corrupting the replay of a running orchestration.
/// </summary>
/// <remarks>
/// <para>
/// The DTO is serialized with <see cref="TypelessJsonDataConverter"/>, the converter the activity runner writes the history with. The result and the golden file are compared as JSON
/// documents, so line endings and indentation do not matter; property names, value types, nesting and array order do.
/// </para>
/// <para>
/// A test project keeps its golden files in a <c>Goldens</c> folder copied to the output directory (<c>&lt;None Include="Goldens\**" CopyToOutputDirectory="PreserveNewest" /&gt;</c>).
/// To create or update a golden file deliberately, run the test once with the environment variable <c>DTFX_GOLDEN_RECORD_DIR</c> set to the source <c>Goldens</c> folder:
/// the actual JSON is then written there instead of being compared, and the test ends as skipped, so a recording run can never pass one. A changed golden file is a wire-format change and
/// needs a new DTO version.
/// </para>
/// </remarks>
public static class WireGolden
{
	/// <summary>The environment variable that switches the check into recording mode and names the folder the golden files are written to.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
	public const string RECORD_DIRECTORY_VARIABLE = "DTFX_GOLDEN_RECORD_DIR";

	private const string GOLDEN_FOLDER = "Goldens";

	private static readonly TypelessJsonDataConverter _converter = new();

	/// <summary>
	/// Parses JSON without letting Json.NET turn date-looking strings into <see cref="DateTime"/> values, so a rewritten offset or format (<c>+05:30</c> becoming <c>Z</c>) is a visible difference.
	/// </summary>
	/// <param name="json">The JSON text.</param>
	/// <returns>The parsed token with every date kept as the string it was written as.</returns>
	private static JToken ParseExact(string json)
	{
		using Newtonsoft.Json.JsonTextReader reader = new(new StringReader(json)) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None };

		return JToken.ReadFrom(reader);
	}

	/// <summary>
	/// Serializes a value the way the orchestration history stores it.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="value">The value to serialize.</param>
	/// <returns>The JSON text the typeless converter produces.</returns>
	public static string Serialize<T>(T value)
	{
		ArgumentNullException.ThrowIfNull(value);

		return _converter.Serialize(value);
	}

	/// <summary>
	/// Verifies that a value serializes to exactly the JSON of a committed golden file.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="value">The value to serialize.</param>
	/// <param name="goldenName">The name of the golden file without its folder and extension, for example <c>SshCommandRequestV1</c>.</param>
	/// <remarks>
	/// Fails when the golden file is missing, naming the file and showing the actual JSON. When <c>DTFX_GOLDEN_RECORD_DIR</c> is set, the file is written there and the test ends as skipped
	/// (see the type remarks).
	/// </remarks>
	public static void AssertMatches<T>(T value, string goldenName)
		=> AssertMatches(value, goldenName, Environment.GetEnvironmentVariable(RECORD_DIRECTORY_VARIABLE));

	/// <summary>
	/// Verifies that a value serializes to exactly the JSON of a committed golden file, or records the golden file when a record directory is given.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="value">The value to serialize.</param>
	/// <param name="goldenName">The name of the golden file without its folder and extension.</param>
	/// <param name="recordDirectory">The folder to write the golden file to instead of comparing; <see langword="null"/> or blank to compare.</param>
	/// <remarks>Recording never passes a test: after the file is written the test is ended as skipped, with a message that names the file.</remarks>
	public static void AssertMatches<T>(T value, string goldenName, string? recordDirectory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(goldenName);

		string actualText = Serialize(value);

		if (!string.IsNullOrWhiteSpace(recordDirectory))
		{
			Directory.CreateDirectory(recordDirectory);
			string recorded = Path.Combine(recordDirectory, goldenName + ".json");
			File.WriteAllText(recorded, ParseExact(actualText).ToString(Newtonsoft.Json.Formatting.Indented) + Environment.NewLine);
			Assert.Skip($"Recorded the golden file '{recorded}'; nothing was compared. Run again without {RECORD_DIRECTORY_VARIABLE}.");
		}

		AssertTextMatches(actualText, goldenName);
	}

	/// <summary>
	/// Verifies that JSON text equals a committed golden file, comparing every string value as the text it is written as: a date-shaped string is never read as a date.
	/// </summary>
	/// <param name="json">The JSON text to check.</param>
	/// <param name="goldenName">The name of the golden file without its folder and extension.</param>
	/// <remarks>Use it for JSON that was not produced by serializing a value here, such as an activity input or result taken from the history. It never records.</remarks>
	public static void AssertTextMatches(string json, string goldenName)
	{
		ArgumentNullException.ThrowIfNull(json);
		ArgumentException.ThrowIfNullOrWhiteSpace(goldenName);

		JToken actual = ParseExact(json);
		string path = Path.Combine(AppContext.BaseDirectory, GOLDEN_FOLDER, goldenName + ".json");
		if (!File.Exists(path))
		{
			Assert.Fail($"The golden file '{GOLDEN_FOLDER}/{goldenName}.json' is missing from the test output. The actual JSON is:{Environment.NewLine}{actual.ToString(Newtonsoft.Json.Formatting.Indented)}");
		}

		JToken expected = ParseExact(File.ReadAllText(path));
		Assert.True(
			JToken.DeepEquals(expected, actual),
			$"The wire format of '{goldenName}' changed.{Environment.NewLine}Expected:{Environment.NewLine}{expected.ToString(Newtonsoft.Json.Formatting.Indented)}{Environment.NewLine}Actual:{Environment.NewLine}{actual.ToString(Newtonsoft.Json.Formatting.Indented)}");
	}

	/// <summary>
	/// Verifies that JSON stored by an earlier release still deserializes into the current type, and that the value serializes back to the same JSON.
	/// </summary>
	/// <typeparam name="T">The type to read the history entry into.</typeparam>
	/// <param name="goldenName">The name of the golden file without its folder and extension.</param>
	/// <returns>The deserialized value, so the caller can assert on its content.</returns>
	/// <remarks>This is the replay direction: the golden file plays the part of a history entry written before the change under test.</remarks>
	public static T ReadGolden<T>(string goldenName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(goldenName);

		string path = Path.Combine(AppContext.BaseDirectory, GOLDEN_FOLDER, goldenName + ".json");
		Assert.True(File.Exists(path), $"The golden file '{GOLDEN_FOLDER}/{goldenName}.json' is missing from the test output.");

		T value = _converter.Deserialize<T>(File.ReadAllText(path));
		Assert.NotNull(value);
		JToken expected = ParseExact(File.ReadAllText(path));
		JToken actual = ParseExact(_converter.Serialize(value));
		Assert.True(JToken.DeepEquals(expected, actual), $"'{goldenName}' does not serialize back to the stored JSON.{Environment.NewLine}Stored:{Environment.NewLine}{expected.ToString(Newtonsoft.Json.Formatting.Indented)}{Environment.NewLine}Actual:{Environment.NewLine}{actual.ToString(Newtonsoft.Json.Formatting.Indented)}");
		return value;
	}
}
