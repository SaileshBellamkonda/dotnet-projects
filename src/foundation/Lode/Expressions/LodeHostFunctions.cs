// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Expressions;

/// <summary>
/// The functions of the program that documents may call.
/// </summary>
/// <remarks>
/// <para>
/// Every name starts with <c>host.</c>, so that a function of the program never replaces one of the language.
/// </para>
/// </remarks>
public sealed class LodeHostFunctions
{
	/// <summary>Registers a function.</summary>
	/// <param name="name">The name, which starts with <c>host.</c> and goes on after it.</param>
	/// <param name="function">The function.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the name has no <c>host.</c> prefix or is registered already.</exception>
	public void Register(string name, LodeHostFunction function)
		=> throw new NotImplementedException();
}
