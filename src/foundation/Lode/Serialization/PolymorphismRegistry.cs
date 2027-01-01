// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The metadata of a base type with a closed registry.
/// </summary>
/// <typeparam name="TBase">The base type.</typeparam>
internal sealed class PolymorphismRegistry<TBase> : LodeTypeInfo<TBase>
	where TBase : class
{
	private readonly LodeRegistryEntry[] _entries;
	private readonly LodeTagSwitch _tagSwitch;
	private readonly int _default;
	private Dictionary<Type, int>? _types;

	/// <summary>Initializes a registry.</summary>
	/// <param name="entries">The entries.</param>
	/// <param name="tagSwitch">Finds the entry of a tag.</param>
	/// <param name="defaultEntry">The index of the default entry, or -1.</param>
	public PolymorphismRegistry(IReadOnlyList<LodeRegistryEntry> entries, LodeTagSwitch tagSwitch, int defaultEntry)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(defaultEntry, -1);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(defaultEntry, entries.Count);
		_entries = [.. entries];
		_tagSwitch = tagSwitch;
		_default = defaultEntry;
	}

	/// <inheritdoc/>
	internal override bool TryBind(LodeBinder binder, LodeNode node, out object? value)
	{
		value = null;
		if (node is LodeTagged tagged)
		{
			int entry = Find(tagged.Name);
			return entry < 0
				? binder.Unregistered(tagged, Type)
				: _entries[entry].Info().TryBindPayload(binder, tagged.Payload, tagged, out value);
		}

		return _default < 0
			? binder.Fail(DiagnosticCodes.GBLD0307, node, DisplayName)
			: _entries[_default].Info().TryBindPayload(binder, node, node, out value);
	}

	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object value, int depth)
	{
		if (!Types().TryGetValue(value.GetType(), out int entry))
		{
			throw new InvalidOperationException($"The registry of '{DisplayName}' does not hold the runtime type of the value.");
		}

		bool omit = writer.Mode == WriterMode.Minimal && entry == _default;
		LodeNode? payload = _entries[entry].Info().WritePayload(writer, value, omit ? depth : depth + 1);
		if (omit && payload is not (null or LodeNull or LodeTagged))
		{
			return payload;
		}

		if (payload is not null)
		{
			writer.Enter(depth + 1);
		}

		return new LodeTagged(_entries[entry].Tag, payload);
	}

	private int Find(string tag)
	{
		int length = Encoding.UTF8.GetByteCount(tag);
		Span<byte> utf8 = length <= 256 ? stackalloc byte[256] : new byte[length];
		return _tagSwitch(utf8[..Encoding.UTF8.GetBytes(tag, utf8)]);
	}

	private Dictionary<Type, int> Types()
	{
		if (_types is null)
		{
			Dictionary<Type, int> types = [];
			for (int entry = 0; entry < _entries.Length; entry++)
			{
				types.Add(_entries[entry].Info().Type, entry);
			}

			_types = types;
		}

		return _types;
	}
}
