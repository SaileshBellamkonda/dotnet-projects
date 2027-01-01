// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Dashboards;

/// <summary>
/// Reads and writes the JSON form of a definition. Reading checks the shape only: a definition is untrusted input, and
/// its limits and names are checked by the engine.
/// </summary>
public static class DashboardDefinitionJson
{
	/// <summary>Writes a definition. The same definition always gives the same text, with line feeds and no final one.</summary>
	/// <param name="definition">The definition.</param>
	/// <returns>The JSON text.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="definition"/> is <see langword="null"/>.</exception>
	public static string Serialize(DashboardDefinition definition)
	{
		ArgumentNullException.ThrowIfNull(definition);

		return JsonSerializer.Serialize(definition, DashboardJsonContext.Default.DashboardDefinition);
	}

	/// <summary>Reads a definition, keeping what this version does not know.</summary>
	/// <param name="json">The JSON text.</param>
	/// <returns>The definition.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is <see langword="null"/>.</exception>
	/// <exception cref="JsonException">Thrown when the text is not a definition: malformed, too deeply nested, a required property missing, a null where a value belongs or a property repeated.</exception>
	public static DashboardDefinition Deserialize(string json)
	{
		ArgumentNullException.ThrowIfNull(json);

		DashboardDefinition definition = JsonSerializer.Deserialize(json, DashboardJsonContext.Default.DashboardDefinition)
			?? throw new JsonException("The definition is null.");

		// The serializer's null checks cover properties, not the elements of a list.
		if (definition.Widgets.Any(static widget => widget is null
			|| widget.Data is { } data && (data.Filters.Any(static filter => filter is null || filter.Values.Contains(null!))
				|| data.GroupBy?.Contains(null!) == true
				|| data.Measures?.Contains(null!) == true)))
		{
			throw new JsonException("A list of the definition holds a null.");
		}

		return definition;
	}
}
