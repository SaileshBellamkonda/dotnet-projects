// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The serializer metadata of one type. Only the factories of this package make it.
/// </summary>
public abstract class LodeTypeInfo
{
	private protected LodeTypeInfo(Type type)
		=> Type = type;

	/// <summary>Gets the type.</summary>
	/// <value>The type.</value>
	public Type Type { get; }

	/// <summary>Gets the short name of the type for messages.</summary>
	/// <value>The name without its namespace.</value>
	internal string DisplayName => Display(Type);

	/// <summary>Gets a value indicating whether null binds, whatever the slot says.</summary>
	/// <value>Set for a nullable value type.</value>
	internal virtual bool AcceptsNull => false;

	/// <summary>Gets the short name of a type.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The name without namespace, declaring type and type arguments.</returns>
	internal static string Display(Type type)
	{
		string text = type.ToString();
		int end = text.IndexOf('`', StringComparison.Ordinal);
		text = end < 0 ? text : text[..end];
		return text[(text.LastIndexOfAny(['.', '+']) + 1)..];
	}

	/// <summary>Binds a value that is not null, tag included.</summary>
	/// <param name="binder">The binder, which receives the errors.</param>
	/// <param name="node">The value.</param>
	/// <param name="value">The object.</param>
	/// <returns><see langword="true"/> without an error.</returns>
	internal virtual bool TryBind(LodeBinder binder, LodeNode node, out object? value)
	{
		if (node is LodeTagged tagged)
		{
			value = null;
			return binder.Unregistered(tagged, Type);
		}

		return TryBindValue(binder, node, out value);
	}

	/// <summary>Binds the payload of a tag that selected this type, or the untagged value of a default type.</summary>
	/// <param name="binder">The binder.</param>
	/// <param name="payload">The payload, or <see langword="null"/> without one.</param>
	/// <param name="at">The value that carries the position of the slot.</param>
	/// <param name="value">The object.</param>
	/// <returns><see langword="true"/> without an error.</returns>
	internal virtual bool TryBindPayload(LodeBinder binder, LodeNode? payload, LodeNode at, out object? value)
	{
		value = null;
		return payload is null ? binder.DoesNotFit(at, Type) : binder.Bind(this, payload, false, out value);
	}

	/// <summary>Writes a value that is not null.</summary>
	/// <param name="writer">The writer.</param>
	/// <param name="value">The object.</param>
	/// <param name="depth">The level the value stands on.</param>
	/// <returns>The data.</returns>
	internal abstract LodeNode Write(LodeNodeWriter writer, object value, int depth);

	/// <summary>Writes the payload of a tag that names this type.</summary>
	/// <param name="writer">The writer.</param>
	/// <param name="value">The object.</param>
	/// <param name="depth">The level the value stands on.</param>
	/// <returns>The payload, or <see langword="null"/> for a unit value.</returns>
	internal virtual LodeNode? WritePayload(LodeNodeWriter writer, object value, int depth)
		=> Write(writer, value, depth);

	/// <summary>Binds an untagged value that is not null.</summary>
	/// <param name="binder">The binder.</param>
	/// <param name="node">The value.</param>
	/// <param name="value">The object.</param>
	/// <returns><see langword="true"/> without an error.</returns>
	private protected virtual bool TryBindValue(LodeBinder binder, LodeNode node, out object? value)
	{
		value = null;
		return binder.DoesNotFit(node, Type);
	}
}
