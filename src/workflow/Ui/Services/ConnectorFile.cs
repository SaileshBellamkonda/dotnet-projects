// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;

using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>Reads the files the connector screens take and hands drafts to the browser.</summary>
internal static class ConnectorFile
{
	// The script that already hands an exported run to the browser.
	private const string DOWNLOAD_SCRIPT_PATH = "./_content/GoldBull.Workflow.Ui/Components/RunExport.razor.js";

	/// <summary>Reads an uploaded file no larger than a limit.</summary>
	/// <param name="file">The file.</param>
	/// <param name="most">The most bytes to take.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The content and no problem, or no content and what stopped the read.</returns>
	public static async Task<(byte[]? Content, string? Problem)> ReadAsync(IBrowserFile file, int most, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(file);

		string tooLarge = string.Create(CultureInfo.InvariantCulture, $"The file is too large. It may hold at most {most / (1024 * 1024)} MiB.");

		if (file.Size > most)
		{
			return (null, tooLarge);
		}

		try
		{
			// The stream stops at the limit too, as the browser states the size itself.
			Stream source = file.OpenReadStream(most, cancellationToken);
			await using ConfiguredAsyncDisposable sourceRelease = source.ConfigureAwait(false);
			MemoryStream content = new();
			await using ConfiguredAsyncDisposable contentRelease = content.ConfigureAwait(false);
			await source.CopyToAsync(content, cancellationToken).ConfigureAwait(false);

			return (content.ToArray(), null);
		}
		catch (Exception exception) when (exception is IOException or JSException or JSDisconnectedException)
		{
			return (null, "The file could not be read.");
		}
	}

	/// <summary>Decodes a file as UTF-8 text.</summary>
	/// <param name="content">The bytes.</param>
	/// <returns>The text without a byte order mark, or <see langword="null"/> when the bytes are not UTF-8.</returns>
	public static string? DecodeUtf8(byte[] content)
	{
		ArgumentNullException.ThrowIfNull(content);

		try
		{
			UTF8Encoding strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

			return strict.GetString(content).TrimStart('\uFEFF');
		}
		catch (DecoderFallbackException)
		{
			return null;
		}
	}

	/// <summary>Hands a connector document to the browser as a download.</summary>
	/// <param name="runtime">The script runtime of the screen.</param>
	/// <param name="name">The name of the connector, which names the file.</param>
	/// <param name="document">The document text.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes with <see langword="false"/> when the browser could not take the file.</returns>
	public static async Task<bool> DownloadAsync(IJSRuntime runtime, string name, string document, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(runtime);

		try
		{
			IJSObjectReference module = await runtime.InvokeAsync<IJSObjectReference>("import", cancellationToken, DOWNLOAD_SCRIPT_PATH).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable release = module.ConfigureAwait(false);
			MemoryStream content = new(Encoding.UTF8.GetBytes(document));
			await using ConfiguredAsyncDisposable contentRelease = content.ConfigureAwait(false);
			using DotNetStreamReference reference = new(content);
			await module.InvokeVoidAsync("download", cancellationToken, $"{name}.json", "application/json", reference).ConfigureAwait(false);

			return true;
		}
		catch (Exception exception) when (exception is JSException or JSDisconnectedException)
		{
			return false;
		}
	}
}
