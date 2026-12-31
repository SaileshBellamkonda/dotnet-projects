// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;
using JSONMessage = Docker.DotNet.Models.JSONMessage;
using DockerApiException = Docker.DotNet.DockerApiException;
using DockerImageNotFoundException = Docker.DotNet.DockerImageNotFoundException;
using ImageInspectResponse = Docker.DotNet.Models.ImageInspectResponse;
using ImagesCreateParameters = Docker.DotNet.Models.ImagesCreateParameters;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>The answer of a pull: whether it worked, and the registry's status code and text when it did not.</summary>
/// <param name="Succeeded">Whether the image is present after the pull.</param>
/// <param name="StatusCode">The HTTP status code of a pull the engine refused, or <see langword="null"/>.</param>
/// <param name="Error">The error text, or <see langword="null"/> when the pull worked.</param>
internal sealed record LivePullResult(bool Succeeded, int? StatusCode, string? Error);

/// <summary>Whether an image of the live tier can be had, and why not.</summary>
/// <param name="IsAvailable">Whether the image is present (it was, or the pull brought it).</param>
/// <param name="UnavailableReason">Why it is not, for a skip; <see langword="null"/> when it is available.</param>
internal sealed record LiveImageResolution(bool IsAvailable, string? UnavailableReason);

/// <summary>
/// Finds an image of the live tier that may be missing on purpose (the VyOS image is built by this repository's owner and may not be pullable everywhere): an image present locally is used, otherwise
/// it is pulled; a pull the registry denies or does not know is a skip with the registry's reason, and any other pull failure is a failure. An image that no registry serves (the opt-in Gated tier: images that
/// the user imports or builds from a vendor download) is never pulled: <see cref="ResolveLocalAsync(string, string, CancellationToken)"/> looks in the local image store only, and an image that is absent is a skip.
/// </summary>
internal static partial class LiveImage
{
	private static readonly TimeSpan _pullTimeout = TimeSpan.FromMinutes(10);

	/// <summary>Resolves an image against the real Docker engine.</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="cancellationToken">A token that abandons the resolution.</param>
	/// <returns>The resolution.</returns>
	public static Task<LiveImageResolution> ResolveAsync(string reference, CancellationToken cancellationToken) =>
		ResolveAsync(reference, ExistsAsync, PullAsync, cancellationToken);

	/// <summary>Resolves an image on a given store (the hermetic tests give it fakes).</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="exists">Says whether the image is present locally.</param>
	/// <param name="pull">Pulls the image.</param>
	/// <param name="cancellationToken">A token that abandons the resolution.</param>
	/// <returns>The resolution.</returns>
	/// <exception cref="InvalidOperationException">The pull failed for a reason other than a denied or unknown image.</exception>
	public static async Task<LiveImageResolution> ResolveAsync(
		string reference,
		Func<string, CancellationToken, Task<bool>> exists,
		Func<string, CancellationToken, Task<LivePullResult>> pull,
		CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reference);
		ArgumentNullException.ThrowIfNull(exists);
		ArgumentNullException.ThrowIfNull(pull);

		if (await exists(reference, cancellationToken).ConfigureAwait(false))
		{
			return new LiveImageResolution(IsAvailable: true, UnavailableReason: null);
		}

		LivePullResult pulled = await pull(reference, cancellationToken).ConfigureAwait(false);
		if (pulled.Succeeded)
		{
			return new LiveImageResolution(IsAvailable: true, UnavailableReason: null);
		}

