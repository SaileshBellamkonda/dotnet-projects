// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Typed reads over <see cref="IComDispatcher"/>.
/// </summary>
/// <remarks>
/// <para>
/// SAP GUI flags arrive as a boxed <see cref="short"/> or <see cref="bool"/> and numbers as <see cref="int"/>, so every read converts explicitly with the invariant culture.
/// </para>
/// </remarks>
internal static class ComDispatcherExtensions
{
	/// <summary>
	/// Reads a string property.
	/// </summary>
	/// <param name="dispatcher">The dispatcher.</param>
	/// <param name="target">The COM object.</param>
	/// <param name="member">The property name.</param>
	/// <param name="args">The index arguments, if any.</param>
	/// <returns>The value, or an empty string when the property is empty.</returns>
	internal static string GetString(this IComDispatcher dispatcher, object target, string member, params object?[] args) =>
		Convert.ToString(dispatcher.GetProperty(target, member, args), CultureInfo.InvariantCulture) ?? string.Empty;

	/// <summary>
	/// Reads an integer property.
	/// </summary>
	/// <param name="dispatcher">The dispatcher.</param>
	/// <param name="target">The COM object.</param>
	/// <param name="member">The property name.</param>
	/// <param name="args">The index arguments, if any.</param>
	/// <returns>The value, or 0 when the property is empty.</returns>
	internal static int GetInt32(this IComDispatcher dispatcher, object target, string member, params object?[] args)
	{
		object? value = dispatcher.GetProperty(target, member, args);
		return value is null ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// Reads a flag property.
	/// </summary>
	/// <param name="dispatcher">The dispatcher.</param>
	/// <param name="target">The COM object.</param>
	/// <param name="member">The property name.</param>
	/// <param name="args">The index arguments, if any.</param>
	/// <returns>The value; <see langword="false"/> when the property is empty.</returns>
	internal static bool GetBoolean(this IComDispatcher dispatcher, object target, string member, params object?[] args)
	{
		object? value = dispatcher.GetProperty(target, member, args);
		return value is not null && Convert.ToBoolean(value, CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// Releases every COM object in a list.
	/// </summary>
	/// <param name="dispatcher">The dispatcher.</param>
	/// <param name="comObjects">The objects to release.</param>
	internal static void ReleaseAll(this IComDispatcher dispatcher, IEnumerable<object> comObjects)
	{
		foreach (object comObject in comObjects)
		{
			dispatcher.Release(comObject);
		}
	}

	/// <summary>
	/// Reads the items of a <c>GuiCollection</c> that a property or method returned.
	/// </summary>
	/// <param name="dispatcher">The dispatcher.</param>
	/// <param name="collection">The collection COM object; the method releases it.</param>
	/// <returns>The items; the caller releases each of them that is a COM object.</returns>
	internal static List<object?> ReadCollection(this IComDispatcher dispatcher, object? collection)
	{
		if (collection is null)
		{
			return [];
		}

		try
		{
			int length = dispatcher.GetInt32(collection, SapGuiMembers.LENGTH);
			List<object?> items = new(length);
			try
			{
				for (int index = 0; index < length; index++)
				{
					items.Add(dispatcher.Invoke(collection, SapGuiMembers.ELEMENT_AT, index));
				}
			}
			catch
			{
				dispatcher.ReleaseAll(items.OfType<object>());
				throw;
			}

			return items;
		}
		finally
		{
			dispatcher.Release(collection);
		}
	}

	/// <summary>
	/// Reads a <c>GuiCollection</c> of strings that a property or method returned.
	/// </summary>
	/// <param name="dispatcher">The dispatcher.</param>
	/// <param name="collection">The collection COM object; the method releases it.</param>
	/// <returns>The strings in collection order.</returns>
	internal static List<string> ReadStrings(this IComDispatcher dispatcher, object? collection) =>
		[.. dispatcher.ReadCollection(collection).Select(static item => Convert.ToString(item, CultureInfo.InvariantCulture) ?? string.Empty)];

	/// <summary>
	/// Reads the <c>Children</c> collection of a component.
	/// </summary>
	/// <param name="dispatcher">The dispatcher.</param>
	/// <param name="owner">The COM object that owns the collection.</param>
	/// <returns>The child COM objects; the caller releases each of them.</returns>
	internal static List<object> GetChildren(this IComDispatcher dispatcher, object owner)
	{
		object? collection = dispatcher.GetProperty(owner, SapGuiMembers.CHILDREN);
		if (collection is null)
		{
			return [];
		}

		try
		{
			int count = dispatcher.GetInt32(collection, SapGuiMembers.COUNT);
			List<object> items = new(count);
			try
			{
				for (int index = 0; index < count; index++)
				{
					object? item = dispatcher.Invoke(collection, SapGuiMembers.ELEMENT_AT, index);
					if (item is not null)
					{
						items.Add(item);
					}
				}
			}
			catch
			{
				dispatcher.ReleaseAll(items);
				throw;
			}

			return items;
		}
		finally
		{
			dispatcher.Release(collection);
		}
	}
}
