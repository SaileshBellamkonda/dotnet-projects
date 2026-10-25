// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// An <see cref="ISecretsContributor"/> of a test protocol that supplies the values it was given, and counts how often it was asked.
/// </summary>
/// <param name="secrets">The values <see cref="GetSecrets"/> supplies; the values can be changed between two calls through <see cref="Secrets"/>.</param>
internal sealed class FixedSecretsContributor(params IEnumerable<string?> secrets) : ISecretsContributor
{
	private int _calls;

	/// <summary>Gets or sets the values the next call supplies.</summary>
	/// <value>The values; they are supplied as they are, a <see langword="null"/> one included.</value>
	public string?[] Secrets { get; set; } = [.. secrets];

	/// <summary>Gets how often <see cref="GetSecrets"/> was called.</summary>
	/// <value>The number of calls.</value>
	public int Calls => Volatile.Read(ref _calls);

	/// <inheritdoc/>
	public IEnumerable<string?> GetSecrets()
	{
		_ = Interlocked.Increment(ref _calls);
		return Secrets;
	}
}
