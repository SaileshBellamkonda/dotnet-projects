// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// An X display of this computer or of one it reaches, named as <c>:0</c> or <c>host:10.1</c>, with its
/// <c>MIT-MAGIC-COOKIE-1</c> secret.
/// </summary>
/// <remarks>
/// <para>
/// A name with a host is reached by TCP, display N at port 6000 plus N. A name without one, or with <c>unix</c>, is a
/// display of this computer: on Linux it is reached by the socket <c>X</c>N in <see cref="SocketDirectory"/>, on Windows
/// by TCP on the loopback address. The secret is what the display's authority entry holds; reading that entry is left to
/// the caller.
/// </para>
/// <para>
/// The display is given its secret by whoever connects, so it matters who answers. On Linux the listener of a display
/// socket has to run as the user of this process, as root or as one of <see cref="TrustedUserIds"/>. Nothing checks who
/// answers by TCP, which includes every display of Windows: while the X server of a display is not running, another
/// account of the computer can listen on its port and is then sent the secret by the next program that is forwarded.
/// Other systems than Linux have no check for a socket either, where its rights and those of its directory protect it.
/// </para>
/// <para>
/// Specification: none (GoldBull design). The ports from 6000 are those that the
/// <see href="https://www.iana.org/assignments/service-names-port-numbers/service-names-port-numbers.xhtml">service name registry of IANA</see> gives X; no source we may
/// read says how a display name is written or where a local display listens.
/// </para>
/// </remarks>
public sealed partial class SshX11Display : ISshX11Display
{
	// Longer secrets would not fit the setup that is rewritten, and no method this class speaks has one near it.
	private const int LONGEST_COOKIE = 512;

	// The calls are those of the Linux manual pages unix(7), getsockopt(2) and geteuid(2); the numbers are those of the
	// header asm-generic/socket.h, as on x64 and Arm64, and struct ucred is that of bits/socket.h. Where they are not
	// these, the answer is not three numbers and the socket is refused.
	private const int SOL_SOCKET = 1;
	private const int SO_PEERCRED = 17;

	// Gap FWD-G12.
	private readonly byte[] _cookie;
	private readonly string _host;
	private readonly int _number;

	/// <summary>Initializes a new instance of the <see cref="SshX11Display"/> class.</summary>
	/// <param name="display">The name of the display, such as <c>:0</c> or <c>localhost:10.1</c>.</param>
	/// <param name="cookie">The secret of the display, its bytes rather than their hexadecimal text.</param>
	/// <exception cref="ArgumentException">Thrown when the name cannot be read or the secret is empty or too long.</exception>
	public SshX11Display(string display, ReadOnlyMemory<byte> cookie)
	{
		ArgumentNullException.ThrowIfNull(display);

		if (cookie.Length is 0 or > LONGEST_COOKIE)
		{
			throw new ArgumentException($"A cookie has 1 to {LONGEST_COOKIE} bytes.", nameof(cookie));
		}

		int colon = display.LastIndexOf(':');
		string[] numbers = colon < 0 ? [] : display[(colon + 1)..].Split('.');
		int screen = 0;

		if (numbers.Length is not (1 or 2)
			|| !int.TryParse(numbers[0], NumberStyles.None, CultureInfo.InvariantCulture, out int number)
			|| number > SshX11Names.LAST_DISPLAY
			|| (numbers.Length == 2 && (!int.TryParse(numbers[1], NumberStyles.None, CultureInfo.InvariantCulture, out screen) || screen > ushort.MaxValue)))
		{
			throw new ArgumentException("The name of a display is [host]:number or [host]:number.screen.", nameof(display));
		}

		string host = display[..colon];
		_host = host.StartsWith('[') && host.EndsWith(']') ? host[1..^1] : host;
		_number = number;
		_cookie = cookie.ToArray();
		Screen = screen;
	}

	/// <inheritdoc/>
	public string AuthenticationProtocol => SshX11Names.COOKIE_PROTOCOL;

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> Cookie => _cookie;

	/// <inheritdoc/>
	public int Screen { get; }

	/// <summary>Gets or sets where Linux keeps the sockets of its local displays.</summary>
	/// <value>
	/// <c>/tmp/.X11-unix</c> by default, the conventional place. No specification names it, so a system that keeps them
	/// elsewhere sets its own.
	/// </value>
	public string SocketDirectory { get; init; } = "/tmp/.X11-unix";

	/// <summary>Gets or sets the other accounts whose display socket is trusted, by their Linux user ids.</summary>
	/// <value>
	/// None by default, which leaves the user of this process and root. A system that serves the display under another
	/// account, as one that shares the display of its host can, names that account here.
	/// </value>
	public IReadOnlyCollection<uint> TrustedUserIds { get; init; } = [];

	/// <inheritdoc/>
	/// <exception cref="SocketException">Thrown when nothing answers at the display.</exception>
	/// <exception cref="UnauthorizedAccessException">Thrown when the display socket is that of an account that is not trusted.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection that is returned owns the socket.")]
	public async ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default)
	{
		// Gap FWD-G11.
		bool local = _host.Length == 0 || string.Equals(_host, "unix", StringComparison.Ordinal);
		bool bySocket = local && !OperatingSystem.IsWindows();
		Socket socket = bySocket
			? new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)
			: new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

		try
		{
			if (bySocket)
			{
				string path = Path.Combine(SocketDirectory, "X" + _number.ToString(CultureInfo.InvariantCulture));
				await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), cancellationToken).ConfigureAwait(false);

				if (OperatingSystem.IsLinux())
				{
					RequireTrustedPeer(socket);
				}
			}
			else if (local)
			{
				await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, SshX11Names.FIRST_PORT + _number), cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await socket.ConnectAsync(_host, SshX11Names.FIRST_PORT + _number, cancellationToken).ConfigureAwait(false);
			}
		}
		catch
		{
			socket.Dispose();

			throw;
		}

		return new SshX11Socket(socket, originator: null);
	}

	// Who listens is asked of the system, so the check does not depend on the path.
	[SupportedOSPlatform("linux")]
	private void RequireTrustedPeer(Socket socket)
	{
		// The process id, the user id and the group id, 32 bits each.
		Span<byte> credentials = stackalloc byte[3 * sizeof(uint)];
		int length = socket.GetRawSocketOption(SOL_SOCKET, SO_PEERCRED, credentials);
		uint user = MemoryMarshal.Read<uint>(credentials[sizeof(uint)..]);

		if (length != credentials.Length || (user != 0 && user != GetEffectiveUserId() && !TrustedUserIds.Contains(user)))
		{
			throw new UnauthorizedAccessException("The display socket belongs to an account that is not trusted.");
		}
	}

	[LibraryImport("libc", EntryPoint = "geteuid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial uint GetEffectiveUserId();
}
