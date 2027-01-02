// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Workflow.Steps.Testing;

/// <summary>Starts the HTTP listener of a fake server on a free port of the loopback address.</summary>
public static class LoopbackListener
{
	private const int ATTEMPTS = 10;

	/// <summary>Starts a listener on a free port.</summary>
	/// <param name="address">The address the listener answers at, without a trailing slash.</param>
	/// <returns>The started listener. The caller closes it.</returns>
	/// <remarks>
	/// An <see cref="HttpListener"/> cannot ask for a free port itself, so a port is probed and released first. A test that runs beside this one
	/// can take it in between, and then another port is tried.
	/// </remarks>
	public static HttpListener Start(out string address)
	{
		for (int attempt = 1; ; attempt++)
		{
			using (TcpListener probe = new(IPAddress.Loopback, 0))
			{
				probe.Start();
				address = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}";
			}

			HttpListener listener = new();
			try
			{
				listener.Prefixes.Add(address + "/");
				listener.Start();
				return listener;
			}
			catch (Exception exception) when (attempt < ATTEMPTS && exception is HttpListenerException or SocketException)
			{
				listener.Close();
			}
		}
	}
}
