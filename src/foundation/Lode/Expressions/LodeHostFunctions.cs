// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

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
	private const string PREFIX = "host.";

	private readonly ConcurrentDictionary<string, LodeHostFunction> _functions = new(StringComparer.Ordinal);

	/// <summary>Registers a function.</summary>
	/// <param name="name">The name, which starts with <c>host.</c> and goes on after it.</param>
	/// <param name="function">The function.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the name has no <c>host.</c> prefix or is registered already.</exception>
	public void Register(string name, LodeHostFunction function)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(function);
		if (name.Length <= PREFIX.Length || !name.StartsWith(PREFIX, StringComparison.Ordinal))
		{
			throw new ArgumentException("The name of a function starts with host. and goes on after it.", nameof(name));
		}

		if (!_functions.TryAdd(name, function))
		{
			throw new ArgumentException("The function is registered already.", nameof(name));
		}
	}

	/// <summary>Looks a function up.</summary>
	/// <param name="name">The name.</param>
	/// <param name="function">The function.</param>
	/// <returns><see langword="true"/> when the name is registered.</returns>
	internal bool TryGet(string name, [NotNullWhen(true)] out LodeHostFunction? function)
		=> _functions.TryGetValue(name, out function);
}
