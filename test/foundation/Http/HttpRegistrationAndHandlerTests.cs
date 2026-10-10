// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http;

/// <summary>
/// Tests the synchronous send of <see cref="LoadIntoBufferHandler"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpRegistrationAndHandlerTests
{
	[Fact]
	public void Send_BuffersTheRequestContentBeforeTheInnerHandlerSeesIt()
	{
		using CountingContent content = new();
		using LoadIntoBufferHandler handler = new() { InnerHandler = new ReadTwiceHandler() };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri("https://api.example/")) { Content = content };

		using HttpResponseMessage response = invoker.Send(request, TestContext.Current.CancellationToken);

		Assert.Equal(1, content.Serializations);
	}

	/// <summary>A content that counts how often it is written out; a buffered content is written once, however often it is read.</summary>
	private sealed class CountingContent : HttpContent
	{
		public int Serializations { get; private set; }

		protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
		{
			Serializations++;
			return stream.WriteAsync("body"u8.ToArray()).AsTask();
		}

		protected override bool TryComputeLength(out long length)
		{
			length = 0;
			return false;
		}
	}

	/// <summary>An inner handler that copies the request content twice, as a retry would.</summary>
	private sealed class ReadTwiceHandler : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			await request.Content!.CopyToAsync(Stream.Null, cancellationToken).ConfigureAwait(false);
			await request.Content.CopyToAsync(Stream.Null, cancellationToken).ConfigureAwait(false);
			return new HttpResponseMessage(HttpStatusCode.OK);
		}
	}
}
