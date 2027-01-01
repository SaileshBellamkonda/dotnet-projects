// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Reads the options of a verb: names that each take one value, possibly repeated, and what follows <c>--</c>.
/// </summary>
internal sealed class ArgumentReader
{
	private readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);

	/// <summary>
	/// Reads the arguments.
	/// </summary>
	/// <param name="arguments">The arguments after the verb.</param>
	/// <param name="names">The option names the verb knows.</param>
	/// <exception cref="ArgumentException">Thrown for an unknown name or a name without a value.</exception>
	public ArgumentReader(IReadOnlyList<string> arguments, params ReadOnlySpan<string> names)
	{
		ArgumentNullException.ThrowIfNull(arguments);

		for (int index = 0; index < arguments.Count; index++)
		{
			string name = arguments[index];
			if (name == "--")
			{
				Rest = [.. arguments.Skip(index + 1)];
				return;
			}

			if (!names.Contains(name))
			{
				throw new ArgumentException($"Unknown argument '{name}'.");
			}

			if (++index == arguments.Count)
			{
				throw new ArgumentException($"'{name}' needs a value.");
			}

			if (!_values.TryGetValue(name, out List<string>? values))
			{
				_values[name] = values = [];
			}

			values.Add(arguments[index]);
		}
	}

	/// <summary>
	/// Gets what follows <c>--</c>.
	/// </summary>
	/// <value>The arguments; empty when there was no <c>--</c>.</value>
	public IReadOnlyList<string> Rest { get; } = [];

	/// <summary>
	/// Gets every value of an option.
	/// </summary>
	/// <param name="name">The option name.</param>
	/// <returns>The values in the order given.</returns>
	public IReadOnlyList<string> All(string name) => _values.TryGetValue(name, out List<string>? values) ? values : [];

	/// <summary>
	/// Gets the last value of an option.
	/// </summary>
	/// <param name="name">The option name.</param>
	/// <returns>The value, or <see langword="null"/> when the option was not given.</returns>
	public string? Last(string name) => _values.TryGetValue(name, out List<string>? values) ? values[^1] : null;

	/// <summary>
	/// Gets the value of an option that must be given.
	/// </summary>
	/// <param name="name">The option name.</param>
	/// <returns>The value.</returns>
	/// <exception cref="ArgumentException">Thrown when the option was not given.</exception>
	public string Required(string name) => Last(name) ?? throw new ArgumentException($"'{name}' is needed.");
}
