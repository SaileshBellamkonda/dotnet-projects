// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Runtime;

/// <summary>
/// One place that holds a value, which is computed when something first needs it.
/// </summary>
internal sealed class Cell
{
	/// <summary>Initializes a cell whose value is to be computed.</summary>
	/// <param name="node">What computes the value.</param>
	/// <param name="scope">The names it sees.</param>
	/// <param name="level">The nesting level of the value.</param>
	/// <param name="name">The name of the place, for the message of a cycle.</param>
	public Cell(LodeNode node, Scope scope, int level, string name)
	{
		Node = node;
		Scope = scope;
		Level = level;
		Name = name;
	}

	/// <summary>Initializes a cell that has its value.</summary>
	/// <param name="value">The value.</param>
	/// <param name="scope">The scope it was computed in.</param>
	public Cell(LodeNode value, Scope scope)
		: this(value, scope, 1, string.Empty)
	{
		Value = value;
	}

	/// <summary>Gets what computes the value.</summary>
	/// <value>A part of a tree.</value>
	public LodeNode Node { get; }

	/// <summary>Gets the names that the value sees.</summary>
	/// <value>The scope.</value>
	public Scope Scope { get; }

	/// <summary>Gets the nesting level of the value.</summary>
	/// <value>The root is level 1.</value>
	public int Level { get; }

	/// <summary>Gets the name of the place.</summary>
	/// <value>A key, a <c>let</c> name or an alias.</value>
	public string Name { get; }

	/// <summary>Gets or sets the value.</summary>
	/// <value><see langword="null"/> until it is computed.</value>
	public LodeNode? Value { get; set; }

	/// <summary>Gets or sets a value indicating whether the value is being computed.</summary>
	/// <value>Set for a cell that a cycle would reach again.</value>
	public bool Busy { get; set; }

	/// <summary>Gets or sets the levels of evaluation that computing the value took.</summary>
	/// <value>What a later use of the value counts.</value>
	public int Depth { get; set; }

	/// <summary>Gets or sets the entries of a map that is written here.</summary>
	/// <value><see langword="null"/> until a step or the value needs them.</value>
	public MapState? Map { get; set; }

	/// <summary>Gets or sets the elements of a list that is written here.</summary>
	/// <value><see langword="null"/> until a step needs them.</value>
	public Cell[]? Items { get; set; }
}
