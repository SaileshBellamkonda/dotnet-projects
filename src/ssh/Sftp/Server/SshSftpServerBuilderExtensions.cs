// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Sftp.Server.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// The verbs that add the SFTP server to a server and change what it is made of.
/// </summary>
/// <remarks>
/// <para>
/// The server runs the subsystem only when <see cref="SshSftpServerOptions.Enabled"/> is set and a file system is
/// registered. Every path the client names is resolved by the file system and then put to the path policies added to the
/// server with <c>AddPathPolicy</c>, which deny what none of them allows; with no policy every path is denied. Without a
/// quota ledger of its own the server counts with <see cref="SshSftpQuotaLedger"/>, and without a bandwidth limiter of its
/// own it delays with <see cref="SshSftpBandwidthLimiter"/>, on the <see cref="TimeProvider"/> of the services when
/// there is one.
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

	/// <summary>The seam of the bandwidth limiter, one of which serves the server.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string BANDWIDTH_LIMITER_SEAM = "sftp-bandwidth-limiter";

	private const string OPTIONS_KEY = "options";

	// Who the built-in extensions are recorded as, so that one of a consumer cannot take their place by accident.
	private const string LIBRARY = "GoldBull.Ssh.Sftp.Server";

	/// <summary>Adds the <c>sftp</c> subsystem with the standard extensions. It stays off unless the settings enable it.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes the settings; <see langword="null"/> keeps the defaults.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope or the owner is <see langword="null"/>, or the owner is blank.</exception>
	public static ISshChannelsBuilder AddSftpServer(this ISshChannelsBuilder scope, string owner, Action<SshSftpServerOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		string? name = scope.Name;
		OptionsBuilder<SshSftpServerOptions> settings = scope.Services.AddOptions<SshSftpServerOptions>(name ?? Options.DefaultName);

		if (configure is not null)
		{
			_ = settings.Configure(configure);
		}

		// The built-in ones, unless others are used before or after.
		AddDefault<ISshSftpQuotaLedger>(scope, static _ => new SshSftpQuotaLedger());
		AddDefault<ISshSftpBandwidthLimiter>(scope, static provider => new SshSftpBandwidthLimiter(provider.GetService<TimeProvider>()));
		scope.Services.TryAddSingleton<SshSftpQuotaGates>();
		AddDefault<ISshAccountService>(scope, provider => new SshSftpAccountFileService(provider, name));

		SshSftpExtensionCatalog catalog = SshSftpExtensionCatalog.For(scope.Services);
		_ = settings
			.Validate(IsServable, "A limit of the SFTP server is zero or negative, or its range of versions is not one from 3 to 6.")
			.Validate<IServiceProvider>(
				(_, services) => catalog.IsSound(services, name),
				"An SFTP extension announces another name than it was added under, or a packet type that is taken or outside 210 to 255.")
			.ValidateOnStart();
		_ = scope.RecordFeature(SshSftpFeatureSeams.SERVER_OPTIONS, OPTIONS_KEY, SshFeatureAction.Added, SshFeatureScope.Builder, owner);

		// Only the first time, so that adding the server again brings back nothing that was removed.
		if (catalog.TakesStandard(name))
		{
			foreach (string extension in SshSftpExtensionNames.BuiltIn)
			{
				if (SshFeatureOperations.Add(scope, LIBRARY, SshSftpFeatureSeams.EXTENSION, extension, SshFeatureScope.Builder))
				{
					catalog.Add(name, extension);
				}
			}
		}

		if (scope.Role == SshBuilderRole.Server)
		{
			_ = new ServerBuilder(scope.Services, name).AddMiddlewareContext<SshSftpMiddlewareContext>();
		}

		return scope.AddSubsystem(owner, SshSftpSubsystem.NAME, provider => new SshSftpSubsystem(provider, name));
	}

	/// <summary>Uses a provider for the file system of each session, in place of any used before.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="provider">The provider.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or the owner is blank.</exception>
	public static ISshChannelsBuilder UseSftpFileSystem(this ISshChannelsBuilder scope, string owner, ISshSftpFileSystemProvider provider)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentNullException.ThrowIfNull(provider);

		Type type = provider.GetType();

		return Select(scope, owner, type.FullName ?? type.Name, ServiceDescriptor.KeyedSingleton(scope.Name, provider));
	}

	/// <summary>Uses a file system provider that the container makes.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the registration.</param>
	/// <param name="factory">Makes the provider.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or a name is blank.</exception>
	public static ISshChannelsBuilder UseSftpFileSystem(this ISshChannelsBuilder scope, string owner, string name, Func<IServiceProvider, ISshSftpFileSystemProvider> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		ServiceDescriptor registration = scope.Name is null
			? ServiceDescriptor.Singleton(factory)
			: ServiceDescriptor.KeyedSingleton<ISshSftpFileSystemProvider>(scope.Name, (provider, _) => factory(provider));

		return Select(scope, owner, name, registration);
	}

	/// <summary>Uses <see cref="SshSftpLocalFileSystemProvider"/> on a folder.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="rootDirectory">The folder the files are confined to.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when an argument is <see langword="null"/>, the owner is blank, or the folder is not a full path to an existing
	/// folder.
	/// </exception>
	public static ISshChannelsBuilder UseSftpLocalFileSystem(this ISshChannelsBuilder scope, string owner, string rootDirectory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		return scope.UseSftpFileSystem(owner, new SshSftpLocalFileSystemProvider(rootDirectory));
	}

	/// <summary>Uses <see cref="SshSftpLocalFileSystemProvider"/> with a folder for each user.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="rootDirectoryOfUser">
	/// Gives the folder of a user name, as a full path to a folder that exists. It is asked for each session. A user name
	/// can hold path separators and <c>..</c>, so it must not be put into a path unchecked.
	/// </param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or the owner is blank.</exception>
	/// <remarks>
	/// <para>
	/// A quota counts the whole folder a user is served, so it counts what one user holds only when no other user is served
	/// that folder or one inside it.
	/// </para>
	/// </remarks>
	public static ISshChannelsBuilder UseSftpLocalFileSystem(this ISshChannelsBuilder scope, string owner, Func<string, string> rootDirectoryOfUser)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		return scope.UseSftpFileSystem(owner, new SshSftpLocalFileSystemProvider(rootDirectoryOfUser));
	}

	/// <summary>Adds an extension under the name it announces.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="handler">The extension.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or the owner is blank.</exception>
	/// <remarks>
	/// <para>
	/// A name that is not one of the standard extensions has to be <c>name@domain</c>, or the host does not start. One the
	/// server serves itself has to be removed before it is added.
	/// </para>
	/// </remarks>
	public static ISshChannelsBuilder AddSftpExtension(this ISshChannelsBuilder scope, string owner, ISshSftpExtensionHandler handler)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentNullException.ThrowIfNull(handler);

		// Blank when the handler names nothing, which is reported like any name that cannot be used.
		string name = handler.Announcement.Name ?? "";

		if (Admits(scope, owner, name, handler))
		{
			SshSftpExtensionCatalog.For(scope.Services).Add(scope.Name, name, handler);
		}

		return scope;
	}

	/// <summary>Adds an extension that the container makes.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name the extension announces.</param>
	/// <param name="factory">Makes the extension.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or a name is blank.</exception>
	public static ISshChannelsBuilder AddSftpExtension(this ISshChannelsBuilder scope, string owner, string name, Func<IServiceProvider, ISshSftpExtensionHandler> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		if (Admits(scope, owner, name, factory))
		{
			object key = new();
			_ = scope.Services.AddKeyedSingleton<ISshSftpExtensionHandler>(key, (provider, _) => factory(provider));
			SshSftpExtensionCatalog.For(scope.Services).Add(scope.Name, name, serviceKey: key);
		}

		return scope;
	}

	/// <summary>Removes an extension, standard or added, so that it is neither announced nor answered.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the extension, such as <c>copy-data</c>.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or a name is blank.</exception>
	/// <remarks>
	/// <para>
	/// It removes what is there when it is called, so it comes after <see cref="AddSftpServer"/> for a standard extension.
	/// </para>
	/// </remarks>
	public static ISshChannelsBuilder RemoveSftpExtension(this ISshChannelsBuilder scope, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		if (SshFeatureOperations.Remove(scope, owner, SshSftpFeatureSeams.EXTENSION, name, SshFeatureScope.Builder))
		{
			SshSftpExtensionCatalog.For(scope.Services).Remove(scope.Name, name);
		}

		return scope;
	}

	/// <summary>Uses a ledger to count for quotas, in place of the built-in one.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="ledger">The ledger.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or the owner is blank.</exception>
	public static ISshChannelsBuilder UseSftpQuotaLedger(this ISshChannelsBuilder scope, string owner, ISshSftpQuotaLedger ledger) =>
		UseOne(scope, owner, QUOTA_LEDGER_SEAM, ledger);

	/// <summary>Uses a limiter for the bandwidth, in place of the built-in one.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="limiter">The limiter.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/>, or the owner is blank.</exception>
	public static ISshChannelsBuilder UseSftpBandwidthLimiter(this ISshChannelsBuilder scope, string owner, ISshSftpBandwidthLimiter limiter) =>
		UseOne(scope, owner, BANDWIDTH_LIMITER_SEAM, limiter);

	private static void AddDefault<T>(ISshChannelsBuilder scope, Func<IServiceProvider, T> factory)
		where T : class
	{
		if (scope.Name is null)
		{
			scope.Services.TryAddSingleton(factory);
		}
		else
		{
			scope.Services.TryAddKeyedSingleton<T>(scope.Name, (provider, _) => factory(provider));
		}
	}

	// A server has one of these: the one chosen last.
	private static ISshChannelsBuilder UseOne<T>(ISshChannelsBuilder scope, string owner, string seam, T item)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentNullException.ThrowIfNull(item);

		Type type = item.GetType();
		bool replaced = SshFeatureRecording.Effective(scope).Any(record => record.Seam == seam && record.BuilderName == scope.Name);
		SshFeatureAction action = replaced ? SshFeatureAction.Replaced : SshFeatureAction.Selected;
		_ = scope.RecordFeature(seam, type.FullName ?? type.Name, action, SshFeatureScope.Builder, owner);
		_ = scope.Services.RemoveAllKeyed<T>(scope.Name);
		scope.Services.Add(ServiceDescriptor.KeyedSingleton(scope.Name, item));

		return scope;
	}

	private static bool IsServable(SshSftpServerOptions options) =>
		options is { MaximumOpenHandles: > 0, MaximumOutstandingRequests: > 0, BandwidthBurstBytes: >= 0, MinimumVersion: >= 3, MaximumVersion: <= 6 }
			&& options.MinimumVersion <= options.MaximumVersion
			&& options.MaximumBytesPerSecondPerSession is null or > 0
			&& options.MaximumBytesPerSecondPerUser is null or > 0
			&& options.MaximumBytesPerUser is null or > 0
			&& options.MaximumFilesPerUser is null or > 0;

	// Records an added extension; true when the caller registers it.
	private static bool Admits(ISshChannelsBuilder scope, string owner, string name, object item)
	{
		if (!SshSftpExtensionNames.CanBeAdded(name))
		{
			_ = scope.RecordFinding(
				SshSftpFeatureSeams.EXTENSION,
				string.IsNullOrWhiteSpace(name) ? "(blank)" : name,
				SshFeatureSeverity.Problem,
				"An extension that the drafts do not define is named name@domain.",
				owner);

			return false;
		}

		return SshFeatureOperations.Add(scope, owner, SshSftpFeatureSeams.EXTENSION, name, SshFeatureScope.Builder, item);
	}

	// A server has one file system: the one chosen last.
	private static ISshChannelsBuilder Select(ISshChannelsBuilder scope, string owner, string key, ServiceDescriptor registration)
	{
		bool replaced = SshFeatureRecording.Effective(scope).Any(record => record.Seam == SshSftpFeatureSeams.FILE_SYSTEM && record.BuilderName == scope.Name);
		SshFeatureAction action = replaced ? SshFeatureAction.Replaced : SshFeatureAction.Selected;
		_ = scope.RecordFeature(SshSftpFeatureSeams.FILE_SYSTEM, key, action, SshFeatureScope.Builder, owner);
		_ = scope.Services.RemoveAllKeyed<ISshSftpFileSystemProvider>(scope.Name);
		scope.Services.Add(registration);

		return scope;
	}

	// The server of the scope, for the verbs that take a server.
	private sealed record ServerBuilder(IServiceCollection Services, string? Name) : ISshServerBuilder;
}
