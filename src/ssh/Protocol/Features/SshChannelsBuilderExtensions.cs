// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The verbs of subsystems.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.5.
/// </para>
/// </remarks>
public static class SshChannelsBuilderExtensions
{
	/// <summary>Adds a subsystem.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="subsystem">The subsystem.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshChannelsBuilder AddSubsystem(this ISshChannelsBuilder scope, string owner, ISshSubsystem subsystem) => throw new NotImplementedException();

	/// <summary>Removes a subsystem.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the subsystem.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder RemoveSubsystem(this ISshChannelsBuilder scope, string owner, string name) => throw new NotImplementedException();
}
