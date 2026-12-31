// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Logging;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Tests against a listening server, where the framing of a body is that of HTTP/1.1.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "The test runner supplies the arguments of a theory.")]
public sealed class HostTests
{
	/// <summary>A chunked body, which has no length, binds below the cap and is 413 above it.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-007")]
	[InlineData(32, "200")]
	[InlineData(1048577, "413")]
	public async Task ChunkedBody_ShouldBeCappedByTheBytesReceived(int size, string status)
	{
		string body = "a: 1".PadRight(size);
		string request = $"Transfer-Encoding: chunked\r\n\r\n{size:x}\r\n{body}\r\n0\r\n\r\n";

		Assert.StartsWith("HTTP/1.1 " + status, await SendAsync(request), StringComparison.Ordinal);
	}

	/// <summary>A length beyond the cap is refused before the body is read, whatever follows.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-007")]
	public async Task LengthBeyondTheCap_ShouldBeRefusedAtOnce()
		=> Assert.StartsWith("HTTP/1.1 413", await SendAsync("Content-Length: 1000000000000\r\n\r\na: 1"), StringComparison.Ordinal);

	/// <summary>A length shorter than what is sent ends the body there.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-007")]
	public async Task LengthShorterThanTheBytesSent_ShouldEndTheBody()
		=> Assert.Contains("handled 1", await SendAsync("Content-Length: 4\r\n\r\na: 1 b: 2"), StringComparison.Ordinal);

	/// <summary>A length longer than what is sent binds nothing.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-007")]
	public async Task LengthLongerThanTheBytesSent_ShouldNotBind()
		=> Assert.DoesNotContain("handled", await SendAsync("Content-Length: 100\r\n\r\na: 1", endOfInput: true), StringComparison.Ordinal);

	// Sends a request as written, and reads the first response.
	private static async Task<string> SendAsync(string headersAndBody, bool endOfInput = false)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Services.AddLode(new SampleContext());
		await using WebApplication app = builder.Build();
		app.MapPost("/", (LodeBody<Number> body) => $"handled {body.Value.A}");
		await app.StartAsync(cancellationToken);
		// Kestrel always has the feature once it listens.
		// A started Kestrel server always has this feature.
		int port = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()).Port;

		using TcpClient client = new();
		await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
		NetworkStream stream = client.GetStream();
		byte[] request = Encoding.ASCII.GetBytes($"POST / HTTP/1.1\r\nHost: localhost\r\nContent-Type: {TestApp.LODE}\r\nConnection: close\r\n{headersAndBody}");

		// The server may answer and close before all of a refused body is sent.
		Task send = stream.WriteAsync(request, cancellationToken).AsTask();
		if (endOfInput)
		{
			await send;
			client.Client.Shutdown(SocketShutdown.Send);
		}

		using StreamReader reader = new(stream, Encoding.ASCII);
		return await reader.ReadToEndAsync(cancellationToken);
	}
}
