// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Images;

/// <inheritdoc cref="IImage" />
[PublicAPI]
public sealed class DockerImage : IImage
{
	private const string LATEST_TAG = "latest";

	private const string NIGHTLY_TAG = "nightly";

	private static readonly char[] _trimChars = [' ', ':', '/'];

	private static readonly char[] _slashChar = ['/'];

	private static readonly Func<string, IImage> _getDockerImage = MatchImage.Match;

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerImage" /> class.
	/// </summary>
	/// <param name="image">The image.</param>
	public DockerImage(IImage image)
		: this((image ?? throw new ArgumentNullException(nameof(image))).Repository, image.Registry, image.Tag, image.Digest, image.Platform)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerImage" /> class.
	/// </summary>
	/// <param name="image">The image.</param>
	/// <example><c>fedora/httpd:version1.0</c> where <c>fedora/httpd</c> is the repository and <c>version1.0</c> the tag.</example>
	public DockerImage(string image)
		: this(_getDockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerImage" /> class.
	/// </summary>
	/// <param name="image">The image.</param>
	/// <param name="platform">The platform.</param>
	/// <example><c>fedora/httpd:version1.0</c> where <c>fedora/httpd</c> is the repository and <c>version1.0</c> the tag.</example>
	public DockerImage(
		string image,
		Platform platform)
		: this(_getDockerImage(image))
	{
		Platform = platform.Value;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerImage" /> class.
	/// </summary>
	/// <param name="repository">The repository.</param>
	/// <param name="registry">The registry.</param>
	/// <param name="tag">The tag.</param>
	/// <param name="digest">The digest.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="hubImageNamePrefix">The Docker Hub image name prefix.</param>
	/// <example><c>fedora/httpd:version1.0</c> where <c>fedora/httpd</c> is the repository and <c>version1.0</c> the tag.</example>
	public DockerImage(
		string repository,
		string? registry = null,
		string? tag = null,
		string? digest = null,
		string? platform = null,
		string? hubImageNamePrefix = null)
		: this(
			TrimOrDefault(repository),
			TrimOrDefault(registry),
			TrimOrDefault(tag, tag == null && digest == null ? LATEST_TAG : null),
			TrimOrDefault(digest),
			TrimOrDefault(platform),
			hubImageNamePrefix == null ? [] : hubImageNamePrefix.Trim(_trimChars).Split(_slashChar, 2, StringSplitOptions.RemoveEmptyEntries))
	{
	}

	private DockerImage(
		string? repository,
		string? registry,
		string? tag,
		string? digest,
		string? platform,
		string[] substitutions)
	{
		_ = Guard.Argument(repository!, nameof(repository))
			.NotNull()
			.NotEmpty()
			.NotUppercase();

		_ = Guard.Argument(substitutions, nameof(substitutions))
			.NotNull();

		// The Docker Hub image name prefix may include namespaces, which we need to extract
		// and prepend to the repository name. The registry itself contains only the hostname.
		switch (substitutions.Length)
		{
			case 2:
				Repository = string.Join("/", substitutions[1], repository);
				Registry = substitutions[0];
				break;
			case 1:
				Repository = repository!; // The guard above rejects a missing repository.
				Registry = substitutions[0];
				break;
			default:
				Repository = repository!; // The guard above rejects a missing repository.
				Registry = registry;
				break;
		}

		Tag = tag;
		Digest = digest;
		Platform = platform;
	}

	/// <inheritdoc />
	public string Repository { get; }

	/// <inheritdoc />
	[field: CanBeNull]
	public string? Registry { get; }

	/// <inheritdoc />
	[field: CanBeNull]
	public string? Tag { get; }

	/// <inheritdoc />
	[field: CanBeNull]
	public string? Digest { get; }

	/// <inheritdoc />
	[field: CanBeNull]
	public string? Platform { get; }

	/// <inheritdoc />
	public string FullName
	{
		get
		{
			string registry = string.IsNullOrEmpty(Registry) ? string.Empty : $"{Registry}/";
			string tag = string.IsNullOrEmpty(Tag) ? string.Empty : $":{Tag}";
			string digest = string.IsNullOrEmpty(Digest) ? string.Empty : $"@{Digest}";
			return $"{registry}{Repository}{tag}{digest}";
		}
	}

	/// <inheritdoc />
	public string? GetHostname() => Registry;

	/// <inheritdoc />
	public bool MatchLatestOrNightly() => MatchVersion(tag => LATEST_TAG.Equals(tag, StringComparison.Ordinal) || NIGHTLY_TAG.Equals(tag, StringComparison.Ordinal));

	/// <inheritdoc />
	public bool MatchVersion(Predicate<string?> predicate)
	{
		ArgumentNullException.ThrowIfNull(predicate);

		return predicate(Tag);
	}

	/// <inheritdoc />
	public bool MatchVersion(Predicate<Version> predicate)
	{
		ArgumentNullException.ThrowIfNull(predicate);

		if (Tag == null)
		{
			return false;
		}

		Match versionMatch = RegexPatterns.ImageTagVersion().Match(Tag);

		if (!versionMatch.Success)
		{
			return false;
		}

		if (Version.TryParse(versionMatch.Value, out Version? version))
		{
			return predicate(version);
		}

		// If the Regex matches and Version.TryParse(string?, out Version?) fails then it means it is a major version only (i.e. without any dot separator)
		return predicate(new Version(int.Parse(versionMatch.Groups[1].Value, NumberStyles.None, CultureInfo.CurrentCulture), 0));
	}

	[return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(defaultValue))]
	private static string? TrimOrDefault(string? value, string? defaultValue = null) => string.IsNullOrEmpty(value) ? defaultValue : value.Trim(_trimChars);
}
