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

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// The image store the lab fixtures resolve images through: whether an image is already present, and pulling it. A seam so the resolution rules are testable without Docker.
/// </summary>
internal interface IClabImageStore
{
	/// <summary>Reports whether an image reference is present in the local image store.</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="cancellationToken">A token that abandons the check.</param>
	/// <returns><see langword="true"/> when the image is present locally.</returns>
	Task<bool> ExistsAsync(string reference, CancellationToken cancellationToken);

	/// <summary>Pulls an image reference.</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="cancellationToken">A token that abandons the pull.</param>
	/// <returns>A task that completes when the image is pulled.</returns>
	/// <exception cref="ClabImagePullException">The registry or the daemon refused the pull; <see cref="ClabImagePullException.StatusCode"/> and the message say how.</exception>
	Task PullAsync(string reference, CancellationToken cancellationToken);
}

/// <summary>A refused image pull: the HTTP status (when the failure came as one) and the registry's or daemon's own text.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception always carries the image reference and the registry's text; a constructor without them would be meaningless.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception always carries the image reference and the registry's text; a constructor without them would be meaningless.")]
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "A test fixture of the kit: the test assemblies that catch it see the internal types.")]
internal sealed class ClabImagePullException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="ClabImagePullException"/> class.</summary>
	/// <param name="reference">The image reference that was pulled.</param>
	/// <param name="statusCode">The HTTP status code of the failure; <see langword="null"/> when the error arrived inside the pull's progress stream.</param>
	/// <param name="detail">The registry's or daemon's text.</param>
	public ClabImagePullException(string reference, int? statusCode, string detail)
		: base($"Pulling '{reference}' failed{(statusCode is { } code ? " (HTTP " + code.ToString(CultureInfo.InvariantCulture) + ")" : string.Empty)}: {detail}")
	{
		Reference = reference;
		StatusCode = statusCode;
		Detail = detail;
	}

	/// <summary>Gets the image reference that was pulled.</summary>
	public string Reference { get; }

	/// <summary>Gets the HTTP status code of the failure, or <see langword="null"/> when the error arrived inside the pull's progress stream.</summary>
	public int? StatusCode { get; }

	/// <summary>Gets the registry's or daemon's text.</summary>
	public string Detail { get; }
}

/// <summary>What <see cref="ClabImages.ResolveAsync"/> found: a usable image reference, or why the image cannot be had here.</summary>
/// <param name="Reference">The image reference that was resolved.</param>
/// <param name="IsAvailable">Whether the image is present locally (already, or after a pull).</param>
/// <param name="WasPulled">Whether it had to be pulled.</param>
/// <param name="UnavailableReason">Why a pull was refused (a missing image or a denied registry), to be reported as a skip; <see langword="null"/> when the image is available.</param>
internal sealed record ClabImageResolution(string Reference, bool IsAvailable, bool WasPulled, string? UnavailableReason);

/// <summary>
/// Resolves the image a lab node needs before the lab is deployed, so a lab whose image simply cannot be had on this machine is a SKIP with a reason while every real problem stays a FAILURE:
/// present locally, use it; else pull it; a pull the registry denies or cannot find (401, 403, 404, or the registry's "denied", "unauthorized", "not found" text) is "unavailable"; a malformed
/// reference and any other pull error (no network, a registry outage) throw.
/// </summary>
/// <remarks>
/// Used for images that are not public or may not exist (the VyOS image). The registry's answer is classified from the HTTP status AND the text: a refused pull often arrives not as an HTTP status
/// but inside the progress stream of a 200 response (<c>error from registry: denied</c>, captured live for a missing <c>ghcr.io</c> repository).
/// </remarks>
internal static partial class ClabImages
{
	private static readonly TimeSpan _pullTimeout = TimeSpan.FromMinutes(10);

	/// <summary>Gets the image store backed by the Docker engine of this process (the same endpoint the engine probe and the lab use).</summary>
	public static IClabImageStore DockerStore { get; } = new DockerImageStore();

	/// <summary>Describes a local image by its id and repository digests, because a moving tag does not say what ran and even a digest reference is worth recording in the test output.</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The reference, the image id, the repository digests and the creation time.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client is disposed by the using declaration.")]
	public static async Task<string> DescribeAsync(string reference, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reference);

