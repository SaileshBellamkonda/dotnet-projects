// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// The verbs that add the SFTP server to a server and change what it is made of.
/// </summary>
/// <remarks>
/// <para>
/// The server runs the subsystem only when <see cref="SshSftpServerOptions.Enabled"/> is set and a file system is
/// registered. Every path the client names is resolved by the file system and then put to the path policies of the server,
/// which deny what none of them allows. Without a quota ledger of its own the server counts with
/// <see cref="SshSftpQuotaLedger"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshSftpServerBuilderExtensions
{
	/// <summary>The seam of the quota ledger, one of which serves the server.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string QUOTA_LEDGER_SEAM = "sftp-quota-ledger";

	/// <summary>Adds the <c>sftp</c> subsystem with the standard extensions. It stays off unless the settings enable it.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes the settings; <see langword="null"/> keeps the defaults.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope or the owner is <see langword="null"/>, or the owner is blank.</exception>
	public static ISshChannelsBuilder AddSftpServer(this ISshChannelsBuilder scope, string owner, Action<SshSftpServerOptions>? configure = null) => throw new NotImplementedException();

	/// <summary>Uses a provider for the file system of each session, in place of any used before.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="provider">The provider.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or the owner is blank.</exception>
	public static ISshChannelsBuilder UseSftpFileSystem(this ISshChannelsBuilder scope, string owner, ISshSftpFileSystemProvider provider) => throw new NotImplementedException();

	/// <summary>Uses a file system provider that the container makes.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the registration.</param>
	/// <param name="factory">Makes the provider.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or a name is blank.</exception>
	public static ISshChannelsBuilder UseSftpFileSystem(this ISshChannelsBuilder scope, string owner, string name, Func<IServiceProvider, ISshSftpFileSystemProvider> factory) => throw new NotImplementedException();

	/// <summary>Uses <see cref="SshSftpLocalFileSystemProvider"/> on a folder.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="rootDirectory">The folder the files are confined to.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when an argument is <see langword="null"/>, the owner is blank, or the folder is not a full path to an existing
	/// folder.
	/// </exception>
	public static ISshChannelsBuilder UseSftpLocalFileSystem(this ISshChannelsBuilder scope, string owner, string rootDirectory) => throw new NotImplementedException();

	/// <summary>Adds an extension under the name it announces.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="handler">The extension.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or the owner is blank.</exception>
	/// <remarks>
	/// <para>
	/// A name that is not one of the standard extensions has to be <c>name@domain</c>, or the host does not start.
	/// </para>
	/// </remarks>
	public static ISshChannelsBuilder AddSftpExtension(this ISshChannelsBuilder scope, string owner, ISshSftpExtensionHandler handler) => throw new NotImplementedException();

	/// <summary>Adds an extension that the container makes.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name the extension announces.</param>
	/// <param name="factory">Makes the extension.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or a name is blank.</exception>
	public static ISshChannelsBuilder AddSftpExtension(this ISshChannelsBuilder scope, string owner, string name, Func<IServiceProvider, ISshSftpExtensionHandler> factory) => throw new NotImplementedException();

	/// <summary>Removes an extension, standard or added, so that it is neither announced nor answered.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the extension, such as <c>copy-data</c>.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or a name is blank.</exception>
	public static ISshChannelsBuilder RemoveSftpExtension(this ISshChannelsBuilder scope, string owner, string name) => throw new NotImplementedException();

	/// <summary>Uses a ledger to count for quotas, in place of the built-in one.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="ledger">The ledger.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or the owner is blank.</exception>
	public static ISshChannelsBuilder UseSftpQuotaLedger(this ISshChannelsBuilder scope, string owner, ISshSftpQuotaLedger ledger) => throw new NotImplementedException();
}
