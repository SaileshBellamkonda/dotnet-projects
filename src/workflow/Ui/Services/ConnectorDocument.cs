// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>One operation of a connector document, as far as the screens show it.</summary>
/// <param name="Name">The name of the operation.</param>
/// <param name="Method">The HTTP method.</param>
/// <param name="Path">The path template.</param>
/// <param name="Description">The description, or else the label: free text of the author.</param>
/// <param name="InputSchema">The JSON Schema of the arguments, or <see langword="null"/> when the operation states none.</param>
internal sealed record ConnectorOperation(string Name, string? Method, string? Path, string? Description, string? InputSchema);

/// <summary>
/// Reads from a connector document what the screens show. The API judges documents; this only has to stand any text
/// without failing.
/// </summary>
internal static class ConnectorDocument
{
	/// <summary>The most UTF-8 bytes of a connector document the API takes.</summary>
	public const int MAX_DOCUMENT_BYTES = 1024 * 1024;

	/// <summary>The most bytes of an OpenAPI file the API takes.</summary>
	public const int MAX_IMPORT_BYTES = 10 * 1024 * 1024;

	/// <summary>
	/// The longest document that goes into the editor on a server. The editor sends its whole text back over the circuit,
	/// whose messages a host limits to 32 KiB by default.
	/// </summary>
	public const int MAX_EDITABLE_LENGTH = 16 * 1024;

	/// <summary>What a screen says where the hub offers no connectors.</summary>
	public const string FEATURE_OFF = "This task hub does not offer connectors.";

	/// <summary>The published name of the status of a version that is in use.</summary>
	public const string ACTIVE = "Active";

	/// <summary>The published name of the status of a version whose every call fails.</summary>
	public const string BLOCKED = "Blocked";

	private const int MAX_NAME_LENGTH = 64;

	/// <summary>Gets whether the editor can hold a document.</summary>
	/// <param name="document">The document text.</param>
	/// <returns><see langword="true"/> in the browser, or for a document no longer than <see cref="MAX_EDITABLE_LENGTH"/>.</returns>
	public static bool IsEditable(string? document) => OperatingSystem.IsBrowser() || (document?.Length ?? 0) <= MAX_EDITABLE_LENGTH;

	/// <summary>Gets whether a text can name a connector.</summary>
	/// <param name="name">The text.</param>
	/// <returns><see langword="true"/> for 1 to 64 ASCII letters, digits, <c>-</c> and <c>_</c>.</returns>
	public static bool IsName([NotNullWhen(true)] string? name)
		=> name is { Length: > 0 and <= MAX_NAME_LENGTH } && name.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

	/// <summary>Reads the name and version a document states.</summary>
	/// <param name="document">The document text.</param>
	/// <returns>The name, or <see langword="null"/> when the document states none that can name a connector.</returns>
	public static string? ReadName(string? document)
		=> Read(document, static root => Text(root, "name") is { } name && IsName(name) ? name : null);

	/// <summary>Reads the operations of a document.</summary>
	/// <param name="document">The document text.</param>
	/// <returns>The operations in the order of the document; empty when there is none to read.</returns>
	public static IReadOnlyList<ConnectorOperation> ReadOperations(string? document)
		=> Read<IReadOnlyList<ConnectorOperation>>(document, static root =>
			root.TryGetProperty("operations", out JsonElement operations) && operations.ValueKind == JsonValueKind.Object
				? [.. operations.EnumerateObject().Where(static entry => entry.Value.ValueKind == JsonValueKind.Object).Select(static entry => new ConnectorOperation(
					entry.Name,
					Text(entry.Value, "method"),
					Text(entry.Value, "path"),
					Text(entry.Value, "description") ?? Text(entry.Value, "label"),
					entry.Value.TryGetProperty("input", out JsonElement input) && input.ValueKind == JsonValueKind.Object ? input.GetRawText() : null))]
				: []) ?? [];

	private static string? Text(JsonElement element, string property)
		=> element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static T? Read<T>(string? document, Func<JsonElement, T?> read)
		where T : class
	{
		if (string.IsNullOrWhiteSpace(document))
		{
			return null;
		}

		try
		{
			// A byte order mark that came with an uploaded file is not part of the JSON.
			using JsonDocument parsed = JsonDocument.Parse(document.TrimStart('\uFEFF'));

			return parsed.RootElement.ValueKind == JsonValueKind.Object ? read(parsed.RootElement) : null;
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
		{
			// Not JSON, or half a surrogate pair, which fails only when it is read.
			return null;
		}
	}
}
