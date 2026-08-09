// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Says which preference changed.
/// </summary>
/// <param name="keyNamespace">The namespace of the preference.</param>
/// <param name="name">The name of the preference.</param>
/// <param name="removed">Whether the preference was removed.</param>
/// <param name="external">Whether the change was made elsewhere, such as in another tab.</param>
/// <remarks>
/// <para>
/// It carries no value: whoever wants it reads it with the key, which knows its type.
/// </para>
/// </remarks>
public sealed class UiPreferenceChangedEventArgs(string keyNamespace, string name, bool removed, bool external) : EventArgs
{
	/// <summary>Gets the namespace of the preference.</summary>
	/// <value>The <see cref="UiPreferenceKey{T}.Namespace"/> of its key.</value>
	public string Namespace { get; } = keyNamespace;

	/// <summary>Gets the name of the preference.</summary>
	/// <value>The <see cref="UiPreferenceKey{T}.Name"/> of its key.</value>
	public string Name { get; } = name;

	/// <summary>Gets a value indicating whether the preference was removed.</summary>
	/// <value><see langword="true"/> when it is gone; <see langword="false"/> when it has a new value.</value>
	public bool Removed { get; } = removed;

	/// <summary>Gets a value indicating whether the change was made elsewhere.</summary>
	/// <value>
	/// <see langword="true"/> when another scope made it, such as another tab; <see langword="false"/> when this store did.
	/// </value>
	public bool External { get; } = external;
}
