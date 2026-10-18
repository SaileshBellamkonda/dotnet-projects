// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Sends one HTTP/1.1 request over a plain socket, with the request target written exactly as given.
/// </summary>
/// <remarks>
/// <see cref="HttpClient"/> rewrites the target it is given (it drops a fragment, removes dot segments and sends only the
/// origin form), so a test of what the server does with a target the client would not send writes it itself.
/// </remarks>
internal static class RawHttpRequest
{
	/// <summary>Sends a request and reads the status of the answer.</summary>
	/// <param name="address">The address of the server.</param>
	/// <param name="method">The request method.</param>
	/// <param name="target">The request target, in which <c>{HOST}</c> stands for the server's host and port.</param>
	/// <param name="cancellationToken">A token to observe while sending and reading.</param>
	/// <returns>The status code, or <c>0</c> when no status line came back.</returns>
	public static async Task<int> SendAsync(Uri address, string method, string target, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(address);
		ArgumentNullException.ThrowIfNull(method);
		ArgumentNullException.ThrowIfNull(target);

		using TcpClient tcp = new();
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(15));

		await tcp.ConnectAsync(address.Host, address.Port, timeout.Token).ConfigureAwait(false);
		NetworkStream stream = tcp.GetStream();
		string request = $"{method} {target.Replace("{HOST}", address.Authority, StringComparison.Ordinal)} HTTP/1.1\r\nHost: {address.Authority}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
		await stream.WriteAsync(Encoding.Latin1.GetBytes(request), timeout.Token).ConfigureAwait(false);
		await stream.FlushAsync(timeout.Token).ConfigureAwait(false);

		using MemoryStream received = new();
		try
		{
			await stream.CopyToAsync(received, timeout.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is OperationCanceledException or IOException)
		{
			// Whatever arrived before the connection ended is what is judged.
		}

		string text = Encoding.Latin1.GetString(received.ToArray());

		return text.StartsWith("HTTP/1.1 ", StringComparison.Ordinal) && int.TryParse(text.AsSpan(9, 3), CultureInfo.InvariantCulture, out int status) ? status : 0;
	}
}
