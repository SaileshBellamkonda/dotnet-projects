// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Terraform.Internal;

/// <summary>Reads the JSON form of a saved plan, as <c>show -json</c> writes it.</summary>
/// <remarks>Only addresses and actions are taken. Anything that is not as documented is refused, so that no removal is overlooked.</remarks>
internal static class TerraformPlanReader
{
	private const string UNREADABLE = "The plan cannot be read.";

	// The documented actions that remove nothing
	private static readonly string[] _harmless = ["no-op", "create", "read", "update", "forget", "open"];

	/// <summary>Reads the resource changes.</summary>
	/// <param name="json">The JSON form of the plan.</param>
	/// <returns>Every resource change, those without effect included.</returns>
	/// <exception cref="InvalidOperationException">The plan cannot be read.</exception>
	public static IReadOnlyList<(string Address, IReadOnlyList<string> Actions)> Read(ReadOnlyMemory<byte> json)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(json);
			JsonElement root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object
				|| !root.TryGetProperty("format_version", out JsonElement version)
				|| version.GetString()?.StartsWith("1.", StringComparison.Ordinal) != true
				|| (root.TryGetProperty("errored", out JsonElement errored) && errored.ValueKind != JsonValueKind.False))
			{
				throw new InvalidOperationException(UNREADABLE);
			}

			if (!root.TryGetProperty("resource_changes", out JsonElement changes))
			{
				return [];
			}

			List<(string, IReadOnlyList<string>)> read = [];
			foreach (JsonElement change in changes.EnumerateArray())
			{
				string? address = change.GetProperty("address").GetString();
				string[] actions = [.. change.GetProperty("change").GetProperty("actions").EnumerateArray().Select(static action => action.GetString()!)];
				read.Add(address is null || actions.Length == 0 || actions.Contains(null) ? throw new InvalidOperationException(UNREADABLE) : (address, actions));
			}

			return read;
		}
		catch (Exception exception) when (exception is JsonException or KeyNotFoundException)
		{
			throw new InvalidOperationException(UNREADABLE);
		}
	}

	/// <summary>Says whether an action can remove something: a removal, or one that is not known.</summary>
	/// <param name="action">The action.</param>
	/// <returns><see langword="true"/> for such an action.</returns>
	public static bool CanRemove(string action) => !_harmless.Contains(action, StringComparer.Ordinal);
}
