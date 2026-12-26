#nullable enable

using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace GoldBull.Berth.Runtimes.Wsl;

/// <summary>
/// Keeps the downloaded files of the distribution and checks them against their SHA-256.
/// </summary>
/// <remarks>The caller holds the lock of the folder.</remarks>
/// <param name="folder">The folder that holds the files.</param>
/// <param name="handler">Sends the requests; the default handler if <see langword="null" />.</param>
internal sealed class WslArtifactStore(string folder, HttpMessageHandler? handler = null)
{
	/// <summary>
	/// Gets the path of a checked copy of a file, downloading it first if there is none.
	/// </summary>
	/// <param name="artifact">The file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the path.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the downloaded file does not have the expected SHA-256.</exception>
	/// <exception cref="HttpRequestException">Thrown when the download fails.</exception>
	public async Task<string> GetAsync(WslArtifact artifact, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(artifact);

		string path = Path.Combine(folder, artifact.FileName);

		// A copy of an earlier run is checked again: the folder is writable by the user.
		if (File.Exists(path) && Matches(await HashAsync(path, cancellationToken).ConfigureAwait(false), artifact))
		{
			return path;
		}

		_ = Directory.CreateDirectory(folder);

		string partial = path + ".partial";

		try
		{
			await DownloadAsync(artifact.Source, partial, cancellationToken)
				.ConfigureAwait(false);

			string hash = await HashAsync(partial, cancellationToken)
				.ConfigureAwait(false);

			if (!Matches(hash, artifact))
			{
				throw new InvalidOperationException($"The file downloaded from {artifact.Source} has the SHA-256 {hash}, not the expected {artifact.Sha256}. It is not used.");
			}

			File.Move(partial, path, overwrite: true);
			return path;
		}
		finally
		{
			File.Delete(partial);
		}
	}

	private static bool Matches(string hash, WslArtifact artifact) => hash.Equals(artifact.Sha256, StringComparison.OrdinalIgnoreCase);

	private static async Task<string> HashAsync(string path, CancellationToken cancellationToken)
	{
		FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920, useAsync: true);

		await using (file.ConfigureAwait(false))
		{
			byte[] hash = await SHA256.HashDataAsync(file, cancellationToken)
				.ConfigureAwait(false);

			return Convert.ToHexStringLower(hash);
		}
	}

	private async Task DownloadAsync(Uri source, string path, CancellationToken cancellationToken)
	{
		using HttpClient client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);

		// The token limits the whole download; the timeout of the client would cut a slow one off.
		client.Timeout = Timeout.InfiniteTimeSpan;

		using HttpResponseMessage response = await client.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
			.ConfigureAwait(false);

		_ = response.EnsureSuccessStatusCode();

		FileStream file = new(path, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920, useAsync: true);

		await using (file.ConfigureAwait(false))
		{
			await response.Content.CopyToAsync(file, cancellationToken)
				.ConfigureAwait(false);
		}
	}
}
