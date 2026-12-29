// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the frame writer, against the syntax of RFC 6242 sections 4.2 and 4.3.
/// </summary>
public sealed class NetConfFrameWriterTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static async Task<string> WrittenAsync(string message, NetConfFraming framing)
	{
		using MemoryStream stream = new();
		await NetConfFrameWriter.WriteAsync(stream, Encoding.UTF8.GetBytes(message), framing, Token);
		return Encoding.UTF8.GetString(stream.ToArray());
	}

	/// <summary>Section 4.3: the message and the marker.</summary>
	[Fact]
	public async Task EndOfMessage_AppendsTheMarker() => Assert.Equal("<a/>]]>]]>", await WrittenAsync("<a/>", NetConfFraming.EndOfMessage));

	/// <summary>Section 4.2: a chunk header with the size in bytes, the data and the end of chunks.</summary>
	[Fact]
	public async Task Chunked_WritesTheSizeInBytes() => Assert.Equal("\n#9\n<a>é</a>\n##\n", await WrittenAsync("<a>é</a>", NetConfFraming.Chunked));

	/// <summary>Section 4.3: a message that holds the marker, or completes one with it, cannot be framed by it.</summary>
	/// <param name="message">The message.</param>
	[Theory]
	[InlineData("<a>]]>]]></a>")]
	[InlineData("x]]>")]
	public async Task EndOfMessage_RefusesAMessageThatWouldEndEarly(string message) =>
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => WrittenAsync(message, NetConfFraming.EndOfMessage));

	/// <summary>Chunked framing carries the marker as data.</summary>
	[Fact]
	public async Task Chunked_CarriesTheMarker() => Assert.Equal("\n#6\n]]>]]>\n##\n", await WrittenAsync("]]>]]>", NetConfFraming.Chunked));

	/// <summary>Section 4.2: a message is at least one chunk of at least one byte.</summary>
	[Fact]
	public async Task AnEmptyMessage_IsRefused() => _ = await Assert.ThrowsAsync<ArgumentException>(() => WrittenAsync(string.Empty, NetConfFraming.Chunked));
}
