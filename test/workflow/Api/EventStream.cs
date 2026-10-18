// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Workflow.Api;

/// <summary>An open events stream, read frame by frame as the server writes it.</summary>
/// <remarks>
/// A frame is the lines up to a blank one, joined with <c>\n</c>, so that a test sees the comment of a heartbeat as a frame of
/// its own and can assert each item before the next one is produced.
/// </remarks>
internal sealed class EventStream : IDisposable
{
	/// <summary>How long a test waits for a frame, or for the end of a stream, before it fails.</summary>
	public static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

	private readonly StreamReader _reader;

	private EventStream(HttpResponseMessage response, StreamReader reader)
	{
		Response = response;
		_reader = reader;
	}

	/// <summary>Gets the response whose body this reads.</summary>
	public HttpResponseMessage Response { get; }

	/// <summary>Sends the request asking for <c>text/event-stream</c> and returns once the headers have arrived.</summary>
	/// <param name="http">The client to send it with.</param>
	/// <param name="path">The route, as a relative address.</param>
	/// <returns>The open stream.</returns>
	public static async Task<EventStream> OpenAsync(HttpClient http, string path)
	{
		ArgumentNullException.ThrowIfNull(http);
		ArgumentNullException.ThrowIfNull(path);

		using HttpRequestMessage request = new(HttpMethod.Get, new Uri(path, UriKind.Relative));
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

		HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Stream body = await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		return new EventStream(response, new StreamReader(body));
	}

	/// <summary>Reads the next frame, and fails if none comes in time or the stream has ended.</summary>
	/// <returns>The frame.</returns>
	public async Task<string> NextFrameAsync()
	{
		string? frame = await NextFrameOrEndAsync().WaitAsync(Wait, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(frame);
		return frame;
	}

	/// <summary>Reads the next frame, or returns <see langword="null"/> when the stream has ended.</summary>
	/// <returns>The frame, or <see langword="null"/>.</returns>
	public async Task<string?> NextFrameOrEndAsync()
	{
		List<string> lines = [];
		while (true)
		{
			string? line = await _reader.ReadLineAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			if (line is null)
			{
				return lines.Count == 0 ? null : string.Join('\n', lines);
			}

			if (line.Length == 0)
			{
				return string.Join('\n', lines);
			}

			lines.Add(line);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_reader.Dispose();
		Response.Dispose();
	}
}
