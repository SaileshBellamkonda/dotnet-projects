// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.TestDoubles;

/// <summary>
/// An <see cref="IComDispatcher"/> over a graph of <see cref="FakeComNode"/> objects that records every call and every release.
/// </summary>
internal sealed class FakeComDispatcher : IComDispatcher
{
	/// <summary>Gets the calls in order, as <c>get Member</c>, <c>set Member</c> and <c>invoke Member</c>.</summary>
	internal List<string> Calls { get; } = [];

	/// <summary>Gets the objects that were released, one entry per release.</summary>
	internal List<object> Released { get; } = [];

	/// <inheritdoc />
	public object? GetProperty(object target, string member, params object?[] args)
	{
		Calls.Add($"get {member}");
		return Node(target).Get(member, args);
	}

	/// <inheritdoc />
	public void SetProperty(object target, string member, object? value)
	{
		Calls.Add($"set {member}");
		Node(target).Set(member, value);
	}

	/// <inheritdoc />
	public object? Invoke(object target, string member, params object?[] args)
	{
		Calls.Add($"invoke {member}");
		return Node(target).Call(member, args);
	}

	/// <inheritdoc />
	public void Release(object? comObject)
	{
		if (comObject is not null)
		{
			Released.Add(comObject);
		}
	}

	/// <summary>
	/// Counts how often an object was released.
	/// </summary>
	/// <param name="node">The object.</param>
	/// <returns>The number of releases.</returns>
	internal int ReleaseCount(object node) => Released.Count(item => ReferenceEquals(item, node));

	/// <summary>
	/// Counts how often a member was used.
	/// </summary>
	/// <param name="call">The call text, for example <c>set FirstVisibleRow</c>.</param>
	/// <returns>The number of matching calls.</returns>
	internal int CallCount(string call) => Calls.Count(item => string.Equals(item, call, StringComparison.Ordinal));

	private static FakeComNode Node(object target) => target as FakeComNode ?? throw new ArgumentException("The target is not a fake node.", nameof(target));
}