		using DockerClient client = new DockerClientBuilder().Build();
		ImageInspectResponse inspect = await client.Images.InspectImageAsync(reference, cancellationToken).ConfigureAwait(false);
		string digests = inspect.RepoDigests is { Count: > 0 } repoDigests ? string.Join(", ", repoDigests) : "(no repository digest: a local image)";
		return string.Create(CultureInfo.InvariantCulture, $"{reference} id={inspect.ID} digests=[{digests}] created={inspect.Created:O}");
	}

	/// <summary>Reports whether a text is a well-formed Docker image reference (<c>[host[:port]/]path[:tag][@digest]</c>, lower-case path, no white space).</summary>
	/// <param name="reference">The text.</param>
	/// <returns><see langword="true"/> when it is well formed.</returns>
	public static bool IsValidReference(string? reference) => !string.IsNullOrEmpty(reference) && reference.Length <= 255 && ReferenceRegex().IsMatch(reference);

	/// <summary>Decides whether a failed pull means "this image cannot be had here" (a skip) rather than "something is wrong" (a failure).</summary>
	/// <param name="statusCode">The HTTP status of the failure, when it came as one.</param>
	/// <param name="message">The registry's or daemon's text.</param>
	/// <returns><see langword="true"/> for a denied, unauthorized or unknown image (401, 403, 404, or the matching registry text); <see langword="false"/> for everything else.</returns>
	public static bool IsDeniedOrMissing(int? statusCode, string? message)
	{
		if (statusCode is 401 or 403 or 404)
		{
			return true;
		}

		return !string.IsNullOrEmpty(message) && DeniedRegex().IsMatch(message);
	}

	/// <summary>Finds an image: present locally, else pulled.</summary>
	/// <param name="reference">The image reference.</param>
	/// <param name="store">The image store.</param>
	/// <param name="cancellationToken">A token that abandons the resolution.</param>
	/// <returns>The resolution; <see cref="ClabImageResolution.IsAvailable"/> is <see langword="false"/> only when the registry denied the pull or does not know the image.</returns>
	/// <exception cref="ArgumentException">The reference is malformed.</exception>
	/// <exception cref="ClabImagePullException">The pull failed for any other reason (no network, a registry error).</exception>
	public static async Task<ClabImageResolution> ResolveAsync(string reference, IClabImageStore store, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(store);
		if (!IsValidReference(reference))
		{
			throw new ArgumentException($"'{reference}' is not a valid Docker image reference ([host[:port]/]path[:tag][@digest], lower-case path, no white space).", nameof(reference));
		}

		if (await store.ExistsAsync(reference, cancellationToken).ConfigureAwait(false))
		{
			return new ClabImageResolution(reference, IsAvailable: true, WasPulled: false, UnavailableReason: null);
		}

		try
		{
			await store.PullAsync(reference, cancellationToken).ConfigureAwait(false);
			return new ClabImageResolution(reference, IsAvailable: true, WasPulled: true, UnavailableReason: null);
		}
		catch (ClabImagePullException ex) when (IsDeniedOrMissing(ex.StatusCode, ex.Detail))
		{
			return new ClabImageResolution(reference, IsAvailable: false, WasPulled: false, $"The image '{reference}' is not present locally and cannot be pulled ({ex.Detail.Trim()}).");
		}
	}

	[GeneratedRegex(@"^(?:[a-zA-Z0-9](?:[a-zA-Z0-9.-]*[a-zA-Z0-9])?(?::[0-9]+)?/)?[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*(?:/[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*)*(?::[A-Za-z0-9_][A-Za-z0-9_.-]{0,127})?(?:@[A-Za-z][A-Za-z0-9]*(?:[-_+.][A-Za-z][A-Za-z0-9]*)*:[0-9a-fA-F]{32,})?\z", RegexOptions.CultureInvariant)]
	private static partial Regex ReferenceRegex();

	[GeneratedRegex(@"denied|unauthorized|authentication required|not found|manifest unknown|name unknown|repository does not exist|requested access to the resource", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex DeniedRegex();

	/// <summary>Collects the errors a pull reports inside its progress stream. Synchronous on purpose: <see cref="Progress{T}"/> posts its callbacks, which may run after the pull call returned.</summary>
	private sealed class ErrorCollector : IProgress<JSONMessage>
	{
		private readonly List<string> _errors = [];

		public string? FirstError
		{
			get
			{
				lock (_errors)
				{
					return _errors.Count == 0 ? null : string.Join("; ", _errors);
				}
			}
		}

		public void Report(JSONMessage value)
		{
			string? text = value?.Error?.Message;
			if (!string.IsNullOrWhiteSpace(text))
			{
				lock (_errors)
				{
					_errors.Add(text);
				}
			}
		}
	}

	/// <summary>The image store backed by the Docker engine: <c>inspect</c> for presence, <c>create</c> (pull) for the rest.</summary>
	private sealed class DockerImageStore : IClabImageStore
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client is disposed by the using declaration.")]
		public async Task<bool> ExistsAsync(string reference, CancellationToken cancellationToken)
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
		public async Task PullAsync(string reference, CancellationToken cancellationToken)
		{
			using DockerClient client = new DockerClientBuilder().Build();
			using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			limit.CancelAfter(_pullTimeout);
			ErrorCollector errors = new();
			try
			{
				await client.Images.CreateImageAsync(new ImagesCreateParameters { FromImage = reference }, null, errors, limit.Token).ConfigureAwait(false);
			}
			catch (DockerApiException ex)
			{
				throw new ClabImagePullException(reference, (int)ex.StatusCode, ex.Message);
			}

			if (errors.FirstError is { } error)
			{
				throw new ClabImagePullException(reference, null, error);
			}
		}
	}
}
