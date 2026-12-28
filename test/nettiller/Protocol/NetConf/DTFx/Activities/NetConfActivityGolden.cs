// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// Compares the JSON that a contract record is stored as in the orchestration history with the golden file of its twin among the workflow steps of the pack, so that renaming a member, changing its type or dropping it fails a test instead of
/// corrupting the replay of a running orchestration, and so that the two layers cannot drift apart.
/// </summary>
/// <remarks>
/// <para>
/// The value is written with <see cref="TypelessJsonDataConverter"/>, the converter that the Durable Task worker writes the history with. The golden files are not copied: they are the files of the test project of the workflow satellite, linked
/// into this project by its project file (in <c>StepGoldens</c> of the output folder), because a Durable Task project never references a workflow project, in a test project too. A record of this contract has the golden file of the record of the
/// workflow contract with the same members and the same place in it, with <c>Step</c> in its name where this one has <c>Activity</c>: when the two records serialize to the same JSON, they have the same members with the same names, types and
/// order. The result and the golden file are compared as JSON documents, so line endings and indentation do not matter; member names, value types, nesting and array order do.
/// </para>
/// <para>
/// A changed golden file is a change of the wire format and needs a new version of both records. A golden file is recorded where the workflow satellite owns it, never here.
/// </para>
/// </remarks>
internal static class NetConfActivityGolden
{
	private const string FOLDER = "StepGoldens";

	private static readonly TypelessJsonDataConverter _converter = new();

	/// <summary>Gets the folder in the output that holds the linked golden files.</summary>
	/// <value>The absolute path.</value>
	internal static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, FOLDER);

	/// <summary>Gets the name of the golden file that belongs to a contract type.</summary>
	/// <param name="typeName">The name of a record or enumeration of this contract.</param>
	/// <returns>The name of the twin type of the workflow contract, which is the name of its golden file without the extension.</returns>
	internal static string GoldenNameOf(string typeName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(typeName);

		return typeName.Replace("Activity", "Step", StringComparison.Ordinal);
	}

	/// <summary>Gets the name of the type of this contract that belongs to a golden file.</summary>
	/// <param name="goldenName">The name of a golden file without the extension.</param>
	/// <returns>The name of the twin type of this contract.</returns>
	internal static string TypeNameOf(string goldenName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(goldenName);

		return goldenName.Replace("Step", "Activity", StringComparison.Ordinal);
	}

	/// <summary>Serializes a value the way the orchestration history stores it.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The JSON text.</returns>
	internal static string Serialize(object value)
	{
		ArgumentNullException.ThrowIfNull(value);

		return _converter.Serialize(value);
	}

	/// <summary>Verifies that a value serializes to the JSON of the golden file of its twin.</summary>
	/// <param name="value">The value.</param>
	/// <param name="typeName">The name of the contract type of the value.</param>
	internal static void AssertMatches(object value, string typeName)
	{
		string actual = Serialize(value);
		string name = GoldenNameOf(typeName);
		string path = PathOf(name);
		if (!File.Exists(path))
		{
			Assert.Fail($"The golden file '{FOLDER}/{name}.json' of the twin of '{typeName}' is missing from the test output. The actual JSON is:{Environment.NewLine}{actual}");
		}

		string stored = File.ReadAllText(path);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(stored), JsonNode.Parse(actual)), $"The wire format of '{typeName}' differs from its twin '{name}'.{Environment.NewLine}Stored:{Environment.NewLine}{stored}{Environment.NewLine}Actual:{Environment.NewLine}{actual}");
	}

	/// <summary>Reads the golden file of the twin of a type into the type, as a history entry that an earlier release wrote is read on replay.</summary>
	/// <param name="type">The record or array type to read into.</param>
	/// <param name="typeName">The name of the contract type, or of the element type of an array.</param>
	/// <returns>The value and the stored text.</returns>
	internal static (object Value, string Stored) Read(Type type, string typeName)
	{
		ArgumentNullException.ThrowIfNull(type);

		string name = GoldenNameOf(typeName);
		string path = PathOf(name);
		Assert.True(File.Exists(path), $"The golden file '{FOLDER}/{name}.json' is missing from the test output.");
		string stored = File.ReadAllText(path);
		object value = _converter.Deserialize(stored, type) ?? throw new InvalidOperationException("A golden file was read as nothing.");
		return (value, stored);
	}

	// Only the cancel has no step twin, so its two golden files are this project's own.
	private static string PathOf(string name) => Path.Combine(name.StartsWith("NetConfCancelCommit", StringComparison.Ordinal) ? OwnFolder : Folder, name + ".json");

	private static string OwnFolder { get; } = Path.Combine(AppContext.BaseDirectory, "Goldens");

	/// <summary>Gets the names of the contract types that have a golden file, a step file or one of this project.</summary>
	/// <returns>The type names.</returns>
	internal static IEnumerable<string> TypeNamesOfFiles() =>
		new[] { Folder, OwnFolder }.SelectMany(static folder => Directory.GetFiles(folder, "*.json")).Select(static path => TypeNameOf(Path.GetFileNameWithoutExtension(path)));
}
