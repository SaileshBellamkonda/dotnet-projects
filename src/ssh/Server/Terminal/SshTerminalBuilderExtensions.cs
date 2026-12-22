// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>
/// The verb of the built-in terminal handler.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshTerminalBuilderExtensions
{
	/// <summary>Installs the terminal handler of the running system for shells and commands.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that installs it.</param>
	/// <param name="configure">Changes its settings, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	/// <exception cref="PlatformNotSupportedException">Thrown on a system other than Linux and Windows.</exception>
	public static ISshServerBuilder UseTerminalHandler(this ISshServerBuilder builder, string owner, Action<SshTerminalOptions>? configure = null) => throw new NotImplementedException();
}
