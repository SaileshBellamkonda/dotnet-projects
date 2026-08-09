// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// The first rows of a JSON array of objects, arranged as a table: a column for each property name, in the order the
/// rows first show it.
/// </summary>
internal sealed class JsonTableModel
{
	private JsonTableModel(List<string> columns, List<JsonElement?[]> rows, int totalRows, int hiddenColumns)
	{
		Columns = columns;
		Rows = rows;
		TotalRows = totalRows;
		HiddenColumns = hiddenColumns;
	}

	/// <summary>Gets the property names that are columns.</summary>
	public List<string> Columns { get; }

	/// <summary>Gets the cells of each row shown, by column; <see langword="null"/> for a property a row lacks.</summary>
	public List<JsonElement?[]> Rows { get; }

	/// <summary>Gets the number of items of the array.</summary>
	public int TotalRows { get; }

	/// <summary>Gets the number of property names of the rows shown that have no column.</summary>
	public int HiddenColumns { get; }

	/// <summary>Gets whether a value is an array a table shows: one with items, all of them objects.</summary>
	/// <param name="value">The value.</param>
	/// <returns><see langword="true"/> for such an array.</returns>
	public static bool Fits(JsonElement value)
		=> value.ValueKind == JsonValueKind.Array
			&& value.GetArrayLength() > 0
			&& value.EnumerateArray().All(static item => item.ValueKind == JsonValueKind.Object);

	/// <summary>Arranges the first items of an array for which <see cref="Fits"/> answers <see langword="true"/>.</summary>
	/// <param name="array">The array.</param>
	/// <param name="rows">The most items to show.</param>
	/// <param name="columns">The most property names that become columns.</param>
	/// <returns>The table.</returns>
	public static JsonTableModel Create(JsonElement array, int rows, int columns)
	{
		List<JsonElement> shown = [.. array.EnumerateArray().Take(rows)];
		List<string> names = [];
		Dictionary<string, int> indexes = new(StringComparer.Ordinal);
		HashSet<string> hidden = new(StringComparer.Ordinal);

		foreach (JsonProperty property in shown.SelectMany(static item => item.EnumerateObject()))
		{
			if (indexes.ContainsKey(property.Name))
			{
				continue;
			}

			if (names.Count < columns)
			{
				indexes[property.Name] = names.Count;
				names.Add(property.Name);
			}
			else
			{
				hidden.Add(property.Name);
			}
		}

		List<JsonElement?[]> cells = new(shown.Count);

		foreach (JsonElement item in shown)
		{
			JsonElement?[] row = new JsonElement?[names.Count];

			// Read once through, so that a wide object is not searched for each column.
			foreach (JsonProperty property in item.EnumerateObject())
			{
				if (indexes.TryGetValue(property.Name, out int column))
				{
					row[column] = property.Value;
				}
			}

			cells.Add(row);
		}

		return new JsonTableModel(names, cells, array.GetArrayLength(), hidden.Count);
	}
}

/// <summary>One line of a schema: a property, wherever in the document it is, and what it holds.</summary>
/// <param name="Path">The names that lead to the property, such as <c>lines[].price</c>.</param>
/// <param name="Type">The types seen, such as <c>string | null</c>, and how many of the objects have the property.</param>
internal sealed record JsonSchemaRow(string Path, string Type);

/// <summary>
/// The property names of a JSON document and the types of their values, read from the document itself: the items of an
/// array are read together, so that a property that only some of them have says so.
/// </summary>
internal sealed class JsonSchemaModel
{
	private const string ARRAY = "array";
	private const string INTEGER = "integer";
	private const string NUMBER = "number";
	private const string OBJECT = "object";

	private readonly int _maximumProperties;
	private readonly int _maximumDepth;
	private readonly int _sample;
	private int _properties;

	private JsonSchemaModel(int maximumProperties, int maximumDepth, int sample)
	{
		_maximumProperties = maximumProperties;
		_maximumDepth = maximumDepth;
		_sample = sample;
	}

	/// <summary>Gets the properties, each followed by those it holds.</summary>
	public List<JsonSchemaRow> Rows { get; } = [];

	/// <summary>Gets whether a bound was reached, so that not all of the document was read.</summary>
	public bool Truncated { get; private set; }

