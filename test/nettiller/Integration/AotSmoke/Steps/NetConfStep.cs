// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipelines;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The NETCONF client over a pair of pipes with a scripted peer on the far end: the hello exchange, a get-config, and a confirmed commit with its confirmation (RFC 6241 sections 7.1, 8.1 and 8.4), in chunked framing
/// (RFC 6242 section 4.2). The connector replaces TLS, so the run opens no socket and needs no certificate.
/// </summary>
internal static partial class NetConfStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("netconf");
		Peer peer = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<INetConfConnector>(peer);
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol();

		await using (ServiceProvider provider = services.BuildServiceProvider())
		{
			INetConfClient client = provider.GetRequiredService<INetConfClient>();
			DeviceTarget target = new("netconf.invalid") { Credentials = new("netconf-user") { ClientCertificatePem = "certificate", ClientCertificateKeyPem = "key" } };

			NetConfResult read = await client.GetConfigAsync(target, NetConfDatastore.Running, cancellationToken: cancellationToken);
			SmokeOutput.Check("the configuration holds the host name", read.Xml?.Contains("<name>edge-1</name>", StringComparison.Ordinal) == true);

			NetConfResult applied = await client.ApplyConfirmedAsync(target, new() { ConfigXml = "<system xmlns=\"urn:example\"><name>edge-2</name></system>" }, cancellationToken: cancellationToken);
			SmokeOutput.Fact("a persist token is given", SmokeOutput.YesNo(!string.IsNullOrEmpty(applied.PersistId)));
			_ = await client.ConfirmCommitAsync(target, applied.PersistId!, cancellationToken: cancellationToken);
		}

		await peer.Served;
		SmokeOutput.Fact("peer saw", string.Join(' ', peer.Operations));
	}

	// Answers ok to everything but a get-config.
	private sealed partial class Peer : INetConfConnector
	{
		private const string BASE = "urn:ietf:params:xml:ns:netconf:base:1.0";

		private const string END_OF_MESSAGE = "]]>]]>";

		private const string END_OF_CHUNKS = "\n##\n";

		private const string HELLO =
			"<hello xmlns=\"" + BASE + "\"><capabilities><capability>urn:ietf:params:netconf:base:1.1</capability><capability>urn:ietf:params:netconf:capability:candidate:1.0</capability>"
			+ "<capability>urn:ietf:params:netconf:capability:confirmed-commit:1.1</capability></capabilities><session-id>1</session-id></hello>" + END_OF_MESSAGE;

		private readonly List<Task> _sessions = [];

		public List<string> Operations { get; } = [];

		public Task Served => Task.WhenAll(_sessions);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes its stream, and the session of the peer ends with it.")]
		public ValueTask<Stream> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken = default)
		{
			Pipe toPeer = new();
			Pipe toClient = new();
			_sessions.Add(ServeAsync(toPeer.Reader.AsStream(), toClient.Writer.AsStream(), cancellationToken));
			return ValueTask.FromResult<Stream>(new Duplex(toClient.Reader.AsStream(), toPeer.Writer.AsStream()));
		}

		[GeneratedRegex(@"\n#[0-9]+\n")]
		private static partial Regex ChunkHeader();

		private static async Task WriteAsync(Stream output, string text, CancellationToken cancellationToken)
		{
			await output.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);
			await output.FlushAsync(cancellationToken);
		}

		// The next message without its end marker, or null at the end of the stream. The client sends one message and waits, so nothing follows the marker.
		private static async Task<string?> ReadAsync(Stream input, string end, CancellationToken cancellationToken)
		{
			StringBuilder message = new();
			byte[] buffer = new byte[4096];
			while (!message.ToString().EndsWith(end, StringComparison.Ordinal))
			{
				int read = await input.ReadAsync(buffer, cancellationToken);
				if (read == 0)
				{
					return null;
				}

				_ = message.Append(Encoding.UTF8.GetString(buffer, 0, read));
			}

			return message.ToString(0, message.Length - end.Length);
		}

		private async Task ServeAsync(Stream input, Stream output, CancellationToken cancellationToken)
		{
			await using (output)
			{
				await WriteAsync(output, HELLO, cancellationToken);
				_ = await ReadAsync(input, END_OF_MESSAGE, cancellationToken);
				while (await ReadAsync(input, END_OF_CHUNKS, cancellationToken) is { } chunks)
				{
					XElement rpc = XElement.Parse(ChunkHeader().Replace(chunks, string.Empty));
					string operation = rpc.Elements().First().Name.LocalName;
					Operations.Add(operation);

					string content = operation == "get-config" ? "<data><system xmlns=\"urn:example\"><name>edge-1</name></system></data>" : "<ok/>";
					string reply = $"<rpc-reply xmlns=\"{BASE}\" message-id=\"{(string?)rpc.Attribute("message-id")}\">{content}</rpc-reply>";
					await WriteAsync(output, $"\n#{SmokeOutput.Number(Encoding.UTF8.GetByteCount(reply))}\n{reply}{END_OF_CHUNKS}", cancellationToken);
					if (operation == "close-session")
					{
						return;
					}
				}
			}
		}
	}

	// The stream of the client: it reads one pipe and writes the other.
	private sealed class Duplex(Stream input, Stream output) : Stream
	{
		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count) => input.Read(buffer, offset, count);

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => input.ReadAsync(buffer, cancellationToken);

		public override void Write(byte[] buffer, int offset, int count) => output.Write(buffer, offset, count);

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => output.WriteAsync(buffer, cancellationToken);

		public override void Flush() => output.Flush();

		public override Task FlushAsync(CancellationToken cancellationToken) => output.FlushAsync(cancellationToken);

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				input.Dispose();
				output.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}