		string detail = pulled.Error?.Trim() ?? "no reason given";
		return IsDeniedOrUnknown(pulled.StatusCode, pulled.Error)
			? new LiveImageResolution(IsAvailable: false, $"The image '{reference}' is not present locally and cannot be pulled ({detail}).")
			: throw new InvalidOperationException($"Pulling the image '{reference}' failed on a Docker engine that answers: {detail}");
	}

	/// <summary>Resolves an image that is never pulled, against the real Docker engine: it is available when it is in the local image store and a skip when it is not.</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="instructions">How to put the image into the local image store; it is part of the skip reason.</param>
	/// <param name="cancellationToken">A token that abandons the resolution.</param>
	/// <returns>The resolution.</returns>
	public static Task<LiveImageResolution> ResolveLocalAsync(string reference, string instructions, CancellationToken cancellationToken) =>
		ResolveLocalAsync(reference, instructions, ExistsAsync, cancellationToken);

	/// <summary>Resolves an image that is never pulled, on a given store (the hermetic tests give it a fake).</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="instructions">How to put the image into the local image store; it is part of the skip reason.</param>
	/// <param name="exists">Says whether the image is present locally.</param>
	/// <param name="cancellationToken">A token that abandons the resolution.</param>
	/// <returns>The resolution: available when the image is present, otherwise unavailable with a reason that names the image and holds the instructions. Nothing is pulled in either case.</returns>
	public static async Task<LiveImageResolution> ResolveLocalAsync(string reference, string instructions, Func<string, CancellationToken, Task<bool>> exists, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reference);
		ArgumentException.ThrowIfNullOrWhiteSpace(instructions);
		ArgumentNullException.ThrowIfNull(exists);

		return await exists(reference, cancellationToken).ConfigureAwait(false)
			? new LiveImageResolution(IsAvailable: true, UnavailableReason: null)
			: new LiveImageResolution(IsAvailable: false, $"The image '{reference}' is not in the local image store, and an image of this tier is never pulled. {instructions}");
	}

	/// <summary>Tells a pull the registry denied or does not know from any other failure.</summary>
	/// <param name="statusCode">The HTTP status code, or <see langword="null"/>.</param>
	/// <param name="message">The error text, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> for 401, 403, 404 or a text that says the image is denied or unknown.</returns>
	public static bool IsDeniedOrUnknown(int? statusCode, string? message) =>
		statusCode is 401 or 403 or 404 || (!string.IsNullOrEmpty(message) && DeniedRegex().IsMatch(message));

	/// <summary>Describes a local image by its id and repository digests, because a moving tag such as <c>:latest</c> does not say what ran.</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The reference, the image id and the repository digests.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client is disposed by the using declaration.")]
	public static async Task<string> DescribeAsync(string reference, CancellationToken cancellationToken)
	{
		using DockerClient client = new DockerClientBuilder().Build();
		ImageInspectResponse inspect = await client.Images.InspectImageAsync(reference, cancellationToken).ConfigureAwait(false);
		string digests = inspect.RepoDigests is { Count: > 0 } repoDigests ? string.Join(", ", repoDigests) : "(no repository digest: a local image)";
		return string.Create(CultureInfo.InvariantCulture, $"{reference} id={inspect.ID} digests=[{digests}]");
	}

	[GeneratedRegex(@"denied|unauthorized|authentication required|not found|manifest unknown|name unknown|repository does not exist|requested access to the resource", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex DeniedRegex();

	/// <summary>Says whether an image is in the local image store of the Docker engine.</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns><see langword="true"/> when the engine knows the image.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client is disposed by the using declaration.")]
	public static async Task<bool> ExistsAsync(string reference, CancellationToken cancellationToken)
	{
		using DockerClient client = new DockerClientBuilder().Build();
		try
		{
			_ = await client.Images.InspectImageAsync(reference, cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (DockerImageNotFoundException)
		{
			return false;
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client is disposed by the using declaration.")]
	private static async Task<LivePullResult> PullAsync(string reference, CancellationToken cancellationToken)
	{
		using DockerClient client = new DockerClientBuilder().Build();
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_pullTimeout);
		PullErrors errors = new();
		try
		{
			await client.Images.CreateImageAsync(new ImagesCreateParameters { FromImage = reference }, null, errors, limit.Token).ConfigureAwait(false);
		}
		catch (DockerApiException ex)
		{
			return new LivePullResult(Succeeded: false, (int)ex.StatusCode, ex.Message);
		}

		return errors.First is { } error ? new LivePullResult(Succeeded: false, StatusCode: null, error) : new LivePullResult(Succeeded: true, StatusCode: null, Error: null);
	}

	/// <summary>Keeps the first error the engine reports in the progress of a pull.</summary>
	private sealed class PullErrors : IProgress<JSONMessage>
	{
		private readonly Lock _sync = new();

		/// <summary>Gets the first error, or <see langword="null"/>.</summary>
		public string? First { get; private set; }

		/// <inheritdoc/>
		public void Report(JSONMessage value)
		{
			string? text = value?.Error?.Message;
			if (string.IsNullOrWhiteSpace(text))
			{
				return;
			}

			lock (_sync)
			{
				First ??= text;
			}
		}
	}
}
