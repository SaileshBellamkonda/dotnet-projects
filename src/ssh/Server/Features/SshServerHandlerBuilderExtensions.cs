// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
	public static ISshServerBuilder AddHostKey(this ISshServerBuilder builder, string owner, string name, ISshSigner signer)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Add(builder, owner, SshServerHandlerFeatureSeams.HOST_KEY, name, signer);
	}

	/// <summary>Adds a host key that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddHostKey(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshSigner> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.AddFactory(builder, owner, SshServerHandlerFeatureSeams.HOST_KEY, name, factory);
	}

	/// <summary>Adds the host key of a private key file, and has a separated server check that file before it starts.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="path">The private key file. A relative path is made full against the current folder of this call.</param>
	/// <param name="passphrase">
	/// The passphrase of an encrypted file. It is read when the key is made, so it has to stay unchanged until the server
	/// has started.
	/// </param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <remarks>
	/// <para>
	/// The file is read when the server starts; a file that cannot be read then fails with an exception that names it.
	/// </para>
	/// <para>
	/// A separated server, which one with operating system accounts is, does not start unless the file and the way to it
	/// are protected: on Linux they belong to root and others have no access to the file, on Windows only SYSTEM, the
	/// administrators and TrustedInstaller can read or change it. Every file named by this method is checked, also one that
	/// a second call under the same name or <see cref="RemoveHostKey"/> left unused. A key added with
	/// <see cref="AddHostKey(ISshServerBuilder, string, string, ISshSigner)"/> has no file the server knows of, so nothing
	/// is checked for it. A server that is not separated does not check the file.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentException">
	/// Thrown when an argument is <see langword="null"/>, or the owner or the path is blank.
	/// </exception>
	public static ISshServerBuilder AddHostKeyFile(
		this ISshServerBuilder builder,
		string owner,
		string name,
		string path,
		ReadOnlyMemory<char> passphrase = default)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		string full = Path.GetFullPath(path);
		string? server = builder.Name;

		_ = builder.AddHostKey(owner, name, provider => ReadHostKey(
			full,
			server is null ? provider.GetRequiredService<ISshRegistry>() : provider.GetRequiredKeyedService<ISshRegistry>(server),
			passphrase.Span));
		// Every path is kept: a second file under one name does not take the place of the first key, and which of the two is
		// loaded is decided by the registration alone.
		_ = builder.Services.Configure<SshServerSeparationOptions>(server ?? Options.DefaultName, options => options.AddedKeyFiles.Add(full));

		return builder;
	}

	/// <summary>Removes a host key or a host key provider.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder RemoveHostKey(this ISshServerBuilder builder, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Remove(builder, owner, SshServerHandlerFeatureSeams.HOST_KEY, name);
	}

	/// <summary>Adds a provider of host keys.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="provider">What is added.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddHostKeyProvider(this ISshServerBuilder builder, string owner, string name, ISshHostKeyProvider provider)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Add(builder, owner, SshServerHandlerFeatureSeams.HOST_KEY, name, provider);
	}

	/// <summary>Adds a provider of host keys that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddHostKeyProvider(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshHostKeyProvider> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.AddFactory(builder, owner, SshServerHandlerFeatureSeams.HOST_KEY, name, factory);
	}

	/// <summary>Adds what gives environment variables to the programs of a session.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="source">What is added.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddSessionEnvironment(this ISshServerBuilder builder, string owner, string name, ISshSessionEnvironmentSource source)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Add(builder, owner, SshServerHandlerFeatureSeams.SESSION_ENVIRONMENT, name, source);
	}

	/// <summary>Adds what gives environment variables to sessions, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddSessionEnvironment(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshSessionEnvironmentSource> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.AddFactory(builder, owner, SshServerHandlerFeatureSeams.SESSION_ENVIRONMENT, name, factory);
	}

	/// <summary>Removes what gives environment variables to sessions.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder RemoveSessionEnvironment(this ISshServerBuilder builder, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Remove(builder, owner, SshServerHandlerFeatureSeams.SESSION_ENVIRONMENT, name);
	}

	/// <summary>Selects what starts shells.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="handler">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseShellHandler(this ISshServerBuilder builder, string owner, ISshShellHandler handler)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerHandlerFeatureSeams.SHELL_HANDLER, handler);
	}

	/// <summary>Selects what starts shells, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseShellHandler(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshShellHandler> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerHandlerFeatureSeams.SHELL_HANDLER, name, factory);
	}

	/// <summary>Selects what starts commands.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="handler">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseCommandHandler(this ISshServerBuilder builder, string owner, ISshCommandHandler handler)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerHandlerFeatureSeams.COMMAND_HANDLER, handler);
	}

	/// <summary>Selects what starts commands, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseCommandHandler(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshCommandHandler> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerHandlerFeatureSeams.COMMAND_HANDLER, name, factory);
	}

	/// <summary>Changes the limits of sessions.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UpdateSessionOptions(this ISshServerBuilder builder, string owner, Action<SshServerSessionOptions> update)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Update(builder, owner, SshServerHandlerFeatureSeams.SESSION_OPTIONS, update);
	}

	/// <summary>Selects what listens for connections, in place of the built-in TCP listener.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="listener">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseListener(this ISshServerBuilder builder, string owner, ISshServerListenerFactory listener)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerHandlerFeatureSeams.LISTENER, listener);
	}

	/// <summary>Selects what listens for connections, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseListener(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshServerListenerFactory> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerHandlerFeatureSeams.LISTENER, name, factory);
	}

	/// <summary>Changes where the built-in listener listens.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UpdateListenOptions(this ISshServerBuilder builder, string owner, Action<SshServerListenOptions> update)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Update(builder, owner, SshServerHandlerFeatureSeams.LISTEN_OPTIONS, update);
	}

	// The bytes and the text of the file are erased; the key holds what it needs.
	private static ISshPrivateKey ReadHostKey(string path, ISshRegistry registry, ReadOnlySpan<char> passphrase)
	{
		byte[] content;

		try
		{
			content = File.ReadAllBytes(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshKeyException($"The host key file '{path}' cannot be read.", exception);
		}

		char[] text = new char[Encoding.UTF8.GetCharCount(content)];

		try
		{
			_ = Encoding.UTF8.GetChars(content, text);

			return SshPrivateKeyFile.Parse(text, registry, passphrase);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(content);
			text.AsSpan().Clear();
		}
	}
}
