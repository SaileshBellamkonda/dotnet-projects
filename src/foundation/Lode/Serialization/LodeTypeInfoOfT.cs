// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The serializer metadata of one type.
/// </summary>
/// <typeparam name="T">The type.</typeparam>
public abstract class LodeTypeInfo<T> : LodeTypeInfo
{
	private protected LodeTypeInfo()
		: base(typeof(T))
	{
	}
}
