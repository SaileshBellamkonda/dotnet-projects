// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// The engine's canonical <see cref="JsonSerializerOptions"/> — the single wire-format contract every engine
/// type and <see cref="JsonPayloadSerializer"/> serializes through.
/// </summary>
internal static class WorkflowJson
{
	/// <summary>Gets the compact-output options singleton.</summary>
	public static JsonSerializerOptions Wire { get; } = Build(indented: false);

	/// <summary>Gets the indented-output options singleton, for <c>formatted: true</c> serialization.</summary>
	public static JsonSerializerOptions WireIndented { get; } = Build(indented: true);

	/// <summary>Builds one options instance; the two singletons above differ only in indentation.</summary>
	/// <param name="indented">Whether the built options write indented JSON.</param>
	/// <returns>The configured options.</returns>
	/// <remarks>
	/// <see cref="JsonStringEnumConverter"/> is registered globally rather than per-enum so that every enum
	/// in every payload — engine model, workflow input, step result alike — reaches the wire as a
	/// <em>name</em>, the format persisted payloads already use. Registering it only on the engine's own enums
	/// would leave user payload enums serialized as their numeric ordinal, a format change in the half of the wire
	/// the golden corpus covers least.
	/// <para>
	/// It is a no-op for the engine's own model, whose enums already carry type-level converters, and the
	/// golden tests re-prove that over all 25 goldens rather than leaving it asserted here.
	/// </para>
	/// </remarks>
	private static JsonSerializerOptions Build(bool indented) => new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		WriteIndented = indented,
		Converters = { new WorkflowEventJsonConverter(), new UtcDateTimeConverter(), new JsonStringEnumConverter() },
	};
}
