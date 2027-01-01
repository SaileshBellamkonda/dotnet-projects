// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Settings;

/// <summary>
/// Represents how builds and tests are run.
/// </summary>
public sealed record ExecutionSettings
{
	/// <summary>Gets the command that every build and test runs through.</summary>
	/// <value>The program followed by its arguments, never a shell string; empty by default.</value>
	/// <exception cref="ArgumentException">Thrown when the program is blank or an argument is <see langword="null"/>.</exception>
	public IReadOnlyList<string> CommandPrefix
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			string[] copy = [.. value];
			if (copy.Length > 0 && (string.IsNullOrWhiteSpace(copy[0]) || copy.Contains(null)))
			{
				throw new ArgumentException("The program must not be blank and no argument may be null.", nameof(value));
			}

			field = copy;
		}
	} = [];

	/// <summary>Gets the parallelism cap of builds and tests.</summary>
	/// <value>The cap, at least 1, or <see langword="null"/> for no cap.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is below 1.</exception>
	public int? MaxParallelism
	{
		get;
		init
		{
			if (value is int cap)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(cap, 1, nameof(value));
			}

			field = value;
		}
	}

	/// <summary>Gets the build configuration.</summary>
	/// <value>The configuration name; <c>Debug</c> by default.</value>
	/// <exception cref="ArgumentException">Thrown when the value is blank.</exception>
	public string Configuration
	{
		get;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			field = value;
		}
	} = "Debug";
}
