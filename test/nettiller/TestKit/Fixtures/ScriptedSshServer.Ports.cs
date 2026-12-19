// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;

using FxSsh;
using FxSsh.Algorithms;
using FxSsh.Services;

namespace GoldBull.NetTiller.TestKit.Fixtures;

internal sealed partial class ScriptedSshServer
{
	private static string SocketFailureText(Exception exception) => exception.GetType().Name + ": " + exception.Message;

	/// <summary>Gets the file that a server locks while it holds a port, so that servers of other processes of the same user do not take the port.</summary>
	/// <param name="port">The port.</param>
	/// <returns>The path of the file; the file need not exist.</returns>
	internal static string PortClaimPath(int port) => Path.Combine(Path.GetTempPath(), "nettiller-scripted-ssh-ports-" + Environment.UserName, port.ToString(CultureInfo.InvariantCulture));

	private static int ProbeLoopbackPort()
	{
		// The probe binds and never listens. A listen can fail with "address already in use", because a server that was offered the same port earlier may start to listen on it between the bind of this probe and its listen.
		using Socket probe = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		return ((IPEndPoint)probe.LocalEndPoint!).Port;
	}

	private static void ReleasePort(int port)
	{
		if (_claimedPorts.TryRemove(port, out FileStream? claim))
		{
			claim?.Dispose();
		}
	}

	// Locks the claim file of a port; null when another process holds it.
	private static FileStream? TryLockClaim(int port)
	{
		string path = PortClaimPath(port);
		_ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		try
		{
			// The system unlocks the file when the process ends, however it ends; a clean release also removes it.
			return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
		}
		catch (IOException)
		{
			return null;
		}
	}

	// Asks the probe for a port that no server holds, in this process or another, and claims it, so that no other start is offered it until the server stops or the start fails.
	private static int ClaimPort(Func<int> probe)
	{
		for (int offer = 0; offer < MAX_PROBES; offer++)
		{
			int port = probe();
			if (!_claimedPorts.TryAdd(port, null))
			{
				continue;
			}

			FileStream? claim = null;
			try
			{
				claim = TryLockClaim(port);
			}
			finally
			{
				if (claim is null)
				{
					ReleasePort(port);
				}
			}

			if (claim is not null)
			{
				_claimedPorts[port] = claim;
				return port;
			}
		}

		throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The probe offered only ports that running servers already hold, in {MAX_PROBES} offers."));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The started server is returned to the caller, which owns it; a server that failed to start is stopped before the next attempt.")]
	private static (SshServer Server, int Port) StartOnAFreePort(Func<int> probe, Func<int, SshServer> create)
	{
		// FxSsh cannot report the port of a listener that was started on port 0 without reading a private field, so the port is chosen first (see the remarks of the class). A failed attempt costs a fresh server instance: a server whose start failed cannot be started again.
		for (int attempt = 1; ; attempt++)
		{
			int port = ClaimPort(probe);
			SshServer? candidate = null;
			bool started = false;
			try
			{
				candidate = create(port);
				candidate.Start();
				started = true;
				return (candidate, port);
			}
			catch (Exception ex) when (attempt < PORT_ATTEMPTS && ex is SocketException or IOException)
			{
				// Somebody took the port between the probe and the start: the next attempt asks the probe again.
				_ = ex;
			}
			finally
			{
				if (!started)
				{
					if (candidate is not null)
					{
						StopQuietly(candidate);
					}

					ReleasePort(port);
				}
			}
		}
	}

	private static void StopQuietly(SshServer server)
	{
		try
		{
			server.Stop();
		}
		catch (Exception ex) when (ex is SocketException or IOException or InvalidOperationException or ObjectDisposedException)
		{
			_ = ex;
		}
	}
}
