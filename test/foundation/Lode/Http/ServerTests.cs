// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Lode.Http;

/// <summary>
/// Tests against a server on the loopback interface, where the framing of a body is that of HTTP/1.1.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "The test runner supplies the arguments of a theory.")]
public sealed class ServerTests
{
	/// <summary>A chunked body, which has no length, binds up to the limit and is GBLD0010 beyond it.</summary>
	[Theory]
	[Trait("Case", "TC-HTTP-007")]
	[InlineData(16, null)]
	[InlineData(17, "GBLD0010")]
	public async Task ChunkedBody_ShouldBeCappedByTheBytesReceived(int size, string? code)
	{
		string body = "v: 1".PadRight(size);
		string response = $"Transfer-Encoding: chunked\r\n\r\n{size:x}\r\n{body}\r\n0\r\n\r\n";

		Assert.Equal(code, await GetAsync(response, limit: 16));
	}

	/// <summary>A length longer than what is sent is a failed response.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-007")]
	public async Task LengthLongerThanTheBytesSent_ShouldFail()
		=> Assert.Equal(string.Empty, await GetAsync("Content-Length: 100\r\n\r\nv: 1", limit: 1000));

	// Answers one request with the text as written; gives null for a bound value, else the first code or nothing.
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete before disposal", Justification = "The task is awaited before the listener is disposed.")]
	private static async Task<string?> GetAsync(string headersAndBody, int limit)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		Task serve = ServeAsync(listener, $"HTTP/1.1 200 OK\r\nContent-Type: application/vnd.goldbull.lode\r\nConnection: close\r\n{headersAndBody}", cancellationToken);
		using HttpClient client = new() { BaseAddress = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/") };
		SampleContext context = new(new LodeSerializerOptions { Limits = new LodeLimits { MaxDocumentBytes = limit } });
		try
		{
			await client.GetFromLodeAsync<Number>("n", context, cancellationToken);
			return null;
		}
		catch (LodeHttpException exception)
		{
			return exception.Diagnostics.Count == 0 ? string.Empty : exception.Diagnostics[0].Code;
		}
		finally
		{
			await serve;
		}
	}

	private static async Task ServeAsync(TcpListener listener, string response, CancellationToken cancellationToken)
	{
		using TcpClient connection = await listener.AcceptTcpClientAsync(cancellationToken);
		NetworkStream stream = connection.GetStream();
		byte[] request = new byte[4096];
		int count = 0;
		while (!Encoding.ASCII.GetString(request, 0, count).Contains("\r\n\r\n", StringComparison.Ordinal))
		{
			count += await stream.ReadAsync(request.AsMemory(count), cancellationToken);
		}

		await stream.WriteAsync(Encoding.ASCII.GetBytes(response), cancellationToken);
	}
}
