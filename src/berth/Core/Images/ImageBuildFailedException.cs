// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Images
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;
	using System.Globalization;
	using System.Linq;
	using System.Text;

	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents an exception that is thrown when a Docker image build has failed.
	/// </summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[PublicAPI]
	public sealed class ImageBuildFailedException : Exception
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ImageBuildFailedException" /> class.
		/// </summary>
		/// <param name="image">The Docker image.</param>
		/// <param name="errors">The image build errors.</param>
		public ImageBuildFailedException(IImage image, IEnumerable<JSONError> errors)
			: base(CreateMessage(image, errors.ToArray()))
		{
		}

		private static string CreateMessage(IImage image, JSONError[] errors)
		{
			var exceptionInfo = new StringBuilder(256);
			exceptionInfo.Append(CultureInfo.CurrentCulture, $"Docker image {image.FullName} has not been created.");

			if (errors.Length > 0)
			{
				var formattedErrors = errors
					.Where(error => error != null)
					.Select(error => "    " + error.Message);

				exceptionInfo.AppendLine();
				exceptionInfo.AppendLine("  Error: ");
				exceptionInfo.Append(string.Join(Environment.NewLine, formattedErrors));
			}

			return exceptionInfo.ToString();
		}
	}
}
