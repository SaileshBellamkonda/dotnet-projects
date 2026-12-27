// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Server.Separation;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Features;

/// <summary>The verb of a host key that the server reads from a file, and so knows the file of.</summary>
/// <remarks>
/// <para>
/// Internal while separation, whose start check looks at these files, is.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshServerHostKeyFiles
{
	/// <summary>Adds the host key of a private key file.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="path">The file, which a separated server requires to be root's alone.</param>
	/// <param name="passphrase">
	/// The passphrase of an encrypted file; it is read when the server starts and has to stay unchanged until then.
	/// </param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or the owner or the path is blank.</exception>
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

		_ = builder.AddHostKey(owner, name, provider => Read(
			full,
			server is null ? provider.GetRequiredService<ISshRegistry>() : provider.GetRequiredKeyedService<ISshRegistry>(server),
			passphrase.Span));
		// Every path is kept: a second file under one name does not take the place of the first key, and which of the two is
		// loaded is decided by the registration alone.
		_ = builder.Services.Configure<SshServerSeparationOptions>(server ?? Options.DefaultName, options => options.AddedKeyFiles.Add(full));

		return builder;
	}

	// The bytes and the text of the file are erased; the key holds what it needs.
	private static ISshPrivateKey Read(string path, ISshRegistry registry, ReadOnlySpan<char> passphrase)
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
