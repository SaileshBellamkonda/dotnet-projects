// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

using GoldBull.Ssh.Server.Separation.FrontEnd;
using GoldBull.Ssh.Server.Separation.Launch;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Listens for the connections of a front end process, in place of a network listener.</summary>
/// <remarks>
/// <para>
/// Select it with <c>UseListener</c>. It serves a separated server only, on Linux, and the server does not start otherwise.
/// A front end connects with <see cref="SshFrontEndRelay"/>.
/// </para>
/// <para>The calls are those of the manual pages unix(7) and chown(2).</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public sealed class SshFrontEndFeedListenerFactory : ISshServerListenerFactory
{
	private readonly SshFrontEndFeedOptions _options;
	private readonly ILogger? _logger;

	/// <summary>Initializes a new instance of the <see cref="SshFrontEndFeedListenerFactory"/> class.</summary>
	/// <param name="options">The settings of the feed.</param>
	/// <param name="logger">Where refused peers are logged, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshFrontEndFeedListenerFactory(SshFrontEndFeedOptions options, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options;
		_logger = logger;
	}

	/// <summary>Gets the name of the account the front end runs as.</summary>
	internal string FrontEndAccount => _options.FrontEndAccount;

	/// <inheritdoc />
	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (OperatingSystem.IsWindows())
		{
			return ValueTask.FromResult<ISshServerListener>(ListenPipe());
		}

		if (!OperatingSystem.IsLinux())
		{
			throw new PlatformNotSupportedException("The front end feed runs on Linux and Windows.");
		}

		return ValueTask.FromResult<ISshServerListener>(Listen());
	}

	[SupportedOSPlatform("windows")]
	private SshWindowsFrontEndListener ListenPipe()
	{
		string name = _options.SocketPath;

		if (!name.StartsWith(SshWindowsFrontEndListener.PREFIX, StringComparison.OrdinalIgnoreCase)
			|| name.Length == SshWindowsFrontEndListener.PREFIX.Length)
		{
			throw new InvalidOperationException($"The front end feed needs a pipe of this computer, as {SshWindowsFrontEndListener.PREFIX}<name>.");
		}

		if (_options.MaximumConnections < 1)
		{
			throw new InvalidOperationException("The front end feed needs room for at least one connection.");
		}

		return new SshWindowsFrontEndListener(name, FrontEndSid(_options.FrontEndAccount), _options.MaximumConnections, _logger);
	}

	// The list of the pipe admits this account, so it is one account and not that of the server or of the network processes.
	[SupportedOSPlatform("windows")]
	internal static SecurityIdentifier FrontEndSid(string account)
	{
		SecurityIdentifier? sid = null;

		if (!string.IsNullOrWhiteSpace(account))
		{
			try
			{
				sid = (SecurityIdentifier)new NTAccount(account).Translate(typeof(SecurityIdentifier));
			}
			catch (IdentityNotMappedException)
			{
				sid = null;
			}
		}

		if (sid is null)
		{
			throw new InvalidOperationException($"The front end account '{account}' does not exist.");
		}

		WellKnownSidType[] refused =
		[
			WellKnownSidType.LocalSystemSid,
			WellKnownSidType.LocalServiceSid,
			WellKnownSidType.WorldSid,
			WellKnownSidType.AuthenticatedUserSid,
			WellKnownSidType.BuiltinUsersSid,
			WellKnownSidType.BuiltinAdministratorsSid,
			WellKnownSidType.AnonymousSid,
			WellKnownSidType.InteractiveSid,
			WellKnownSidType.NetworkSid,
			WellKnownSidType.ServiceSid,
			WellKnownSidType.LocalSid,
		];

		return refused.Any(sid.IsWellKnown)
			? throw new InvalidOperationException($"The front end may not run as '{account}': give it an account of its own.")
			: sid;
	}

	[SupportedOSPlatform("linux")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener disposes the socket.")]
	private SshFrontEndListener Listen()
	{
		string path = _options.SocketPath;

		if (!Path.IsPathFullyQualified(path))
		{
			throw new InvalidOperationException("The front end feed needs an absolute socket path.");
		}

		if (_options.MaximumConnections < 1)
		{
			throw new InvalidOperationException("The front end feed needs room for at least one connection.");
		}

		if (string.IsNullOrWhiteSpace(_options.FrontEndAccount) || SshLinuxAccount.Find(_options.FrontEndAccount) is not { } account)
		{
			throw new InvalidOperationException($"The front end account '{_options.FrontEndAccount}' does not exist.");
		}

		if (account.User == 0)
		{
			throw new InvalidOperationException("The front end may not run as root.");
		}

		// Another user who can write the folder could put a socket of their own in place of this one.
		if (Environment.IsPrivilegedProcess)
		{
			List<string> failures = [];
			SshLinuxPreconditions.CheckFolder("folder of the front end feed", Path.GetDirectoryName(path)!, failures);

			if (failures.Count > 0)
			{
				throw new InvalidOperationException(failures[0]);
			}
		}

		// What a server that was killed left behind; binding fails on any other file.
		if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.Directory) == 0 && new FileInfo(path).Length == 0)
		{
			File.Delete(path);
		}

		Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

		try
		{
			socket.Bind(new UnixDomainSocketEndPoint(path));

			// Set before listening, so that nobody connects while the rights are wider.
			File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

			// -1 leaves the group as it is (chown(2)).
			if (SshSeparationNative.ChangeOwner(path, account.User, uint.MaxValue) != 0)
			{
				throw new IOException("Could not give the front end feed to its account.", Marshal.GetLastPInvokeError());
			}

			socket.Listen(512);

			return new SshFrontEndListener(socket, path, account.User, _options.MaximumConnections, _logger);
		}
		catch
		{
			socket.Dispose();

			throw;
		}
	}
}
