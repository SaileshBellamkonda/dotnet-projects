// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization.Converters;

/// <summary>
/// The text form of the keys of a dictionary whose keys are no strings. A key is read only as it is written.
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <remarks>
/// <para>
/// Supports the code that the source generator emits. It is not for direct use.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class LodeKeyInfo<TKey>
	where TKey : notnull
{
	private readonly ScalarReader<string, TKey> _read;
	private readonly Func<TKey, string> _write;

	internal LodeKeyInfo(ScalarReader<string, TKey> read, Func<TKey, string> write)
	{
		_read = read;
		_write = write;
	}

	internal bool TryRead(string text, [MaybeNullWhen(false)] out TKey key)
		=> _read(text, out key);

	internal string Write(TKey key)
		=> _write(key);
}
