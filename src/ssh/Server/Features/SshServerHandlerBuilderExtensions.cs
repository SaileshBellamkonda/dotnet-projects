// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The verbs of the listener, host keys and session handlers.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshServerHandlerBuilderExtensions
{
	/// <summary>Adds a host key.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="signer">The signer of the host key.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddHostKey(this ISshServerBuilder builder, string owner, string name, ISshSigner signer) => throw new NotImplementedException();

	/// <summary>Adds a host key that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddHostKey(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshSigner> factory) => throw new NotImplementedException();

	/// <summary>Removes a host key or a host key provider.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder RemoveHostKey(this ISshServerBuilder builder, string owner, string name) => throw new NotImplementedException();

	/// <summary>Adds a provider of host keys.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="provider">What is added.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddHostKeyProvider(this ISshServerBuilder builder, string owner, string name, ISshHostKeyProvider provider) => throw new NotImplementedException();

	/// <summary>Adds a provider of host keys that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddHostKeyProvider(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshHostKeyProvider> factory) => throw new NotImplementedException();

	/// <summary>Adds what gives environment variables to the programs of a session.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="source">What is added.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddSessionEnvironment(this ISshServerBuilder builder, string owner, string name, ISshSessionEnvironmentSource source) => throw new NotImplementedException();

	/// <summary>Adds what gives environment variables to sessions, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddSessionEnvironment(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshSessionEnvironmentSource> factory) => throw new NotImplementedException();

	/// <summary>Selects what starts shells.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="handler">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseShellHandler(this ISshServerBuilder builder, string owner, ISshShellHandler handler) => throw new NotImplementedException();

	/// <summary>Selects what starts shells, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseShellHandler(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshShellHandler> factory) => throw new NotImplementedException();

	/// <summary>Selects what starts commands.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="handler">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseCommandHandler(this ISshServerBuilder builder, string owner, ISshCommandHandler handler) => throw new NotImplementedException();

	/// <summary>Selects what starts commands, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseCommandHandler(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshCommandHandler> factory) => throw new NotImplementedException();

	/// <summary>Changes the limits of sessions.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UpdateSessionOptions(this ISshServerBuilder builder, string owner, Action<SshServerSessionOptions> update) => throw new NotImplementedException();

	/// <summary>Selects what listens for connections, in place of the built-in TCP listener.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="listener">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseListener(this ISshServerBuilder builder, string owner, ISshServerListenerFactory listener) => throw new NotImplementedException();

	/// <summary>Selects what listens for connections, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseListener(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshServerListenerFactory> factory) => throw new NotImplementedException();

	/// <summary>Changes where the built-in listener listens.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UpdateListenOptions(this ISshServerBuilder builder, string owner, Action<SshServerListenOptions> update) => throw new NotImplementedException();
}