	/// <summary>Gets whether a value has property names to list: an object with some, or an array of objects.</summary>
	/// <param name="value">The value.</param>
	/// <returns><see langword="true"/> for such a value.</returns>
	public static bool Fits(JsonElement value)
		=> (value.ValueKind == JsonValueKind.Object && value.EnumerateObject().Any()) || JsonTableModel.Fits(value);

	/// <summary>Reads the schema of a value for which <see cref="Fits"/> answers <see langword="true"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="maximumProperties">The most properties listed.</param>
	/// <param name="maximumDepth">The deepest level of objects and arrays read.</param>
	/// <param name="sample">The most items of each array read.</param>
	/// <returns>The schema.</returns>
	public static JsonSchemaModel Create(JsonElement value, int maximumProperties, int maximumDepth, int sample)
	{
		JsonSchemaModel model = new(maximumProperties, maximumDepth, sample);
		Node root = new(string.Empty);
		model.Observe(root, value, 0);
		model.Collect(root, string.Empty);
		return model;
	}

	private static string TypeOf(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.Object => OBJECT,
		JsonValueKind.Array => ARRAY,
		JsonValueKind.String => "string",
		JsonValueKind.Number => value.GetRawText().AsSpan().IndexOfAny('.', 'e', 'E') < 0 ? INTEGER : NUMBER,
		JsonValueKind.True or JsonValueKind.False => "boolean",
		_ => "null",
	};

	// A whole number is a number too.
	private static List<string> TypesOf(Node node)
		=> node.Types.Contains(NUMBER) ? [.. node.Types.Where(static type => type != INTEGER)] : node.Types;

	// The types of a place in the document, an array with the types of its items.
	private static string Describe(Node node)
		=> string.Join(" | ", TypesOf(node).Select(type =>
		{
			if (type != ARRAY || node.Items is not { Types.Count: > 0 } items)
			{
				return type;
			}

			string inner = Describe(items);
			return TypesOf(items).Count > 1 ? $"{ARRAY} of ({inner})" : $"{ARRAY} of {inner}";
		}));

	private void Observe(Node node, JsonElement value, int depth)
	{
		node.Add(TypeOf(value));

		if (value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
		{
			return;
		}

		if (depth >= _maximumDepth)
		{
			Truncated = true;
			return;
		}

		if (value.ValueKind == JsonValueKind.Array)
		{
			node.Items ??= new Node(string.Empty);
			int read = 0;

			foreach (JsonElement item in value.EnumerateArray())
			{
				if (read++ == _sample)
				{
					Truncated = true;
					break;
				}

				Observe(node.Items, item, depth + 1);
			}

			return;
		}

		node.Objects++;

		foreach (JsonProperty property in value.EnumerateObject())
		{
			if (!node.Properties.TryGetValue(property.Name, out Node? child))
			{
				if (_properties == _maximumProperties)
				{
					Truncated = true;
					continue;
				}

				_properties++;
				child = new Node(property.Name);
				node.Properties.Add(property.Name, child);
				node.Order.Add(child);
			}

			Observe(child, property.Value, depth + 1);
		}
	}

	// A place's own properties, and those of the objects among its items, however many arrays they are inside.
	private void Collect(Node node, string path)
	{
		for (Node? place = node; place is not null; place = place.Items, path += "[]")
		{
			foreach (Node child in place.Order)
			{
				string childPath = path.Length == 0 ? child.Name : $"{path}.{child.Name}";
				string type = Describe(child);

				if (child.Count < place.Objects)
				{
					type += string.Create(CultureInfo.InvariantCulture, $" (in {child.Count} of {place.Objects})");
				}

				Rows.Add(new JsonSchemaRow(childPath, type));
				Collect(child, childPath);
			}
		}
	}

	private sealed class Node(string name)
	{
		public string Name { get; } = name;

		public List<string> Types { get; } = [];

		public int Count { get; private set; }

		public int Objects { get; set; }

		public Dictionary<string, Node> Properties { get; } = new(StringComparer.Ordinal);

		public List<Node> Order { get; } = [];

		public Node? Items { get; set; }

		public void Add(string type)
		{
			Count++;

			if (!Types.Contains(type))
			{
				Types.Add(type);
			}
		}
	}
}
