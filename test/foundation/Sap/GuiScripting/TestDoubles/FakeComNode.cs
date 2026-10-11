// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.TestDoubles;

/// <summary>
/// One object of a fake SAP GUI object graph: a bag of properties and methods that <see cref="FakeComDispatcher"/> calls.
/// </summary>
/// <remarks>
/// <para>
/// A member that was never configured raises a <see cref="SapGuiException"/>, the way the real dispatcher reports a missing member.
/// </para>
/// </remarks>
/// <param name="label">A name for failure messages.</param>
internal sealed class FakeComNode(string label)
{
	private readonly Dictionary<string, Func<object?[], object?>> _getters = new(StringComparer.Ordinal);
	private readonly Dictionary<string, Action<object?>> _setters = new(StringComparer.Ordinal);
	private readonly Dictionary<string, Func<object?[], object?>> _methods = new(StringComparer.Ordinal);
	private Action? _guard;

	/// <summary>Gets the name used in failure messages.</summary>
	internal string Label { get; } = label;

	/// <summary>
	/// Creates a component node with an ID and a type number.
	/// </summary>
	/// <param name="id">The component ID.</param>
	/// <param name="type">The component type.</param>
	/// <param name="subType">The shell sub type, or <see langword="null"/> for none.</param>
	/// <returns>The node.</returns>
	internal static FakeComNode Component(string id, SapGuiComponentType type, string? subType = null)
	{
		FakeComNode node = new(id);
		node.WithValue("Id", id).WithValue("TypeAsNumber", (int)type).WithValue("Type", $"Gui{type}");
		if (subType is not null)
		{
			node.WithValue("SubType", subType);
		}

		return node;
	}

	/// <summary>
	/// Creates a <c>GuiCollection</c> node.
	/// </summary>
	/// <param name="items">The items.</param>
	/// <returns>The node, which exposes <c>Count</c>, <c>Length</c> and <c>ElementAt</c>.</returns>
	internal static FakeComNode Collection(IReadOnlyList<object?> items)
	{
		ArgumentNullException.ThrowIfNull(items);

		return new FakeComNode("collection")
			.WithValue("Count", items.Count)
			.WithValue("Length", items.Count)
			.WithMethod("ElementAt", args => items[Convert.ToInt32(args[0], CultureInfo.InvariantCulture)]);
	}

	/// <summary>Adds a read-only property with a fixed value.</summary>
	/// <param name="member">The member name.</param>
	/// <param name="value">The value.</param>
	/// <returns>This node.</returns>
	internal FakeComNode WithValue(string member, object? value)
	{
		_getters[member] = _ => value;
		return this;
	}

	/// <summary>Adds a read-write property.</summary>
	/// <param name="member">The member name.</param>
	/// <param name="initial">The initial value.</param>
	/// <returns>This node.</returns>
	internal FakeComNode WithProperty(string member, object? initial)
	{
		object? current = initial;
		_getters[member] = _ => current;
		_setters[member] = value => current = value;
		return this;
	}

	/// <summary>Adds a computed property.</summary>
	/// <param name="member">The member name.</param>
	/// <param name="getter">Computes the value from the index arguments.</param>
	/// <returns>This node.</returns>
	internal FakeComNode WithGetter(string member, Func<object?[], object?> getter)
	{
		_getters[member] = getter;
		return this;
	}

	/// <summary>Adds a property setter.</summary>
	/// <param name="member">The member name.</param>
	/// <param name="setter">Receives the assigned value.</param>
	/// <returns>This node.</returns>
	internal FakeComNode WithSetter(string member, Action<object?> setter)
	{
		_setters[member] = setter;
		return this;
	}

	/// <summary>Adds a method.</summary>
	/// <param name="member">The member name.</param>
	/// <param name="method">Computes the result from the arguments.</param>
	/// <returns>This node.</returns>
	internal FakeComNode WithMethod(string member, Func<object?[], object?> method)
	{
		_methods[member] = method;
		return this;
	}

	/// <summary>Adds a <c>Children</c> collection.</summary>
	/// <param name="children">The child nodes.</param>
	/// <returns>This node.</returns>
	internal FakeComNode WithChildren(params FakeComNode[] children) => WithGetter("Children", _ => Collection(children));

	/// <summary>Runs a check before every member access, for example to make the node stale.</summary>
	/// <param name="guard">The check.</param>
	/// <returns>This node.</returns>
	internal FakeComNode WithGuard(Action guard)
	{
		_guard = guard;
		return this;
	}

	/// <summary>Reads a property.</summary>
	/// <param name="member">The member name.</param>
	/// <param name="args">The index arguments.</param>
	/// <returns>The value.</returns>
	internal object? Get(string member, object?[] args)
	{
		_guard?.Invoke();
		return _getters.TryGetValue(member, out Func<object?[], object?>? getter) ? getter(args) : throw Missing(member);
	}

	/// <summary>Writes a property.</summary>
	/// <param name="member">The member name.</param>
	/// <param name="value">The value.</param>
	internal void Set(string member, object? value)
	{
		_guard?.Invoke();
		if (!_setters.TryGetValue(member, out Action<object?>? setter))
		{
			throw Missing(member);
		}

		setter(value);
	}

	/// <summary>Calls a method.</summary>
	/// <param name="member">The member name.</param>
	/// <param name="args">The arguments.</param>
	/// <returns>The result.</returns>
	internal object? Call(string member, object?[] args)
	{
		_guard?.Invoke();
		return _methods.TryGetValue(member, out Func<object?[], object?>? method) ? method(args) : throw Missing(member);
	}

	/// <inheritdoc />
	public override string ToString() => Label;

	private SapGuiException Missing(string member) => new($"The fake object '{Label}' has no member '{member}'.") { MemberName = member };
}
