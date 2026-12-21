// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// Compares the JSON that a contract record is stored as in the workflow history with a committed golden file, so that renaming a member, changing its type or dropping it fails a test instead of corrupting the replay of a running workflow.
/// </summary>
/// <remarks>
/// <para>
/// The value is written with <see cref="JsonPayloadSerializer"/>, the serializer that the engine writes the history with. The result and the golden file are compared as JSON documents, so line endings and indentation do not matter; member
/// names, value types, nesting and array order do. The golden files are in the <c>Goldens</c> folder of the project, which the build copies to the output. To create or update a golden file deliberately, run the test once with the environment
/// variable <c>RESTCONF_STEP_GOLDEN_RECORD_DIR</c> set to the source <c>Goldens</c> folder: the actual JSON is written there and the test ends as skipped, so a recording run can never pass one. A changed golden file is a change of the wire
/// format and needs a new version of the record.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class RestConfStepGolden
{
	internal const string RECORD_DIRECTORY_VARIABLE = "RESTCONF_STEP_GOLDEN_RECORD_DIR";

	private const string FOLDER = "Goldens";

	private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true };

	/// <summary>Gets the folder in the output that holds the golden files.</summary>
	/// <value>The absolute path.</value>
	internal static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, FOLDER);

	/// <summary>Serializes a value the way the workflow history stores it.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The JSON text.</returns>
	internal static string Serialize(object value) => JsonPayloadSerializer.Default.Serialize(value) ?? throw new InvalidOperationException("A value was serialized to nothing.");

	/// <summary>Verifies that a value serializes to the JSON of its golden file, or records the file when the record folder is named.</summary>
	/// <param name="value">The value.</param>
	/// <param name="name">The name of the golden file without folder and extension.</param>
	internal static void AssertMatches(object value, string name)
	{
		string actual = Serialize(value);
		if (Environment.GetEnvironmentVariable(RECORD_DIRECTORY_VARIABLE) is { Length: > 0 } directory)
		{
			_ = Directory.CreateDirectory(directory);
			string recorded = Path.Combine(directory, name + ".json");
			File.WriteAllText(recorded, JsonNode.Parse(actual)!.ToJsonString(_indented).ReplaceLineEndings("\r\n") + "\r\n");
			Assert.Skip($"Recorded the golden file '{recorded}'; nothing was compared. Run again without {RECORD_DIRECTORY_VARIABLE}.");
		}

		string path = PathOf(name);
		if (!File.Exists(path))
		{
			Assert.Fail($"The golden file '{FOLDER}/{name}.json' is missing from the test output. The actual JSON is:{Environment.NewLine}{actual}");
		}

		string stored = File.ReadAllText(path);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(stored), JsonNode.Parse(actual)), $"The wire format of '{name}' changed.{Environment.NewLine}Stored:{Environment.NewLine}{stored}{Environment.NewLine}Actual:{Environment.NewLine}{actual}");
	}

	/// <summary>Reads a golden file into a type, as a history entry that an earlier release wrote is read on replay.</summary>
	/// <param name="type">The record or array type to read into.</param>
	/// <param name="name">The name of the golden file without folder and extension.</param>
	/// <returns>The value and the stored text.</returns>
	internal static (object Value, string Stored) Read(Type type, string name)
	{
		string path = PathOf(name);
		Assert.True(File.Exists(path), $"The golden file '{FOLDER}/{name}.json' is missing from the test output.");
		string stored = File.ReadAllText(path);
		object value = JsonPayloadSerializer.Default.Deserialize(stored, type) ?? throw new InvalidOperationException("A golden file was read as nothing.");
		return (value, stored);
	}

	private static string PathOf(string name) => Path.Combine(Folder, name + ".json");
}
