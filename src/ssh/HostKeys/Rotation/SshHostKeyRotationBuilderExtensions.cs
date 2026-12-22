// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Rotation;

/// <summary>
/// Turns host key rotation on. Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// A server advertises its plain host keys after authentication and proves them on request. A client asks for proof of
/// the listed keys it does not know and adds them to its known hosts once every signature holds. The server names and
/// the vendor names that came before them are both understood.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-hostkey-update-02 section 2.
/// </para>
/// </remarks>
public static class SshHostKeyRotationBuilderExtensions
{
	/// <summary>Adds rotation to a client or a server.</summary>
	/// <typeparam name="TBuilder">A client or a server builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The assembly or package that turns it on.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static TBuilder AddHostKeyRotation<TBuilder>(this TBuilder builder, string owner, Action<SshHostKeyRotationOptions>? configure = null)
		where TBuilder : ISshBuilder => throw new NotImplementedException();
}
