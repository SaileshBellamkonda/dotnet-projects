// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Workflow.Steps.S3;

/// <summary>
/// A store on the loopback address that answers every request the same way and counts them, so that a test can tell that a step made no call,
/// and can make the answer repeat what a real store would not.
/// </summary>
internal sealed class FakeS3Server : IDisposable
{
	private readonly HttpListener _listener = new();

	private int _requests;

	public FakeS3Server()
	{
		using (TcpListener probe = new(IPAddress.Loopback, 0))
		{
			probe.Start();
			Url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}/";
		}

		_listener.Prefixes.Add(Url);
		_listener.Start();
		_ = Task.Run(ServeAsync);
	}

	/// <summary>Gets the address of the store.</summary>
	public string Url { get; }

	/// <summary>Gets how many requests arrived.</summary>
	public int Requests => Volatile.Read(ref _requests);

	/// <summary>Gets the names of the headers of the last request.</summary>
	public IReadOnlyList<string> LastHeaders { get; private set; } = [];

	/// <summary>Gets or sets the status and the body of an answer, given the <c>Authorization</c> header of the request.</summary>
	public Func<string, (HttpStatusCode Status, string Body)> Answer { get; set; }
		= static _ => (HttpStatusCode.Forbidden, "<Error><Code>AccessDenied</Code><Message>Access Denied</Message></Error>");

	public void Dispose() => _listener.Close();

	private async Task ServeAsync()
	{
		while (_listener.IsListening)
		{
			HttpListenerContext context;
			try
			{
				context = await _listener.GetContextAsync().ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException or InvalidOperationException)
			{
				return;
			}

			_ = Interlocked.Increment(ref _requests);
			LastHeaders = context.Request.Headers.AllKeys.OfType<string>().ToArray();
			(HttpStatusCode status, string body) = Answer(context.Request.Headers["Authorization"] ?? string.Empty);
			byte[] bytes = Encoding.UTF8.GetBytes(body);
			context.Response.StatusCode = (int)status;
			context.Response.ContentType = "application/xml";
			context.Response.ContentLength64 = bytes.Length;
			await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
			context.Response.Close();
		}
	}
}
