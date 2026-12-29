// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// A web server that takes SSH over WebSocket and passes each connection to a server's feed. Started with "connect" it only
// opens the feed and says what became of that. Specification: none (GoldBull design).

using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Carriers.WebSocket;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

if (args is ["connect", var feed])
{
	return await ConnectAsync(feed).ConfigureAwait(false);
}

if (args is not ["serve", var path])
{
	return 1;
}

SshFrontEndRelay relay = new(new SshFrontEndRelayOptions { SocketPath = path });
WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
builder.WebHost.UseUrls("http://127.0.0.1:0");
WebApplication application = builder.Build();
await using (application.ConfigureAwait(false))
{
	application.UseWebSockets();
	application.Map("/ssh", async (HttpContext context) =>
	{
		System.Net.WebSockets.WebSocket socket =
			await context.WebSockets.AcceptWebSocketAsync(SshWebSocketCarrier.SUB_PROTOCOL).ConfigureAwait(false);
		IPEndPoint client = new(context.Connection.RemoteIpAddress!, context.Connection.RemotePort);
		await relay.RelayAsync(new SshWebSocketCarrier(socket, client), context.RequestAborted).ConfigureAwait(false);
	});
	await application.StartAsync().ConfigureAwait(false);
	string address = application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
	Console.WriteLine("listening " + new Uri(address).Port);
	await application.WaitForShutdownAsync().ConfigureAwait(false);
}

return 0;

// 0: the server keeps the connection; 2: it closed it; 3: it could not be opened.
static async Task<int> ConnectAsync(string path)
{
	using Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

	try
	{
		await socket.ConnectAsync(new UnixDomainSocketEndPoint(path)).ConfigureAwait(false);
		using CancellationTokenSource patience = new(TimeSpan.FromSeconds(3));

		return await socket.ReceiveAsync(new byte[1], patience.Token).ConfigureAwait(false) == 0 ? 2 : 0;
	}
	catch (OperationCanceledException)
	{
		return 0;
	}
	catch (SocketException exception)
	{
		return exception.SocketErrorCode == SocketError.ConnectionReset ? 2 : 3;
	}
}
