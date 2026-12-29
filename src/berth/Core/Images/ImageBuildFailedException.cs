// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Images;

/// <summary>
/// Represents an exception that is thrown when a Docker image build has failed.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="ImageBuildFailedException" /> class.
/// </remarks>
/// <param name="image">The Docker image.</param>
/// <param name="errors">The image build errors.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
[PublicAPI]
public sealed class ImageBuildFailedException(IImage image, IEnumerable<JSONError> errors) : Exception(CreateMessage(image, [.. errors]))
{
	private static string CreateMessage(IImage image, JSONError[] errors)
	{
		var exceptionInfo = new StringBuilder(256);
		exceptionInfo.Append(CultureInfo.CurrentCulture, $"Docker image {image.FullName} has not been created.");

		if (errors.Length > 0)
		{
			IEnumerable<string> formattedErrors = errors
				.Where(error => error != null)
				.Select(error => "    " + error.Message);

			exceptionInfo.AppendLine();
			exceptionInfo.AppendLine("  Error: ");
			exceptionInfo.AppendJoin(Environment.NewLine, formattedErrors);
		}

		return exceptionInfo.ToString();
	}
}
