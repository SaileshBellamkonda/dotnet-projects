// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>
/// An HTTP server on this machine that answers the calls of the SQS JSON protocol, for what a real server cannot be made to say and for what the
/// real client of the AWS SDK puts on the wire.
/// </summary>
internal sealed class FakeSqsServer : IDisposable
{
	private readonly HttpListener _listener = new();

	public FakeSqsServer()
	{
		using (TcpListener free = new(IPAddress.Loopback, 0))
		{
			free.Start();
			Url = $"http://127.0.0.1:{((IPEndPoint)free.LocalEndpoint).Port}";
		}

		_listener.Prefixes.Add(Url + "/");
		_listener.Start();
		_ = ServeAsync();
	}

	/// <summary>Gets the address of the server.</summary>
	public string Url { get; }

	/// <summary>Gets the calls in the order in which they arrived: the operation and its body.</summary>
	public ConcurrentQueue<(string Operation, JsonNode? Body)> Calls { get; } = new();

	/// <summary>Gets or sets the address the server gives for a queue.</summary>
	public string? QueueUrl { get; set; }

	/// <summary>Gets or sets what answers instead of the default: the status, the body and the location of a redirect.</summary>
	public Func<string, (int Status, string Body, string? Location)?>? Answer { get; set; }

	public void Dispose() => _listener.Close();

	// The service checks what it stored by the MD5 of the body, and so does the client
	[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "The protocol asks for this checksum.")]
	private static string Checksum(string body) => Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(body)));

	private async Task ServeAsync()
	{
		while (_listener.IsListening)
		{
			HttpListenerContext context;
			try
			{
				context = await _listener.GetContextAsync().ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
			{
				return;
			}

			string operation = context.Request.Headers["X-Amz-Target"]?.Split('.')[^1] ?? "";
			using StreamReader reader = new(context.Request.InputStream, Encoding.UTF8);
			string text = await reader.ReadToEndAsync().ConfigureAwait(false);
			JsonNode? request = text.Length == 0 ? null : JsonNode.Parse(text);
			Calls.Enqueue((operation, request));

			(int status, string body, string? location) = Answer?.Invoke(operation) ?? (200, Default(operation, request), null);
			context.Response.StatusCode = status;
			context.Response.ContentType = "application/x-amz-json-1.0";
			if (location is not null)
			{
				context.Response.RedirectLocation = location;
			}

			byte[] bytes = Encoding.UTF8.GetBytes(body);
			await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
			context.Response.Close();
		}
	}

	private string Default(string operation, JsonNode? request) => operation switch
	{
		"GetQueueUrl" => JsonSerializer.Serialize(new { QueueUrl = QueueUrl ?? $"{Url}/000000000000/{request?["QueueName"]}" }),
		"SendMessage" => JsonSerializer.Serialize(new { MessageId = "service-1", MD5OfMessageBody = Checksum((string)request!["MessageBody"]!) }),
		_ => "{}",
	};
}
