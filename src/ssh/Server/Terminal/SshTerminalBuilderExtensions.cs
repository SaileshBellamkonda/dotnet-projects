// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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
	private const string NAME = "terminal";

	/// <summary>Installs the terminal handler of the running system for shells and commands.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that installs it.</param>
	/// <param name="configure">Changes its settings, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	/// <exception cref="PlatformNotSupportedException">Thrown on a system other than Linux and Windows.</exception>
	public static ISshServerBuilder UseTerminalHandler(this ISshServerBuilder builder, string owner, Action<SshTerminalOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException("The terminal handler runs on Linux and Windows.");
		}

		builder.UseShellHandler(owner, NAME, services => (ISshShellHandler)Create(services, configure));

		return builder.UseCommandHandler(owner, NAME, services => (ISshCommandHandler)Create(services, configure));
	}

	private static object Create(IServiceProvider services, Action<SshTerminalOptions>? configure)
	{
		SshTerminalOptions options = new();
		configure?.Invoke(options);
		ILoggerFactory? loggers = services.GetService<ILoggerFactory>();

		return OperatingSystem.IsWindows()
			? new SshWindowsTerminalHandler(options, loggers)
			: OperatingSystem.IsLinux()
				? new SshLinuxTerminalHandler(options, loggers)
				: throw new PlatformNotSupportedException("The terminal handler runs on Linux and Windows.");
	}
}
