// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Features;

namespace GoldBull.Ssh.Resume;

/// <summary>
/// The verb of session resume.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshResumeBuilderExtensions
{
	/// <summary>Enables session resume on a client or a server.</summary>
	/// <typeparam name="TBuilder">The builder of a client or of a server.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes its settings, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <remarks>
	/// Both sides must enable it. On a client it adds <see cref="ISshResumableClient"/>.
	/// </remarks>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static TBuilder AddSessionResume<TBuilder>(this TBuilder builder, string owner, Action<SshResumeOptions>? configure = null)
		where TBuilder : ISshBuilder => throw new NotImplementedException();
}
